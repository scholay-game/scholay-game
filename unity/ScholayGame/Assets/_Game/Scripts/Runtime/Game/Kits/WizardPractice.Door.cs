using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class WizardPractice
    {
        // One of her doors of light on screen. The sill pins are measured on the oblique drawing, in normalized sprite
        // coordinates from bottom left; both map to depth-floor contacts.
        sealed class GateView
        {
            const int FloorLightOrder = -22;   // over the painted floor and the room's own light on it (RoomSpill), under every shadow
            static readonly Vector2 NearFoot = new(.16f, .06f), FarFoot = new(.884f, .392f);
            readonly (SpriteRenderer sr, Sprite[] frames)[] layers;
            int pose = -1;

            /// frames: the sheet, added as light (no thickness, see-through). pool: the light it throws on the floor to both
            /// sides of its sill, laid under everyone's feet. dark: what it takes away from the room behind it, or null.
            internal GateView(Transform parent, GateState gate, Sprite[] frames, Sprite[] pool, Sprite[] dark, Color color)
            {
                // A door of light has no thickness to stand inside: all of it lies behind whoever is in front of its far
                // end, so its light never ends in a straight cut down the middle of someone (总台 12-23).
                int order = Floor.Order(gate.at.y + GateState.Span * .5f) + 5;
                layers = new[]
                {
                    (Layer(parent, gate, "暗面", dark, Color.white, null, order - 1), dark),
                    (Layer(parent, gate, "光面", frames, color, FxClip.Additive, order), frames),
                    (Layer(parent, gate, "地面映光", pool, color, FxClip.Additive, FloorLightOrder), pool),
                };
            }

            static SpriteRenderer Layer(Transform parent, GateState gate, string label, Sprite[] frames, Color color, Material material, int order)
            {
                if (frames == null || frames.Length == 0) return null;
                Vector2 midpoint = (NearFoot + FarFoot) * .5f;
                float width = GateState.Skew / (FarFoot.x - NearFoot.x);
                float height = GateState.Span * DepthBody.DepthToScreen / (FarFoot.y - NearFoot.y);
                var frame = frames[0];
                var sr = new GameObject(label).AddComponent<SpriteRenderer>();
                sr.transform.SetParent(parent, false);
                sr.transform.localPosition = new Vector3((.5f - midpoint.x) * width * gate.facing, (.5f - midpoint.y) * height);
                sr.transform.localScale = new Vector3(width * frame.pixelsPerUnit / frame.rect.width,
                    height * frame.pixelsPerUnit / frame.rect.height, 1f);
                sr.flipX = gate.facing < 0f;
                sr.color = color;
                if (material) sr.sharedMaterial = material;
                sr.sortingOrder = order;
                return sr;
            }

            internal void SetPose(int index)
            {
                if (pose == index) return;
                pose = index;
                foreach (var (sr, frames) in layers)
                    if (sr && index < frames.Length) sr.sprite = frames[index];
            }
        }
    }
}
