using UnityEngine;

namespace ScholayGame
{
    /// 纸王冠's chalk stub on the floor (chalk-stub, image2): the hero who felled the enemy walks over it.
    internal sealed class GearChalk : MonoBehaviour
    {
        internal static int Lying;
        PlayerController hero;
        PaperCrownFx crown;
        DepthBody body;
        float until;

        internal static GearChalk Drop(PlayerController hero, PaperCrownFx crown, float x, float depth, float keep)
        {
            var chalk = new GameObject("Chalk").AddComponent<GearChalk>();
            chalk.hero = hero; chalk.crown = crown; chalk.until = Time.time + keep;
            x = Mathf.Clamp(x, LevelDirector.PlayerMinX + .4f, LevelDirector.PlayerMaxX - .4f);
            chalk.body = ItemLook.Stand(chalk.transform, "chalk", x, depth, .4f);
            var sr = ItemLook.Picture(chalk.body, "picture");
            GameSprites.Use(sr, "chalk-stub", .46f);
            ItemLook.Rest(sr);
            ItemLook.Dress(sr, Color.white, ItemLook.Plain);
            sr.sortingOrder = chalk.body.SortingOrder + 1;
            Lying++;
            LanVisual.Track(chalk);
            return chalk;
        }

        internal Vector2 At => new(body.x, body.depth);

        void Update()
        {
            if (!hero || Time.time >= until) { Gone(); return; }
            if (!hero.IsAlive || Mathf.Abs(hero.X - body.x) > .8f || Mathf.Abs(hero.Depth - body.depth) > .6f) return;
            crown.Picked();
            GameAudio.Action(GameAudio.Cue.AmmoLoad, body.x);
            FxClip.Play("buff-burst", hero.Center, hero.Body.SortingOrder + 9, width: 1f, share: true);
            Gone();
        }

        void Gone() { LanVisual.End(this); Destroy(gameObject); }
        void OnDestroy() => Lying--;
    }
}
