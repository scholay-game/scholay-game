using UnityEngine;

namespace ScholayGame
{
    /// 迦翌学妹's ornithopter as something that moves: the camp's parked picture taken apart (scripts/ornithopter_parts.py)
    /// into the hull, the cockpit's side and the wings, 4 frames unfolding and 8 of one beat. Used where it takes off
    /// (CampFlight) and where it passes over a room (PlanePass). Every co-op machine draws its own.
    internal sealed class Ornithopter : MonoBehaviour
    {
        internal const int Unfolded = 3;                       // the last of the unfolding frames
        const int First = 4, Beat = 8, Columns = 4, Rows = 3;
        const float Px = 100f / 3f;                            // painted in blocks of 3 px
        internal const float Rim = 2.95f;                      // the cockpit's edge above its feet
        static Sprite[] near, far;
        static Sprite hullArt, rimArt, shadowArt;

        SpriteRenderer hull, side, wingsNear, wingsFar;
        float beat;

        internal static Sprite Shadow => shadowArt ? shadowArt : shadowArt = Resources.Load<Sprite>("Ornithopter/shadow");

        static Sprite[] Cut(string name)
        {
            var sheet = Resources.Load<Sprite>("Ornithopter/" + name);
            if (!sheet) return null;
            var tex = sheet.texture;
            float w = tex.width / (float)Columns, h = tex.height / (float)Rows;
            var frames = new Sprite[Columns * Rows];
            for (int i = 0; i < frames.Length; i++)
                frames[i] = Sprite.Create(tex, new Rect(i % Columns * w, tex.height - (i / Columns + 1) * h, w, h), new Vector2(.5f, 0f), Px, 0, SpriteMeshType.FullRect);
            return frames;
        }

        /// Standing on its feet at the new object's origin. `material`: the room's light on it; null as painted (the camp).
        internal static Ornithopter Build(Transform parent, int order, Material material = null)
        {
            // (cut again when the editor has thrown the last play's pictures away)
            if (near == null || !near[0]) near = Cut("wings-near");
            if (far == null || !far[0]) far = Cut("wings-far");
            if (!hullArt) { hullArt = Resources.Load<Sprite>("Ornithopter/hull"); rimArt = Resources.Load<Sprite>("Ornithopter/rim"); }
            if (near == null || far == null || !hullArt) return null;
            var go = new GameObject("扑翼机");
            go.transform.SetParent(parent, false);
            var plane = go.AddComponent<Ornithopter>();
            SpriteRenderer Part(string name, Sprite sprite, int above)
            {
                var part = new GameObject(name).AddComponent<SpriteRenderer>();
                part.transform.SetParent(go.transform, false);
                part.sprite = sprite; part.sortingOrder = order + above;
                if (material) part.sharedMaterial = material;
                return part;
            }
            plane.wingsFar = Part("远翼", far[0], -1);
            plane.hull = Part("机身", hullArt, 0);
            plane.side = Part("舱沿", rimArt, 8);               // whoever sits inside is drawn between: order + 2 … + 6
            plane.wingsNear = Part("近翼", near[0], 9);
            return plane;
        }

        void Wings(int frame) { wingsNear.sprite = near[frame]; wingsFar.sprite = far[frame]; }

        /// 0 folded as it stands parked, 1 spread.
        internal void Unfold(float k) => Wings(Mathf.Clamp(Mathf.RoundToInt(k * Unfolded), 0, Unfolded));

        /// The wings beat `rate` times a second; returns true as they come down.
        internal bool Fly(float dt, float rate)
        {
            float before = beat;
            beat = Mathf.Repeat(beat + dt * rate, 1f);
            Wings(First + Mathf.Min(Beat - 1, (int)(beat * Beat)));
            return before < .25f && beat >= .25f;
        }
        /// How far the wings' last beat lifts the hull: -1 … 1.
        internal float Lift => Mathf.Sin(beat * 2f * Mathf.PI);
    }
}
