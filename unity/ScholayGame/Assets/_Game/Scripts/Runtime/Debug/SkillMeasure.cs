#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ScholayGame
{
    /// What each move of a hero's main school deals by itself at levels 1, 3 and 5 (developer action skilldamage, k = one hero
    /// id or nothing): no gear, school growth off, enemies that never flinch and are held where they stand. For every move the
    /// best of a few distances is taken. One [SkillDamage] line a row, tab separated.
    public sealed partial class SkillMeasure : MonoBehaviour
    {
        public static bool Running { get; private set; }
        static readonly float[] Distances = { 1.2f, 2.2f, 3.6f };
        static readonly string[] Stages = { "core", "a", "b", "ult" };
        LevelDirector level;
        PlayerController Hero => level.Player;
        readonly List<(Enemy foe, float x, float depth)> foes = new();
        float stand, depth;

        internal static bool Start(LevelDirector level, string hero)
        {
            if (Running || !level || !level.Player || level.Player.Gear == null || level.Player.RunGrowth == null) return false;
            var m = new GameObject("SkillMeasure").AddComponent<SkillMeasure>();
            m.level = level;
            m.StartCoroutine(m.Run(hero));
            return true;
        }

        void OnDestroy() { Running = false; Time.captureDeltaTime = 0f; UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1; }   // play mode left half way: the next one may start

        void LateUpdate() { foreach (var (foe, x, d) in foes) if (foe) { foe.Body.x = x; foe.Body.depth = d; } }

        struct Result { public long total; public float cycle, busy, linger; public int hits; public bool cast; }

        string foePrefix = "shieldmech";

        /// k = hero:rest (every move of the other schools, Lv 1), hero:r0-r5 (one route, Lv 1, 3 and 5; r11 = route 1, its middle A alone), hero:extra (followers, the charge core, rotations), hero:follower (them alone), hero:j, gorilla:loader and gorilla:loader5 (J with 竖笛's loader and without, Lv 1 and 5),
        /// rhino:ride (SkillMeasure.Rides)
        IEnumerator Run(string only)
        {
            string mode = "";
            if (only != null && only.Contains(":")) { mode = only.Split(':')[1]; only = only.Split(':')[0]; }
            Running = true;
            SoloCompanion.StandStill = true;
            bool god = Dev.God, dev = DeveloperSkillAccess.DevCast;
            Dev.SetGod(true);
            DeveloperSkillAccess.DevCast = false;   // with it the cats and dogs always come three
            Time.timeScale = 2f;
            stand = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f - 2f;
            for (int c = 0; c < 4; c++)
            {
                var def = CharacterDef.Roster[c];
                if (!string.IsNullOrEmpty(only) && def.id != only) continue;
                Clear();
                for (float t = 0; t < 8f && Hero.CharIndex != c; t += .25f) { CharacterSelection.TryDeveloperSwitch(c, out _); yield return new WaitForSeconds(.25f); }
                if (Hero.CharIndex != c) { Debug.LogError("[SkillDamage] could not switch to " + def.id); continue; }
                yield return new WaitForSeconds(.5f);
                Hero.Gear.Clear(); Hero.TickGearNow();
                depth = Hero.Body.depth;
                Debug.Log($"[SkillDamage] {def.id}: run skills {Hero.UsesRunSkills}, all skills {Hero.AllGuideSkills}");
                float start = def.growthStart, gain = def.growthGain;
                def.growthStart = 1f; def.growthGain = 0f;
                var r = new Result[1];
                int one = mode.Length is 2 or 3 && mode[0] == 'r' && char.IsDigit(mode[1]) ? mode[1] - '0' : -1;
                int just = one >= 0 && mode.Length == 3 && char.IsDigit(mode[2]) ? mode[2] - '0' : -1;
                if (mode != "" && one < 0)
                {
                    if (mode == "rest") yield return Rest(def, r);
                    else if (mode == "extra") yield return Extra(def, r);
                    else if (mode == "follower") yield return Extra(def, r, true);
                    else if (mode is "loader" or "loader5") yield return Loader(def, r, mode == "loader5" ? 5 : 1);
                    else if (mode is "pace" or "pacerecord") yield return Paces(def, mode == "pacerecord");
                    else if (mode == "pacetable") yield return PaceTable(def);
                    else if (mode == "gatling") yield return GatlingByRange();
                    else if (mode.StartsWith("forms")) yield return Forms(mode);   // 雅美's forms, ten seconds each way (SkillMeasure.Forms)
                    else if (mode.StartsWith("ride")) yield return Rides(def, r, mode);   // ride, or one style's: ride0-ride4 (held enemies only)
                    else yield return Swings(def, r);
                    def.growthStart = start; def.growthGain = gain;
                    continue;
                }
                if (one < 0) foreach (var (name, key, far) in new[] { ("普攻J", 'J', 2.2f), ("普攻J", 'J', 3.6f), ("普攻K", 'K', 1.2f), ("蓄力J", 'H', 2.2f), ("蓄力J", 'H', 3.6f) })
                    foreach (int n in new[] { 1, 3 })
                    {
                        yield return Plain(key, far, n, r);
                        Debug.Log($"[SkillDamage]\t{def.id}\t{name}\t0\t{n}\t{far}\t-\t{r[0].total}\t{r[0].cycle:0.00}\t{r[0].cycle:0.00}\t0\t{r[0].hits}");
                    }
                int school = def.id == "giraffe" ? 1 : def.id == "zebra" ? 0 : 2;
                for (int route = one < 0 ? school * 2 : one; route < (one < 0 ? school * 2 + 2 : one + 1); route++)
                    for (int stage = 0; stage < 4; stage++)
                    {
                        if (just >= 0 && stage != just) continue;
                        string id = PracticeSkillBook.GuideId(def.id, route, stage);
                        var keys = one >= 0 && mode.Length == 2 ? KeysOf(def.id, route) : route == 0 && def.id == "zebra" ? stage == 3 ? new[] { 'K', 'J', 'B' } : new[] { 'K', 'J' } : new[] { route == 2 ? 'J' : 'K' };
                        foreach (int n in new[] { 1, 3 })
                        {
                            float best = 0f; char bestKey = keys[0]; long most = -1; string tried = "";
                            foreach (char key in keys)
                                foreach (float far in Distances)
                                {
                                    yield return Cast(id, route, stage, 1, key, far, n, r);
                                    tried += $" {key}{far}:{r[0].total}";
                                    if (r[0].total > most) { most = r[0].total; best = far; bestKey = key; }
                                }
                            foreach (int lv in new[] { 1, 3, 5 })
                            {
                                yield return Cast(id, route, stage, lv, bestKey, best, n, r);
                                var x = r[0];
                                Debug.Log($"[SkillDamage]\t{def.id}\t{id}\t{lv}\t{n}\t{best}\t{bestKey}\t{x.total}\t{x.cycle:0.00}\t{x.busy:0.00}\t{x.linger:0.00}\t{x.hits}\t{(x.cast ? "" : "没放出")}{(lv == 1 ? tried : "")}");
                            }
                        }
                    }
                def.growthStart = start; def.growthGain = gain;
            }
            Clear();
            Time.timeScale = Dev.BaseTimeScale;
            Dev.SetGod(god);
            DeveloperSkillAccess.DevCast = dev;
            SoloCompanion.StandStill = false;
            Running = false;
            Debug.Log("[SkillDamage] done");
            Destroy(gameObject);
        }

        static int MainSchool(string id) => id == "giraffe" ? 1 : id == "zebra" ? 0 : 2;

        static char[] KeysOf(string hero, int route) => route == 0 ? new[] { 'K', 'J' } : new[] { route is 2 or 3 ? 'J' : 'K' };

        void Row(string hero, string name, int lv, int n, float far, string key, Result x, string note = "") =>
            Debug.Log($"[SkillDamage]\t{hero}\t{name}\t{lv}\t{n}\t{far}\t{key}\t{x.total}\t{x.cycle:0.00}\t{x.busy:0.00}\t{x.linger:0.00}\t{x.hits}\t{(x.cast ? "" : "没放出")}{note}");

        /// The schools that are not the hero's main one: every move at Lv 1, the best of the distances.
        IEnumerator Rest(CharacterDef def, Result[] r)
        {
            int main = MainSchool(def.id);
            for (int route = 0; route < 6; route++)
            {
                if (route / 2 == main) continue;
                for (int stage = 0; stage < 4; stage++)
                {
                    string id = PracticeSkillBook.GuideId(def.id, route, stage);
                    foreach (int n in new[] { 1, 3 })
                    {
                        Result best = default; float at = 0f; char with = '-'; string tried = "";
                        foreach (char key in KeysOf(def.id, route))
                            foreach (float far in Distances)
                            {
                                yield return Cast(id, route, stage, 1, key, far, n, r);
                                tried += $" {key}{far}:{r[0].total}/{r[0].cycle:0.0}";
                                if (with == '-' || r[0].total > best.total) { best = r[0]; at = far; with = key; }
                            }
                        Row(def.id, id, 1, n, at, with.ToString(), best, tried);
                    }
                }
            }
        }

        void Learn(int route, int lv, bool all = true, int only = 0)
        {
            var g = Growth();
            System.Array.Clear(g.levels, 0, g.levels.Length);
            g.order?.Clear();
            for (int s = 0; s < 4; s++) if (all || s == only) g.levels[RunSkillGrowth.Node(route, s)] = lv;
        }

        IEnumerator Extra(CharacterDef def, Result[] r, bool followersOnly = false)
        {
            // one follower of the summon core: its 6 seconds and its blast
            foreach (int lv in new[] { 1, 3, 5 })
                foreach (int n in new[] { 1, 3 })
                {
                    Learn(1, lv, false);
                    yield return Setup(2.2f, n);
                    Learn(1, lv, false);
                    long before = Hp(); hits = 0; CombatEvents.Hit += Count;
                    float from = Time.time;
                    bool made = Hero.AddFollower(null);
                    while (Time.time < from + 9f) yield return null;
                    CombatEvents.Hit -= Count;
                    Row(def.id, "一只随从", lv, n, 2.2f, "-", new Result { total = before - Hp(), cycle = SkillRules.FollowerSeconds, linger = 9f, hits = hits, cast = made });
                    Hero.ClearFollowers();
                }
            if (followersOnly) yield break;
            // 长按 J with its core learned
            foreach (int lv in new[] { 1, 3, 5 })
                foreach (int n in new[] { 1, 3 })
                {
                    Result best = default; float at = 0f;
                    foreach (float far in new[] { 2.2f, 3.6f, 5f })
                    {
                        Learn(3, lv, false);
                        yield return Plain('H', far, n, r);
                        if (at == 0f || r[0].total > best.total) { best = r[0]; at = far; }
                    }
                    Row(def.id, PracticeSkillBook.GuideId(def.id, 3, 0), lv, n, at, "H", best);
                }
            // a school played for 60 s: whichever of its three big moves is ready goes out; with and without J in between
            int main = MainSchool(def.id);
            foreach (int route in new[] { main * 2, main * 2 + 1 })
                foreach (int lv in new[] { 1 })
                    foreach (int n in new[] { 1, 3 })
                        foreach (bool plain in new[] { false, true })
                        {
                            yield return Rotation(def, route, lv, n, plain, null, r);
                            Row(def.id, "一轮·" + PracticeSkillBook.GuideId(def.id, route, 0).Replace(".core", "") + (plain ? "+平射" : ""), lv, n, 2.2f, "-", r[0], used);
                        }
            if (def.id != "zebra") yield break;
            // one form only, again and again; and the summons with and without the gate
            foreach (var (route, set, name) in new[] { (0, new[] { 1 }, "只开土"), (0, new[] { 2 }, "只开火"), (0, new[] { 3 }, "只开木"), (1, new[] { 1, 2 }, "猫狗不开门"), (1, new[] { 1, 2, 3 }, "猫狗开门") })
                foreach (int lv in new[] { 1 })
                    foreach (int n in new[] { 1, 3 })
                    {
                        yield return Rotation(def, route, lv, n, false, set, r);
                        Row(def.id, "一轮·" + name, lv, n, 2.2f, "-", r[0], used);
                    }
        }

        string used;
        const float RotationSeconds = 60f;

        IEnumerator Rotation(CharacterDef def, int route, int lv, int n, bool plain, int[] set, Result[] result)
        {
            // what is still out from the last one leaves first
            Learn(route, lv);
            yield return new WaitForSeconds(16f);
            float far = route == 0 ? 2.2f : route >= 4 ? 1.2f : 2.2f;
            yield return Setup(far, n);
            Learn(route, lv);
            var moves = new List<(Skill skill, int stage)>();
            foreach (int s in set ?? new[] { 1, 2, 3 })
            {
                string id = PracticeSkillBook.GuideId(def.id, route, s);
                var skill = Hero.Kit is YamiKit yami ? yami.TestSkill(id) : Hero.Kit?.PracticeSkill(id);
                if (skill != null && !skill.passive) { skill.ReadyAt = 0f; moves.Add((skill, s)); }
            }
            // the gate takes back what is out, so the cats and dogs go first
            if (route != 1) moves.Reverse();
            var casts = new int[4];
            long before = Hp(); hits = 0; CombatEvents.Hit += Count;
            float from = Time.time, busy = 0f, next = 0f;
            bool down = false; int casting = 0;
            while (Time.time < from + RotationSeconds)
            {
                bool on = Hero.Supply != null || Hero.TimedForm != null;
                bool free = !on && Hero.State == PlayerState.Free && Hero.CastingSkill == null;
                if (!free) busy += Time.deltaTime;
                bool cast = false;
                if (free && Time.time >= next)
                    foreach (var (skill, stage) in moves)
                        if (!skill.WaitingForEnd && Time.time >= skill.ReadyAt && Hero.UseSkillForTest(skill)) { casts[stage]++; casting = stage; next = Time.time + .15f; cast = true; break; }
                // 热烈's stone and lava forms fight with K, every other form and supply of these routes with J
                bool fists = on && (route >= 4 || route == 0 && def.id == "zebra" && casting < 3);
                bool shoot = on ? !fists : plain;
                if (cast || !shoot) { if (down) { down = false; Hero.QueueRangedEdge(false); } }
                else { down = !down && (on || Hero.State == PlayerState.Free); Hero.QueueRangedEdge(down); }
                if (fists) Hero.autoMeleePress = true;
                if (Mathf.Abs(Hero.Body.x - stand) > 1.5f && Hero.State == PlayerState.Free) { Hero.Body.x = stand; Hero.Body.depth = depth; if (Hero.Facing < 0f) Hero.Face(1f); }
                yield return null;
            }
            Hero.QueueRangedEdge(false);
            CombatEvents.Hit -= Count;
            used = $"放了 {casts[1]}/{casts[2]}/{casts[3]}";
            result[0] = new Result { total = before - Hp(), cycle = RotationSeconds, busy = busy, linger = RotationSeconds, hits = hits, cast = true };
        }

        /// 20 s of J on one enemy that stands still: without 竖笛's loader, the 20 s from blowing it, and the next 20 s with him
        /// already there (he stays until he is called again or the room is left). In real time: the trigger is pulled frame by frame.
        IEnumerator Loader(CharacterDef def, Result[] r, int lv)
        {
            string id = PracticeSkillBook.GuideId(def.id, 1, 1);
            var fumbo = ((BuckKit)Hero.Kit).Combat;
            foreach (float far in new[] { 2.2f, 3.6f })
                for (int round = 0; round < 3; round++)
                    foreach (string part in new[] { "不带装弹手", "吹笛起 20 秒", "他已在场 20 秒" })
                    {
                        bool blow = part[0] == '吹', first = part[0] == '不';
                        if (first || blow)
                        {
                            Learn(1, lv);
                            fumbo.ResetFumbo();
                            Time.timeScale = 1f;
                            yield return Setup(far, 1);
                            Learn(1, lv);
                            ((int[])typeof(PlayerController).GetField("ammo", Any).GetValue(Hero))[Hero.CharIndex] = Hero.Def.ammo;
                            Random.InitState(20261222 + round);
                        }
                        var skill = Hero.Kit.PracticeSkill(id);
                        long before = Hp();
                        hits = 0; CombatEvents.Hit += Count;
                        float from = Time.time;
                        int frames = 0, swaps = fumbo.RelaySwaps;
                        if (blow) skill.ReadyAt = 0f;
                        bool cast = !blow || Hero.UseSkillForTest(skill), down = false;
                        while (Time.time < from + 20f)
                        {
                            down = !down && Hero.State == PlayerState.Free;
                            Hero.QueueRangedEdge(down);
                            if (Mathf.Abs(Hero.Body.x - stand) > .3f && Hero.State == PlayerState.Free) Hero.Body.x = stand;
                            frames++;
                            yield return null;
                        }
                        Hero.QueueRangedEdge(false);
                        CombatEvents.Hit -= Count;
                        long total = before - Hp();
                        Row(def.id, part, lv, 1, far, "J", new Result { total = total, cycle = 20f, hits = hits, cast = cast }, $"每秒 {total / 20f:0.0}，递枪 {fumbo.RelaySwaps - swaps} 次，每秒 {frames / 20f:0} 帧");
                    }
            fumbo.ResetFumbo();
            Time.timeScale = 2f;
        }

        /// J by distance, on a big and a small enemy: fans a second, sparks that hit of each fan, damage a hit.
        IEnumerator Swings(CharacterDef def, Result[] r)
        {
            string small = null; float least = 99f;
            foreach (var d in Campaign.AllEnemies())
            {
                foePrefix = d.prefix;
                yield return Setup(2.2f, 1);
                var foe = foes.Count > 0 ? foes[0].foe : null;
                if (foe && !foe.isBoss && foe.bodyHeight < least) { least = foe.bodyHeight; small = d.prefix; }
            }
            foreach (string who in new[] { "shieldmech", small })
                foreach (float far in new[] { 1.2f, 2.2f, 3.6f, 5f, 7f })
                {
                    foePrefix = who;
                    int fans = RhinoBatSpark.Fans;
                    yield return Plain('J', far, 1, r);
                    fans = RhinoBatSpark.Fans - fans;
                    var foe = foes[0].foe;
                    Row(def.id, "J·" + who, 0, 1, far, "J", r[0], $"每秒 {r[0].total / 20f:0}，挥 {fans} 次，每次中 {(fans > 0 ? (float)r[0].hits / fans : 0f):0.0} 粒，高 {foe.bodyHeight:0.0} 半宽 {foe.halfWidth:0.00}");
                }
            foePrefix = "shieldmech";
        }

        void Clear() { foreach (var (foe, _, _) in foes) if (foe) foe.hp = 1; foes.Clear(); DevMode.KillAll(); }

        IEnumerator Setup(float far, int n)
        {
            Clear();
            Hero.autoFire = false;
            Hero.QueueRangedEdge(false);
            for (float t = 0; t < 4f && Hero.State != PlayerState.Free; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(.4f);
            Hero.Body.x = stand; Hero.Body.depth = depth;
            if (Hero.Facing < 0f) Hero.Face(1f);
            Put(far, 0f);
            if (n > 1) { Put(far + .9f, .15f); Put(far + .4f, -.4f); }
            yield return new WaitForSeconds(.3f);
            Hero.Body.x = stand; Hero.Body.depth = depth;
            if (Hero.Facing < 0f) Hero.Face(1f);
            Random.InitState(20261222);
        }

        /// The hero's run growth; one of its own when the game has bound none (after a developer switch).
        RunSkillGrowth own;
        RunSkillGrowth Growth()
        {
            if (Hero.RunGrowth != null) return Hero.RunGrowth;
            if (own == null || own.heroId != Hero.Def.id) { own = new RunSkillGrowth(); own.Ensure(Hero.Def.id, 1); }
            Hero.BindRunSkills(own);
            return own;
        }

        int hits;
        void Count(HitEvent e) => hits++;

        IEnumerator Cast(string id, int route, int stage, int lv, char key, float far, int n, Result[] result)
        {
            var g = Growth();
            System.Array.Clear(g.levels, 0, g.levels.Length);
            g.order?.Clear();
            g.levels[RunSkillGrowth.Node(route, stage)] = lv;
            yield return Setup(far, n);
            g = Growth();
            g.levels[RunSkillGrowth.Node(route, stage)] = lv;
            var skill = Hero.Kit is YamiKit yami ? yami.TestSkill(id) : Hero.Kit?.PracticeSkill(id);
            var r = new Result();
            if (skill == null || skill.passive) { result[0] = r; yield break; }
            if (id == "giraffe.fumbo.summon.a")
            {   // 金雕 hunts only whom her arrow has hit: one arrow first, not counted
                long whole = Hp();
                for (float t = 0f; t < 3f && Hp() == whole; t += Time.deltaTime) { Hero.QueueRangedEdge((int)(t * 4f) % 2 == 0); yield return null; }
                Hero.QueueRangedEdge(false);
                yield return new WaitForSeconds(.8f);
            }
            skill.ReadyAt = 0f;
            long before = Hp();
            hits = 0;
            CombatEvents.Hit += Count;
            float from = Time.time, busy = 0f, last = Time.time;
            r.cast = Hero.UseSkillForTest(skill);
            yield return null; yield return null;
            long hp = before;
            bool down = false;
            // until the move is over and its cooldown runs (its length is read off, not waited for), and nothing has hurt them for 2.5 s
            while (Time.time < from + 45f)
            {
                bool on = Hero.Supply != null || Hero.TimedForm != null;
                bool over = !on && !skill.WaitingForEnd && Hero.State == PlayerState.Free && Hero.CastingSkill == null;
                if (!over && (on || Hero.State != PlayerState.Free || Hero.CastingSkill != null)) busy = Time.time - from;
                if (on && key is ('J' or 'B')) { down = !down; Hero.QueueRangedEdge(down); }
                else if (down) { down = false; Hero.QueueRangedEdge(false); }
                if (on && key is ('K' or 'B')) Hero.autoMeleePress = true;
                long now = Hp();
                if (now != hp) { hp = now; last = Time.time; }
                if (over && Time.time - last > 2.5f && Time.time - from > busy + 2.5f) break;
                if (on && Mathf.Abs(Hero.Body.x - stand) > 1.5f && Hero.State == PlayerState.Free) { Hero.Body.x = stand; Hero.Body.depth = depth; if (Hero.Facing < 0f) Hero.Face(1f); }
                yield return null;
            }
            CombatEvents.Hit -= Count;
            r.total = before - Hp();
            r.busy = busy;
            r.linger = last - from;
            r.cycle = Mathf.Max(skill.ReadyAt - from, busy);
            r.hits = hits;
            result[0] = r;
        }

        IEnumerator Plain(char key, float far, int n, Result[] result)
        {
            yield return Setup(far, n);
            long before = Hp();
            hits = 0;
            CombatEvents.Hit += Count;
            float from = Time.time, pressed = 0f;
            bool down = false;
            while (Time.time < from + 20f)
            {
                if (key == 'J') { down = !down && Hero.State == PlayerState.Free; Hero.QueueRangedEdge(down); }
                else if (key == 'K') Hero.autoMeleePress = true;
                else
                {
                    if (!Hero.autoFire && Hero.State == PlayerState.Free) { Hero.autoFire = true; pressed = Time.time; }
                    else if (Hero.autoFire && Time.time - pressed > 1.2f) Hero.autoFire = false;
                }
                if (Mathf.Abs(Hero.Body.x - stand) > .3f && Hero.State == PlayerState.Free) Hero.Body.x = stand;
                yield return null;
            }
            Hero.autoFire = false; Hero.QueueRangedEdge(false);
            CombatEvents.Hit -= Count;
            result[0] = new Result { total = before - Hp(), cycle = 20f, hits = hits, cast = true };
        }

        long Hp() { long n = 0; foreach (var (foe, _, _) in foes) if (foe) n += foe.hp; return n; }

        static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        void Put(float ahead, float aside)
        {
            EnemyDef def = null;
            foreach (var d in Campaign.AllEnemies()) if (d.prefix == foePrefix) { def = d; break; }
            var foe = level.SpawnCampaignEnemy(def, stand + ahead, depth + aside);
            foe.maxHp = foe.hp = 100000000;
            typeof(Enemy).GetField("poised", Any).SetValue(foe, true);   // an elite's poise too deep to break: hits never move it
            typeof(Enemy).GetField("poiseMax", Any).SetValue(foe, 1000000000);
            typeof(Enemy).GetProperty("Poise", Any).SetValue(foe, 1000000000);
            foes.Add((foe, foe.Body.x, foe.Body.depth));
        }
    }
}
#endif
