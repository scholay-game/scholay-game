using System;
using UnityEngine;

namespace ScholayGame
{
    /// The design desk's maze, gear, economy, camp and loading-card data, as exported by `node tools/design-desk/export.js`
    /// into Resources/Design/design.json (tools/design-desk/lib/game-export.js shapes it for JsonUtility:
    /// no dictionaries, no nested arrays). Never edit that file by hand: change the design in the desk and export again.
    /// The maze (phase 1) and the gear (phase 3, Gear/*.cs) read it; planning/地牢关卡与装备-2026-12-17.md §九.
    [Serializable]
    public sealed class DesignData
    {
        public string note;
        public DesignSource[] sources = Array.Empty<DesignSource>();
        public MazeDesign maze = new MazeDesign();
        public GearDesign gear = new GearDesign();
        public EconomyDesign economy = new EconomyDesign();
        public CampDesign camp = new CampDesign();
        public LoadingDesign loading = new LoadingDesign();

        public const string ResourcePath = "Design/design";
        static DesignData loaded;

        /// The exported data, loaded once. An empty DesignData (and one warning) when the file is missing or unreadable.
        public static DesignData Current => loaded ??= Load();

        static DesignData Load()
        {
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (!asset) { Debug.LogWarning($"[Design] Resources/{ResourcePath}.json is missing: run node tools/design-desk/export.js"); return new DesignData(); }
            try { return JsonUtility.FromJson<DesignData>(asset.text) ?? new DesignData(); }
            catch (Exception e) { Debug.LogWarning($"[Design] {ResourcePath}.json is unreadable: {e.Message}"); return new DesignData(); }
        }

        /// Dev/test hook: forget the cached copy so the next read loads the file again.
        internal static void Reload() => loaded = null;

        public MazeChapter Chapter(int number) => Array.Find(maze.chapters, c => c.chapter == number);
        public GearItem Item(string id) => Array.Find(gear.items, i => i.id == id);
        public LearnRow Learn(string id) => Array.Find(economy.learn, l => l.id == id);
    }

    [Serializable] public sealed class DesignSource { public string file, version, updated; }

    // ------------------------------------------------------------ loading cards (planning/design/loading.json)
    [Serializable] public sealed class LoadingDesign { public LoadingCard[] cards = Array.Empty<LoadingCard>(); }

    /// One full-screen card of the loading screen. kind: guide (图鉴), story (剧情) or world (背景). picture is a name in
    /// Resources/Sprites. It may show from chapter `chapter` of playthrough `run` on (7 = the playthrough's final), so a
    /// card never tells what the player has not reached.
    [Serializable]
    public sealed class LoadingCard
    {
        public string id, kind, title, text, picture;
        public int run = 1, chapter = 1;
        public bool OpenAt(int atRun, int atChapter) => run < atRun || (run == atRun && chapter <= atChapter);
    }

    // ------------------------------------------------------------ maze (planning/design/maze.json)
    [Serializable]
    public sealed class MazeDesign
    {
        public MazeTransform[] transforms = Array.Empty<MazeTransform>();
        public MazeChapter[] chapters = Array.Empty<MazeChapter>();
    }

    [Serializable] public sealed class MazeTransform { public string id, name, tier; public bool v1; }

    /// One chapter's maze. grid: one string per row, one character per cell, the desk's legend
    /// ('.' room may grow here, 'E' entrance, 'B' boss candidate, 'b' …; see the desk's maze view).
    [Serializable]
    public sealed class MazeChapter
    {
        public string id, name, decider, skin;
        public int chapter, roomsMin, roomsMax;
        public string[] grid = Array.Empty<string>();
        public MazeEdge[] edges = Array.Empty<MazeEdge>();
        public MazeCell[] zones = Array.Empty<MazeCell>();
        public string[] transforms = Array.Empty<string>();
        /// How many rooms of each kind the chapter deals from its shuffled bag (challenge, fun, shop, chest, story).
        public KeyCount[] bag = Array.Empty<KeyCount>();
    }

    [Serializable] public struct MazeCell { public int r, c; }
    /// A fixed corridor between two cells; kind is "main" (通路) or "side" (旁路).
    [Serializable] public sealed class MazeEdge { public MazeCell a, b; public string kind; }
    [Serializable] public sealed class KeyCount { public string key; public int count; }

