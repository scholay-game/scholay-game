using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class WizardPractice
    {
        WizardSpell? form, fistSequence;
        int fistBeat;
        bool palm,whitePalm=true;
        const float WoodAppears=.42f, WoodLands=1.04f;
        float formStart,formEnd,formFacing,nextSpike,windupAt,contactAt;
        bool bite;
        SpriteRenderer shape;
        Sprite[] formFrames;
        readonly List<SpriteRenderer> concealed=new();
        GateState woodGate;
        PlayerController rider;
        readonly Dictionary<Enemy,int> yinSnapshot=new();
        static readonly string[] Forms={"anglerfish","stone-golem","lava-beast","vine-unicorn"};
        static readonly Dictionary<string,Sprite[]> motions=new();
        static Sprite[] Motion(string id)
        {
            if(!motions.TryGetValue(id,out var frames))
            {
                frames=Resources.LoadAll<Sprite>("Sprites/relie-"+id);
                System.Array.Sort(frames,(a,b)=>string.CompareOrdinal(a.name,b.name));
                motions.Add(id,frames);
            }
            return frames;
        }
        void StartForm(WizardSpell next,float seconds,GateState gate=null)
        {
            EndForm(); form=next; formStart=nextSpike=Time.time;formEnd=formStart+seconds; formFacing=hero.Facing;bite=false;
            woodGate=gate; windupAt=contactAt=float.NegativeInfinity;
            var obj=NewVisual(next+" · 元素形态");
            formFrames=Motion(Forms[(int)next]);
            shape=Draw(obj.transform,"形态","relie-practice-"+Forms[(int)next],Color.white,1f,SpriteFactory.Kind.Blob);
            if(next!=WizardSpell.Wood) ConcealHero();
            TickForm();
        }
        void ConcealHero()
        {
            if(concealed.Count>0) return;
            foreach(var sr in hero.View.GetComponentsInChildren<SpriteRenderer>(true))
                if(!sr.forceRenderingOff) { sr.forceRenderingOff=true; concealed.Add(sr); }
        }
        void EndForm()
        {
            if(rider) LeaveRider();
            if(woodGate!=null && hero && hero.Body) { hero.Body.height=0f; hero.Body.Sync(); }
            foreach(var sr in concealed) if(sr)sr.forceRenderingOff=false;
            concealed.Clear(); woodGate=null;form=null;
            if(shape) RemoveVisual(shape.transform.parent.gameObject);shape=null;
        }
        void TickForm()
        {
            if(!form.HasValue) return;
            if(Time.time>=formEnd || !hero.IsAlive){EndForm();return;}
            float t=Time.time-formStart, h=hero.Body.height, width=2.72f; float face=hero.Facing;
            int pose=0;
            shape.enabled=true;
            switch(form.Value)
            {
                case WizardSpell.Water:
                    face=formFacing;
                    if(t<.25f){width=1.15f;h+=.5f*Mathf.Sin(t/.25f*Mathf.PI);}
                    else if(t<.62f)
                    {
                        pose=1; width=.60f; h=-.08f; shape.enabled=t<.34f || t>.56f;
                        hero.Body.x=Clamp(At+Vector2.right*face*Time.deltaTime*5f).x;hero.Body.Sync();
                        if(Time.time>=nextSpike){Flash(At,Tide,.48f,.02f);nextSpike=Time.time+.12f;}
                    }
                    else
                    {
                        pose=t<.82f?2:3; width=2.7f;h+=.38f*Mathf.Sin((t-.62f)/.48f*Mathf.PI);
                        if(pose==3 && !bite){bite=true;Area(At+Vector2.right*face*.65f,1.4f,.75f,44,Element.Ice,HitType.Heavy);
                            GameAudio.Action(GameAudio.Cue.GroundSlam,hero.X);}
                    }
                    break;
                case WizardSpell.Earth: case WizardSpell.Lava:
                    bool lava=form==WizardSpell.Lava;
                    if(lava) width=3.0f*Mathf.Lerp(.32f,1f,Mathf.Clamp01(t/.65f));
                    if(lava && t<.65f && Time.time>=nextSpike){Flash(At,Ember,1.1f,.03f);nextSpike=Time.time+.14f;}
                    if(windupAt>contactAt && Time.time-windupAt<.56f) pose=1;
                    else if(Time.time-contactAt<.16f) pose=2;
                    else if(Time.time-contactAt<.38f || lava && t>.65f) pose=3;
                    break;
                case WizardSpell.Wood:
                    width=3.24f; pose=3;
                    if(woodGate!=null)
                    {
                        face=woodGate.facing;
                        shape.enabled=t>=WoodAppears;
                        if(t>=.16f)
                        {
                            ConcealHero();
                            float u=Mathf.InverseLerp(WoodAppears,WoodLands,t);
                            var foot=Clamp(woodGate.Mouth(woodGate.castDepth)+Vector2.right*face*Mathf.SmoothStep(0,2.65f,u));
                            hero.Body.x=foot.x;hero.Body.depth=foot.y;
                            hero.Body.height=h=.87f*4f*u*(1f-u);hero.Body.Sync();
                            pose=u<.13f?0:u<.65f?1:u<.9f?2:3;
                            if(t>=WoodLands) woodGate=null;
                        }
                    }
                    else if(hero.Moving) pose=(int)(t*8f)%4;
                    if(woodGate==null && Time.time>=nextSpike)
                    {
                        var nearby=new List<Enemy>();
                        foreach(var e in Enemy.AttackTargets)if(Within(e,At,3.8f,1.65f))nearby.Add(e);
                        if(nearby.Count>0)
                        {
                            var target=nearby[Random.Range(0,nearby.Count)];
                            StartCoroutine(Stake(target));
                        }
                        nextSpike=Time.time+.55f;
                    }
                    if(rider)
                    {
                        if(!rider.IsAlive || !hero.IsAlive)LeaveRider();
                        else {rider.Body.x=hero.X-.3f*face;rider.Body.depth=hero.Depth+.025f;
                            rider.Body.seatLift=1.08f+h;rider.Body.Sync();}
                    }
                    break;
            }
            if(formFrames.Length==4) shape.sprite=formFrames[pose];
            var fit=width/(shape.sprite.rect.width/shape.sprite.pixelsPerUnit);
            shape.transform.localScale=new Vector3(fit*face,fit,1);
            Place(shape,At,h,10);
        }
        IEnumerator Stake(Enemy target)
        {
            var at=AtEnemy(target);Flash(at,Moss,.7f,.04f);
            yield return new WaitForSeconds(.16f);
            if(!Active || !target || !target.Alive || form!=WizardSpell.Wood)yield break;
            at=AtEnemy(target);
            if(!FxClip.Play("vine-snare",Floor.Point(at.x,at.y),Floor.Order(at.y)+10,width:1.1f,share:true))
                Fx.Spawn(SpriteFactory.Kind.Bullet,Floor.Point(at.x,at.y,.15f),Moss,.30f,.85f,
                    Vector2.up*3.5f,angle:90,order:Floor.Order(at.y)+10);
            Hit(target,21,Element.Life,HitType.Launch);
        }
        static WizardPractice MountFor(PlayerController actor,out PlayerController candidate)
        {
            candidate=null;
            if(!actor || !actor.IsAlive || !actor.Level) return null;
            foreach(var h in actor.Level.Heroes)
            {
                if(!h || !h.gameObject.activeInHierarchy || !h.IsAlive || !(h.Kit is WizardKit kit) ||
                    !kit.Practice || kit.Practice.form!=WizardSpell.Wood || kit.Practice.woodGate!=null) continue;
                var m=kit.Practice;
                if(m.rider && (m.rider==actor || h==actor))return m;
                if(m.rider) continue;
                if(h!=actor)
                {
                    if(Distance(m.At,new Vector2(actor.X,actor.Depth))<=2.5f){candidate=actor;return m;}
                    continue;
                }
                float best=2.5f;
                foreach(var ally in h.Level.Heroes)
                {
                    if(!ally || ally==h || !ally.gameObject.activeInHierarchy || !ally.IsAlive)continue;
                    float dist=Distance(m.At,new Vector2(ally.X,ally.Depth));
                    if(dist<=best){candidate=ally;best=dist;}
                }
                if(candidate)return m;
            }
            return null;
        }
        internal static string RideHint(PlayerController actor)
        {
            var mount=MountFor(actor,out var ally);
            return !mount?null:mount.rider?"E 下独角兽":actor==mount.hero?"E 邀"+ally.Def.displayName+"骑乘":"E 骑独角兽";
        }
        internal static bool TryRide(PlayerController actor)
        {
            var mount=MountFor(actor,out var ally);
            if(!mount)return false;
            if(mount.rider)mount.LeaveRider();else mount.rider=ally;
            return true;
        }
        void LeaveRider()
        {
            if(!rider)return;
            rider.Body.seatLift=0;
            rider.Body.x=Clamp(At-Vector2.right*hero.Facing*1.15f).x;
            rider.Body.depth=hero.Depth;rider.Body.Sync();rider=null;
        }
        internal bool OnStrike()
        {
            bool punches=form==WizardSpell.Earth || form==WizardSpell.Lava;
            if(form==WizardSpell.Water || form==WizardSpell.Wood)return true;
            if(!punches && !palm && !fistSequence.HasValue)return false;
            GameAudio.Swing(hero,1);
            if(punches)
            {
                bool lava=form==WizardSpell.Lava;
                if(lava && Time.time-formStart<.65f)return true;
                contactAt=Time.time;
                TickForm();
                var point=At+Vector2.right*hero.Facing*1.09f;
                Flash(point,lava?Ember:Bone,1.37f);
                Area(point,1.16f,.6f,lava?42:33,lava?Element.Fire:Element.None,HitType.Heavy,lava?StatusDef.Burn:null);
                return true;
            }
            bool sequence=fistSequence.HasValue;
            bool white=!sequence?whitePalm:fistSequence==WizardSpell.Yang?fistBeat==3:fistBeat>0;
            bool triple=fistSequence==WizardSpell.Yin && white;
            var center=At+Vector2.right*hero.Facing*.97f;
            Flash(center,white?Bone:Violet,sequence?2.25f:1.2f,.8f);
            foreach(var e in Enemy.AttackTargets.ToArray())
            {
                if(!Within(e,center,sequence?1.9f:1.05f,sequence?1.02f:.55f) || !e.Status)continue;
                if(!white){e.Status.Apply(YinMark,1,hero);continue;}
                int count=e.Status.Stacks(YinMark);
                if(triple)
                {
                    if(!yinSnapshot.TryGetValue(e,out int saved))yinSnapshot[e]=saved=count;
                    count=saved;
                }
                if(count>0)Hit(e,17*count,Element.None,HitType.Heavy);
                if(!triple || fistBeat==3)e.Status.Clear(YinMark);
            }
            if(sequence && ++fistBeat>=4){fistSequence=null;yinSnapshot.Clear();}
            return true;
        }
    }
}
