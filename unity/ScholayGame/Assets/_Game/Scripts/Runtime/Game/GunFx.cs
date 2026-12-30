using UnityEngine;

namespace ScholayGame
{
    /// What 巴克's 速射 guns look like when they go off (主创 12-25 「弹道也没有套正经的粒子特效」): the flash and the smoke at the muzzle, the empty shell, the
    /// round itself, what it knocks off a body and off the floor. One burst for one shot, the engine's particles (EditorTools.FxCastPrefabs.Guns), sent to
    /// guests by name. Only the looks: pace, spread and damage are the gun's (BuckRangedCombat).
    internal static class GunFx
    {
        const string Slug = "slug", Hush = "hush", Smg = "smg", Six = "six";
        internal static string KindOf(string skill) => skill switch { "origin-12" => Slug, "ts-12" => Hush, "twin-uzi" => Smg, "sixgun" => Six, _ => null };
        static string Picture(string gun) => gun == Six ? Slug : gun;
        /// The Colt's hits are a pistol's.
        static string Chips(string gun) => gun == Six ? Smg : gun;

        /// Warm lead: Origin-12's bright, TS-12's dull. A bullet attribute's colour takes its place (Shot.Load).
        static Color Lead(string gun) => gun switch { Hush => new Color32(158, 148, 142, 255), Smg => new Color32(255, 214, 138, 255), _ => new Color32(248, 190, 122, 255) };

        /// The round flies as this picture, its point where the shot is and a short tail behind.
        internal static void Dress(SpriteRenderer round, string gun)
        {
            if (GameSprites.Get("shot-" + Picture(gun)) is { } art && art) round.sprite = art;
            round.color = Lead(gun);
        }

        /// Empty shells in the air or on the floor at once, all the guns of a room together; past that the shots throw none.
        internal const int MostShells = 24;
        const float ShellSeconds = 1.5f;
        static readonly System.Collections.Generic.Queue<float> shells = new();

        /// floor: the height on screen of the floor he stands over, where the shell drops.
        internal static void Fire(string gun, Vector3 muzzle, float facing, bool down, int order, float floor)
        {
            string name = gun switch { Slug => "origin-fire", Hush => "ts12-fire", Smg => "uzi-fire", _ => "six-fire" };
            while (shells.Count > 0 && (Time.time - shells.Peek() > ShellSeconds || Time.time < shells.Peek())) shells.Dequeue();
            if (gun != Six) { if (shells.Count >= MostShells) name += "-dry"; else shells.Enqueue(Time.time); }
            // each comes to lie a little nearer or further off
            FxBurst.Play(name, muzzle, order, left: facing < 0f, angle: down ? -PlayerController.AirShotAngle : 0f, share: true, floor: gun == Six ? null : floor - Random.Range(-.08f, .3f));
        }

        /// angle: which way the round was flying. dye: its attribute's colour.
        internal static void Hit(string gun, Vector3 at, int order, float angle, Color? dye)
        {
            bool left = Mathf.Cos(angle * Mathf.Deg2Rad) < 0f;
            FxBurst.Play(Chips(gun) + "-hit", at, order, left: left, tint: dye, share: true);
        }

        /// A jump's shot runs into the floor: two or three of a shot's grains show it, not every one.
        internal static void Floor(string gun, Vector3 at, int order, float vx, int pellets)
        {
            if (pellets > 1 && Random.value > 2.5f / pellets) return;
            FxBurst.Play(Chips(gun) + "-floor", at, order, left: vx < 0f, share: true);
        }
    }
}
