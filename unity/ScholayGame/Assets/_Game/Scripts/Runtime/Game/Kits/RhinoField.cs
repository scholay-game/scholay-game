using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// A charged, piercing throw followed by either a proximity trap or a travelling fissure.
    public sealed class RhinoField : MonoBehaviour
    {
        PlayerController owner;
        Vector2 origin, target, previous;
        float age, flight, power, facing, nextPulse, previousHeight = 1.15f;
        bool lava, deployed, triggered;
        int pulses;
        SpriteRenderer disc, shadow;
        RhinoFieldFootprint footprint;
        internal static readonly Vector2 MagnetArea = new(3.4f, 1.35f), LavaArea = new(1.45f, 1f);
        internal const int Segments = 5;
        internal static float SegmentX(float start,float facing,int i,float min,float max) =>
            Mathf.Clamp(start+facing*i*1.05f,min,max);
        static bool Contains(Enemy enemy, Vector2 centre, Vector2 radius)
        {
            if (!enemy || !enemy.Alive) return false;
            float dx=(enemy.X-centre.x)/radius.x, dz=(enemy.Depth-centre.y)/radius.y;
            return dx*dx+dz*dz<=1f;
        }
        readonly HashSet<Enemy> pierced = new HashSet<Enemy>();
        static readonly Color Magnet = new Color32(108,224,255,255);

        internal static void Throw(PlayerController owner, Vector2 target, bool lava, float power)
        {
            var field = new GameObject(lava ? "岩浆反射仪" : "磁暴陷阱").AddComponent<RhinoField>();
            field.owner = owner; field.target = target; field.lava = lava; field.power = power;
            field.facing = owner.Facing;
            field.origin = field.previous = new Vector2(owner.X + owner.Facing * .48f, owner.Depth);
            field.flight = Mathf.Clamp(.22f + Vector2.Distance(field.origin, target) * .034f, .22f, .62f);
            field.shadow = WorldUtil.Rect(field.transform,"影",Vector3.zero,new Vector2(.5f,.13f),
                new Color(0,0,0,.38f), 0,SpriteFactory.Kind.Circle);
            field.disc = WorldUtil.Rect(field.transform,"弹体",Vector3.zero,new Vector2(.7f,.7f),Color.white, 0);
            var sprite=GameSprites.Get(lava ? "rhino-magma-disc" : "rhino-magnet-trap");
            if (sprite)
            {
                field.disc.sprite = sprite;
                field.disc.transform.localScale = Vector3.one * (.74f / sprite.bounds.size.x);
            }
            field.Place(field.origin,1.15f);
            LanVisual.Track(field);
            field.footprint=RhinoFieldFootprint.Create(field.transform,lava);
            field.footprint.Place(target,field.facing,owner.minX,owner.maxX,-1,.62f);
            ChargeFeedback.Release(owner.Center,owner.Facing>0?0f:180f,power,owner.Body.SortingOrder+8);
        }

        void Place(Vector2 ground, float height)
        {
            shadow.transform.position=Floor.Point(ground.x,ground.y,.025f);
            shadow.sortingOrder=Floor.Order(ground.y)+1;
            disc.transform.position=Floor.Point(ground.x,ground.y,height);
            disc.sortingOrder=Floor.Order(ground.y)+6;
        }

        void Update()
        {
            if (!owner || !owner.IsAlive || owner.Def.id!="rhino") { Destroy(gameObject); return; }
            float dt=Time.deltaTime;
            if (dt<=0f) return;
            age+=dt;
            footprint.Place(target,facing,owner.minX,owner.maxX,triggered && lava ? Mathf.Max(0,pulses-1) : -1,
                triggered ? .92f : deployed ? .68f + .12f*Mathf.Sin(age*12f) : .6f);
            if (!deployed)
            {
                float t=Mathf.Clamp01(age/flight);
                var ground=Vector2.Lerp(origin,target,t);
                float lift=Mathf.Lerp(.8f,.20f,Mathf.InverseLerp(1.35f,2f,power));
                float h=Mathf.Lerp(1.15f,.19f,t)+lift*4*t*(1-t);
                Pierce(new Vector3(previous.x, previous.y, previousHeight),new Vector3(ground.x, ground.y, h));
                previous=ground;
                previousHeight=h;
                Place(ground,h);
                disc.transform.rotation=Quaternion.Euler(0,0,360f*t*facing);
                if (t<1f) return;
                deployed=true; age=0f;
                GameAudio.Action(GameAudio.Cue.Magic,target.x,lava?.78f:1.13f);
            }
            if (!triggered)
            {
                if (age>5f) {Destroy(gameObject);return;}
                if (!lava && !Enemy.AttackTargets.Exists(e=>Contains(e,target,MagnetArea)))
                {
                    disc.color=Color.Lerp(Color.white,Magnet,.5f+.5f*Mathf.Sin(age*10f));
                    return;
                }
                triggered=true;age=0f;
                nextPulse=lava ? .045f : .10f;
            }
            // Preserve the number of pulses across a slow frame.
            while (age>=nextPulse && pulses<(lava?Segments:4))
            {
                if (lava) Erupt(); else Discharge();
                pulses++;
                nextPulse += lava ? .155f : .30f;
            }
            if (pulses >= (lava?Segments:4) && age>=nextPulse) Destroy(gameObject);
        }

        // X, depth and airborne height are separate combat axes.
        void Pierce(Vector3 from, Vector3 to)
        {
            foreach(var enemy in Enemy.AttackTargets.ToArray())
            {
                if(!enemy || !enemy.Alive || pierced.Contains(enemy))continue;
                var bounds=new Bounds(new Vector3(enemy.X,enemy.Depth,enemy.Height+enemy.bodyHeight*.5f),
                    new Vector3(enemy.halfWidth*2f+.18f,.76f,enemy.bodyHeight+.25f));
                Vector3 delta=to-from;
                bool touched=bounds.Contains(from) || (delta.sqrMagnitude>.000001f &&
                    bounds.IntersectRay(new Ray(from,delta.normalized),out float distance) && distance<=delta.magnitude);
                if(!touched)continue;
                pierced.Add(enemy);
                DamageSystem.Deal(new DamagePacket {
                    attacker=owner,owner=owner,source=DamageSource.Skill,element=lava?Element.Fire:Element.Shock,
                    min=Mathf.RoundToInt(8f*power),max=Mathf.RoundToInt(11f*power),procCoef=.28f,
                    reaction=new HitInfo {type=HitType.Light,knock=.45f,dirX=facing,point=enemy.Center,chargePower=power,chargeAccent=true}
                },enemy);
            }
        }

        void Discharge()
        {
            int order=Floor.Order(target.y)+10;
            var pos=Floor.Point(target.x,target.y,.16f);
            float height=pulses==3 ? 3.1f : pulses==0 ? 2.85f : 2.4f;
            RhinoFieldFx.Play(RhinoFieldFx.Burst,pos,2f*MagnetArea.x,height,order,(pulses&1)!=0);
            DamagePulse(target,MagnetArea,pos);
            GameAudio.Action(pulses==0 || pulses==3 ? GameAudio.Cue.ChargeImpact : GameAudio.Cue.Magic,
                target.x,pulses==3 ? .80f : pulses==0 ? .94f : 1.09f);
        }

        void Erupt()
        {
            float x=SegmentX(target.x,facing,pulses,owner.minX,owner.maxX);
            var foot=Floor.Point(x,target.y,.055f);
            int order=Floor.Order(target.y)+10;
            footprint.Place(target,facing,owner.minX,owner.maxX,pulses,1f);
            LavaLayers(x,pulses);
            DamagePulse(new Vector2(x,target.y),LavaArea,foot);
            GameAudio.Action(GameAudio.Cue.GroundSlam,x,1.05f-pulses*.075f);
        }

        // The eruption's layers (planning/特效制作规范.md, the magma reflector sample): on the first pulse the scorched
        // ground and the fissure glow open along the whole line and linger after the last pulse; every pulse adds smoke,
        // basalt spikes, a lava spurt and sparks at its own point (mirrored every other pulse), a lava light and a shake.
        static readonly Color LavaLight = new(1f, .48f, .18f);
        void LavaLayers(float x,int pulse)
        {
            bool flip=facing<0f;
            float depth=target.y;
            int order=Floor.Order(depth);
            if (pulse==0)
            {
                float first=SegmentX(target.x,facing,0,owner.minX,owner.maxX);
                float last=SegmentX(target.x,facing,Segments-1,owner.minX,owner.maxX);
                SkillFx.Play("magma-scorch",Floor.Point((first+last)*.5f,depth),-16,flip,hold:1.4f,fade:.6f);
                SkillFx.Play("magma-fissure-glow",Floor.Point(first-facing*LavaArea.x,depth,.01f),-15,flip,
                    frameSeconds:.09f,hold:.5f,fade:.7f,brightness:.8f,stopAt:4);   // held at its brightest, then fades
            }
            bool turn=flip ^ ((pulse&1)!=0);
            var foot=Floor.Point(x,depth);
            bool final=pulse==Segments-1;
            SkillFx.Play("magma-smoke",foot,order+3,turn,fade:.3f,brightness:.55f);   // soot, not steam
            SkillFx.Play("magma-spikes",foot,order+4+pulse,turn,fade:.25f);
            SkillFx.Play("magma-spurt",foot,order+6+pulse,turn,brightness:final?1.25f:1f);
            SkillFx.Play("magma-sparks",foot,order+8+pulse,!turn);
            SkillFx.Flash(Floor.Point(x,depth,.6f),LavaLight,final?3.2f:2.5f,final?2.4f:1.5f,final?.6f:.4f, share: true);
            GameFeel.Shake(final?.26f:.09f,final?.32f:.12f);
        }

        void DamagePulse(Vector2 centre,Vector2 radius,Vector3 source)
        {
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!Contains(enemy,centre,radius)) continue;
                var result=DamageSystem.Deal(new DamagePacket {
                    attacker=owner,owner=owner,source=DamageSource.Skill,element=lava?Element.Fire:Element.Shock,
                    min=lava?18:13,max=lava?23:17,procCoef=lava?.42f:.30f,status=lava?StatusDef.Burn:StatusDef.Shock,statusStacks=1,
                    reaction=new HitInfo {type=lava?HitType.Launch:HitType.Light,knock=lava?1.5f:.2f,
                        shake=.10f,dirX=enemy.X>=centre.x?1f:-1f,point=enemy.Center}
                },enemy);
                if (!lava && result.damage>0 && enemy) RhinoFieldFx.Electrify(source,enemy);
            }
        }
    }
}

