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
        public string enrageLine;           // banner when it drops below half health
        public BossMove[] moves;            // in priority order: the first one that is ready and in range is used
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
            new BossDef { prefix = "prince", enrageLine = "王子不再讲规矩了",
                moves = new[] { Shockwave("咆哮", "attack-roar", cd: 9f, first: 5f), Summon("点名", cd: 16f, first: 10f),
                                Charge("扑冲", cd: 5f, enragedRepeat: 1), Bite("爪击") } },
            new BossDef { prefix = "cursepupa", enrageLine = "咒之蛹的咒文缠满了操场",
                moves = new[] { Spin("旋咒", "attack-spin"), Barrage("咒印", null, 3, 5), Bite("撞击") } },
            new BossDef { prefix = "bugpupa", enrageLine = "虫之蛹裂开了一道缝",
                moves = new[] { Barrage("酸液", "attack-spit", 3, 5, cd: 6f), Summon("孵化", cd: 13f, first: 7f),
                                new BossMove { kind = BossMoveKind.Lanes, name = "酸雨", clip = "attack-spit", windup = 1.0f, cooldown = 9f, first = 2f, bonus = 6, count = 2, enragedOnly = true },
                                Slam("翻滚"), Bite("撞击") } },
            // ---- 第 2 章 卢德萨（化学）
            new BossDef { prefix = "difa", enrageLine = "狄罚押上了全部筹码",
                moves = new[] { new BossMove { kind = BossMoveKind.Barrage, name = "掷骰", clip = "attack-dice", windup = 0.85f, cooldown = 6f, first = 2f, minDx = 1.2f,
                                               bonus = 4, radius = 1.25f, depthHalf = 0.5f, count = 0, enragedCount = 0 },   // 0 = roll a die for the count
                                Charge("追债", cd: 6f), Slam("拍桌", first: 5f), Bite("耳光") } },
            new BossDef { prefix = "baizhou", enrageLine = "白昼掀翻了酒桌",
                moves = new[] { Charge("牦牛冲撞", "attack-charge", cd: 4.5f, first: 1.2f, repeat: 0, enragedRepeat: 2),
                                Shockwave("踏地", cd: 10f, enragedOnly: true), Slam("甩头", first: 3f), Bite("顶角") } },
            // ---- 第 3 章 拉科拉（生物）
            new BossDef { prefix = "eelbattery", enrageLine = "电鳗电池过载",
                moves = new[] { Lanes("放电", null, cd: 7f, first: 2f), Slam("电极砸地", "attack-slam", first: 4f, radius: 2.6f),
                                Summon("唤醒鱼群", cd: 15f, first: 9f), Barrage("漏电", null, 4, 6, cd: 9f, first: 6f), Bite("甩尾") } },
            // ---- 第 4 章 卡尔肯（认知）
            new BossDef { prefix = "concierge", enrageLine = "讲解员机甲切换到清场模式",
                moves = new[] { Beam("讲解光束", "attack-beam"), Barrage("标记投影", null, 3, 5, cd: 8f, first: 5f),
                                Charge("导览冲刺", cd: 7f, first: 4f), Bite("机械臂") } },
            // ---- 第 5 章 库里恩（政治）
            new BossDef { prefix = "speaker", enrageLine = "议长宣布休会无效",
                moves = new[] { Slam("甩尾", "attack-tail", cd: 5f, first: 2f, radius: 3.0f), Summon("传唤", cd: 13f, first: 6f),
                                Barrage("议事槌", null, 3, 5, cd: 8f, first: 4f), Charge("死亡翻滚", cd: 7f, first: 5f, enragedRepeat: 1), Bite("咬合") } },
            // ---- 第 6 章 特莫拉（神学）
            new BossDef { prefix = "archbishop", enrageLine = "大主教的布道变成了审判",
                moves = new[] { Barrage("布道", "attack-sermon", 4, 7, cd: 6.5f, first: 2f), Lanes("圣光", "attack-sermon", cd: 9f, first: 5f),
                                Leap("俯冲", cd: 8f, first: 4f), Summon("召集信众", cd: 16f, first: 10f), Bite("喙击") } },
            // ---- 周目终战
            new BossDef { prefix = "liger", enrageLine = "巨型狮虎兽挣断了缆线",
                moves = new[] { Leap("扑杀", "attack-pounce", cd: 5.5f, first: 1.5f, enragedRepeat: 2), Shockwave("咆哮", cd: 11f, first: 7f),
                                Charge("冲撞", cd: 6f, first: 4f), Bite("撕咬") } },
            new BossDef { prefix = "apeknight", enrageLine = "猿骑士放下了面甲",
                moves = new[] { Charge("骑枪突刺", "attack-lunge", cd: 4f, first: 1.2f, repeat: 1, enragedRepeat: 2), Leap("跃斩", cd: 8f, first: 4f),
                                new BossMove { kind = BossMoveKind.Spin, name = "回旋斩", windup = 0.7f, cooldown = 10f, first = 3f, maxDx = 7f,
                                               radius = 1.9f, depthHalf = 0.65f, count = 24, heavy = false, enragedOnly = true },
                                Slam("盾击", first: 3f), Bite("劈砍") } },
            new BossDef { prefix = "mandrill", enrageLine = "巨型山魈的面纹亮了起来",
                moves = new[] { Leap("腾跃", "attack-leap", cd: 5f, first: 1.5f, repeat: 1, enragedRepeat: 3), Barrage("落石", null, 4, 6, cd: 8f, first: 5f),
                                Shockwave("捶胸", cd: 11f, first: 8f), Summon("呼群", cd: 15f, first: 10f), Bite("重拳") } },
            new BossDef { prefix = "tapirmech", enrageLine = "食梦貘：“你们该睡了。”",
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
            "baizhou" or "archbishop" => "light",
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

    /// A warned area on the floor: it pulses for `delay` seconds, then hits every player and summon standing in it
    /// (jumping clears it), optionally keeps burning for `linger` seconds. It dies with the boss that made it.
    /// Only the host runs it; its sprite is replicated to LAN guests through LanVisual.
    public class Hazard : MonoBehaviour
    {
        public static readonly List<Hazard> All = new List<Hazard>();
        public static int Fired { get; private set; }

        Enemy owner;
        SpriteRenderer sr;
        float x, depth, halfW, halfD, delay, total, linger, tickClock;
        int damage;
        bool heavy, line, fired;
        Color color;
        Transform follow;

        public bool Pending => !fired;
        public Enemy Owner => owner;
        public float X => x;
        public float Depth => depth;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { All.Clear(); Fired = 0; }

        public static Hazard Circle(Enemy owner, float x, float depth, float radius, float depthHalf, float delay, int damage, bool heavy, Color color, bool followOwner = false)
            => Spawn(owner, false, x, depth, radius, depthHalf, delay, damage, heavy, color, 0f, followOwner);

        public static Hazard Line(Enemy owner, float x, float depth, float halfW, float depthHalf, float delay, int damage, bool heavy, Color color, float linger = 0f)
            => Spawn(owner, true, x, depth, halfW, depthHalf, delay, damage, heavy, color, linger, false);

        static Hazard Spawn(Enemy owner, bool line, float x, float depth, float halfW, float halfD, float delay, int damage, bool heavy, Color color, float linger, bool followOwner)
        {
            var sr = WorldUtil.Rect(owner.transform.parent, "Hazard", Vector3.zero, Vector2.one, color, 0, line ? SpriteFactory.Kind.Square : SpriteFactory.Kind.Circle);
            var art = GameSprites.Get(line ? "tele-line" : "tele-circle");
            if (art) sr.sprite = art;
            LanVisual.Track(sr);
            var h = sr.gameObject.AddComponent<Hazard>();
            h.owner = owner; h.sr = sr; h.line = line; h.x = x; h.halfW = halfW; h.halfD = halfD;
            h.depth = Mathf.Clamp(depth, DepthBody.MinDepth, DepthBody.MaxDepth);
            h.delay = h.total = Mathf.Max(0.05f, delay); h.damage = damage; h.heavy = heavy; h.color = color; h.linger = linger;
            if (followOwner) h.follow = owner.transform;
            h.Place();
            return h;
        }

        void Place()
        {
            var b = sr.sprite.bounds.size;
            transform.position = new Vector3(x, DepthBody.FloorY + depth * DepthBody.DepthToScreen, 0);
            transform.localScale = new Vector3(halfW * 2f / b.x, halfD * 2f * DepthBody.DepthToScreen / b.y, 1f);
            sr.sortingOrder = 1000 - Mathf.RoundToInt((depth + halfD) * 100f) - 8;
        }

        void Update()
        {
            if (!owner || !owner.Alive) { Destroy(gameObject); return; }
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            if (follow && !fired) { x = owner.X; depth = owner.Depth; Place(); }
            if (!fired)
            {
                delay -= dt;
                float k = 1f - Mathf.Clamp01(delay / total);   // pulses faster as it gets close
                var c = color; c.a = color.a * (0.45f + 0.55f * Mathf.Abs(Mathf.Sin((total - delay) * (6f + 10f * k)))); sr.color = c;
                if (delay <= 0) Fire();
                return;
            }
            linger -= dt;
            if ((tickClock -= dt) <= 0) { tickClock = 0.25f; Hit(); }
            if (linger <= 0) Destroy(gameObject);
        }

        void Fire()
        {
            fired = true; Fired++;
            var ground = new Vector3(x, DepthBody.FloorY + depth * DepthBody.DepthToScreen, 0);
            int order = 1000 - Mathf.RoundToInt(depth * 100f) + 6;
            if (line)
            {
                var flash = Fx.Spawn(SpriteFactory.Kind.Square, ground, new Color(1f, 1f, 1f, 0.85f), Mathf.Max(0.18f, linger), 0.32f, order: order);
                flash.transform.localScale = new Vector3(halfW * 2f / 0.32f, halfD * 2f * DepthBody.DepthToScreen / 0.32f, 1f);
                var flashSr = flash.GetComponent<SpriteRenderer>();
                flash.FadeInPlace(flashSr, 0f, Mathf.Max(0.18f, linger));
                LanVisual.Track(flashSr);
            }
            else
            {
                FxClip.Play(BossCatalog.Blast(BossCatalog.Theme(owner ? owner.clipPrefix : null)), ground + Vector3.up * (halfW * .35f), order,
                    width: halfW * 2.4f, seconds: .8f, fade: .15f, share: true);
                GameAudio.Action(GameAudio.Cue.BossLand, x);
                LanVisual.Track(Fx.Spawn(SpriteFactory.Kind.Circle, ground + Vector3.up * 0.3f, Color.white, 0.4f, halfW * 0.6f, growTo: halfW * 1.1f, order: order - 1, art: "fx-dust"));
            }
            GameFeel.Shake(heavy ? 0.16f : 0.08f, 0.12f);
            Hit();
            if (linger <= 0) Destroy(gameObject);
            else { var c = color; c.a = Mathf.Min(1f, color.a + 0.3f); sr.color = c; tickClock = 0.25f; }
        }

        void Hit() => owner.HazardHit(x, depth, halfW, halfD, damage, heavy, line ? owner.Facing : 0f);
    }
}
