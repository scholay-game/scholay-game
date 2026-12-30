using UnityEngine;

namespace ScholayGame
{
    /// The particles round 雅美's arrow and what she throws as the mantis and the crane (主创 12-25: ready-made pictures, the rest by the
    /// engine's particles), kept small, arrows and blades and not spells: a thin tail, a few chips at the hit. Which ones is told by the picture's name,
    /// so a co-op guest gives them to its own copy of the thing (LanWorldView). Only the looks: speed, reach, damage are the shot's.
    /// The prefabs: EditorTools.FxCastPrefabs.BuildShots.
    internal static class ShotTrail
    {
        /// yami-darts: the shuriken turning, then the feathered dart, eight pictures each (scripts/cut_two_legged.py).
        internal const int DartFrames = 8;
        internal const float DartFps = 26f;
        static readonly Color OwnGold = new Color32(255, 212, 109, 255);   // YamiPracticeCombat.Gold, of the arrows her own skills send

        static string KindOf(string picture) =>
            picture == "shot-arrow" ? "arrow" : picture == BuckRocket.Picture ? "rocket" :
            picture.StartsWith("yami-darts_", System.StringComparison.Ordinal) && int.TryParse(picture[11..], out int cell) ? cell < DartFrames ? "star" : "plume" : null;

        /// Behind this one from now on; false for any other picture. ink: the bullet attribute's colour. seconds: for one that goes back to a pool.
        internal static bool Follow(SpriteRenderer thing, Color? ink = null, float seconds = 0f)
        {
            if (!thing || !thing.sprite || KindOf(thing.sprite.name) is not { } kind) return false;
            FxBurst.Play(kind + "-wake", thing.transform.position, thing.sortingOrder - 1, tint: ink, follow: thing.transform, seconds: seconds);
            return true;
        }

        /// It lands on someone. The host's; guests are sent it. Drawn flying right: to the left it is mirrored, and tilted the other way about.
        internal static void Hit(Sprite picture, Vector3 at, int order, float angle)
        {
            if (!picture || KindOf(picture.name) is not { } kind) return;
            bool left = Mathf.Cos(angle * Mathf.Deg2Rad) < 0f;
            FxBurst.Play(kind + "-hit", at, order, left: left, angle: left ? 180f - angle : angle, share: true);
        }

        /// A guest's copy, told by its colour: white, the gold of her own skills' arrows, or the attribute's.
        internal static void Copy(SpriteRenderer copy)
        {
            if (YamiPracticeCombat.IsLightSword(copy)) return;
            Color.RGBToHSV(copy.color, out _, out float dye, out _);
            bool own = dye < .3f || (Vector4)(copy.color - OwnGold) is { sqrMagnitude: < .002f };
            Follow(copy, own ? null : copy.color);
        }
    }
}
