using System.Collections.Generic;

namespace ScholayGame
{
    /// The six-chapter, three-playthrough campaign (CAMPAIGN.md). Rooms, enemies and bosses live here; the story is
    /// StoryScript (planning/剧情脚本.md). Each chapter is a short linear run of rooms; its boss room draws one boss at
    /// random from the chapter's pool, and chapters 1-5 end in a story room (the interlude) instead of the camp.
    // RandomRoom is only shown on the route map. Curio..Fixed are the maze's rooms without a fight yet (phase 1 shells:
    // 趣 without a lab, 商, 宝, 剧, 固); their contents come in a later phase (planning/地牢关卡与装备-2026-12-17.md 房间清单).
    public enum NodeKind { Hub, Normal, Elite, Fun, Boss, Final, Interlude, RandomRoom, Curio, Shop, Chest, Story, Fixed, Supply }
    public enum EnemyTier { Mob, Elite, Boss }

    public class EnemyDef
    {
        public string prefix, name;
        public EnemyTier tier;
        public float hpMult = 1f, speedMult = 1f;
        public int damageBonus;
        public string arena;        // bosses only: the room the fight happens in
        public EnemyDef(string prefix, string name, EnemyTier tier, string arena = null)
        { this.prefix = prefix; this.name = name; this.tier = tier; this.arena = arena; }
    }

    public class ChapterDef
    {
        public int number;
        public string name, place, subject;
        public string roomNormal, roomPractice, roomElite, roomFun;   // roomFun: optional fun level before the boss
        public EnemyDef[] mobs;
        public EnemyDef elite;
        public EnemyDef[] bosses;                         // one is drawn at random
        public string roomInterlude;                      // the story room after the boss (chapters 1-5), StoryScript "1-T<n>"
        // Third playthrough only (chapter 4): the hidden area behind the wall replaces the chapter's rooms; the boss
        // is drawn from the same pool but fought in hiddenArena.
        public string hiddenNormal, hiddenElite, hiddenArena;
    }

    public static class Campaign
    {
        public const string HubRoom = "campa";
        public const int Playthroughs = 3;                // after the third: endless loop mode

        static EnemyDef Mob(string p, string n) => new EnemyDef(p, n, EnemyTier.Mob);
        static EnemyDef Elite(string p, string n) => new EnemyDef(p, n, EnemyTier.Elite);
        static EnemyDef Boss(string p, string n, string arena) => new EnemyDef(p, n, EnemyTier.Boss, arena);

        public static readonly ChapterDef[] Chapters =
        {
            new ChapterDef {
                number = 1, name = "斯科拉", place = "斯科拉学校", subject = "物理",
                roomNormal = "c1a", roomPractice = "c1field", roomElite = "c1b", roomFun = "c1lab",
                mobs = new[] { Mob("shieldmech", "持盾机甲"), Mob("hopper", "外骨骼跳跃者"), Mob("tether", "拖索机") },
                elite = Elite("twintether", "双索牵引机甲"),
                bosses = new[] { Boss("prince", "王子", "c1classroom"), Boss("cursepupa", "咒之蛹", "c1field"), Boss("bugpupa", "虫之蛹", "c1lab") },
                roomInterlude = "t1",
            },
            new ChapterDef {
                number = 2, name = "卢德萨", place = "卢德萨娱乐城", subject = "化学",
                roomNormal = "c2a", roomElite = "c2b",
                mobs = new[] { Mob("scrubber", "清洗工"), Mob("indicator", "显色巡检球") },
                elite = Elite("twintank", "双罐喷射手"),
                bosses = new[] { Boss("difa", "狄罚", "c2casino"), Boss("baizhou", "白昼", "c2tavern") },
                roomInterlude = "t2",
            },
            new ChapterDef {
                number = 3, name = "拉科拉", place = "拉科拉水族研究所", subject = "生物",
                roomNormal = "c3a", roomElite = "c3b",
                mobs = new[] { Mob("blindfish", "盲鱼群"), Mob("camomech", "拟色伏击机甲") },
                elite = Elite("finpack", "合群鳍阵"),
                bosses = new[] { Boss("eelbattery", "电鳗电池", "c3boss") },
                roomInterlude = "t3",
            },
            new ChapterDef {
                number = 4, name = "卡尔肯", place = "卡尔肯算力中心", subject = "心理学与认知神经科学",
                roomNormal = "c4a", roomElite = "c4b",
                mobs = new[] { Mob("rusher", "奔袭机甲"), Mob("armturret", "固定机械臂") },
                elite = Elite("predictor", "预判机甲"),
                bosses = new[] { Boss("concierge", "讲解员机甲", "c4boss") },
                roomInterlude = "t4",
                hiddenNormal = "c4h-a", hiddenElite = "c4h-b", hiddenArena = "c4h-boss",
            },
            new ChapterDef {
                number = 5, name = "库里恩", place = "肖莱会堂", subject = "社会学与政治",
                roomNormal = "c5a", roomElite = "c5b",
                mobs = new[] { Mob("netguard", "联网护目镜守卫"), Mob("courier", "传讯机甲") },
                elite = Elite("lockdown", "封控机甲"),
                bosses = new[] { Boss("speaker", "议长", "c5boss") },
                roomInterlude = "t5",
            },
            new ChapterDef {
                number = 6, name = "特莫拉", place = "肖莱教堂", subject = "哲学与神学",
                roomNormal = "c6a", roomElite = "c6b",
                mobs = new[] { Mob("doorkeeper", "自主守门者"), Mob("shepherd", "护群者") },
                elite = Elite("twinseal", "双印守卫"),
                bosses = new[] { Boss("oathidol", "誓约圣像", "c6boss") },
            },
        };

        /// Playthrough finals; index 0..2 = playthrough 1..3. The hidden fight follows the third.
        public static readonly EnemyDef[] Finals =
        {
            Boss("liger", "巨型狮虎兽", "fin1a"),
            Boss("apeknight", "猿骑士", "fin2a"),
            Boss("mandrill", "巨型山魈", "fin3a"),
        };
        public static readonly EnemyDef Hidden = Boss("tapirmech", "食梦貘 · 智能机甲", "fin3a")   /* 3-H plays where 3-F ended (the script page); its own painting is fin4a */;

        public static ChapterDef Chapter(int number) => number >= 1 && number <= Chapters.Length ? Chapters[number - 1] : null;

        /// The chapter whose grunts, elite or bosses include this enemy (by its art prefix); 0 when none does.
        public static int ChapterOf(EnemyDef def)
        {
            if (def == null) return 0;
            foreach (var c in Chapters)
            {
                if (c.elite != null && c.elite.prefix == def.prefix) return c.number;
                if (c.mobs != null) foreach (var m in c.mobs) if (m.prefix == def.prefix) return c.number;
                if (c.bosses != null) foreach (var b in c.bosses) if (b.prefix == def.prefix) return c.number;
            }
            return 0;
        }

        /// Every enemy prefix the campaign can spawn (for asset checks).
        public static IEnumerable<EnemyDef> AllEnemies()
        {
            foreach (var c in Chapters)
            {
                foreach (var m in c.mobs) yield return m;
                yield return c.elite;
                foreach (var b in c.bosses) yield return b;
            }
            foreach (var f in Finals) yield return f;
            yield return Hidden;
        }
    }
}
