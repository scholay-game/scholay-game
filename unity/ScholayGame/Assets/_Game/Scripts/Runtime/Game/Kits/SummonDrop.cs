using UnityEngine;

namespace ScholayGame
{
    /// How the second summons (summons-v2) come and go: down from above the picture onto their feet, and up out of it again.
    /// The clips hold whole bodies only (scripts/pixellab_summons_v2.py): summon-<name>-appear is the falling body up to
    /// impactFrame and the landing from there; summon-<name>-leave is the crouch up to impactFrame and the body in the air
    /// from there. The height is this code's, so nobody is seen cut off half way.
    internal static class SummonDrop
    {
        internal const float FallSeconds = .28f, RiseSeconds = .34f, Height = 9f;

        internal static LayeredClip Clip(GameAssets assets, string name, string part) =>
            assets ? assets.Clip("summon-" + name + "-" + part) : null;

        /// How long the arrival takes: the fall, then the landing frames.
        internal static float ArriveSeconds(LayeredClip appear) =>
            !appear || appear.FrameCount == 0 ? 0f : FallSeconds + appear.FrameStart(appear.FrameCount) - appear.FrameStart(Ground(appear));

        static int Ground(LayeredClip clip) => Mathf.Clamp(clip.impactFrame, 0, clip.FrameCount - 1);

        /// `t` seconds into the arrival: the body to show and how high it is.
        internal static Sprite Arriving(LayeredClip appear, float t, out float height)
        {
            int ground = Ground(appear);
            if (t < FallSeconds)
            {
                float s = Mathf.Clamp01(t / FallSeconds);
                height = Height * (1f - s * s);
                return appear.body[Mathf.Clamp((int)(s * ground), 0, Mathf.Max(0, ground - 1))];
            }
            height = 0f;
            return appear.body[appear.FrameAt(t - FallSeconds + appear.FrameStart(ground))];
        }

        /// `t` seconds into the exit; null once it is out of the picture.
        internal static Sprite Leaving(LayeredClip leave, float t, out float height)
        {
            int air = Ground(leave);
            float crouch = leave.FrameStart(air);
            height = 0f;
            if (t < crouch) return leave.body[leave.FrameAt(t)];
            float s = (t - crouch) / RiseSeconds;
            if (s >= 1f) return null;
            height = Height * s;
            return leave.body[Mathf.Clamp(air + (int)(s * (leave.FrameCount - air)), air, leave.FrameCount - 1)];
        }

        /// The dark patch under a summon's feet, drawn under every actor. Width in world units.
        internal static SpriteRenderer Shadow(Transform parent)
        {
            var go = new GameObject("shadow");
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SceneAmbience.Contact;
            sr.sortingOrder = -10;
            FloorShade.On(sr);
            return sr;
        }

        /// Wider than this it stands on four feet, and no darker patch lies between them.
        const float FourLegs = 1.6f;
        /// `body`: what stands on it. Its shadow is laid by FloorShade, on a guest's machine too.
        internal static void Shade(SpriteRenderer shadow, float x, float depth, float width, float height, SpriteRenderer body)
        {
            if (!shadow) return;
            float s = DepthBody.Scale(depth);
            var shade = FloorShade.On(shadow);
            if (shade.Parts.Count == 0) shade.Parts.Add(body);
            shade.Say(Floor.Point(x, depth), height, width * s * FloorShadow.Wide, FloorShadow.Flat, width > FourLegs ? 0f : width * s);
        }

        /// Not the clip's first frame: a flat pale bar, which shows as one at a big body's size.
        internal static void Dust(float x, float depth, float width) =>
            FxClip.Play("land-dust", Floor.Point(x, depth), Floor.Order(depth) - 1, width: width, first: 1, share: true);
    }

    /// The body of a summon on its way out: a picture only. Whoever it belonged to has dropped it already, so nothing in a
    /// fight waits for it.
    internal sealed class SummonLeaving : MonoBehaviour
    {
        LayeredClip clip;
        SpriteRenderer art, shadow;
        float began, x, depth, width;

        /// Plays summon-<name>-leave where the summon stood. False when there is no such clip.
        internal static bool Play(Transform room, GameAssets assets, string name, float x, float depth, bool flip, int order, float width, float size = 1f)
        {
            var clip = SummonDrop.Clip(assets, name, "leave");
            if (!clip || clip.FrameCount == 0) return false;
            var go = new GameObject("summon-leave " + name);
            go.transform.SetParent(room, false);
            var s = go.AddComponent<SummonLeaving>();
            s.clip = clip; s.x = x; s.depth = depth; s.width = width; s.began = Time.time;
            s.art = go.AddComponent<SpriteRenderer>();
            if (ActorLighting.SharedMaterial) s.art.sharedMaterial = ActorLighting.SharedMaterial;
            s.art.flipX = flip;
            s.art.sortingOrder = order;
            go.transform.localScale = Vector3.one * DepthBody.Scale(depth) * size;
            s.shadow = SummonDrop.Shadow(go.transform);
            s.LateUpdate();
            LanVisual.Track(s);
            return true;
        }

        void LateUpdate()
        {
            var sprite = SummonDrop.Leaving(clip, Time.time - began, out float height);
            if (!sprite) { LanVisual.End(this); Destroy(gameObject); enabled = false; return; }
            art.sprite = sprite;
            transform.position = Floor.Point(x, depth, height);
            SummonDrop.Shade(shadow, x, depth, width, height, art);
        }
    }

    /// A follower with an entrance of its own (PlayerController.AddFollower leaves the summon puff out).
    internal interface ISummonEntrance { bool HasEntrance { get; } }

    internal sealed class SummonEntrance : MonoBehaviour, ISummonEntrance { public bool HasEntrance => true; }
}
