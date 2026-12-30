using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    // A wide fixture or hood casts light down onto the painted floor. The lamp and all receivers use
    // the same world-space field, including the shadow cast by its registered opaque edge.
    // Runs after the foreground pieces (ParallaxPiece) and the lamps hanging on them (LampFollow) have moved.
    [DefaultExecutionOrder(120)]
    internal sealed class RoomSpill : MonoBehaviour
    {
        static readonly Dictionary<Light2D, RoomSpill> fields = new();
        static Material material;
        static Material SurfaceMaterial => material ? material : material = new Material(Resources.Load<Shader>("RoomSpill"));
        internal Vector4 Footprint { get; private set; }
        internal Vector4 Occlusion { get; private set; }
        public static bool Find(Light2D light, out RoomSpill field) => fields.TryGetValue(light, out field);
        Light2D lamp;
        SpriteRenderer surface;
        MaterialPropertyBlock properties;
        Vector2 source;    // where the lamp was when the footprint was last laid
        float endOffset;   // how far to the side of the lamp the light lands

        internal static void Build(Light2D lamp, SceneArt.Glow glow)
        {
            if (glow.follow > 0) LampFollow.Attach(lamp, glow);
            if (glow.spillGain <= 0f || glow.spillWidths.x <= 0f || glow.spillWidths.y <= 0f || glow.spillEnd.y >= glow.pos.y) return;
            var field = lamp.gameObject.AddComponent<RoomSpill>();
            field.lamp = lamp;
            field.properties = new MaterialPropertyBlock();
            fields.Add(lamp, field);
            field.Footprint = new Vector4(glow.spillEnd.x, glow.spillEnd.y, glow.spillWidths.x, glow.spillWidths.y);
            field.Occlusion = new Vector4(glow.blocker.x, glow.blocker.y, glow.blocker.z, glow.spillGain);

            var root = new GameObject("Reflected light");
            root.transform.SetParent(lamp.transform, false);
            field.surface = root.AddComponent<SpriteRenderer>();
            var sprite = SpriteFactory.Get(SpriteFactory.Kind.Square);
            field.surface.sprite = sprite;
            field.surface.sharedMaterial = SurfaceMaterial;
            field.surface.sortingOrder = -24; // over painted overlays, behind the door mat and contact shadows
            field.endOffset = glow.spillEnd.x - glow.pos.x;
            field.properties.SetVector("_SpillOcclusion", field.Occlusion);
            field.Lay();
            field.LateUpdate();
        }

        /// The footprint under the lamp where it is now: the far end stays on its row of the floor.
        void Lay()
        {
            source = lamp.transform.position;
            var f = Footprint;
            f.x = source.x + endOffset;
            Footprint = f;
            float left = Mathf.Min(source.x - f.z, f.x - f.w), right = Mathf.Max(source.x + f.z, f.x + f.w);
            var size = surface.sprite.bounds.size;
            surface.transform.position = new Vector3((left + right) * .5f, (source.y + f.y) * .5f);
            surface.transform.localScale = new Vector3((right - left) / size.x, (source.y - f.y) / size.y, 1);
            properties.SetVector("_SpillSource", source);
            properties.SetVector("_SpillFootprint", f);
        }

        // The battle floor is painted. Lay the flash over that paint, below feet and combat effects.
        internal static SpriteRenderer FlashSurface(Transform light, float radius)
        {
            var go = new GameObject("Flash reflection");
            go.transform.SetParent(light, false);
            go.transform.localPosition = Vector3.down * .18f;
            go.transform.localScale = new Vector3(radius * 2, radius * .92f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SceneAmbience.Soft;
            sr.sharedMaterial = SurfaceMaterial;
            sr.sortingOrder = -23;
            sr.color = Color.clear;
            return sr;
        }

        void LateUpdate()
        {
            if ((Vector2)lamp.transform.position != source) Lay();
            properties.SetColor("_SpillColor", lamp.color * lamp.intensity);
            surface.SetPropertyBlock(properties);
        }

        void OnDestroy() { if (!ReferenceEquals(lamp, null)) fields.Remove(lamp); }

        // CPU counterpart of RoomSpillWeight, for the direction and strength of the short contact projection.
        internal static float GroundLight(Vector2 p, out Vector2 away)
        {
            float best = 0;
            away = Vector2.down;
            foreach (var entry in fields)
            {
                if (!entry.Key || !entry.Key.isActiveAndEnabled) continue;
                Vector2 source = entry.Key.transform.position;
                Vector4 f = entry.Value.Footprint, o = entry.Value.Occlusion;
                float t = (source.y - p.y) / (source.y - f.y);
                if (t <= 0 || t >= 1) continue;
                float width = Mathf.Lerp(f.z, f.w, t);
                float across = Mathf.Abs(p.x - Mathf.Lerp(source.x, f.x, t)) / width;
                float weight = Ramp(0, .22f, t) * (1 - Ramp(.22f, 1, t)) * (1 - Ramp(.12f, 1, across));
                if (o.y > o.x && p.y < o.z)
                {
                    float atEdge = Mathf.Lerp(source.x, p.x, (source.y - o.z) / (source.y - p.y));
                    weight *= 1 - Ramp(o.x - .12f, o.x, atEdge) * (1 - Ramp(o.y, o.y + .12f, atEdge));
                }
                weight *= o.w * entry.Key.intensity;
                if (weight <= best) continue;
                best = weight;
                away = new Vector2(p.x - source.x, (p.y - source.y) * .48f).normalized;
            }
            return best;
        }

        static float Ramp(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
    }

    /// The room's painted lamps, put out or lit again by where they are painted.
    internal static class RoomLamps
    {
        /// Lamps on the wall or floor inside `area` (world units) go on or off, with their light on the floor and on people:
        /// a door's patch that paints a lamp away puts it out. Lamps the patch paints again ("Stays_", SceneArt.Glow.StaysWithDoor) are left alone. Lamps on foreground pieces hang in front of it and stay as they are.
        internal static void Show(Transform world, Rect area, bool on)
        {
            foreach (var lamp in world.GetComponentsInChildren<Light2D>(true))
                if (lamp.name.StartsWith("Glow_", System.StringComparison.Ordinal) && !lamp.GetComponent<LampFollow>()
                    && area.Contains((Vector2)lamp.transform.position)) lamp.gameObject.SetActive(on);
        }

        /// The lamp painted within a step of `at`, or null (a play makes it flare: GlowAnim.Kick).
        internal static GlowAnim Near(Transform world, Vector2 at)
        {
            foreach (var glow in world.GetComponentsInChildren<GlowAnim>(true))
                if (glow.name.StartsWith("Glow_", System.StringComparison.Ordinal) && ((Vector2)glow.transform.position - at).sqrMagnitude < 1f) return glow;
            return null;
        }
    }

    /// A lamp painted on a foreground piece: the piece slides faster than the camera, and its light goes along.
    [DefaultExecutionOrder(110)]
    internal sealed class LampFollow : MonoBehaviour
    {
        Transform piece;
        Vector3 offset;

        internal static void Attach(Light2D lamp, SceneArt.Glow glow)
        {
            // the last one: a room being swapped out (DevApi roomart) still has its own until the end of the frame
            Transform world = lamp.transform.root, fore = null;
            for (int i = world.childCount - 1; i >= 0 && !fore; i--) if (world.GetChild(i).name == "Foreground") fore = world.GetChild(i);
            // PaintedRoom places the painted pieces first and in their order, then the mirrored repeats
            if (!fore || glow.follow > fore.childCount) return;
            var follow = lamp.gameObject.AddComponent<LampFollow>();
            follow.piece = fore.GetChild(glow.follow - 1);
            follow.offset = (Vector3)glow.pos - follow.piece.position;
        }

        /// The piece is left out: so is its light.
        internal static void Out(Transform world, Transform left)
        {
            foreach (var f in world.GetComponentsInChildren<LampFollow>(true)) if (f.piece == left) f.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (piece) transform.position = piece.position + offset;
        }
    }
}
