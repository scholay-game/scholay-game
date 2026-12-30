using System.Linq;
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
            public int epoch,tick,id,seat=-1,character,frame,hp,maxHp,ammo,state,shots,rigShotSerial,ownShot=-1;
            public float ht;         // the host's time when it took the snapshot (LanSmoothing)
            public int ack;          // heroes: the last move (InputData.seq) of its seat the host has applied
            public float vx, vd;     // heroes: how fast a full direction walks it now, sideways and in depth (LanSmoothing)
            public string clip,weapon,boss;
            public string mag;       // heroes: the magazine hint (3b, MagazineHint.Code); empty when it shows nothing
            public int castSerial;
            public string castId, command;
            public int form,carrier;   // heroes: the shared picture that stands in for them and what carries them, for their shadow (LanWorld.Shades)
            public float castTotal, castLeft;
            public float x,d,h,seatLift,sx,sy,angle,kick,flash;
            public float cloak=1f;   // how much of the tint's alpha is a cloak: the shadow stays (LayeredCharacterView.cloak)
            public Color flashColor=Color.white;   // an enemy's red wind-up flash or enraged glow (coop34)
            public float charge=-1f, power;
            public float shield, rescue;   // a hero's shield, and how far teammates have helped it up (0-1), for the HUD
            public float second;   // a boss's second bar (猿骑士's horse), 0: none
            public int suit, suitHp, suitMax;   // Buck's armour: which one (0: none), its own health and full health
            public float poise=1f, shadow;   // enemies: boss poise left (0-1) and the ground shadow's width
            public bool enraged, down;       // boss bar: the same colour and labels as on the host
            public string move;
            public bool armed;
            // the bar over a hero's head as the host reads it (PlayerController.Meter, MeterReading); command is its glyphs
            public int lamps,spent,lampColor,goldLamps;
            public float lit;
            public bool readyGold,meterWarning,meterMelee;
            public float meterHeight;
            public bool airShot;
            public bool farHandNext;
            public bool brawler;
            public bool skillBusy;   // a move has the hero: its own guest neither walks its copy ahead nor draws a shot early
            public bool rooted;      // it stands where it is (PlayerController.Rooted): its own guest does not walk its copy ahead
            public bool bodyCharge;  // the form shows its charge itself (PlayerController.ChargeLook)
            public bool deck;        // up on 牛犀犀的公交车, walking about: its place now is rideX, rideD
            public float rideX, rideD;
            public bool riding;      // standing in one of 牛犀犀's cars: drawn at the same moment as the car, on its own guest too
            public bool concealed;   // a form stands in for the hero (CharacterKit.Concealed): not drawn, her shadow stays
            public Vector2 airMuzzle;
            public float airAngle;
            public Vector2 groundMuzzle;
            public float chargeLift;   // LayeredCharacterView.chargeLift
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
            public int by;   // seat + 1 of the hero it counts for; 0: nobody's, or a host that does not say
            public int foe;   // which enemy, for adding blows up; 0: not an enemy
            public Vector3 head;   // where its number goes
            public int took;   // what its number says
            public bool big, dummy;
            public bool boss;   // a boss was struck: bigger sparks (Fx.Impact)
            public MeleeStyle meleeStyle;
            public bool meleeHeavy;
            public float chargePower;
            public bool chargeAccent;
            public ChargeBurst chargeBurst;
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

        internal static int TestShakes { get; private set; }   // shakes sent (host) or felt (guest), for the co-op checks
        /// 手机震动 (Haptics): what a guest's hero did or took, worked out here, felt there. room: everyone feels it, from x.
        [Serializable] sealed class BuzzPulse { public int epoch, kind; public float scale, x; public bool room; }
        internal static void PassBuzz(int seat, Buzz kind, float scale)
        {
            if (!Current || !Current.Playing || Current.sceneLeaving) return;
            string word = JsonUtility.ToJson(new BuzzPulse { epoch = LanSession.RoomEpoch, kind = (int)kind, scale = scale });
            if (seat < 0) LanSession.Broadcast("world.buzz", word, false); else LanSession.SendSeat(seat, "world.buzz", word, false);
        }
        internal static void PassQuake(float x, float amount)
        {
            if (!Current || !Current.Playing || Current.sceneLeaving) return;
            LanSession.Broadcast("world.buzz", JsonUtility.ToJson(new BuzzPulse { epoch = LanSession.RoomEpoch, scale = amount, x = x, room = true }), false);
        }

        [Serializable] sealed class ShakePulse { public int epoch; public float amount, seconds; }

        /// A shake every machine feels (an air-drop crate coming down); the host shakes its own.
        internal static void ShareShake(float amount, float seconds)
        {
            if (!LanSession.IsHost || !Current || !Current.Playing || Current.sceneLeaving) return;
            TestShakes++;
            LanSession.Broadcast("world.shake", JsonUtility.ToJson(new ShakePulse { epoch = LanSession.RoomEpoch, amount = amount, seconds = seconds }));
        }

        [Serializable] sealed class SpriteFrame
        {
            public int epoch,tick,id,order; public string sprite;
            public float ht;   // the host's time when it took the snapshot (LanSmoothing)
            public float x,y,sx,sy,angle; public Color32 color;
            public bool additive, lit, puppet;   // the material: a glow added as light, an actor's that takes the room light, or 热烈's puppets'
        }
        [Serializable] sealed class LanRoomState
        {
            public int epoch,tick,wave,enemies,storyIndex=-1;
            public bool playing,cleared,wipe;
            // story: the row being acted ("1-1#14", "@stamp"; guests act it from their own script), the seats still to
            // confirm it, the screen fade, and the row of a scene that goes on while they walk (StoryStroll)
            public string room,label,page,confirm,talk;
            public float fade;
            public bool ladder; public float ladderX,ladderDepth;   // the way out of a won boss room (WayUp), also for whoever comes back late
        }
        /// One seat's skill row (SkillLoadout, keys 1-9) and health, built by the host for every seat.
        /// Host and guests draw their own HUD from it, so both see the same thing (LevelHud).
        [Serializable] internal sealed class SeatHud
        {
            public int epoch,seat,slot,hp,maxHp,rescueSeat,lastSlot=-1,noticeSeq;
            public string[] skillNames, skillIds, guideIds;   // a guide ID without a skill ID is a stage still to learn
            public float[] cooldowns, cooldownLengths;
            public bool[] rearm, passive;
            public bool fullBook;
            public bool locked;   // QuickCheats: the host keeps this seat's health locked
            public float rescue;
            public string vehicleHint,notice;
            public string[] statusIds, statusNumbers;   // what is on the hero, as its status cells show it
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
            internal SummonStride.Copy steps;   // a summon that sets its feet down by the ground it covers
            internal float arrival;
            internal float previousLit;
            internal bool hidden;
            internal Vector3 start,end;
            internal readonly Trail trail = new();
            internal readonly Trail lifts = new(), under = new();   // heroes: how high they are raised, and the deck they walk on
        }
        readonly Dictionary<Component,int> ids=new();
        readonly Dictionary<int,Replica> replicas=new();

        /// The checks (3b): the hint a seat's copy shows now, 'L'/'R' and the main affixes as the host codes them ("" if none).
        internal string ReplicaMagazine(int seat)
        {
            foreach (var r in replicas.Values)
                if (r.actor != null && r.actor.seat == seat && r.go && r.go.TryGetComponent<MagazineHint>(out var hint))
                    return hint.RemoteShown.Length == 0 ? "" : (r.actor.mag != null && r.actor.mag.Length > 0 ? r.actor.mag[0].ToString() : "") + hint.RemoteShown;
            return "";
        }

        /// The checks: the colour blocks a seat's copy draws now (MagazineHint.Blocks: 火 冰 电, 灰 for a round without one).
        internal string ReplicaBlocks(int seat)
        {
            foreach (var r in replicas.Values)
                if (r.actor != null && r.actor.seat == seat && r.go && r.go.TryGetComponent<MagazineHint>(out var hint)) return hint.Blocks;
            return "";
        }

        /// The checks (3b): the colours of the shared pictures this guest draws now.
        internal IEnumerable<Color> ReplicaColours()
        {
            foreach (var r in replicas.Values)
                if (r.sprite != null && r.sr && r.sr.enabled) yield return r.sr.color;
        }

        /// The checks: every replica's seat, clip and place.
        internal string DescribeReplicas()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var r in replicas.Values)
                if (r.actor != null) sb.Append($"[{r.actor.seat} {r.actor.clip} npc {r.actor.npc} at {r.body.x:0.0},{r.body.depth:0.0} live {(r.go && r.go.activeInHierarchy)}] ");
            return sb.ToString();
        }

        /// A guest's pictures of the heroes nobody plays (BystanderTalk): replicas that are no seat's hero and wear a hero's
        /// clips, with the roster index whose clips they are.
        internal IEnumerable<(int, DepthBody)> BystanderReplicas(LevelDirector level)
        {
            foreach (var r in replicas.Values)
            {
                if (r.actor == null || Valid(r.actor.seat) || !r.go || !r.go.activeInHierarchy || string.IsNullOrEmpty(r.actor.clip)) continue;
                for (int i = 0; i < CharacterDef.Roster.Count; i++)
                    if (r.actor.clip.StartsWith(LevelDirector.NpcPrefixOf(CharacterDef.Roster[i]) + "-")) { yield return (i, r.body); break; }
            }
        }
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
        /// That boss's second bar (Enemy.SecondBar).
        internal static float ReplicaSecondBar()
        {
            if (!Current || LanSession.IsHost) return 0f;
            foreach (var item in Current.replicas.Values) if (!string.IsNullOrEmpty(item.actor?.boss) && item.actor.hp > 0) return item.actor.second;
            return 0f;
        }
        /// Where that boss's head is on this guest's screen (LevelHud's bar thins over it).
        internal static bool ReplicaBossHead(out Rect at)
        {
            at = default;
            if (!Current || LanSession.IsHost) return false;
            foreach (var item in Current.replicas.Values) if (!string.IsNullOrEmpty(item.actor?.boss) && item.actor.hp > 0 && item.view) return item.view.Head(out at);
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
        /// How high over its feet the seat's bar stands: more over a tall form (PlayerController.MeterHeight).
        internal static float SeatMeterHeight(int seat) =>
            !Ready || !Valid(seat) ? 0f : ForSeat(seat) is { } p ? p.MeterHeight : Current.seatFrames[seat]?.meterHeight ?? 0f;
        public static bool TrySeatState(int seat,out Vector3 xyz,out int hp,out int ammo)
        {
            xyz=default;hp=ammo=0;
            if(!Ready || !Valid(seat))return false;
            var p=ForSeat(seat);
            if(p) {xyz=new Vector3(p.X,p.Depth,p.Body.height);hp=p.Hp;ammo=p.Ammo;return true;}
            var f=Current.seatFrames[seat];if(f==null)return false;
            xyz=new Vector3(f.x,f.d,f.h);hp=f.hp;ammo=f.ammo;return true;
        }
        /// Guests: where a seat's hero is drawn right now (x, depth): the others a moment in the past, its own as predicted
        /// (RenderReplicas). Things drawn on a hero follow this, not the latest snapshot (a 宝箱房 weight over a carrier's head).
        internal static bool TryShownSeat(int seat, out Vector2 shown)
        {
            bool drawn = TryShownPlace(seat, out var place);
            shown = place;
            return drawn;
        }
        /// The tip of the fishing rod in the frame this machine draws of the seat's hero; null without one (FishRod).
        internal static Vector3? ShownFishTip(int seat)
        {
            if (!Ready || !Valid(seat)) return null;
            foreach (var r in Current.replicas.Values)
                if (r.actor != null && r.actor.seat == seat && r.body) return PlayerController.FishTipOf(r.view, r.body);
            return null;
        }
        /// The same with its height (x, depth, height): the ladder and the claw hang where the hero is drawn (SkyLift).
        internal static bool TryShownPlace(int seat, out Vector3 shown)
        {
            shown = default;
            if (!Ready || !Valid(seat)) return false;
            foreach (var r in Current.replicas.Values)
                if (r.actor != null && r.actor.seat == seat && r.body) { shown = new Vector3(r.body.x, r.body.depth, r.body.height); return true; }
            return false;
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        InputData testFrame;
        float testSilentUntil;
        /// A check: this guest's input stops going out for a while, as when the network stalls. The keys stay down.
        public static void TestSilence(float seconds) { if (Current) Current.testSilentUntil = Time.unscaledTime + seconds; }
        /// On the host: how long ago the seat's last input came in.
        public static float TestInputAge(int seat) => Current ? Time.unscaledTime - Current.controls[seat].lastMove : 0f;
        /// A check driving this machine through its own (test) devices: the input it sends is read from them even
        /// without the window's focus (the playtests run windowless), and TestInput's held frame is dropped.
        internal static bool TestDevicesDrive;
        public static void TestDevicesOnly() { TestDevicesDrive = true; if (Current) Current.testFrame = null; }
        public static void TestInput(Vector2 movement,bool fire=false,bool help=false,bool jump=false,bool hop=false,bool melee=false,int page=-1,int slot=-1,bool fireTap=false,
            int chord=-1,bool meleeHeld=false,bool hopHeld=false,bool ride=false)
        {
            if(!Current)return;
            Current.testFrame=new InputData{epoch=LanSession.RoomEpoch,x=movement.x,d=movement.y,fire=fire,firePress=fireTap,help=help,jump=jump,hop=hop,melee=melee,page=page,slot=slot,
                chord=chord,meleeHeld=meleeHeld,hopHeld=hopHeld,ride=ride};
        }
        /// Another direction, whatever was pressed and has not gone out yet still goes.
        public static void TestWalk(Vector2 movement)
        {
            if(Current && Current.testFrame!=null){Current.testFrame.x=movement.x;Current.testFrame.d=movement.y;}
            else TestInput(movement);
        }
        /// Where this machine draws the seat's hero's feet, in the world.
        public static Vector2? TestSeatPoint(int seat)
        {
            DepthBody body=null;
            if(ForSeat(seat) is { } hero)body=hero.Body;
            else if(Current)foreach(var r in Current.replicas.Values)if(r.actor!=null && r.actor.seat==seat)body=r.body;
            return body ? (Vector2)body.GroundPoint+Vector2.up*(body.height+body.seatLift) : null;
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
        /// The picture this machine draws of the seat's hero (its armour's, with one on); null while none is drawn.
        public static string TestSeatPicture(int seat)
        {
            if(!Current || !Valid(seat))return null;
            LayeredCharacterView view=ForSeat(seat) is { } hero ? hero.View : null;
            if(!view)foreach(var r in Current.replicas.Values)if(r.actor!=null && r.actor.seat==seat)view=r.view;
            var body=view ? view.transform.Find("Body") : null;
            return body && body.TryGetComponent<SpriteRenderer>(out var drawn) && Seen(drawn) ? drawn.sprite.name : null;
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
        internal float ViewX => Focus()?.x ?? (Camp.Here ? Camp.Arrival(0).x : -6f);
        internal float ViewDepth => Focus()?.d ?? (Camp.Here ? Camp.Arrival(0).y : DepthBody.Stretch(1.2f));   // the camera follows this machine's hero in depth too
        ActorFrame Focus()
        {
            var f=SeatFrame(LanSession.LocalSeat);
            if(f!=null && f.hp>0)return f;
            for(int i=0;i<4;i++)if(Online(i) && SeatFrame(i) is ActorFrame mate && mate.hp>0)return mate;
            return f;
        }
        ActorFrame SeatFrame(int seat) => Valid(seat) ? seatFrames[seat] : null;

        /// What the HUD shows of a seat: its hero, health, shield and the help it is getting up (the host's own frames, or
        /// the latest snapshot on guests). False until the seat's hero is in the room.
        internal static bool SeatStatus(int seat, out (int character, int hp, int maxHp, float shield, float rescue, (int kind, int hp, int max) suit) now)
        {
            var f = Current ? Current.SeatFrame(seat) : null;
            now = f == null ? (-1, 0, 0, 0f, 0f, default) : (f.character, f.hp, f.maxHp, f.shield, f.rescue, (f.suit, f.suitHp, f.suitMax));
            return f != null;
        }

        /// The host: how far the teammates have helped the fallen hero on `seat` up, 0-1.
        float Rescued(int seat)
        {
            float best = 0f;
            for (int by = 0; by < 4; by++) if (rescueTarget[by] == seat) best = Mathf.Max(best, rescueTime[by] / 2f);
            return Mathf.Clamp01(best);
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
                room.page=story.CurrentKey;
                var waiting=new List<string>();
                if(story.Reading)
                    foreach(var slot in LanSession.Slots)if(slot!=null&&slot.online&&!confirmed[slot.seat])waiting.Add($"{slot.seat + 1}P");   // seat tags, no names or words (第五张清单)
                room.confirm=string.Join("、",waiting);
                story.SetWaiting(room.confirm);
            }
            if(level.Stroll)room.talk=level.Stroll.Key;
            if(level.WayUpAt is { } hangs){room.ladder=true;room.ladderX=hangs.x;room.ladderDepth=hangs.y;}
            remote=room;
            string key=room.epoch+"/"+room.ladder+"/"+room.storyIndex+"/"+room.confirm+"/"+room.talk+"/"+Mathf.RoundToInt(room.fade*12);
            if(storyKey!=key || Time.unscaledTime>=storySendAt)
            {
                LanSession.Broadcast("world.phase",JsonUtility.ToJson(room));storyKey=key;storySendAt=Time.unscaledTime+.45f;
            }
            foreach(var body in DepthBody.All)
            {
                if(!body || !body.TryGetComponent<LayeredCharacterView>(out var view) || !view.clip)continue;
                if(body.TryGetComponent<NpcIdle>(out var standing) && standing.ownOnEach)continue;
                var tr=body.transform;
                bool castChanged=false;
                var f=new ActorFrame{epoch=room.epoch,tick=tick,ht=Time.unscaledTime,id=Entity(body),clip=view.clip.id,frame=view.frame,
                    x=body.x,d=body.depth,h=body.height,seatLift=body.seatLift,sx=tr.localScale.x,sy=tr.localScale.y,angle=tr.eulerAngles.z,
                    tint=view.tint,cloak=view.cloak,flash=view.flash,flashColor=view.flashColor,weapon=view.weapon?view.weapon.id:null,armed=view.showWeapon,kick=view.kickNear};
                if(body.TryGetComponent<PlayerController>(out var p))
                {
                    f.seat=p.LanSeat;if(!Valid(f.seat))continue;
                    PublishVehicleAim(p,tick);
                    if(RhinoMachines.HidesActor(p)) f.tint.a=0;
                    f.concealed=p.Kit!=null && p.Kit.Concealed; f.bodyCharge=p.ChargeLook==ChargeFeedback.OnBody; f.chargeLift=p.View.chargeLift;
                    f.ack=controls[f.seat].moveSeq; f.vx=p.NetWalkSpeed; f.vd=p.NetDepthSpeed;
                    f.hp=p.Hp;f.maxHp=p.maxHp;f.shield=p.ShieldHp;(f.suit,f.suitHp,f.suitMax)=p.SuitHealth;f.rescue=p.IsAlive?0f:Rescued(f.seat);f.ammo=p.Ammo;f.character=p.CharIndex;f.state=(int)p.State; f.shots=p.ShotsFired;
                    f.rigShotSerial = p.LastRigShotSerial; f.ownShot = p.OwnShotSerial;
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
                    f.readyGold=meter.readyGold;f.meterWarning=meter.warning;f.meterMelee=meter.melee;
                    f.evasionFrame=p.EvasionFrame; f.evasionFps=p.EvasionFramesPerSecond;
                    f.farHandNext=p.NextThrowFarHand;
                    f.brawler=p.Brawler;
                    // in a form the guest does not run ahead of the host either (its shadow stays under the form), nor
                    // while the kit has her for an aim or a move of its own (雅美's 落点 and hops, 热烈's 剑挑 and 阳掌)
                    f.skillBusy=RhinoStrikes.Busy(p) || f.concealed || (p.Kit!=null && p.Kit.OccupiesControls) ||
                        (p.Kit is BuckKit form && form.Combat && form.Combat.Pose(out _, out _));
                    f.riding=RhinoMachines.StandsOnVehicle(p) || p.OnSaddle;
                    if(RhinoMachines.DeckAt(p) is { } under) { f.deck=true; f.rideX=under.x; f.rideD=under.y; }
                    NameShadow(p,f);
                    f.rooted=p.Rooted || p.Gripped || SkyLift.Holding(p);
                    f.mag=MagazineHint.Code(p);
                    f.charge=p.ChargeShown; f.power=p.LastRangedPower;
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
                        f.poise=Enemy.BossBaseline?0f:Mathf.Clamp01(enemy.Poise/(float)Mathf.Max(1,enemy.poiseMax));
                        f.second=enemy.SecondBar; f.enraged=enemy.Hasted; f.down=enemy.State==EnemyState.Down; f.move=enemy.CurrentMoveName;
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
                if(mark)foreach(var sr in mark.Sprites)if(sr && Drawn(sr) && sr.gameObject.activeInHierarchy)PublishSprite(sr,tick);
            PublishShades(tick);
            if(Time.unscaledTime<hudAt)return;
            hudAt=Time.unscaledTime+.22f;
            for(int i=0;i<4;i++)
            {
                var p=players[i];if(!p || !Online(i))continue;
                var run=RunState.For(p);
                var h=new SeatHud {epoch=room.epoch,seat=i,hp=p.Hp,maxHp=p.maxHp,slot=p.padSlot,
                    rescueSeat=rescueTarget[i],rescue=rescueTime[i],locked=QuickCheats.SeatLock[i],vehicleHint=VehicleHint(p),notice=notices[i],noticeSeq=noticeSeqs[i]};
                if(p.Status)
                {
                    var on=p.Status.Active.ToList();
                    h.statusIds=on.Select(s=>s.def.id).ToArray();
                    h.statusNumbers=on.Select(s=>LevelHud.StatusNumber(s.def,s.stacks,s.left)).ToArray();
                }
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
                chargePower = hit.chargePower, chargeAccent = hit.chargeAccent, chargeBurst = hit.chargeBurst, rhinoCell = hit.rhinoCell, element = hit.element,
                crit = hit.crit, lethal = hit.killed, tick = hit.source == DamageSource.Status,
                boss = hit.target is Enemy { isBoss: true },
                by = DamageNumbers.By(hit.owner), big = hit.big
            };
            if (hit.target is Enemy foe)
            {
                visual.foe = Entity(foe); visual.took = foe.ShownDamage; visual.dummy = foe.PracticeDummy;
                visual.head = DamageNumbers.Over(foe, hit.point, visual.direction);
            }
            LanSession.Broadcast("world.hit", JsonUtility.ToJson(visual), false);
        }

        void ShowHit(HitVisual hit)
        {
            if (hit.epoch != LanSession.RoomEpoch || Mathf.Abs(hit.point.x-ViewX) > 11f) return;
            if (!hit.tick) GameAudio.HitSound(hit.victim >= 0, hit.point.x, hit.chargePower, hit.chargeAccent, hit.rhinoCell, hit.chargeBurst);
            bool slam = !hit.tick && Fx.Impact(hit.point, Vector2.right * hit.direction, hit.crit || hit.lethal, 1300,
                hit.meleeStyle, hit.meleeHeavy, hit.chargePower, hit.chargeAccent, hit.rhinoCell, hit.element, hit.crit, hit.boss, hit.chargeBurst, hit.by);
            if (hit.foe != 0 && DamageNumbers.Mine(hit.by) && (GameSettings.DamageNumbers || hit.dummy))
                DamageNumbers.Hit(hit.foe, hit.head, hit.took, hit.tick ? DamageNumbers.Weight.Tick : hit.crit ? DamageNumbers.Weight.Crit
                    : hit.big || hit.meleeHeavy ? DamageNumbers.Weight.Heavy : DamageNumbers.Weight.Plain, hit.direction, slam);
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
            if(!sr || !sr.sprite || !Drawn(sr) || sr.forceRenderingOff)return;
            var tr=sr.transform;var s=tr.lossyScale;
            string shader=sr.sharedMaterial ? sr.sharedMaterial.shader.name : null;
            var at=sr.TryGetComponent<SummonSprite>(out var summon) ? summon.Stands : tr.position;
            var f=new SpriteFrame{epoch=LanSession.RoomEpoch,tick=tick,ht=Time.unscaledTime,id=Entity(sr),sprite=LanVisual.Key(sr.sprite),
                x=at.x,y=at.y,sx=sr.flipX ? -s.x : s.x,sy=sr.flipY ? -s.y : s.y,
                angle=tr.eulerAngles.z,color=sr.color,order=sr.sortingOrder,
                additive=shader=="Scholay/SkillFxAdditive",lit=shader=="Scholay/SpriteFlash",
                puppet=sr.sharedMaterial && sr.sharedMaterial==ActorLighting.PuppetMaterial};
            LanSession.Broadcast("world.sprite",JsonUtility.ToJson(f),false);
        }
        void ReceiveSnapshot(string kind,string json)
        {
            if (ReceiveVehicleVisual(kind,json)) return;
            if (kind == "world.shade") { ReceiveShade(json); return; }
            if (kind == "world.shake")
            {
                var shake = JsonUtility.FromJson<ShakePulse>(json);
                if (shake.epoch == LanSession.RoomEpoch && !sceneLeaving) { TestShakes++; GameFeel.Shake(shake.amount, shake.seconds); }
                return;
            }
            if (kind == "world.buzz")
            {
                var buzz = JsonUtility.FromJson<BuzzPulse>(json);
                if (buzz.epoch != LanSession.RoomEpoch || sceneLeaving) return;
                if (buzz.room) Haptics.QuakeHere(buzz.x, buzz.scale);
                else if (buzz.kind >= 0 && buzz.kind < Haptics.Feels.Length) Haptics.Play((Buzz)buzz.kind, buzz.scale);
                return;
            }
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
                    GhostFade.SpawnPose(pose, level.assets.Clip(pose.clip), level.assets.Weapon(pose.weapon), level.assets.holds,
                        string.IsNullOrEmpty(pose.changed) ? null : LanVisual.Resolve(pose.changed));
                return;
            }
            if(kind=="world.phase")
            {
                var f=JsonUtility.FromJson<LanRoomState>(json);
                if(f.epoch!=LanSession.RoomEpoch || (remote!=null && f.tick<=remote.tick))return;
                if(f.cleared && (remote==null || !remote.cleared))level.SetReplicaExit(remote != null);
                level.SetReplicaWave(f.wave);
                if(f.ladder)level.HangWayUp(new Vector2(f.ladderX,f.ladderDepth));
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
                    bool heavyBat = fired && !rigShot && !f.airShot && f.power > 1f && CharacterDef.Roster[f.character].ThrowsBall;   // its blow comes with world.ironfan
                    if (fired && !rigShot && f.power > 1f)
                        ChargeFeedback.Release(f.airShot ? f.airMuzzle : f.groundMuzzle, f.airShot ? f.airAngle : f.groundFacing > 0 ? 0f : 180f, f.power, r.body.SortingOrder + 10,
                            f.bodyCharge ? ChargeFeedback.OnBody : ChargeFeedback.HeroAt(f.character), heavyBat);
                    if (fired && (rigShot || !f.brawler))
                    {
                        if (rigShot) GameAudio.At(GameAudio.Cue.RigShot, f.x);
                        else if (!heavyBat && f.shots != f.ownShot) GameAudio.Shot(f.character, f.x);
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
                ObserveHostTime(f.ht);
                if(r.actor==null || (end-r.end).sqrMagnitude>9f){r.trail.Reset();r.lifts.Reset();}   // a jump (teleport, next spawn): no sliding across
                r.trail.Add(f.ht,end);
                if(Valid(f.seat))
                {
                    r.lifts.Add(f.ht,new Vector3(f.seatLift,0f,0f));
                    if(!f.deck || r.actor==null || !r.actor.deck) r.under.Reset();
                    if(f.deck) r.under.Add(f.ht,new Vector3(f.rideX,f.rideD,0f));
                    // off a deck into the air, or caught by one: what was lift is height now, he is where he was
                    if(r.actor!=null && Mathf.Abs(r.actor.seatLift-f.seatLift)>.5f) r.start.z=Mathf.Max(0f,r.start.z+r.body.seatLift-f.seatLift);
                }
                // the same bar filling further fills smoothly until the next snapshot; anything else starts where it is
                r.previousLit = r.actor != null && r.actor.lamps == f.lamps && r.actor.spent == f.spent && r.actor.lampColor == f.lampColor && r.actor.meterMelee == f.meterMelee && r.actor.lit <= f.lit ? r.actor.lit : f.lit;
                var previous=r.actor;
                r.end=end;r.arrival=Time.unscaledTime;r.actor=f;
                r.body.seatLift=f.seatLift;
                if(Valid(f.seat))seatFrames[f.seat]=f;
                r.poseBeforePrediction=null;
                if (!r.resident || !r.resident.Talking) { r.view.clip=level.assets.Clip(f.clip); r.view.frame=f.frame; }
                if (f.clip == "onezi-run-back" || f.clip == "onezi-stairs") MazeOnezi.FadeLeaving(r.go, f.frame, r.view.clip);
                if (f.clip != null && f.clip.StartsWith("onezi-", System.StringComparison.Ordinal)) OneziKey.On(r.go);   // the key on his back
                r.view.weapon=string.IsNullOrEmpty(f.weapon)?null:level.assets.Weapon(f.weapon);
                if (Valid(f.seat))
                {
                    r.view.chargeLift=f.chargeLift;
                    r.view.SetCharge(f.charge, f.bodyCharge ? ChargeFeedback.OnBody : ChargeFeedback.HeroAt(f.character));
                    bool hidden = f.tint.a <= 0f || f.concealed || CampFlight.Running;   // aboard, seated in a car, or a form stands in for her
                    if (r.hidden != hidden)
                    {
                        r.hidden = hidden;
                        foreach(var part in r.view.GetComponentsInChildren<SpriteRenderer>(true))
                            part.forceRenderingOff = hidden;
                    }
                }
                if (Valid(f.seat) && r.body.shadow && r.body.shadow.TryGetComponent<SpriteRenderer>(out var floorShadow))
                    floorShadow.forceRenderingOff = f.tint.a <= 0f || CampFlight.Running || f.seatLift > .05f && !f.deck;   // in a car: no floor shadow; on the 公交车's deck it falls on that
                r.view.showWeapon=f.armed;r.view.kickNear=r.view.kickFar=f.kick;r.view.flash=f.flash;r.view.flashColor=f.flashColor;r.view.tint=f.tint;r.view.cloak=f.cloak;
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
                    if (f.additive && (f.sprite.StartsWith(ItemLook.HaloPrefix, StringComparison.Ordinal) || f.sprite == "shade-soft")) ItemLook.Glow(r.sr);
                    else if (f.additive && FxClip.Additive) r.sr.sharedMaterial = FxClip.Additive;
                    // summons and pets stand in the room light on the host (ActorLighting): here too
                    else if (f.lit && ActorLighting.SharedMaterial) r.sr.sharedMaterial = f.puppet ? ActorLighting.PuppetMaterial : ActorLighting.SharedMaterial;
                }
                if(r.sprite!=null && f.tick<=r.sprite.tick)return;
                r.end=new Vector3(f.x,f.y,0);
                bool turn=r.sprite!=null && (f.sx<0)!=(r.sprite.sx<0) &&
                    f.sprite.StartsWith("rhino-ride-",StringComparison.Ordinal);
                // The sill and its occupants mirror together. Do not slide a face through the other windows.
                bool warning = AttackFootprint.IsMarker(f.sprite);
                bool fresh=r.sprite==null;
                if(r.sprite==null || turn || warning) { r.go.transform.position=r.end; r.trail.Reset(); }
                r.start=r.go.transform.position;
                ObserveHostTime(f.ht);
                r.trail.Add(f.ht,r.end);
                r.arrival=Time.unscaledTime;r.sprite=f;
                r.steps=SummonStride.Copy.Of(r.steps,f.sprite);
                if (r.steps!=null) { r.steps.Receive(f.sprite,LanVisual.Resolve(f.sprite)); if (!r.sr.sprite) r.sr.sprite=LanVisual.Resolve(f.sprite); }
                else r.sr.sprite=LanVisual.Resolve(f.sprite);
                if (f.lit && RoomStand.Knows(f.sprite)) RoomStand.Dress(r.sr);   // a hero's other shape, shaded as on the host
                r.sr.sortingOrder=f.order;r.sr.color=f.color;r.go.transform.localScale=new Vector3(f.sx,f.sy,1);
                r.go.transform.rotation=Quaternion.Euler(0,0,f.angle);
                if (fresh && f.sprite==YamiPracticeCombat.DartHead) YamiPracticeCombat.Wake(r.sr);   // its tail of particles is each machine's own
                else if (fresh) ShotTrail.Copy(r.sr);
                if (FloorDecal.IsDecal(f.sprite)) AttackFootprint.StyleReplica(r.sr, f.sprite);   // warnings, targets, prints under things
            }
        }
        /// Guests: act the host's story row on this screen's StoryStage, and follow its fade.
        void SyncStory()
        {
            if(!level.Story)return;
            bool telling=remote!=null && remote.storyIndex>=0;
            level.Story.ShowRemote(telling ? remote.page : null, telling ? remote.confirm : null);
            level.Story.SetFade(remote?.fade ?? 0f);
            if(remote!=null && !string.IsNullOrEmpty(remote.talk))level.FollowStroll(remote.talk);
        }

        /// The body this machine draws of roster hero `index`: a player's, or one nobody plays standing by.
        internal static DepthBody HeroBody(LevelDirector level,int index)
        {
            if(!Current)return null;
            foreach(var r in Current.replicas.Values)
                if(r.actor!=null && Valid(r.actor.seat) && r.actor.character==index && r.go && r.go.activeInHierarchy)return r.body;
            foreach(var (hero,body) in Current.BystanderReplicas(level))if(hero==index)return body;
            return null;
        }

        void RenderReplicas()
        {
            expired.Clear();
            foreach(var entry in replicas)
            {
                var r=entry.Value;
                if(LanSession.HoldPicture) r.arrival+=Time.unscaledDeltaTime;   // no word from the host: everyone stays where they were
                float age=Time.unscaledTime-r.arrival;
                if(age>(r.actor!=null ? 1.5f : .23f)){expired.Add(entry.Key);continue;}
                // drawn a moment in the past, between the host's snapshots (LanSmoothing)
                var pos=r.trail.Sample(RenderTime,snapshotInterval,out var past) ? past : Vector3.Lerp(r.start,r.end, Mathf.Clamp01(age/.067f));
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
                    bool own=r.actor.seat==LanSession.LocalSeat;
                    bool free=own && r.actor.hp>0 && !r.actor.skillBusy && (r.actor.state==(int)PlayerState.Free || r.actor.state==(int)PlayerState.Attack);
                    // Its own hero walks as this guest presses (predicted, then reconciled with the host: LanSmoothing).
                    // Damage, ammunition, dodges and loot remain the host's. A hero the host holds in place (接招,
                    // standing in the 老爷车, the bow drawn) is drawn where the host has it.
                    // Held, it follows the host's latest word rather than the moment-in-the-past the others are drawn at:
                    // a hero riding the 老爷车 would otherwise trail the car by the interpolation delay.
                    // Not in a car: the 酸液飞弹车 is fast, and its parts are drawn in that same past, so the rider is too.
                    if(own)
                    {
                        var ahead=OwnHero(r.actor,r.arrival,Vector3.Lerp(r.start,r.end,Mathf.Clamp01(age/.067f)),free && !r.actor.rooted,r.under);
                        if(!r.actor.riding) pos=ahead;
                    }
                    if(Valid(r.actor.seat))
                    {   // raised as he was at the moment he is drawn at
                        if((!own || r.actor.riding) && r.lifts.Sample(RenderTime,snapshotInterval,out var raised)) r.body.seatLift=Mathf.Max(0f,raised.x);
                        else r.body.seatLift=r.actor.seatLift;
                        r.body.deckLift=r.actor.deck ? r.body.seatLift : 0f;
                    }
                    if(free && !r.actor.rooted && Mathf.Abs(localMove.x)>.2f)
                    {   // and turns as soon as the key is pressed
                        var size=r.go.transform.localScale;
                        size.x=Mathf.Abs(size.x)*Mathf.Sign(localMove.x);
                        r.go.transform.localScale=size;
                    }
                    if(free)
                    {
                        if(Time.unscaledTime<firePredictionUntil && r.actor.state==(int)PlayerState.Free && !(r.view.clip && r.view.clip.id.Contains("-ride")))   // on a friend's back it stays sitting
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
                        // held: drawn on the host's snapshots, as before LanSmoothing; free: how far it walks ahead of the latest
                        bool held=r.actor.rooted || r.actor.skillBusy;
                        var told=held ? Vector3.Lerp(r.start,r.end,Mathf.Clamp01(age/.067f)) : r.end;
                        testLead=new Vector2(pos.x-told.x,pos.y-told.y).magnitude;
                        testHeld=held;
                    }
#endif
                    r.body.x=pos.x;r.body.depth=pos.y;r.body.height=pos.z;r.body.Sync();r.view.sortingOrder=CagedPupilRoom.OrderOf(r.body, r.view);
                    if (Valid(r.actor.seat))
                    {
                        var frame = r.actor;
                        if (frame.hp > 0 && Online(frame.seat))
                        {
                            float blend = Mathf.Clamp01(age / .067f);
                            var reading = new MeterReading { lamps = frame.lamps, spent = frame.spent, lit = Mathf.Lerp(r.previousLit, frame.lit, blend),
                                color = (MeterLamp)frame.lampColor, readyGold = frame.readyGold, gold = frame.goldLamps, warning = frame.meterWarning, melee = frame.meterMelee, command = frame.command };
                            // a wind-up's lamp runs on between snapshots, as it does on the host
                            if (!string.IsNullOrEmpty(frame.castId) && frame.castTotal>0f && frame.lamps==1 && reading.color==MeterLamp.Purple)
                                reading.lit=Mathf.Clamp01(1f-(frame.castLeft-Mathf.Min(age,.18f))/frame.castTotal);
                            float head = frame.meterHeight > 0 ? frame.meterHeight : 2.2f;
                            DamageNumbers.ActionMeter(frame.seat, r.body.GroundPoint + Vector3.up * (r.body.height + r.body.seatLift + head), reading, frame.character >= 0 && frame.character < CharacterDef.Roster.Count ? CharacterDef.Roster[frame.character].id : null);
                            MagazineHint.Remote(r.go, frame.mag, frame.seat);
                        }
                        else { DamageNumbers.HideActionMeter(frame.seat); MagazineHint.Remote(r.go, "", frame.seat); }
                    }
                }
                else
                {
                    if (r.steps!=null) r.sr.sprite=r.steps.Draw(ref pos,Time.unscaledDeltaTime,Mathf.Sign(r.sprite.sx),Mathf.Abs(r.sprite.sx),level.assets);
                    r.go.transform.position=pos;
                    if (r.sprite.lit && r.sr.sprite) ItemLook.Tone(r.sr);   // in the room light with its fade, as on the host
                }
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

        float hudBuiltAt;
        readonly string[] notices = new string[4];
        readonly int[] noticeSeqs = new int[4];

        // the rescue mark over a downed teammate: the stone plate with the key (LT on a gamepad) in a carved stone ring,
        // its 16 set stones lit amber one by one as this player's rescue grows
        static void RescueMark(ActorFrame f, float filled)
        {
            var cam=Camera.main; if(!cam) return;
            var p=cam.WorldToScreenPoint(Floor.Point(f.x,f.d,f.h+1.5f)); if(p.z<=0) return;
            var was=GUI.matrix; GUI.matrix=Matrix4x4.identity;
            float k=StonePlate.Scale, cx=p.x/k, cy=(Screen.height-p.y)/k;
            const int Pips=16; const float Ring=84f, R=Ring*.425f, Pip=8f;
            StonePlate.Icon(StonePlate.Get("selui-disc"),new Rect(cx-Ring*.4f,cy-Ring*.4f,Ring*.8f,Ring*.8f),new Color32(24,20,17,215));
            StonePlate.Icon(StonePlate.Get("selui-round"),new Rect(cx-Ring/2,cy-Ring/2,Ring,Ring),Color.white);
            for(int i=0;i<Pips;i++)
            {
                float a=Mathf.PI*.5f-i*Mathf.PI*2f/Pips, x=cx+Mathf.Cos(a)*R, y=cy-Mathf.Sin(a)*R;
                bool lit=filled>0f&&i<Mathf.CeilToInt(filled*Pips);
                StonePlate.Icon(StonePlate.Get("selui-disc"),new Rect(x-Pip/2-1,y-Pip/2-1,Pip+2,Pip+2),new Color32(30,24,20,255));
                StonePlate.Icon(StonePlate.Get("selui-disc"),new Rect(x-Pip/2,y-Pip/2,Pip,Pip),lit?new Color32(255,190,84,255):new Color32(70,60,51,255));
            }
            string key=KeyBinds.Name(GameKey.Interact,PadInHand.Now);
            if(!TouchPad.InUse)StonePlate.Key(cx-StonePlate.KeyWidth(key)/2,cy-StonePlate.KeyHeight/2,key);
            GUI.matrix=was;
        }

        void OnGUI()
        {
            if(!started || sceneLeaving || !LanSession.Active || LanMenu.BlocksInput)return;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
            var old=GUI.matrix;GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            float w=Screen.width/scale,h=Screen.height/scale;
            Font previousFont=GUI.skin.font; if (HudFont) GUI.skin.font=HudFont;
            // still loading: the teammates' faces in the HUD stay grey until they are in (LevelHud.UpdateTeam); no words
            if(!Playing){GUI.matrix=old;GUI.skin.font=previousFont;return;}
            // the story draws itself (StoryStage on host and guests alike) and says who it waits for; the teammates'
            // health is in the HUD (LevelHud.UpdateTeam)
            if(!StoryVisible)
            {   // 第五张清单删字: a downed teammate carries the rescue key and a ring that fills while someone lifts them;
                // the whole party down darkens the screen while it regroups
                var own=meters[Mathf.Clamp(LanSession.LocalSeat,0,3)];
                foreach(var f in seatFrames)
                    if(f!=null&&f.seat!=LanSession.LocalSeat&&Online(f.seat)&&f.hp<=0)
                        RescueMark(f,own!=null&&own.rescueSeat==f.seat?Mathf.Clamp01(own.rescue/2f):0f);
                if(remote?.wipe==true){var c=GUI.color;GUI.color=new Color(0,0,0,.55f);GUI.DrawTexture(new Rect(0,0,w,h),Texture2D.whiteTexture);GUI.color=c;}
            }
            GUI.skin.font=previousFont;
            GUI.matrix=old;
        }
    }
}
