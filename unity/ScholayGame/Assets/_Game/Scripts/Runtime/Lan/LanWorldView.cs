using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public sealed partial class LanWorld
    {
        // Entity IDs last for one room. Each unreliable message fits in one transport packet.
        // Short-lived projectiles and telegraphs have no client collision or damage components.
        [Serializable] sealed class ActorFrame
        {
            public int epoch,tick,id,seat=-1,character,frame,hp,maxHp,humanHp,ammo,state,shots,rigShotSerial;
            public string clip,weapon,boss;
            public int castSerial;
            public string castId, command;
            public float castTotal, castLeft;
            public float x,d,h,seatLift,sx,sy,angle,kick,flash;
            public float charge=-1f, power;
            public float poise=1f, shadow;   // enemies: boss poise left (0-1) and the ground shadow's width
            public bool enraged, down;       // boss bar: the same colour and labels as on the host
            public string move;
            public bool armed;
            // the bar over a hero's head as the host reads it (PlayerController.Meter, MeterReading); command is its glyphs
            public int lamps,spent,lampColor,goldLamps;
            public float lit;
            public bool readyGold,meterWarning;
            public float meterHeight;
            public bool airShot;
            public bool farHandNext;
            public bool brawler;
            public bool skillBusy;   // a move has the hero: its own guest neither walks its copy ahead nor draws a shot early
            public bool rooted;      // it stands where it is (PlayerController.Rooted): its own guest does not walk its copy ahead
            public bool concealed;   // a form stands in for the hero (CharacterKit.Concealed): not drawn, her shadow stays
            public Vector2 airMuzzle;
            public float airAngle;
            public Vector2 groundMuzzle;
            public float groundFacing;
            public Resident npc;
            public float evasionFrame, evasionFps;
            public Color32 tint;
        }
        [Serializable] sealed class HitVisual
        {
            public int epoch, value, victim = -1;
            public Vector3 point;
            public float direction;
            public bool crit, lethal, tick;
            public MeleeStyle meleeStyle;
            public bool meleeHeavy;
            public float chargePower;
            public bool chargeAccent;
            public bool rhinoCell;
            public Element element;
        }
        [Serializable] sealed class LightPulse
        {
            public int epoch;
            public Vector3 point;
            public Color tint;
            public float radius, intensity, seconds, peakAt;
        }

        internal static void ShareLight(Vector3 point, Color tint, float radius, float intensity, float seconds, float peakAt)
        {
            if (!LanSession.IsHost || !Current || !Current.Playing || Current.sceneLeaving) return;
            var pulse = new LightPulse { epoch = LanSession.RoomEpoch, point = point, tint = tint,
                radius = radius, intensity = intensity, seconds = seconds, peakAt = peakAt };
            LanSession.Broadcast("world.light", JsonUtility.ToJson(pulse));
        }

        [Serializable] sealed class SpriteFrame
        {
            public int epoch,tick,id,order; public string sprite;
            public float x,y,sx,sy,angle; public Color32 color;
            public bool additive, lit;   // the material: a glow added as light, or an actor's that takes the room light
        }
        [Serializable] sealed class LanRoomState
        {
            public int epoch,tick,wave,enemies,storyIndex=-1;
            public bool playing,cleared,wipe;
            // story: the page on screen as a StoryPage key (guests draw it from their own script), the seats still to
            // confirm it, and the screen fade
            public string room,label,page,confirm;
            public float fade;
        }
        /// One seat's skill row (SkillLoadout, keys 1-9) and health, built by the host for every seat.
        /// Host and guests draw their own HUD from it, so both see the same thing (LevelHud).
        [Serializable] internal sealed class SeatHud
        {
            public int epoch,seat,slot,hp,maxHp,humanHp,rescueSeat,lastSlot=-1,noticeSeq;
            public string[] skillNames, skillIds, guideIds;   // a guide ID without a skill ID is a stage still to learn
            public float[] cooldowns, cooldownLengths;
            public bool[] rearm, passive;
            public bool fullBook;
            public float rescue;
            public string vehicleHint,notice;
        }
        sealed class Replica
        {
            internal GameObject go;
            internal DepthBody body;
            internal LayeredCharacterView view;
            internal SpriteRenderer sr;
            internal NpcIdle resident;
            internal ActorFrame actor;
            internal LayeredClip poseBeforePrediction;
            internal SpriteFrame sprite;
            internal float arrival;
            internal float previousLit;
            internal bool hidden;
            internal Vector3 start,end;
        }
        readonly Dictionary<Component,int> ids=new();
        readonly Dictionary<int,Replica> replicas=new();
        readonly List<int> expired=new();
        readonly Dictionary<int,int> endedWarnings = new();
        readonly SeatHud[] meters = new SeatHud[4];
        readonly ActorFrame[] seatFrames = new ActorFrame[4];
        int nextEntity;
        float hudAt,storySendAt,anticipationAt, firePredictionUntil;
        string storyKey;
        internal int ReplicaEnemyCount => remote?.enemies ?? 0;
        public static bool Ready => Current && Current.baseline && Current.Playing && !Current.sceneLeaving;
        public static string RoomId => Current && Current.baseline && !Current.sceneLeaving ? Current.level.CurrentRoom : null;
        public static int OnlineCount
        {
            get { int n=0;for(int i=0;i<4;i++)if(Online(i))n++;return n; }
        }
        /// The local seat's HUD row: built here on the host, received from the host on a guest.
        internal static SeatHud LocalSeatHud => Current && Valid(LanSession.LocalSeat) ? Current.meters[LanSession.LocalSeat] : null;
        /// Seconds since LocalSeatHud arrived (cooldowns keep counting down between updates).
        internal static float LocalHudAge => Current ? (LanSession.IsHost ? Time.time-Current.hudBuiltAt : Time.time-Current.hudReceivedAt) : 0f;
        /// A boss in the room: the host reads Enemy.Boss itself, a guest reads the replicated actor.
        internal static bool ReplicaBoss(out string name,out int hp,out int maxHp,out float poise,out bool enraged,out bool down,out string move)
        {
            name=move=null;hp=maxHp=0;poise=1f;enraged=down=false;
            if (!Current || LanSession.IsHost) return false;
            foreach (var item in Current.replicas.Values)
                if (!string.IsNullOrEmpty(item.actor?.boss) && item.actor.hp>0) { var a=item.actor;name=a.boss;hp=a.hp;maxHp=a.maxHp;poise=a.poise;enraged=a.enraged;down=a.down;move=a.move;return true; }
            return false;
        }
        [Serializable] sealed class BannerNote { public int epoch; public string text; public float seconds; }
        string bannerText; float bannerUntil; int bannerEpoch=-1;
        /// The host's centre banners (room name, 清场, 通关…) are shown on the guests too.
        internal static void ShareBanner(string text,float seconds)
        {
            if (!Current || !LanSession.IsHost || string.IsNullOrEmpty(text)) return;
            LanSession.Broadcast("world.banner",JsonUtility.ToJson(new BannerNote{epoch=LanSession.RoomEpoch,text=text,seconds=seconds}));
        }
        /// A banner that arrived while this guest was still loading the room.
        internal static bool PendingBanner(out string text,out float seconds)
        {
            text=null; seconds=0f;
            if (!Current || LanSession.IsHost || Current.bannerEpoch!=LanSession.RoomEpoch || Time.unscaledTime>=Current.bannerUntil) return false;
            text=Current.bannerText; seconds=Current.bannerUntil-Time.unscaledTime;
            return true;
        }
        /// A click on the HUD's skill row: sent like a number key, so the host casts it for this seat.
        internal static void PressHudSlot(int slot)
        {
            // only while this seat's input is live: a click during loading or a story card is not replayed later
            if (Current && Current.Playing && !StoryVisible && slot>=0 && slot<PracticeSkillBook.Slots) Current.hudSlot=slot;
        }
        public static bool StoryVisible => Ready && (LanSession.IsHost ? Current.level.Story && Current.level.Story.Showing : Current.remote != null && Current.remote.storyIndex>=0);
        public static PlayerController ForSeat(int seat) => HostWorld && Valid(seat) ? Current.players[seat] : null;
        /// How high a seat's hero stands on something (a car's cockpit), for prompts drawn above its head.
        public static float SeatLift(int seat)
        {
            if(!Ready || !Valid(seat))return 0f;
            var p=ForSeat(seat);
            if(p)return p.Body.seatLift;
            return Current.seatFrames[seat]?.seatLift ?? 0f;
        }
        public static bool TrySeatState(int seat,out Vector3 xyz,out int hp,out int ammo)
        {
            xyz=default;hp=ammo=0;
            if(!Ready || !Valid(seat))return false;
            var p=ForSeat(seat);
            if(p) {xyz=new Vector3(p.X,p.Depth,p.Body.height);hp=p.Hp;ammo=p.Ammo;return true;}
            var f=Current.seatFrames[seat];if(f==null)return false;
            xyz=new Vector3(f.x,f.d,f.h);hp=f.hp;ammo=f.ammo;return true;
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        InputData testFrame;
        public static void TestInput(Vector2 movement,bool fire=false,bool help=false,bool jump=false,bool hop=false,bool melee=false,int page=-1,int slot=-1,bool fireTap=false,
            int chord=-1,bool meleeHeld=false)
        {
            if(!Current)return;
            Current.testFrame=new InputData{epoch=LanSession.RoomEpoch,x=movement.x,d=movement.y,fire=fire,firePress=fireTap,help=help,jump=jump,hop=hop,melee=melee,page=page,slot=slot,
                chord=chord,meleeHeld=meleeHeld};
        }
        /// The animation clip this machine draws for the seat's hero: the host's own hero, or a guest's copy of it.
        public static string TestSeatClip(int seat)
        {
            if(!Current || !Valid(seat))return null;
            if(ForSeat(seat) is { } hero)return hero.View && hero.View.clip ? hero.View.clip.id : null;
            foreach(var r in Current.replicas.Values)
                if(r.actor!=null && r.actor.seat==seat)return r.view && r.view.clip ? r.view.clip.id : null;
            return null;
        }
        /// Whether this machine draws the seat's hero itself (not while a car or a form hides it) and its floor shadow;
        /// null without a hero.
        public static (bool hero,bool shadow)? TestSeatDrawn(int seat)
        {
            if(!Current || !Valid(seat))return null;
            LayeredCharacterView view=null;Transform shadow=null;
            if(ForSeat(seat) is { } hero){view=hero.View;shadow=hero.Body.shadow;}
            else foreach(var r in Current.replicas.Values)
                if(r.actor!=null && r.actor.seat==seat){view=r.view;shadow=r.body.shadow;}
            if(!view)return null;
            var body=view.transform.Find("Body");
            return (body && body.TryGetComponent<SpriteRenderer>(out var drawn) && Seen(drawn),
                shadow && shadow.TryGetComponent<SpriteRenderer>(out var floor) && Seen(floor));
        }
        /// A renderer that puts something on this machine's screen.
        public static bool Seen(SpriteRenderer sr) =>
            sr && sr.enabled && sr.gameObject.activeInHierarchy && sr.sprite && !sr.forceRenderingOff && sr.color.a>.02f;
        /// The shared pictures on this machine's screen, each with the name it travels under: on the host those it
        /// sends to the guests (LanVisual), on a guest its copies of them.
        public static void TestSharedSprites(List<(SpriteRenderer sr,string name)> into)
        {
            into.Clear();
            if(!Current)return;
            if(LanSession.IsHost)
            {
                foreach(var mark in LanVisual.Active)
                    if(mark)foreach(var sr in mark.Sprites)if(Seen(sr))into.Add((sr,LanVisual.Key(sr.sprite)));
            }
            else foreach(var r in Current.replicas.Values)
                if(r.sprite!=null && Seen(r.sr))into.Add((r.sr,r.sprite.sprite));
        }
        float testLead=-1f;
        bool testHeld;
        /// A guest's own hero, as last drawn: how far from the host's position this machine drew it (it walks its copy
        /// ahead of the host's answer), and whether the host had said the hero is held where it stands or is in a move;
        /// null before it is drawn.
        public static (float lead,bool held)? TestOwnLead() =>
            Current && !LanSession.IsHost && Current.testLead>=0f ? (Current.testLead,Current.testHeld) : null;
        public static void TestConfirmStory()
        {
            if(!StoryVisible)return;
            if(LanSession.IsHost)Current.confirmed[0]=true;
            else LanSession.SendHost("world.story",JsonUtility.ToJson(new Stamp{epoch=LanSession.RoomEpoch,index=Current.remote.storyIndex}));
        }
#endif

        int Entity(Component c)
        {
            if(!ids.TryGetValue(c,out int id)){id=++nextEntity;ids.Add(c,id);}
            return id;
        }
        internal float ViewX => Focus()?.x ?? -6;
        internal float ViewFacing => Mathf.Sign(Focus()?.sx ?? 1f);
        internal float ViewDepth => Focus()?.d ?? DepthBody.Stretch(1.2f);   // the camera follows this machine's hero in depth too
        ActorFrame Focus()
        {
            var f=SeatFrame(LanSession.LocalSeat);
            if(f!=null && f.hp>0)return f;
            for(int i=0;i<4;i++)if(Online(i) && SeatFrame(i) is ActorFrame mate && mate.hp>0)return mate;
            return f;
        }
        ActorFrame SeatFrame(int seat) => Valid(seat) ? seatFrames[seat] : null;

        /// What the HUD's teammate rows show of a seat: its hero, health and where it stands (the host's own frames, or
        /// the latest snapshot on guests). False until the seat's hero is in the room.
        internal static bool SeatStatus(int seat, out int character, out int hp, out int maxHp, out float x)
        {
            character = -1; hp = maxHp = 0; x = 0f;
            var f = Current ? Current.SeatFrame(seat) : null;
            if (f == null) return false;
            character = f.character; hp = f.hp; maxHp = f.maxHp; x = f.x;
            return true;
        }

        void PublishSnapshot(int tick)
        {
            if(!LanSession.IsHost || !baseline)return;
            var story=level.Story;
            bool telling=story && story.Showing;
            var room=new LanRoomState{epoch=LanSession.RoomEpoch,tick=tick,room=level.CurrentRoom,label=level.RoomLabel,playing=Playing,
                cleared=level.Cleared,wipe=wipe,wave=level.Wave,enemies=level.EnemiesAlive,storyIndex=telling ? story.Shown : -1,
                fade=story ? story.FadeAlpha : 0f};
            if(telling)
            {
                room.page=story.CurrentPage?.Key ?? "";
                var waiting=new List<string>();
                if(story.CurrentPage!=null)
                    foreach(var slot in LanSession.Slots)if(slot!=null&&slot.online&&!confirmed[slot.seat])waiting.Add(slot.name);
                room.confirm=string.Join("、",waiting);
                story.SetWaiting(room.confirm);
            }
            remote=room;
            string key=room.epoch+"/"+room.storyIndex+"/"+room.confirm+"/"+Mathf.RoundToInt(room.fade*12);
            if(storyKey!=key || Time.unscaledTime>=storySendAt)
            {
                LanSession.Broadcast("world.phase",JsonUtility.ToJson(room));storyKey=key;storySendAt=Time.unscaledTime+.45f;
            }
            foreach(var body in DepthBody.All)
            {
                if(!body || !body.TryGetComponent<LayeredCharacterView>(out var view) || !view.clip)continue;
                var tr=body.transform;
                bool castChanged=false;
                var f=new ActorFrame{epoch=room.epoch,tick=tick,id=Entity(body),clip=view.clip.id,frame=view.frame,
                    x=body.x,d=body.depth,h=body.height,seatLift=body.seatLift,sx=tr.localScale.x,sy=tr.localScale.y,angle=tr.eulerAngles.z,
                    tint=view.tint,flash=view.flash,weapon=view.weapon?view.weapon.id:null,armed=view.showWeapon,kick=view.kickNear};
                if(body.TryGetComponent<PlayerController>(out var p))
                {
                    f.seat=p.LanSeat;if(!Valid(f.seat))continue;
                    PublishVehicleAim(p,tick);
                    if(RhinoMachines.HidesActor(p)) f.tint.a=0;
                    f.concealed=p.Kit!=null && p.Kit.Concealed;
                    f.hp=p.Hp;f.maxHp=p.maxHp;f.humanHp=p.PreservedHumanHp;f.ammo=p.Ammo;f.character=p.CharIndex;f.state=(int)p.State; f.shots=p.ShotsFired;
                    f.rigShotSerial = p.LastRigShotSerial;
                    var previous=seatFrames[f.seat];
                    f.castSerial=p.CastSerial; f.castId=p.CastingGuideId;
                    f.castTotal=p.CastDuration; f.castLeft=p.CastRemaining; f.command=p.CastCommandMotion;
                    if (f.castTotal<=0f && p.LastSkill!=null && p.CompletedCastSerial==f.castSerial && f.castSerial>0)
                    {
                        if (previous!=null && previous.castSerial==f.castSerial && previous.castTotal<=0f)
                            f.castId=previous.castId;
                        else if (SkillCastTimings.Duration(p.Def.id,p.LastSkill)<=0f)
                            f.castId=SkillCastTimings.GuideId(p.Def.id,p.LastSkill);
                    }
                    castChanged=previous!=null && (previous.castSerial!=f.castSerial || previous.castId!=f.castId || previous.command!=f.command);
                    var meter=p.Meter; f.meterHeight=p.MeterHeight;
                    f.lamps=meter.lamps;f.spent=meter.spent;f.lit=meter.lit;f.lampColor=(int)meter.color;f.goldLamps=meter.gold;
                    f.readyGold=meter.readyGold;f.meterWarning=meter.warning;
                    f.evasionFrame=p.EvasionFrame; f.evasionFps=p.EvasionFramesPerSecond;
                    f.farHandNext=p.NextThrowFarHand;
                    f.brawler=p.Brawler;
                    // in a form the guest does not run ahead of the host either (its shadow stays under the form), nor
                    // while the kit has her for an aim or a move of its own (雅美's 落点 and hops, 热烈's 杖挑 and 阳掌)
                    f.skillBusy=RhinoStrikes.Busy(p) || f.concealed || (p.Kit!=null && p.Kit.OccupiesControls) ||
                        (p.Kit is BuckKit form && form.Combat && form.Combat.Pose(out _, out _));
                    f.rooted=p.Rooted;
                    f.charge=p.RangedChargeProgress; f.power=p.LastRangedPower;
                    f.airShot=p.LastShotAirborne;
                    if (f.airShot) { f.airMuzzle=p.LastAirMuzzle; f.airAngle=p.LastAirShotAngle; }
                    else { f.groundMuzzle=p.LastGroundMuzzle; f.groundFacing=p.LastGroundFacing; }
                    seatFrames[f.seat]=f;
                }
                else if(body.TryGetComponent<Enemy>(out var enemy))
                {
                    f.hp=enemy.hp;f.maxHp=enemy.maxHp;f.shadow=enemy.ShadowWidth;
                    if(enemy.isBoss)
                    {
                        f.poise=Mathf.Clamp01(enemy.Poise/(float)Mathf.Max(1,enemy.poiseMax));
                        f.enraged=enemy.Enraged; f.down=enemy.State==EnemyState.Down; f.move=enemy.CurrentMoveName;
                    }
                    if(enemy.isBoss)f.boss=enemy.Name;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    LanPlaytest.TraceEnemy(level.Node.kind, f.epoch, f.tick, f.id, enemy.isBoss, enemy.State == EnemyState.Chase,
                        f.x, f.d, f.sx, body.x, body.depth, tr.localScale.x);
#endif
                    PublishSprite(enemy.Telegraph,tick);
                }
                else if (body.TryGetComponent<NpcIdle>(out var npc)) f.npc = npc.Role;
                LanSession.Broadcast("world.actor",JsonUtility.ToJson(f),castChanged);
            }
            foreach(var mark in LanVisual.Active)
                if(mark)foreach(var sr in mark.Sprites)if(sr && sr.enabled && sr.gameObject.activeInHierarchy)PublishSprite(sr,tick);
            if(Time.unscaledTime<hudAt)return;
            hudAt=Time.unscaledTime+.22f;
            for(int i=0;i<4;i++)
            {
                var p=players[i];if(!p || !Online(i))continue;
                var run=RunState.For(p);
                var h=new SeatHud {epoch=room.epoch,seat=i,hp=p.Hp,maxHp=p.maxHp,humanHp=p.PreservedHumanHp,slot=p.padSlot,
                    rescueSeat=rescueTarget[i],rescue=rescueTime[i],vehicleHint=VehicleHint(p),notice=notices[i],noticeSeq=noticeSeqs[i]};
                int count=PracticeSkillBook.Slots;
                h.skillNames=new string[count]; h.skillIds=new string[count]; h.guideIds=new string[count];
                h.cooldowns=new float[count]; h.cooldownLengths=new float[count]; h.rearm=new bool[count]; h.passive=new bool[count];
                var full=DeveloperStudyRoom ? p.PracticeBook : null;
                h.fullBook=full!=null;
                for (int n=0;n<count;n++)
                {
                    Skill sk;
                    if (full!=null)
                    {
                        var c=full.At(n); if (c==null) continue;
                        sk=c.skill; h.skillNames[n]=c.name; h.guideIds[n]=c.id;
                    }
                    else if (SkillLoadout.Unlearned(p,n) is string locked)
                    {   // still to learn: a guide ID without a live skill draws greyed
                        h.guideIds[n]=locked; h.skillNames[n]=PracticeSkillBook.Name(locked);
                        continue;
                    }
                    else
                    {
                        sk=p.Skills!=null && n<p.Skills.Count ? p.Skills[n] : null;
                        if (sk==null) continue;
                        h.skillNames[n]=sk.name; h.guideIds[n]=SkillCastTimings.GuideId(p.Def.id,sk);
                    }
                    if (sk==null) continue;
                    h.skillIds[n]=sk.id; h.passive[n]=sk.passive;
                    h.cooldowns[n]=sk.CooldownLeft; h.cooldownLengths[n]=sk.EffectiveCooldown;
                    h.rearm[n]=RhinoMachines.CanAimDetonation(p,h.guideIds[n]);
                    if (sk==p.LastSkill) h.lastSlot=n;
                }
                meters[i]=h;
                if(i==0)hudBuiltAt=Time.time;
                if(i!=0)LanSession.SendSeat(i,"world.hud",JsonUtility.ToJson(h));
            }
            if(tick%120==0)
            {
                var gone=new List<Component>();foreach(var pair in ids)if(!pair.Key)gone.Add(pair.Key);
                foreach(var keyToRemove in gone)ids.Remove(keyToRemove);
            }
        }

        void SendHit(HitEvent hit)
        {
            if (!Playing || sceneLeaving || hit.target == null || hit.damage <= 0) return;
            var visual = new HitVisual
            {
                epoch = LanSession.RoomEpoch, point = hit.point, value = hit.damage,
                victim = hit.target is PlayerController player ? player.LanSeat : -1,
                direction = hit.meleeStyle != MeleeStyle.None && hit.hitDirection != 0 ? hit.hitDirection :
                    (hit.attacker == null || hit.attacker.X <= hit.target.X ? 1f : -1f),
                meleeStyle = hit.meleeStyle, meleeHeavy = hit.meleeFinisher || hit.crit,
                chargePower = hit.chargePower, chargeAccent = hit.chargeAccent, rhinoCell = hit.rhinoCell, element = hit.element,
                crit = hit.crit, lethal = hit.killed, tick = hit.source == DamageSource.Status
            };
            LanSession.Broadcast("world.hit", JsonUtility.ToJson(visual), false);
        }

        void ShowHit(HitVisual hit)
        {
            if (hit.epoch != LanSession.RoomEpoch || Mathf.Abs(hit.point.x-ViewX) > 11f) return;
            if (!hit.tick) GameAudio.HitSound(hit.victim >= 0, hit.point.x, hit.chargePower, hit.chargeAccent, hit.rhinoCell);
            DamageNumbers.Show(hit.point + Vector3.up * .55f, hit.value, hit.crit, hit.crit);
            if (!hit.tick) Fx.Impact(hit.point, Vector2.right * hit.direction, hit.crit || hit.lethal, 1300,
                hit.meleeStyle, hit.meleeHeavy, hit.chargePower, hit.chargeAccent, hit.rhinoCell, hit.element, hit.crit);
            if (hit.victim == LanSession.LocalSeat)
            {
                GameFeel.Shake(hit.lethal ? .23f : .14f, .14f);
                if (hit.lethal) GameFeel.Blur(.15f);
            }
        }

        internal static void EndAttackWarning(SpriteRenderer sr)
        {
            if (!HostWorld || Current.sceneLeaving || !Current.ids.TryGetValue(sr, out int id)) return;
            var end = new SpriteFrame { epoch = LanSession.RoomEpoch, tick = Current.snapshotTick, id = id };
            LanSession.Broadcast("world.warningEnd", JsonUtility.ToJson(end));
        }

        void PublishSprite(SpriteRenderer sr,int tick)
        {
            if(!sr || !sr.sprite || !sr.enabled || sr.forceRenderingOff)return;
            var tr=sr.transform;var s=tr.lossyScale;
            string shader=sr.sharedMaterial ? sr.sharedMaterial.shader.name : null;
            var f=new SpriteFrame{epoch=LanSession.RoomEpoch,tick=tick,id=Entity(sr),sprite=LanVisual.Key(sr.sprite),
                x=tr.position.x,y=tr.position.y,sx=sr.flipX ? -s.x : s.x,sy=sr.flipY ? -s.y : s.y,
                angle=tr.eulerAngles.z,color=sr.color,order=sr.sortingOrder,
                additive=shader=="Scholay/SkillFxAdditive",lit=shader=="Scholay/SpriteFlash"};
            LanSession.Broadcast("world.sprite",JsonUtility.ToJson(f),false);
        }
        void ReceiveSnapshot(string kind,string json)
        {
            if (ReceiveVehicleVisual(kind,json)) return;
            if (kind == "world.light")
            {
                var pulse = JsonUtility.FromJson<LightPulse>(json);
                if (pulse.epoch == LanSession.RoomEpoch && !sceneLeaving)
                    SkillFx.Flash(pulse.point, pulse.tint, pulse.radius, pulse.intensity, pulse.seconds, peakAt: pulse.peakAt);
                return;
            }
            if (kind == "world.hit") { ShowHit(JsonUtility.FromJson<HitVisual>(json)); return; }
            if (kind == "world.meleeswing")
            {
                var swing = JsonUtility.FromJson<MeleeFx.Swing>(json);
                if (swing.epoch == LanSession.RoomEpoch && Mathf.Abs(swing.point.x - ViewX) <= 11f)
                    MeleeFx.DrawSwing(swing);
                return;
            }
            if (kind == "world.cancelghost")
            {
                var pose = JsonUtility.FromJson<GhostFade.Pose>(json);
                if (pose.epoch == LanSession.RoomEpoch && !string.IsNullOrEmpty(pose.clip))
                    GhostFade.SpawnPose(pose, level.assets.Clip(pose.clip), level.assets.Weapon(pose.weapon), level.assets.holds);
                return;
            }
            if(kind=="world.phase")
            {
                var f=JsonUtility.FromJson<LanRoomState>(json);
                if(f.epoch!=LanSession.RoomEpoch || (remote!=null && f.tick<=remote.tick))return;
                if(f.cleared && (remote==null || !remote.cleared))level.SetReplicaExit(remote != null);
                level.SetReplicaWave(f.wave);
                remote=f;Playing=f.playing;return;
            }
            if(kind=="world.banner")
            {
                var b=JsonUtility.FromJson<BannerNote>(json);
                if(b==null || string.IsNullOrEmpty(b.text) || b.text.Length>200)return;
                bannerText=b.text; bannerEpoch=b.epoch; bannerUntil=Time.unscaledTime+Mathf.Clamp(b.seconds,0f,999f);
                if(b.epoch==LanSession.RoomEpoch) level.Announce(b.text,b.seconds);
                return;
            }
            if(kind=="world.hud")
            {
                var h=JsonUtility.FromJson<SeatHud>(json);
                if(h.epoch==LanSession.RoomEpoch && Valid(h.seat))
                {meters[h.seat]=h; if(h.seat==LanSession.LocalSeat) hudReceivedAt=Time.time;}
                return;
            }
            if(kind=="world.actor")
            {
                var f=JsonUtility.FromJson<ActorFrame>(json);if(f.epoch!=LanSession.RoomEpoch)return;
                if(!replicas.TryGetValue(f.id,out var r))
                {
                    var go=new GameObject("LAN actor");go.transform.SetParent(transform,false);
                    r=new Replica{go=go,body=go.AddComponent<DepthBody>(),view=go.AddComponent<LayeredCharacterView>()};
                    r.body.shadow=WorldUtil.Shadow(go.transform,f.shadow>0f ? f.shadow : .7f);r.view.holds=level.assets.holds;r.view.SetMaterial(level.assets.flashMaterial);
                    if (f.npc != Resident.None)
                    {
                        r.resident = go.AddComponent<NpcIdle>();
                        r.resident.Role = f.npc;
                        string prefix = f.clip.Substring(0, f.clip.LastIndexOf('-') + 1);
                        r.resident.Init(r.view, level.assets.Clip(prefix + "idle"), r.body, level.assets.Clip(prefix + "talk"), replica: true);
                    }
                    replicas.Add(f.id,r);
                }
                if(r.actor!=null && f.tick<=r.actor.tick)return;
                if (r.actor != null && Valid(f.seat))
                {
                    bool fired = f.shots > r.actor.shots;
                    bool rigShot = f.shots == f.rigShotSerial;
                    if (fired && !rigShot && f.power > 1f)
                        ChargeFeedback.Release(f.airShot ? f.airMuzzle : f.groundMuzzle, f.airShot ? f.airAngle : f.groundFacing > 0 ? 0f : 180f, f.power, r.body.SortingOrder + 10,
                            ChargeFeedback.HeroAt(f.character));
                    if (fired && (rigShot || !f.brawler))
                    {
                        GameAudio.Shot(f.character, f.x);
                        // The rig's own PixelLab muzzle flash arrives as a replicated sprite.
                        if (!rigShot && CharacterDef.Roster[f.character].blunderbuss)
                        {
                            if (f.airShot) Fx.MuzzleFlash(f.airMuzzle, f.airAngle, r.body.SortingOrder + 10);
                            else if (f.groundFacing != 0)
                            {
                                Fx.MuzzleFlash(f.groundMuzzle, f.groundFacing > 0 ? 0f : 180f, r.body.SortingOrder + 10, 1.6f);
                                Fx.Smoke(f.groundMuzzle, f.groundFacing, r.body.SortingOrder + 9, 1f);
                            }
                            else if (f.seat != LanSession.LocalSeat) Muzzle(f);
                        }
                    }
                    if (r.actor.hp <= 0 && f.hp > 0) GameAudio.At(GameAudio.Cue.Revive, f.x);
                }
                var end=new Vector3(f.x,f.d,f.h);
                r.start=r.actor==null ? end : new Vector3(r.body.x,r.body.depth,r.body.height);
                if((end-r.start).sqrMagnitude>9f)r.start=end;
                // the same bar filling further fills smoothly until the next snapshot; anything else starts where it is
                r.previousLit = r.actor != null && r.actor.lamps == f.lamps && r.actor.spent == f.spent && r.actor.lampColor == f.lampColor && r.actor.lit <= f.lit ? r.actor.lit : f.lit;
                var previous=r.actor;
                r.end=end;r.arrival=Time.unscaledTime;r.actor=f;
                r.body.seatLift=f.seatLift;
                if(Valid(f.seat))seatFrames[f.seat]=f;
                r.poseBeforePrediction=null;
                if (!r.resident || !r.resident.Talking) { r.view.clip=level.assets.Clip(f.clip); r.view.frame=f.frame; }
                r.view.weapon=string.IsNullOrEmpty(f.weapon)?null:level.assets.Weapon(f.weapon);
                if (Valid(f.seat))
                {
                    r.view.SetCharge(f.charge, ChargeFeedback.HeroAt(f.character));
                    bool hidden = f.tint.a <= 0f || f.concealed;   // seated in a car, or a form stands in for her
                    if (r.hidden != hidden)
                    {
                        r.hidden = hidden;
                        foreach(var part in r.view.GetComponentsInChildren<SpriteRenderer>(true))
                            part.forceRenderingOff = hidden;
                    }
                }
                if (Valid(f.seat) && r.body.shadow && r.body.shadow.TryGetComponent<SpriteRenderer>(out var floorShadow))
                    floorShadow.forceRenderingOff = f.tint.a <= 0f || f.seatLift > .05f;   // in a car, seated or standing: no floor shadow
                r.view.showWeapon=f.armed;r.view.kickNear=r.view.kickFar=f.kick;r.view.flash=f.flash;r.view.tint=f.tint;
                r.go.transform.localScale=new Vector3(f.sx,f.sy,1);
                r.go.transform.rotation=Quaternion.Euler(0,0,f.angle);
                if (Valid(f.seat) && (previous==null || previous.castSerial!=f.castSerial || previous.castId!=f.castId))
                {
                    if (previous!=null && previous.castTotal>0f) SkillCastPresentation.End(r.view);
                    // A fresh replica may join a channel midway; an old instant cast has already finished.
                    if (f.hp>0 && !string.IsNullOrEmpty(f.castId) && (f.castTotal>0f || previous!=null && previous.castSerial!=f.castSerial))
                        SkillCastPresentation.Begin(r.view,level.assets,CharacterDef.Roster[f.character].id,f.castId,
                            f.castTotal,Mathf.Clamp(f.castTotal-f.castLeft,0f,f.castTotal));
                }
                return;
            }
            if (kind == "world.warningEnd")
            {
                var end = JsonUtility.FromJson<SpriteFrame>(json);
                if (end.epoch != LanSession.RoomEpoch) return;
                if (endedWarnings.TryGetValue(end.id, out int last) && last >= end.tick) return;
                endedWarnings[end.id] = end.tick;
                if (replicas.TryGetValue(end.id, out var old) && old.sprite != null && old.sprite.tick <= end.tick)
                {
                    old.go.SetActive(false); Destroy(old.go); replicas.Remove(end.id);
                }
                return;
            }
            if(kind=="world.sprite")
            {
                var f=JsonUtility.FromJson<SpriteFrame>(json);if(f.epoch!=LanSession.RoomEpoch)return;
                if (endedWarnings.TryGetValue(f.id, out int last) && f.tick <= last) return;
                if(!replicas.TryGetValue(f.id,out var r))
                {
                    var go=new GameObject("LAN effect");go.transform.SetParent(transform,false);
                    r=new Replica{go=go,sr=go.AddComponent<SpriteRenderer>()};replicas.Add(f.id,r);
                    if (f.additive && FxClip.Additive) r.sr.sharedMaterial = FxClip.Additive;
                    // summons and pets stand in the room light on the host (ActorLighting): here too
                    else if (f.lit && ActorLighting.SharedMaterial) r.sr.sharedMaterial = ActorLighting.SharedMaterial;
                }
                if(r.sprite!=null && f.tick<=r.sprite.tick)return;
                r.end=new Vector3(f.x,f.y,0);
                bool turn=r.sprite!=null && (f.sx<0)!=(r.sprite.sx<0) &&
                    (f.sprite.StartsWith("rhino-seat-head-",StringComparison.Ordinal) ||
                     f.sprite.StartsWith("rhino-ride-",StringComparison.Ordinal));
                // The sill and its occupants mirror together. Do not slide a face through the other windows.
                bool warning = AttackFootprint.IsMarker(f.sprite);
                if(r.sprite==null || turn || warning) r.go.transform.position=r.end;
                r.start=r.go.transform.position;
                r.arrival=Time.unscaledTime;r.sprite=f;
                r.sr.sprite=LanVisual.Resolve(f.sprite);
                r.sr.sortingOrder=f.order;r.sr.color=f.color;r.go.transform.localScale=new Vector3(f.sx,f.sy,1);
                r.go.transform.rotation=Quaternion.Euler(0,0,f.angle);
                if (warning) AttackFootprint.StyleReplica(r.sr, f.sprite);
            }
        }
        /// Guests: show the host's story page and fade on this screen's StoryCard.
        void SyncStory()
        {
            if(!level.Story)return;
            bool telling=remote!=null && remote.storyIndex>=0;
            level.Story.ShowRemote(telling ? remote.page : null, telling ? remote.confirm : null);
            level.Story.SetFade(remote?.fade ?? 0f);
        }

        void RenderReplicas()
        {
            expired.Clear();
            foreach(var entry in replicas)
            {
                var r=entry.Value;
                float age=Time.unscaledTime-r.arrival;
                if(age>(r.actor!=null ? 1.5f : .23f)){expired.Add(entry.Key);continue;}
                var pos=Vector3.Lerp(r.start,r.end, Mathf.Clamp01(age/.067f));
                if(r.body)
                {
                    if (r.poseBeforePrediction)
                    {
                        r.view.clip = r.poseBeforePrediction;
                        r.view.frame = r.actor.frame;
                        r.view.showWeapon = r.actor.armed;
                        r.go.transform.localScale = new Vector3(r.actor.sx, r.actor.sy, 1f);
                        r.poseBeforePrediction = null;
                    }
                    // Draw the intervening dodge poses locally between authoritative snapshots.
                    if (r.actor.evasionFps > 0 && r.view.clip && r.view.clip.FrameCount > 0)
                    {
                        int count = r.view.clip.FrameCount;
                        float frame = r.actor.evasionFrame + age * r.actor.evasionFps;
                        r.view.frame = r.actor.state == (int)PlayerState.Air
                            ? PlayerController.BackHopFrame(frame / count, count)
                            : Mathf.Min((int)frame, count - 1);
                    }
                    if(r.actor.seat==LanSession.LocalSeat && r.actor.hp>0 && !r.actor.skillBusy && (r.actor.state==(int)PlayerState.Free || r.actor.state==(int)PlayerState.Attack))
                    {
                        // Only anticipate presentation. Bound the lead; damage, ammunition, dodges and loot remain authoritative.
                        // A hero the host holds in place (接招, standing in the 老爷车, the bow drawn) is not walked ahead.
                        if(!r.actor.rooted)
                        {
                            float lead=Mathf.Min(age+.025f,.09f);
                            pos.x=Mathf.Clamp(pos.x+localMove.x*CharacterDef.Roster[r.actor.character].walkSpeed*lead,LevelDirector.PlayerMinX,LevelDirector.PlayerMaxX);
                            pos.y+=localMove.y*2.6f*lead;
                        }
                        if(Time.unscaledTime<firePredictionUntil && r.actor.state==(int)PlayerState.Free)
                        {
                            var def=CharacterDef.Roster[r.actor.character];
                            string gun = def.id + "-" + def.weaponId;
                            if (!string.IsNullOrEmpty(r.actor.weapon) || def.ThrowsBall)
                            {
                                var clip = def.ThrowsBall   // 打铁花: the bat swings (they all wind up from the same pose)
                                    ? level.assets.Clip(gun + (localMove.sqrMagnitude > .04f ? "-bat-walk-hit" : "-bat-sweep"), gun + "-shoot")
                                    : localMove.sqrMagnitude > .04f ? level.assets.Clip(gun + "-walk-fire", gun + "-shoot", def.id + "-" + def.shootClip) : level.assets.Clip(gun + "-shoot", def.id + "-" + def.shootClip);
                                if (def.ThrowsBall && r.actor.farHandNext && clip)
                                    clip = level.assets.Clip(clip.id + "-far", clip.id);
                                if (clip)
                                {
                                    r.poseBeforePrediction = r.view.clip;
                                    r.view.clip = clip;
                                    r.view.frame = 0;
                                    r.view.showWeapon = true;
                                    if (Mathf.Abs(localMove.x) > .2f)
                                    {
                                        var size = r.go.transform.localScale;
                                        size.x = Mathf.Abs(size.x) * Mathf.Sign(localMove.x);
                                        r.go.transform.localScale = size;
                                    }
                                }
                            }
                        }
                    }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    if(r.actor.seat==LanSession.LocalSeat)
                    {
                        var told=Vector3.Lerp(r.start,r.end, Mathf.Clamp01(age/.067f));
                        testLead=new Vector2(pos.x-told.x,pos.y-told.y).magnitude;
                        testHeld=r.actor.rooted || r.actor.skillBusy;
                    }
#endif
                    r.body.x=pos.x;r.body.depth=pos.y;r.body.height=pos.z;r.body.Sync();r.view.sortingOrder=r.body.SortingOrder;
                    if (Valid(r.actor.seat))
                    {
                        var frame = r.actor;
                        if (frame.hp > 0 && Online(frame.seat))
                        {
                            float blend = Mathf.Clamp01(age / .067f);
                            var reading = new MeterReading { lamps = frame.lamps, spent = frame.spent, lit = Mathf.Lerp(r.previousLit, frame.lit, blend),
                                color = (MeterLamp)frame.lampColor, readyGold = frame.readyGold, gold = frame.goldLamps, warning = frame.meterWarning, command = frame.command };
                            // a wind-up's lamp runs on between snapshots, as it does on the host
                            if (!string.IsNullOrEmpty(frame.castId) && frame.castTotal>0f && frame.lamps==1 && reading.color==MeterLamp.Cyan)
                                reading.lit=Mathf.Clamp01(1f-(frame.castLeft-Mathf.Min(age,.18f))/frame.castTotal);
                            float head = frame.meterHeight > 0 ? frame.meterHeight : 2.2f;
                            DamageNumbers.ActionMeter(frame.seat, r.body.GroundPoint + Vector3.up * (r.body.height + r.body.seatLift + head), reading);
                        }
                        else DamageNumbers.HideActionMeter(frame.seat);
                    }
                }
                else r.go.transform.position=pos;
            }
            foreach(int id in expired)
            {
                var r=replicas[id];
                if(r.actor!=null && Valid(r.actor.seat) && ReferenceEquals(seatFrames[r.actor.seat],r.actor))
                {
                    DamageNumbers.HideActionMeter(r.actor.seat);
                    VehicleDetonationPreview.Hide(r.actor.seat);
                    seatFrames[r.actor.seat]=null;
                }
                if (r.body && r.body.shadow) Destroy(r.body.shadow.gameObject);
                Destroy(r.go);replicas.Remove(id);
            }
        }
        void Anticipate(InputData d)
        {
            var f=SeatFrame(LanSession.LocalSeat);
            if(!d.firePress || f==null || f.brawler || f.hp<=0 || f.ammo==0 || f.castTotal>0f || Time.unscaledTime<anticipationAt)return;
            if (f.state != (int)PlayerState.Free && f.state != (int)PlayerState.Attack) return;
            var def=CharacterDef.Roster[f.character];
            if (string.IsNullOrEmpty(f.weapon) && !def.ThrowsBall) return;
            anticipationAt=Time.unscaledTime+def.fireInterval;
            firePredictionUntil=Time.unscaledTime+.07f;
            // Only predict the wind-up. The authoritative release carries sound and muzzle position.
        }

        void Muzzle(ActorFrame shooter)
        {
            if (!replicas.TryGetValue(shooter.id, out var replica) || !replica.body || !replica.view.clip) return;
            float facing = Mathf.Sign(shooter.sx);
            Vector3 muzzle = replica.view.MuzzleWorld() ?? replica.body.GroundPoint + new Vector3(facing * .7f, shooter.h + .65f);
            Fx.MuzzleFlash(muzzle, facing >= 0f ? 0f : 180f, replica.body.SortingOrder + 10);
        }

        static Font hudFont;
        internal static Font HudFont => hudFont ? hudFont : (hudFont = UiSkin.SystemFont(18));

        GUIStyle hudLabel;
        float hudBuiltAt;
        readonly string[] notices = new string[4];
        readonly int[] noticeSeqs = new int[4];

        void Panel(Rect rect, string value)
        {
            var color = GUI.color;
            GUI.color = new Color(.06f,.10f,.10f,.88f);
            GUI.DrawTexture(rect,Texture2D.whiteTexture);
            GUI.color = color;
            if (hudLabel == null)
                hudLabel = new GUIStyle(GUI.skin.label) {
                    font = HudFont, fontSize = 16, alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(10, 8, 0, 0), wordWrap = false
                };
            hudLabel.normal.textColor = Color.white;
            GUI.Label(rect,value,hudLabel);
        }

        void OnGUI()
        {
            if(!started || sceneLeaving || !LanSession.Active || LanMenu.BlocksInput)return;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
            var old=GUI.matrix;GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            float w=Screen.width/scale,h=Screen.height/scale;
            Font previousFont=GUI.skin.font; if (HudFont) GUI.skin.font=HudFont;
            if(!Playing){GUI.Box(new Rect((w-340)/2,32,340,40),"等待队友加载房间…");GUI.matrix=old;GUI.skin.font=previousFont;return;}
            // a story page draws itself (StoryCard on host and guests alike) and says who it waits for; the teammates'
            // health is in the HUD (LevelHud.UpdateTeam)
            if(!StoryVisible)
            {
                var own=meters[Mathf.Clamp(LanSession.LocalSeat,0,3)];
                bool down=false;foreach(var f in seatFrames)if(f!=null&&Online(f.seat)&&f.hp<=0)down=true;
                if(down)Panel(new Rect((w-500)/2,h-125,500,32),own!=null&&own.rescue>0?$"扶起 P{own.rescueSeat+1}  {own.rescue:0.0} / 2 秒":"靠近倒地队友，按住 E 或手柄 LT 两秒救援");
                if(remote?.wipe==true) Panel(new Rect((w-320)/2,h*.4f,320,42),"全队倒下 · 正在重整队伍");
            }
            GUI.skin.font=previousFont;
            GUI.matrix=old;
        }
    }
}
