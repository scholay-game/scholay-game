using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Keep the v1 route and slot-order bits. V2 adds independent learned stages for each route.
    internal static class RhinoSpecialization
    {
        static readonly string Preference = "rhino.specialization.v1." + Hash128.Compute(LanProgress.DataPath);
        internal const int Modern = 1 << 27, SharedGreen = 1 << 28;
        internal const int MaxChoice = (1 << 29) - 1;
        internal const int SlotCount = SkillLoadout.Count;
        internal static readonly string[] Routes = {
            "rhino.fumbo.ride", "rhino.fumbo.summon", "rhino.ustadi.rapid", "rhino.ustadi.charge",
            "rhino.tajriba.technique", "rhino.tajriba.combo"
        };
        internal static readonly string[] Branches = { "符巫姆", "乌斯塔", "塔吉巴" };
        internal static readonly string[] Stages = { "初始核心", "中级 A", "中级 B", "终极技能" };
        static readonly string[] suffixes = { "core","a","b","ult" };
        static readonly Dictionary<string,FieldGuideEntry> entries = new();
        internal static int Preferred => Mathf.Clamp(PlayerPrefs.GetInt(Preference, 0), 0, MaxChoice);
        internal static bool HasChoice => PlayerPrefs.HasKey(Preference);
        internal static void Save(int choice) { PlayerPrefs.SetInt(Preference, choice); PlayerPrefs.Save(); }
        internal static int RouteFor(int choice, int group) => 2 * group + ((choice >> group) & 1);
        internal static int MiddleFor(int choice, int route) => 1 + ((choice >> (3 + route)) & 1);
        static int SetBit(int choice, int bit, bool on) => on ? choice | (1 << bit) : choice & ~(1 << bit);
        internal static int ChooseRoute(int choice, int route) => SetBit(choice, route / 2, (route & 1) != 0);
        internal static int ChooseMiddle(int choice, int route, int stage) => SetBit(choice, 3 + route, stage == 2);
        internal static string Id(int route, int stage) => Routes[route] + "." + suffixes[stage];

        internal static FieldGuideEntry Route(int route)
        {
            if (entries.Count == 0)
            {
                var guide = Resources.Load<FieldGuideCatalog>("FieldGuide");
                if (guide) foreach (var item in guide.entries) entries[item.id] = item;
            }
            entries.TryGetValue(Routes[route], out var result);
            return result;
        }

        internal static string Name(int route,int stage)
        {
            var names = Route(route)?.slotNames;
            return names != null && stage < names.Length ? names[stage] : "";
        }

        internal static string Icon(string id) => "skill-" + id.Replace('.', '-');

        internal static string Instructions(string id) => id switch
        {
            "rhino.fumbo.ride.core" => "空格+L：跳到高点按 L，老爷车落在身下，牛犀犀站进车里。车自己慢慢往前开，5 秒后散架爆炸。车上只能转身和按 J 远攻，按 F 下车；队友也能按 F 上车，一次一人。手柄用 LT。",
            "rhino.fumbo.ride.a" => "飞弹车召出后停靠。按 F 上车，驾车接近敌人会自动发射液体飞弹，再按 F 下车。",
            "rhino.fumbo.ride.b" => "召出停靠的化学卡车，按 F 乘降。下车后再按住此招选目标，松手发车撞向落点并自毁。",
            "rhino.fumbo.ride.ult" => "召出停靠的犀牛公交，按 F 乘降，驾驶中可发射飞弹。下车后再按住此招，松手后公交冲向指定落点自毁。",
            "rhino.fumbo.summon.core" => "被动：击杀小怪时有概率在倒下处多一头电子牛，自行寻敌。最多 3 头，离开房间时散去。",
            "rhino.fumbo.summon.a" => "召来木制机关牛，沿场地进攻。",
            "rhino.fumbo.summon.b" => "将公牛大炮部署在地面，以固定炮位支援战斗。",
            "rhino.fumbo.summon.ult" => "召来化学三角龙，协助攻击附近敌人。",
            "rhino.ustadi.rapid.core" => "J+L 居合：闪身反手一棒，快速打出一小撮铁花，同时往后小跳一步（比 L 后跳小）。伤害全来自铁花。",
            "rhino.ustadi.rapid.a" => "旋转身体，朝多个方向连续投掷。",
            "rhino.ustadi.rapid.b" => "长按 J 自动跃起，滞空向下投球，松开即停。每次升空最多 10 球；继续按住，落地后自动起跳投完余量，共 20 球。",
            "rhino.ustadi.rapid.ult" => "以加特林的射速连续打出元素弹幕。",
            "rhino.ustadi.charge.core" => "被动生效。远程普攻是球棒打铁花。按住 J 从包里掏出 1 到 3 个球，松手连击打出，每粒铁花落地炸开一小片范围伤害。",
            "rhino.ustadi.charge.a" => "方向键选定落点，J 投出磁暴陷阱，K 取消。",
            "rhino.ustadi.charge.b" => "方向键选择落点，J 投出岩浆反射仪引发地裂，K 取消。",
            "rhino.ustadi.charge.ult" => "在前方召出持续 20 秒的龙卷风，卷过的敌人均会持续受到伤害。按住 J 使风暴逐渐扩大，以 WASD 或方向键操纵风眼。松开 J 后，牛犀犀恢复自由移动，风暴在松手的位置维持大小，直到再次引导或消散。",
            "rhino.tajriba.technique.core" => "长按 K 接招：压低身子，犀角对准前方。没挨打松手，往前冲一小段，撞开路上的敌人，最前面那只被角尖挑起；硬扛攒劲后松手，冲得更远、撞得更重；精准接招，角尖挑开对方，顺势冲出把人顶飞。",
            "rhino.tajriba.technique.a" => "高速翻滚并获得霸体，方向键转向。持续 6 秒，结束后自身眩晕 2 秒。",
            "rhino.tajriba.technique.b" => "连续突进，以多段撞击打穿前方敌人。",
            "rhino.tajriba.technique.ult" => "牛犀犀原地放出分身。分身化为半透明的犀牛幻影，沿抛物线飞向前方，落地时对周围敌人造成范围伤害。",
            "rhino.tajriba.combo.core" => "K+L 瞬发，打出四拍体术。低扫腿起手，挑膝带起目标，腾身回旋踢追击，最后双蹄下劈砸地收招。",
            "rhino.tajriba.combo.a" => "犀流·一式：之后每点一下 K 打一轮推山——直拳、手刀、两段收拳，一轮往前压一步。共 6 轮。",
            "rhino.tajriba.combo.b" => "犀流·二式：之后每点一下 K 打一轮掀天——勾拳、上冲拳把敌人挑起，再跃起下劈，砸地震到身边一小圈。共 3 轮。",
            "rhino.tajriba.combo.ult" => "犀流·终式：之后每点一下 K 打一段，按顺序：蓄力挥出大弧扫开一片；冲进去连打 8 下；一拳打出贴地推进的冲击，一群犀牛幻影奔过去。",
            _ => ""
        };

        static int StageBit(int route, int stage) => stage == 3 ? 21 + route : 9 + route * 2 + stage - 1;
        internal static bool Learned(int choice, int route, int stage)
        {
            if (choice < 0) return false;
            if (stage == 0) return true;
            if ((choice & Modern) == 0) return stage == 3 || MiddleFor(choice, route) == stage;
            return (choice & (1 << StageBit(route, stage))) != 0;
        }

        internal static int Learn(int choice, int route, int stage) =>
            stage == 0 ? choice : choice | 1 << StageBit(route, stage);

        internal static int FromLegacy(int choice)
        {
            if ((choice & Modern) != 0) return choice;
            int updated = choice | Modern | SharedGreen;
            for (int group = 0; group < 3; group++)
            {
                int route = RouteFor(choice, group);
                updated = Learn(Learn(updated, route, MiddleFor(choice, route)), route, 3);
            }
            // V1 kept the selected B bit for a route even after switching away from it.
            for (int route = 0; route < 6; route++)
                if (MiddleFor(choice, route) == 2) updated = Learn(updated, route, 2);
            return updated;
        }

        /// In play (SkillLoadout): every route's core, plus the open route's middle A, B and ultimate once learned.
        internal static bool Includes(int choice, string hero, int route, int stage) =>
            choice >= 0 && SkillLoadout.Playable(hero, route, stage) && Learned(choice, route, stage);

        /// One row for keys 1-9: the six cores in trunk order, then the open route's middle A, middle B and ultimate.
        /// Stages not learned yet stay empty.
        internal static void Fill<T>(T[] slots, int choice, string hero, Func<int,int,T> resolve)
        {
            Array.Clear(slots, 0, slots.Length);
            int open = SkillLoadout.OpenRoute(hero);
            for (int slot = 0; slot < SkillLoadout.Count && slot < slots.Length; slot++)
            {
                int route = SkillLoadout.Route(slot, open), stage = SkillLoadout.Stage(slot);
                if (route >= 0 && Includes(choice, hero, route, stage)) slots[slot] = resolve(route, stage);
            }
        }
    }
}
