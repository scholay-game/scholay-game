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
            Add(G, "jump.gravity", "重力", 12f, 45f, () => PlayerController.Gravity, v => PlayerController.Gravity = v);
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

            const string E = "enemy";
            Add(E, "enemy.hp", "小怪血量", 20f, 600f, () => Enemy.TunedHp, v => Enemy.TunedHp = Mathf.RoundToInt(v), true);
            Add(E, "enemy.speed", "小怪移速", 0.3f, 4f, () => Enemy.TunedMoveSpeed, v => Enemy.TunedMoveSpeed = v);
            Add(E, "enemy.attack", "小怪攻击力", 0f, 60f, () => Enemy.TunedAttack, v => Enemy.TunedAttack = Mathf.RoundToInt(v), true);
            Add(E, "endless.count", "无尽刷怪：同屏数量", 1f, 20f, () => LevelDirector.EndlessCount, v => LevelDirector.EndlessCount = Mathf.RoundToInt(v), true);
            Add(E, "endless.interval", "无尽刷怪：间隔（秒）", 0.2f, 5f, () => LevelDirector.EndlessInterval, v => LevelDirector.EndlessInterval = v);
            Add(E, "boss.hp", "Boss 血量（下次召唤生效）", 300f, 10000f, () => LevelDirector.BossHp, v => LevelDirector.BossHp = Mathf.RoundToInt(v), true);
            Add(E, "enemy.bounty", "击杀经费", 0f, 100f, () => Enemy.TunedBounty, v => Enemy.TunedBounty = Mathf.RoundToInt(v), true);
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
