using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// A piece's one short line (主创 12-20: 简要描述 什么词条). The text is gear.json's `use`, the only copy: the gear page, the
    /// camp's collection, the pod and the plaque over a lying piece all read it here, and the desk edits it. {name} in it is
    /// a number the game itself uses, so the words cannot drift from the effect: a key of the item's fx (raised for 圣堂 /
    /// 堕落, as GearFx.N reads it), {lv} {split} {blast} what a 词条件 does at its level for this hero, or a key of gear.sim.
    /// "" = no 词条: the piece only gives its attribute.
    internal static class GearLine
    {
        /// Numbers the effects round to whole ones (GearFx: RoundToInt).
        static readonly HashSet<string> Counts = new HashSet<string> { "charges", "cost", "jumps", "every", "bullets", "sooner", "rounds", "stacks", "followers" };

        internal static string Of(GearOwned o, string hero) => Of(o.item, o.q, o.lv, hero);

        internal static string Of(GearItem it, string quality, int lv, string hero)
        {
            if (it == null || string.IsNullOrEmpty(it.use)) return "";
            var sb = new StringBuilder();
            foreach (var clause in it.use.Split('；'))
            {
                var said = Fill(clause, it, quality, Mathf.Max(1, lv), hero, out bool nothing);
                if (nothing) continue;   // 圣堂 takes the cost away: 「生命上限 −0%」 is not said
                if (sb.Length > 0) sb.Append('；');
                sb.Append(said);
            }
            return sb.ToString();
        }

        static string Fill(string text, GearItem it, string quality, int lv, string hero, out bool nothing)
        {
            nothing = false;
            var sb = new StringBuilder();
            int at = 0;
            while (at < text.Length)
            {
                int open = text.IndexOf('{', at), close = open < 0 ? -1 : text.IndexOf('}', open);
                if (close < 0) break;
                sb.Append(text, at, open - at);
                string key = text.Substring(open + 1, close - open - 1);
                if (Value(key, it, quality, lv, hero) is float v)
                {
                    if (v == 0f) nothing = true;
                    sb.Append(v.ToString("0.##", CultureInfo.InvariantCulture).Replace('-', '−'));
                }
                else sb.Append('{').Append(key).Append('}');   // a key nobody knows stays as written: GearFxCheck fails on it
                at = close + 1;
            }
            return sb.Append(text, at, text.Length - at).ToString();
        }

        static float? Value(string key, GearItem it, string quality, int lv, string hero)
        {
            foreach (var k in it.fx)
                if (k.key == key)
                {
                    float v = GearHoly.Scaled(key, (float)k.value, quality);
                    return Counts.Contains(key) ? Mathf.RoundToInt(v) : v;
                }
            int hits = Level(lv, hero);
            switch (key)
            {
                case "lv": return hits;
                case "split": return Mathf.Round(100f * (AmmoTuning.SplitDamage + AmmoTuning.SplitDamagePerLevel * hits));
                case "blast": return Mathf.Round(100f * (AmmoTuning.BlastDamage + AmmoTuning.BlastDamagePerLevel * hits));
            }
            foreach (var k in DesignData.Current.gear.sim) if (k.key == key) return (float)k.value;
            return null;
        }

        /// The level a 词条件 hits with: the same for all four (主创 12-21: no piece gives one hero more than another).
        static int Level(int lv, string hero) => lv;

        /// The piece's small bonuses (挂钩) in one line, 「攻速 +8%」, said as the attributes are (主创 12-28); "" when it has none.
        /// The words are gear.json's hookText. What its kind of armour adds is told by the kind's picture, not here.
        internal static string Bonus(GearItem it)
        {
            if (it?.hooks == null || it.hooks.Length == 0) return "";
            var sb = new StringBuilder();
            foreach (var h in it.hooks)
            {
                string text = null;
                foreach (var t in DesignData.Current.gear.hookText) if (t.key == h.key) { text = t.text; break; }
                if (sb.Length > 0) sb.Append('，');
                sb.Append(text == null ? "{" + h.key + "}" : text.Replace("{n}", h.value.ToString("0.##", CultureInfo.InvariantCulture)));   // no words for it: GearFxCheck fails on the braces
            }
            return sb.ToString();
        }

        /// How wide a line is in full-width characters (a digit or a sign is half of one, a space nothing).
        internal static float Width(string s)
        {
            float w = 0f;
            foreach (char c in s) if (c != ' ') w += c > 0x2000 && c != '−' ? 1f : .5f;
            return w;
        }
        internal const float MaxWidth = 16f;
    }

    /// What a plaque says about one piece for one player (插画会话 draws it). No words are put together here but the line.
    internal sealed class GearCard
    {
        internal GearItem item;
        internal string name, quality, icon;
        /// 部位: the slot's id and its name on screen.
        internal string slot, slotName;
        /// 属性: GearAttrs index (0 智力, 1 技艺, 2 体能; -1 none), its name and the points this piece gives.
        internal int attr = -1;
        internal string attrName = "";
        internal double points;
        /// 短句, "" when the piece has no 词条.
        internal string line = "";
        /// 小加成: what the piece adds besides its attribute, 「攻速 +8%」; "" when nothing.
        internal string bonus = "";
        /// A 词条件's level once it is picked up, and its highest (0 / 0: not a 词条件). `raises`: the player has one, this copy raises it.
        internal int level, maxLevel;
        internal bool raises;

        /// 套装: the rule's name ("" = belongs to none), the chapter, the pieces of it worn now, after this one goes on (in
        /// place of `against`), and how many light the rule.
        internal string setName = "";
        internal int setChapter, setWorn, setAfter;
        internal const int SetNeeds = 3;
        /// A chapter's outfit is five pieces (帽衣带裤鞋, 主创 12-22): the count reads 「惯性 3/5」.
        internal const int SetFull = 5;

        /// The small pictures of a set (its rule's chapter, 1–6) and of a kind of armour (cloth, light, heavy); null: none.
        internal static Sprite SetMark(int chapter) => GameSprites.Get("gear-setmark-" + chapter);
        internal static Sprite ArmourMark(string armour) => string.IsNullOrEmpty(armour) ? null : GameSprites.Get("gear-armour-" + armour);

        /// This hero may wear it (编号手环 only fits its owner).
        internal bool fits = true;
        /// The very same piece is worn already (a second one cannot go on; a 词条件 raises the first instead).
        internal bool wornAlready;
        /// Its slot has room: picked up, it goes on at once and takes nothing's place.
        internal bool room;
        /// Worn now in the same slot (one for 头 身 手 脚, up to four 饰品, one or two 改装件 of its type).
        internal List<GearOwned> sameSlot = new List<GearOwned>();
        /// The worn piece the difference is against: the one in the slot, of several the one with the fewest points. Null
        /// when there is room, or nothing would change.
        internal GearOwned against;
        /// 属性差: what the three attributes gain (+) or lose (−) with this piece on in place of `against`.
        internal GearAttrs diff;

        /// `bag` is the bag of the player who reads the plaque (GearMaze.Mine on this machine, in co-op too), null: no comparison.
        internal static GearCard Of(GearOwned o, GearBag bag, string hero)
        {
            var g = DesignData.Current.gear;
            var it = o.item;
            var c = new GearCard
            {
                item = it, name = it.name, quality = o.q, icon = it.icon, slot = it.slot, slotName = it.slot,
                attr = GearAttrs.Index(o.attr), points = GearMath.PointsOf(g, o), fits = GearBag.Fits(it, hero),
            };
            if (c.attr >= 0) c.attrName = GearAttrs.Names[c.attr];
            foreach (var s in g.slots) if (s.id == it.slot) c.slotName = s.name;

            var worn = bag?.Loadout().Worn() ?? new List<GearOwned>();
            foreach (var w in worn)
            {
                if (it.SamePlace(w.item)) c.sameSlot.Add(w);
                if (w.item.id == it.id) c.wornAlready = true;
            }
            if (it.type == "affix")
            {
                var have = worn.Find(w => w.item.id == it.id) ?? bag?.Pack().Find(w => w.item.id == it.id);
                c.maxLevel = Mathf.Max(1, it.maxLv);
                c.raises = have != null;
                c.level = have != null ? Mathf.Min(Mathf.Max(1, have.lv) + 1, c.maxLevel) : Mathf.Max(1, o.lv);
            }
            c.bonus = GearLine.Bonus(it);
            c.line = GearLine.Of(it, o.q, Mathf.Max(1, c.level), hero);

            bool changes = bag != null && c.fits && !c.wornAlready && !c.raises;
            c.room = changes && c.sameSlot.Count < bag.Cap(it);
            if (changes && !c.room)
                foreach (var w in c.sameSlot)
                    if (c.against == null || GearMath.PointsOf(g, w) < GearMath.PointsOf(g, c.against)) c.against = w;
            if (changes)
            {
                if (c.attr >= 0) c.diff[c.attr] += c.points;
                if (c.against != null && GearAttrs.Index(c.against.attr) is int was && was >= 0) c.diff[was] -= GearMath.PointsOf(g, c.against);
            }

            if (it.type == "set")
            {
                c.setChapter = it.chapter;
                foreach (var r in g.rules) if (r.chapter == it.chapter) c.setName = r.name;
                bool Ours(GearOwned w) => w.item.type == "set" && w.item.chapter == it.chapter;
                foreach (var w in worn) if (Ours(w)) c.setWorn++;
                c.setAfter = c.setWorn + (changes ? 1 : 0) - (c.against != null && Ours(c.against) ? 1 : 0);
            }
            return c;
        }

        /// The same by the picture on the floor: a co-op guest's machine has no GearField, only the host's pictures
        /// (LanVisual) — every piece's icon is its own. Null: no piece has it.
        internal static GearCard OfIcon(string icon, GearBag bag, string hero)
        {
            if (string.IsNullOrEmpty(icon)) return null;
            foreach (var it in DesignData.Current.gear.items) if (it.icon == icon) return Of(new GearOwned(it, ""), bag, hero);
            return null;
        }
    }
}
