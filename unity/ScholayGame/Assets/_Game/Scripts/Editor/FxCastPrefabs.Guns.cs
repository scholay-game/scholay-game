// 巴克's 速射 guns (主创 12-25 「弹道也没有套正经的粒子特效」): fire and smoke at the muzzle, the empty shell, what a round knocks off a body and off
// the floor. The flashes are PVFX Foundry's (CC0; scripts/fx_gun_art.py), the rest the engine's particles. Origin-12 heavy, TS-12 silenced: small,
// dull and smoky, 双乌兹 thin and quick. No glow, no white, nothing even on both sides. Game side: Runtime/Feel/GunFx.cs.
// CLI: tools/unity exec ScholayGame.EditorTools.FxCastPrefabs.BuildGuns
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static partial class FxCastPrefabs
    {
        static readonly Color Spark = new Color32(255, 206, 120, 255), Iron = new Color32(232, 124, 52, 255), Rust = new Color32(120, 48, 34, 255);
        static readonly Color PaleSmoke = new Color32(176, 166, 156, 255), DarkSmoke = new Color32(104, 98, 98, 255), Chip = new Color32(150, 126, 100, 255);

        public static void BuildGuns() { Guns(); AssetDatabase.SaveAssets(); Debug.Log("[FxCast] gun prefabs built"); }

        static void Guns()
        {
            var plain = Fade(White, White, White, .9f);
            foreach (bool dry in new[] { false, true }) Fired(plain, dry);
            Make("six-fire", Muzzle("gun-flash-s", 72, 3, 1.2f, 1.5f, .08f, plain), Grains(2, 4, 40, 2.5f, 6f, .1f, .24f), Fume(1, 2, .35f, .55f, 1.2f, .45f, .75f));
            // off a body: back towards the gun. One for a whole shot of pellets
            Make("slug-hit", Grains(6, 11, 120, 2f, 6.5f, .12f, .34f, 180), Scrap("splinter", 2, 5, 130, 160, 3.6f), Fume(1, 2, .42f, .62f, 1f, .3f, .5f, 170));
            Make("hush-hit", Grains(1, 3, 110, 1.4f, 4f, .1f, .24f, 180), Scrap("splinter", 2, 4, 120, 160, 2.8f), Fume(1, 2, .34f, .5f, .8f, .35f, .6f, 170));
            Make("smg-hit", Grains(2, 5, 110, 1.8f, 5.5f, .08f, .22f, 180), Scrap("bit", 0, 1, 120, 150, 3f));
            // off the floor, from a jump
            Make("slug-floor", Grains(2, 5, 100, 1.6f, 4.6f, .1f, .28f, 62), Scrap("splinter", 1, 3, 110, 75, 2.8f), Fume(1, 2, .4f, .6f, .7f, .35f, .6f, 80));
            Make("hush-floor", Scrap("splinter", 1, 2, 110, 75, 2.2f), Fume(1, 2, .34f, .5f, .6f, .4f, .65f, 80));
            Make("smg-floor", Grains(1, 3, 90, 1.4f, 4.4f, .08f, .22f, 62), Fume(0, 1, .24f, .36f, .6f, .3f, .5f, 80));
        }

        /// "-dry": without the empty shell, for when enough of them lie about (GunFx.MostShells).
        static void Fired(Gradient plain, bool dry)
        {
            string bare = dry ? "-dry" : "";
            Make("origin-fire" + bare, Muzzle("gun-flash", 112, 4, .95f, 1.2f, .1f, plain), Grains(3, 6, 46, 2.5f, 7f, .1f, .28f), Fume(1, 2, .5f, .75f, 1.6f, .5f, .8f), dry ? null : Shell("shell-red", 0f, -.62f));
            Make("ts12-fire" + bare, Muzzle("gun-flash-s", 72, 3, .8f, .95f, .07f, Fade(PaleSmoke, PaleSmoke, DarkSmoke, .7f)), Fume(2, 3, .4f, .62f, .9f, .7f, 1.15f), dry ? null : Shell("shell-red", .2f, -.6f));
            Make("uzi-fire" + bare, Muzzle("gun-flash-s", 72, 3, .85f, 1.1f, .06f, plain), Grains(0, 2, 30, 2.5f, 6f, .07f, .18f), Fume(0, 1, .22f, .36f, 1.1f, .3f, .5f), dry ? null : Shell("shell-brass", 0f, -.24f));
        }

        /// The flash itself, one picture sheet through its frames; "^": turned with the gun (FxBurstPlayer).
        static P Muzzle(string sheet, int cell, int frames, float lo, float hi, float life, Gradient ink) => new P { name = "^flash", sheet = sheet, cell = cell, rows = sheet == "gun-flash" ? 5 : 5, frames = frames, z = 2,
            bursts = new[] { (0f, 1, 1) }, radius = .001f, lifeMin = life * .85f, lifeMax = life * 1.15f, sizeMin = lo, sizeMax = hi, colour = ink, offset = new Vector2(-.05f, 0f) };
        static P Grains(int lo, int hi, float arc, float slow, float fast, float lifeMin, float lifeMax, float aim = 0f) => new P { name = "grains", z = 1, bursts = new[] { (0f, lo, hi) }, arc = arc, aim = aim, radius = .03f,
            lifeMin = lifeMin, lifeMax = lifeMax, slow = slow, fast = fast, drag = 2.6f, fall = .9f, noise = .8f, trail = .22f, trailWidth = .45f, sizeMin = .4f, sizeMax = .85f, colour = Fade(Spark, Iron, Rust), size = Shrink(.3f) };
        static P Fume(int lo, int hi, float small, float large, float speed, float lifeMin, float lifeMax, float aim = 14f) => new P { name = "fume", sheet = "smoke", cell = 32, rows = 8, frames = 7, z = 0, turned = true,
            bursts = new[] { (.02f, lo, hi) }, arc = 50, aim = aim, radius = .04f, lifeMin = lifeMin, lifeMax = lifeMax, slow = speed * .3f, fast = speed, drag = 2.6f, fall = -.05f, noise = .5f, noiseFrequency = .7f,
            sizeMin = small, sizeMax = large, colour = Fade(PaleSmoke, PaleSmoke, DarkSmoke, .25f) };
        static P Scrap(string sheet, int lo, int hi, float arc, float aim, float fast) => new P { name = "scrap", sheet = sheet, cell = sheet == "bit" ? 8 : 16, rows = sheet == "bit" ? 5 : 6, frames = 4, z = 2,
            bursts = new[] { (0f, lo, hi) }, arc = arc, aim = aim, radius = .05f, lifeMin = .22f, lifeMax = .5f, slow = fast * .3f, fast = fast, drag = .8f, fall = 1.3f, sizeMin = .45f, sizeMax = .8f, colour = Fade(Chip, Chip, DarkSmoke, .7f) };
        /// Thrown out of the breech, up and back, turning over; it bounces once or twice on the floor he stands on, lies a moment and is gone.
        static P Shell(string sheet, float at, float back) => new P { name = "shell", sheet = sheet, cell = 12, rows = 3, frames = 8, z = 3, bursts = new[] { (at, 1, 1) }, offset = new Vector2(back, .06f), arc = 46, aim = 118, radius = .01f,
            lifeMin = 1.15f, lifeMax = 1.5f, slow = 3.1f, fast = 4.9f, fall = 1.25f, sizeMin = sheet == "shell-red" ? .88f : .78f, sizeMax = sheet == "shell-red" ? .88f : .78f, bounce = .34f, still = .5f, colour = Fade(White, White, White, .86f) };
    }
}