    // ------------------------------------------------------------ gear (planning/design/gear.json)
    [Serializable]
    public sealed class GearDesign
    {
        public GearSlot[] slots = Array.Empty<GearSlot>();
        public GearQuality[] qualities = Array.Empty<GearQuality>();
        public NamedId[] attrs = Array.Empty<NamedId>();
        public DerivedStat[] derived = Array.Empty<DerivedStat>();
        /// Soft cap: the attribute amount that reaches half of a derived stat's maximum.
        public int half;
        public AttrStep[] steps = Array.Empty<AttrStep>();
        public SetRule[] rules = Array.Empty<SetRule>();
        /// A set's three tiers, in pieces worn of one chapter's outfit (主创 12-22: 1 / 3 / 5).
        public int[] setTiers = { 1, 3, 5 };
        /// Air-drop crate quality odds per room kind, in percent for common, elite, epic, legend.
        public BoxOdds[] boxes = Array.Empty<BoxOdds>();
        public QualityWorth[] ascend = Array.Empty<QualityWorth>();
        public FunRoom[] funRooms = Array.Empty<FunRoom>();
        /// The desk's gear simulation parameters (gear.json sim): prices, drop odds, pity, … Read with Sim(key, default).
        public KeyNum[] sim = Array.Empty<KeyNum>();
        /// The hero the desk simulates (gear.json sim.hero).
        public string simHero;
        /// The three kinds of armour a wear piece can be (主创 12-22), each with a small gain and a small price per piece.
        public GearArmour[] armours = Array.Empty<GearArmour>();
        /// How a 挂钩 is said on a piece, {n} its number (GearLine.Bonus).
        public KeyText[] hookText = Array.Empty<KeyText>();
        public GearModType[] modTypes = Array.Empty<GearModType>();
        public GearItem[] items = Array.Empty<GearItem>();

        /// A simulation parameter, or `fallback` when gear.json does not set it (gear-sim.ts num()).
        public double Sim(string key, double fallback)
        {
            foreach (var kv in sim) if (kv.key == key) return kv.value;
            return fallback;
        }

        /// The attribute points a quality gives (gear.json points).
        public int Points(string quality)
        {
            foreach (var q in qualities) if (q.id == quality) return q.points;
            return 0;
        }

        /// Air-drop odds of a room kind (battle, challenge, chest, boss), or null.
        public int[] Box(string room)
        {
            foreach (var b in boxes) if (b.room == room) return b.odds;
            return null;
        }
    }

    [Serializable] public sealed class KeyText { public string key, text; }
    [Serializable] public sealed class KeyNum { public string key; public double value; }

    [Serializable] public sealed class NamedId { public string id, name; }
    /// 布甲 / 轻甲 / 重甲: attr is the attribute its set pieces give, hooks what every piece of the kind adds (as GearItem.hooks).
    /// 弹药 / 弹头 / 机件 (主创 12-23): attr is the attribute the type gives, open the chapter that, once finished, opens its
    /// second slot.
    [Serializable] public sealed class GearModType { public string id, name, attr; public int open; }
    [Serializable] public sealed class GearArmour { public string id, name, attr; public KeyNum[] hooks = Array.Empty<KeyNum>(); }
    [Serializable] public sealed class GearSlot { public string id, name, kind; public int count; }
    /// points = the attribute points an item of this quality gives.
    [Serializable] public sealed class GearQuality { public string id, name; public int points; }
    [Serializable] public sealed class DerivedStat { public string id, name, attr, unit, sign; public float max; }
    [Serializable] public sealed class AttrStep { public string attr; public int at; }
    /// A set's rule (chapter = the set's number 1-6 since 12-22: sets drop in every chapter); text: what it does, in one line (the gear page shows it on a
    /// set piece); fx: its numbers by name, as a GearItem's.
    /// The rule itself is the middle tier (3 pieces); t1 (1 piece) and t5 (5 pieces) are the small taste and the new twist
    /// (主创 12-22), each with its own line, worth (the whole set's at that tier) and numbers.
    [Serializable] public sealed class SetRule { public string id, name, text; public int chapter; public float worth; public KeyNum[] fx = Array.Empty<KeyNum>(); public RuleTier t1, t5; }
    [Serializable] public sealed class RuleTier { public string text; public float worth; public KeyNum[] fx = Array.Empty<KeyNum>(); }
    [Serializable] public sealed class BoxOdds { public string room; public int[] odds = Array.Empty<int>(); }
    [Serializable] public sealed class QualityWorth { public string quality; public double worth; }
    [Serializable] public sealed class FunRoom { public string id, kind, name; public int chapter; }

