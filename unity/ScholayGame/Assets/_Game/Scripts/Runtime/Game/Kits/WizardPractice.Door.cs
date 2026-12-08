using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class WizardPractice
    {
        // The sill pins are measured on the oblique drawing, in normalized sprite coordinates from bottom left.
        // Both map to depth-floor contacts. Narrow strips let an actor pass between the two jambs.
        sealed class GateView
        {
            const int BandCount = 16;
            static readonly Vector2 NearFoot = new(.16f, .06f), FarFoot = new(.884f, .392f);
            static readonly Dictionary<Sprite, Sprite[]> slices = new();
            readonly SpriteRenderer[] bands = new SpriteRenderer[BandCount];
            readonly Sprite[] frames;
            int pose = -1;

            internal GateView(Transform parent, GateState gate, Sprite[] frames, Color color)
            {
                this.frames = frames;
                if (frames.Length == 0) return;
                Vector2 midpoint = (NearFoot + FarFoot) * .5f;
                float width = GateState.Skew / (FarFoot.x - NearFoot.x);
                float height = GateState.Span * DepthBody.DepthToScreen / (FarFoot.y - NearFoot.y);
                var frame = frames[0];
                var scale = new Vector3(width * frame.pixelsPerUnit / frame.rect.width,
                    height * frame.pixelsPerUnit / frame.rect.height, 1f);
                for (int i = 0; i < BandCount; i++)
                {
                    float u = (i + .5f) / BandCount;
                    float depth = gate.at.y + (Mathf.InverseLerp(NearFoot.x, FarFoot.x, u) - .5f) * GateState.Span;
                    var sr = new GameObject("门框 " + i).AddComponent<SpriteRenderer>();
                    sr.transform.SetParent(parent, false);
                    sr.transform.localPosition = new Vector3((u - midpoint.x) * width * gate.facing, (.5f - midpoint.y) * height);
                    sr.transform.localScale = scale;
                    sr.flipX = gate.facing < 0f;
                    sr.color = color;
                    sr.sortingOrder = Floor.Order(depth) + 5;
                    bands[i] = sr;
                }
            }

            internal const string StripMark = "-strip-";

            /// The frame cut into its strips. Each has a name, so a co-op guest can cut the same one (ResolveSprite).
            internal static Sprite[] Strips(Sprite frame)
            {
                // parts cut at runtime can be destroyed under the kept cache (leaving play mode in the editor): cut them again
                if (slices.TryGetValue(frame, out var parts) && parts[0]) return parts;
                parts = new Sprite[BandCount];
                var rect = frame.rect;
                float width = rect.width / BandCount;
                for (int i = 0; i < BandCount; i++)
                {
                    var part = new Rect(rect.x + i * width, rect.y, width, rect.height);
                    parts[i] = Sprite.Create(frame.texture, part, new Vector2(.5f, .5f),
                        frame.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                    parts[i].name = frame.name + StripMark + i.ToString("00");
                }
                return slices[frame] = parts;
            }

            internal void SetPose(int index)
            {
                if (pose == index || index >= frames.Length) return;
                pose = index;
                var parts = Strips(frames[index]);
                for (int i = 0; i < BandCount; i++) bands[i].sprite = parts[i];
            }
        }
    }
}

