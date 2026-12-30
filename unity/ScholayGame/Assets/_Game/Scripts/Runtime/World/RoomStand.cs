using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// A hero's other shape, drawn by one plain sprite (雅美's card forms, 热烈's spirits, 牛犀犀's cars and machines): it stands
    /// in the room's light exactly as the hero does (ActorLighting, SpriteFlash), with the darker feet and the line along its
    /// upper edges (LayeredCharacterView.Shade does this for the layered actors). What burns or shines in the drawing keeps its
    /// own colours. Everything is read off the sprite's name, so a co-op guest's copy comes out the same from the name alone.
    [DefaultExecutionOrder(10002)]   // after DepthScaleApply and ActorLighting: where and as large as it is drawn
    internal sealed class RoomStand : MonoBehaviour
    {
        static readonly int BodyId = Shader.PropertyToID("_Body"), UvRectId = Shader.PropertyToID("_UvRect"), GlowId = Shader.PropertyToID("_Glow");

        // Which pixels shine, by their own colour (sRGB): at least this saturated, this red and this green. Yellow and orange
        // only: nothing else in these drawings gives light. The least red and green keep teeth, tongue and painted metal out.
        static readonly (string name, Vector4 glow)[] Shapes =
        {
            ("archerfish", default), ("yami-mantis-", default), ("yami-crane-", default), ("giraffe-hd", default),
            ("giraffe-more", default), ("giraffe-low", default), ("giraffe-cast", default), ("giraffe-run", default), ("giraffe-swing", default),
            ("relie-water-spirit", new Vector4(.36f, .95f, .55f, 1f)),    // the lamp, the charm on its brow
            ("relie-lava-beast-", new Vector4(.6f, .76f, .22f, 1f)),    // the cracks, the crest, its pool of lava
            ("relie-stone-golem-", default), ("relie-stone-throw", default), ("relie-vine-unicorn-", default),
            ("rhino-ride-truck-launcher", new Vector4(.5f, .45f, .78f, 1f)),   // the acid in the tubes and the sight glass
            ("rhino-ride-thopter", new Vector4(.8f, .92f, .4f, 1f)),      // the three hot tubes on its back
            ("rhino-ride-bus-", new Vector4(.64f, .9f, .5f, 1f)),         // the lit eyes, the fuel in the glasses, the gun's lamp
            ("rhino-ride-", default), ("rhino-machine-", default),
            ("ride-ground-", default),                                    // the 老爷车's eels: their backs out of the floor
        };

        static readonly Dictionary<string, int> found = new();
        static MaterialPropertyBlock block;

        SpriteRenderer sr;
        Sprite shown;
        int shape;
        float top;

        static int ShapeOf(string sprite)
        {
            if (found.TryGetValue(sprite, out int at)) return at;
            at = sprite.StartsWith("rhino-machine-rocket", StringComparison.Ordinal) ? -1   // a shot, not a body
                : Array.FindIndex(Shapes, s => sprite.StartsWith(s.name, StringComparison.Ordinal));
            return found[sprite] = at;
        }

        /// Whether a picture a host shares is one of these (LanWorldView).
        internal static bool Knows(string sprite) => ShapeOf(sprite) >= 0;

        internal static void Dress(SpriteRenderer sr)
        {
            if (!ActorLighting.SharedMaterial) return;
            sr.sharedMaterial = ActorLighting.SharedMaterial;
            if (!sr.TryGetComponent<RoomStand>(out var stand)) stand = sr.gameObject.AddComponent<RoomStand>();
            stand.sr = sr;
            stand.Shade();   // at once: a guest's copy changes its picture between frames (LanWorldView calls this each time)
        }

        void LateUpdate() => Shade();

        internal void Shade()
        {
            if (!sr.enabled || !sr.sprite) return;
            if (shown != sr.sprite) { shown = sr.sprite; shape = ShapeOf(shown.name); }
            var frame = LayeredCharacterView.FrameOf(shown);
            float size = Mathf.Abs(transform.lossyScale.y), y = transform.position.y;
            var at = Vector4.zero;   // a thing of the floor: its light, no feet and no rim
            if (!shown.name.StartsWith("ride-ground-", StringComparison.Ordinal))
            {
                // most stand on their pivot; the hand-drawn machines have it in the middle
                float foot = frame.bottom < -.2f * (frame.top - frame.bottom) ? frame.bottom : 0f;
                float tall = frame.top - foot;
                top = top <= 0f ? tall : Mathf.Lerp(top, tall, 1f - Mathf.Exp(-4f * Time.deltaTime));
                at = new Vector4(y + foot * size, top * size > .05f ? 1f / (top * size) : 0f, 1f, 0f);
            }
            block ??= new MaterialPropertyBlock();
            sr.GetPropertyBlock(block);
            block.SetVector(BodyId, at);
            block.SetVector(UvRectId, frame.uv);
            block.SetVector(GlowId, shape >= 0 ? Shapes[shape].glow : Vector4.zero);
            sr.SetPropertyBlock(block);
        }
    }
}
