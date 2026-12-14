using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    /// Every feel number the developer panel can tune, plus saving / loading them.
    ///
    /// The defaults stay in code (CharacterDef.Roster, PlayerController, Enemy). Tuned values are saved as overrides in
    /// Assets/_Game/Resources/tuning.json and applied at start-up in every build (editor, development and release),
    /// so numbers tuned in the panel ship with the game. Only values that differ from the code default are written.
    public static class Tuning
    {
        public const string ResourceName = "tuning";
        public static string EditorFilePath => Path.Combine(Application.dataPath, "_Game/Resources/" + ResourceName + ".json");

        public class Param
        {
            public string key, label, group;
            public float min, max, defaultValue;
            public bool isInt;
            public Func<float> get;
            public Action<float> set;
            public float Value { get => get(); set => set(isInt ? Mathf.Round(value) : value); }
            public bool Changed => Mathf.Abs(get() - defaultValue) > (isInt ? 0.5f : 0.0001f);
        }

        [Serializable] class Entry { public string key; public float value; }
        [Serializable] class FileData { public List<Entry> values = new List<Entry>(); }

        static List<Param> all;
        public static IReadOnlyList<Param> All { get { Build(); return all; } }
        public static string LastLoadSource { get; private set; } = "code defaults";

        // ---------------------------------------------------------------- registry
        static void Build()
        {
            if (all != null) return;
            all = new List<Param>();
            const string G = "global";
            Add(G, "reload.move", "换弹时移速（走速的倍数）", 0f, 1.2f, () => PlayerController.ReloadMoveFactor, v => PlayerController.ReloadMoveFactor = v);
            Add(G, "hit.blur", "命中模糊强度（0 = 关）", 0f, 2f, () => GameFeel.BlurStrength, v => GameFeel.BlurStrength = v);
            Add(G, "hit.blurSeconds", "命中模糊时长（秒）", 0.05f, 0.6f, () => GameFeel.BlurSeconds, v => GameFeel.BlurSeconds = v);
            Add(G, "run.delay", "按住多久开始跑（秒）", 0f, 0.8f, () => PlayerController.RunDelay, v => PlayerController.RunDelay = v);
            Add(G, "jump.speed", "起跳速度", 5f, 14f, () => PlayerController.JumpSpeed, v => PlayerController.JumpSpeed = v);
            Add(G, "jump.gravity", "跳跃上升重力", 12f, 60f, () => PlayerController.JumpGravity, v => PlayerController.JumpGravity = v);
            Add(G, "jump.fall", "跳跃下落重力（上升的倍数）", 1f, 3f, () => PlayerController.JumpFallGravity, v => PlayerController.JumpFallGravity = v);
            Add(G, "jump.apexSpeed", "顶点悬停：竖直速度低于多少", 0f, 4f, () => PlayerController.ApexHangSpeed, v => PlayerController.ApexHangSpeed = v);
            Add(G, "jump.apexGravity", "顶点悬停：重力倍数", 0.2f, 1f, () => PlayerController.ApexHangGravity, v => PlayerController.ApexHangGravity = v);
            Add(G, "jump.buffer", "起跳缓冲（秒）", 0f, 0.25f, () => PlayerController.JumpBufferSeconds, v => PlayerController.JumpBufferSeconds = v);
            Add(G, "rhino.raze.near", "牛犀犀蓄力：刚亮第一格时落点距离", 0.5f, 6f, () => RhinoBatSpark.RazeNear, v => RhinoBatSpark.RazeNear = v);
            Add(G, "rhino.raze.far", "牛犀犀蓄力：蓄满时落点距离", 3f, 14f, () => RhinoBatSpark.RazeFar, v => RhinoBatSpark.RazeFar = v);
            Add(G, "body.gravity", "击倒、后跳、下扑的重力", 12f, 45f, () => PlayerController.Gravity, v => PlayerController.Gravity = v);
            Add(G, "backhop.up", "后跳高度（起跳速度）", 3f, 12f, () => PlayerController.BackHopSpeed, v => PlayerController.BackHopSpeed = v);
            Add(G, "backhop.run", "后跳距离（后退速度）", 1f, 10f, () => PlayerController.BackHopRun, v => PlayerController.BackHopRun = v);
            Add(G, "air.angle", "跳射角度（向下，度）", 15f, 70f, () => PlayerController.AirShotAngle, v => PlayerController.AirShotAngle = v);
            Add(G, "air.hover", "每枪滞空（秒）", 0f, 0.4f, () => PlayerController.AirHover, v => PlayerController.AirHover = v);
            Add(G, "air.max", "一次跳跃最多几枪", 1f, 6f, () => PlayerController.MaxAirShots, v => PlayerController.MaxAirShots = Mathf.RoundToInt(v), true);
            Add(G, "air.minHeight", "跳射最低高度", 0.2f, 1.6f, () => PlayerController.MinAirShotHeight, v => PlayerController.MinAirShotHeight = v);
            Add(G, "fire.depthTolerance", "子弹深度容差", 0.1f, 1.0f, () => PlayerController.DepthTolerance, v => PlayerController.DepthTolerance = v);
            Add(G, "fire.drawSeconds", "武器闪现（秒）", 0f, 0.3f, () => PlayerController.DrawSeconds, v => PlayerController.DrawSeconds = v);
            Add(G, "fire.sheathe", "停手后收枪（秒）", 0.2f, 3f, () => PlayerController.SheatheSeconds, v => PlayerController.SheatheSeconds = v);
            Add(G, "dodge.seconds", "闪避时长（秒）", 0.15f, 0.8f, () => PlayerController.DodgeSeconds, v => PlayerController.DodgeSeconds = v);
            Add(G, "dodge.invuln", "闪避无敌（秒）", 0f, 0.6f, () => PlayerController.DodgeInvuln, v => PlayerController.DodgeInvuln = v);
            Add(G, "melee.windup", "近战起手（秒）", 0.05f, 0.3f, () => PlayerController.MeleeWindup, v => PlayerController.MeleeWindup = v);
            Add(G, "melee.hold", "近战命中定格（秒）", 0f, 0.35f, () => PlayerController.MeleeImpactHold, v => PlayerController.MeleeImpactHold = v);
            Add(G, "input.chord", "组合键 J+L、K+L 窗口（秒）", 0.03f, 0.2f, () => PlayerController.ChordWindow, v => PlayerController.ChordWindow = v);
            Add(G, "input.apex", "空格+L：最高点前后各（秒）", 0.03f, 0.3f, () => PlayerController.ApexWindow, v => PlayerController.ApexWindow = v);
            Add(G, "input.holdK", "按住 K 多久算长按（秒）", 0.1f, 0.6f, () => PlayerController.HoldMeleeSeconds, v => PlayerController.HoldMeleeSeconds = v);
            Add(G, "input.catch", "接招：摆好架势后精准窗口（秒）", 0.05f, 0.4f, () => PlayerController.CatchWindow, v => PlayerController.CatchWindow = v);
            Add(G, "input.catchCut", "接招：硬扛减伤比例", 0f, 0.9f, () => PlayerController.CatchCut, v => PlayerController.CatchCut = v);
            Add(G, "input.passive", "被动：击杀小怪多一个随从的概率", 0f, 1f, () => PlayerController.PassiveChance, v => PlayerController.PassiveChance = v);

            const string E = "enemy";
            Add(E, "enemy.hp", "小怪血量", 20f, 600f, () => Enemy.TunedHp, v => Enemy.TunedHp = Mathf.RoundToInt(v), true);
            Add(E, "enemy.speed", "小怪移速", 0.3f, 4f, () => Enemy.TunedMoveSpeed, v => Enemy.TunedMoveSpeed = v);
            Add(E, "enemy.attack", "小怪攻击力", 0f, 60f, () => Enemy.TunedAttack, v => Enemy.TunedAttack = Mathf.RoundToInt(v), true);
            // what keeps a crowd dangerous (Enemy.WindupArmor, ElitePoise, AttackSlots); 0 turns each off
            Add(E, "enemy.windupArmor", "小怪蓄力最后几秒轻击打不断（秒）", 0f, 0.42f, () => Enemy.WindupArmor, v => Enemy.WindupArmor = v);
            Add(E, "elite.poise", "精英韧性占血量的比例（下次刷出生效）", 0f, 1f, () => Enemy.ElitePoise, v => Enemy.ElitePoise = v);
            Add(E, "enemy.attackSlots", "同时朝一个英雄出手的小怪最多几只", 0f, 12f, () => Enemy.AttackSlots, v => Enemy.AttackSlots = Mathf.RoundToInt(v), true);
            Add(E, "enemy.dashCooldown", "会突进的小怪和精英：两次突进大约隔几秒（上下浮动 25%，0 = 不突进）", 0f, 12f, () => Enemy.DashCooldown, v => Enemy.DashCooldown = v);
            Add(E, "enemy.shotCooldown", "会远程的小怪和精英：两次射击（双印守卫：两次盖印）大约隔几秒（上下浮动 25%，0 = 不射）", 0f, 12f, () => Enemy.ShotCooldown, v => Enemy.ShotCooldown = v);
            Add(E, "enemy.blinkCooldown", "会闪现的小怪和精英：两次闪现大约隔几秒（上下浮动 25%，0 = 不闪现）", 0f, 15f, () => Enemy.BlinkCooldown, v => Enemy.BlinkCooldown = v);
            Add(E, "enemy.ambushCooldown", "会绕后偷袭的小怪：两次隐身绕后大约隔几秒（上下浮动 25%，0 = 不偷袭）", 0f, 20f, () => Enemy.AmbushCooldown, v => Enemy.AmbushCooldown = v);
            Add(E, "enemy.extraMovesFrom", "前两章小怪从第几周目起加招（外骨骼跳跃者扑击、拖索机钩人、显色巡检球吐酸；0 = 不加）", 0f, 3f, () => Enemy.ExtraMovesFrom, v => Enemy.ExtraMovesFrom = Mathf.RoundToInt(v), true);
            Add(E, "enemy.pounceCooldown", "外骨骼跳跃者：两次扑击大约隔几秒（上下浮动 25%，0 = 不扑）", 0f, 15f, () => Enemy.PounceCooldown, v => Enemy.PounceCooldown = v);
            Add(E, "enemy.hookCooldown", "拖索机：两次钩人大约隔几秒（上下浮动 25%，0 = 不钩）", 0f, 15f, () => Enemy.HookCooldown, v => Enemy.HookCooldown = v);
            Add(E, "enemy.spitCooldown", "显色巡检球：两次吐酸大约隔几秒（上下浮动 25%，0 = 不吐）", 0f, 15f, () => Enemy.SpitCooldown, v => Enemy.SpitCooldown = v);
            Add(E, "endless.count", "无尽刷怪：同屏数量", 1f, 20f, () => LevelDirector.EndlessCount, v => LevelDirector.EndlessCount = Mathf.RoundToInt(v), true);
            Add(E, "endless.interval", "无尽刷怪：间隔（秒）", 0.2f, 5f, () => LevelDirector.EndlessInterval, v => LevelDirector.EndlessInterval = v);
            Add(E, "boss.hp", "Boss 血量（下次召唤生效）", 300f, 10000f, () => LevelDirector.BossHp, v => LevelDirector.BossHp = Mathf.RoundToInt(v), true);
            Add(E, "enemy.bounty", "击杀经费", 0f, 100f, () => Enemy.TunedBounty, v => Enemy.TunedBounty = Mathf.RoundToInt(v), true);
            // one player's waves in the campaign (LevelDirector.CampaignWave); a co-op party adds mobs to each
            Add(E, "waves.first", "第 1 波小怪（普通房和精英房，单人）", 1f, 12f, () => LevelDirector.SoloWave1, v => LevelDirector.SoloWave1 = Mathf.RoundToInt(v), true);
            Add(E, "waves.second", "普通房第 2 波小怪（单人）", 1f, 12f, () => LevelDirector.SoloWave2, v => LevelDirector.SoloWave2 = Mathf.RoundToInt(v), true);
            Add(E, "waves.eliteMobs", "精英房第 2 波：精英旁边的小怪（单人）", 0f, 10f, () => LevelDirector.EliteWaveMobs, v => LevelDirector.EliteWaveMobs = Mathf.RoundToInt(v), true);
            CycleBalance.Register(Add);   // per-playthrough strength, boss enrage line, elites per elite wave
            // co-op by the players online when a room begins (CoopScaling). Health is never raised past the party's size.
            Add(E, "coop.waveCap", "联机：每波最多几只（连精英）", 6f, 12f, () => CoopScaling.WaveCap, v => CoopScaling.WaveCap = Mathf.RoundToInt(v), true);
            Add(E, "coop2.mobs", "联机 2 人：每波加几只小怪（不超过每波上限）", 0f, 5f, () => CoopScaling.Mobs2, v => CoopScaling.Mobs2 = Mathf.RoundToInt(v), true);
            Add(E, "coop2.mobHp", "联机 2 人：小怪血量倍数", 1f, 2f, () => CoopScaling.MobHp2, v => CoopScaling.MobHp2 = v);
            Add(E, "coop2.eliteBossHp", "联机 2 人：精英、Boss 血量倍数", 1f, 2f, () => CoopScaling.EliteBossHp2, v => CoopScaling.EliteBossHp2 = v);
            Add(E, "coop2.bossPoise", "联机 2 人：Boss 韧性倍数（默认同 Boss 血量）", 1f, 2f, () => CoopScaling.BossPoise2, v => CoopScaling.BossPoise2 = v);
            Add(E, "coop3.mobs", "联机 3 人：每波加几只小怪（不超过每波上限）", 0f, 5f, () => CoopScaling.Mobs3, v => CoopScaling.Mobs3 = Mathf.RoundToInt(v), true);
            Add(E, "coop3.mobHp", "联机 3 人：小怪血量倍数", 1f, 3f, () => CoopScaling.MobHp3, v => CoopScaling.MobHp3 = v);
            Add(E, "coop3.eliteBossHp", "联机 3 人：精英、Boss 血量倍数", 1f, 3f, () => CoopScaling.EliteBossHp3, v => CoopScaling.EliteBossHp3 = v);
            Add(E, "coop3.bossPoise", "联机 3 人：Boss 韧性倍数（默认同 Boss 血量）", 1f, 3f, () => CoopScaling.BossPoise3, v => CoopScaling.BossPoise3 = v);
            Add(E, "coop4.mobs", "联机 4 人：每波加几只小怪（不超过每波上限）", 0f, 5f, () => CoopScaling.Mobs4, v => CoopScaling.Mobs4 = Mathf.RoundToInt(v), true);
            Add(E, "coop4.mobHp", "联机 4 人：小怪血量倍数", 1f, 4f, () => CoopScaling.MobHp4, v => CoopScaling.MobHp4 = v);
            Add(E, "coop4.eliteBossHp", "联机 4 人：精英、Boss 血量倍数", 1f, 4f, () => CoopScaling.EliteBossHp4, v => CoopScaling.EliteBossHp4 = v);
            Add(E, "coop4.bossPoise", "联机 4 人：Boss 韧性倍数（默认同 Boss 血量）", 1f, 4f, () => CoopScaling.BossPoise4, v => CoopScaling.BossPoise4 = v);
            // study resources and 经费 per kill (StudyDrops, LevelDirector.SpawnCampaignEnemy)
            Add(E, "bounty.scale", "经费倍数（战役每次击杀的经费乘它）", 0f, 2f, () => LevelDirector.BountyScale, v => LevelDirector.BountyScale = v);
            Add(E, "drop.mob", "小怪掉落（攒够 1 掉一份研习资源）", 0f, 1f, () => StudyDrops.MobWorth, v => StudyDrops.MobWorth = v);
            Add(E, "drop.elite", "精英掉落", 0f, 3f, () => StudyDrops.EliteWorth, v => StudyDrops.EliteWorth = v);
            Add(E, "drop.boss", "首领掉落", 0f, 3f, () => StudyDrops.BossWorth, v => StudyDrops.BossWorth = v);
            Add(E, "drop.clearTexts", "清房给文献（精英、实验室、首领房）", 0f, 3f, () => StudyDrops.ClearTexts, v => StudyDrops.ClearTexts = Mathf.RoundToInt(v), true);
            Add(G, "summon.procCoef", "随从触发系数", 0f, 1f, () => CombatEvents.SummonProcCoef, v => CombatEvents.SummonProcCoef = v);
            Add("gorilla", "buck.gainHit", "怒气：每次命中", 0f, 10f, () => BuckKit.GainPerHit, v => BuckKit.GainPerHit = v);
            Add("gorilla", "buck.gainDamage", "怒气：每点受伤", 0f, 5f, () => BuckKit.GainPerDamage, v => BuckKit.GainPerDamage = v);
            Add("gorilla", "buck.vajraSeconds", "金刚持续（秒）", 1f, 15f, () => BuckKit.VajraSeconds, v => BuckKit.VajraSeconds = v);
            Add("gorilla", "buck.cone", "火铳散射角（上下，度）", 0f, 35f, () => CharacterDef.Roster[1].coneDeg, v => CharacterDef.Roster[1].coneDeg = v);
            Add("gorilla", "buck.pellets", "火铳弹丸数", 3f, 16f, () => CharacterDef.Roster[1].pellets, v => CharacterDef.Roster[1].pellets = Mathf.RoundToInt(v), true);
            Add("giraffe", "yami.respawn", "随从复活（秒）", 0.5f, 20f, () => YamiKit.RespawnSeconds, v => YamiKit.RespawnSeconds = v);

            foreach (var d in CharacterDef.Roster)
            {
                var c = d;
                string g = c.id;
                Add(g, c.id + ".fireInterval", "射击间隔（秒）", 0.05f, 1.5f, () => c.fireInterval, v => c.fireInterval = v);
                Add(g, c.id + ".dmgMin", "伤害下限", 1f, 200f, () => c.dmgMin, v => c.dmgMin = Mathf.RoundToInt(v), true);
                Add(g, c.id + ".dmgMax", "伤害上限", 1f, 250f, () => c.dmgMax, v => c.dmgMax = Mathf.RoundToInt(v), true);
                Add(g, c.id + ".knock", "击退", 0f, 16f, () => c.knock, v => c.knock = v);
                Add(g, c.id + ".shake", "震屏", 0f, 0.4f, () => c.shake, v => c.shake = v);
                Add(g, c.id + ".recoil", "后坐（武器上扬）", 0f, 30f, () => c.recoil, v => c.recoil = v);
                Add(g, c.id + ".pushback", "开火后退", 0f, 0.4f, () => c.pushback, v => c.pushback = v);
                Add(g, c.id + ".bulletSpeed", "子弹速度", 5f, 60f, () => c.bulletSpeed, v => c.bulletSpeed = v);
                Add(g, c.id + ".range", "射程", 2f, 40f, () => c.range, v => c.range = v);
                if (!c.Unlimited)
                {
                    Add(g, c.id + ".ammo", "弹匣容量", 1f, 20f, () => c.ammo, v => c.ammo = Mathf.Max(1, Mathf.RoundToInt(v)), true);
                    Add(g, c.id + ".reloadSeconds", "换弹（秒）", 0.2f, 3f, () => c.reloadSeconds, v => c.reloadSeconds = v);
                }
                if (c.pellets > 1)
                {
                    Add(g, c.id + ".pellets", "弹丸数", 1f, 12f, () => c.pellets, v => c.pellets = Mathf.RoundToInt(v), true);
                    Add(g, c.id + ".spreadDepth", "散布（深度）", 0f, 3f, () => c.spreadDepth, v => c.spreadDepth = v);
                }
                if (c.pierce > 1)
                    Add(g, c.id + ".pierce", "穿透数", 1f, 10f, () => c.pierce, v => c.pierce = Mathf.RoundToInt(v), true);
                Add(g, c.id + ".meleeDamage", "近身伤害", 0f, 200f, () => c.meleeDamage, v => c.meleeDamage = Mathf.RoundToInt(v), true);
                Add(g, c.id + ".meleeRange", "近身距离", 0.5f, 4f, () => c.meleeRange, v => c.meleeRange = v);
                Add(g, c.id + ".walkSpeed", "走速", 0.5f, 6f, () => c.walkSpeed, v => c.walkSpeed = v);
                Add(g, c.id + ".runSpeed", "跑速", 1f, 10f, () => c.runSpeed, v => c.runSpeed = v);
                Add(g, c.id + ".depthSpeed", "纵深移速", 0.5f, 5f, () => c.depthSpeed, v => c.depthSpeed = v);
            }
        }

        static void Add(string group, string key, string label, float min, float max, Func<float> get, Action<float> set, bool isInt = false)
        {
            all.Add(new Param { group = group, key = key, label = label, min = min, max = max, isInt = isInt, get = get, set = set, defaultValue = get() });
        }

        public static Param Find(string key) { foreach (var p in All) if (p.key == key) return p; return null; }

        public static bool Set(string key, float value)
        {
            var p = Find(key);
            if (p == null) return false;
            p.Value = value;
            return true;
        }

        public static void ResetToDefaults() { foreach (var p in All) p.Value = p.defaultValue; }
        public static void ResetGroup(string group) { foreach (var p in All) if (p.group == group) p.Value = p.defaultValue; }

        // ---------------------------------------------------------------- load / save
        /// Applied before the first scene loads, in every build.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void LoadOnStartup()
        {
            Build();   // captures the code defaults before anything is overridden
            ResetToDefaults();
            string json = null;
            if (Application.isEditor)
            {   // read the file directly: Resources.Load would return the stale imported copy right after a save
                if (File.Exists(EditorFilePath)) { json = File.ReadAllText(EditorFilePath); LastLoadSource = "Resources/tuning.json"; }
            }
            else
            {
                string local = Path.Combine(LanProgress.DefaultDataPath, ResourceName + ".json");
                if (Dev.Available && File.Exists(local)) { json = File.ReadAllText(local); LastLoadSource = local; }
                else { var ta = Resources.Load<TextAsset>(ResourceName); if (ta) { json = ta.text; LastLoadSource = "Resources/tuning.json"; } }
            }
            if (json != null) ApplyJson(json);
            else LastLoadSource = "code defaults";
        }

        public static int ApplyJson(string json)
        {
            var data = JsonUtility.FromJson<FileData>(json);
            int n = 0;
            if (data?.values != null)
                foreach (var e in data.values) if (Set(e.key, e.value)) n++;
            return n;
        }

        public static string ToJson()
        {
            var data = new FileData();
            foreach (var p in All) if (p.Changed) data.values.Add(new Entry { key = p.key, value = p.get() });
            return JsonUtility.ToJson(data, true);
        }

        public static void SaveTo(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, ToJson());
        }

        public static void LoadFrom(string path)
        {
            ResetToDefaults();
            if (File.Exists(path)) ApplyJson(File.ReadAllText(path));
        }

        /// Save where the next start-up will read it: the project's Resources file in the editor
        /// (so it ships with the game), the device's persistent data in a development build.
        public static string Save()
        {
            string path = Application.isEditor ? EditorFilePath : Path.Combine(LanProgress.DefaultDataPath, ResourceName + ".json");
            SaveTo(path);
#if UNITY_EDITOR
            UnityEditor.AssetDatabase.ImportAsset("Assets/_Game/Resources/" + ResourceName + ".json");
#endif
            return path;
        }

        public static int ChangedCount { get { int n = 0; foreach (var p in All) if (p.Changed) n++; return n; } }
    }
}
