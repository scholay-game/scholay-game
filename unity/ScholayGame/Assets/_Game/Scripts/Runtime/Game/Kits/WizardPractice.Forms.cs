using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 元素之灵's time left (土、火之灵 13 s, 木之灵 14 s) is the bar over her head, one green lamp that drains and blinks
    // red in the last 3 seconds (ITimedForm, PlayerController.Meter). The water spirit's dive is over in about a second
    // and shows none.
    internal sealed partial class WizardPractice : ITimedForm
    {
        const float FormBarFrom = 2f;
        static readonly string[] SpiritNames = { "水之灵", "土之灵", "火之灵", "木之灵" };
        public bool FormActive => form.HasValue && formEnd - formStart >= FormBarFrom;
        public float FormSecondsLeft => form.HasValue ? Mathf.Max(0f, formEnd - Time.time) : 0f;
        public float FormSeconds => formEnd - formStart;
        public string FormName => form.HasValue && (int)form.Value < SpiritNames.Length ? SpiritNames[(int)form.Value] : "";

        WizardSpell? form, fistSequence;
        int fistBeat;
        const float WoodAppears=.42f, WoodLands=1.04f;
        float formStart,formEnd,formFacing,nextSpike,windupAt,contactAt,hurtAt,stampAt;
        int formHits;   // her HitsTaken when the form last looked: a hit since then makes the spirit flinch
        float diveFrom;   // 空格+L at the jump's peak: the water spirit dives from this height into the floor
        bool bite;
        SpriteRenderer shape;
        Sprite[] formFrames;
        readonly List<SpriteRenderer> concealed=new();
        GateState woodGate;
        PlayerController rider;
        readonly Dictionary<Enemy,int> yinSnapshot=new();
        static readonly string[] Forms={"anglerfish","stone-golem","lava-beast","vine-unicorn"};
        // The spirits are drawn at the heroes' density (100 pixels a unit, point filter), 1:1, from one sheet each that
        // holds their motions one after another (PixelLab, 12-07/08):
        //   水之灵 (relie-water-spirit): 0–8 the small fish diving, 9–17 the giant fish's bite.
        //   土之灵 (relie-stone-golem-hd): 0–7 idle, 8–15 walk, 16–24 punch, 25–33 flinch.
        //   火之灵 (relie-lava-beast-hd): 0–8 rising out of its lava, 9–16 idle, 17–24 walk, 25–33 punch, 34–42 flinch.
        //   木之灵 (relie-vine-unicorn-hd): 0–8 the leap out of the door, 9–16 idle, 17–24 trot, 25–33 rearing and
        //   stamping (as its vines go up), 34–42 flinch.
        // A punch: 1–3 winding up, 4 the fist lands, 5–6 held out, 7–8 back. Forms names the old four-pose sheets.
        static readonly string[] PixelForms={"water-spirit","stone-golem-hd","lava-beast-hd","vine-unicorn-hd"};
        // where each motion starts in the sheet: the way in (rise or leap; -1 none), idle, walk, attack, flinch
        static readonly int[][] FormMotion={null,new[]{-1,0,8,16,25},new[]{0,9,17,25,34},new[]{0,9,17,25,34}};
        // 木之灵's saddle in every frame of its sheet, pixels from its feet (measured on the art): a rider sits there
        static readonly sbyte[] WoodSeatX={-8,-16,-32,-33,-15,0,10,5,-8, -8,-8,-8,-8,-8,-8,-8,-8, -8,-9,-10,-10,-8,-6,-5,-5,
            -8,-27,-38,-40,-40,-40,-27,-8,-8, -8,-13,-25,-27,-13,-5,-6,-7,-8};
        static readonly byte[] WoodSeatY={115,111,114,129,142,140,126,118,115, 115,115,115,115,115,115,115,115,
            115,116,118,119,120,119,117,116, 115,122,125,126,129,126,122,115,115, 115,115,115,116,115,115,115,115,115};
        const int WaterBite=9;
        // 水之灵's bite, from the giant fish's burst (t .62): the frame after each of these seconds. The jaws snap shut
        // (frame 6) when the bite lands (t .82).
        static readonly float[] BiteFrameAt={.04f,.08f,.12f,.16f,.20f,.25f,.38f};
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
        // Co-op guests are sent a form frame's name (relie-lava-beast-hd_12) or a door strip's (relie-spirit-gate_1-strip-07)
        // and take the same picture from the same sheet.
        internal static Sprite ResolveSprite(string name)
        {
            const string prefix="relie-";
            if(!name.StartsWith(prefix,System.StringComparison.Ordinal)) return null;
            string frameName=name;
            int strip=-1, mark=name.IndexOf(GateView.StripMark,System.StringComparison.Ordinal);
            if(mark>0)
            {
                if(!int.TryParse(name.Substring(mark+GateView.StripMark.Length),out strip)) return null;
                frameName=name.Substring(0,mark);
            }
            int cut=frameName.LastIndexOf('_');
            if(cut<=prefix.Length) return null;
            string id=frameName.Substring(prefix.Length,cut-prefix.Length);
            if(id!=GateArt && id!=CaptureArt && System.Array.IndexOf(Forms,id)<0 && System.Array.IndexOf(PixelForms,id)<0) return null;
            var frame=System.Array.Find(Motion(id),f=>f.name==frameName);
            if(!frame || mark<=0) return frame;
            var parts=GateView.Strips(frame);
            return strip>=0 && strip<parts.Length ? parts[strip] : null;
        }
        void StartForm(WizardSpell next,float seconds,GateState gate=null)
        {
            EndForm(); form=next; formStart=nextSpike=Time.time;formEnd=formStart+seconds; formFacing=hero.Facing;bite=false;
            woodGate=gate; windupAt=contactAt=hurtAt=stampAt=float.NegativeInfinity; formHits=hero.HitsTaken;
            diveFrom=next==WizardSpell.Water ? hero.Body.height : 0f;
            var obj=NewVisual(next+" · 元素形态");
            formFrames=Motion(PixelForms[(int)next]);
            shape=Draw(obj.transform,"形态","relie-practice-"+Forms[(int)next],Color.white,1f,SpriteFactory.Kind.Blob);
            LanVisual.Track(shape);   // co-op guests draw the form too; they find its frames by name (ResolveSprite)
            if(next!=WizardSpell.Wood) ConcealHero();
            TickForm();
        }
        /// A spirit stands in for her: co-op guests hide their copy of her too.
        internal bool Concealed { get; private set; }
        void ConcealHero()
        {
            Concealed=true;
            if(concealed.Count>0) return;
            foreach(var sr in hero.View.GetComponentsInChildren<SpriteRenderer>(true))
                if(!sr.forceRenderingOff) { sr.forceRenderingOff=true; concealed.Add(sr); }
        }
        void EndForm()
        {
            if(rider) LeaveRider();
            if(woodGate!=null && hero && hero.Body) { hero.Body.height=0f; hero.Body.Sync(); }
            foreach(var sr in concealed) if(sr)sr.forceRenderingOff=false;
            concealed.Clear(); Concealed=false; woodGate=null;form=null;
            if(shape) RemoveVisual(shape.transform.parent.gameObject);   // off the guests' screens too, at once
            shape=null;
        }
        // 土、火之灵's punch, from the moment it lands: the frame after each of these seconds (4 the fist lands … 8 back)
        static readonly float[] PunchFrameAt={.08f,.16f,.23f,.30f};
        // 木之灵's leap out of the door, by how far along the arc it is: the frame after each of these (1–3 rearing,
        // 4–6 in the air, 7 coming down, 8 standing as it lands)
        static readonly float[] WoodLeapAt={.05f,.11f,.18f,.40f,.62f,.82f,.93f,1f};
        const float FlinchFrame=.05f;
        static int After(float[] marks,float t){int n=0;foreach(float at in marks) if(t>=at) n++;return n;}
        void TickForm()
        {
            if(!form.HasValue) return;
            if(Time.time>=formEnd || !hero.IsAlive){EndForm();return;}
            float t=Time.time-formStart, h=hero.Body.height; float face=hero.Facing;
            int frame=0;
            bool shown=true;
            var motion=FormMotion[(int)form.Value];
            if(hero.HitsTaken!=formHits){formHits=hero.HitsTaken;hurtAt=Time.time;}
            float hurt=Time.time-hurtAt;
            bool flinch=hurt<9*FlinchFrame;
            switch(form.Value)
            {
                case WizardSpell.Water:
                    face=formFacing;
                    if(t<.25f)
                    {
                        float u=t/.25f;
                        frame=Mathf.Min(5,(int)(u*6f));   // the small fish tips its nose down into the floor
                        if(diveFrom>.05f)
                        {   // forward and down from the peak, gathering speed into the floor
                            hero.Body.height=h=diveFrom*(1f-u*u);
                            hero.Body.x=Clamp(At+Vector2.right*face*Time.deltaTime*4f).x;hero.Body.Sync();
                        }
                        else h+=.5f*Mathf.Sin(u*Mathf.PI);
                    }
                    else if(t<.62f)
                    {
                        if(hero.Body.height>0f){hero.Body.height=0f;hero.Body.Sync();}   // a long frame still ends the dive in the floor
                        h=-.08f;
                        // the small fish drawn 1:1 would lie on top of the floor, so it stays out of sight until the giant
                        // fish bursts out (the ripples above still show where it swims)
                        shown=false;
                        hero.Body.x=Clamp(At+Vector2.right*face*Time.deltaTime*5f).x;hero.Body.Sync();
                        if(Time.time>=nextSpike){Flash(At,Tide,.48f,.02f);nextSpike=Time.time+.12f;}
                    }
                    else
                    {
                        h+=.38f*Mathf.Sin((t-.62f)/.48f*Mathf.PI);
                        frame=WaterBite+1+After(BiteFrameAt,t-.62f);
                        if(t>=.82f && !bite){bite=true;Area(At+Vector2.right*face*.65f,1.4f,.75f,44,Element.Ice,HitType.Heavy);
                            GameAudio.Action(GameAudio.Cue.GroundSlam,hero.X);}
                    }
                    break;
                case WizardSpell.Earth: case WizardSpell.Lava:
                {
                    bool lava=form==WizardSpell.Lava;
                    if(lava && t<.65f && Time.time>=nextSpike){Flash(At,Ember,1.1f,.03f);nextSpike=Time.time+.14f;}
                    float landed=Time.time-contactAt, winding=Time.time-windupAt;
                    if(lava && t<.65f) frame=motion[0]+Mathf.Min(8,(int)(t/.65f*9f));   // up out of its lava pool
                    else if(landed<.38f) frame=motion[3]+4+After(PunchFrameAt,landed);
                    else if(flinch) frame=motion[4]+Mathf.Min(8,(int)(hurt/FlinchFrame));
                    // K: the fist draws back until her strike lands (OnStrike); a hit on her calls the punch off
                    else if(windupAt>contactAt && windupAt>hurtAt && winding<.56f) frame=motion[3]+1+Mathf.Min(2,(int)(winding/.07f));
                    else if(hero.Moving) frame=motion[2]+(int)(t/.09f)%8;
                    else frame=motion[1]+(int)(t/.12f)%8;
                    break;
                }
                case WizardSpell.Wood:
                    if(woodGate!=null)
                    {
                        face=woodGate.facing;
                        shown=t>=WoodAppears;
                        frame=motion[0];
                        if(t>=.16f)
                        {
                            ConcealHero();
                            float u=Mathf.InverseLerp(WoodAppears,WoodLands,t);
                            var foot=Clamp(woodGate.Mouth(woodGate.castDepth)+Vector2.right*face*Mathf.SmoothStep(0,2.65f,u));
                            hero.Body.x=foot.x;hero.Body.depth=foot.y;
                            hero.Body.height=h=.87f*4f*u*(1f-u);hero.Body.Sync();
                            frame=motion[0]+After(WoodLeapAt,u);
                            if(t>=WoodLands) woodGate=null;
                        }
                    }
                    else if(flinch) frame=motion[4]+Mathf.Min(8,(int)(hurt/FlinchFrame));
                    else if(hero.Moving) frame=motion[2]+(int)(t/.09f)%8;
                    else if(Time.time-stampAt<9*.055f) frame=motion[3]+Mathf.Min(8,(int)((Time.time-stampAt)/.055f));
                    else frame=motion[1]+(int)(t/.12f)%8;
                    if(woodGate==null && Time.time>=nextSpike)
                    {
                        var nearby=new List<Enemy>();
                        foreach(var e in Enemy.AttackTargets)if(Within(e,At,3.8f,1.65f))nearby.Add(e);
                        if(nearby.Count>0)
                        {
                            var target=nearby[Random.Range(0,nearby.Count)];
                            StartCoroutine(Stake(target));
                            if(Time.time-stampAt>1.1f) stampAt=Time.time;   // standing, it rears and stamps as its vines go up
                        }
                        nextSpike=Time.time+.55f;
                    }
                    if(rider)
                    {
                        if(!rider.IsAlive || !hero.IsAlive)LeaveRider();
                        else
                        {   // on its saddle in this frame (WoodSeatX/Y), at its size for this depth
                            int f=Mathf.Clamp(frame,0,WoodSeatX.Length-1);
                            float k=DepthBody.Scale(hero.Depth);
                            rider.Body.x=hero.X+(WoodSeatX[f]/100f-.25f)*k*face;rider.Body.depth=hero.Depth+.025f;
                            rider.Body.seatLift=h+(WoodSeatY[f]/100f-.36f)*k;rider.Body.Sync();
                        }
                    }
                    break;
            }
            if(shape.enabled && !shown) LanVisual.End(shape);   // under the floor: off the guests' screens at once
            shape.enabled=shown;
            if(formFrames.Length>0)
            {   // 1:1 like the heroes, at their size for this depth (DepthScaleDriver)
                shape.sprite=formFrames[Mathf.Clamp(frame,0,formFrames.Length-1)];
                float k=DepthBody.Scale(hero.Depth);
                shape.transform.localScale=new Vector3(k*face,k,1);
            }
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
            if(!punches && !fistSequence.HasValue)return false;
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
            // 少阳拳 / 少阴拳: a black fist lays 两仪掌法's 阴 (no damage), a white one sets it off
            bool white=fistSequence==WizardSpell.Yang?fistBeat==3:fistBeat>0;
            bool triple=fistSequence==WizardSpell.Yin && white;
            var center=At+Vector2.right*hero.Facing*.97f;
            Flash(center,white?Bone:Violet,2.25f,.8f);
            foreach(var e in Enemy.AttackTargets.ToArray())
            {
                if(!Within(e,center,1.9f,1.02f) || !e.Status)continue;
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
            if(++fistBeat>=4){fistSequence=null;yinSnapshot.Clear();}
            return true;
        }
    }
}
