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
    }

    public class BossMove
    {
        public BossMoveKind kind;
        public string name;                 // shown on the HUD when the move starts
        public string clip;                 // "attack-roar" ...; null = the plain attack clip
        public float windup = 0.8f, cooldown = 6f, first = 2f;
        public float minDx, maxDx = 99f, maxDd = 99f;   // when the brain may pick it (distance to the target)
        public int bonus;                   // damage on top of the boss's attack damage
        public float radius = 2.4f, depthHalf = 0.75f;
        public int count = 1, enragedCount = -1;        // circles / lanes / spin seconds x10 ...
        public int repeat, enragedRepeat = -1;          // extra charges / leaps chained on
        public bool enragedOnly, heavy = true;

        public int Count(bool enraged) => enraged && enragedCount >= 0 ? enragedCount : count;
        public int Repeat(bool enraged) => enraged && enragedRepeat >= 0 ? enragedRepeat : repeat;
    }

    public class BossDef
    {
        public string prefix;
        public BossMove[] moves;            // in priority order: the first one that is ready and in range is used
        public bool yields;                 // beaten, it gives up and stays on the floor (its "-yield" clip) instead of dying
        public bool stationary;             // never walks: it only turns to face the target (no charges or leaps in its list)
    }

    public static class BossCatalog
    {
        static BossMove M(BossMoveKind k, string name, string clip = null) => new BossMove { kind = k, name = name, clip = clip };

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
                moves = new[] { Shockwave("咆哮", "attack-roar", cd: 9f, first: 5f), Summon("点名", cd: 16f, first: 10f),
                                Charge("扑冲", cd: 5f, enragedRepeat: 1), Bite("爪击") } },
            new BossDef { prefix = "cursepupa",
                moves = new[] { Spin("旋咒", "attack-spin"), Barrage("咒印", null, 3, 5), Bite("撞击") } },
            new BossDef { prefix = "bugpupa",
                moves = new[] { Barrage("酸液", "attack-spit", 3, 5, cd: 6f), Summon("孵化", cd: 13f, first: 7f),
                                new BossMove { kind = BossMoveKind.Lanes, name = "酸雨", clip = "attack-spit", windup = 1.0f, cooldown = 9f, first = 2f, bonus = 6, count = 2, enragedOnly = true },
                                Slam("翻滚"), Bite("撞击") } },
            // ---- 第 2 章 卢德萨（化学）
            new BossDef { prefix = "difa",
                moves = new[] { new BossMove { kind = BossMoveKind.Barrage, name = "掷骰", clip = "attack-dice", windup = 0.85f, cooldown = 6f, first = 2f, minDx = 1.2f,
                                               bonus = 4, radius = 1.25f, depthHalf = 0.5f, count = 0, enragedCount = 0 },   // 0 = roll a die for the count
                                Charge("追债", cd: 6f), Slam("拍桌", first: 5f), Bite("耳光") } },
            new BossDef { prefix = "baizhou",
                moves = new[] { Charge("牦牛冲撞", "attack-charge", cd: 4.5f, first: 1.2f, repeat: 0, enragedRepeat: 2),
                                Shockwave("踏地", cd: 10f, enragedOnly: true), Slam("甩头", first: 3f), Bite("顶角") } },
            // ---- 第 3 章 拉科拉（生物）
            new BossDef { prefix = "eelbattery",
                moves = new[] { Lanes("放电", null, cd: 7f, first: 2f), Slam("电极砸地", "attack-slam", first: 4f, radius: 2.6f),
                                Summon("唤醒鱼群", cd: 15f, first: 9f), Barrage("漏电", null, 4, 6, cd: 9f, first: 6f),
                                Shockwave("过载", cd: 11f, first: 3f, enragedOnly: true), Bite("甩尾") } },
            // ---- 第 4 章 卡尔肯（认知）
            new BossDef { prefix = "concierge",
                moves = new[] { Beam("讲解光束", "attack-beam"), Barrage("标记投影", null, 3, 5, cd: 8f, first: 5f),
                                Charge("导览冲刺", cd: 7f, first: 4f),
                                new BossMove { kind = BossMoveKind.Summon, name = "请看这边", windup = 0.7f, cooldown = 14f, first = 2f, enragedOnly = true },
                                Bite("机械臂") } },
            // ---- 第 5 章 库里恩（政治）
            new BossDef { prefix = "speaker", yields = true,
                moves = new[] { Slam("甩尾", "attack-tail", cd: 5f, first: 2f, radius: 3.0f), Summon("传唤", cd: 13f, first: 6f),
                                Barrage("议事槌", null, 3, 5, cd: 8f, first: 4f), Charge("死亡翻滚", cd: 7f, first: 5f, enragedRepeat: 1), Bite("咬合") } },
            // ---- 第 6 章 特莫拉（神学）
            // 誓约圣像：大主教隔空驱动的石像，不走动，手臂够得远（石掌、石臂横扫的范围按体型放大）
            new BossDef { prefix = "oathidol", stationary = true,
                moves = new[] { Lanes("圣光", "attack-sermon", cd: 8f, first: 2f), Barrage("布道", "attack-sermon", 4, 7, cd: 6.5f, first: 4f),
                                Slam("石掌", "attack-palm", cd: 5.5f, first: 3f, radius: 3.2f), Summon("召集信众", cd: 16f, first: 10f),
                                Shockwave("崩塌", cd: 11f, first: 2f, enragedOnly: true),
                                new BossMove { kind = BossMoveKind.Bite, name = "石臂横扫", windup = 0.55f, cooldown = 0f, first = 0f, maxDx = 2.8f, maxDd = 0.6f, heavy = false } } },
            // ---- 周目终战
            new BossDef { prefix = "liger",
                moves = new[] { Leap("扑杀", "attack-pounce", cd: 5.5f, first: 1.5f, enragedRepeat: 2), Shockwave("咆哮", cd: 11f, first: 7f),
                                Charge("冲撞", cd: 6f, first: 4f), Bite("撕咬") } },
            new BossDef { prefix = "apeknight",
                moves = new[] { Charge("骑枪突刺", "attack-lunge", cd: 4f, first: 1.2f, repeat: 1, enragedRepeat: 2), Leap("跃斩", cd: 8f, first: 4f),
                                new BossMove { kind = BossMoveKind.Spin, name = "回旋斩", windup = 0.7f, cooldown = 10f, first = 3f, maxDx = 7f,
                                               radius = 1.9f, depthHalf = 0.65f, count = 24, heavy = false, enragedOnly = true },
                                Slam("盾击", first: 3f), Bite("劈砍") } },
            new BossDef { prefix = "mandrill",
                moves = new[] { Leap("腾跃", "attack-leap", cd: 5f, first: 1.5f, repeat: 1, enragedRepeat: 3), Barrage("落石", null, 4, 6, cd: 8f, first: 5f),
                                Shockwave("捶胸", cd: 11f, first: 8f), Summon("呼群", cd: 15f, first: 10f), Bite("重拳") } },
            new BossDef { prefix = "tapirmech",
                moves = new[] { Barrage("梦魇", "attack-dream", 5, 8, cd: 6f, first: 2f), Lanes("催眠波", "attack-dream", cd: 8f, first: 4f),
                                Beam("定义光束", null, cd: 9f, first: 6f), Leap("机甲跃击", cd: 9f, first: 5f, enragedRepeat: 1),
                                Summon("梦中人", cd: 14f, first: 9f), Shockwave("改写", cd: 12f, enragedOnly: true), Bite("机械爪") } },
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
        bool heavy, fired, followOwner;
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

        static Hazard Spawn(Enemy owner, AttackFootprint area, float delay, int damage, bool heavy, Color color, float linger, float startAfter, bool follow)
        {
            var sr = WorldUtil.Rect(owner.transform.parent, "Hazard", Vector3.zero, Vector2.one, color, 0);
            var h = sr.gameObject.AddComponent<Hazard>();
            h.owner = owner; h.sr = sr; h.area = area; h.damage = damage; h.heavy = heavy; h.tint = color;
            h.direction = area.Elliptical ? 0f : owner.Facing;
            h.elapsed = -startAfter; h.windup = Mathf.Max(.05f, delay); h.linger = linger; h.followOwner = follow;
            h.createdFrame = Time.frameCount;
            if (startAfter > 0f) sr.enabled = false;
            else area.Draw(sr, color, 0f);
            LanVisual.Track(sr);
            return h;
        }

        internal void Cancel()
        {
            if (!enabled) return;
            if (sr) { LanWorld.EndAttackWarning(sr); sr.enabled = false; }
            enabled = false;
            Destroy(gameObject);
        }

        void Update()
        {
            if (!owner || (!Launched && (!owner.Alive || owner.Held))) { Cancel(); return; }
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
                    int order = 1000 - Mathf.RoundToInt(area.Depth * 100f) + 6;
                    FxClip.Play(Blast ?? BossCatalog.Blast(BossCatalog.Theme(owner.clipPrefix)), ground + Vector3.up * (area.HalfWidth * BlastLift), order,
                        width: area.HalfWidth * 2f, seconds: .8f, fade: .15f, share: true);
                    GameAudio.Action(LandCue, area.X);
                }
                GameFeel.Shake(heavy ? .16f : .08f, .12f);
            }
            owner.StrikeArea(area, damage, heavy, direction, heroes, summons);
        }
    }
}