    /// type: set, solo, stat, filler. attr: int, tech, phys. tier: a quality id. source: where it drops (battle, boss, story…).
    /// room: the fun room of a signature source (c1.lab, c2.table, c5.db …: gear.json funRooms). use: the 词条 in one short line, with the numbers as {fx key} (read it through GearLine); cost: the desk's note.
    /// points / worth: -1 = the quality's points / the type's worth. hero: only this hero can wear it. minCycle: from this
    /// playthrough on. boss: the boss whose piece it is. ascend: holy / fallen, the 传奇's two raises. icon: the sprite in
    /// Resources/Sprites (game-assets/sprites/gear-icons.json), "" until the art is in.
    [Serializable]
    public sealed class GearItem
    {
        public string id, name, type, slot, attr, tier, source, room, use, cost, hero, boss, icon;
        /// A wear piece's kind of armour (GearDesign.armours): cloth, light, heavy; "" for trinkets and mods.
        public string armour;
        public int chapter, minCycle;
        public bool general, sacred, devil, locksTrinket;
        /// Waits for something the game does not have yet: in the design, in no drop and on no shelf.
        public bool hold;
        /// A piece that only does something with other players (议事槌: two votes): a solo run never gives it (主创 12-20).
        public bool coop;
        /// A piece that does nothing with other players (金怀表: the slow motion is solo only): a co-op run never gives it
        /// (主创 12-21); the D.B. counter gives its orange prize instead.
        public bool solo;
        /// No source may give it in this run. Every drop, shelf and gift asks this one question.
        public bool Withheld => hold || (coop && !Together) || (solo && Together);
        /// The pieces that were set pieces on trinkets and mods before the sets became outfits of five (主创 12-22: solo now,
        /// their use kept) are the general solos: they still drop from crates, shelves and the general pool as before, at a
        /// set piece's weight. The other solos (bosses, gifts, deals) come only from their own source.
        public bool Pooled => type != "solo" || general;
        public bool SetLike => type == "set" || (type == "solo" && general);
        static bool Together => CoopDrops ?? LanSession.Active;
        /// The simulation and the checks: ask as a solo (false) or a co-op (true) run would; null: what this run is.
        internal static bool? CoopDrops;
        public double points = -1, worth = -1;
        public string[] ascend = Array.Empty<string>();
        /// A 词条件 (type affix): the bullet effect (pierce, home, bounce, split, blast, fire, ice, shock) and the level a
        /// second, third… copy raises it to at most.
        public string affix;
        public int maxLv;
        /// A 改装件's type (GearDesign.modTypes): ammo 弹药, tip 弹头, part 机件. Its slots are its own.
        public string mod;
        /// Whether both go to the same place: one slot kind, for mods one type.
        public bool SamePlace(GearItem o) => o != null && slot == o.slot && (slot != "mod" || mod == o.mod);
        /// Found from its chapter on, in challenge rooms' and chests' crates only, like a 词条件 (导火索, 撞锤).
        public bool later;
        /// The 词条's numbers by name (gear.json fx: seconds, percents, counts); GearFx reads them, the desk tunes them.
        public KeyNum[] fx = Array.Empty<KeyNum>();
        /// 挂钩 (主创 12-22「跟成熟机制做加成」, outputs/2026-12-22-装备机制排查/每档数值与挂钩.md): small bonuses on systems the
        /// game already has, by name: fire / ice / shock (bullet attribute levels), trigger (%), burnStack / chillStack /
        /// shockStack, fireDmg / iceDmg / shockDmg (%), pierce / home / bounce / split / blast (bullet affix levels), melee (%
        /// on every melee blow), fumbo / ustadi / tajriba (that school's skills, %), aspd cdr status atk crit critdmg hp def move revive
        /// (% on the derived stat, under its cap). gear.json writes them as an object, like fx.
        public KeyNum[] hooks = Array.Empty<KeyNum>();

        public float Fx(string key, float fallback)
        {
            if (fx != null) foreach (var k in fx) if (k.key == key) return (float)k.value;
            return fallback;
        }
    }

    // ------------------------------------------------------------ economy (planning/design/economy.json)
    [Serializable]
    public sealed class EconomyDesign
    {
        public EconomyAttr[] attrs = Array.Empty<EconomyAttr>();
        public EconomyAttr[] currencies = Array.Empty<EconomyAttr>();
        /// Learning a move takes (occupies) attribute capacity and needs a threshold: learn.general, learn.middle, …
        public LearnRow[] learn = Array.Empty<LearnRow>();
        /// 回血 (food.*): heal sizes, prices, drop odds, the hookah. HP carries across solo maze rooms.
        public KeyNum[] food = Array.Empty<KeyNum>();

        /// 表现和首领宝箱 (perf.*): how fast is fast, how many blows and downs an orange chest forgives, how many crates are brought along.
        public KeyNum[] perf = Array.Empty<KeyNum>();

        public double Food(string key, double fallback) => Find(food, key, fallback);
        public double Perf(string key, double fallback) => Find(perf, key, fallback);
        static double Find(KeyNum[] rows, string key, double fallback)
        {
            foreach (var k in rows) if (k.key == key) return k.value;
            return fallback;
        }
    }

    [Serializable] public sealed class EconomyAttr { public string id, name, colour, icon; }
    [Serializable] public sealed class LearnRow { public string id; public int take, need; }

    // ------------------------------------------------------------ camp (planning/design/camp.json)
    [Serializable]
    public sealed class CampDesign
    {
        public CampArea[] areas = Array.Empty<CampArea>();
        public CampNpc[] npcs = Array.Empty<CampNpc>();
        public CampLevel[] levels = Array.Empty<CampLevel>();
    }

    [Serializable] public sealed class CampArea { public string letter, name; public int level; }
    [Serializable] public sealed class CampNpc { public string id, name, area; }
    [Serializable] public sealed class CampLevel { public int level, price; public string[] areas = Array.Empty<string>(); }
}
