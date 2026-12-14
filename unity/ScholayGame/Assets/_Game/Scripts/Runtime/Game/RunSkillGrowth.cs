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
        internal const int MaxLevel = 5, Stages = 4, Routes = SkillLoadout.Cores, Nodes = Routes * Stages, Version = 3;
        /// Number keys 1-3 (row slots 7-9).
        internal const int Keys = SkillLoadout.Count - SkillLoadout.Cores;
        // A General costs 1 to learn, a middle move 3, the ultimate 6; Lv2-3 cost 2 each, Lv4-5 cost 3 each
        // (52 for the main branch's four moves).
        internal const int SpecialistStep = 3, CrossingSpend = 3;
        public string heroId;
        public int playthrough, version;
        public int[] levels;   // route * Stages + stage; version 2 and earlier kept only the main route's four stages
        public int[] keys;     // the move each number key casts (route * Stages + stage), in the order the player dragged them
        public string[] commands;   // the 搓招 the player chose for the main branch's A, B and ultimate (stage - 1); "" = default
        public int[] resources, spent;
        public float[] meters;
        // Version 1 kept a draft card per cleared room. Read once to convert unspent points, then cleared.
        public string pendingRoom;
        public List<string> clearedRooms, queuedRooms;

        internal static int Node(int route, int stage) => route * Stages + stage;
        internal static bool ValidNode(int route, int stage) => route >= 0 && route < Routes && stage >= 0 && stage < Stages;

        internal void Ensure(string hero, int cycle)
        {
            if (heroId != hero || playthrough != cycle)
            {
                heroId = hero;
                playthrough = cycle;
                levels = null; keys = null; resources = null; spent = null; meters = null; commands = null;
                clearedRooms = null; queuedRooms = null; pendingRoom = null;
                version = Version;
            }
            if (resources == null || resources.Length != StudyResource.Count) Array.Resize(ref resources, StudyResource.Count);
            if (spent == null || spent.Length != StudyResource.Count) Array.Resize(ref spent, StudyResource.Count);
            if (meters == null || meters.Length != StudyResource.Count) Array.Resize(ref meters, StudyResource.Count);
            for (int i = 0; i < StudyResource.Count; i++) { resources[i] = Mathf.Max(0, resources[i]); spent[i] = Mathf.Max(0, spent[i]); }
            int main = SkillLoadout.OpenRoute(hero);
            if (version < Version) Upgrade(main);
            if (levels == null || levels.Length != Nodes) Array.Resize(ref levels, Nodes);
            for (int node = 0; node < Nodes; node++)
            {
                int route = node / Stages, stage = node % Stages;
                levels[node] = !SkillLoadout.Playable(hero, route, stage) ? 0 :
                    Mathf.Clamp(levels[node], route == main && stage == 0 ? 1 : 0, MaxLevel);
            }
            ArrangeKeys(main);
            if (commands == null || commands.Length != Stages - 1) Array.Resize(ref commands, Stages - 1);
            for (int i = 0; i < commands.Length; i++)
                if (commands[i] != null && Array.IndexOf(SkillCommandCatalog.Choices, commands[i]) < 0) commands[i] = null;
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

        // Number keys 1-3 hold the main branch's middle A, B and ultimate in the player's order (learned or not: an
        // unlearned one draws greyed). Anything else, such as a save from before the tree, starts from A, B, ultimate.
        void ArrangeKeys(int main)
        {
            if (keys != null && keys.Length == Keys && main >= 0)
            {
                bool all = true;
                for (int stage = 1; stage < Stages && all; stage++) all = Array.IndexOf(keys, Node(main, stage)) >= 0;
                if (all) return;
            }
            keys = new int[Keys];
            for (int key = 0; key < Keys; key++) keys[key] = main >= 0 && key + 1 < Stages ? Node(main, key + 1) : -1;
        }

        internal int Level(int route, int stage) =>
            levels != null && ValidNode(route, stage) && Node(route, stage) < levels.Length ? levels[Node(route, stage)] : 0;

        /// The move number key `key` (0-2) casts, as route * Stages + stage, or -1.
        internal int KeyNode(int key) => keys != null && key >= 0 && key < keys.Length ? keys[key] : -1;

        /// Dragging on the skill row: two number keys trade their moves. The universal inputs never move.
        internal bool SwapKeys(int a, int b)
        {
            if (keys == null || a == b || a < 0 || b < 0 || a >= keys.Length || b >= keys.Length) return false;
            (keys[a], keys[b]) = (keys[b], keys[a]);
            return true;
        }

        /// The 搓招 directions of the main branch's stage (1-3): the player's choice, or the default (SkillCommandCatalog).
        internal string Command(int stage)
        {
            string chosen = commands != null && stage >= 1 && stage <= commands.Length ? commands[stage - 1] : null;
            if (!string.IsNullOrEmpty(chosen)) return chosen;
            int main = SkillLoadout.OpenRoute(heroId);
            return main >= 0 && SkillCommandCatalog.TryRule(PracticeSkillBook.GuideId(heroId, main, stage), out string d, out _) ? d : "";
        }

        /// The 技能板: give stage (1-3) the 搓招 SkillCommandCatalog.Choices[choice]. A move of the branch on the same button
        /// that had it takes this move's old one, so no two answer to the same 搓招.
        internal bool SetCommand(int stage, int choice)
        {
            int main = SkillLoadout.OpenRoute(heroId);
            if (main < 0 || stage < 1 || stage >= Stages || choice < 0 || choice >= SkillCommandCatalog.Choices.Length) return false;
            if (commands == null || commands.Length != Stages - 1) Array.Resize(ref commands, Stages - 1);
            string want = SkillCommandCatalog.Choices[choice], old = Command(stage);
            if (want == old) return false;
            SkillCommandCatalog.TryRule(PracticeSkillBook.GuideId(heroId, main, stage), out _, out char button);
            for (int other = 1; other < Stages; other++)
                if (other != stage && Command(other) == want &&
                    SkillCommandCatalog.TryRule(PracticeSkillBook.GuideId(heroId, main, other), out _, out char b) && b == button)
                    commands[other - 1] = old;
            commands[stage - 1] = want;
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
            if (!SkillLoadout.Playable(hero, route, stage)) return "未开放";
            if (Level(route, stage) >= MaxLevel) return "已满级";
            if (!SkillStudyRules.CanStudyStage(stage, Level(route, 0) > 0, Level(route, 1) > 0, Level(route, 2) > 0))
                return stage == 3 ? "先学任一中级" : "先学这一枝的初始招";
            var cost = NextRecipe(route, stage);
            for (int r = 0; r < StudyResource.Count; r++)
                if (Held(r) < cost[r]) return StudyResource.Names[r] + "不足";
            return null;
        }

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
            var cost = NextRecipe(route, stage);
            for (int r = 0; r < StudyResource.Count; r++) { resources[r] -= cost[r]; spent[r] += cost[r]; }
            levels[Node(route, stage)]++;
            return true;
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
            return any;
        }
    }
}
