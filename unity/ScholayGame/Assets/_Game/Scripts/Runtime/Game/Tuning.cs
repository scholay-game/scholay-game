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
            Add(G, "study.coreGate", "第一个中级要先学满六个初始招（1 = 要，0 = 不要；主创 12-21）", 0f, 1f, () => RunSkillGrowth.CoreGateOn, v => RunSkillGrowth.CoreGateOn = v >= .5f ? 1f : 0f);
            Add(G, "growth.knee", "派别成长的拐点（L 到这个数时长到一半）", 1f, 60f, () => SchoolGrowth.Knee, v => SchoolGrowth.Knee = v);
            Add(G, "run.interludeHeal", "打完首领进幕间，回血到最大生命的几成（已经更高的不变；主创 12-21 整局难度 E）", 0f, 1f, () => LevelDirector.InterludeHeal, v => LevelDirector.InterludeHeal = v);
            Add(G, "reload.move", "换弹时移速（走速的倍数）", 0f, 1.2f, () => PlayerController.ReloadMoveFactor, v => PlayerController.ReloadMoveFactor = v);
            Add(G, "hit.blur", "命中模糊强度（0 = 关）", 0f, 2f, () => GameFeel.BlurStrength, v => GameFeel.BlurStrength = v);
            Add(G, "hit.blurSeconds", "命中模糊时长（秒）", 0.05f, 0.6f, () => GameFeel.BlurSeconds, v => GameFeel.BlurSeconds = v);
            Add(G, "run.delay", "按住多久开始跑（秒）", 0f, 0.8f, () => PlayerController.RunDelay, v => PlayerController.RunDelay = v);
            Add(G, "run.skid", "跑动松手滑停（秒，0 = 立停）", 0f, 0.3f, () => PlayerController.SkidSeconds, v => PlayerController.SkidSeconds = v);
            Add(G, "touch.flick", "手机短滑：滑出多远算（毫米）", 1.5f, 10f, () => TouchPad.FlickMillimetres, v => TouchPad.FlickMillimetres = v);
            Add(G, "touch.flickSeconds", "手机短滑：按下多久以内算（秒）", .1f, .5f, () => TouchPad.FlickSeconds, v => TouchPad.FlickSeconds = v);
            Add(G, "touch.flickAngle", "手机短滑：方向最多偏多少度", 15f, 60f, () => TouchPad.FlickAngle, v => TouchPad.FlickAngle = v);
            Add(G, "haptic.Tick", "手机震动：滑到一格（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.TickPower, v => Haptics.TickPower = v);
            Add(G, "haptic.Hit", "手机震动：打中（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.HitPower, v => Haptics.HitPower = v);
            Add(G, "haptic.Deny", "手机震动：放不出（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.DenyPower, v => Haptics.DenyPower = v);
            Add(G, "haptic.Full", "手机震动：蓄满（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.FullPower, v => Haptics.FullPower = v);
            Add(G, "haptic.Heavy", "手机震动：重招（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.HeavyPower, v => Haptics.HeavyPower = v);
            Add(G, "haptic.Quake", "手机震动：首领砸地（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.QuakePower, v => Haptics.QuakePower = v);
            Add(G, "haptic.Catch", "手机震动：接招（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.CatchPower, v => Haptics.CatchPower = v);
            Add(G, "haptic.Hurt", "手机震动：挨打（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.HurtPower, v => Haptics.HurtPower = v);
            Add(G, "haptic.HurtBig", "手机震动：挨重打（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.HurtBigPower, v => Haptics.HurtBigPower = v);
            Add(G, "haptic.BossDown", "手机震动：打倒首领（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.BossDownPower, v => Haptics.BossDownPower = v);
            Add(G, "haptic.Down", "手机震动：倒下（倍数，0 = 不震）", 0f, 1.5f, () => Haptics.DownPower, v => Haptics.DownPower = v);
            Add(G, "jump.speed", "起跳速度", 5f, 14f, () => PlayerController.JumpSpeed, v => PlayerController.JumpSpeed = v);
            Add(G, "jump.gravity", "跳跃上升重力", 12f, 60f, () => PlayerController.JumpGravity, v => PlayerController.JumpGravity = v);
            Add(G, "jump.fall", "跳跃下落重力（上升的倍数）", 1f, 3f, () => PlayerController.JumpFallGravity, v => PlayerController.JumpFallGravity = v);
            Add(G, "jump.apexSpeed", "顶点悬停：竖直速度低于多少", 0f, 4f, () => PlayerController.ApexHangSpeed, v => PlayerController.ApexHangSpeed = v);
            Add(G, "jump.apexGravity", "顶点悬停：重力倍数", 0.2f, 1f, () => PlayerController.ApexHangGravity, v => PlayerController.ApexHangGravity = v);
            Add(G, "jump.buffer", "起跳缓冲（秒）", 0f, 0.25f, () => PlayerController.JumpBufferSeconds, v => PlayerController.JumpBufferSeconds = v);
            Add(G, "rhino.raze.near", "牛犀犀蓄力：刚亮第一格时那一段的近端（离脚多远）", 0f, 6f, () => RhinoBatSpark.RazeNear, v => RhinoBatSpark.RazeNear = v);
            Add(G, "rhino.raze.far", "牛犀犀蓄力：蓄满时那一段的远端（离脚多远）", 3f, 14f, () => RhinoBatSpark.RazeFar, v => RhinoBatSpark.RazeFar = v);
            Add(G, "rhino.raze.band", "牛犀犀蓄力：每一段前后多宽", 1f, 6f, () => RhinoBatSpark.RazeBand, v => RhinoBatSpark.RazeBand = v);
            Add(G, "rhino.raze.foot", "牛犀犀蓄力：扇面在脚下的半宽（景深）", 0f, 2f, () => RhinoBatSpark.RazeFoot, v => RhinoBatSpark.RazeFoot = v);
            Add(G, "rhino.raze.open", "牛犀犀蓄力：扇面每往前 1 格半宽加多少", 0f, 0.6f, () => RhinoBatSpark.RazeOpen, v => RhinoBatSpark.RazeOpen = v);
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
            Add(G, "dodge.extra", "翻滚中再按可接几次（默认 0：不能二次翻滚）", 0f, 3f, () => PlayerController.ExtraRolls, v => PlayerController.ExtraRolls = Mathf.RoundToInt(v), true);
            Add(G, "melee.windup", "近战起手（秒）", 0.05f, 0.3f, () => PlayerController.MeleeWindup, v => PlayerController.MeleeWindup = v);
            Add(G, "melee.hold", "近战命中定格（秒）", 0f, 0.35f, () => PlayerController.MeleeImpactHold, v => PlayerController.MeleeImpactHold = v);
            Add(G, "melee.reachBonus", "近战范围加成（试成长用，特效跟着变大）", 0f, 2f, () => PlayerController.MeleeReachBonus, v => PlayerController.MeleeReachBonus = v);
            Add(G, "input.chord", "组合键 J+L、K+L 窗口（秒）", 0.03f, 0.2f, () => PlayerController.ChordWindow, v => PlayerController.ChordWindow = v);
            Add(G, "input.apex", "空格+L：最高点前后各（秒）", 0.03f, 0.3f, () => PlayerController.ApexWindow, v => PlayerController.ApexWindow = v);
            Add(G, "evade.min", "空中 L 规避：点按也至少保持（秒）", 0f, 1f, () => PlayerController.EvadeMinSeconds, v => PlayerController.EvadeMinSeconds = v);
            Add(G, "evade.max", "空中 L 规避：按住最长（秒）", 0.5f, 10f, () => PlayerController.EvadeMaxSeconds, v => PlayerController.EvadeMaxSeconds = v);
            Add(G, "evade.cooldown", "空中 L 规避：结束后再等（秒）", 0f, 10f, () => PlayerController.EvadeCooldown, v => PlayerController.EvadeCooldown = v);
            Add(G, "evade.burrowSpeed", "空中 L 规避：地下移动速度", 0f, 10f, () => PlayerController.EvadeBurrowSpeed, v => PlayerController.EvadeBurrowSpeed = v);
            Add(G, "input.holdK", "按住 K 多久算长按（秒）", 0.1f, 0.6f, () => PlayerController.HoldMeleeSeconds, v => PlayerController.HoldMeleeSeconds = v);
            Add(G, "input.catch", "接招：摆好架势后精准窗口（秒）", 0.05f, 0.4f, () => PlayerController.CatchWindow, v => PlayerController.CatchWindow = v);
            Add(G, "input.catchCut", "接招：硬扛减伤比例", 0f, 0.9f, () => PlayerController.CatchCut, v => PlayerController.CatchCut = v);
            Add(G, "input.passive", "被动：击杀小怪多一个随从的概率", 0f, 1f, () => PlayerController.PassiveChance, v => PlayerController.PassiveChance = v);

            const string Camp = "camp";
            Add(Camp, "scope.price1", "示波器升到 1 级要几个肖莱币（族长）", 0f, 1000f, () => ScopeUpgrade.Price1, v => ScopeUpgrade.Price1 = Mathf.RoundToInt(v), true);
            Add(Camp, "scope.price2", "示波器升到 2 级要几个肖莱币（族长）", 0f, 1000f, () => ScopeUpgrade.Price2, v => ScopeUpgrade.Price2 = Mathf.RoundToInt(v), true);
            Add(Camp, "scope.price3", "示波器升到 3 级要几个肖莱币（族长）", 0f, 1000f, () => ScopeUpgrade.Price3, v => ScopeUpgrade.Price3 = Mathf.RoundToInt(v), true);

            const string E = "enemy";
            Add(E, "enemy.hp", "小怪血量", 20f, 600f, () => Enemy.TunedHp, v => Enemy.TunedHp = Mathf.RoundToInt(v), true);
            Add(E, "boss.baseline", "Boss 共同底线（主创 12-21 整局难度 C：取消韧性破防、压制期 + 大破绽、加权选招和假动作；1 = 开，0 = 回到以前）", 0f, 1f, () => Enemy.BossBaselineOn, v => Enemy.BossBaselineOn = v >= .5f ? 1f : 0f);
            Add(E, "boss.freezeCap", "冰冻对 Boss 最多几秒", 0f, 2f, () => Enemy.BossFreezeCap, v => Enemy.BossFreezeCap = v);
            Add(E, "boss.controlGap", "同一个 Boss 两次冰冻至少隔几秒", 0f, 20f, () => Enemy.BossControlGap, v => Enemy.BossControlGap = v);
            Add(E, "boss.breakerBonus", "破防类招打 Boss 的伤害倍数（崩天拳、咏春寸拳最后一下、暗杀）", 1f, 3f, () => Enemy.BreakerBonus, v => Enemy.BreakerBonus = v);
            Add(E, "boss.pressureAt1", "第一段压制期：Boss 血量降到几成时开始", 0f, 1f, () => Enemy.PressureAt1, v => Enemy.PressureAt1 = v);
            Add(E, "boss.pressureAt2", "第二段压制期：Boss 血量降到几成时开始", 0f, 1f, () => Enemy.PressureAt2, v => Enemy.PressureAt2 = v);
            Add(E, "boss.pressureSeconds", "压制期几秒（只能躲）", 0f, 15f, () => Enemy.PressureSeconds, v => Enemy.PressureSeconds = v);
            Add(E, "boss.pressureTaken", "压制期里 Boss 受到的伤害倍数", 0f, 1f, () => Enemy.PressureTaken, v => Enemy.PressureTaken = v);
            Add(E, "boss.openingSeconds", "压制期后的大破绽几秒", 0f, 8f, () => Enemy.OpeningSeconds, v => Enemy.OpeningSeconds = v);
            Add(E, "boss.openingTaken", "大破绽里 Boss 受到的伤害倍数", 1f, 3f, () => Enemy.OpeningTaken, v => Enemy.OpeningTaken = v);
            Add(E, "boss.feint", "Boss 起手一半收招、换一招的机会（假动作）", 0f, 1f, () => Enemy.FeintChance, v => Enemy.FeintChance = v);
            Add(E, "enemy.speed", "小怪移速", 0.3f, 4f, () => Enemy.TunedMoveSpeed, v => Enemy.TunedMoveSpeed = v);
            Add(E, "enemy.attack", "小怪攻击力", 0f, 60f, () => Enemy.TunedAttack, v => Enemy.TunedAttack = Mathf.RoundToInt(v), true);
            // what keeps a crowd dangerous (Enemy.WindupArmor, ElitePoise, AttackSlots); 0 turns each off
            Add(E, "enemy.windupArmor", "小怪蓄力最后几秒轻击打不断（秒）", 0f, 0.42f, () => Enemy.WindupArmor, v => Enemy.WindupArmor = v);
            Add(E, "elite.poise", "精英韧性占血量的比例（下次刷出生效）", 0f, 1f, () => Enemy.ElitePoise, v => Enemy.ElitePoise = v);
            Add(E, "enemy.attackSlots", "同时朝一个英雄出手的小怪最多几只", 0f, 12f, () => Enemy.AttackSlots, v => Enemy.AttackSlots = Mathf.RoundToInt(v), true);
            // 怪物群 (Enemy.Brain.cs, 第五张清单第 17–21 条)
            Add(E, "enemy.alertRange", "小怪离英雄多远会发现他（格；0 = 半个屏幕宽）", 0f, 20f, () => Enemy.AlertRange, v => Enemy.AlertRange = v);
            Add(E, "enemy.leashRange", "小怪追出自己那片多远就走回原处（格）", 4f, 40f, () => Enemy.LeashRange, v => Enemy.LeashRange = v);
            Add(E, "enemy.arenaBatch", "锁门的房间：每隔几秒从地上出来一批（0 = 一下全出来）", 0f, 3f, () => LevelDirector.ArenaBatchSeconds, v => LevelDirector.ArenaBatchSeconds = v);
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
            Add("gorilla", "buck.cone", "火铳散射角（上下，度）", 0f, 35f, () => CharacterDef.Roster[1].coneDeg, v => CharacterDef.Roster[1].coneDeg = v);
            Add("gorilla", "buck.pellets", "火铳弹丸数", 3f, 16f, () => CharacterDef.Roster[1].pellets, v => CharacterDef.Roster[1].pellets = Mathf.RoundToInt(v), true);
            Add("giraffe", "yami.respawn", "随从复活（秒）", 0.5f, 20f, () => YamiKit.RespawnSeconds, v => YamiKit.RespawnSeconds = v);
            Add(G, "ammo.blast.radius", "子弹词条 · 爆炸：半径（基础，再加每级的）", 0.2f, 3f, () => AmmoTuning.BlastRadius, v => AmmoTuning.BlastRadius = v);
            Add(G, "ammo.blast.radiusLv", "子弹词条 · 爆炸：每级加半径", 0f, 1f, () => AmmoTuning.BlastRadiusPerLevel, v => AmmoTuning.BlastRadiusPerLevel = v);
            Add(G, "ammo.blast.damage", "子弹词条 · 爆炸：伤害（子弹伤害的倍数，基础）", 0f, 2f, () => AmmoTuning.BlastDamage, v => AmmoTuning.BlastDamage = v);
            Add(G, "ammo.blast.damageLv", "子弹词条 · 爆炸：每级加伤害倍数", 0f, 1f, () => AmmoTuning.BlastDamagePerLevel, v => AmmoTuning.BlastDamagePerLevel = v);
            Add(G, "ammo.blast.meleeRadius", "子弹词条 · 近战终结爆炸：半径（基础，每级加爆炸词条的每级半径）", 0.2f, 3f, () => AmmoTuning.MeleeBlastRadius, v => AmmoTuning.MeleeBlastRadius = v);
            Add(G, "ammo.blast.meleeDamage", "子弹词条 · 近战终结爆炸：伤害（挥击伤害的倍数，基础，每级加爆炸词条的每级倍数）", 0f, 2f, () => AmmoTuning.MeleeBlastDamage, v => AmmoTuning.MeleeBlastDamage = v);
            Add(G, "ammo.split.damage", "子弹词条 · 分裂：每颗小弹伤害（子弹伤害的倍数，基础）", 0f, 1.5f, () => AmmoTuning.SplitDamage, v => AmmoTuning.SplitDamage = v);
            Add(G, "ammo.split.damageLv", "子弹词条 · 分裂：每级加伤害倍数", 0f, 1f, () => AmmoTuning.SplitDamagePerLevel, v => AmmoTuning.SplitDamagePerLevel = v);
            Add(G, "ammo.split.range", "子弹词条 · 分裂：小弹射程（原射程的倍数）", 0.1f, 1.5f, () => AmmoTuning.SplitRange, v => AmmoTuning.SplitRange = v);
            Add(G, "ammo.split.spread", "子弹词条 · 分裂：小弹斜飞快慢", 0f, 4f, () => AmmoTuning.SplitSpread, v => AmmoTuning.SplitSpread = v);
            Add(G, "ammo.homing.range", "子弹词条 · 追踪：找目标的距离", 1f, 15f, () => AmmoTuning.HomingRange, v => AmmoTuning.HomingRange = v);
            Add(G, "ammo.homing.turn", "子弹词条 · 追踪：转向快慢（基础，再加每级的）", 1f, 40f, () => AmmoTuning.HomingTurn, v => AmmoTuning.HomingTurn = v);
            Add(G, "ammo.homing.turnLv", "子弹词条 · 追踪：每级加转向", 0f, 20f, () => AmmoTuning.HomingTurnPerLevel, v => AmmoTuning.HomingTurnPerLevel = v);
            Add(G, "ammo.bounce.range", "子弹词条 · 反弹：找下一个的距离", 1f, 12f, () => AmmoTuning.BounceRange, v => AmmoTuning.BounceRange = v);
            Add(G, "ammo.wave.reach", "子弹词条 · 近战终结穿透：剑气飞多远", 1f, 14f, () => AmmoTuning.WaveReach, v => AmmoTuning.WaveReach = v);
            Add(G, "ammo.wave.speed", "子弹词条 · 近战终结穿透：剑气速度", 4f, 30f, () => AmmoTuning.WaveSpeed, v => AmmoTuning.WaveSpeed = v);
            Add(G, "ammo.wave.damage", "子弹词条 · 近战终结穿透：剑气伤害（挥击伤害的倍数）", 0f, 2f, () => AmmoTuning.WaveDamage, v => AmmoTuning.WaveDamage = v);
            Add(G, "ammo.trigger.single", "子弹属性 · 触发：雅美、热烈每多攒一枪加的机会（再乘属性总等级）", 0f, 0.2f, () => AmmoTuning.StepSingle, v => AmmoTuning.StepSingle = v);
            Add(G, "ammo.trigger.spread", "子弹属性 · 触发：牛犀犀、巴克每多攒一枪加的机会（再乘属性总等级）", 0f, 0.3f, () => AmmoTuning.StepSpread, v => AmmoTuning.StepSpread = v);
            Add(G, "ammo.trigger.run", "子弹属性 · 触发：雅美、热烈一次连着几发（含触发那发）", 1f, 10f, () => AmmoTuning.RunShots, v => AmmoTuning.RunShots = Mathf.RoundToInt(v), true);
            Add(G, "ammo.trigger.hit.rhino", "子弹属性 · 触发：牛犀犀那一棒的伤害乘几", 1f, 4f, () => AmmoTuning.SpreadHitRhino, v => AmmoTuning.SpreadHitRhino = v);
            Add(G, "ammo.trigger.hit.gorilla", "子弹属性 · 触发：巴克那一枪的伤害乘几", 1f, 4f, () => AmmoTuning.SpreadHitGorilla, v => AmmoTuning.SpreadHitGorilla = v);
            Add(G, "ammo.charge.rolls", "子弹属性 · 蓄力：触发机会算几次", 1f, 8f, () => AmmoTuning.ChargeRolls, v => AmmoTuning.ChargeRolls = Mathf.RoundToInt(v), true);
            Add(G, "ammo.charge.merge", "子弹属性 · 连发期间蓄力：剩下的每发加多少等级（倍数）", 0f, 2f, () => AmmoTuning.MergePerShot, v => AmmoTuning.MergePerShot = v);
            Add(G, "ammo.heavy.scale", "子弹词条 · 合成的一颗：弹体放大", 1f, 2.5f, () => AmmoTuning.HeavyScale, v => AmmoTuning.HeavyScale = v);
            Add(G, "ammo.cap", "子弹词条 · 场上子弹上限（到了不再分裂）", 20f, 400f, () => AmmoTuning.AliveCap, v => AmmoTuning.AliveCap = Mathf.RoundToInt(v), true);
            // 第 7 阶段房间线 (group rooms). Written out here, one Add a line, so the design desk reads them (game-read.js)
            const string Rooms = "rooms";
            Add(Rooms, "challenge.time", "挑战房·限时：几秒内清完", 20f, 240f, () => ChallengeRules.TimeLimit, v => ChallengeRules.TimeLimit = v);
            Add(Rooms, "challenge.guardDrain", "挑战房·守仪器：一只怪贴着它每秒弄坏多少（整台 = 1）", 0f, 0.3f, () => ChallengeRules.GuardDrain, v => ChallengeRules.GuardDrain = v);
            Add(Rooms, "challenge.guardReach", "挑战房·守仪器：横向多近算贴着", 0.5f, 4f, () => ChallengeRules.GuardReachX, v => ChallengeRules.GuardReachX = v);
            Add(Rooms, "challenge.guardDepth", "挑战房·守仪器：纵深多近算贴着", 0.2f, 2f, () => ChallengeRules.GuardReachDepth, v => ChallengeRules.GuardReachDepth = v);
            Add(Rooms, "fun.fishPrice", "钓鱼：第一竿几经费", 0f, 30f, () => FunFishing.Price, v => FunFishing.Price = Mathf.RoundToInt(v), true);
            Add(Rooms, "fun.fishPriceStep", "钓鱼：每隔几竿贵多少", 0f, 10f, () => FunFishing.PriceStep, v => FunFishing.PriceStep = Mathf.RoundToInt(v), true);
            Add(Rooms, "fun.fishPriceEvery", "钓鱼：隔几竿贵一次", 1f, 10f, () => FunFishing.PriceEvery, v => FunFishing.PriceEvery = Mathf.RoundToInt(v), true);
            var sizes = new[] { "杂鱼", "好鱼", "大鱼", "怪鱼", "鱼王" };
            for (int k = 0; k < sizes.Length; k++)
            {
                int i = k;
                Add(Rooms, "fun.fishShare" + i, $"钓鱼·{sizes[i]}：出现的份额", 0f, 1f, () => FunFishing.Share[i], v => FunFishing.Share[i] = v);
                Add(Rooms, "fun.fishPay" + i, $"钓鱼·{sizes[i]}：捡起来几经费", 0f, 300f, () => FunFishing.Pay[i], v => FunFishing.Pay[i] = Mathf.RoundToInt(v), true);
                Add(Rooms, "fun.fishKindsMin" + i, $"钓鱼·{sizes[i]}：最少会几种走法", 1f, 99f, () => FishReelRules.KindsMin[i], v => FishReelRules.KindsMin[i] = Mathf.RoundToInt(v), true);
                Add(Rooms, "fun.fishKindsMax" + i, $"钓鱼·{sizes[i]}：最多会几种走法", 1f, 99f, () => FishReelRules.KindsMax[i], v => FishReelRules.KindsMax[i] = Mathf.RoundToInt(v), true);
                Add(Rooms, "fun.fishChangeMin" + i, $"钓鱼·{sizes[i]}：最快几秒变一次招", 0f, 10f, () => FishReelRules.ChangeMin[i], v => FishReelRules.ChangeMin[i] = v);
                Add(Rooms, "fun.fishChangeMax" + i, $"钓鱼·{sizes[i]}：最慢几秒变一次招（0 = 不变）", 0f, 10f, () => FishReelRules.ChangeMax[i], v => FishReelRules.ChangeMax[i] = v);
                Add(Rooms, "fun.fishStraight" + i, $"钓鱼·{sizes[i]}：同一个方向最多游几秒（0 = 不管；有数就每次变招都要看得出来）", 0f, 5f, () => FishReelRules.Straight[i], v => FishReelRules.Straight[i] = v);
                Add(Rooms, "fun.fishSlip" + i, $"钓鱼·{sizes[i]}：没罩住时进度掉多快（1 = 照总数）", .1f, 3f, () => FishReelRules.Slip[i], v => FishReelRules.Slip[i] = v);
                Add(Rooms, "fun.fishSpeed" + i, $"钓鱼·{sizes[i]}：游多快（杂鱼 = 1）", .2f, 6f, () => FishReelRules.Speed[i], v => FishReelRules.Speed[i] = v);
            }
            Add(Rooms, "fun.fishPerfect", "钓鱼：全程没脱开，经费多几成", 0f, 2f, () => FunFishing.PerfectMore, v => FunFishing.PerfectMore = v);
            Add(Rooms, "fun.fishShows", "钓鱼：怪鱼、鱼王变招时不掉头就得快或慢几倍", 1f, 4f, () => FishReelRules.Shows, v => FishReelRules.Shows = v);
            Add(Rooms, "fun.fishWindow", "钓鱼：真咬后几秒内按 K 算提中", .1f, 3f, () => FishReelRules.Window, v => FishReelRules.Window = v);
            Add(Rooms, "fun.fishNibblesMin", "钓鱼：最少几次虚惊", 0f, 5f, () => FishReelRules.NibblesMin, v => FishReelRules.NibblesMin = Mathf.RoundToInt(v), true);
            Add(Rooms, "fun.fishNibblesMax", "钓鱼：最多几次虚惊", 0f, 5f, () => FishReelRules.NibblesMax, v => FishReelRules.NibblesMax = Mathf.RoundToInt(v), true);
            Add(Rooms, "fun.fishWaitMin", "钓鱼：最快几秒咬钩", 0.5f, 6f, () => FishReelRules.WaitMin, v => FishReelRules.WaitMin = v);
            Add(Rooms, "fun.fishWaitMax", "钓鱼：最慢几秒咬钩", 1f, 15f, () => FishReelRules.WaitMax, v => FishReelRules.WaitMax = v);
            Add(Rooms, "fun.fishDeaf", "钓鱼：按 K 甩竿后几秒不认 K", 0f, 1f, () => FishReelRules.Deaf, v => FishReelRules.Deaf = v);
            Add(Rooms, "fun.reelBar", "滑块：活塞长（整槽 = 1）", .1f, .6f, () => FishReelRules.Bar, v => FishReelRules.Bar = v);
            Add(Rooms, "fun.reelLift", "滑块：按住时往上的加速度", .2f, 8f, () => FishReelRules.Lift, v => FishReelRules.Lift = v);
            Add(Rooms, "fun.reelGravity", "滑块：松开时往下的加速度", .2f, 8f, () => FishReelRules.Gravity, v => FishReelRules.Gravity = v);
            Add(Rooms, "fun.reelDrag", "滑块：速度自己慢下来多快（越小惯性越大）", 0f, 6f, () => FishReelRules.Drag, v => FishReelRules.Drag = v);
            Add(Rooms, "fun.reelBounce", "滑块：落到底弹回几成速度", 0f, .9f, () => FishReelRules.Bounce, v => FishReelRules.Bounce = v);
            Add(Rooms, "fun.reelStart", "滑块：数值从几成开始", .05f, .9f, () => FishReelRules.Start, v => FishReelRules.Start = v);
            Add(Rooms, "fun.reelGain", "滑块：鱼在活塞里，每秒涨多少", .02f, 1.5f, () => FishReelRules.Gain, v => FishReelRules.Gain = v);
            Add(Rooms, "fun.reelLoss", "滑块：鱼在活塞外，每秒掉多少", .02f, 1.5f, () => FishReelRules.Loss, v => FishReelRules.Loss = v);
            Add(Rooms, "fun.reelCruise", "滑块：杂鱼平均每秒游多远（整槽 = 1），别的鱼按它翻倍", .02f, 1f, () => FishReelRules.Cruise, v => FishReelRules.Cruise = v);
            Add(Rooms, "fun.reelFastest", "滑块：再快的鱼每秒最多游多远", .3f, 5f, () => FishReelRules.Fastest, v => FishReelRules.Fastest = v);
            Add(Rooms, "fun.reelSpeedOff", "滑块：变招时速度差几成", 0f, .8f, () => FishReelRules.SpeedOff, v => FishReelRules.SpeedOff = v);
            Add(Rooms, "fun.reelSwingOff", "滑块：变招时幅度差几成", 0f, .8f, () => FishReelRules.SwingOff, v => FishReelRules.SwingOff = v);
            Add(Rooms, "fun.reelFlip", "滑块：变招时上下颠倒的几率", 0f, 1f, () => FishReelRules.Flip, v => FishReelRules.Flip = v);
            Add(Rooms, "fun.reelHome", "滑块：鱼王变招时回到自己那套的几率", 0f, 1f, () => FishReelRules.Home, v => FishReelRules.Home = v);
            Add(Rooms, "fun.fishChest", "宝物：一竿出现的几率", 0f, 1f, () => FunFishing.ChestChance, v => FunFishing.ChestChance = v);
            Add(Rooms, "fun.fishChestSeconds", "宝物：要盖住几秒", .2f, 5f, () => FishReelRules.ChestSeconds, v => FishReelRules.ChestSeconds = v);
            Add(Rooms, "fun.skinnerCost", "趣味房·斯金纳箱：砸一次垫子几经费", 0f, 10f, () => FunSkinner.Cost, v => FunSkinner.Cost = Mathf.RoundToInt(v), true);
            Add(Rooms, "fun.skinnerGood", "趣味房·斯金纳箱：出货时是好货（挑战房的箱子）的几率", 0f, 1f, () => FunSkinner.GoodChance, v => FunSkinner.GoodChance = v);
            Add(Rooms, "fun.skinnerJunkPiece", "趣味房·斯金纳箱：垃圾货是白色散件（不是经费）的几率", 0f, 1f, () => FunSkinner.JunkPiece, v => FunSkinner.JunkPiece = v);
            Add(Rooms, "fun.skinnerFundsMin", "趣味房·斯金纳箱：垃圾货最少几经费", 0f, 10f, () => FunSkinner.JunkFundsMin, v => FunSkinner.JunkFundsMin = Mathf.RoundToInt(v), true);
            Add(Rooms, "fun.skinnerFundsMax", "趣味房·斯金纳箱：垃圾货最多几经费", 0f, 10f, () => FunSkinner.JunkFundsMax, v => FunSkinner.JunkFundsMax = Mathf.RoundToInt(v), true);
            Add(Rooms, "fun.skinnerPayMax", "趣味房·斯金纳箱：每人在一间里最多出几次货（之后都不出）", 1f, 50f, () => FunSkinner.PayMax, v => FunSkinner.PayMax = Mathf.RoundToInt(v), true);
            Add(Rooms, "fun.skinnerFixed", "趣味房·斯金纳箱：定时的小屋，离上次出货几秒后再砸才出", 5f, 60f, () => FunSkinner.FixedSeconds, v => FunSkinner.FixedSeconds = v);
            Add(Rooms, "fun.skinnerVarMin", "趣味房·斯金纳箱：变时的小屋，最短几秒", 2f, 60f, () => FunSkinner.VariableMin, v => FunSkinner.VariableMin = v);
            Add(Rooms, "fun.skinnerVarMax", "趣味房·斯金纳箱：变时的小屋，最长几秒", 5f, 90f, () => FunSkinner.VariableMax, v => FunSkinner.VariableMax = v);
            Add(Rooms, "fun.trolleySeconds", "趣味房·电车难题：有人走到闸边以后几秒开车", 3f, 30f, () => FunTrolley.Countdown, v => FunTrolley.Countdown = v);
            Add(Rooms, "fun.trolleyNear", "趣味房·电车难题：走到闸跟前多近（横向）开始倒数", 1.5f, 8f, () => FunTrolley.NearX, v => FunTrolley.NearX = v);
            Add(Rooms, "fun.trolleySpeed", "趣味房·电车难题：电车每秒走多远", 3f, 20f, () => FunTrolley.Speed, v => FunTrolley.Speed = v);
            Add(Rooms, "fun.trolleyFunds", "趣味房·电车难题：直道上一堆经费是多少", 0f, 50f, () => FunTrolley.Funds, v => FunTrolley.Funds = Mathf.RoundToInt(v), true);
            Add(Rooms, "fun.dbShare", "趣味房·D.B. 柜台：付一次是几成血上限（血只剩 1 时押血上限）", 0.01f, 0.25f, () => FunCounter.PayShare, v => FunCounter.PayShare = v);
            Add(Rooms, "fun.dbLockMax", "趣味房·D.B. 柜台：一局最多押几成血上限", 0f, 0.9f, () => FunCounter.LockMax, v => FunCounter.LockMax = v);
            Add(Rooms, "fun.mendelCost", "趣味房·孟德尔锻台：开炉杂交一次几经费", 0f, 50f, () => FunMendel.Cost, v => FunMendel.Cost = Mathf.RoundToInt(v), true);
            Add(Rooms, "fun.tableBet", "趣味房·三门牌桌：押几经费", 0f, 50f, () => FunTable.Bet, v => FunTable.Bet = Mathf.RoundToInt(v), true);
            Add(Rooms, "supply.pale", "补给房·浅色那瓶回多少血（满血的比例）", 0f, 1f, () => SupplyRoom.HealPale, v => SupplyRoom.HealPale = v);
            Add(Rooms, "supply.mid", "补给房·中间浓度（等渗）那瓶回多少血", 0f, 1f, () => SupplyRoom.HealMid, v => SupplyRoom.HealMid = v);
            Add(Rooms, "supply.dark", "补给房·太浓那瓶扣多少血（不会扣到 0）", 0f, 0.5f, () => SupplyRoom.HurtDark, v => SupplyRoom.HurtDark = v);
            Add(Rooms, "pupil.roomsMin", "笼中小动物·每章最少几间战斗房有笼子", 0f, 6f, () => CagedPupils.RoomsMin, v => CagedPupils.RoomsMin = Mathf.RoundToInt(v), true);
            Add(Rooms, "pupil.roomsMax", "笼中小动物·每章最多几间战斗房有笼子", 0f, 6f, () => CagedPupils.RoomsMax, v => CagedPupils.RoomsMax = Mathf.RoundToInt(v), true);
            Add(Rooms, "pupil.perRoom", "笼中小动物·一间房几只", 0f, 2f, () => CagedPupils.PerRoom, v => CagedPupils.PerRoom = Mathf.RoundToInt(v), true);
            Add(Rooms, "pupil.fromChapter", "笼中小动物·从第几章起有", 1f, 6f, () => CagedPupils.FromChapter, v => CagedPupils.FromChapter = Mathf.RoundToInt(v), true);
            Add(Rooms, "pupil.toChapter", "笼中小动物·到第几章为止", 1f, 6f, () => CagedPupils.ToChapter, v => CagedPupils.ToChapter = Mathf.RoundToInt(v), true);
            Add(Rooms, "pupil.hits", "笼中小动物·笼子打几下碎", 1f, 10f, () => CagedPupils.Hits, v => CagedPupils.Hits = Mathf.RoundToInt(v), true);
            Add(Rooms, "pupil.speed", "笼中小动物·逃跑每秒多远", 1f, 10f, () => CagedPupils.RunSpeed, v => CagedPupils.RunSpeed = v);
            Add(Rooms, "pupil.flee", "笼中小动物·怪物离多近开始跑", 1f, 12f, () => CagedPupils.FleeRange, v => CagedPupils.FleeRange = v);
            Add(Rooms, "pupil.common", "笼中小动物·给的物品是白色的份数", 0f, 100f, () => CagedPupils.Common, v => CagedPupils.Common = v);
            Add(Rooms, "pupil.elite", "笼中小动物·给的物品是绿色的份数", 0f, 100f, () => CagedPupils.Elite, v => CagedPupils.Elite = v);
            Add(Rooms, "pupil.epic", "笼中小动物·给的物品是紫色的份数", 0f, 100f, () => CagedPupils.Epic, v => CagedPupils.Epic = v);
            Add(Rooms, "pupil.legend", "笼中小动物·给的物品是橙色的份数", 0f, 100f, () => CagedPupils.Legend, v => CagedPupils.Legend = v);
            Add(Rooms, "trap.hit", "机关房·挨一下扣多少血（满血的比例，不会扣到 0）", 0f, 0.5f, () => ChestTraps.Hit, v => ChestTraps.Hit = v);
            Add(Rooms, "trap.grace", "机关房·挨一下之后几秒内不再挨", 0.2f, 3f, () => ChestTraps.Grace, v => ChestTraps.Grace = v);
            Add(Rooms, "trap.burn", "散热风道·格栅烫一下扣多少血（满血的比例）", 0f, 0.3f, () => ChestTraps.Burn, v => ChestTraps.Burn = v);
            Add(Rooms, "trap.burnEvery", "散热风道·站在格栅上隔几秒烫一下", 0.2f, 2f, () => ChestTraps.BurnEvery, v => ChestTraps.BurnEvery = v);
            Add(Rooms, "trap.windLift", "散热风道·风口把人往上吹的初速", 6f, 16f, () => TrapWind.LiftUp, v => TrapWind.LiftUp = v);
            Add(Rooms, "trap.windBeyond", "散热风道·落在格栅外多远", 0.5f, 3f, () => TrapWind.Beyond, v => TrapWind.Beyond = v);
            Add(Rooms, "trap.eelCalm", "电鳗池·电鳗平静几秒", 0.5f, 5f, () => TrapEels.Calm, v => TrapEels.Calm = v);
            Add(Rooms, "trap.eelWarn", "电鳗池·电鳗发亮（预警）几秒", 0.2f, 3f, () => TrapEels.Warn, v => TrapEels.Warn = v);
            Add(Rooms, "trap.eelLive", "电鳗池·水里带电几秒", 0.1f, 2f, () => TrapEels.Live, v => TrapEels.Live = v);
            Add(Rooms, "trap.turn", "旋转台·转速（弧度每秒）", 0.1f, 2f, () => TrapTurntable.Turn, v => TrapTurntable.Turn = v);
            Add(Rooms, "trap.throw", "旋转台·往外甩的力度（每秒，乘离中心的距离）", 0f, 1.5f, () => TrapTurntable.Throw, v => TrapTurntable.Throw = v);
            Add(Rooms, "trap.gap", "旋转台·电栏缺口的半角（度）", 10f, 45f, () => TrapTurntable.GapHalf, v => TrapTurntable.GapHalf = v);
            Add(Rooms, "trap.laserOff", "激光走廊·接通以后激光几秒熄灭", 0f, 5f, () => TrapLasers.OffAfter, v => TrapLasers.OffAfter = v);

            foreach (var d in CharacterDef.Roster)
            {
                var c = d;
                string g = c.id;
                Add(g, c.id + ".growth.start", "普攻（J、K）开局倍率，只有投入对应派才往上长", 0.2f, 1.5f, () => c.growthStart, v => c.growthStart = v);
                Add(g, c.id + ".growth.gain", "派别成长：技能等级合计 L 时倍率 1 + gain·L/(L+knee)", 0f, 4f, () => c.growthGain, v => c.growthGain = v);
                Add(g, c.id + ".fireInterval", "射击间隔（秒）", 0.05f, 1.5f, () => c.fireInterval, v => c.fireInterval = v);
                Add(g, c.id + ".chargeSeconds", "长按 J 蓄满（秒）", 0.3f, 4f, () => c.chargeSeconds, v => c.chargeSeconds = v);
                Add(g, c.id + ".chargeRest", "蓄力弹放完，隔几秒才能再蓄", 0f, 4f, () => c.chargeRest, v => c.chargeRest = v);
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
