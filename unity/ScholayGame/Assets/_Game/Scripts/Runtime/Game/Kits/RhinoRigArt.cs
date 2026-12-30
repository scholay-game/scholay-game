using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The parts of 牛犀犀's redrawn vehicles (主创 12-23: 酸液飞弹车, 扑翼机, 公交车): image2 paintings cut by
    /// scripts/rhino_truck_cut.py, rhino_thopter_cut.py and rhino_bus_cut.py into pieces the engine moves, 100 px a world unit like the heroes. One horizontal strip a
    /// part in Resources/RhinoVehicles; frames are cut here and named rhino-ride-<part>-NN, by which guests find them again.
    internal static class RhinoRigArt
    {
        internal const string TruckBody = "truck-body", TruckLauncher = "truck-launcher", TruckFront = "truck-launcher-front", TruckBall = "truck-ball",
            AcidShot = "acid-shot", AcidSplash = "acid-splash", AcidPuddle = "acid-puddle",
            ThopterHull = "thopter-hull", ThopterSill = "thopter-sill", ThopterBlade = "thopter-blade", ThopterThigh = "thopter-thigh",
            ThopterShin = "thopter-shin", ThopterFoot = "thopter-foot",
            BusDeck = "bus-deck", BusSide = "bus-side", BusRail = "bus-rail", BusGun = "bus-gun", BusNozzle = "bus-nozzle", BusFlame = "bus-flame",
            BusEye = "bus-eye", BusSlug = "bus-slug", BusStrap = "bus-strap",
            Spearman = "bus-spearman", SpearmanThrow = "bus-spearman-throw", SpearmanLeap = "bus-spearman-leap", Spear = "bus-spear";
        const string Prefix = "rhino-ride-";
        internal const float Ppu = 100f;

        /// Frame size and pivot in pixels, the pivot from the top left (the numbers the cutting script prints).
        static readonly Dictionary<string, (int w, int h, float px, float py)> Parts = new()
        {
            [TruckBody] = (612, 255, 306f, 251f),          // the ground line under the balls, the car's middle
            [TruckLauncher] = (372, 211, 128f, 208f),      // the turntable
            [TruckFront] = (150, 215, 75f, 211f),       // the launcher end-on, half way through its swing: empty and full
            [TruckBall] = (123, 123, 61.5f, 61.5f),        // 12 frames rolling right, 12 rolling toward the viewer: a quarter turn each
            [AcidShot] = (96, 64, 56f, 32f),
            [AcidSplash] = (192, 144, 96f, 117f),
            [AcidPuddle] = (192, 144, 96f, 117f),
            [ThopterHull] = (650, 226, 324f, 277f),        // the floor under its feet: below the picture
            [ThopterSill] = (650, 226, 324f, 277f),        // the pit's near side and all before it, over the rider
            [ThopterBlade] = (246, 42, 225f, 21f),         // its hub, at the right end
            [ThopterThigh] = (49, 96, 31f, 18f),           // the hip
            [ThopterShin] = (33, 78, 16f, 15f),            // the knee
            [ThopterFoot] = (80, 44, 28f, 13f),            // the ankle
            [BusDeck] = (927, 261, 463f, 319f),            // the floor its flames lick, its middle: all of it that is behind whoever stands on it
            [BusSide] = (927, 261, 463f, 319f),            // and all that is before their feet
            [BusRail] = (526, 226, 263f, 443f),
            [BusGun] = (163, 70, 61f, 52f),                // its yoke
            [BusNozzle] = (58, 54, 28f, 12f),              // the ball joint
            [BusFlame] = (41, 47, 20f, 2f),                // 8 frames, a loop
            [BusStrap] = (44, 109, 22f, 2f),               // where it leaves the rail
            [BusEye] = (37, 37, 18f, 18f),                 // shut; the open one is in the side
            [BusSlug] = (15, 5, 7.5f, 2.5f),
            [Spearman] = (132, 164, 67f, 161f),            // between his feet; 12 frames, swaying on his strap, a loop
            [SpearmanThrow] = (177, 175, 86f, 172f),       // 13: six up to the throw, then empty-handed, then the next spear off his back
            [SpearmanLeap] = (171, 127, 85f, 125f),       // 7: two crouching, three in the air, two landing
            [Spear] = (163, 16, 81f, 8f),                  // where he holds it
        };
        static readonly Dictionary<string, Sprite[]> cache = new();

        internal static Sprite[] Frames(string part)
        {
            // frames cut at runtime can be destroyed under the kept cache (leaving play mode in the editor): cut them again
            if (cache.TryGetValue(part, out var frames) && frames.Length > 0 && frames[0]) return frames;
            if (!Parts.TryGetValue(part, out var p)) return Array.Empty<Sprite>();
            var texture = Resources.Load<Texture2D>("RhinoVehicles/" + part);
            if (!texture) return cache[part] = Array.Empty<Sprite>();
            texture.filterMode = FilterMode.Point;
            frames = new Sprite[texture.width / p.w];
            var pivot = new Vector2(p.px / p.w, 1f - p.py / p.h);
            for (int i = 0; i < frames.Length; i++)
            {
                frames[i] = Sprite.Create(texture, new Rect(i * p.w, 0, p.w, p.h), pivot, Ppu, 0, SpriteMeshType.FullRect);
                frames[i].name = Prefix + part + "-" + i.ToString("00");
            }
            return cache[part] = frames;
        }

        internal static IEnumerable<string> All => Parts.Keys;

        internal static Sprite Resolve(string name)
        {
            if (!name.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            int end = name.LastIndexOf('-');
            if (end <= Prefix.Length || !int.TryParse(name.Substring(end + 1), out int i)) return null;
            var frames = Frames(name.Substring(Prefix.Length, end - Prefix.Length));
            return i >= 0 && i < frames.Length ? frames[i] : null;
        }

        internal static SpriteRenderer Layer(Transform parent, string part, string name)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            var frames = Frames(part);
            if (frames.Length > 0) sr.sprite = frames[0];
            return sr;
        }
    }
}
