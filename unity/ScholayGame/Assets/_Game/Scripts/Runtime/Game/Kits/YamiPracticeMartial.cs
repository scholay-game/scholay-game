using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 雅美's Ta and Tb (主创 12-21「Ta Tb 就按这版」, scratchpad Ta-Tb新版.md). Damage is at skill level 1, times the move's
    // own RunSkillTuning.Power taken when it is cast (PowerOf). No area is ever picked: a straight line ahead or round her.
    //   Ta (grown from 侧身挑弓, 长按 K 接招): each middle and the ultimate is ONE heavy move, cooldown from the cast.
    //     弓弦绊   the bowstring sweeps the floor ahead and trips the whole row, then a close heavy arrow into the nearest
    //              one it tripped (≈300 on that one).
    //     游侠斗技 slide, bow-fist-knife string, a bleeding light last (≈300).
    //     暗杀     a lunge-grab forward; a miss ends there (2 s cooldown). A catch: punch, dagger cut down, step on it and
    //              shoot three strong arrows down; invulnerable throughout; a boss's guard breaks first (≈600).
    //   Tb (grown from 后撩踢, K+L): the middles and the ultimate enter a ComboStance; each K tap plays one segment, hit
    //     or miss, for 15 s; the cooldown starts when the segments or the time run out (ComboStance).
    //     形意拳   6 heavy punches, each pressing half a step forward (≈300).
    //     无影腿   12 fast kicks that reach far (≈300).
    //     黑手     8 punches; each opens a door beside the target and a demon tentacle lashes out; the 8th opens all
    //              eight doors at once (≈600).
    internal sealed partial class YamiPracticeCombat
    {
        static readonly StatusDef Bleed=new() {id="yami-ranger-bleed",name="流血",duration=4f,maxStacks=1,
            tickInterval=.6f,tickPerStack=6f,color=new Color32(201,66,80,255)};

        // The old Tb buffs (形意拳 / 无影腿 / 黑手 as timed melee buffs) are gone; these stay for the shared callers
        // (PlayerController.MeleeShowsWeapon, MeleeReachGrowth, MeleeHoldRepeat, the ordinary K strike).
        internal bool UnarmedStyle => false;
        internal bool OnStrike(int stage,bool airborne) => false;

        void HandTrail(Vector3 pos,Color color,float reach,float face,float angle)
        {
            if(FxClip.Play("trail-arc",pos,1600,width:reach*.8f,angle:angle*face,flip:face<0,tint:color,seconds:.16f,share:true)) return;
            var sr=Shape("近战轨迹",pos,new Vector2(reach*.7f,.12f),color,SpriteFactory.Kind.Bullet);
            sr.transform.rotation=Quaternion.Euler(0,0,angle*face); Destroy(sr.gameObject,.105f);
        }

        bool Steady => p && p.IsAlive && p.State is not (PlayerState.Hurt or PlayerState.Down);

        // The moves' own drawings, and the older pose each falls back on.
        const string KickClip = "giraffe-kick-front", PunchClip = "giraffe-interact", SweepClip = "giraffe-bowstring-sweep",
            GrabClip = "giraffe-lunge-grab", StompClip = "giraffe-stomp-shot-down";
        LayeredClip Kick => p.assets.Clip(KickClip,"giraffe-jump");                       // 正蹬前踢 9f
        LayeredClip Sweep => p.assets.Clip(SweepClip,BowFlickClip);                         // 贴地扫弓弦 8f
        LayeredClip Grab => p.assets.Clip(GrabClip,"giraffe-dodge");                        // 前扑抓取 8f
        LayeredClip Stomp => p.assets.Clip(StompClip,"giraffe-bow-leaf-air-shot-down");     // 踏住向下拉弓 8f

        /// A blow: frames `from` up to `hit` drawn over `lead` seconds; the blow itself lands on `hit`, shown when this ends.
        IEnumerator WindUp(LayeredClip clip,int from,int hit,float lead)
        {
            if(!clip) yield break;
            for(float t=0;t<lead && p.IsAlive;t+=Time.deltaTime) { p.PracticeFrame(clip,from+(int)(t/lead*(hit-from))); yield return null; }
            p.PracticeFrame(clip,hit);
        }

        /// After the blow: `frames` more of the clip over `seconds`.
        IEnumerator Follow(LayeredClip clip,int hit,int frames,float seconds)
        {
            for(float t=0;t<seconds && p.IsAlive;t+=Time.deltaTime)
            {
                if(clip && Steady) p.PracticeFrame(clip,Mathf.Min(clip.FrameCount-1,hit+(int)(t/seconds*(frames+1))));
                yield return null;
            }
        }

        /// Enemies in a straight box ahead of her: from `near` to `far` along her facing, within `depth` of her line.
        List<Enemy> Ahead(float near,float far,float depth)
        {
            var found=new List<Enemy>();
            foreach(var e in Enemy.AttackTargets)
            {
                if(!Valid(e) || e.Cage || Mathf.Abs(e.Depth-p.Depth)>depth || e.Height>1.9f) continue;
                float ahead=(e.X-p.X)*p.Facing;
                if(ahead>=near-e.halfWidth && ahead<=far+e.halfWidth) found.Add(e);
            }
            found.Sort((a,b)=>Mathf.Abs(a.X-p.X).CompareTo(Mathf.Abs(b.X-p.X)));
            return found;
        }

        /// Paces `distance` forward, stopping short of whoever stands in the way.
        void Advance(float distance)
        {
            float face=p.Facing, allowed=distance;
            foreach(var e in Enemy.AttackTargets)
            {
                if(!Valid(e) || e.LetsPast || e.Height>1.8f || Mathf.Abs(e.Depth-p.Depth)>.48f) continue;
                float ahead=(e.X-p.X)*face;
                if(ahead>=0f) allowed=Mathf.Min(allowed,Mathf.Max(0f,ahead-e.halfWidth-.41f));
            }
            p.Body.x=Clamp(At+Vector2.right*face*allowed).x;
        }

        // ---------------------------------------------------------------- Tb

        internal const int FormFistSegments = 6, ShadowKickSegments = 12, BlackHandSegments = 8;
        internal const float BackKickStep = .5f, BackKickKnock = 9f, FormFistStep = .5f, ShadowKickReach = 2.3f;
        const int BackKickDamage = 40, FormFistDamage = 50, ShadowKickDamage = 25,
            BlackHandPunch = 25, BlackHandLash = 35, BlackHandLastPunch = 20, BlackHandLastLash = 20;
        float comboPower = 1f;
        int comboSlot;
        string comboId;
        // 主创 12-21「每段的动作都要独立有区别」: each segment's pose comes from SegmentMotions (the art's clip for the segment,
        // else these stand-ins in turn; no kick of her own is drawn yet, so 无影腿 borrows the jump and two strikes)
        // 主创 12-21 清单二: each press of K plays the next of a set, the sets taking turns: three punches, three kicks, two black-hand strikes
        static readonly string[] FormFistMotions = { PunchClip, "giraffe-melee-1", "giraffe-melee-2" };
        static readonly string[] BlackHandMotions = { "giraffe-melee", PunchClip };
        LayeredClip[] ShadowKickMotions => new[] { Kick, p.assets.Clip("giraffe-melee-2"), p.assets.Clip("giraffe-melee") };
        /// For tests: the segment the last Tb round played (0-based) and the enemies it struck.
        internal int LastComboSegment { get; private set; } = -1;
        internal int LastComboStruck { get; private set; }

        bool BodyArt(int slot) => slot == 0 && StartBackKick();

        /// The stance of 形意拳 / 无影腿 / 黑手: the skill only enters it (ComboStance); see Resolve.
        bool BeginCombo(Skill skill,int slot)
        {
            if(!p || !p.IsAlive || performing || form>=0) return false;
            int segments=slot==1 ? FormFistSegments : slot==2 ? ShadowKickSegments : BlackHandSegments;
            float power=PowerOf(5,slot);
            if(!ComboStance.Begin(p,skill,"giraffe.tajriba.combo",segments,15f,()=>ComboRound(slot,segments),()=>performing,
                slot==3 ? 1<<(segments-1) : 0)) return false;
            comboPower=power; comboSlot=slot; comboId=skill.id;
            Pulse(p.Center,slot==3?Violet:slot==2?Water:Gold,1.8f);
            Sound(GameAudio.Cue.Magic);
            return true;
        }

        bool ComboRound(int slot,int segments)
        {
            if(!p || !p.IsAlive || performing || form>=0 || slot!=comboSlot) return false;
            int segment=p.TryGetComponent<ComboStance>(out var s) && s.SupplyActive ? Mathf.Clamp(s.SupplyCapacity-s.SupplyRemaining,0,segments-1) : 0;
            LastComboSegment=segment; LastComboStruck=0;
            p.CancelRangedInput();
            StartCoroutine(slot==1 ? FormFist(segment) : slot==2 ? ShadowKick(segment) : BlackHand(segment==segments-1,segment));
            return true;
        }

        int Combo(int damage) => Mathf.RoundToInt(damage*comboPower);

        // 后撩踢 (K+L): no back-hop any more (主创 12-21); a half step in and a kick that sends the one in front far.
        bool StartBackKick()
        {
            if(!p || !p.IsAlive || performing) return false;
            StartCoroutine(BackKick(Scaled(5,0,BackKickDamage)));
            return true;
        }

        IEnumerator BackKick(int damage)
        {
            performing=true; p.CancelRangedInput();
            float face=p.Facing; var from=At; var kick=p.assets.Clip("giraffe-back-kick",KickClip);
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.12f)
            {   // the half step in
                p.Body.x=from.x; Advance(BackKickStep*Mathf.SmoothStep(0f,1f,t));
                p.PracticePose(kick,Mathf.Lerp(0f,.37f,t)); yield return null;
            }
            if(Steady)
            {
                p.PracticePose(kick,.5f);
                foreach(var e in Ahead(-.2f,1.15f,.6f))
                {
                    Deal(e,damage,HitType.Launch,knock:BackKickKnock);
                    LastComboStruck++;
                }
                HandTrail(p.Center+Vector3.right*face*.7f,Gold,1.6f,face,12f);
                FxClip.Play("blast-wind",p.Center+Vector3.right*face*1f,1600,width:1.3f,flip:face<0f,share:true);
                Sound(GameAudio.Cue.SwingHoof);
            }
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.22f) { p.PracticePose(kick,Mathf.Lerp(.5f,.99f,t)); yield return null; }
            performing=false;
            if(Steady) p.Teleport(p.X,p.Depth,face);   // a hit mid-kick leaves the hurt or knockdown to the controller
        }

        // 形意拳: one heavy punch a segment, pressing half a step forward.
        IEnumerator FormFist(int segment)
        {
            performing=true;
            float face=p.Facing; var from=At; var punch=SegmentMotions.Clip(p,comboId,segment,FormFistMotions);
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.14f)
            {
                p.Body.x=from.x; Advance(FormFistStep*Mathf.SmoothStep(0f,1f,t));
                p.PracticePose(punch,Mathf.Lerp(0f,.45f,t)); yield return null;
            }
            if(Steady)
            {
                p.PracticePose(punch,.55f);
                foreach(var e in Ahead(-.25f,1.25f,.58f)) { Deal(e,Combo(FormFistDamage),HitType.Heavy,knock:1.4f); LastComboStruck++; }
                var fist=p.Center+Vector3.right*face*1f;
                FxClip.Play("punch-flash",fist,p.Body.SortingOrder+10,width:.9f,share:true);
                HandTrail(p.Center+Vector3.right*face*.6f,Gold,1.3f,face,-8f);
                Sound(GameAudio.Cue.SwingHeavy);
            }
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.16f) { p.PracticePose(punch,Mathf.Lerp(.55f,.99f,t)); yield return null; }
            performing=false;
            if(Steady) p.Teleport(p.X,p.Depth,face);
        }

        // 无影腿: a fast long kick a segment.
        IEnumerator ShadowKick(int segment)
        {
            performing=true;
            float face=p.Facing; var kick=SegmentMotions.Clip(p,comboId,segment,ShadowKickMotions);
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.05f) { p.PracticePose(kick,Mathf.Lerp(.1f,.45f,t)); yield return null; }
            if(Steady)
            {
                p.PracticePose(kick,.55f);
                foreach(var e in Ahead(-.2f,ShadowKickReach,.6f)) { Deal(e,Combo(ShadowKickDamage),HitType.Light,knock:.6f); LastComboStruck++; }
                HandTrail(p.Center+Vector3.right*face*(ShadowKickReach*.5f),Water,ShadowKickReach,face,LastComboSegment%2==0 ? 28f : -6f);
                Sound(GameAudio.Cue.SwingHoof);
            }
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.09f) { p.PracticePose(kick,Mathf.Lerp(.55f,.99f,t)); yield return null; }
            performing=false;
            if(Steady) p.Teleport(p.X,p.Depth,face);
        }

        // 黑手: a punch, and a door opens beside the target with a demon tentacle; the last segment opens all eight.
        IEnumerator BlackHand(bool last,int segment)
        {
            performing=true;
            float face=p.Facing; var punch=last && p.assets.Clip("giraffe-blackhand-crush") is LayeredClip crush ? crush : SegmentMotions.Clip(p,comboId,segment,BlackHandMotions);
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.1f) { p.PracticePose(punch,Mathf.Lerp(0f,.45f,t)); yield return null; }
            if(Steady)
            {
                p.PracticePose(punch,.55f);
                var struck=Ahead(-.25f,1.25f,.58f);
                foreach(var e in struck) { Deal(e,Combo(last ? BlackHandLastPunch : BlackHandPunch),HitType.Heavy,knock:.8f); LastComboStruck++; }
                FxClip.Play("punch-flash",p.Center+Vector3.right*face*1f,p.Body.SortingOrder+10,width:.85f,tint:Violet,share:true);
                HandTrail(p.Center+Vector3.right*face*.6f,Violet,1.3f,face,-8f);
                Sound(GameAudio.Cue.SwingHeavy);
                // the target: the one she punched, else the nearest one ahead of her, else the nearest on screen
                var target=struck.Count>0 ? struck[0] : null;
                if(!target) { var ahead=Ahead(-.2f,7f,.9f); target=ahead.Count>0 ? ahead[0] : NearestOnScreen(); }
                if(target)
                {
                    if(last)
                    {
                        for(int door=0;door<8;door++) PortalLash(target,door,Combo(BlackHandLastLash),door==0);
                        GameFeel.Shake(.18f,.15f);
                    }
                    else PortalLash(target,LastComboSegment,Combo(BlackHandLash),true);
                }
            }
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.14f) { p.PracticePose(punch,Mathf.Lerp(.55f,.99f,t)); yield return null; }
            performing=false;
            if(Steady) p.Teleport(p.X,p.Depth,face);
        }

        Enemy NearestOnScreen()
        {
            Enemy best=null; float distance=float.MaxValue;
            var camera=Camera.main;
            foreach(var e in Enemy.AttackTargets)
            {
                if(!Valid(e) || e.Cage) continue;
                if(camera)
                {
                    var vp=camera.WorldToViewportPoint(e.Center);
                    if(vp.z<=0 || vp.x<0 || vp.x>1 || vp.y<0 || vp.y>1) continue;
                }
                float d=(new Vector2(e.X,e.Depth)-At).sqrMagnitude;
                if(d<distance) { distance=d; best=e; }
            }
            return best;
        }

        /// One of the eight doors round the target (by `door`, 0-7) opens and a demon tentacle lashes it.
        void PortalLash(Enemy target,int door,int damage,bool sound)
        {
            float angle=(door%8)*Mathf.PI/4f;
            var radial=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0f);
            var gate=target.Center+radial*1.55f;
            float toward=Mathf.Atan2(-radial.y,-radial.x)*Mathf.Rad2Deg;
            var portal=FxClip.Play("void-rift",gate,1600,width:.55f,angle:toward,seconds:.32f,share:true);
            var lash=FxClip.Play("dark-lash",(gate+target.Center)*.5f,1601,width:1.7f,angle:toward,seconds:.22f,share:true);
            if(!portal || !lash)
            {
                var ring=Shape("黑手任意门",gate,new Vector2(.4f,.66f),Violet,SpriteFactory.Kind.Ring);
                ring.transform.right=-radial; Destroy(ring.gameObject,.32f);
                var tentacle=Shape("恶魔触手",(gate+target.Center)*.5f,new Vector2(1.55f,.22f),Violet,SpriteFactory.Kind.Bullet);
                tentacle.transform.right=-radial; Destroy(tentacle.gameObject,.22f);
            }
            if(sound) Sound(GameAudio.Cue.SkillMagic);
            Deal(target,damage,HitType.Heavy);
        }

        // ---------------------------------------------------------------- Ta core: 侧身挑弓 (unchanged)

        const string TechniqueCore = "giraffe.tajriba.technique.core";

        // 侧身挑弓 (长按 K 接招, M3; was 挥弓): the long bow sweeps up from below, reaching farther than a plain swing,
        // and the one in front is flicked up; she hops back after it. 硬扛: the bow took the blow, so she pushes off it
        // and backs off farther. 精准: she slipped the blow, flicks the attacker up and looses an arrow after it.
        const string BowFlickClip = "giraffe-bow-leaf-bow-flick";
        static readonly Vector2Int BowFlickStep = new(4, 7), BowFlickHopFrames = new(4, 6);
        internal const float BowFlickHop = 1.6f, BowFlickTankedHop = 2.5f;
        const int BowFlickDamage = 39, FollowArrowDamage = 24;
        int followArrowDamage=FollowArrowDamage;
        /// The catch outcome of the last 侧身挑弓, for tests.
        internal CatchResult LastBowFlick { get; private set; }

        bool BowFlick()
        {
            var clip=p.assets.Clip(BowFlickClip);
            if(!clip) return false;
            var caught=p.TakeCatch(TechniqueCore,out float power);
            LastBowFlick=caught;
            int damage=Mathf.RoundToInt(BowFlickDamage*RunSkillTuning.Power(p.RunSkillLevel(TechniqueCore))*power);
            followArrowDamage=Scaled(4,0,FollowArrowDamage);   // the 精准 follow arrow, at the core's level
            StartCoroutine(BowFlickMove(clip,caught,damage));
            return true;
        }

        IEnumerator BowFlickMove(LayeredClip clip,CatchResult caught,int damage)
        {
            performing=true; p.CancelRangedInput();
            float face=p.Facing, end=clip.FrameStart(clip.FrameCount), impact=clip.FrameStart(Mathf.Max(0,clip.impactFrame));
            var hop=new IaiHop(p,clip,BowFlickStep,BowFlickHopFrames,caught==CatchResult.Tanked ? BowFlickTankedHop : BowFlickHop,.34f);
            if(caught==CatchResult.Tanked)
            {   // the bow took it
                FxClip.Play("parry",p.Center+Vector3.right*face*.5f,p.Body.SortingOrder+10,width:1.2f,flip:face<0f,share:true);
            }
            bool struck=false;
            for(float t=0f;t<end;t+=Time.deltaTime)
            {
                if(!Steady) { performing=false; flickShare=-1f; yield break; }   // a hit: the hurt or knockdown takes over
                hop.Tick(t);
                p.PracticePose(clip,t/end);
                if(TwoLegged) { flickShare=t/end; flickLands=impact/end; }
                if(!struck && t>=impact)
                {
                    struck=true;
                    var pos=At+Vector2.right*face*1.15f;   // the long bow reaches past a plain swing
                    var first=Nearest(pos,1.4f);
                    Area(pos,1.25f,.62f,damage,HitType.Launch);
                    if(TwoLegged) LetGo();
                    else { Sound(GameAudio.Cue.SwingBow); HandTrail(Floor.Point(pos.x,pos.y,.75f),Leaf,1.9f,face,66f); }
                    if(caught==CatchResult.Precise) StartCoroutine(FollowArrow(first,face));
                }
                yield return null;
            }
            hop.Finish();
            performing=false; flickShare=-1f;
            if(Steady) p.Teleport(p.X,p.Depth,face);
        }

        // 精准 侧身挑弓: an arrow after the one flicked up (Ta's one homing shot)
        IEnumerator FollowArrow(Enemy target,float face)
        {
            yield return new WaitForSeconds(.12f);
            if(!p || !p.IsAlive) yield break;
            if(!Valid(target)) target=Nearest(At+Vector2.right*face*2f,3f);
            var to=Valid(target) ? new Vector2(target.X,target.Depth) : At+Vector2.right*face*8f;
            Sound(ThrowSound(false) ?? GameAudio.Cue.Shot);
            yield return Flight(At,to,followArrowDamage,Gold,homing:Valid(target) ? target : null,loft:.35f,
                initialHeight:.85f+p.Body.height,speed:24f,own:PlayMoves.Yami(nameof(BowFlickMove)));
        }

        // ---------------------------------------------------------------- Ta middles and ultimate

        internal const float SweepLength = 4.6f, LungeLength = 2.2f;
        const int SweepTrip = 60, SweepArrow = 240;
        const int RangerSlide = 40, RangerBlow = 40, RangerLight = 100;
        const int AssassinPunch = 100, AssassinCut = 140, AssassinArrow = 120;
        internal const float AssassinMissCooldown = 2f;
        /// For tests: the enemies the last 弓弦绊 tripped, and whether the last 暗杀 caught anyone.
        internal int LastSweepTripped { get; private set; }
        internal bool LastAssassinCaught { get; private set; }

        bool Technique(int slot)
        {
            if(slot==0) return BowFlick();
            float power=PowerOf(4,slot);
            StartCoroutine(slot==1 ? BowstringTrip(power) : slot==2 ? RangerBrawl(power) : Assassinate(power));
            return true;
        }

        // 弓弦绊: the string sweeps along the floor ahead and trips the whole row, then a close heavy arrow goes into the
        // nearest one it tripped (a straight shot, not homing).
        IEnumerator BowstringTrip(float power)
        {
            performing=true; p.CancelRangedInput();
            float face=p.Facing; var sweep=Sweep;
            LastSweepTripped=0;
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.26f) { p.PracticePose(sweep,Mathf.Lerp(0f,.5f,t)); yield return null; }   // a clear wind-up
            if(!Steady) { performing=false; yield break; }
            p.PracticePose(sweep,.6f);
            var tripped=Ahead(-.2f,SweepLength,.62f);
            foreach(var e in tripped) Deal(e,Mathf.RoundToInt(SweepTrip*power),HitType.Down,knock:.3f);
            LastSweepTripped=tripped.Count;
            var mid=At+Vector2.right*face*(SweepLength*.5f);
            SkillMoments.Release(p,"giraffe.tajriba.technique.a",mid);   // 出手时刻 (美术的特效接口)
            // the string itself, a hair of light low over the floor, and the dust it whips up along its way (12-28; it was one solid green sheet)
            FxBurst.Play("trip-string",Floor.Point(At.x+face*.5f,At.y,.1f),Floor.Order(At.y)+6,left:face<0,share:true);
            Sound(GameAudio.Cue.SwingBow);
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.2f) { p.PracticePose(sweep,Mathf.Lerp(.6f,.99f,t)); yield return null; }
            Enemy mark=null;
            foreach(var e in tripped) if(Valid(e)) { mark=e; break; }   // nearest first
            if(Steady && mark)
            {
                var shoot=p.assets.Clip("giraffe-trip-shot","giraffe-bow-leaf-shoot");   // down at the one who lies there
                for(float t=0;t<1 && Steady;t+=Time.deltaTime/.16f) { p.PracticePose(shoot,t*.56f); yield return null; }
                if(Steady && Valid(mark))
                {
                    p.PracticePose(shoot,.6f);
                    Sound(GameAudio.Cue.Shot);
                    yield return Flight(At,new Vector2(mark.X,mark.Depth),Mathf.RoundToInt(SweepArrow*power),Gold,
                        initialHeight:.7f,speed:30f,hit:HitType.Heavy,knock:2.5f,trail:"wind-blade",own:PlayMoves.Yami(nameof(BowstringTrip)));
                }
            }
            performing=false;
            if(Steady) p.Teleport(p.X,p.Depth,face);
        }

        // 游侠斗技: slide in, bow - fist - knife, and a light that leaves them bleeding.
        IEnumerator RangerBrawl(float power)
        {
            performing=true; p.CancelRangedInput();
            float face=p.Facing;
            var slide=p.assets.Clip("giraffe-ranger-slide","giraffe-dodge"); var from=At;
            var victims=new HashSet<Enemy>();
            SkillMoments.Release(p,"giraffe.tajriba.technique.b");   // 出手时刻 (美术的特效接口)
            Sound(GameAudio.Cue.Slide);
            for(float t=0;t<1 && p.IsAlive;t+=Time.deltaTime/.26f)
            {
                p.Body.x=Clamp(from+Vector2.right*face*2.65f*t).x;
                p.PracticePose(slide,t);
                foreach(var e in Enemy.AttackTargets.ToArray())
                    if(Valid(e) && Mathf.Abs(e.X-p.X)<1.12f && Mathf.Abs(e.Depth-p.Depth)<.65f && victims.Add(e))
                        Deal(e,Mathf.RoundToInt(RangerSlide*power),HitType.Launch);
                yield return null;
            }
            for(int i=0;i<4 && p.IsAlive;i++)
            {
                // 弓梢挑, 肘击, a knife cut, 弓身横砸
                var blow=p.assets.Clip(i switch { 0=>BowFlickClip, 1=>"giraffe-ranger-elbow", 2=>"giraffe-ranger-knife", _=>"giraffe-ranger-bow-slam" },"giraffe-bow-leaf-melee-2");
                int hit=Mathf.Max(0,blow.impactFrame);
                yield return WindUp(blow,Mathf.Max(0,hit-2),hit,.04f);
                if(!p.IsAlive) break;
                foreach(var e in victims) if(Valid(e))
                {
                    Deal(e,Mathf.RoundToInt((i==3?RangerLight:RangerBlow)*power),i==3?HitType.Heavy:HitType.Light,status:i==3?Bleed:null);
                    HandTrail(e.Center,i==3?Water:Gold,1.4f,face,35f-i*16f);
                }
                Sound(i==1?GameAudio.Cue.SwingHoof:GameAudio.Cue.SwingBow);
                yield return Follow(blow,hit,i==3?3:2,i==3?.14f:.07f);
            }
            performing=false;
            if(p.IsAlive) p.Teleport(p.X,p.Depth,face);
        }

        // 暗杀: a lunge-grab forward. A miss does nothing more and the cooldown is only AssassinMissCooldown. A catch:
        // invulnerable throughout, the target held; a boss's guard breaks first; a punch, a dagger cut that drops it,
        // then she steps on it and shoots three strong arrows down.
        IEnumerator Assassinate(float power)
        {
            performing=true; p.CancelRangedInput();
            LastAssassinCaught=false;
            float face=p.Facing; var grab=Grab; var from=At;
            Enemy target=null;
            for(float t=0;t<1 && Steady && !target;t+=Time.deltaTime/.2f)
            {
                p.Body.x=Clamp(from+Vector2.right*face*LungeLength*Mathf.SmoothStep(0f,1f,t)).x;
                p.PracticePose(grab,t*.55f);
                var reach=Ahead(-.15f,.75f,.6f);
                if(reach.Count>0) target=reach[0];
                yield return null;
            }
            SkillMoments.Release(p,"giraffe.tajriba.technique.ult");   // 出手时刻 (美术的特效接口)
            if(!target || !Steady)
            {   // a miss: nothing more, a short cooldown
                Sound(GameAudio.Cue.SwingHoof);
                if(cards.TryGetValue(PracticeSkillBook.GuideId("giraffe",4,3),out var skill))
                    skill.ReadyAt=Mathf.Min(skill.ReadyAt,Time.time+AssassinMissCooldown);
                for(float t=0;t<1 && Steady;t+=Time.deltaTime/.18f) { p.PracticePose(grab,Mathf.Lerp(.6f,.99f,t)); yield return null; }
                performing=false;
                if(Steady) p.Teleport(p.X,p.Depth,face);
                yield break;
            }
            LastAssassinCaught=true;
            Sound(GameAudio.Cue.Grab);
            p.GearInvulnerable(2f);
            var token=new object();
            target.Stats.AddFlags(ActorFlag.Frozen,token); sealedEnemies.Add((target,token));
            if(target.isBoss) BreakGuard(target);
            for(int i=0;i<5 && Valid(target) && p.IsAlive;i++)
            {
                p.GearInvulnerable(.5f);   // invulnerable throughout
                p.Body.x=Clamp(new Vector2(target.X-(i<2?.7f:.25f)*face,target.Depth)).x;
                p.Body.depth=target.Depth;
                // round behind it, arm at its neck; the dagger down with both hands; then a foot on it and three arrows
                var act=i==0 ? p.assets.Clip("giraffe-assassin-turn","giraffe-interact") : i==1 ? p.assets.Clip("giraffe-assassin-finish","giraffe-bow-leaf-melee-2") : Stomp;
                int struck=i<2?4:6;
                yield return WindUp(act,i==0?1:i==1?0:i==2?0:5,struck,i==0?.12f:i==1?.1f:.07f);
                if(!Valid(target) || !p.IsAlive) break;
                if(i<2)
                {
                    Deal(target,Mathf.RoundToInt((i==0?AssassinPunch:AssassinCut)*power),i==0?HitType.Heavy:HitType.Down);
                    HandTrail(target.Center,Gold,1.35f,face,i==1?-40:5);
                    Sound(i==0?GameAudio.Cue.SwingHeavy:GameAudio.Cue.SwingBow);
                }
                else
                {
                    Fx.Spawn(SpriteFactory.Kind.Bullet,target.Center+Vector3.up*.7f,Gold,.13f,.65f,Vector2.down*6f,angle:-90,order:1600,art:"shot-arrow");
                    Deal(target,Mathf.RoundToInt(AssassinArrow*power),HitType.Down,arrow:true); Sound(GameAudio.Cue.Shot);
                }
                yield return Follow(act,struck,i==0?2:i==1||i==4?1:0,i<2?.06f:.09f);
            }
            if(target) target.Stats.RemoveSource(token);
            sealedEnemies.Remove((target,token));
            p.GearInvulnerable(.3f);
            performing=false;
            if(p.IsAlive) p.Teleport(p.X,p.Depth,face);
        }

        // A boss's guard breaks before 暗杀's blows (Enemy.BreakPoise: down for a moment, seeing stars).
        void BreakGuard(Enemy boss) => boss.BreakPoise(boss.X >= p.X ? 1f : -1f);
    }

    public partial class PlayerController
    {
        internal void PracticeFrame(LayeredClip clip,int frame)
        {
            if(!clip) return;
            Frame(clip,Mathf.Clamp(frame,0,clip.FrameCount-1));
            showWeapon=false;
        }

        internal void PracticePose(LayeredClip clip,float progress)
        {
            if(!clip) return;
            Frame(clip,Mathf.Clamp(Mathf.FloorToInt(progress*clip.FrameCount),0,clip.FrameCount-1));
            showWeapon=false;
        }
    }
}
