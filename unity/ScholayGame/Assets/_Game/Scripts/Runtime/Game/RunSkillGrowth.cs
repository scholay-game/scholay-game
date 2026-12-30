using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The three study resources. Index = discipline: 符巫姆 (文献), 乌斯塔 (数据), 塔吉巴 (样本).
    /// The route keys follow the same order (1-2 符巫姆, 3-4 乌斯塔, 5-6 塔吉巴), so a route's resource is route / 2.
    internal static class StudyResource
    {
        internal const int Count = 3, Texts = 0, Data = 1, Samples = 2;
        internal static readonly string[] Names = { "文献", "数据", "样本" };
        internal static readonly string[] Disciplines = { "符巫姆", "乌斯塔", "塔吉巴" };
        internal static readonly Color[] Colors =
        {
            new Color32(0x7F, 0xD0, 0x6E, 0xFF),   // green
            new Color32(0xF2, 0xCC, 0x4B, 0xFF),   // yellow
            new Color32(0xE8, 0x5B, 0x4F, 0xFF),   // red
        };
        /// Item icons in Resources/Sprites (game-assets/sprites, drawn 2026-12-05): a stack of journals, a data cartridge,
        /// a specimen jar, and the 经费 banknotes the backpack shows beside them.
        internal static readonly string[] Icons = { "resource-literature", "resource-data", "resource-sample" };
        internal const string FundsIcon = "currency-funds";
        internal static readonly Color FundsColor = new Color32(0xD6, 0xA6, 0x2E, 0xFF);
        internal static bool Valid(int resource) => resource >= 0 && resource < Count;

        /// The route's own resource, then the one its middle A leans on, then middle B's.
        internal static int[] Order(int route)
        {
            int main = Mathf.Clamp(route, 0, 5) / 2;
            int a = main == 0 ? 1 : 0, b = main == 2 ? 1 : 2;
            return new[] { main, a, b };
        }

        // Crossed disciplines (two resources each spent to 3) add an element on hit through the 器械 status code.
        internal static readonly (int a, int b, string name, StatusDef status)[] Crossings =
        {
            (Texts, Data, "数字人文", StatusDef.Shock),
            (Data, Samples, "生物信息", StatusDef.Chill),
            (Texts, Samples, "博物学", StatusDef.Burn),
        };
    }

    /// One hero in one playthrough: the skill tree's levels, the order of the number keys, the resources in the backpack,
    /// what has been spent (the discipline bonuses count spending, not holdings), and the kill meters behind enemy drops.
    /// The tree (planning/四角色主流派局内成长.md, 两层技能树): the six route cores are the General layer, each learnable from the
    /// start for one of its route's own resource; a route's middle A and B grow from its core and the ultimate from either
    /// middle. In this version only the main route's branch opens past its General (SkillLoadout.Playable).
    [Serializable]
    public sealed class RunSkillGrowth
    {
        internal const int MaxLevel = 5, Stages = 4, Routes = SkillLoadout.Cores, Nodes = Routes * Stages, Version = 4;
        /// The eight quick slots, number keys 1-8 (row slots 7-14; 第 5 阶段). Saves from the three-key row keep keys 1-3.
        internal const int Keys = SkillLoadout.Count - SkillLoadout.Cores;
        // A General costs 1 to learn, a middle move 3, the ultimate 6; Lv2-3 cost 2 each, Lv4-5 cost 3 each
        // (52 for the main branch's four moves).
        internal const int SpecialistStep = 3, CrossingSpend = 3;
        public string heroId;
        public int playthrough, version;
        public int[] levels;   // route * Stages + stage; version 2 and earlier kept only the main route's four stages
        public int[] keys;     // the move each number key casts (route * Stages + stage), in the order the player dragged them
        public string[] slotCommands;   // each quick slot's 搓招, directions + button (5e: the 搓招 follows the slot); "" = the slot's default
        public int[] resources, spent;
        public float[] meters;
        // Version 1 kept a draft card per cleared room. Read once to convert unspent points, then cleared.
        public string pendingRoom;
        public List<string> clearedRooms, queuedRooms;
        /// 学招改占用: every level learned from the gear, in the order learned (route * Stages + stage, one entry a level; the
        /// main route's core the run starts with and levels paid with resources are not in it). The gear taking back
        /// attributes takes back the last ones first.
        public List<int> order;
        /// The run's gear whose attributes the learning takes (SkillOccupancy). Set by the solo hero; null (co-op until its
        /// seats carry gear) keeps the 文献 / 数据 / 样本 recipes.
        [NonSerialized] internal GearBag bag;
        internal bool Occupies => bag != null;
        GearAttrs Attrs => bag != null ? bag.Attrs() : default;

        internal static int Node(int route, int stage) => route * Stages + stage;
        internal static bool ValidNode(int route, int stage) => route >= 0 && route < Routes && stage >= 0 && stage < Stages;

        internal void Ensure(string hero, int cycle)
        {
            if (heroId != hero || playthrough != cycle)
            {
                heroId = hero;
                playthrough = cycle;
                levels = null; keys = null; resources = null; spent = null; meters = null; slotCommands = null;
                clearedRooms = null; queuedRooms = null; pendingRoom = null; order = null;
                version = Version;
            }
            if (resources == null || resources.Length != StudyResource.Count) Array.Resize(ref resources, StudyResource.Count);
            if (spent == null || spent.Length != StudyResource.Count) Array.Resize(ref spent, StudyResource.Count);
            if (meters == null || meters.Length != StudyResource.Count) Array.Resize(ref meters, StudyResource.Count);
            for (int i = 0; i < StudyResource.Count; i++) { resources[i] = Mathf.Max(0, resources[i]); spent[i] = Mathf.Max(0, spent[i]); }
            int main = SkillLoadout.OpenRoute(hero);
            int was = version;
            if (version < 3) Upgrade(main);   // version 3 → 4 only adds the learning order (MatchOrder)
            version = Version;
            if (levels == null || levels.Length != Nodes) Array.Resize(ref levels, Nodes);
            for (int node = 0; node < Nodes; node++)
            {
                int route = node / Stages, stage = node % Stages;
                levels[node] = !SkillLoadout.Learnable(hero, route, stage) ? 0 :
                    Mathf.Clamp(levels[node], route == main && stage == 0 ? 1 : 0, MaxLevel);
            }
            ArrangeKeys(main);
            MatchOrder(main, was < 4);
            if (slotCommands == null || slotCommands.Length != Keys) Array.Resize(ref slotCommands, Keys);
            for (int i = 0; i < slotCommands.Length; i++)
                if (slotCommands[i] != null && !SkillCommandCatalog.Legal(slotCommands[i])) slotCommands[i] = null;
            clearedRooms ??= new List<string>();
            queuedRooms ??= new List<string>();
        }

        // Saves before the tree kept only the main route's four stages; they move onto that route's branch. A version 1 save
        // also kept a draft card per cleared room: the moves already learned count as spent, and each unspent card becomes
        // two of the route's own resource (a card used to be worth one point of a 52-to-19 budget).
        void Upgrade(int main)
        {
            var old = new int[Stages];
            if (levels != null) Array.Copy(levels, old, Mathf.Min(levels.Length, Stages));
            if (version < 2 && main >= 0)
            {
                Array.Clear(spent, 0, spent.Length);
                for (int stage = 0; stage < Stages; stage++)
                    for (int level = stage == 0 ? 2 : 1; level <= Mathf.Min(old[stage], MaxLevel); level++)
                    {
                        var cost = Recipe(main, stage, level);
                        for (int r = 0; r < StudyResource.Count; r++) spent[r] += cost[r];
                    }
                int unspent = (string.IsNullOrEmpty(pendingRoom) ? 0 : 1) + (queuedRooms?.Count ?? 0);
                resources[StudyResource.Order(main)[0]] += 2 * unspent;
                pendingRoom = null;
                queuedRooms?.Clear();
            }
            levels = new int[Nodes];
            if (main >= 0) for (int stage = 0; stage < Stages; stage++) levels[Node(main, stage)] = old[stage];
            keys = null;
            version = Version;
        }

        // A save from before the learning order (version 3) gets one built route by route, stage by stage. Later, the order
        // holds only levels the gear paid for (Study), so it may say less than the levels; an entry the levels no longer
        // back (a save edited by hand) is dropped.
        void MatchOrder(int main, bool rebuild)
        {
            order ??= new List<int>();
            if (rebuild)
            {
                order.Clear();
                for (int node = 0; node < Nodes; node++) for (int i = 0; i < Owed(node, main); i++) order.Add(node);
                return;
            }
            var counted = new int[Nodes];
            order.RemoveAll(node => node < 0 || node >= Nodes || ++counted[node] > Owed(node, main));
        }

        int Owed(int node, int main) => Mathf.Max(0, levels[node] - (node == Node(main, 0) ? 1 : 0));

        // Number keys 1-3 start with the main branch's middle A, B and ultimate (learned or not: an unlearned one draws
        // greyed). Since every route can be learned (第 4 阶段), a key may hold any route's middle or ultimate the player
        // put there (PlaceKey); a save whose keys make no sense starts over from A, B, ultimate.
        void ArrangeKeys(int main)
        {
            if (keys != null && keys.Length < Keys && keys.Length > 0)   // the three-key row (before 第 5 阶段): keys 4-8 start empty
            {
                int[] wider = new int[Keys];
                for (int key = 0; key < Keys; key++) wider[key] = key < keys.Length ? keys[key] : -1;
                keys = wider;
            }
            if (keys != null && keys.Length == Keys && main >= 0)
            {
                bool ok = true;
                for (int key = 0; key < Keys && ok; key++)
                {
                    int node = keys[key];
                    ok = node == -1 || node >= 0 && node < Nodes && node % Stages != 0 && Array.IndexOf(keys, node) == key;
                }
                if (ok) return;
            }
            keys = new int[Keys];
            for (int key = 0; key < Keys; key++) keys[key] = main >= 0 && key + 1 < Stages ? Node(main, key + 1) : -1;
        }

        internal int Level(int route, int stage) =>
            levels != null && ValidNode(route, stage) && Node(route, stage) < levels.Length ? levels[Node(route, stage)] : 0;

        /// The move number key `key` (0-7) casts, as route * Stages + stage, or -1.
        internal int KeyNode(int key) => keys != null && key >= 0 && key < keys.Length ? keys[key] : -1;

        /// The 技能板: put learned middle or ultimate `node` on number key `key` (0-7). If it already sits on another key
        /// the two keys trade; otherwise the key's old move leaves the row (still learned, back with PlaceKey).
        internal bool PlaceKey(int key, int node)
        {
            if (keys == null || key < 0 || key >= keys.Length || node < 0 || node >= Nodes || node % Stages == 0 ||
                levels == null || levels[node] <= 0 || keys[key] == node) return false;
            int at = Array.IndexOf(keys, node);
            if (at >= 0) keys[at] = keys[key];
            keys[key] = node;
            return true;
        }

        /// The number key holding `node`, or -1 (off the row).
        internal int KeyOf(int node) => keys == null ? -1 : Array.IndexOf(keys, node);

        // A move learned for the first time goes on the first empty key; with none, on the first key whose move is not
        // learned yet (清单第三张第 20 条, from the three-key row); with all eight learned it stays off the row (搓招 only).
        void PlaceNew(int node)
        {
            if (keys == null || node % Stages == 0 || Array.IndexOf(keys, node) >= 0) return;
            for (int key = 0; key < keys.Length; key++)
                if (keys[key] < 0 || keys[key] >= Nodes) { keys[key] = node; return; }
            for (int key = 0; key < keys.Length; key++)
                if (levels[keys[key]] <= 0) { keys[key] = node; return; }
        }

        /// Dragging on the skill row: two number keys trade their moves. The universal inputs never move.
        internal bool SwapKeys(int a, int b)
        {
            if (keys == null || a == b || a < 0 || b < 0 || a >= keys.Length || b >= keys.Length) return false;
            (keys[a], keys[b]) = (keys[b], keys[a]);
            return true;
        }

        /// Quick slot `key`'s 搓招 (directions + button): the player's choice, or the slot's default.
        internal string SlotCommand(int key)
        {
            if (key < 0 || key >= Keys) return "";
            string chosen = slotCommands != null && key < slotCommands.Length ? slotCommands[key] : null;
            return string.IsNullOrEmpty(chosen) ? SkillCommandCatalog.SlotDefaults[key] : chosen;
        }

        /// The 搓招 a middle move or ultimate answers to now (directions + button): its slot's when it sits on one, else its
        /// own default, or that default's stand-in when a slot uses it (SkillCommandCatalog.Spare). "" for a core.
        internal string Motion(int route, int stage)
        {
            if (!ValidNode(route, stage) || stage == 0) return "";
            int key = KeyOf(Node(route, stage));
            if (key >= 0) return SlotCommand(key);
            return SkillCommandCatalog.OffRow(SkillCommandCatalog.Own(PracticeSkillBook.GuideId(heroId, route, stage)), SlotCommandsNow());
        }

        internal string[] SlotCommandsNow() { var eight = new string[Keys]; for (int k = 0; k < Keys; k++) eight[k] = SlotCommand(k); return eight; }

        /// 录搓招: quick slot `key` takes `want`, any legal 搓招; a slot that had it takes this one's old.
        internal bool SetCommand(int key, string want)
        {
            if (key < 0 || key >= Keys || !SkillCommandCatalog.Legal(want)) return false;
            if (slotCommands == null || slotCommands.Length != Keys) Array.Resize(ref slotCommands, Keys);
            string old = SlotCommand(key);
            if (want == old) return false;
            for (int other = 0; other < Keys; other++)
                if (other != key && SlotCommand(other) == want) slotCommands[other] = old;
            slotCommands[key] = want;
            return true;
        }

        internal int Held(int resource) => resources != null && StudyResource.Valid(resource) ? resources[resource] : 0;
        internal int Spent(int resource) => spent != null && StudyResource.Valid(resource) ? spent[resource] : 0;
        internal int HeldTotal { get { int n = 0; for (int r = 0; r < StudyResource.Count; r++) n += Held(r); return n; } }

        internal static int Price(int stage, int level) =>
            level <= 1 ? (stage == 0 ? 1 : stage == 3 ? 6 : 3) : level <= 3 ? 2 : 3;

        /// What raising the route's `stage` to `level` costs, per resource. The route's own resource is in every recipe
        /// (a General is paid in it alone); middle A leans on the second resource, middle B on the third, the ultimate
        /// takes all three evenly.
        internal static int[] Recipe(int route, int stage, int level)
        {
            var order = StudyResource.Order(route);
            var cost = new int[StudyResource.Count];
            int total = Price(stage, level);
            if (total <= 0) return cost;
            switch (stage)
            {
                case 0: cost[order[0]] = total; break;
                case 1: case 2:
                    cost[order[0]] = 1;
                    cost[order[stage]] = total - 1;
                    break;
                default:
                    for (int i = 0; i < total; i++)
                    {   // an odd step alternates its extra between the two others
                        int pick = i % 3 == 0 ? 0 : (i + level) % 2 == 0 ? 1 : 2;
                        cost[order[pick]]++;
                    }
                    break;
            }
            return cost;
        }

        internal int[] NextRecipe(int route, int stage) => Recipe(route, stage, Level(route, stage) + 1);

        /// null when the move can be studied now, else the reason it cannot.
        internal string StudyBlock(string hero, int route, int stage)
        {
            if (hero != heroId || !ValidNode(route, stage)) return "无法研习";
            if (!SkillLoadout.Learnable(hero, route, stage)) return "未开放";
            if (Level(route, stage) >= MaxLevel) return "已满级";
            if (!SkillStudyRules.CanStudyStage(stage, Level(route, 0) > 0, Level(route, 1) > 0, Level(route, 2) > 0))
                return stage == 3 ? "先学任一中级" : "先学这一枝的初始招";
            if (MiddleWaitsForCores(stage)) return "先学满六个初始招";
            if (Occupies) return SkillOccupancy.Block(order, route, stage, Level(route, stage) + 1, Attrs);
            var cost = NextRecipe(route, stage);
            for (int r = 0; r < StudyResource.Count; r++)
                if (Held(r) < cost[r]) return StudyResource.Names[r] + "不足";
            return null;
        }

        /// 主创 12-21「必须至少把所有第一排的全至少升到 1 级，才能开始学第一个中级技能」: until the first middle move is learned,
        /// a middle move (A or B of any route) waits for every core this hero can learn to be at level 1 or more. Once a middle
        /// move is known the gate is gone for good (a save that already has one is not held back).
        internal bool MiddleWaitsForCores(int stage)
        {
            if (stage != 1 && stage != 2 || heroId == null || companionStudy || CoreGateOffForTests || !CoreGate) return false;
            for (int route = 0; route < Routes; route++)
                if (Level(route, 1) > 0 || Level(route, 2) > 0) return false;
            for (int route = 0; route < Routes; route++)
                if (SkillLoadout.Learnable(heroId, route, 0) && Level(route, 0) <= 0) return true;
            return false;
        }

        /// A companion's own study (AutoStudy) keeps to the main branch as before and is not held by the core gate.
        [NonSerialized] bool companionStudy;
        /// Older checks that study a middle move from a fresh tree (RunSkillPlaytest) turn the core gate off; SkillRowCheck checks it.
        internal static bool CoreGateOffForTests;
        /// The gate itself (tuning key study.coreGate, on): the bot statistics turn it off to measure what it costs.
        internal static float CoreGateOn = 1f;   // tuning study.coreGate (a number, so the design desk can read it)
        internal static bool CoreGate => CoreGateOn >= .5f;

        /// Some move of the tree can be studied now.
        internal bool AnyStudyable(string hero)
        {
            for (int node = 0; node < Nodes; node++)
                if (StudyBlock(hero, node / Stages, node % Stages) == null) return true;
            return false;
        }

        internal bool Study(string hero, int route, int stage)
        {
            if (StudyBlock(hero, route, stage) != null) return false;
            if (!Occupies)
            {
                var cost = NextRecipe(route, stage);
                for (int r = 0; r < StudyResource.Count; r++) { resources[r] -= cost[r]; spent[r] += cost[r]; }
            }
            levels[Node(route, stage)]++;
            if (levels[Node(route, stage)] == 1) PlaceNew(Node(route, stage));
            // only what the gear pays for can be taken back: a level bought with 文献 / 数据 / 样本 (序章, before the maze's
            // gear) stays when the run's gear starts empty in chapter 1
            if (Occupies) (order ??= new List<int>()).Add(Node(route, stage));
            return true;
        }

        /// 遗忘 (issue 436): null when the last learned level of a move can be given back now, else why not. What stands on it goes first.
        internal string ForgetBlock(int route, int stage)
        {
            if (!Occupies || order == null || !ValidNode(route, stage) || !order.Contains(Node(route, stage))) return "没有可忘的";
            if (Level(route, stage) > 1) return null;
            bool a = Level(route, 1) > 0, b = Level(route, 2) > 0, top = Level(route, 3) > 0;
            return stage == 0 ? a || b || top ? "先忘掉上面的招" : null : stage < 3 && top && !(stage == 1 ? b : a) ? "先忘掉上面的招" : null;
        }

        /// Gives back the last learned level of a move, and all it took of the attributes.
        internal bool Forget(int route, int stage)
        {
            if (ForgetBlock(route, stage) != null) return false;
            int node = Node(route, stage);
            order.RemoveAt(order.LastIndexOf(node));
            levels[node] = Mathf.Max(0, levels[node] - 1);
            return true;
        }

        /// What the learned moves take of the attributes now (zero without gear).
        internal GearAttrs Used => SkillOccupancy.Used(order);

        /// After the gear changed: while what is learned takes more than the attributes have (or a threshold is no longer
        /// met), take back the last learned level. Returns each level taken back, in that order, with the level the move
        /// is left at (0: unlearned).
        internal List<(int route, int stage, int level)> Trim()
        {
            var lost = new List<(int, int, int)>();
            if (!Occupies || order == null) return lost;
            var a = Attrs;
            while (order.Count > 0 && !SkillOccupancy.Fits(order, a))
            {
                int node = order[order.Count - 1];
                order.RemoveAt(order.Count - 1);
                levels[node] = Mathf.Max(0, levels[node] - 1);
                lost.Add((node / Stages, node % Stages, levels[node]));
            }
            return lost;
        }

        internal void Add(int resource, int amount)
        {
            if (!StudyResource.Valid(resource) || amount == 0) return;
            resources[resource] = Mathf.Max(0, resources[resource] + amount);
        }

        internal bool Take(int resource, int amount)
        {
            if (!StudyResource.Valid(resource) || amount <= 0 || resources[resource] < amount) return false;
            resources[resource] -= amount;
            return true;
        }

        /// Adds a kill's worth to the drop meter of that resource; returns the whole units that came out.
        internal int Meter(int resource, float amount)
        {
            if (!StudyResource.Valid(resource) || amount <= 0) return 0;
            meters[resource] += amount;
            int whole = Mathf.FloorToInt(meters[resource] + 1e-4f);
            meters[resource] -= whole;
            return whole;
        }

        /// 0, 1 or 2: the specialist tier of a discipline from what has been spent on it.
        internal int Tier(int resource) => Mathf.Min(2, Spent(resource) / SpecialistStep);
        internal bool Crossed(int a, int b) => Spent(a) >= CrossingSpend && Spent(b) >= CrossingSpend;

        internal bool AutoStudy(string hero)
        {
            // Companions keep to the main branch, as before the tree: new moves first, then whichever learned move is lowest.
            int main = SkillLoadout.OpenRoute(hero);
            if (main < 0) return false;
            bool any = false;
            companionStudy = true;
            try {
            for (int guard = 0; guard < 32; guard++)
            {
                int pick = -1;
                for (int stage = 0; stage < Stages; stage++)
                {
                    if (StudyBlock(hero, main, stage) != null) continue;
                    if (pick < 0) { pick = stage; continue; }
                    bool fresh = Level(main, stage) == 0, pickFresh = Level(main, pick) == 0;
                    if (fresh && !pickFresh || fresh == pickFresh && Level(main, stage) < Level(main, pick)) pick = stage;
                }
                if (pick < 0 || !Study(hero, main, pick)) break;
                any = true;
            }
            } finally { companionStudy = false; }
            return any;
        }
    }
}
