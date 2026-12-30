#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// How much each hero's J deals with bullet attributes of a given total level (developer action ammodamage, v = seconds a
    /// row, k = one hero id or nothing; "gorilla,3,3" = with 3 as its shot's damage multiplier, only the rows of total level 3): every hero taps J at three enemies that are held where they stand, with the levels
    /// put in by hand, and the hp they lost is counted, burns and blasts included. One [AmmoDamage] line a row.
    public sealed class AmmoMeasure : MonoBehaviour
    {
        public static bool Running { get; private set; }
        const float Speed = 2f;

        static readonly (string name, (AmmoAffix, int)[] levels)[] Rows =
        {
            ("无", new (AmmoAffix, int)[0]),
            ("1 火1", new[] { (AmmoAffix.Fire, 1) }),
            ("1 电1", new[] { (AmmoAffix.Shock, 1) }),
            ("1 爆炸1", new[] { (AmmoAffix.Explode, 1) }),
            ("3 火3", new[] { (AmmoAffix.Fire, 3) }),
            ("3 火2电1", new[] { (AmmoAffix.Fire, 2), (AmmoAffix.Shock, 1) }),
            ("3 火2爆炸1", new[] { (AmmoAffix.Fire, 2), (AmmoAffix.Explode, 1) }),
            ("6 火6", new[] { (AmmoAffix.Fire, 6) }),
            ("6 火4电2", new[] { (AmmoAffix.Fire, 4), (AmmoAffix.Shock, 2) }),
            ("6 火4爆炸2", new[] { (AmmoAffix.Fire, 4), (AmmoAffix.Explode, 2) }),
        };

        internal static bool Start(LevelDirector level, string hero, float seconds)
        {
            if (Running || !level || !level.Player || level.Player.Gear == null) return false;
            var m = new GameObject("AmmoMeasure").AddComponent<AmmoMeasure>();
            m.level = level;
            var asked = (hero ?? "").Split(',');
            hero = asked[0];
            if (asked.Length > 1 && float.TryParse(asked[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float by)) m.hit = by;
            if (asked.Length > 2) m.total = asked[2];
            if (hero == "vest") { hero = asked.Length > 1 ? asked[1] : ""; m.hit = 0f; m.total = null; m.vest = true; }   // k=vest[,hero]: 庄家马甲 before and after
            if (hero == "rate") { hero = asked.Length > 1 ? asked[1] : ""; m.hit = 0f; m.total = null; m.rate = true; }   // k=rate[,hero]: plain J at attack speed ×1, ×1.3, ×1.6
            m.StartCoroutine(m.Run(hero, seconds > 5f ? seconds : 40f));
            return true;
        }

        LevelDirector level;
        float stand;
        float hit;         // 0: as tuned
        string total;      // null: every row
        bool rate;         // the rows are attack speeds, not bullet attributes
        bool vest;         // the rows are 庄家马甲: none, the old one (技艺 8 points as 老工匠的围裙; 巴克 also its reload die, one half
                           // 攻速 +20% and one half 攻击 +20%: +10% each), the new one (智力 8 points) thrown 1 and thrown 6
        static readonly float[] Speeds = { 1f, 1.3f, 1.6f };
        readonly object speedToken = new object();
        PlayerController Hero => level.Player;
        readonly List<(Enemy foe, float x, float depth)> foes = new();

        void LateUpdate()
        {
            foreach (var (foe, x, depth) in foes) if (foe) { foe.Body.x = x; foe.Body.depth = depth; }
            if (foes.Count > 0 && Hero) Hero.Body.x = stand;   // the recoil would walk 巴克 out of range in a long row
        }

        IEnumerator Run(string only, float seconds)
        {
            Running = true;
            SoloCompanion.StandStill = true;
            bool god = Dev.God;
            float rhino = AmmoTuning.SpreadHitRhino, gorilla = AmmoTuning.SpreadHitGorilla;
            if (hit > 0f) AmmoTuning.SpreadHitRhino = AmmoTuning.SpreadHitGorilla = hit;
            Dev.SetGod(true);
            Time.timeScale = Speed;
            float middle = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            for (int c = 0; c < 4; c++)
            {
                if (!string.IsNullOrEmpty(only) && CharacterDef.Roster[c].id != only) continue;
                DevMode.KillAll();
                foes.Clear();
                for (float t = 0; t < 2f && Hero.State != PlayerState.Free; t += Time.deltaTime) yield return null;
                for (float t = 0; t < 5f && Hero.CharIndex != c; t += .25f)
                {   // refused while the last hero is still busy
                    CharacterSelection.TryDeveloperSwitch(c, out _);
                    yield return new WaitForSeconds(.25f);
                }
                if (Hero.CharIndex != c) { Debug.LogError($"[AmmoDamage] could not switch to {CharacterDef.Roster[c].displayName}"); continue; }
                for (int i = 0; i < 5; i++) yield return null;
                Hero.Gear.Clear();
                Hero.TickGearNow();
                float plain = 0f;
                var rows = new List<(string, (AmmoAffix, int)[], float)>();
                if (vest) foreach (var (n, code) in new[] { ("不穿", 0f), ("旧马甲", 1f), ("新马甲 掷 1", 2f), ("新马甲 掷 6", 3f) }) rows.Add((n, new (AmmoAffix, int)[0], -code - 1f));
                else if (rate) foreach (var s in Speeds) rows.Add(($"攻速 ×{s:0.0}", new (AmmoAffix, int)[0], s));
                else foreach (var (n, l) in Rows) rows.Add((n, l, 1f));
                foreach (var (name, levels, speed) in rows)
                {
                    Hero.Stats.RemoveSource(speedToken);
                    if (speed < 0f)
                    {
                        int code = Mathf.RoundToInt(-speed - 1f);
                        Hero.Gear.Clear();
                        if (code == 1) Hero.Gear.Add(DesignData.Current.Item("stat.老工匠的围裙"), Hero.Def.id, "检查", "legend");
                        if (code >= 2) Hero.Gear.Add(DesignData.Current.Item("boss.2.庄家马甲"), Hero.Def.id, "检查", "legend");
                        Hero.TickGearNow();
                        yield return null;
                        if (code == 1 && Hero.Def.id == "gorilla") Hero.Stats.Add(new[] { StatMod.Pct(Stat.AttackSpeed, .1f), StatMod.Pct(Stat.Damage, .1f) }, speedToken);
                        foreach (var fx in Hero.GearFxNow) if (fx is DealerVestFx d) d.Throw(code == 2 ? 1 : 6);
                    }
                    else if (speed != 1f) Hero.Stats.Add(StatMod.Pct(Stat.AttackSpeed, speed - 1f), speedToken);
                    if (total != null && levels.Length > 0 && !name.StartsWith(total)) continue;
                    DevMode.KillAll();
                    foes.Clear();
                    Hero.Body.x = stand = middle - 3f;
                    if (Hero.Facing < 0f) Hero.Face(1f);
                    Hero.Rounds.Dev.Clear();
                    foreach (var (a, l) in levels) Hero.Rounds.Dev[a] = l;
                    Hero.Rounds.Reset();
                    yield return new WaitForSeconds(1f);
                    Put(3f, 0f); Put(4.1f, .15f); Put(3.6f, -.45f);
                    yield return new WaitForSeconds(.3f);
                    Random.InitState(20261220);
                    long before = Hp();
                    byHit = byElement = byStatus = byEffect = 0; hits = 0;
                    CombatEvents.Hit += Count;
                    float from = Time.time;
                    int shots = 0;
                    while (Time.time < from + seconds)
                    {
                        int spawned = Hero.ShotsFired;
                        if (Hero.State == PlayerState.Free) { Hero.QueueRangedEdge(true); yield return null; Hero.QueueRangedEdge(false); }
                        yield return null;
                        shots += Hero.ShotsFired - spawned;
                    }
                    yield return new WaitForSeconds(3.5f);   // the last burns
                    CombatEvents.Hit -= Count;
                    float each = (before - Hp()) / seconds;
                    if (levels.Length == 0 && plain <= 0f) plain = each;
                    Debug.Log($"[AmmoDamage] {Hero.Def.displayName}\t{name}\t{each:0.0}/秒\t{(plain > 0f ? each / plain : 0f):0.00} 倍\t{shots / seconds:0.00} 枪/秒\t普通弹 {byHit / seconds:0.0} 属性弹 {byElement / seconds:0.0} 灼烧 {byStatus / seconds:0.0} 爆发 {byEffect / seconds:0.0}\t命中 {hits} 次 速度 {Time.timeScale}");
                }
                Hero.Rounds.Dev.Clear(); Hero.Rounds.Reset();
                Hero.Stats.RemoveSource(speedToken);
                if (vest) { Hero.Gear.Clear(); Hero.TickGearNow(); }
            }
            foes.Clear();
            DevMode.KillAll();
            Time.timeScale = Dev.BaseTimeScale;
            Dev.SetGod(god);
            AmmoTuning.SpreadHitRhino = rhino; AmmoTuning.SpreadHitGorilla = gorilla;
            SoloCompanion.StandStill = false;
            Running = false;
            Debug.Log("[AmmoDamage] done");
            Destroy(gameObject);
        }

        long byHit, byElement, byStatus, byEffect; int hits;
        void Count(HitEvent e)
        {
            hits++;
            if (e.source == DamageSource.Status) byStatus += e.damage;
            else if (e.source == DamageSource.Effect) byEffect += e.damage;
            else if (e.element != Element.None) byElement += e.damage;
            else byHit += e.damage;
        }

        long Hp() { long n = 0; foreach (var (foe, _, _) in foes) if (foe) n += foe.hp; return n; }

        void Put(float ahead, float aside)
        {
            EnemyDef def = null;
            foreach (var d in Campaign.AllEnemies()) if (d.prefix == "shieldmech") { def = d; break; }
            var foe = level.SpawnCampaignEnemy(def, Hero.Body.x + ahead, Hero.Body.depth + aside);
            foe.maxHp = foe.hp = 1000000;
            foes.Add((foe, foe.Body.x, foe.Body.depth));
        }
    }
}
#endif
