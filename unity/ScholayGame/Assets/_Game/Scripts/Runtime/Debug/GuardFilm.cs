#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 越狱猩猩 at his door (do guardfilm k=<dir>&v=<which>, in the solo maze with 巴克). v = 0: each thing he does once, checked, and filmed when
    /// k is given: shots stopped before 巴克, a grunt's blow stopped behind him, a charge that ends on the door, a boss's that throws him back,
    /// both sides at once, the change of side, and Buck walking and running off with him. v = 3: only the grunt that has to go round
    /// the door, step by step. v = 4: 装弹手 throws the full gun up to Buck on 雅美's white giraffe and in 牛犀犀's 老爷车. v = 6: blows let go right before the door. v = 7: a boss's fists, claws and tail from in front of it, which it stops, and the stamps, leaps and beams it does not. v = 8: the same five
    /// with a grunt against the door for him to slap just as the blow comes, and whether grunts still get slapped. v = 1 / 2: 60 s of a chapter's grunts, one of them
    /// always a shooter, on a Buck who stands and shoots, with him (cast again whenever he may be) / without: blows taken and health lost. v = 5: only the boss's charge, twelve times.
    [DefaultExecutionOrder(9000)]
    internal sealed class GuardFilm : MonoBehaviour
    {
        static GuardFilm running;
        const float Depth = 2.4f;
        LevelDirector level;
        WindupFilm film;
        string directory;
        bool castWas, armed;
        int failed, lost, lastHp, packs = 900;
        PlayerController Hero => level.Player;
        static BuckFumboCompanion Guard => BuckFumboCompanion.AtTheDoor;

        internal static bool Start(LevelDirector level, string dir, int which)
        {
            if (running || !level || !level.Player || level.Player.Gear == null) return false;
            running = new GameObject("guard film").AddComponent<GuardFilm>();
            running.level = level;
            running.directory = string.IsNullOrEmpty(dir) ? null : dir;
            running.StartCoroutine(running.Run(which));
            return true;
        }

        void Say(string what) => Debug.Log($"[GuardFilm] {(film ? film.Frames : 0)} {what}");
        void Check(bool ok, string what) { if (!ok) failed++; Say((ok ? "PASS " : "FAIL ") + what); }

        void LateUpdate()
        {
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != Hero && other != mount) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
            foreach (var npc in FindObjectsByType<NpcIdle>(FindObjectsSortMode.None)) npc.gameObject.SetActive(false);
            foreach (var lift in FindObjectsByType<SkyLift>(FindObjectsSortMode.None)) lift.gameObject.SetActive(false);
            if (level.GearFloor && level.GearFloor.gameObject.activeSelf) level.GearFloor.gameObject.SetActive(false);
            if (Hero.Hp < lastHp) lost += lastHp - Hero.Hp;
            if (Hero.Hp < Hero.maxHp / 2) Hero.Heal();
            lastHp = Hero.Hp;
            if (film) rows.Add(System.FormattableString.Invariant($"{film.Frames},{(Guard ? Guard.X : Hero.X):0.00},{Camera.main.transform.position.x:0.00},{Camera.main.orthographicSize:0.00}"));   // where to look, for cutting the film
        }
        readonly List<string> rows = new();

        static void Clear()
        {
            foreach (var s in EnemyShot.All.ToArray()) if (s) Destroy(s.gameObject);
            foreach (var e in Enemy.All.ToArray()) if (e) Destroy(e.gameObject);
        }

        Enemy Put(string prefix, float x, float depth = Depth)
        {
            var e = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == prefix), x, depth, moves: 1);
            e.maxHp = e.hp = 10000000;
            e.GiveBrain(packs++, true);   // as in a room: the behaviour graph walks it
            return e;
        }

        static void Press(TestDevices devices, params Key[] keys) => InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));

        IEnumerator Call()
        {
            string id = PracticeSkillBook.GuideId(Hero.Def.id, PlayerController.SummonSlot, 2);
            var skill = Hero.Kit.PracticeSkill(id);
            for (float t = 0f; t < 25f && (skill.WaitingForEnd || Hero.State != PlayerState.Free); t += Time.deltaTime) yield return null;
            skill.ReadyAt = 0f;
            if (!Hero.UseSkillForTest(skill)) Say("FAIL not cast " + id);
            for (float t = 0f; t < 4f && !(Guard && Guard.DoorStands); t += Time.deltaTime) yield return null;
        }

        /// Until it is so, or `most` seconds.
        static IEnumerator Until(System.Func<bool> so, float most) { for (float t = 0f; t < most && !so(); t += Time.deltaTime) yield return null; }

        IEnumerator Fresh(float facing)
        {
            Clear();
            yield return Until(() => Hero.State == PlayerState.Free, 3f);
            Hero.Heal();
            Hero.Teleport((LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f, Depth, facing);
            level.SnapCamera();
            yield return Call();
        }

        /// A boss's charge on the door. His pounce may turn into three thrusts, which are no heavy blow: then once more, with him cast afresh.
        IEnumerator Heavy()
        {
            Say("step boss");
            var told = new List<string>();
            int shoved = BuckFumboCompanion.DoorShoved, hits = 0;
            for (int cast = 0; cast < 3 && BuckFumboCompanion.DoorShoved == shoved; cast++)
            {
                yield return Fresh(1f);
                hits = Hero.HitsTaken;
                var boss = Put("prince", Hero.X + 6.5f);
                string was = null;
                for (float t = 0f; t < 25f && Guard && BuckFumboCompanion.DoorShoved == shoved; t += Time.deltaTime)
                {
                    string now = $"{boss.State} {boss.CurrentMoveName}, door {(Guard.DoorStands ? "up" : "down")} facing {Guard.Facing}";
                    if (now != was) told.Add(System.FormattableString.Invariant($"{cast}: {t:0.00} {now}, boss {boss.X:0.00},{boss.Depth:0.00} he {Guard.X:0.00},{Guard.Depth:0.00} Buck {Hero.X:0.00},{Hero.Depth:0.00}"));
                    was = now; yield return null;
                }
            }
            if (BuckFumboCompanion.DoorShoved == shoved) foreach (var line in told) Say("  " + line);
            float stood = Guard ? Guard.X : 0f;
            yield return new WaitForSeconds(.5f);
            Check(BuckFumboCompanion.DoorShoved > shoved, $"a boss's heavy blow is stopped and throws him back {(Guard ? Mathf.Abs(Guard.X - stood) : 0f):0.0}, {Hero.HitsTaken - hits} on Buck");
            float back = Time.time;
            yield return Until(() => Guard && Guard.DoorStands, 6f);
            Say($"up again after {Time.time - back + .5f:0.0} s");
            yield return new WaitForSeconds(1f);
        }

        IEnumerator Round(bool tell)
        {
            // ---- alone against the door it goes round
            yield return Fresh(1f);
            Say("step round");
            var walker = Put("shieldmech", Hero.X + 4.5f);
            float aside = 0f, past = 99f, told = 0f, stuck = 0f, still = 0f; int hits = Hero.HitsTaken;
            for (float t = 0f; t < 10f && Guard; t += Time.deltaTime)
            {
                float off = Mathf.Abs(walker.Depth - Guard.Depth), was = walker.X;
                if (tell && (told -= Time.deltaTime) < 0f) { told = .2f; Say($"{t:0.0} {walker.State} gap {(walker.X - Guard.X) * Guard.Facing:0.00} beside {walker.Depth - Guard.Depth:0.00} door {Guard.DoorStands}"); }
                aside = Mathf.Max(aside, off); if (t > .5f) past = Mathf.Min(past, (walker.X - Guard.X) * Guard.Facing);
                yield return null;
                still = walker.State == EnemyState.Chase && Mathf.Abs(walker.X - was) < .0005f && off < .5f ? still + Time.deltaTime : 0f; stuck = Mathf.Max(stuck, still);
            }
            Check(aside > .55f && past < .5f, $"it goes round the door: {aside:0.00} beside its line, {past:0.00} from his feet at the nearest, {Hero.HitsTaken - hits} blows on Buck, never still before it for more than {stuck:0.0} s");
        }

        IEnumerator Scenes(TestDevices devices)
        {
            // ---- shots from before him
            yield return Fresh(1f);
            float at = Hero.X;
            Say("step shots");
            Put("armturret", at + 6.6f); var second = Put("twintank", at + 5.2f, Depth + .15f);
            int hits = Hero.HitsTaken, stopped = BuckFumboCompanion.DoorStopped;
            for (float t = 0f; t < 8f;) { float from = Time.time; Press(devices, Key.J); yield return new WaitForSeconds(.05f); Press(devices); yield return new WaitForSeconds(.45f); t += Time.time - from; }
            Check(BuckFumboCompanion.DoorStopped - stopped >= 3 && Hero.HitsTaken - hits <= 1, $"shots from before him: {BuckFumboCompanion.DoorStopped - stopped} on the door, {Hero.HitsTaken - hits} on Buck");

            // ---- a grunt strikes at his back; shots before him are Buck's own business
            yield return Fresh(1f);
            Say("step behind");
            Put("armturret", at + 6.6f, Depth + 1.4f);
            yield return Until(() => Guard && Guard.Facing > 0f, 2f);
            var grunt = Put("netguard", at - 5.5f);
            var other = Put("shieldmech", at - 6.5f, Depth - .1f);
            yield return Until(() => Guard && Guard.Facing < 0f && Guard.X < Hero.X - 1f, 3f);
            Check(Guard && Guard.X < Hero.X && Guard.Facing < 0f, "enemies on both sides: he keeps Buck's back");
            hits = Hero.HitsTaken; stopped = BuckFumboCompanion.DoorStopped; int strikes = Hero.GetComponent<BuckSkillCombat>().FamiliarStrikes;
            var front = new Dictionary<Enemy, float>();   // before the door, and which way it faced
            int through = 0;
            for (float t = 0f; t < 12f && (t < 5f || Hero.GetComponent<BuckSkillCombat>().FamiliarStrikes == strikes || BuckFumboCompanion.DoorStopped == stopped); t += Time.deltaTime)
            {
                foreach (var e in new[] { grunt, other })
                {
                    float gap = Guard && Guard.DoorStands ? (e.X - Guard.X) * Guard.Facing : float.NaN;
                    if (float.IsNaN(gap) || Mathf.Abs(e.Depth - Guard.Depth) > .45f || front.TryGetValue(e, out float way) && way != Guard.Facing) front.Remove(e);
                    else if (gap > .5f) front[e] = Guard.Facing;
                    else if (gap < .1f && front.Remove(e)) through++;
                }
                yield return null;
            }
            Check(BuckFumboCompanion.DoorStopped - stopped >= 1, $"at his back: {BuckFumboCompanion.DoorStopped - stopped} blows on the door, {Hero.HitsTaken - hits} on Buck");
            Check(through == 0, $"nothing walked through the door ({through})");
            Check(Hero.GetComponent<BuckSkillCombat>().FamiliarStrikes > strikes, "one that stands against it is slapped");

            yield return Round(false);

            // ---- a charge
            yield return Fresh(1f);
            Say("step charge");
            var rusher = Put("rusher", at + 5.6f);
            rusher.DashSoon();
            yield return Until(() => Guard && Guard.Facing > 0f && Guard.X > Hero.X + 1f, 2f);
            hits = Hero.HitsTaken; int shoved = BuckFumboCompanion.DoorShoved;
            for (float t = 0f; t < 6f && BuckFumboCompanion.DoorShoved == shoved; t += Time.deltaTime) { rusher.DashSoon(); yield return null; }
            float doorAt = Guard ? Guard.DoorX : 0f;
            yield return new WaitForSeconds(.25f);
            Check(BuckFumboCompanion.DoorShoved > shoved && Hero.HitsTaken == hits && rusher.State == EnemyState.Stun && rusher.X > Hero.X,
                $"a grunt's charge ends on the door (x {rusher.X:0.0}, the door {doorAt:0.0}, Buck {Hero.X:0.0}, it is {rusher.State}), {Hero.HitsTaken - hits} on Buck");
            float back = Time.time;
            yield return Until(() => Guard && Guard.DoorStands, 6f);
            Say($"up again after {Time.time - back + .25f:0.0} s");
            yield return new WaitForSeconds(1.2f);

            yield return Heavy();

            // ---- the change of side, and Buck walking and running
            yield return Fresh(1f);
            Say("step swap");
            for (int i = 0; i < 4; i++)
            {
                Clear();
                Put("armturret", at + (i % 2 == 0 ? 6.5f : -6.5f));
                float from = Time.time; float way = i % 2 == 0 ? 1f : -1f;
                yield return Until(() => Guard && Guard.Facing == way && (Guard.X - Hero.X) * way > 1f, 3f);
                Say($"on the other side after {Time.time - from:0.0} s");
                yield return new WaitForSeconds(1.2f);
            }
            yield return Fresh(1f);
            Say("step walk");
            Put("armturret", Hero.X + 7f, Depth + 2f); Put("armturret", Hero.X - 7f, Depth + 2f);
            yield return new WaitForSeconds(1.5f);
            for (float from = Time.time; Time.time < from + 1.8f;) { Press(devices, Key.D, Key.J); yield return new WaitForSeconds(.05f); Press(devices, Key.D); yield return new WaitForSeconds(.2f); }
            Press(devices); yield return new WaitForSeconds(1f);
            Say("run");
            Press(devices, Key.A); yield return new WaitForSeconds(1.8f);
            Press(devices); yield return new WaitForSeconds(1.5f);
            Check(Guard && Mathf.Abs(Guard.X - Hero.X) <= 2f, $"after a run he is {(Guard ? Mathf.Abs(Guard.X - Hero.X) : 99f):0.0} from Buck");
            Clear();
        }

        PlayerController mount;

        /// Up on a friend's giraffe, then in the 老爷车: he empties his gun and the full one comes up to where he sits; he keeps his seat.
        IEnumerator Seated(TestDevices devices)
        {
            var combat = Hero.GetComponent<BuckSkillCombat>();
            float stand = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            foreach (bool giraffe in new[] { true, false })
            {
                Clear();
                Say(giraffe ? "step giraffe" : "step car");
                mount = level.AddSoloCompanion(giraffe ? 2 : 0);
                if (!mount) { Check(false, "nobody to ride"); yield break; }
                yield return new WaitForSeconds(.6f);
                Hero.Teleport(stand - 1.2f, Depth, 1f); mount.Teleport(stand, Depth, 1f);
                var loader = Hero.Kit.PracticeSkill(PracticeSkillBook.GuideId(Hero.Def.id, PlayerController.SummonSlot, 1));
                loader.ReadyAt = 0f;
                if (!combat.LoaderOut && !Hero.UseSkillForTest(loader)) Check(false, "no 装弹手");
                yield return new WaitForSeconds(2.5f);
                bool up = false;
                if (giraffe)
                {
                    var form = ((YamiKit)mount.Kit).TestSkill(PracticeSkillBook.GuideId("giraffe", 0, 3)); form.ReadyAt = 0f;
                    if (!mount.UseSkillForTest(form)) Check(false, "雅美 did not change");
                    yield return new WaitForSeconds(3.4f);
                    ((YamiKit)mount.Kit).Practice.ExpireForm(40f);
                }
                else { if (!RhinoMachines.Cast(mount, "rhino.fumbo.ride.core")) Check(false, "no 老爷车"); yield return new WaitForSeconds(2f); }
                for (float t = 0f; t < 8f && !up; t += .25f)
                {
                    if (giraffe) Hero.Teleport(mount.X - .5f, Depth, 1f);
                    else if (mount.GetComponent<RhinoMachines>() is { } kit) Hero.Teleport(kit.BoardingPosition.x, kit.BoardingPosition.y, 1f);
                    yield return null;
                    if (!(up = giraffe ? YamiPracticeCombat.TryRide(Hero) : RhinoMachines.TryInteract(Hero))) yield return new WaitForSeconds(.25f);
                }
                yield return new WaitForSeconds(.9f);
                float low = 99f, high = 0f; int thrown = combat.GunsThrown, handed = combat.RelaySwaps; string poses = "";
                for (float t = 0f, next = 0f, key = 0f; t < 7f && (giraffe || Hero.Body.seatLift > 0f); t += Time.deltaTime)   // the car goes for five seconds
                {
                    if (t >= next) { next = t + .25f; key = t + .05f; Press(devices, Key.J); } else if (t >= key) Press(devices);
                    low = Mathf.Min(low, Hero.Body.seatLift); high = Mathf.Max(high, Hero.Body.seatLift);
                    foreach (var r in Hero.GetComponentsInChildren<SpriteRenderer>())
                        if (r.enabled && r.sprite && r.sprite.name.Contains("-swap") && !poses.Contains(r.sprite.name)) poses += r.sprite.name + ";";
                    yield return null;
                }
                Press(devices);
                thrown = combat.GunsThrown - thrown; handed = combat.RelaySwaps - handed;
                Check(up && thrown >= (giraffe ? 2 : 1) && thrown == handed && (!giraffe || low > .2f) && poses == "", $"{(giraffe ? "on the giraffe" : "in the 老爷车")}: {thrown} of {handed} guns thrown up to him, seat {low:0.00} to {high:0.00}, changing pictures '{poses}'");
                if (giraffe) YamiPracticeCombat.TryRide(Hero); else RhinoMachines.TryInteract(Hero);
                yield return new WaitForSeconds(1f);
                if (mount) mount.gameObject.SetActive(false);
                mount = null;
            }
            Clear();
        }

        /// 60 s of grunts, the same ones each time: four at once, one of them always a shooter, alternating sides.
        IEnumerator Measure(TestDevices devices, bool with)
        {
            string[] shooters = { "armturret", "courier", "netguard" }, others = { "shieldmech", "rusher", "hopper", "tether" };
            var dice = new System.Random(7);
            var alive = new List<Enemy>();
            Clear();
            yield return Until(() => Hero.State == PlayerState.Free, 3f);
            Hero.Teleport((LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f, Depth, 1f);
            yield return Until(() => !Guard, 20f);   // the last one is gone
            Hero.Heal(); lastHp = Hero.Hp; lost = 0;
            int hits = Hero.HitsTaken, stopped = BuckFumboCompanion.DoorStopped, shoved = BuckFumboCompanion.DoorShoved, count = 0, kills = 0;
            var skill = Hero.Kit.PracticeSkill(PracticeSkillBook.GuideId(Hero.Def.id, PlayerController.SummonSlot, 2));
            skill.ReadyAt = 0f;
            float began = Time.time, there = 0f, next = 0f; bool down = false;
            int before = hits, lostBefore = 0, blowsThere = 0, lostThere = 0;
            while (Time.time - began < 60f)
            {
                kills += alive.RemoveAll(e => !e || !e.Alive);
                while (alive.Count < 4)
                {
                    bool shooter = !alive.Any(e => shooters.Contains(e.clipPrefix)) || dice.Next(4) == 0;
                    var pool = shooter ? shooters : others;
                    string who = pool[dice.Next(pool.Length)];
                    float way = count++ % 2 == 0 ? 1f : -1f;
                    var one = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == who), Hero.X + way * (6f + dice.Next(3)), Depth + (float)(dice.NextDouble() * 1.6 - .8), moves: 1);
                    one.GiveBrain(packs++, true);
                    alive.Add(one);
                }
                if (with && !skill.WaitingForEnd && Time.time >= skill.ReadyAt && Hero.State == PlayerState.Free) Hero.UseSkillForTest(skill);
                if (Guard) { there += Time.deltaTime; blowsThere += Hero.HitsTaken - before; lostThere += lost - lostBefore; }
                before = Hero.HitsTaken; lostBefore = lost;
                if (Time.time >= next)
                {   // he stands and shoots at the nearest
                    down = !down; next = Time.time + (down ? .05f : .2f);
                    var near = alive.OrderBy(e => Mathf.Abs(e.X - Hero.X)).First();
                    if (down && Hero.State == PlayerState.Free && (near.X - Hero.X) * Hero.Facing < 0f) Press(devices, near.X > Hero.X ? Key.D : Key.A);
                    else if (down) Press(devices, Key.J); else Press(devices);
                }
                yield return null;
            }
            Press(devices);
            Say($"measured {(with ? "with" : "without")} him: {Hero.HitsTaken - hits} blows, {lost} health lost, {kills} down; he was there {there:0} s, with {blowsThere} of the blows and {lostThere} of the health, the door stopped {BuckFumboCompanion.DoorStopped - stopped} and he was thrown back {BuckFumboCompanion.DoorShoved - shoved} times");
            Clear();
        }

        /// What sets off a little way from the body of its thrower, let go right before the door (总台 12-25: 王子's 贴地一鞭 came out
        /// behind it): each from some distances of the body to the door's face, three times over. Nothing of it may reach Buck.
        IEnumerator Close(bool fists)
        {
            const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var slap = typeof(BuckFumboCompanion).GetField("nextAttack", inside);
            var brains = Enemy.AiPaused;
            float middle = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            System.Action<Enemy> Own(BossMoveKind kind) => e => e.BeginBossMove(e.bossDef.moves.First(m => m.kind == kind));
            System.Action<Enemy> Called(string key) => e => e.BeginBossMove(e.bossDef.moves.First(m => m.id == key));
            void Lance(Enemy e)   // the head of 猿骑士's lance all the way out, as in the middle of a run
            {
                var kit = typeof(Enemy).GetField("kit", inside).GetValue(e); var type = kit.GetType();
                type.GetField("ran", inside).SetValue(kit, 2.6f);
                for (int i = 0; i < 2; i++) type.GetMethod("Shoot", inside).Invoke(kit, new object[] { 10 });
            }
            System.Action<Enemy> Three(string key) => e =>
            {
                var kit = typeof(Enemy).GetField("kit", inside).GetValue(e);
                kit.GetType().GetField("ForceBlows", inside).SetValue(kit, (int?)3);
                Called(key)(e);
            };
            var tries = fists ? new (string who, string what, System.Action<Enemy> go, float wait)[]
            {
                ("mandrill", "重拳三下", Three("fists"), 3.4f), ("liger", "撕咬三下", Three("bite"), 3.2f), ("tapirmech", "机械爪", Called("claw"), 1.7f),
                ("speaker", "甩尾", Called("tail"), 1.7f), ("oathidol", "石臂横扫", Called("arm"), 1.8f),
            } : new (string who, string what, System.Action<Enemy> go, float wait)[]
            {
                ("prince", "贴地一鞭", Own(BossMoveKind.Lash), 1.9f), ("prince", "起身上挑", Own(BossMoveKind.Rise), 1.6f),
                ("tapirmech", "催眠波", Called("wave"), 2.2f), ("tapirmech", "梦话", Called("wake"), 1.9f), ("apeknight", "骑枪枪头", Lance, .5f),
                ("armturret", "射击", e => e.StartShot(), 2.2f), ("twintank", "射击", e => e.StartShot(), 2.4f), ("tether", "钩", e => e.StartHook(), 2.2f),
            };
            foreach (var (who, what, go, wait) in tries)
            {
                string row = ""; int bad = 0, again = 0;
                foreach (float gap in new[] { .1f, .4f, .8f, 1.2f, 1.6f, 2.2f, 3f })
                {
                    int through = 0, held = 0, blows = fists ? 2 : 3;
                    for (int n = 0; n < blows; n++)
                    {
                        Clear();
                        Enemy.AiPaused = true;
                        if (!Guard) yield return Fresh(1f);
                        yield return Until(() => Hero.State == PlayerState.Free, 3f);
                        Hero.Teleport(middle, Depth, 1f); Hero.Heal();
                        var foe = Put(who, middle + 6f);
                        if (Guard) slap.SetValue(Guard, float.PositiveInfinity);   // he does not slap, the door stays up
                        yield return Until(() => Guard && Guard.DoorStands && Guard.Facing > 0f && Mathf.Abs(Guard.X - Hero.X - 1.4f) < .3f, 6f);
                        if (!Guard || !Guard.DoorStands) { n--; yield return Fresh(1f); continue; }
                        yield return new WaitForSeconds(.2f);
                        if (!Guard) { n--; continue; }   // his time ran out just now
                        foe.Teleport(Guard.DoorX + gap, Guard.Depth);
                        int hits = Hero.HitsTaken, stopped = BuckFumboCompanion.DoorStopped;
                        go(foe);
                        string open = null;   // the door was not up, or not between them, before anything came of it: not a try
                        for (float t = 0f; t < wait && open == null; t += Time.deltaTime)
                        {
                            yield return null;
                            if (Hero.HitsTaken > hits || BuckFumboCompanion.DoorStopped > stopped) continue;
                            if (!Guard || !Guard.DoorStands) open = "no door";
                            else if (Guard.Facing < 0f || foe.X < Guard.X || Hero.X > Guard.X) open = "not between";
                        }
                        if (open != null && again++ < 40) { Say($"{who} {what} {gap:0.0}: {open}, once more"); n--; continue; }
                        if (fists) Say($"{who} {what} {gap:0.0}: {Hero.HitsTaken - hits} on Buck, {BuckFumboCompanion.DoorStopped - stopped} on the door");
                        if (Hero.HitsTaken > hits) { through++; if (!fists) Say($"{who} {what} {gap:0.0}: on Buck, line {foe.Depth - Guard.Depth:0.00}, body {foe.X - Guard.DoorX:0.0} from the door"); }
                        if (BuckFumboCompanion.DoorStopped > stopped) held++;
                    }
                    bad += through;
                    row += $" | {gap:0.0}: {through}/{blows} on Buck, {held}/{blows} on the door";
                }
                Check(bad == 0, $"{who} {what} from the door's face{row}");
            }
            // ---- what the door is no help against: from above, a beam, and a fist from this side of it
            if (fists)
                foreach (var (who, what, go, gap, wait) in new (string who, string what, System.Action<Enemy> go, float gap, float wait)[]
                {
                    ("oathidol", "双臂合砸", Called("clap"), 1.2f, 2.2f), ("mandrill", "腾跃", Called("leap"), 3f, 2.6f), ("concierge", "讲解光束", Called("beam"), 1.6f, 3f),
                    ("mandrill", "重拳，站在门里侧", Three("fists"), -1f, 1.6f), ("tapirmech", "机械爪，站在门里侧", Called("claw"), -1f, 1.7f), ("speaker", "甩尾，站在门里侧", Called("tail"), -1f, 1.7f),
                })
                {
                    int landed = 0;
                    for (int n = 0; n < 2; n++)
                    {
                        yield return Fresh(1f);
                        var foe = Put(who, middle + 6f);
                        if (Guard) slap.SetValue(Guard, float.PositiveInfinity);
                        yield return Until(() => Guard && Guard.DoorStands && Guard.Facing > 0f && Mathf.Abs(Guard.X - Hero.X - 1.4f) < .3f, 6f);
                        yield return new WaitForSeconds(.2f);
                        if (!Guard) { n--; continue; }   // his time ran out just now
                        foe.Teleport(Guard.DoorX + gap, Guard.Depth);
                        int hits = Hero.HitsTaken;
                        go(foe);
                        yield return Until(() => Hero.HitsTaken > hits, wait);
                        if (Hero.HitsTaken > hits) landed++;
                    }
                    Check(landed == 2, $"{who} {what}: the door does not stop it, {landed}/2 on Buck");
                }
            Clear();
            Enemy.AiPaused = brains;
        }

        /// The door is down for a third of a second after a slap. A grunt stands against it all the while, and he is free to slap just so that
        /// the door would be down as a blow lands: the first one, then the last of a run. Then a bite whose wind-up is short (狮虎兽 enraged)
        /// begun when he has already lifted his hand. After that the grunts alone, and beside a boss that fights: he slaps them as ever.
        IEnumerator Slaps()
        {
            const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var slap = typeof(BuckFumboCompanion).GetField("nextAttack", inside);
            var lifted = typeof(BuckFumboCompanion).GetField("attackedAt", inside);
            var kitOf = typeof(Enemy).GetField("kit", inside);
            var start = typeof(Enemy).GetMethod("StartBoss", inside);
            var combat = Hero.GetComponent<BuckSkillCombat>();
            var brains = Enemy.AiPaused;
            const float Middle = .42f;   // from the start of a slap to the middle of the time the door is down
            float middle = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            int Blows(Enemy e) => kitOf.GetValue(e) is { } kit && kit.GetType().GetProperty("Blows", inside | System.Reflection.BindingFlags.Public) is { } p ? (int)p.GetValue(kit) : 0;
            Enemy Lean() { var g = Put("shieldmech", Guard.DoorX + .5f, Guard.Depth); return g; }

            foreach (var (who, what, key, run, windup, wait) in new (string who, string what, string key, bool run, float windup, float wait)[]
            {
                ("mandrill", "重拳三下", "fists", true, 0f, 3.4f), ("liger", "撕咬三下", "bite", true, 0f, 3.2f), ("tapirmech", "机械爪", "claw", false, 0f, 1.7f),
                ("speaker", "甩尾", "tail", false, 0f, 1.7f), ("oathidol", "石臂横扫", "arm", false, 0f, 1.8f), ("liger", "发怒的撕咬，手已经抬起", "bite", true, .36f, 2.9f),
            })
            {
                string row = ""; int bad = 0, down = 0, slaps = 0, again = 0, tries = 0;
                foreach (float gap in new[] { .1f, .4f, .8f, 1.2f, 1.6f, 2.2f, 3f })
                {
                    int through = 0, held = 0, open = 0;
                    for (int n = 0; n < 2; n++)
                    {
                        Clear();
                        Enemy.AiPaused = true;
                        if (!Guard) yield return Fresh(1f);
                        yield return Until(() => Hero.State == PlayerState.Free, 3f);
                        Hero.Teleport(middle, Depth, 1f); Hero.Heal();
                        var foe = Put(who, middle + 6f);
                        if (Guard) slap.SetValue(Guard, float.PositiveInfinity);
                        yield return Until(() => Guard && Guard.DoorStands && Guard.Facing > 0f && Mathf.Abs(Guard.X - Hero.X - 1.4f) < .3f, 6f);
                        if (!Guard || !Guard.DoorStands) { n--; yield return Fresh(1f); continue; }
                        Lean();
                        yield return new WaitForSeconds(.2f);
                        if (!Guard) { n--; continue; }   // his time ran out just now
                        foe.Teleport(Guard.DoorX + gap, Guard.Depth);
                        var kit = kitOf.GetValue(foe);
                        if (run) kit.GetType().GetField("ForceBlows", inside).SetValue(kit, (int?)3);
                        var move = foe.bossDef.moves.First(m => m.id == key);
                        int hits = Hero.HitsTaken, stopped = BuckFumboCompanion.DoorStopped;
                        float was = (float)lifted.GetValue(Guard);
                        bool last = run && windup == 0f && n == 1, slapped = false;
                        if (windup > 0f)
                        {   // he lifts his hand first
                            slap.SetValue(Guard, 0f);
                            yield return new WaitForSeconds(n == 0 ? .06f : .14f);
                            slapped = Guard && (float)lifted.GetValue(Guard) > was;   // read now: he may call it off in the next frame
                            start.Invoke(foe, new object[] { move, windup });
                        }
                        else
                        {
                            foe.BeginBossMove(move);
                            if (!last) slap.SetValue(Guard, Time.time + move.windup - Middle);
                        }
                        bool gone = false, sawDown = false; int hitsWas = hits;
                        for (float t = 0f; t < wait && !gone; t += Time.deltaTime)
                        {
                            yield return null;
                            if (!Guard) { gone = Hero.HitsTaken == hits; break; }
                            slapped |= (float)lifted.GetValue(Guard) > was;
                            if (last && Blows(foe) == 2) { last = false; slap.SetValue(Guard, Time.time + .2f); }
                            if (Hero.HitsTaken > hitsWas) { hitsWas = Hero.HitsTaken; sawDown |= !Guard.DoorStands; }
                            if (Hero.HitsTaken == hits && BuckFumboCompanion.DoorStopped == stopped && (Guard.Facing < 0f || foe.X < Guard.X || Hero.X > Guard.X)) gone = true;
                        }
                        if (gone && again++ < 40) { n--; continue; }
                        tries++;
                        if (slapped) slaps++;
                        if (Hero.HitsTaken > hits) through++;
                        if (sawDown) open++;
                        if (BuckFumboCompanion.DoorStopped > stopped) held++;
                    }
                    bad += through; down += open;
                    row += $" | {gap:0.0}: {through}/2 on Buck, {open} with the door down, {held}/2 on the door";
                }
                Check(bad == 0 && (windup == 0f || slaps == tries), $"slap {who} {what}: {bad}/{tries} on Buck, {down} of them with the door down, in {slaps} he lifted his hand{row}");
            }

            // ---- the grunts: alone, then with a boss that fights beside them
            Enemy.AiPaused = false;
            foreach (string boss in new[] { null, "mandrill", "liger" })
            {
                int slapped = 0, hits = 0, stopped = 0; float seconds = 0f, leaned = 0f;
                for (int round = 0; round < 2; round++)
                {
                    yield return Fresh(1f);
                    var grunts = new List<Enemy> { Put("shieldmech", middle + 2.6f), Put("shieldmech", middle + 3.4f) };
                    if (boss != null) Put(boss, middle + 4.5f);
                    int before = combat.FamiliarStrikes, hitsWere = Hero.HitsTaken, stoppedWere = BuckFumboCompanion.DoorStopped;
                    for (float t = 0f; t < 20f && Guard; t += Time.deltaTime)
                    {
                        seconds += Time.deltaTime;
                        if (Guard.DoorStands && grunts.Any(g => g && Mathf.Abs(g.Depth - Guard.Depth) < .5f && (g.X - Guard.DoorX) * Guard.Facing is > -.3f and < .8f)) leaned += Time.deltaTime;
                        yield return null;
                    }
                    slapped += combat.FamiliarStrikes - before; hits += Hero.HitsTaken - hitsWere; stopped += BuckFumboCompanion.DoorStopped - stoppedWere;
                }
                Check(slapped > 0, $"slap grunts {(boss == null ? "alone" : "beside " + boss)}: {slapped} slaps in {seconds:0} s ({leaned:0.0} s with one against the door), {stopped} blows on the door, {hits} on Buck");
            }
            Clear();
            Enemy.AiPaused = brains;
        }

        IEnumerator Run(int which)
        {
            Dev.SetGod(false);
            castWas = DeveloperSkillAccess.DevCast; DeveloperSkillAccess.DevCast = true;
            armed = true;
            for (float t = 0; t < 5f && Hero.CharIndex != 1; t += .25f) { Hero.ApplyDeveloperCharacter(1); yield return new WaitForSeconds(.25f); }
            string core = PracticeSkillBook.GuideId(Hero.Def.id, PlayerController.SummonSlot, 0);
            if (Hero.RunGrowth is { levels: not null } growth && PracticeSkillBook.TryFind(Hero.Def.id, core, out int route, out _))
                for (int stage = 0; stage < 4; stage++) growth.levels[RunSkillGrowth.Node(route, stage)] = 1;
            Hero.Gear.Clear(); Hero.TickGearNow(); Hero.ClearFollowers();
            lastHp = Hero.Hp;
            float music = GameAudio.MusicGain;
            if (directory != null) { GameAudio.SetGain(true, 0f); film = WindupFilm.Begin(directory); }
            using var devices = new TestDevices("guard film");
            yield return new WaitForSeconds(.5f);
            if (which == 0) yield return Scenes(devices); else if (which == 3) yield return Round(true); else if (which == 4) yield return Seated(devices); else if (which == 5) for (int i = 0; i < 12; i++) yield return Heavy(); else if (which is 6 or 7) yield return Close(which == 7); else if (which == 8) yield return Slaps(); else yield return Measure(devices, which == 1);
            if (film) { film.End(); System.IO.File.WriteAllLines(System.IO.Path.Combine(directory, "guard.csv"), rows); GameAudio.SetGain(true, music); }
            Debug.Log($"[GuardFilm] done, {failed} failed");
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (!armed) return;
            DeveloperSkillAccess.DevCast = castWas;
            Dev.SetGod(true);
            if (level && level.GearFloor) level.GearFloor.gameObject.SetActive(true);
        }
    }
}
#endif
