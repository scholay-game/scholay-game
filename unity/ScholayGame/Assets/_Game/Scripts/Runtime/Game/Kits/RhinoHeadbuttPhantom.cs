using UnityEngine;

namespace ScholayGame
{
    internal sealed class RhinoHeadbuttPhantom : MonoBehaviour
    {
        const float FlightSeconds = .62f, Width = 2.82f, ImpactRadius = 2.25f, ImpactDepth = 1.15f;
        PlayerController caster;
        SpriteRenderer ghost, shadow, landing;
        float age, facing, startX, endX, lane;

        internal static void Release(PlayerController owner)
        {
            var obj = new GameObject("恶魔头锤 · 犀牛幻影");
            obj.transform.SetParent(owner.Level.transform,false);
            var flight = obj.AddComponent<RhinoHeadbuttPhantom>();
            flight.caster = owner;
            flight.facing = owner.Facing;
            flight.lane = owner.Depth;
            flight.startX = owner.X + .52f * owner.Facing;
            flight.endX = Mathf.Clamp(owner.X + 4.35f * owner.Facing,owner.minX,owner.maxX);
            flight.Draw();
            LanVisual.Track(flight);
            GameAudio.Action(GameAudio.Cue.SwingHeavy,owner.X,.72f);
        }

        void Draw()
        {
            int order = Floor.Order(lane);
            var destination = Floor.Point(endX,lane,.055f);
            landing = WorldUtil.Rect(transform,"落地范围",destination,
                new Vector2(2f * ImpactRadius,2f * ImpactDepth * DepthBody.DepthToScreen),
                new Color32(255,177,113,165),order + 1,SpriteFactory.Kind.Ring);
            if (FxClip.Loop(landing,"reticle"))
            {
                var mark = FxClip.Size("reticle");
                landing.transform.localScale = new Vector3(2f * ImpactRadius / mark.x,2f * ImpactDepth * DepthBody.DepthToScreen / mark.y,1f);
            }
            shadow = WorldUtil.Rect(transform,"空中投影",Vector3.zero,Vector2.one,
                new Color32(48,33,56,132),order + 2,SpriteFactory.Kind.Blob);
            ghost = GameSprites.World(transform,"犀牛幻影","fx-rhino-headbutt-phantom",Vector3.zero,Width,
                new Color32(224,197,255,182),order + 12,SpriteFactory.Kind.Blob,new Vector2(Width,1.55f));
            if (!GameSprites.Get("fx-rhino-headbutt-phantom"))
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
            RhinoStrikes.MartialHit(caster,endX,lane,ImpactRadius,ImpactDepth,0f,2.1f,72,HitType.Down,8.5f,0f,true);
            RhinoStrikes.Stamp(endX,lane,ImpactRadius);
            GameAudio.Action(GameAudio.Cue.GroundSlam,endX,.77f);
            GameFeel.Shake(.13f,.16f);
            Destroy(gameObject);
        }
    }
}
