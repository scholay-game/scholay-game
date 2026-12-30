using UnityEngine;

namespace ScholayGame
{
    // 恶魔头锤 (rhino.tajriba.technique.ult; 主创 12-21): the phantom flies straight ahead on a parabola and lands with one big
    // hit around its landing spot that knocks everyone down. 600 at skill level 1, times the move's level power.
    internal sealed class RhinoHeadbuttPhantom : MonoBehaviour
    {
        internal const float FlightSeconds = .62f, Width = 2.82f, ImpactRadius = 3f, ImpactDepth = 1.45f, Reach = 4.35f;
        internal const int Damage = 600;
        PlayerController caster;
        SpriteRenderer ghost, shadow, landing;
        float age, facing, startX, endX, lane, power = 1f;

        /// power: the move's level power (RhinoStrikes.strikePower), for the landing's damage.
        internal static void Release(PlayerController owner, float power = 1f)
        {
            var obj = new GameObject("恶魔头锤 · 犀牛幻影");
            obj.transform.SetParent(owner.Level.transform,false);
            var flight = obj.AddComponent<RhinoHeadbuttPhantom>();
            flight.caster = owner;
            flight.power = power;
            flight.facing = owner.Facing;
            flight.lane = owner.Depth;
            flight.startX = owner.X + .52f * owner.Facing;
            flight.endX = Mathf.Clamp(owner.X + Reach * owner.Facing,owner.minX,owner.maxX);
            flight.Draw();
            LanVisual.Track(flight);
            GameAudio.Action(GameAudio.Cue.PhantomRoar,owner.X);
        }

        void Draw()
        {
            int order = Floor.Order(lane);
            var destination = Floor.Point(endX,lane,.055f);
            landing = WorldUtil.Rect(transform,"落地范围",destination,
                new Vector2(2f * ImpactRadius,2f * ImpactDepth * DepthBody.DepthToScreen),
                new Color32(255,177,113,165),order + 1,SpriteFactory.Kind.Ring);
            FloorDecal.Target(landing,endX,lane,ImpactRadius,landing.color,ImpactDepth);
            shadow = WorldUtil.Rect(transform,"空中投影",Vector3.zero,Vector2.one,
                new Color32(48,33,56,132),order + 2,SpriteFactory.Kind.Blob);
            ghost = GameSprites.World(transform,"犀牛幻影","fx-rhino-herd-2",Vector3.zero,Width,
                new Color32(224,197,255,182),order + 12,SpriteFactory.Kind.Blob,new Vector2(Width,1.55f));
            if (!GameSprites.Get("fx-rhino-herd-2"))
            {
                var pose = caster.assets.Clip("rhino-strike-rush",caster.Def.idleClipId);
                if (pose && pose.FrameCount > 0 && pose.body[0])
                {
                    ghost.sprite=pose.body[0];
                    ghost.transform.localScale=Vector3.one * (Width / ghost.sprite.bounds.size.x);
                }
            }
            ghost.flipX = facing < 0f;
            Place(0f);
        }

        void Place(float t)
        {
            float x = Mathf.Lerp(startX,endX,t);
            float arc = 4f * t * (1f - t);
            float height = Mathf.Lerp(1.02f,.59f,t) + 2.05f * arc;
            var center = Floor.Point(x,lane,height);
            ghost.transform.rotation = Quaternion.Euler(0f,0f,Mathf.Lerp(21f,-36f,t) * facing);
            ghost.sprite = RhinoStampede.Running(age * 2.6f);   // it gallops on in the air (万犀's herd, 12-25)
            ghost.transform.position += center - ghost.bounds.center;
            shadow.transform.position = Floor.Point(x,lane,.035f);
            shadow.transform.localScale = new Vector3(Mathf.Lerp(1.78f,.85f,arc) / .32f,
                Mathf.Lerp(.39f,.2f,arc) / .32f,1f);
            shadow.color = new Color(.15f,.09f,.17f,Mathf.Lerp(.48f,.25f,arc));
            landing.color = new Color(1f,.69f,.43f,Mathf.Lerp(.36f,.93f,t));
        }

        void Update()
        {
            if (!caster || !caster.gameObject.activeInHierarchy || !caster.IsAlive)
            {
                Destroy(gameObject);
                return;
            }
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / FlightSeconds);
            Place(t);
            if (t < 1f) return;
            SkillMoments.Release(caster,"rhino.tajriba.technique.ult",new Vector2(endX,lane));   // 出手时刻 (美术的特效接口)
            RhinoStrikes.MartialHit(caster,endX,lane,ImpactRadius,ImpactDepth,0f,2.4f,Damage,HitType.Down,8.5f,0f,true,power,"rhino.tajriba.technique.ult");
            RhinoStrikes.Stamp(endX,lane,ImpactRadius);
            FxClip.Play("ground-slam",Floor.Point(endX,lane),Floor.Order(lane) + 3,width:2f * ImpactRadius,
                squash:DepthBody.DepthToScreen,share:true);
            FxClip.Play("rock-impact",Floor.Point(endX,lane),Floor.Order(lane) + 4,width:2.4f,squash:.8f,share:true);
            GameAudio.Action(GameAudio.Cue.GroundSlam,endX,.7f);
            GameFeel.Shake(.2f,.22f);
            Destroy(gameObject);
        }
    }
}
