using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    // A wide fixture or hood casts light down onto the painted floor. The lamp and all receivers use
    // the same world-space field, including the shadow cast by its registered opaque edge.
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

        internal static void Build(Light2D lamp, SceneArt.Glow glow)
        {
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
            float left = Mathf.Min(glow.pos.x - glow.spillWidths.x, glow.spillEnd.x - glow.spillWidths.y);
            float right = Mathf.Max(glow.pos.x + glow.spillWidths.x, glow.spillEnd.x + glow.spillWidths.y);
            root.transform.position = new Vector3((left + right) * .5f, (glow.pos.y + glow.spillEnd.y) * .5f);
            root.transform.localScale = new Vector3((right-left)/sprite.bounds.size.x, (glow.pos.y-glow.spillEnd.y)/sprite.bounds.size.y, 1);
            field.properties.SetVector("_SpillSource", lamp.transform.position);
            field.properties.SetVector("_SpillFootprint", field.Footprint);
            field.properties.SetVector("_SpillOcclusion", field.Occlusion);
            field.LateUpdate();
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
}
