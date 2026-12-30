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
            "rhino.fumbo.ride.core" => "空格+L 规避：跳到高点按 L，老爷车落在身下，牛犀犀站进车里。按住 L 一直无敌，松开结束，车照旧开。车自己慢慢往前开，5 秒后散架爆炸。车上只能转身和按 J 远攻，按 F 下车；队友也能按 F 上车，一次一人。手柄用 LT。",
            "rhino.fumbo.ride.a" => "扑翼机召出后停在地上。按 F 站进驾驶坑，按住空格腾空，再按住一次落地；空中前后左右都能飞，机身不掉头。一口气最多飞 10 秒，落地歇 3 秒再飞。按 J 照常攻击。",
            "rhino.fumbo.ride.b" => "酸液飞弹车落在身后，按 F 站进驾驶室，再按 F 下车。车身不掉头，前后左右都能开，撞人也疼。按 J 朝面朝的那边打酸液弹：四管四发，打一发空一管，约 1.2 秒回一管；酸落地溅开，留一小滩继续烧。30 秒后散架爆炸。",
            "rhino.fumbo.ride.ult" => "召来一块浮在火箭喷口上的铁平板。跳上去或按 F 上去，在上面照常走、跳、打；站到两头按 F 开车，没人开它自己来回走。机枪和五只狐獴长矛手自动打最近的敌人，联机每多一个队友少一只。下车后再按此招，公交朝面前直开出去，撞上敌人或开到头就爆炸。",
            "rhino.fumbo.summon.core" => "被动：击杀小怪时有概率在倒下处掉下一只电子寄居蟹，壳是半截警车。它爬到最近的敌人跟前用钳子夹，钳口带电弧。最多 3 只，离开房间时散去。",
            "rhino.fumbo.summon.a" => "没有敌人时，蛙腿发动机在你身边乱晃。看见敌人就蹲下蓄力 1.2 秒，五根灯管一根一根亮，亮满一跳跳过去，落地炸开，圈里的敌人都被击倒。15 秒到了原地炸。",
            "rhino.fumbo.summon.b" => "放下一台发酵炮，站在原地朝最近的敌人轰酒糟，打中的人 2.5 秒走不快。15 秒后离开。",
            "rhino.fumbo.summon.ult" => "召来撞角披毛犀：走到敌人那一排，低头刨地，沿这一排直冲过去，撞到的都被击倒。约 2.5 秒冲一次，15 秒后离开。",
            "rhino.ustadi.rapid.core" => "J+L 居合：闪身反手一棒，快速打出一小撮铁花，同时往后小跳一步（比 L 后跳小）。伤害全来自铁花。",
            "rhino.ustadi.rapid.a" => "单手抡起燃烧的铁花链，得 12 发：每点一下 J 链子在身侧猛抡一圈，铁花甩向左右和头顶，落满身边一圈。能边走边抡、能跳，打完或 15 秒到时才开始冷却。",
            "rhino.ustadi.rapid.b" => "站定快打，得 20 发：每点一下 J 掏球一棒，一束铁花朝正前方喷出，比普攻窄、射得远。可慢走、转身，打完或 15 秒到时才开始冷却。",
            "rhino.ustadi.rapid.ult" => "端起加特林，得 40 发，连点 J 一直转着打：每发抛出一把铁花，落下散开，能越过前排砸后排，落地留火星片刻。第 40 发落地时地上火星一起炸开，打完或 15 秒到时才开始冷却。",
            "rhino.ustadi.charge.core" => "被动生效。远程普攻是球棒打铁花。按住 J 从包里掏出 1 到 3 个球，松手连击打出，每粒铁花落地炸开一小片范围伤害。",
            "rhino.ustadi.charge.a" => "把磁暴陷阱砸在脚下，展开一圈电场（半径约 3 格）；0.5 秒后连放 3 次电，圈里的敌人每次都挨打并挂感电。",
            "rhino.ustadi.charge.b" => "把岩浆反射仪插在面前，沿面向在地上喷出一条岩浆（长约 7 格），烧 3 秒，线上的敌人一直挨烫并挂灼烧。",
            "rhino.ustadi.charge.ult" => "原地抡一圈，卷起一圈飞转的铁花围着自己转 6 秒，跟着走；把附近的敌人往里拉、一直打，结束时铁花炸开把圈里的人甩飞。",
            "rhino.tajriba.technique.core" => "长按 K 接招：压低身子，犀角对准前方。没挨打松手，往前冲一小段，撞开路上的敌人，最前面那只被角尖挑起；硬扛攒劲后松手，冲得更远、撞得更重；精准接招，角尖挑开对方，顺势冲出把人顶飞。",
            "rhino.tajriba.technique.a" => "缩成一团蓄一下劲，随即霸体朝正前方滚出一大段，碾过路上的敌人；滚到头弹起砸地，震倒身边一圈。",
            "rhino.tajriba.technique.b" => "进入突进姿态，连点 K 三次：每次沿方向键冲出一大段，打穿路上所有敌人，第三段把人顶飞。",
            "rhino.tajriba.technique.ult" => "低头蓄力，甩出一头半透明的犀牛幻影，沿抛物线飞向正前方，落地重重一砸，把周围一大片敌人全部击倒。",
            "rhino.tajriba.combo.core" => "K+L 瞬发，打出四拍体术。低扫腿起手，挑膝带起目标，腾身回旋踢追击，最后双蹄下劈砸地收招。",
            "rhino.tajriba.combo.a" => "犀流·一式：之后每点一下 K 打一段推山——冲拳、转身肘、沉肩撞、低身扫拳、上勾、双掌推出，一段往前压一步。共 6 段，空挥也算一段，限时内打完。",
            "rhino.tajriba.combo.b" => "犀流·二式：之后每点一下 K 打一段掀天——勾拳挑起敌人，低头用角往上掀，再跃起双拳砸地，震到身边一小圈。共 3 段，空挥也算一段，限时内打完。",
            "rhino.tajriba.combo.ult" => "犀流·终式：之后每点一下 K 打一段，共 3 段，按顺序：蓄力挥出大弧扫开一片；冲进去一阵连打；一拳砸地，一群犀牛幻影顺着地面奔过去，撞倒路上的敌人。限时内打完。",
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

        /// One row: the six cores in trunk order, then the open route's middle A, middle B and ultimate on keys 1-3.
        /// Stages not learned yet stay empty.
        internal static void Fill<T>(T[] slots, int choice, string hero, Func<int,int,T> resolve)
        {
            Array.Clear(slots, 0, slots.Length);
            int open = SkillLoadout.OpenRoute(hero);
            for (int slot = 0; slot < SkillLoadout.Count && slot < slots.Length; slot++)
            {
                int route = SkillLoadout.Route(slot, open), stage = SkillLoadout.Stage(slot);
                if (route >= 0 && stage >= 0 && Includes(choice, hero, route, stage)) slots[slot] = resolve(route, stage);
            }
        }
    }
}
