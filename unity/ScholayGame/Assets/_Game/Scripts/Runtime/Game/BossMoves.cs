using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The building blocks a boss fight is made of. Every boss is a list of these with its own numbers (BossCatalog).
    public enum BossMoveKind
    {
        Bite,        // short lunge at whoever stands right in front
        Charge,      // red lane warning, then a run down its depth line
        Slam,        // circle warning around itself, then a ground hit
        Summon,      // calls two of the chapter's grunts
        Leap,        // circle warning where the player stands, jumps there and lands on it
        Barrage,     // several delayed circles on and around the player
        Lanes,       // whole depth lanes light up; one lane stays safe
        Beam,        // a long lane in front of it burns for a moment; enraged it sweeps the neighbouring lanes
        Spin,        // spins after the player for a while, hitting everything it touches
        Shockwave,   // a very wide ring: get out of it or jump over it
        // the prince's own (Enemy.Prince.cs)
        Mark,        // points a hero out: a ring stays at its feet and the charges follow its line
        Stabs,       // several quick thrusts straight ahead
        Lash,        // a light sweeps along its line over the floor: jump it
        Detention,   // draws rings around the heroes; the floor inside one burns as it closes
        Rise,        // gets up from its knees with an upward cut
        // 咒之蛹's own (Enemy.Pupa.cs)
        Ribbon,      // shuts a depth line with a ribbon across the room
        Rain,        // circles on the lines that are still open
        Gaze,        // its look sweeps along a line and slows
        Net,         // up over the room: the floor goes off cell by cell
        Burst,       // breaks out of its shell and swings a ribbon round
        // 虫之蛹's own (Enemy.BugPupa.cs)
        Acid,        // globs in an arc, each onto its circle
        Hatch,       // a sac opens and grubs drop out
        Guard,       // its shell to the hero: blows from the front are halved
        Roll,        // over the hero along its line
        Climb,       // up the wall at the end of the room, acid down one line
        Swarm,       // shut in its shell, grubs from both sides
        Own,         // the boss's own BossKit does it, by its id (Enemy.BossKit.cs)
    }

    public class BossMove
    {
        public BossMoveKind kind;
        public string id;                   // for BossMoveKind.Own: which of its kit's moves
        public string name;                 // shown on the HUD when the move starts
        public string clip;                 // "attack-roar" ...; null = the plain attack clip
        public float windup = 0.8f, cooldown = 6f, first = 2f;
        public float minDx, maxDx = 99f, maxDd = 99f;   // when the brain may pick it (distance to the target)
        public int bonus;                   // damage on top of the boss's attack damage
        public float radius = 2.4f, depthHalf = 0.75f;
        public int count = 1, enragedCount = -1;        // circles / lanes / spin seconds x10 ...
        public int repeat, enragedRepeat = -1;          // extra charges / leaps chained on
        public bool enragedOnly, heavy = true;
        public bool scripted;               // never picked: the fight itself brings it on (a health line)

        public int Count(bool enraged) => enraged && enragedCount >= 0 ? enragedCount : count;
        public int Repeat(bool enraged) => enraged && enragedRepeat >= 0 ? enragedRepeat : repeat;
    }

    public class BossDef
    {
        public string prefix;
        public BossMove[] moves;            // in priority order: the first one that is ready and in range is used
        public bool yields;                 // beaten, it gives up and stays on the floor (its "-yield" clip) instead of dying
        public bool stationary;             // never walks: it only turns to face the target (no charges or leaps in its list)
        /// The clip prefix it fights in until it enrages (讲解员机甲: "concierge-calm", the smiling face). At the enrage line it
        /// plays its "<prefix>-transform" clip, taking no damage meanwhile, and fights on in its own clips (Enemy.BeginTransform).
        /// Which PixelLab take that clip is: game-assets/concierge-transform-pixellab/takes.json, nothing in the code.
        public string firstLook;
    }

    public static class BossCatalog
    {
        static BossMove M(BossMoveKind k, string name, string clip = null) => new BossMove { kind = k, name = name, clip = clip };

        /// A move of the boss's own BossKit.
        static BossMove Own(string id, string name, string clip, float windup, float cd = 6f, float first = 3f, float minDx = 0f, float maxDx = 99f, float maxDd = 99f,
                            int bonus = 4, float radius = 1.3f, float half = .55f, bool scripted = false, bool heavy = true) => new BossMove
            { kind = BossMoveKind.Own, id = id, name = name, clip = clip, windup = windup, cooldown = cd, first = first, minDx = minDx, maxDx = maxDx, maxDd = maxDd,
              bonus = bonus, radius = radius, depthHalf = half, scripted = scripted, heavy = heavy };
        static BossMove Bite(string name = "扑咬") => new BossMove
            { kind = BossMoveKind.Bite, name = name, windup = 0.45f, cooldown = 0f, first = 0f, maxDx = 1.9f, maxDd = 0.3f, heavy = false };
        static BossMove Charge(string name, string clip = null, float cd = 5f, float first = 1.2f, int repeat = 0, int enragedRepeat = -1) => new BossMove
            { kind = BossMoveKind.Charge, name = name, clip = clip, windup = 0.8f, cooldown = cd, first = first, minDx = 2.6f, maxDx = 11f, maxDd = 0.35f,
              bonus = 8, repeat = repeat, enragedRepeat = enragedRepeat };
        static BossMove Slam(string name, string clip = null, float cd = 6f, float first = 4f, float radius = 2.4f) => new BossMove
            { kind = BossMoveKind.Slam, name = name, clip = clip, windup = 0.9f, cooldown = cd, first = first, maxDx = radius, maxDd = 0.75f, bonus = 6, radius = radius };
        static BossMove Summon(string name, float cd = 14f, float first = 9f) => new BossMove
            { kind = BossMoveKind.Summon, name = name, windup = 0.7f, cooldown = cd, first = first };
        static BossMove Leap(string name, string clip = null, float cd = 7f, float first = 3f, int repeat = 0, int enragedRepeat = -1) => new BossMove
            { kind = BossMoveKind.Leap, name = name, clip = clip, windup = 0.7f, cooldown = cd, first = first, minDx = 2.2f, maxDx = 12f, bonus = 8,
              radius = 2.0f, depthHalf = 0.7f, repeat = repeat, enragedRepeat = enragedRepeat };
        static BossMove Barrage(string name, string clip, int count, int enragedCount, float cd = 7f, float first = 2.5f) => new BossMove
            { kind = BossMoveKind.Barrage, name = name, clip = clip, windup = 0.85f, cooldown = cd, first = first, minDx = 1.5f, bonus = 4,
              radius = 1.25f, depthHalf = 0.5f, count = count, enragedCount = enragedCount };
        static BossMove Lanes(string name, string clip, float cd = 8f, float first = 5f, int count = 2) => new BossMove
            { kind = BossMoveKind.Lanes, name = name, clip = clip, windup = 1.0f, cooldown = cd, first = first, bonus = 6, count = count };
        static BossMove Beam(string name, string clip, float cd = 7f, float first = 2f, int enragedCount = 3) => new BossMove
            { kind = BossMoveKind.Beam, name = name, clip = clip, windup = 0.9f, cooldown = cd, first = first, minDx = 1.5f, maxDd = 0.6f, bonus = 6,
              count = 1, enragedCount = enragedCount };
        static BossMove Spin(string name, string clip, float cd = 9f, float first = 3f, int tenths = 22, int enragedTenths = 30) => new BossMove
            { kind = BossMoveKind.Spin, name = name, clip = clip, windup = 0.7f, cooldown = cd, first = first, maxDx = 7f, bonus = 0,
              radius = 1.7f, depthHalf = 0.6f, count = tenths, enragedCount = enragedTenths, heavy = false };
        static BossMove Shockwave(string name, string clip = null, float cd = 10f, float first = 6f, bool enragedOnly = false) => new BossMove
            { kind = BossMoveKind.Shockwave, name = name, clip = clip, windup = 1.1f, cooldown = cd, first = first, maxDx = 5f, bonus = 10,
              radius = 4.2f, depthHalf = 1.6f, enragedOnly = enragedOnly };

        /// The first boss the game had (bite, charge, slam, summon): still used by the legacy room and as the fallback.
        public static readonly BossDef Legacy = new BossDef
        {
            prefix = "",
            moves = new[] { Summon("召唤"), Slam("震地"), Charge("冲撞"), Bite() },
        };

        static readonly BossDef[] All =
        {
            // ---- 第 1 章 斯科拉（物理）
            new BossDef { prefix = "prince",
                moves = new[] { new BossMove { kind = BossMoveKind.Mark, name = "点名", clip = "call", windup = 0.62f, cooldown = 9f, first = 1f },
                                new BossMove { kind = BossMoveKind.Charge, name = "扑冲", clip = "pounce", windup = 0.8f, cooldown = 5f, first = 1.2f, maxDx = 11f, maxDd = 0.35f, bonus = 8 },
                                new BossMove { kind = BossMoveKind.Stabs, name = "教鞭连刺", clip = "thrust", windup = 0.65f, cooldown = 4f, first = 2f, maxDx = 2.4f, maxDd = 0.5f, count = 3, heavy = false },
                                new BossMove { kind = BossMoveKind.Lash, name = "贴地一鞭", clip = "lash", windup = 0.73f, cooldown = 6f, first = 4f, minDx = 1.5f, maxDx = 11f, maxDd = 0.5f, bonus = 8 },
                                new BossMove { kind = BossMoveKind.Detention, name = "罚站", windup = 1.1f, bonus = 8, scripted = true },
                                new BossMove { kind = BossMoveKind.Rise, name = "起身上挑", clip = "rise", windup = 0.645f, bonus = 10, scripted = true } } },
            new BossDef { prefix = "cursepupa",
                moves = new[] { new BossMove { kind = BossMoveKind.Ribbon, name = "飘带封线", windup = 1f, cooldown = 9f, first = 1f, heavy = false },
                                new BossMove { kind = BossMoveKind.Rain, name = "公式落雨", windup = 1f, cooldown = 7f, first = 4f, bonus = 4, radius = 1.25f, depthHalf = .5f, count = 5, enragedCount = 8, heavy = false },
                                new BossMove { kind = BossMoveKind.Gaze, name = "眼睛凝视", clip = "gaze", windup = .95f, cooldown = 8f, first = 5f, minDx = 1f, maxDx = 12f, heavy = false },
                                Spin("旋咒", "attack-spin", first: 6f),
                                new BossMove { kind = BossMoveKind.Net, name = "天罗地网", windup = 1.2f, bonus = 4, scripted = true },
                                new BossMove { kind = BossMoveKind.Burst, name = "破壳", clip = "burst", windup = .45f, bonus = 8, scripted = true } } },
            new BossDef { prefix = "bugpupa",
                moves = new[] { new BossMove { kind = BossMoveKind.Acid, name = "酸液", clip = "attack-spit", windup = .8f, cooldown = 5f, first = 1.5f, minDx = 1.5f, bonus = 4, radius = 1.2f, depthHalf = .5f, heavy = false },
                                new BossMove { kind = BossMoveKind.Hatch, name = "孵化", clip = "guard", windup = 1.3f, cooldown = 12f, first = 5f, heavy = false },
                                new BossMove { kind = BossMoveKind.Guard, name = "背对挡板", clip = "guard", windup = .6f, cooldown = 8f, first = 4f, maxDx = 5.5f, heavy = false },
                                new BossMove { kind = BossMoveKind.Roll, name = "翻滚", clip = "roll", windup = .75f, cooldown = 5f, first = 3f, maxDx = 9f, maxDd = 2f, bonus = 8 },
                                new BossMove { kind = BossMoveKind.Climb, name = "爬墙酸雨", clip = "climb", windup = 1f, cooldown = 13f, first = 8f, bonus = 6, radius = 1.3f, depthHalf = .6f, heavy = false },
                                new BossMove { kind = BossMoveKind.Swarm, name = "虫潮", clip = "guard", windup = .6f, scripted = true } } },
            // ---- 第 2 章 卢德萨（化学）
            new BossDef { prefix = "difa",
                moves = new[] {   // the die picks: Enemy.Difa.cs
                                Own("throw", "掷骰", "attack-dice", windup: .5f, cd: .5f, first: 1.2f),
                                Own("cane", "手杖", null, windup: .7f, scripted: true, heavy: false),
                                new BossMove { kind = BossMoveKind.Slam, id = "slam", name = "拍桌", windup = .7f, bonus = 6, radius = 2.4f, scripted = true },
                                Own("chips", "筹码弹幕", "sweepall", windup: .75f, bonus: 4, radius: 1.25f, half: .55f, scripted: true, heavy: false),
                                Own("collect", "追债", "collect", windup: .85f, bonus: 8, scripted: true),
                                Own("sweep", "通杀", "sweepall", windup: .9f, bonus: 8, radius: 2.45f, half: 1.6f, scripted: true),
                                Own("cheat", "出老千", "cheat", windup: .95f, bonus: 6, scripted: true),
                                Own("wheel", "轮盘", "sweepall", windup: .9f, bonus: 6, scripted: true) } },
            new BossDef { prefix = "baizhou",
                moves = new[] {   // Enemy.Baizhou.cs
                                Own("soup", "掀汤", "flippot", windup: .85f, cd: 8f, first: .8f, bonus: 0, heavy: false),
                                Own("charge", "牦牛冲撞", "gallop", windup: 1f, cd: 4.5f, first: 3f, minDx: 1.5f, maxDx: 13f, bonus: 8),
                                Own("stomp", "踏地", "stomp", windup: .85f, cd: 6f, first: 4f, maxDx: 3.6f, maxDd: 1.2f, bonus: 6, radius: 3.1f, half: 1.1f),
                                Own("drink", "喝汤", "drink", windup: .3f, cd: 24f, first: 14f, bonus: 0),
                                Own("rampage", "横冲直撞", "gallop", windup: 1.3f, bonus: 8, scripted: true),
                                Own("free", "挣脱", "free", windup: .5f, bonus: 6, scripted: true) } },
            // ---- 第 3 章 拉科拉（生物）
            new BossDef { prefix = "eelbattery",
                moves = new[] {   // Enemy.EelBattery.cs
                                Own("discharge", "放电", "weak", windup: .85f, cd: 4.5f, first: 1.5f, bonus: 6),
                                Slam("电极砸地", "attack-slam", cd: 6f, first: 3f, radius: 2.6f),
                                Own("balls", "漏电弹", "idle", windup: .9f, cd: 6f, first: 4f, bonus: 2, radius: 1.05f, half: .5f, heavy: false),
                                Own("peek", "鳗鱼探头", "peek", windup: .8f, cd: 5f, first: 3f, maxDx: 6f, bonus: 8),
                                Own("overload", "过载", "weak", windup: 1.2f, bonus: 4, scripted: true, heavy: false) } },
            // ---- 第 4 章 卡尔肯（认知）
            // 笑脸讲解员到了狂暴线撕下笑脸，换成獠牙版（主创 12-17：两个阶段）
            new BossDef { prefix = "concierge", firstLook = "concierge-calm",
                moves = new[] {   // Enemy.Concierge.cs
                                Own("project", "投影分身", "attack-beam", windup: 1f, cd: 12f, first: .4f, bonus: 0, heavy: false),
                                Own("beam", "讲解光束", "attack-beam", windup: 1.05f, cd: 5f, first: 2f, bonus: 4, heavy: false),
                                Own("dash", "导览冲刺", "dash", windup: .8f, cd: 6f, first: 5f, bonus: 6),
                                Own("grab", "长臂擒拿", "grab", windup: .72f, cd: 7f, first: 1f, maxDx: 5f, bonus: 12),
                                Own("panorama", "全景导览", "attack-beam", windup: 1f, bonus: 4, scripted: true, heavy: false) } },
            // ---- 第 5 章 库里恩（政治）
            new BossDef { prefix = "speaker", yields = true,
                moves = new[] {   // Enemy.Speaker.cs
                                Own("gavel", "敲槌立规", "gavel", windup: .95f, cd: 11f, first: .8f, bonus: 0),
                                Own("tail", "甩尾", "attack-tail", windup: .9f, cd: 5f, first: 2f, maxDx: 3.4f, maxDd: 1f, bonus: 6, radius: 3f, half: .9f),
                                Own("roll", "死亡翻滚", "biteroll", windup: .75f, cd: 6f, first: 4f, maxDx: 5f, maxDd: .8f, bonus: 10),
                                Own("gavels", "议事槌", null, windup: .85f, cd: 7f, first: 5f, bonus: 4, radius: 1.25f, half: .5f),
                                Own("recess", "休会", "recess", windup: .15f, bonus: 0, scripted: true),
                                Own("impeach", "弹劾", "gavel", windup: 1f, bonus: 4, scripted: true) } },
            // ---- 第 6 章 特莫拉（神学）
            // 誓约圣像：大主教隔空驱动的石像，不走动，手臂够得远（石掌、石臂横扫的范围按体型放大）
            new BossDef { prefix = "oathidol", stationary = true,
                moves = new[] {   // Enemy.OathIdol.cs
                                Own("light", "圣光分线", "oxraise", windup: 1.15f, cd: 5f, first: 1.2f, bonus: 4),
                                Own("shield", "圣盾", "oxraise", windup: .7f, cd: 11f, first: 5f, bonus: 0),
                                Own("arm", "石臂横扫", "wolfarm", windup: .95f, cd: 3.4f, first: 1f, bonus: 6),
                                Own("howl", "狼嚎召集", "wolfhowl", windup: .7f, cd: 10f, first: 2f, bonus: 0),
                                Own("change", "换头", "oxwake", windup: .4f, bonus: 0, scripted: true),
                                Own("collapse", "崩塌", "clap", windup: 1f, bonus: 4, scripted: true),
                                Own("clap", "双臂合砸", "clap", windup: 1.15f, bonus: 10, scripted: true) } },
            // ---- 周目终战
            new BossDef { prefix = "liger",
                moves = new[] {   // Enemy.Liger.cs
                                Own("prowl", "绕行侧扑", "backoff", windup: .7f, cd: 9f, first: 1.4f, bonus: 8),
                                Own("pounce", "扑杀", "attack-pounce", windup: .72f, cd: 5f, first: 4f, bonus: 8),
                                Own("bite", "撕咬", "swipe", windup: .55f, cd: 4f, first: .6f, maxDx: 4.2f, maxDd: 1f, bonus: 4),
                                Own("roar", "咆哮", "roar", windup: .85f, cd: 13f, first: 8f, bonus: 0),
                                Own("hunt", "围猎", "roar", windup: 1.1f, bonus: 4, scripted: true) } },
            new BossDef { prefix = "apeknight",
                moves = new[] {   // Enemy.ApeKnight.cs
                                Own("charge", "骑枪冲锋", "ride", windup: .45f, cd: 18f, first: 1.2f, minDx: 3f, bonus: 8),   // counted from its start: out, three runs and back with the sabre take some 13 s
                                Own("cut", "马上侧砍", "cut", windup: .5f, cd: 2.6f, first: .8f, maxDx: 5f, bonus: 5, heavy: false),
                                Own("stomp", "马踩地", "rein", windup: .8f, cd: 4.5f, first: 2.5f, maxDx: 5.6f, maxDd: 1.3f, bonus: 6, radius: 2.5f, half: .95f),
                                Own("horn", "冲锋号", "draw", windup: 1.25f, bonus: 6, scripted: true),
                                Own("swap", "换回军刀", "ride", windup: .3f, scripted: true),
                                Own("guard", "架势", "guard", windup: .3f, cd: 5.5f, first: .4f, minDx: 1.4f, maxDx: 6.5f, bonus: 0, heavy: false),
                                Own("counter", "反击斩", "attack", windup: .55f, cd: 3f, first: 1.6f, minDx: 1.4f, maxDx: 5.2f, maxDd: .6f, bonus: 6),
                                Own("leap", "跃斩", "leap", windup: .62f, cd: 5f, first: 2.4f, minDx: 2.2f, maxDx: 9.5f, bonus: 8, radius: 1.7f, half: .75f),
                                Own("spin", "回旋斩", "spin", windup: .6f, cd: 6f, first: 3f, maxDx: 3.6f, maxDd: 1.2f, bonus: 7, radius: 2.7f, half: 1f) } },
            new BossDef { prefix = "mandrill",
                moves = new[] {   // Enemy.Mandrill.cs
                                Own("climb", "爬缆", "climb", windup: .8f, cd: 15f, first: 3f, bonus: 8),
                                Own("fists", "重拳连击", "attack", windup: .85f, cd: 3.5f, first: .6f, maxDd: 1f, bonus: 6),
                                Own("leap", "腾跃", "attack-leap", windup: .75f, cd: 5f, first: 2f, bonus: 8),
                                Own("chest", "捶胸", "chest", windup: 1.25f, cd: 11f, first: 7f, maxDx: 5f, bonus: 8),
                                Own("call", "呼群", "call", windup: 1f, cd: 14f, first: 8f, bonus: 0),
                                Own("peak", "调度高峰", "climb", windup: 1f, bonus: 6, scripted: true),
                                Own("rip", "扯断背缆", "rip", windup: 1f, bonus: 0, scripted: true) } },
            new BossDef { prefix = "tapirmech",
                moves = new[] {   // Enemy.TapirMech.cs
                                Own("record", "录梦", "record", windup: .9f, cd: 7f, first: 1.5f, bonus: 0),
                                Own("wave", "催眠波", "attack-dream", windup: 1f, cd: 5f, first: 3f, bonus: 6),
                                Own("claw", "机械爪", "attack", windup: .95f, cd: 4f, first: 1f, maxDx: 13f, maxDd: 9f, bonus: 6),
                                Own("play", "回放", "release", windup: .85f, bonus: 4, scripted: true),
                                Own("nightmare", "噩梦", "attack-dream", windup: 1.1f, bonus: 2, scripted: true),
                                Own("wake", "梦话", "wake", windup: .4f, bonus: 4, scripted: true) } },
        };

        /// The element a boss's effects take on: its arrival aura, enrage and summon swirls, hazard blasts, shockwave tint.
        public static string Theme(string prefix) => prefix switch
        {
            "cursepupa" or "speaker" or "tapirmech" => "dark",
            "bugpupa" => "poison",
            "difa" or "mandrill" => "fire",
            "baizhou" or "oathidol" => "light",
            "eelbattery" => "thunder",
            "concierge" => "wind",
            _ => "rock"   // the prince, the liger, the ape knight and the legacy boss: plain force
        };

        public static Color ThemeColour(string theme) => theme switch
        {
            "dark" => new Color(.8f, .5f, 1f), "poison" => new Color(.62f, 1f, .45f), "fire" => new Color(1f, .62f, .35f),
            "light" => new Color(1f, .95f, .7f), "thunder" => new Color(.6f, .85f, 1f), "wind" => new Color(.6f, 1f, .9f),
            _ => new Color(1f, .85f, .6f)
        };

        /// The library clip a hazard of this theme goes off in.
        public static string Blast(string theme) => theme switch
        {
            "fire" => "status-burn-burst", "thunder" => "charge-impact", "rock" => "hazard-blast", _ => "blast-" + theme
        };

        /// Whole lines lighting up, 电鳗电池's old 放电: the marks' own checks still use it (BossAutopilot.Indicators, LanPlaytest).
        internal static readonly BossMove TwoLanes = Lanes("放电", null, cd: 7f, first: 2f);

        public static BossDef For(string prefix)
        {
            foreach (var d in All) if (d.prefix == prefix) return d;
            return Legacy;
        }

        public static IEnumerable<BossDef> Defs => All;
    }

    /// A floor warning and its damage share a footprint and clock. Each target can be struck once per wave.
    [DefaultExecutionOrder(30)]
    public class Hazard : MonoBehaviour
    {
        public static readonly List<Hazard> All = new List<Hazard>();
        public static int Fired { get; private set; }

        Enemy owner;
        SpriteRenderer sr;
        AttackFootprint area;
        float elapsed, windup, linger, direction;
        int damage, createdFrame;
        bool heavy, fired, followOwner, unseen;
        Color tint;
        readonly HashSet<PlayerController> heroes = new();
        readonly HashSet<Summon> summons = new();

        public bool Pending => !fired && sr && sr.enabled;
        public Enemy Owner => owner;
        /// Let go of by its owner (a 显色巡检球's glob in the air, Enemy.Spit.cs): it goes off whatever happens to the owner
        /// from now on (hit, frozen or killed; CancelAttack leaves it). Only the owner's leaving the room takes it away.
        internal bool Launched;
        /// The clip a circle goes off in (null: its owner's theme's blast), how far above the floor it is centred (in
        /// circle radii; 0 for a clip standing on the floor) and the sound it makes.
        internal string Blast;
        /// A splash of liquid (a spat glob): 白大褂 halves what it does to the hero who wears it.
        internal bool Liquid;
        internal float BlastLift = .35f;
        internal GameAudio.Cue LandCue = GameAudio.Cue.BossLand;
        public float X => area.X;
        public float Depth => area.Depth;
        /// The area it warns of, how long until it goes off (0 once it has and still burns: a beam's or lane's linger) and
        /// how long its warning has shown. False before the warning shows and after it is spent. The campaign statistics
        /// bot (CampaignBot) steps out of it.
        internal bool Warns(out AttackFootprint warned, out float inSeconds, out float shownFor)
        {
            warned = area;
            inSeconds = Mathf.Max(0f, windup - elapsed);
            shownFor = Mathf.Max(0f, elapsed);
            return sr && sr.enabled && enabled && (!fired || elapsed < windup + linger);
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { All.Clear(); Fired = 0; }

        public static Hazard Circle(Enemy owner, float x, float depth, float radius, float depthHalf, float delay, int damage, bool heavy, Color color,
                                    bool followOwner = false, float startAfter = 0f)
            => Spawn(owner, new AttackFootprint(x, depth, radius, depthHalf, SpriteFactory.Kind.ThreatEllipse), delay, damage, heavy, color, 0f, startAfter, followOwner);

        public static Hazard Line(Enemy owner, float x, float depth, float halfW, float depthHalf, float delay, int damage, bool heavy, Color color,
                                  float linger = 0f, float startAfter = 0f, float direction = 0f)
            => Spawn(owner, new AttackFootprint(x, depth, halfW, depthHalf,
                direction != 0f ? SpriteFactory.Kind.ThreatArrow : owner.clipPrefix == "eelbattery" ? SpriteFactory.Kind.ThreatCurrent : SpriteFactory.Kind.ThreatBox,
                direction != 0f ? direction : 1f), delay, damage, heavy, color, linger, startAfter, false);

        /// An area of its own shape (王子's ring).
        internal static Hazard On(Enemy owner, AttackFootprint area, float delay, int damage, Color color, float linger, bool heavy = false, float startAfter = 0f)
            => Spawn(owner, area, delay, damage, heavy, color, linger, startAfter, false);

        static Hazard Spawn(Enemy owner, AttackFootprint area, float delay, int damage, bool heavy, Color color, float linger, float startAfter, bool follow)
        {
            var sr = WorldUtil.Rect(owner.transform.parent, "Hazard", Vector3.zero, Vector2.one, color, 0);
            var h = sr.gameObject.AddComponent<Hazard>();
            h.owner = owner; h.sr = sr; h.area = area; h.damage = damage; h.heavy = heavy; h.tint = color;
            h.direction = area.Elliptical ? 0f : owner.Facing;
            h.elapsed = -startAfter; h.windup = Mathf.Max(.05f, delay); h.linger = linger; h.followOwner = follow;
            h.createdFrame = Time.frameCount;
            sr.forceRenderingOff = !owner.isBoss;   // 起手 (Enemy.Windup.cs): a grunt's or elite's circle stays, only undrawn
            if (startAfter > 0f) sr.enabled = false;
            else area.Draw(sr, color, 0f);
            LanVisual.Track(sr);
            return h;
        }

        /// Its owner keeps its clock (王子's ring closes when he has drawn it): it goes off this long from now.
        internal void GoOffIn(float seconds) { if (!fired) windup = elapsed + Time.deltaTime + seconds; }

        /// Its clock has run out. It waits for whoever it is meant for a while (议长's gavel over a hero who jumped).
        internal bool WentOff => fired;
        internal void MoveTo(float x, float depth) { if (!fired) area = area.At(x, depth); }

        /// Nothing of its own is drawn and it does not shake the room: something else shows it (the prince's gold).
        internal Hazard Unseen() { unseen = true; if (sr) sr.forceRenderingOff = true; return this; }

        /// Only a warning: who dodges reads it, its owner does the hitting itself (讲解员's beam, which moves).
        internal bool Quiet;
        /// An arm swept out before its owner, not something that comes down: the cell door stops it (Enemy.FistMeetsDoor).
        internal bool Fist;

        internal void Cancel()
        {
            if (!enabled) return;
            if (sr) { LanWorld.EndAttackWarning(sr); sr.enabled = false; }
            enabled = false;
            Destroy(gameObject);
        }

        void Update()
        {
            if (!owner || (!Launched && (!owner.Living || owner.Held))) { Cancel(); return; }
            if ((owner.Frozen && !Launched) || Time.deltaTime <= 0f || Time.frameCount == createdFrame) return;
            elapsed += Time.deltaTime;
            if (elapsed < 0f) return;
            if (!fired && followOwner) area = new AttackFootprint(owner.X, owner.Depth, area.HalfWidth, area.HalfDepth, SpriteFactory.Kind.ThreatEllipse);
            if (elapsed < windup) { area.Draw(sr, tint, elapsed / windup); return; }
            if (fired && elapsed >= windup + linger) { Cancel(); return; }
            if (!fired)
            {
                fired = true; Fired++;
                area.Draw(sr, tint, 1f, true);
                if (area.Elliptical)
                {
                    var ground = sr.transform.position;
                    int order = DepthBody.Order(area.Depth) + 6;
                    FxClip.Play(Blast ?? BossCatalog.Blast(BossCatalog.Theme(owner.clipPrefix)), ground + Vector3.up * (area.HalfWidth * BlastLift), order,
                        width: area.HalfWidth * 2f, seconds: .8f, fade: .15f, share: true);
                    GameAudio.Action(LandCue, area.X);
                }
                if (!unseen) GameFeel.Shake(heavy ? .16f : .08f, .12f);
                if (!unseen && heavy && owner && owner.isBoss) Haptics.Quake(area.X, .2f);
            }
            if (Quiet) return;
            PlayerController.LiquidHit = Liquid;
            try { owner.StrikeArea(area, damage, heavy, direction, heroes, summons, fist: Fist ? true : null); }
            finally { PlayerController.LiquidHit = false; }
        }
    }
}
