using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 学招改占用 (planning/地牢关卡与装备 第 4 阶段, economy.json learn): learning a move no longer spends 文献 / 数据 / 样本; it
    /// takes part of the three main attributes the gear gives (智力 / 技艺 / 体能), and needs one of them to have reached a
    /// threshold. 门槛看累计、占用看额度: the threshold looks at the whole attribute, the take at what is not taken yet; the
    /// derived stats keep counting the whole. When the gear changes and some attribute is taken past what it has, the last
    /// learned levels come back off first (RunSkillGrowth.Trim). The same numbers and order as the desk's GearLearner.
    ///
    /// Routes and attributes: routes 0-1 are 符巫姆 (智力), 2-3 乌斯塔 (技艺), 4-5 塔吉巴 (体能). A route's General (core)
    /// takes its own attribute; middle A its own and the next one (智力 → 技艺 → 体能 → 智力), middle B its own and the one
    /// after; the ultimate all three evenly; Lv2-3 and Lv4-5 their own.
    internal static class SkillOccupancy
    {
        internal static int Attr(int route) => route / 2;

        /// The attribute colours (the compass's axes, the Rasta hexagram of the 肖莱系统 icon): 智力 green, 技艺 gold, 体能 red.
        internal static readonly Color[] Colors = { new Color32(0x7F, 0xD0, 0x6E, 255), new Color32(0xF2, 0xCC, 0x4B, 255), new Color32(0xE8, 0x5B, 0x4F, 255) };

        struct Cost { public double take, need; }

        static Cost Get(string id, double take, double need)
        {
            var rows = DesignData.Current?.economy?.learn;
            if (rows != null) foreach (var r in rows) if (r.id == id) return new Cost { take = r.take, need = r.need };
            return new Cost { take = take, need = need };
        }

        /// What raising `route`'s `stage` to `level` takes of each attribute, and the attribute it needs (-1: none) and how much.
        internal static GearAttrs Take(int route, int stage, int level, out int needAttr, out double needN)
        {
            int a = Attr(route);
            var take = new GearAttrs();
            needAttr = -1; needN = 0;
            if (level <= 1)
            {
                if (stage == 0) { take[a] = Get("learn.general", 1, 0).take; return take; }
                if (stage == 3)
                {
                    var u = Get("learn.ultimate", 12, 18);
                    for (int x = 0; x < 3; x++) take[x] = u.take / 3;
                    needAttr = a; needN = u.need;
                    return take;
                }
                var m = Get("learn.middle", 6, 8);
                double own = System.Math.Floor(m.take * 2 / 3 + 0.5);
                take[a] = own;
                take[(a + stage) % 3] = m.take - own;   // A: the next attribute, B: the one after
                needAttr = a; needN = m.need;
                return take;
            }
            var lv = level >= 4 ? Get("learn.lv4to5", 6, 25) : Get("learn.lv2to3", 4, 0);
            take[a] = lv.take;
            if (lv.need > 0) { needAttr = a; needN = lv.need; }
            return take;
        }

        /// What the learned levels in `order` (route * Stages + stage, one entry a level) take altogether.
        internal static GearAttrs Used(IEnumerable<int> order)
        {
            var used = new GearAttrs();
            var seen = new Dictionary<int, int>();
            if (order == null) return used;
            foreach (int node in order)
            {
                int level = seen.TryGetValue(node, out int n) ? n + 1 : 1;
                seen[node] = level;
                var t = Take(node / RunSkillGrowth.Stages, node % RunSkillGrowth.Stages, level, out _, out _);
                for (int x = 0; x < 3; x++) used[x] += t[x];
            }
            return used;
        }

        /// What learning the next level (`level`) really takes: Used counts only the levels in `order`, and the main route's
        /// core starts with a level that is not in it, so its raises take 1, 4, 4, 6 (15 in all). The board asked 4, 4, 6, 6
        /// (20) for them until 12-24. The threshold stays the one of the level itself.
        internal static GearAttrs Step(List<int> order, int route, int stage, int level, out int needAttr, out double needN)
        {
            int node = RunSkillGrowth.Node(route, stage), paid = 1;
            if (order != null) foreach (int n in order) if (n == node) paid++;
            Take(route, stage, level, out needAttr, out needN);
            return Take(route, stage, paid, out _, out _);
        }

        /// null when the next level fits `attrs` on top of what `order` takes, else why not (for the study board).
        internal static string Block(List<int> order, int route, int stage, int level, GearAttrs attrs)
        {
            var take = Step(order, route, stage, level, out int needAttr, out double needN);
            var used = Used(order);
            if (needAttr >= 0 && attrs[needAttr] < needN) return $"{GearAttrs.Names[needAttr]}要到 {needN:0}";
            for (int x = 0; x < 3; x++)
                if (used[x] + take[x] > attrs[x] + 1e-9) return $"{GearAttrs.Names[x]}不够（还差 {used[x] + take[x] - attrs[x]:0}）";
            return null;
        }

        /// Whether the learned levels in `order` all still fit: nothing taken past what `attrs` has, every threshold met.
        internal static bool Fits(List<int> order, GearAttrs attrs)
        {
            var used = Used(order);
            for (int x = 0; x < 3; x++) if (used[x] > attrs[x] + 1e-9) return false;
            var seen = new Dictionary<int, int>();
            foreach (int node in order)
            {
                int level = seen.TryGetValue(node, out int n) ? n + 1 : 1;
                seen[node] = level;
                Take(node / RunSkillGrowth.Stages, node % RunSkillGrowth.Stages, level, out int needAttr, out double needN);
                if (needAttr >= 0 && attrs[needAttr] < needN) return false;
            }
            return true;
        }
    }
}
