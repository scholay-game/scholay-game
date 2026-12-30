#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// The worn pieces' 词条 checked one by one in a solo maze room (developer action gearfx; tools/unity do gearfx, then
    /// tools/unity console): each check wears a piece, sets up the moment (an enemy beside the hero, a hit, a kill, a
    /// fall) and measures what the 词条 should change. Lines start with [GearFx]; the last one is the tally.
    public sealed partial class GearFxCheck : MonoBehaviour
    {
        public static bool Running { get; private set; }
        // a run stopped by leaving play mode never reaches its end: start each play mode clear (no domain reload in between)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Clear() { Running = Done = false; Report = ""; }
        /// The last run's lines and tally, for the batch run (GearPlaytest).
        public static string Report = "";
        public static bool Done { get; private set; }
        int pass, fail;
        readonly StringBuilder fails = new StringBuilder();

        public static bool Start(LevelDirector level)
        {
            if (Running || !level || !level.Player || level.Player.Gear == null) return false;
            // a solo maze room, as the refusal says (DevApi gearfx): the camp has gear too, but no 示波器 and no maze, and
            // the maze checks fell over there (12-21: 「GearFxCheck 偶尔抖」 was this, a run started from the camp)
            if (!level.SoloCampaign || !CampaignState.Current.UsesMaze || CampaignState.Current.restingAtCamp || !MazeMiniMap.Shown) return false;
            var go = new GameObject("GearFxCheck");
            go.AddComponent<GearFxCheck>().StartCoroutine(go.GetComponent<GearFxCheck>().Run(level));
            return true;
        }

        void Check(bool ok, string what)
        {
            if (ok) pass++; else { fail++; fails.Append(" · ").Append(what); }
            Report += $"{(ok ? "PASS" : "FAIL")} {what}\n";
            Debug.Log($"[GearFx] {(ok ? "PASS" : "FAIL")} {what}");
        }

        LevelDirector level;
        PlayerController Hero => level.Player;
        GearBag Bag => Hero.Gear;

        void Clean()
        {
            DevMode.KillAll();
            Bag.Clear();
            Hero.TickGearNow();
        }

        /// A chapter's set pieces, those without a hook on the bullets first (an element or the trigger would change what the
        /// set's own checks read).
        static List<string> Outfit(int chapter, int n) =>
            DesignData.Current.gear.items.Where(i => i.type == "set" && i.chapter == chapter && !i.hold)
                .OrderBy(i => i.hooks != null && i.hooks.Any(h => BulletHooks.Contains(h.key)) ? 1 : 0).Take(n).Select(i => i.id).ToList();
        static readonly string[] BulletHooks = { "fire", "ice", "shock", "trigger" };

        void WearSet(int chapter, int n = 3) { foreach (var id in Outfit(chapter, n)) Wear(id); }

        void Wear(string id)
        {
            var item = DesignData.Current.Item(id);
            Bag.Add(item, Hero.Def.id, "检查");
            Hero.TickGearNow();
        }

        Enemy Spawn(string prefix, float ahead)
        {
            EnemyDef def = null;
            foreach (var d in Campaign.AllEnemies()) if (d.prefix == prefix) { def = d; break; }
            float x = Mathf.Clamp(Hero.Body.x + Hero.Facing * ahead, LevelDirector.PlayerMinX + 1f, LevelDirector.PlayerMaxX - 1f);
            return level.SpawnCampaignEnemy(def, x, Hero.Body.depth);
        }

        HitEvent Strike(Enemy foe, int damage, HitType type = HitType.Light, bool finisher = false, DamageSource source = DamageSource.Weapon)
            => DamageSystem.Deal(new DamagePacket
            {
                attacker = Hero, owner = Hero, source = source, min = damage, max = damage, noCrit = true, procCoef = 1f,
                reaction = new HitInfo { type = type, dirX = Hero.Facing, knock = 2f, meleeFinisher = finisher },
            }, foe);

        static void SetFx(string id, string key, float value)
        {
            foreach (var k in DesignData.Current.Item(id).fx) if (k.key == key) { k.value = value; return; }
        }

        IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        IEnumerator Run(LevelDirector lvl)
        {
            Running = true;
            SoloCompanion.StandStill = true;   // the companions broke off the swings and sleeps these checks time
            PlayerController.PassiveOffInProbe = true;   // a kill's follower would hit the targets with elements of its own
            level = lvl;
            bool god = Dev.God;
            Dev.SetGod(true);   // the enemies' swings land on nothing while their wind-ups are timed
            yield return Frames(2);

            // the wind-up flash comes WindupFlashLead before the strike, for a grunt and an elite alike
            Clean(); yield return Frames(2);
            Enemy foe;
            foreach (var prefix in new[] { "twintether", "shieldmech" })
            {
                foe = Spawn(prefix, .9f);
                if (foe) foe.maxHp = foe.hp = 100000;   // nothing about the room kills it before it swings
                int flashes = foe ? foe.WindupFlashes : 0;
                for (float t = 0; t < 8f && foe && foe.WindupFlashes == flashes; t += Time.deltaTime) yield return null;
                float came = foe ? foe.WindupFlashCameAt : -1f;
                Check(foe && foe.WindupFlashes > flashes && Mathf.Abs(came - Enemy.WindupFlashLead) < .03f,
                    $"起手：{(foe && foe.isElite ? "精英" : "小怪")} {prefix} 闪光在出手前 {came:0.00} 秒（应为 {Enemy.WindupFlashLead:0.00}）");
                Clean(); yield return Frames(2);
            }

            // 麻醉针: a hit puts it to sleep for a second
            Clean(); Wear("gift.5");
            foe = Spawn("shieldmech", 2f);
            yield return Frames(3);
            int bubbles = SleepBubble.Shown;
            Strike(foe, 1);
            yield return new WaitForSeconds(.7f);
            Check(foe && foe.State == EnemyState.Stun && SleepBubble.Shown > bubbles && Object.FindAnyObjectByType<SleepBubble>(),
                $"麻醉针：命中 0.7 秒后还在昏睡，头上是睡眠气泡、不出字（{(foe ? foe.State.ToString() : "无")}）");

            // 议长法袍 (chance raised to 100 for the check): knocked down, it gives up
            Clean(); Wear("boss.5.议长法袍");
            SetFx("boss.5.议长法袍", "chance", 100);
            foe = Spawn("shieldmech", 2f);
            yield return Frames(3);
            Strike(foe, 1, HitType.Launch);
            yield return new WaitForSeconds(2.5f);   // knocked into the air, it falls before it is counted out
            Check(!foe || !foe.Living, "议长法袍：被击倒的小怪当场认输");
            SetFx("boss.5.议长法袍", "chance", 30);

            // 石像护腕 and 白大褂: what the hero takes
            Dev.SetGod(false);
            Clean(); Wear("boss.6.石像护腕");
            yield return new WaitForSeconds(.5f);
            int hp = Hero.Hp;
            Hero.ApplyDamage(20, new HitInfo { type = HitType.Light, dirX = 1f }, null);
            Check(hp - Hero.Hp == 15, $"石像护腕：站着挨 20 点，掉 {hp - Hero.Hp}（应为 15）");
            Clean(); Wear("gift.2");
            yield return new WaitForSeconds(1.2f);
            hp = Hero.Hp;
            Hero.ApplyDamage(20, new HitInfo { tick = true }, null);
            Check(hp - Hero.Hp == 10, $"白大褂：灼烧 20 点，掉 {hp - Hero.Hp}（应为 10）");

            // 咒茧斗篷: under 30% it cocoons
            Clean(); Wear("boss.1.咒茧斗篷");
            yield return new WaitForSeconds(1.2f);
            Hero.ApplyDamage(Mathf.Max(1, Hero.Hp - Mathf.FloorToInt(Hero.maxHp * .2f)), new HitInfo { tick = true }, null);
            Check(Hero.Invulnerable && Hero.IsAlive, $"咒茧斗篷：生命 {Hero.Hp}/{Hero.maxHp} 时结茧无敌");
            Hero.HealFraction(1f);

            // 遮光墨镜 and 庄家马甲: the hero's damage
            Clean();
            float dmg0 = Hero.Stats.Get(Stat.Damage);
            Wear("boss.2.遮光墨镜");
            yield return new WaitForSeconds(1.3f);
            Check(Hero.Stats.Get(Stat.Damage) > dmg0 * 1.25f, $"遮光墨镜：静止 1 秒后攻击 ×{Hero.Stats.Get(Stat.Damage) / dmg0:0.00}");
            Clean(); Wear("boss.2.庄家马甲");
            yield return Frames(2);   // no enemy up: no die yet (its 技艺 counts already)
            var vestFx = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.OfType<DealerVestFx>(Hero.GearFxNow));
            float as0 = Hero.Stats.Get(Stat.AttackSpeed); dmg0 = Hero.Stats.Get(Stat.Damage);
            bool waited = vestFx != null && vestFx.Roll == 0;
            foe = Spawn("shieldmech", 4f);
            yield return Frames(3);   // an enemy is up: the die is thrown
            float rolled = Hero.Stats.Get(Stat.AttackSpeed) / as0;
            Check(waited, "庄家马甲：房里没有敌人时不掷");
            Check(vestFx != null && vestFx.Roll >= 1 && vestFx.Roll <= 6 && Mathf.Abs((rolled - 1f) * as0 - (.2f + .2f * (vestFx.Roll - 1) / 5f)) < .01f
                  && Mathf.Abs(Hero.Stats.Get(Stat.Damage) - dmg0) < .001f,
                $"庄家马甲：开打掷出 {vestFx?.Roll}，攻速 ×{rolled:0.00}，攻击没变");
            vestFx?.Throw(1); float one = Hero.Stats.Get(Stat.AttackSpeed) / as0;
            vestFx?.Throw(6); float six = Hero.Stats.Get(Stat.AttackSpeed) / as0;
            vestFx?.RoomStart(); float next = Hero.Stats.Get(Stat.AttackSpeed) / as0;
            Check(Mathf.Abs((one - 1f) * as0 - .2f) < .01f && Mathf.Abs((six - 1f) * as0 - .4f) < .01f && Mathf.Abs(next - 1f) < .01f,
                $"庄家马甲：掷 1 攻速 +{(one - 1f) * as0:0.00}、掷 6 +{(six - 1f) * as0:0.00}（和技艺的攻速相加），到下一房回到 ×{next:0.00}");

            Dev.SetGod(false);
            // 复眼护目镜: a kill sends a bug at the next one
            Clean(); Wear("boss.1.复眼护目镜");
            var a = Spawn("shieldmech", 2.5f); var b = Spawn("shieldmech", 3.5f);
            yield return Frames(3);
            int bhp = b.hp;
            Strike(a, 99999);
            yield return new WaitForSeconds(.6f);
            Check(b && b.hp < bhp, $"复眼护目镜：击杀放出的小虫咬了旁边那只（{bhp} → {(b ? b.hp : 0)}）");

            // 金怀表: one slow second as the fight starts
            Clean(); Wear("devil.2");
            foe = Spawn("shieldmech", 4f);
            yield return Frames(3);
            float slow = Time.timeScale;
            yield return new WaitForSecondsRealtime(1.4f);
            Check(slow < .5f && Mathf.Approximately(Time.timeScale, Dev.BaseTimeScale), $"金怀表：子弹时间 {slow:0.00}，一秒后回到 {Time.timeScale:0.00}");

            // 能量饮料 and 赎罪券: max health, and standing up once
            Clean();
            int full = Hero.maxHp;
            Wear("devil.1");
            Check(Hero.maxHp < full, $"能量饮料：生命上限 {full} → {Hero.maxHp}（另有体能加成）");
            Clean(); Wear("devil.6");
            Hero.ApplyDamage(Hero.Hp, new HitInfo { tick = true }, null);
            Check(Hero.IsAlive && Hero.Hp > 0, $"赎罪券：倒地立刻站起（{Hero.Hp}/{Hero.maxHp}）");

            Dev.SetGod(true);
            Hero.ClearFollowers();
            yield return AmmoChecks();
            yield return ShotChecks();
            yield return MazeChecks();
            yield return TierChecks();
            yield return ModChecks();
            yield return WiringChecks();
            yield return NewRuleChecks();
            yield return NewPieceChecks();
            yield return MoveSchoolChecks();
            AllLive();
            Lines();
            Dev.SetGod(god);
            Debug.Log($"[GearFx] {pass} passed, {fail} failed{fails}");
            Report += $"{pass} passed, {fail} failed\nSTATUS OK\n";
            Running = false;
            Done = true;
            SoloCompanion.StandStill = false;
            PlayerController.PassiveOffInProbe = false;
            Destroy(gameObject);
        }
    }
}
#endif
