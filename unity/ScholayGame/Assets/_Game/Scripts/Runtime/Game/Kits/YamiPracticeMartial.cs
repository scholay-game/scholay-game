using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class YamiPracticeCombat
    {
        static readonly StatusDef Bleed=new() {id="yami-ranger-bleed",name="流血",duration=4f,maxStacks=1,
            tickInterval=.6f,tickPerStack=6f,color=new Color32(201,66,80,255)};
        internal bool UnarmedStyle => Time.time<legUntil || Time.time<fistUntil || Time.time<handUntil;

        // The controller calls this on the ordinary K impact frame, once per swing even on a miss.
        internal bool OnStrike(int stage,bool airborne)
        {
            if(!UnarmedStyle) return false;
            bool kick=Time.time<legUntil;
            float reach=p.MeleeReach(stage);
            var mid=p.Center+Vector3.right*p.Facing*(reach*.5f);
            HandTrail(mid,kick?Water:Gold,reach,p.Facing,kick?28f:-8f);
            var clip=p.assets.Clip(kick?"giraffe-jump":"giraffe-interact");
            p.PracticePose(clip,.55f);
            Sound(kick?GameAudio.Cue.SwingHoof:GameAudio.Cue.SwingHeavy);
            foreach(var e in Enemy.AttackTargets.ToArray())
            {
                if(!Valid(e)) continue;
                float ahead=(e.X-p.X)*p.Facing;
                if(ahead<-.3f || ahead>reach || Mathf.Abs(e.Depth-p.Depth)>.55f || Mathf.Abs(e.Height-p.Body.height)>1.9f) continue;
                Deal(e,Mathf.RoundToInt(p.Def.meleeDamage*(1f+stage*.2f)),stage==2?HitType.Down:HitType.Light,
                    source:DamageSource.Melee);
            }
            if(!kick && Time.time<handUntil) PortalPunch();
            return true;
        }

        void HandTrail(Vector3 pos,Color color,float reach,float face,float angle)
        {
            if(FxClip.Play("trail-arc",pos,1600,width:reach*.8f,angle:angle*face,flip:face<0,tint:color,seconds:.16f,share:true)) return;
            var sr=Shape("近战轨迹",pos,new Vector2(reach*.7f,.12f),color,SpriteFactory.Kind.Bullet);
            sr.transform.rotation=Quaternion.Euler(0,0,angle*face); Destroy(sr.gameObject,.105f);
        }

        const float BackKickHop=1.6f;   // half an L back-hop

        bool BodyArt(int slot)
        {
            if(slot==0) StartCoroutine(BackKick());
            else
            {
                if(slot==1) fistUntil=Time.time+60f;
                else if(slot==2) legUntil=Time.time+30f;
                else handUntil=Time.time+10f;
                Pulse(p.Center,slot==3?Violet:slot==2?Water:Gold,1.8f);
                Sound(GameAudio.Cue.Magic);
            }
            return true;
        }

        // 后撩踢 (K+L): the kick launches at once, then she rides it back in a short low hop.
        IEnumerator BackKick()
        {
            performing=true; p.CancelRangedInput();
            float face=p.Facing; var from=At;
            var kick=p.assets.Clip("giraffe-jump"); var hop=p.assets.Clip("giraffe-dodge");
            p.PracticePose(kick,.45f);
            Area(from+Vector2.right*face*.92f,.98f,.65f,37,HitType.Launch);
            HandTrail(p.Center+Vector3.right*face*.65f,Gold,1.65f,face,54f);
            Sound(GameAudio.Cue.SwingHoof);
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.12f) { p.PracticePose(kick,Mathf.Lerp(.45f,.66f,t)); yield return null; }
            for(float t=0;t<1 && Steady;t+=Time.deltaTime/.3f)
            {
                p.Body.x=Clamp(from-Vector2.right*face*BackKickHop*Mathf.SmoothStep(0f,1f,t)).x;
                p.Body.height=Mathf.Sin(t*Mathf.PI)*.38f;
                p.PracticePose(hop,t); yield return null;
            }
            performing=false;
            if(Steady) p.Teleport(p.X,p.Depth,face);   // a hit mid-hop leaves the hurt or knockdown to the controller
        }
        bool Steady => p && p.IsAlive && p.State is not (PlayerState.Hurt or PlayerState.Down);

        void PortalPunch()
        {
            Enemy target=null; int choices=0;
            var camera=Camera.main;
            foreach(var e in Enemy.AttackTargets)
            {
                if(!Valid(e)) continue;
                if(camera)
                {
                    var vp=camera.WorldToViewportPoint(e.Center);
                    if(vp.z<=0 || vp.x<0 || vp.x>1 || vp.y<0 || vp.y>1) continue;
                }
                if(Random.Range(0,++choices)==0) target=e;
            }
            if(!target) return;
            float angle=Random.Range(0,8)*Mathf.PI/4f;
            var radial=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0f);
            var gate=target.Center+radial*1.55f;
            // the black hand's portal opens beside the target and lashes it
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
            Deal(target,31,HitType.Heavy);
        }

        const string TechniqueCore = "giraffe.tajriba.technique.core";

        // 侧身挑弓 (长按 K 接招, M3; was 挥弓): the long bow sweeps up from below, reaching farther than a plain swing,
        // and the one in front is flicked up; she hops back after it. 硬扛: the bow took the blow, so she pushes off it
        // and backs off farther. 精准: she slipped the blow, flicks the attacker up and looses an arrow after it.
        const string BowFlickClip = "giraffe-bow-leaf-bow-flick";
        static readonly Vector2Int BowFlickStep = new(4, 7), BowFlickHopFrames = new(4, 6);
        internal const float BowFlickHop = 1.6f, BowFlickTankedHop = 2.5f;
        const int BowFlickDamage = 39, FollowArrowDamage = 24;
        /// The catch outcome of the last 侧身挑弓, for tests.
        internal CatchResult LastBowFlick { get; private set; }

        bool BowFlick()
        {
            var clip=p.assets.Clip(BowFlickClip);
            if(!clip) return false;
            var caught=p.TakeCatch(TechniqueCore,out float power);
            LastBowFlick=caught;
            int damage=Mathf.RoundToInt(BowFlickDamage*RunSkillTuning.Power(p.RunSkillLevel(TechniqueCore))*power);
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
                p.Say("攒劲 · 侧身挑弓");
            }
            else if(caught==CatchResult.Precise) p.Say("精准接招 · 闪身挑弓");
            bool struck=false;
            for(float t=0f;t<end;t+=Time.deltaTime)
            {
                if(!Steady) { performing=false; yield break; }   // a hit: the hurt or knockdown takes over
                hop.Tick(t);
                p.PracticePose(clip,t/end);
                if(!struck && t>=impact)
                {
                    struck=true;
                    var pos=At+Vector2.right*face*1.15f;   // the long bow reaches past a plain swing
                    var first=Nearest(pos,1.4f);
                    Area(pos,1.25f,.62f,damage,HitType.Launch);
                    Sound(GameAudio.Cue.SwingBow);
                    HandTrail(Floor.Point(pos.x,pos.y,.75f),Leaf,1.9f,face,66f);
                    if(caught==CatchResult.Precise) StartCoroutine(FollowArrow(first,face));
                }
                yield return null;
            }
            hop.Finish();
            performing=false;
            if(Steady) p.Teleport(p.X,p.Depth,face);
        }

        // 精准 侧身挑弓: an arrow after the one flicked up
        IEnumerator FollowArrow(Enemy target,float face)
        {
            yield return new WaitForSeconds(.12f);
            if(!p || !p.IsAlive) yield break;
            if(!Valid(target)) target=Nearest(At+Vector2.right*face*2f,3f);
            var to=Valid(target) ? new Vector2(target.X,target.Depth) : At+Vector2.right*face*8f;
            Sound(GameAudio.Cue.Shot);
            yield return Flight(At,to,FollowArrowDamage,Gold,homing:Valid(target) ? target : null,loft:.35f,
                initialHeight:.85f+p.Body.height,speed:24f);
        }

        bool Technique(int slot)
        {
            if(slot==0) return BowFlick();
            Enemy target=null;
            if(slot==3)
            {
                float best=1.8f;
                foreach(var e in Enemy.AttackTargets)
                {
                    if(!Valid(e) || Mathf.Abs(e.Depth-p.Depth)>.66f) continue;
                    float ahead=(e.X-p.X)*p.Facing;
                    if(ahead>=-.18f && ahead<=best) {target=e;best=ahead;}
                }
                if(!target) {p.Say("靠近敌人后再抓取");return false;}
            }
            StartCoroutine(TechniqueSequence(slot,target)); return true;
        }

        IEnumerator TechniqueSequence(int slot,Enemy target)
        {
            performing=true; p.CancelRangedInput();
            float face=p.Facing;
            if(slot==1)
            {
                var jump=p.assets.Clip("giraffe-jump"); var bow=p.assets.Clip("giraffe-bow-leaf-melee");
                for(float t=0;t<1 && p.IsAlive;t+=Time.deltaTime/.34f)
                {
                    p.PracticePose(t<.6f?jump:bow,t);p.Body.height=Mathf.Sin(t*Mathf.PI)*1.45f;
                    p.Body.x=Clamp(At+Vector2.right*face*Time.deltaTime*3.1f).x;yield return null;
                }
                p.Body.height=0;
                if(p.IsAlive)
                {
                    var hit=At+Vector2.right*face*.62f; Area(hit,1.15f,.65f,31,HitType.Heavy);
                    Sound(GameAudio.Cue.SwingBow); var landing=At;
                    for(float t=0;t<1 && p.IsAlive;t+=Time.deltaTime/.40f)
                    {
                        p.Body.x=Clamp(landing-Vector2.right*face*t*1.45f).x;
                        p.Body.height=Mathf.Sin(t*Mathf.PI)*1.1f;p.PracticePose(jump,t);yield return null;
                    }
                    p.Body.height=0;
                    for(int i=0;i<3 && p.IsAlive;i++)
                    {
                        StartCoroutine(Flight(At,At+Vector2.right*face*13,34,Gold));
                        Sound(GameAudio.Cue.Shot);yield return new WaitForSeconds(.085f);
                    }
                }
            }
            else if(slot==2)
            {
                var slide=p.assets.Clip("giraffe-dodge");var from=At;
                var victims=new System.Collections.Generic.HashSet<Enemy>();
                for(float t=0;t<1 && p.IsAlive;t+=Time.deltaTime/.26f)
                {
                    p.Body.x=Clamp(from+Vector2.right*face*2.65f*t).x;
                    p.PracticePose(slide,t);
                    foreach(var e in Enemy.AttackTargets.ToArray())
                        if(Valid(e) && Mathf.Abs(e.X-p.X)<1.12f && Mathf.Abs(e.Depth-p.Depth)<.65f && victims.Add(e))
                            Deal(e,21,HitType.Launch);
                    yield return null;
                }
                for(int i=0;i<4 && p.IsAlive;i++)
                {
                    p.PracticePose(p.assets.Clip(i==1?"giraffe-interact":"giraffe-bow-leaf-melee-2"),(i+1)/5f);
                    foreach(var e in victims) if(Valid(e))
                    {
                        Deal(e,i==3?25:13,i==3?HitType.Heavy:HitType.Light,status:i==3?Bleed:null);
                        HandTrail(e.Center,i==3?Water:Gold,1.4f,face,35f-i*16f);
                    }
                    Sound(i==1?GameAudio.Cue.SwingHoof:GameAudio.Cue.SwingBow);
                    yield return new WaitForSeconds(.11f);
                }
            }
            else
            {
                var token=new object();
                target.Stats.AddFlags(ActorFlag.Frozen,token);sealedEnemies.Add((target,token));
                for(int i=0;i<5 && Valid(target) && p.IsAlive;i++)
                {
                    p.Body.x=Clamp(new Vector2(target.X-(i<2?.7f:.25f)*face,target.Depth)).x;
                    p.Body.depth=target.Depth;
                    p.PracticePose(p.assets.Clip(i<2?"giraffe-bow-leaf-melee-2":"giraffe-bow-leaf-air-shot-down"),i<2?.55f:.8f);
                    if(i<2)
                    {
                        Deal(target,i==1?28:18,i==1?HitType.Down:HitType.Heavy);
                        HandTrail(target.Center,Gold,1.35f,face,i==1?-40:5);
                    }
                    else
                    {
                        Fx.Spawn(SpriteFactory.Kind.Bullet,target.Center+Vector3.up*.7f,Gold,.13f,.65f,Vector2.down*6f,angle:-90,order:1600,art:"shot-arrow");
                        Deal(target,27,HitType.Down,arrow:true); Sound(GameAudio.Cue.Shot);
                    }
                    yield return new WaitForSeconds(.16f);
                }
                if(target) target.Stats.RemoveSource(token);
                sealedEnemies.Remove((target,token));
            }
            performing=false;
            if(p.IsAlive) p.Teleport(p.X,p.Depth,face);
        }
    }

    public partial class PlayerController
    {
        internal void PracticePose(LayeredClip clip,float progress)
        {
            if(!clip) return;
            Frame(clip,Mathf.Clamp(Mathf.FloorToInt(progress*clip.FrameCount),0,clip.FrameCount-1));
            showWeapon=false;
        }
    }
}

