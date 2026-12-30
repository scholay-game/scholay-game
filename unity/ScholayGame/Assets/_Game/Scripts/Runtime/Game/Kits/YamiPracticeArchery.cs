using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class YamiPracticeCombat
    {
        // Ua (主创 12-21): the three moves of the branch are J supplies (FireSupply): cast, get the shots, mash J; J is the
        // move while it lasts; it ends when the shots or the 15 s run out, and then the cooldown starts. Damage is at
        // skill level 1, times the move's level (RunSkillTuning.Power) taken once at the cast. 出手时刻 at the cast,
        // 每段回调 per shot (FireSupply).
        internal const int TrackingShots = 15, TrackingDamage = 20;            // ≈ 300: the branch's only homing move
        internal const int RainShots = 10, RainArrows = 5, RainDamage = 30;   // ≈ 300 on an enemy at the ring
        internal const float RainRadius = 2.5f, RainDelay = .5f;
        internal const int SwordShots = 12, SwordDamage = 30, SwordBlast = 20;  // 12×30 + 12×20 thunder ≈ 600
        const float SupplySeconds = 15f;

        bool RapidSupply(Skill skill, int slot)
        {
            if (!p || !p.IsAlive || performing || form>=0) return false;
            float power=PowerOf(2,slot);
            int Hit(int damage) => Mathf.RoundToInt(damage*power);
            bool begun;
            switch(slot)
            {
                case 1:
                {   // 浮空追踪箭: the cast lifts her into the air; each J one homing arrow at the nearest enemy
                    int damage=Hit(TrackingDamage);
                    begun=FireSupply.Begin(p,skill,"giraffe.ustadi.rapid",p.GearRapid(TrackingShots),"支",SupplySeconds,.11f,_=>TrackingArrow(damage));
                    if(begun && p.State==PlayerState.Free) { p.Teleport(p.X,p.Depth,p.Facing); p.Leap(0f,8.9f); }
                    if(begun) p.GetComponent<FireSupply>().Show(p.assets.Clip("giraffe-homing-rise"));
                    break;
                }
                case 2:
                {   // 神圣箭雨: each J one arrow skyward, half a second later five land in a ring around her; she walks meanwhile
                    int damage=Hit(RainDamage);
                    begun=FireSupply.Begin(p,skill,"giraffe.ustadi.rapid",p.GearRapid(RainShots),"轮",SupplySeconds,.18f,
                        _=>{ AscendArrow(); StartCoroutine(RainCluster(damage,p.NextSkillRound())); });
                    break;
                }
                case 3:
                {   // 神剑御雷: twelve light swords over her head; each J sends one straight ahead, the twelfth calls the thunder
                    int damage=Hit(SwordDamage), blast=Hit(SwordBlast);
                    var volley=new SwordVolley{count=p.GearRapid(SwordShots)};
                    begun=FireSupply.Begin(p,skill,"giraffe.ustadi.rapid",volley.count,"把",SupplySeconds,.16f,
                        n=>LoosenSword(volley,n,damage,blast),()=>volley.done=true);
                    if(begun) StartCoroutine(SwordsOverhead(volley));
                    break;
                }
                default: return false;
            }
            if(begun) SkillMoments.Release(p,skill.id);   // 出手时刻 (美术的特效接口)
            return begun;
        }

        // 古式居合 (J+L 居合, M3): one heavy arrow, loosed fast, while she hops back a small step (IaiHop) without
        // turning her head. The arrow stays the thin pixel arrow; its weight is in the wind trailing it and the blow.
        const string AncientIaiClip = "giraffe-bow-leaf-ancient-iai";
        static readonly Vector2Int AncientIaiStep = new(3, 7), AncientIaiHop = new(4, 6);
        internal const int HeavyArrowDamage = 44;

        bool AncientIai()
        {
            if (!p || !p.IsAlive || performing || form>=0) return false;
            var clip = p.assets.Clip(AncientIaiClip);
            if (!clip) return false;
            StartCoroutine(AncientIaiMove(clip));
            return true;
        }

        IEnumerator AncientIaiMove(LayeredClip clip)
        {
            performing=true; p.CancelRangedInput();
            float face=p.Facing, end=clip.FrameStart(clip.FrameCount), release=clip.FrameStart(Mathf.Max(0,clip.projectileReleaseFrame));
            var hop=new IaiHop(p,clip,AncientIaiStep,AncientIaiHop);
            bool loosed=false;
            Sound(GameAudio.Cue.SwingBow);
            for(float t=0f;t<end;t+=Time.deltaTime)
            {
                if(!Steady) { performing=false; yield break; }   // a hit: the hurt or knockdown takes over
                hop.Tick(t);
                p.PracticePose(clip,t/end);
                if(!loosed && t>=release)
                {
                    loosed=true;
                    StartCoroutine(Flight(At,At+Vector2.right*face*13f,RapidDamage(RunSkillTuning.AncientIai,HeavyArrowDamage),Gold,
                        initialHeight:.82f+p.Body.height,speed:27f,hit:HitType.Heavy,knock:4.2f,trail:"wind-blade",own:RunSkillTuning.AncientIai));
                    Sound(GameAudio.Cue.Shot);
                }
                yield return null;
            }
            hop.Finish();
            performing=false;
            if(Steady) p.Teleport(p.X,p.Depth,face);
        }

        // One tracking arrow; from the ground Yami springs up first, so tapping J keeps her hopping and shooting.
        void TrackingArrow(int damage)
        {
            if (p.State!=PlayerState.Air && p.Body.height<.05f) { p.Teleport(p.X,p.Depth,p.Facing); p.Leap(0f,8.9f); }
            Sound(GameAudio.Cue.SeekerShot);
            var target=Nearest(At,22f);
            StartCoroutine(Flight(At,At+Vector2.right*p.Facing*12f,damage,Leaf,homing:target,loft:.55f,initialHeight:.79f+p.Body.height,
                round:p.NextSkillRound(),own:RunSkillTuning.TrackingArrow));
        }

        int RapidDamage(string guide, int damage) =>
            Mathf.RoundToInt(damage * RunSkillTuning.Power(p,guide));

        IEnumerator Flight(Vector2 from,Vector2 to,int damage,Color color,bool pierce=false,Enemy homing=null,
            float loft=0f,float initialHeight=.8f,bool mortar=false,float speed=18f,HitType hit=HitType.Light,float knock=-1f,
            string trail=null,int blast=0,AmmoRound round=null,string own=null)
        {
            own??=p.MoveNow;   // the move that loosed it: she may have cast another before it lands
            if(round!=null) color=Carrying(color,round);
            var arrow=GameSprites.World(effects,"雅美箭矢","shot-arrow",Floor.Point(from.x,from.y,initialHeight),
                pierce?.98f:.61f,color,1600,SpriteFactory.Kind.Bullet,new Vector2(.55f,.12f));
            LanVisual.Track(arrow);   // co-op guests see the arrow fly
            DressArrow(arrow);
            if(to!=from) arrow.transform.right=Floor.Point(to.x,to.y,initialHeight)-arrow.transform.position;
            Color? ink=round!=null ? color : null;
            if(trail==null) ShotTrail.Follow(arrow,ink);
            var struck=new HashSet<Enemy>();
            if(Valid(homing)) to=new Vector2(homing.X,homing.Depth);
            float duration=Mathf.Clamp(Vector2.Distance(from,to)/speed,.09f,1.4f);
            float age=0f;
            Vector2 prev=from;
            var oldScreen=arrow.transform.position;
            // a wake of wind around the arrow (古式居合's heavy arrow): the blade frames of the clip, looping, riding on
            // the arrow, which turns it along the flight (so it is never flipped itself); the clip's burst where it hits
            if(trail!=null)
                FxClip.Play(trail,oldScreen,1599,width:1.15f,loop:true,first:2,stopAt:6,duration:duration,fade:.08f,
                    follow:arrow.transform,share:true);
            while(age<duration && p.IsAlive)
            {
                yield return null;
                age+=Time.deltaTime;
                if(Valid(homing)) to=new Vector2(homing.X,homing.Depth);
                float t=Mathf.Clamp01(age/duration);
                Vector2 pos=Vector2.Lerp(from,to,t);
                float h=Mathf.Lerp(initialHeight,mortar?.08f:.65f,t)+Mathf.Sin(t*Mathf.PI)*loft;
                var screen=Floor.Point(pos.x,pos.y,h);
                var direction=screen-oldScreen;
                if(direction.sqrMagnitude>.0001f) arrow.transform.right=direction;
                arrow.transform.position=screen; arrow.sortingOrder=Floor.Order(pos.y)+9;
                bool stop=false;
                foreach(var e in Enemy.AttackTargets.ToArray())
                {
                    if(!Valid(e) || struck.Contains(e) || (homing && homing!=e)) continue;
                    var line=pos-prev;
                    var target=new Vector2(e.X,e.Depth);
                    float f=Mathf.Clamp01(Vector2.Dot(target-prev,line)/Mathf.Max(.0001f,line.sqrMagnitude));
                    var delta=target-(prev+line*f);
                    if(Mathf.Abs(delta.x)>e.halfWidth+.18f || Mathf.Abs(delta.y)>.42f ||
                        (!pierce && h>e.Height+e.bodyHeight+.22f)) continue;
                    struck.Add(e); Deal(e,damage,hit,round?.Element ?? Element.None,null,DamageSource.Skill,true,pierce,knock,own);
                    Carried(round,e,damage,own);
                    if(trail==null) ShotTrail.Hit(arrow.sprite,screen,arrow.sortingOrder+2,arrow.transform.eulerAngles.z);
                    if(!pierce && !e.LetsPast) {stop=true;break;}
                }
                oldScreen=screen; prev=pos;
                if(stop) break;
            }
            Destroy(arrow.gameObject);
            if(trail!=null && struck.Count>0)
                FxClip.Play(trail,oldScreen,1601,width:1.15f,flip:to.x<from.x,first:7,share:true);
            if(mortar && p.IsAlive) MortarLands(to,blast);   // 迫击箭
        }

        // The bullet attribute on her 速射 (主创 12-24, J's rules: PlayerController.NextSkillRound): the arrow takes its colour as
        // J's does, and whom it hits its element (the level in stacks) and its 爆炸. As with 牛犀犀's sparks, 穿透, 追踪, 反弹
        // and 分裂 only colour it.
        static Color Carrying(Color own,AmmoRound round) => round==null ? own : Color.Lerp(own,round.Color,.65f);

        void Carried(AmmoRound round,Enemy e,int damage,string own,HashSet<Enemy> stuck=null)
        {
            if(round==null || !e) return;
            stuck??=new HashSet<Enemy>();
            if(stuck.Contains(e)) return;   // the five arrows of one rain shot: once an enemy
            var point=e.Center;
            round.Stick(e,p,stuck);
            stuck.Add(e);
            if(round.Level(AmmoAffix.Explode) is int blast && blast>0)
                Shot.Blast(p,p,DamageSource.Skill,round.Element,point,e.Depth,blast,damage,damage,e,Floor.Order(e.Depth)+8,own);
        }

        // 神圣箭雨, one shot: half a second after the arrow goes up, five arrows fall on a ring around where she is then
        // (turned a little each shot, so the ring is not always the same five spots)
        IEnumerator RainCluster(int damage,AmmoRound round)
        {
            yield return new WaitForSeconds(RainDelay);
            if(!p || !p.IsAlive) yield break;
            var center=At;
            float turn=Random.Range(0f,Mathf.PI*2f/RainArrows);
            var spots=new Vector2[RainArrows];
            for(int i=0;i<RainArrows;i++)
            {
                float angle=turn+i*Mathf.PI*2f/RainArrows;
                spots[i]=Clamp(center+new Vector2(Mathf.Cos(angle)*RainRadius,Mathf.Sin(angle)*RainRadius*.44f));
                Loosed(Fx.Spawn(SpriteFactory.Kind.Bullet,Floor.Point(spots[i].x,spots[i].y,2.6f),Carrying(Gold,round),.16f,.76f,Vector2.down*16f,angle:-90,order:1600,art:"shot-arrow"),.16f,round);
            }
            yield return new WaitForSeconds(.12f);   // they fall 2.6 high at 16 a second
            if(!p || !p.IsAlive) yield break;
            var stuck=new HashSet<Enemy>();
            foreach(var spot in spots)
                foreach(var e in Enemy.AttackTargets.ToArray())
                    if(Valid(e) && Mathf.Abs(e.X-spot.x)<.7f+e.halfWidth && Mathf.Abs(e.Depth-spot.y)<.56f)
                    {
                        Deal(e,damage,element:round?.Element ?? Element.None,arrow:true);
                        Carried(round,e,damage,PlayMoves.Yami(nameof(RainCluster)),stuck);
                    }
            Sound(GameAudio.Cue.Shot);
        }

        // 神剑御雷: the swords still over her head, and the ones that have struck (in the floor or in an enemy)
        sealed class SwordVolley
        {
            internal readonly List<SpriteRenderer> overhead=new();
            internal readonly List<StuckSword> stuck=new();
            internal int count=SwordShots;
            internal bool done, thunder, cleared;   // the supply is over; the twelfth went (its thunder is coming); swords gone
        }
        sealed class StuckSword { internal SpriteRenderer art; internal Enemy host; internal Vector2 at; }
        static readonly Color SwordLight=new(1f,.96f,.78f,1f);
        /// The swords of light are drawn with the arrow's picture: they carry their own light, not the arrow's air.
        internal static bool IsLightSword(SpriteRenderer sr) => sr.sprite && sr.sprite.name=="shot-arrow" && Mathf.Abs(sr.color.b-SwordLight.b)<.02f && sr.color.r>.98f && Mathf.Abs(sr.color.g-SwordLight.g)<.02f;

        // Twelve swords float in an arc over her head, points down, and go with her until the last one is sent.
        IEnumerator SwordsOverhead(SwordVolley volley)
        {
            for(int i=0;i<volley.count;i++)
            {
                var sword=GameSprites.World(effects,"悬浮光剑","shot-arrow",p.Center,.9f,SwordLight,1700,SpriteFactory.Kind.Bullet,new Vector2(.7f,.14f));
                LanVisual.Track(sword);
                volley.overhead.Add(sword);
            }
            Sound(GameAudio.Cue.Magic);
            while(!volley.done && p && p.IsAlive && volley.overhead.Count>0)
            {
                PlaceOverhead(volley);
                yield return null;
            }
            foreach(var sword in volley.overhead) if(sword) { LanVisual.End(sword); Destroy(sword.gameObject); }
            volley.overhead.Clear();
            if(volley.thunder) yield break;   // Thunder clears the swords
            // the supply ran out before the twelfth (the 15 s, another Ua move): the swords that struck go without the thunder
            yield return new WaitForSeconds(.6f);
            ClearStuck(volley);
        }

        void PlaceOverhead(SwordVolley volley)
        {
            int count=volley.overhead.Count;
            float bob=Mathf.Sin(Time.time*3f)*.06f;
            for(int i=0;i<count;i++)
            {
                var sword=volley.overhead[i];
                if(!sword) continue;
                // spread over 2.4 wide, the middle ones higher; the arc keeps its width as the swords leave
                float u=volley.count>1 ? (i+(volley.count-count)*.5f)/(volley.count-1)-.5f : 0f;
                sword.transform.position=p.Center+new Vector3(u*2.4f,1.35f-u*u*1.2f+bob+(i%2)*.08f,0f);
                sword.transform.rotation=Quaternion.Euler(0,0,-90f);
                sword.sortingOrder=p.Body.SortingOrder+6;
            }
        }

        // The n-th sword leaves the arc and flies straight along her facing, through every enemy on the line.
        void LoosenSword(SwordVolley volley,int n,int damage,int blast)
        {
            SpriteRenderer sword=null;
            if(volley.overhead.Count>0)
            {   // the one nearest the way she faces goes first
                int pick=p.Facing>0 ? volley.overhead.Count-1 : 0;
                sword=volley.overhead[pick]; volley.overhead.RemoveAt(pick);
            }
            bool last=n>=volley.count-1;
            if(last) volley.thunder=true;
            StartCoroutine(SwordFlight(volley,sword,damage,last?blast:-1,p.NextSkillRound()));
        }

        IEnumerator SwordFlight(SwordVolley volley,SpriteRenderer sword,int damage,int thunder,AmmoRound round)
        {
            float face=p.Facing;
            var from=At;
            var to=Clamp(from+Vector2.right*face*9f);
            if(!sword)
            {
                sword=GameSprites.World(effects,"光剑","shot-arrow",p.Center,.9f,SwordLight,1700,SpriteFactory.Kind.Bullet,new Vector2(.7f,.14f));
                LanVisual.Track(sword);
            }
            if(round!=null) sword.color=Carrying(sword.color,round);
            var startScreen=sword.transform.position;
            float duration=Mathf.Max(.12f,Mathf.Abs(to.x-from.x)/24f);
            var struck=new HashSet<Enemy>();
            Enemy lastHit=null;
            Vector2 prev=from;
            Sound(GameAudio.Cue.LightSword);
            for(float age=0f;age<duration && p && p.IsAlive;)
            {
                yield return null;
                age+=Time.deltaTime;
                float t=Mathf.Clamp01(age/duration);
                var pos=Vector2.Lerp(from,to,t);
                // from over her head down to waist height in the first stretch, then level
                float h=Mathf.Lerp(.9f,.75f,t);
                var screen=Vector3.Lerp(startScreen,Floor.Point(pos.x,pos.y,h),Mathf.Clamp01(t*4f));
                sword.transform.position=screen;
                sword.transform.rotation=Quaternion.Euler(0,0,face>0?0f:180f);
                sword.sortingOrder=Floor.Order(pos.y)+9;
                foreach(var e in Enemy.AttackTargets.ToArray())
                {
                    if(!Valid(e) || struck.Contains(e)) continue;
                    float lo=Mathf.Min(prev.x,pos.x)-e.halfWidth-.2f, hi=Mathf.Max(prev.x,pos.x)+e.halfWidth+.2f;
                    if(e.X<lo || e.X>hi || Mathf.Abs(e.Depth-pos.y)>.45f) continue;
                    struck.Add(e); if(!e.LetsPast) lastHit=e;
                    Deal(e,damage,HitType.Light,round?.Element ?? Element.None,null,DamageSource.Skill,false,true);
                    Carried(round,e,damage,PlayMoves.Yami(nameof(SwordFlight)));
                }
                prev=pos;
            }
            if(!p || !p.IsAlive || volley.cleared) { if(sword) { LanVisual.End(sword); Destroy(sword.gameObject); } yield break; }
            // it sticks into the farthest enemy it went through, else into the floor at the end of its flight
            var stuck=new StuckSword{art=sword,host=Valid(lastHit)?lastHit:null,at=to};
            if(stuck.host) stuck.at=new Vector2(stuck.host.X,stuck.host.Depth);
            PlaceStuck(stuck,face);
            volley.stuck.Add(stuck);
            if(thunder>=0) StartCoroutine(Thunder(volley,thunder,face));
            else StartCoroutine(HoldStuck(volley,stuck,face));
        }

        void PlaceStuck(StuckSword s,float face)
        {
            if(!s.art) return;
            if(s.host && Valid(s.host)) s.at=new Vector2(s.host.X,s.host.Depth);
            float h=s.host ? .7f : .25f;
            s.art.transform.position=Floor.Point(s.at.x,s.at.y,h);
            // in the floor: point down, slanted back the way it came; in an enemy: level, as it flew
            s.art.transform.rotation=Quaternion.Euler(0,0,s.host ? (face>0?0f:180f) : (face>0?-65f:-115f));
            s.art.sortingOrder=Floor.Order(s.at.y)+(s.host?9:2);
        }

        IEnumerator HoldStuck(SwordVolley volley,StuckSword s,float face)
        {
            while(s.art && volley.stuck.Contains(s) && p && p.IsAlive)
            {
                if(s.host && !Valid(s.host)) s.host=null;   // its enemy fell: the sword drops to the floor there
                PlaceStuck(s,face);
                yield return null;
            }
        }

        // The twelfth sword has struck: lightning comes down on every sword that is stuck, and each bursts around itself.
        IEnumerator Thunder(SwordVolley volley,int blast,float face)
        {
            yield return new WaitForSeconds(.18f);
            if(!p || !p.IsAlive) { ClearStuck(volley); yield break; }
            foreach(var s in volley.stuck.ToArray())
            {
                if(s.host && Valid(s.host)) s.at=new Vector2(s.host.X,s.host.Depth);
                var ground=Floor.Point(s.at.x,s.at.y);
                if(!FxClip.Play("lightning-strike",ground,Floor.Order(s.at.y)+10,width:1.1f,seconds:.32f,share:true))
                    { var bolt=Shape("落雷",ground+Vector3.up*1.1f,new Vector2(.15f,2.2f),Water); Destroy(bolt.gameObject,.11f); }
                Pulse(Floor.Point(s.at.x,s.at.y,.4f),Water,2.2f);
                SkillFx.Flash(Floor.Point(s.at.x,s.at.y,.5f),Water,2.4f,1.1f,.35f,share:true);
                Area(s.at,1.2f,.6f,blast,HitType.Light,Element.Shock);
            }
            Sound(GameAudio.Cue.GroundSlam);
            ClearStuck(volley);
        }

        void ClearStuck(SwordVolley volley)
        {
            volley.cleared=true;
            foreach(var s in volley.stuck) if(s.art) { LanVisual.End(s.art); Destroy(s.art.gameObject); }
            volley.stuck.Clear();
        }

        // Ub (乌斯塔 II, 主创 12-21): low-frequency, one big blow. She draws the bow for half a second (no charge, no hold,
        // no aim, no homing), then the move goes straight along her facing or in a ring around her. Damage at skill level 1,
        // times the move's level (RunSkillTuning.Power) taken once at the cast. The cooldown (SkillRules: 8 s, ultimate
        // 14 s) runs from the cast; the trench left burning on the floor does not hold it. A hit in the draw loses the move.
        internal const float UbDraw = .5f;
        internal const int DemonArrowDamage = 300, DemonTrenchTick = 25;   // 300 + 6 ticks × 25 ≈ 450 to each on the line
        internal const float DemonReach = 16f, DemonTrenchSeconds = 3f, DemonTrenchEvery = .5f;
        internal const int MortarPass = 150, MortarBlast = 300;            // ≈ 450 to an enemy where it lands
        internal const float MortarReach = 6f, MortarRadius = 2.5f;
        internal const int JudgmentDamage = 900;
        internal const float JudgmentRadius = 4f, JudgmentHold = 1f;
        const float RingDepth = .44f;   // a ring on the floor is flattened in depth (as 神圣箭雨's)
        static readonly Color Stone = new(.62f,.6f,.68f,1f);
        /// How many Ub moves have left her bow (the debug checks: a knockdown in the draw loses the move).
        internal int UbLoosed { get; private set; }

        bool HeavyShot(int slot)
        {
            if (!p || !p.IsAlive || performing || form>=0) return false;
            StartCoroutine(HeavyMove(slot,PowerOf(3,slot)));   // the move's level, taken at the cast
            return true;
        }

        IEnumerator HeavyMove(int slot,float power)
        {
            performing=true; p.CancelRangedInput();
            float face=p.Facing;
            string id=PracticeSkillBook.GuideId("giraffe",3,slot);
            var bow=p.assets.Clip(slot switch { 1=>"giraffe-demon-shot", 2=>"giraffe-mortar-shot", _=>"giraffe-judgment-shot" });
            Sound(GameAudio.Cue.ChargeReady);
            for(float t=0f;t<UbDraw;t+=Time.deltaTime)
            {   // the bow drawn (the shoot clip's draw frames), facing as she was
                if(!Steady) { performing=false; yield break; }   // the hurt or knockdown takes over; the cooldown runs
                p.YamiAimPose(t,face,bow);
                yield return null;
            }
            if(!Steady) { performing=false; yield break; }
            UbLoosed++;
            var at=At;
            var muzzle=p.YamiCardReleasePose(face,0f,bow);
            Sound(GameAudio.Cue.ChargeRelease);
            switch(slot)
            {
                case 1:
                {   // 恶魔之剑: one demon-sword arrow through the whole screen ahead; the floor along it splits and burns 3 s
                    var end=Clamp(at+Vector2.right*face*DemonReach);
                    SkillMoments.Release(p,id,at);   // 出手时刻 (美术的特效接口): at = where the line starts, facing = its way
                    Pulse(muzzle,Ember,1.6f);
                    StartCoroutine(Flight(at,end,Mathf.RoundToInt(DemonArrowDamage*power),Ember,true,speed:32f,hit:HitType.Heavy,own:id));
                    StartCoroutine(Fissure(at,end,Mathf.RoundToInt(DemonTrenchTick*power)));
                    break;
                }
                case 2:
                {   // 迫击箭: one arrow lobbed forward and up, a fixed 6 ahead, through every enemy under its way; it blows up where it lands
                    var to=Clamp(at+Vector2.right*face*MortarReach);
                    SkillMoments.Release(p,id,to);   // 出手时刻: at = where it will land
                    SkillMoments.Segment(p,id,0,2,at);   // 每段回调 0: the arrow leaves (pass-through)
                    StartCoroutine(Flight(at,to,Mathf.RoundToInt(MortarPass*power),Ember,true,loft:2.2f,mortar:true,speed:10f,
                        blast:Mathf.RoundToInt(MortarBlast*power),own:id));
                    break;
                }
                default:
                    // 审判之剑: an arrow goes up and the judgment comes down around her
                    AscendArrow();
                    StartCoroutine(Judgment(at,face,Mathf.RoundToInt(JudgmentDamage*power),id));
                    break;
            }
            for(float t=0f;t<.2f && Steady;t+=Time.deltaTime) { p.YamiCardReleasePose(face,t/.2f,bow); yield return null; }
            performing=false;
            if(Steady) p.Teleport(p.X,p.Depth,face);
        }

        // 迫击箭 lands: a blast in a ring of radius 2.5 (flattened in depth) around the spot
        void MortarLands(Vector2 to,int blast)
        {
            SkillMoments.Segment(p,PracticeSkillBook.GuideId("giraffe",3,2),1,2,to);   // 每段回调 1: the blast
            foreach(var e in Enemy.AttackTargets.ToArray())
                if(Valid(e) && InRing(e,to,MortarRadius)) Deal(e,blast,HitType.Down,Element.Fire);
            Pulse(Floor.Point(to.x,to.y,.38f),Ember,MortarRadius*2f);
            SkillFx.Flash(Floor.Point(to.x,to.y,.5f),Ember,MortarRadius+1f,1.1f,.35f,share:true);
            Sound(GameAudio.Cue.GroundSlam);
        }

        static bool InRing(Enemy e,Vector2 center,float radius)
        {
            float dx=(e.X-center.x)/(radius+e.halfWidth), dd=(e.Depth-center.y)/(radius*RingDepth);
            return dx*dx+dd*dd<=1f;
        }

        // 恶魔之剑's burning trench: the painted crack (FloorDecals/trench-strip) along the shot, tinted ember; whoever
        // stands on it is burnt every half second for 3 s (six ticks)
        IEnumerator Fissure(Vector2 from,Vector2 to,int damage)
        {
            var trace=new GameObject("燃烧沟壑"); trace.transform.SetParent(effects,false);
            var crack=trace.AddComponent<SpriteRenderer>();
            crack.color=Ember;crack.sortingOrder=Floor.Order(from.y)+1;
            FloorDecal.Lay(crack,"trench-strip",Floor.Point(from.x,from.y,.06f),Floor.Point(to.x,to.y,.06f),.5f);
            var v=to-from;
            for(int tick=0;tick<Mathf.RoundToInt(DemonTrenchSeconds/DemonTrenchEvery) && p && p.IsAlive;tick++)
            {
                foreach(var e in Enemy.AttackTargets.ToArray())
                {
                    if(!Valid(e)) continue;
                    var pos=new Vector2(e.X,e.Depth);
                    var q=from+v*Mathf.Clamp01(Vector2.Dot(pos-from,v)/Mathf.Max(.001f,v.sqrMagnitude));
                    if((pos-q).sqrMagnitude<.46f) Deal(e,damage,HitType.Light,Element.Fire);
                }
                if(tick<4 && tick%2==0) GameAudio.Action(GameAudio.Cue.FireStrip,Mathf.Clamp(p.X+Mathf.Sign(to.x-from.x)*2f,Mathf.Min(from.x,to.x),Mathf.Max(from.x,to.x)));   // along its whole length: heard from where she is
                yield return new WaitForSeconds(DemonTrenchEvery);
            }
            Destroy(trace);
        }

        // 审判之剑 (Ub's ultimate): a ring of gravestones rises around her (radius 4, flattened in depth), their runes
        // flaring gold, and holds every enemy inside for a second; then a stone greatsword slams down just ahead of her and
        // the shock runs out over the whole ring. No target is picked (主创 12-21: this branch never homes).
        IEnumerator Judgment(Vector2 center,float face,int damage,string id)
        {
            SkillMoments.Release(p,id,center);          // 出手时刻 (美术的特效接口)
            SkillMoments.Segment(p,id,0,2,center);      // 每段回调 0: the stones rise
            const int stones=10;
            float stand=JudgmentHold+.45f;
            for(int i=0;i<stones;i++)
            {
                float angle=i*Mathf.PI*2f/stones;
                var pos=center+new Vector2(Mathf.Cos(angle)*JudgmentRadius,Mathf.Sin(angle)*JudgmentRadius*RingDepth);
                // stand-in for the gravestones: the stone spike clip; stand-in for their runes: a gold flash on each
                if(!FxClip.Play("stone-pillar",Floor.Point(pos.x,pos.y),Floor.Order(pos.y)+1,width:.75f,seconds:.35f,hold:stand,share:true))
                {
                    var sr=Shape("墓碑",Floor.Point(pos.x,pos.y,.62f),new Vector2(.4f,1.25f),Stone);
                    sr.sortingOrder=Floor.Order(pos.y)+1; LanVisual.Track(sr); StartCoroutine(Drop(sr,stand+.35f));
                }
                if(!FxBurst.Flash(Floor.Point(pos.x,pos.y,.6f),Floor.Order(pos.y)+2,.7f,Gold,share:true))
                    FxClip.Play("spell-flash",Floor.Point(pos.x,pos.y,.6f),Floor.Order(pos.y)+2,width:.7f,tint:Gold,seconds:.45f,share:true);
            }
            SkillFx.Flash(Floor.Point(center.x,center.y,.6f),Gold,JudgmentRadius+1f,1f,JudgmentHold,share:true);
            Sound(GameAudio.Cue.Magic);
            // everyone inside the ring is held where they stand
            var held=new List<(Enemy enemy,object token,Vector2 at)>();
            foreach(var e in Enemy.AttackTargets.ToArray())
            {
                if(!Valid(e) || e.Cage || !InRing(e,center,JudgmentRadius)) continue;
                var token=new object();
                e.Stats.AddFlags(ActorFlag.Frozen,token);
                sealedEnemies.Add((e,token));
                held.Add((e,token,new Vector2(e.X,e.Depth)));
            }
            for(float t=0f;t<JudgmentHold && p && p.IsAlive;t+=Time.deltaTime)
            {
                foreach(var h in held) if(Valid(h.enemy)) { h.enemy.Body.x=h.at.x; h.enemy.Body.depth=h.at.y; }
                yield return null;
            }
            // the stone greatsword drops just ahead of her (stand-in: the library's holy-sword clip, which falls and
            // strikes in its first fifth of a second)
            var point=Clamp(center+Vector2.right*face*1.2f);
            bool live=p && p.IsAlive;
            if(live) Sound(GameAudio.Cue.StoneSword);
            if(live && !FxClip.Play("holy-sword",Floor.Point(point.x,point.y),Floor.Order(point.y)+8,width:2.6f,seconds:.6f,share:true))
            {
                var sword=Shape("审判石重剑",Floor.Point(point.x,point.y,4.2f),new Vector2(.53f,2.8f),Stone);
                LanVisual.Track(sword);
                var top=sword.transform.position; var ground=Floor.Point(point.x,point.y,1.4f);
                for(float t=0f;t<1f;t+=Time.deltaTime*6f) { sword.transform.position=Vector3.Lerp(top,ground,t); yield return null; }
                StartCoroutine(Drop(sword,.2f));
            }
            else if(live) yield return new WaitForSeconds(.12f);
            foreach(var h in held) { if(h.enemy) h.enemy.Stats.RemoveSource(h.token); sealedEnemies.Remove((h.enemy,h.token)); }
            if(!p || !p.IsAlive) yield break;
            SkillMoments.Segment(p,id,1,2,point);       // 每段回调 1: the sword lands, the shock goes out
            foreach(var e in Enemy.AttackTargets.ToArray())
                if(Valid(e) && InRing(e,center,JudgmentRadius)) Deal(e,damage,HitType.Down);
            Pulse(Floor.Point(point.x,point.y,.3f),Gold,3.1f);
            Pulse(Floor.Point(center.x,center.y,.15f),Gold,JudgmentRadius*2f,.35f);
            SkillFx.Flash(Floor.Point(point.x,point.y,.5f),Gold,JudgmentRadius+1.5f,1.4f,.4f,share:true);
        }

        IEnumerator Drop(SpriteRenderer sr,float after)
        {
            yield return new WaitForSeconds(after);
            if(sr) { LanVisual.End(sr); Destroy(sr.gameObject); }
        }

        readonly List<(Enemy enemy,object token)> sealedEnemies=new();

        void ClearSeals()
        {
            foreach(var seal in sealedEnemies) if(seal.enemy) seal.enemy.Stats.RemoveSource(seal.token);
            sealedEnemies.Clear();
        }
    }
}
