// -runSkillProbe HERO -scholayDataPath <fresh isolated directory> -campaign-progression
// or, in the open editor: tools/unity check runskill [hero,hero]
// One hero per pass, from a fresh campaign: the resource drops, studying from the backpack (saved before the
// actor changes), the floor drop with its pick-up lock, the full 52-resource build, the discipline bonuses,
// a version 1 save's migration, the next playthrough's reset and the 经费 lost on returning to camp.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    public sealed class RunSkillPlaytest : MonoBehaviour
    {
        // Editor fast path: AgentServer fills these and enters play mode in the lobby.
        public static string[] EditorHeroes;
        public static bool Done;
        public static string Report = "";

        string[] heroes;
        string hero;
        bool editor;
        float deadline;
        int checks, fails;
        readonly StringBuilder log = new StringBuilder();
        static readonly HitInfo finishingHit = new HitInfo { damage = 999999, type = HitType.Light };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<RunSkillPlaytest>()) return;
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-runSkillProbe");
            string[] list = EditorHeroes;
            bool editor = list != null && list.Length > 0;
            if (!editor)
            {
                if (i < 0 || i + 1 >= args.Length) return;
                if (!args.Contains("-scholayDataPath")) throw new InvalidOperationException("RunSkillPlaytest requires isolated data");
                list = new[] { args[i + 1] };
            }
            EditorHeroes = null;
            Done = false; Report = "";
            var runner = new GameObject("Run skill regression").AddComponent<RunSkillPlaytest>();
            DontDestroyOnLoad(runner.gameObject);
            runner.heroes = list;
            runner.editor = editor;
            Application.runInBackground = true;
            // Zebra's main core is the summon core: a passive proc on the test's kills would cast it at level 1 and
            // leave it cooling down when the rank-five cast is checked.
            PlayerController.PassiveOffInProbe = true;
            RunSkillGrowth.CoreGateOffForTests = true;   // these checks study middle moves from a fresh tree (the gate: SkillRowCheck)
        }

        void OnDestroy() { PlayerController.PassiveOffInProbe = false; RunSkillGrowth.CoreGateOffForTests = false; }

        void Update()
        {
            if (!Done && Time.realtimeSinceStartup > deadline && deadline > 0)
            {
                Note("FAIL " + hero + ": timeout");
                fails++;
                End();
            }
        }

        void Note(string line) { log.AppendLine(line); Debug.Log("[RunSkillTest] " + line); }

        bool Check(bool condition, string message)
        {
            if (condition) { checks++; Note("ok " + hero + ": " + message); }
            else { fails++; Note("FAIL " + hero + ": " + message); }
            return condition;
        }

        void End()
        {
            log.AppendLine(fails == 0 ? $"STATUS OK ({checks} checks)" : $"STATUS FAILED ({fails})");
            Report = log.ToString();
            Done = true;
            Debug.Log("[RunSkillTest]\n" + Report);
            if (!editor) Application.Quit(fails == 0 ? 0 : 1);
            Destroy(gameObject);
        }

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            yield return null;
            if (!LanProgress.DataPath.Contains("ScholayAgentData") && !Environment.GetCommandLineArgs().Contains("-scholayDataPath"))
            { Check(false, "refusing to reset a real save"); End(); yield break; }
            if (DeveloperSkillAccess.Enabled) { Check(false, "developer full kit is on: pass -campaign-progression"); End(); yield break; }
            Migration();
            foreach (var next in heroes)
            {
                hero = next;
                deadline = Time.realtimeSinceStartup + 150f;
                int before = fails;
                yield return Run();
                if (fails > before) break;
                if (SceneManager.GetActiveScene().name != LanMenu.LobbyScene)
                {
                    LoadingScreen.Load(() => SceneManager.LoadScene(LanMenu.LobbyScene));
                    while (SceneManager.GetActiveScene().name != LanMenu.LobbyScene) yield return null;
                    yield return new WaitForSecondsRealtime(.5f);
                }
            }
            deadline = 0;
            End();
        }

        // A version 1 save (cards per room) keeps its levels; they count as spent, and each unspent card is
        // worth two of the route's own resource. Saves before the tree (version 2 and 1) held only the main route's
        // four stages; they move onto that route's branch of the tree.
        void Migration()
        {
            hero = "rhino";
            var old = JsonUtility.FromJson<RunSkillGrowth>("{\"heroId\":\"rhino\",\"playthrough\":1,\"levels\":[2,1,0,0]," +
                "\"pendingRoom\":\"1/1/1\",\"queuedRooms\":[\"1/1/2\"],\"clearedRooms\":[\"1/1/0\"]}");
            old.Ensure("rhino", 1);
            int route = SkillLoadout.OpenRoute("rhino");
            var order = StudyResource.Order(route);
            int spent = old.Spent(0) + old.Spent(1) + old.Spent(2);
            Check(old.version == RunSkillGrowth.Version && old.levels.Length == RunSkillGrowth.Nodes && old.Level(route, 0) == 2 &&
                old.Level(route, 1) == 1 && old.levels.Sum() == 3 && spent == 2 + 3 &&
                old.Held(order[0]) == 4 && string.IsNullOrEmpty(old.pendingRoom) && old.queuedRooms.Count == 0,
                "a version 1 save keeps its levels on the main branch, counts them as spent and turns two unspent cards into 4 of the route's resource");
            var two = JsonUtility.FromJson<RunSkillGrowth>("{\"heroId\":\"rhino\",\"playthrough\":1,\"version\":2,\"levels\":[3,0,2,1]," +
                "\"resources\":[1,2,3],\"spent\":[4,5,6]}");
            two.Ensure("rhino", 1);
            Check(two.version == RunSkillGrowth.Version && two.Level(route, 0) == 3 && two.Level(route, 2) == 2 && two.Level(route, 3) == 1 &&
                two.levels.Sum() == 6 && two.spent.SequenceEqual(new[] { 4, 5, 6 }) && two.resources.SequenceEqual(new[] { 1, 2, 3 }) &&
                Enumerable.Range(0, RunSkillGrowth.Keys).All(key => two.KeyNode(key) == (key < 3 ? RunSkillGrowth.Node(route, key + 1) : -1)),
                "a version 2 save moves its four levels onto the main branch, keeps its backpack and spend, and puts A, B, ultimate on keys 1-3 (4-8 empty)");
            int side = (route + 1) % RunSkillGrowth.Routes;
            var empty = new RunSkillGrowth();
            empty.Ensure("rhino", 1);
            Check(Enumerable.Range(0, RunSkillGrowth.Routes).All(r =>
                    RunSkillGrowth.Recipe(r, 0, 1).Sum() == 1 && RunSkillGrowth.Recipe(r, 0, 1)[StudyResource.Order(r)[0]] == 1) &&
                two.StudyBlock("rhino", side, 0) == null && two.StudyBlock("rhino", side, 1) == "先学这一枝的初始招" &&
                empty.StudyBlock("rhino", side, 0) == StudyResource.Names[StudyResource.Order(side)[0]] + "不足",
                "every route's core is learnable for one of its own resource; another branch's middle moves wait for its core (六条路线都能学)");
            int total = 0;
            for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
                for (int level = stage == 0 ? 2 : 1; level <= RunSkillGrowth.MaxLevel; level++)
                    total += RunSkillGrowth.Recipe(route, stage, level).Sum();
            Check(total == 52, $"the full kit costs 52 resources ({total})");
            var ult = RunSkillGrowth.Recipe(route, 3, 1);
            var midA = RunSkillGrowth.Recipe(route, 1, 1);
            Check(ult.All(n => n == 2) && midA[order[0]] == 1 && midA[order[1]] == 2,
                "the ultimate takes all three evenly; middle A is one of the route's own plus two of the second resource");
        }

        /// 主创 12-23 「要一排全摆上，没学的也空槽占位」「紧凑等距就行」: all 14 cells stand one even step apart whatever is
        /// learned, an icon only on a learned one, and each quick cell has its slot's 搓招 under it.
        void RowStands(string when, RunSkillGrowth growth, PlayerController player)
        {
            var hud = UnityEngine.Object.FindAnyObjectByType<LevelHud>();
            if (!hud) { Check(false, when + ": the row has a HUD"); return; }
            var order = Enumerable.Range(SkillLoadout.Cores, RunSkillGrowth.Keys).Concat(Enumerable.Range(0, SkillLoadout.Cores).Reverse()).ToArray();
            var at = order.Select(hud.SlotScreenPoint).ToArray();
            bool all = at.All(x => x != null), even = all;
            for (int i = 2; even && i < at.Length; i++) even = Mathf.Abs(at[i].Value.x - at[i - 1].Value.x - (at[1].Value.x - at[0].Value.x)) < .5f;
            even = even && at[1].Value.x > at[0].Value.x;
            var wrongIcon = order.Where(i => hud.SlotIconShown(i) != (player.Skills[i] != null)).ToArray();
            var wrongKeys = Enumerable.Range(0, RunSkillGrowth.Keys).Where(k => hud.SlotMotionShown(k) != growth.SlotCommand(k)).ToArray();
            Check(all && even && wrongIcon.Length == 0 && wrongKeys.Length == 0, $"{when}: all 14 cells of the row stand evenly spaced, icons only on the {player.Skills.Count(s => s != null)} learned, " +
                $"a 搓招 under each quick cell (standing {at.Count(x => x != null)}, even {even}, wrong icons [{string.Join(",", wrongIcon)}], wrong 搓招 [{string.Join(",", wrongKeys)}])");
        }

        IEnumerator Run()
        {
            int index = CharacterDef.Roster.FindIndex(item => item.id == hero);
            if (!Check(index >= 0, "known hero")) yield break;
            CampaignState.Reset();
            RunData.NewRun();
            LanMenu.StartSolo(index);
            yield return PlaytestReadiness.Room(Campaign.HubRoom);
            var level = FindFirstObjectByType<LevelDirector>();
            var player = level.Player;
            int main = SkillLoadout.OpenRoute(hero);
            var growth = level.SoloGrowth;
            if (!Check(main >= 0 && growth != null && growth.Level(main, 0) == 1 && growth.HeldTotal == 0, "campaign binds the main route's starter and an empty backpack")) yield break;
            Check(player.Skills.Count(s => s != null) == 1 && player.Skills[main] != null, "only main core on the live hotbar");
            Check(Enumerable.Range(0, 6).All(route => player.Kit.KnowsGuide(PracticeSkillBook.GuideId(hero, route, 0)) == (route == main)),
                "other five core commands and passives locked");
            Check(Enumerable.Range(0, SkillLoadout.Count).All(slot => (SkillLoadout.Unlearned(player, slot) != null) == (slot != main && slot < SkillLoadout.Cores + 3)) &&
                SkillLoadout.Unlearned(player, SkillLoadout.Cores + 2) == PracticeSkillBook.GuideId(hero, main, 3),
                "the other five cores and the main branch's A, B, ultimate wait on their slots until learned; keys 4-8 are empty");
            for (int f = 0; f < 3; f++) yield return null;
            RowStands("a fresh run", growth, player);

            int companion = (index + 1) % CharacterDef.Roster.Count;
            Check(level.ToggleRecruit(companion), "recruit an independent companion at camp");
            CampaignState.Current.Save();
            LevelDirector.StandAtExit(player, 1.2f);
            yield return PlaytestReadiness.Room(Campaign.Chapters[0].roomNormal, level);
            level = FindFirstObjectByType<LevelDirector>();
            growth = level.SoloGrowth;
            player = level.Player;
            for (float until = Time.unscaledTime + 10; (level.EnemiesAlive == 0 || level.Story.Showing) && Time.unscaledTime < until;)
            {
                if (level.Story.Showing) level.Story.Skip();
                yield return null;
            }
            Check(level.StudyOpen && level.EnemiesAlive > 0, "study is open while enemies are alive (12-25)");
            while (!level.Cleared)
            {
                if (level.Story.Showing) level.Story.Skip();
                // Through the damage system, so the kill reaches CombatEvents like a real one.
                foreach (var e in Enemy.All.ToArray())
                    if (e.Alive) DamageSystem.Deal(new DamagePacket { attacker = player, owner = player, source = DamageSource.Melee,
                        min = finishingHit.damage, max = finishingHit.damage, noCrit = true, reaction = finishingHit }, e);
                yield return null;
            }
            yield return null;
            Check(!LanMenu.BlocksInput && level.StudyOpen, "the clear opens study without a forced draft");
            var ally = level.Heroes.Single(actor => actor.CharIndex == companion);
            // 学招改占用 (phase 4): the solo run learns from the gear's attributes; kills and clears drop no 文献 / 数据 / 样本.
            Check(growth.Occupies && ally.RunGrowth.Occupies && ResourceField.Solo.Count == 0 && growth.HeldTotal == 0 &&
                growth.meters.Sum() == 0f && ally.RunGrowth.meters.Sum() == 0f, "the solo run learns from the gear: kills and the clear dropped no resources");

            // Fixture: the gear's attributes set straight on the bag (授权's room boost), then re-read as a real change is.
            var bag = CampaignState.Current.RunGear;
            int own = SkillOccupancy.Attr(main), next = (own + 1) % 3, third = (own + 2) % 3;
            void Give(double o, double n, double t = 0)
            {
                var x = new GearAttrs(); x[own] = o; x[next] = n; x[third] = t;
                bag.RoomBoost = x; GearBag.Version++; player.TickGearNow(); ally.TickGearNow();
            }
            string Name(int i) => GearAttrs.Names[i];
            // 12-24: the main core's raises cost what they really take, 1, 4, 4, 6 (the board asked 4, 4, 6, 6)
            var raises = new System.Collections.Generic.List<int>(); var asked = new System.Collections.Generic.List<double>();
            for (int lv = 2; lv <= RunSkillGrowth.MaxLevel; lv++)
            {
                asked.Add(SkillOccupancy.Step(raises, main, 0, lv, out _, out _)[own]);
                raises.Add(RunSkillGrowth.Node(main, 0));
            }
            Check(asked.SequenceEqual(new double[] { 1, 4, 4, 6 }) && SkillOccupancy.Used(raises)[own] == 15,
                $"the main core's raises ask what they take: {string.Join(", ", asked)}, {SkillOccupancy.Used(raises)[own]:0} in all");
            Give(0, 0);
            bool none = growth.StudyBlock(hero, main, 0) != null;
            Give(1, 0);
            Check(none && growth.StudyBlock(hero, main, 0) == null, $"level 2 of the main core opens at 1 {Name(own)}");
            Give(7, 2);
            Check(!level.StudySoloSkill(main, 3) && !level.StudySoloSkill(main, 1) &&
                growth.StudyBlock(hero, main, 1) == $"{Name(own)}要到 8", $"the ultimate needs a middle; middle A needs {Name(own)} 8 ({growth.StudyBlock(hero, main, 1)})");
            Give(8, 1);
            Check(!level.StudySoloSkill(main, 1) && growth.StudyBlock(hero, main, 1).StartsWith(Name(next) + "不够"),
                $"middle A takes 2 of {Name(next)} too ({growth.StudyBlock(hero, main, 1)})");
            Give(8, 2);
            Check(level.StudySoloSkill(main, 1) && !level.StudySoloSkill(main, 2), $"middle A learned with {Name(own)} 8 {Name(next)} 2; middle B (needs {Name(third)}) is not");
            var used = growth.Used;
            Check(player.Skills.Count(s => s != null) == 2 && player.Skills[SkillLoadout.Cores] != null &&
                used[own] == 4 && used[next] == 2 && used[third] == 0 && growth.order.SequenceEqual(new[] { RunSkillGrowth.Node(main, 1) }),
                $"middle A on key 1 (slot 7), taking {Name(own)} 4 and {Name(next)} 2 ({used})");
            var disk = JsonUtility.FromJson<CampaignState>(File.ReadAllText(CampaignState.SavePath)).GrowthFor(hero);
            Check(disk.Level(main, 1) == 1 && disk.order.SequenceEqual(growth.order), "the new level and the learning order were saved together");

            // The tree's General layer: another route's core takes a little of its own attribute (SkillOccupancy.Take) and lands on its universal input.
            int other = Enumerable.Range(0, RunSkillGrowth.Routes).First(r => r != main && SkillOccupancy.Attr(r) == next);
            int coreTake = Mathf.RoundToInt((float)SkillOccupancy.Take(other, 0, 1, out _, out _)[next]);
            Give(8, 2);
            Check(!level.StudySoloSkill(other, 0), $"the {PlayerController.RouteTriggerLabel(other)} core does not fit while middle A holds all the {Name(next)}");
            Give(8, 2 + coreTake);
            Check(level.StudySoloSkill(other, 0) && player.Skills[other] != null &&
                player.Kit.KnowsGuide(PracticeSkillBook.GuideId(hero, other, 0)) && !level.StudySoloSkill(other, 1),
                $"learn the {PlayerController.RouteTriggerLabel(other)} core for {coreTake} {Name(next)}; its middle A needs {Name(next)} 8 first");

            // Dragging on the row: number keys 1 and 3 trade moves; middle A keeps its live skill (and cooldown).
            var middleA = player.Skills[SkillLoadout.Cores];
            Check(level.ArrangeSoloKeys(0, 2) && player.Skills[SkillLoadout.Cores + 2] == middleA && player.Skills[SkillLoadout.Cores] == null &&
                SkillLoadout.Unlearned(player, SkillLoadout.Cores) == PracticeSkillBook.GuideId(hero, main, 3) &&
                player.CampSkillBar.At(SkillLoadout.Cores + 2)?.skill == middleA,
                "dragging key 1 onto key 3 moves middle A there with its live skill; key 1 shows the ultimate greyed");
            disk = JsonUtility.FromJson<CampaignState>(File.ReadAllText(CampaignState.SavePath)).GrowthFor(hero);
            Check(disk.KeyNode(0) == RunSkillGrowth.Node(main, 3) && disk.KeyNode(2) == RunSkillGrowth.Node(main, 1) &&
                level.ArrangeSoloKeys(0, 2) && player.Skills[SkillLoadout.Cores] == middleA, "the key order is saved; dragging back restores it");

            // Taking gear off: what no longer fits comes back off, the last learned first; the run's free core stays.
            Give(8, 2);
            Check(growth.Level(other, 0) == 0 && growth.Level(main, 1) == 1 && player.Skills[other] == null && player.Skills[SkillLoadout.Cores] != null,
                $"{Name(next)} down to 2: the {PlayerController.RouteTriggerLabel(other)} core (learned last) comes back off, middle A stays");
            Give(7, 2);
            disk = JsonUtility.FromJson<CampaignState>(File.ReadAllText(CampaignState.SavePath)).GrowthFor(hero);
            Check(growth.Level(main, 1) == 0 && growth.Level(main, 0) == 1 && growth.order.Count == 0 &&
                SkillLoadout.Unlearned(player, SkillLoadout.Cores) != null && disk.Level(main, 1) == 0,
                $"{Name(own)} under 8: middle A comes back off too and the save says so; the run's own core stays");
            Give(8, 2);
            Check(level.StudySoloSkill(main, 1), "with the gear back, middle A can be learned again");

            // 六条路线都能学: another route's middle A goes on the first empty key (4, 第 5 阶段), the 技能板 moves it to key 3,
            // and its 搓招 casts it there
            Give(100, 100, 100);
            int otherA = RunSkillGrowth.Node(other, 1);
            string otherId = PracticeSkillBook.GuideId(hero, other, 1);
            Check(level.StudySoloSkill(other, 0) && level.StudySoloSkill(other, 1) && growth.KeyOf(otherA) == 3 &&
                player.Skills[SkillLoadout.Cores + 3] != null && player.Kit.KnowsGuide(otherId) && growth.KeyOf(RunSkillGrowth.Node(main, 2)) == 1,
                $"another route's middle A ({otherId}) is learned in the run and lands on the first empty key, 4");
            var hud = UnityEngine.Object.FindAnyObjectByType<LevelHud>();
            for (int f = 0; f < 4; f++) yield return null;   // the row has seen what sits where
            int flashes = hud ? hud.SlotFlashes : 0;
            Check(level.PlaceSoloKey(2, otherA) && growth.KeyOf(otherA) == 2 && growth.KeyOf(RunSkillGrowth.Node(main, 3)) == 3 &&
                player.Skills[SkillLoadout.Cores + 2] != null && !level.PlaceSoloKey(0, RunSkillGrowth.Node(main, 3)),
                "the 技能板 puts it on key 3 (the two keys trade: key 4 gets the main ultimate); an unlearned move cannot be placed");
            var placed = player.Skills[SkillLoadout.Cores + 2];
            for (int f = 0; f < 3; f++) yield return null;
            Check(hud && hud.SlotFlashes == flashes + 1, $"key 3 got a learned move: its cell flashes with a chime, no words (key 4's ultimate is not learned: no flash) ({(hud ? hud.SlotFlashes - flashes : -1)} flashes)");
            // 5e (搓招跟着槽走): on key 3 it answers to slot 3's 搓招, not to its own any more
            Skill Rub(string full)
            {
                player.ResetCombatCommands();
                foreach (char step in full.Substring(0, full.Length - 1))
                {
                    player.SampleCombatDirections(step switch { 'F' => Vector2.right * player.Facing, 'B' => Vector2.left * player.Facing,
                        'U' => Vector2.up, _ => Vector2.down });
                    player.SampleCombatDirections(Vector2.zero);
                }
                var found = player.FindCombatCommand(full[full.Length - 1], out _);
                player.ResetCombatCommands();
                return found;
            }
            string slotMotion = growth.SlotCommand(2), ownMotion = SkillCommandCatalog.Own(otherId);
            var commanded = Rub(slotMotion);
            var byOwn = ownMotion != slotMotion ? Rub(ownMotion) : null;
            Check(placed != null && commanded == placed && byOwn != placed && slotMotion == SkillCommandCatalog.SlotDefaults[2],
                $"on key 3 slot 3's 搓招 {SkillCommandCatalog.Words(slotMotion, "、")} finds it ({commanded?.name ?? "nothing"}), its own {SkillCommandCatalog.Words(ownMotion, "、")} no longer does ({byOwn?.name ?? "nothing"})");
            // 录搓招 on the 技能板 changes the slot's: the move keeps answering to whatever slot 3 has
            Check(level.SetSoloCommand(2, SkillCommandCatalog.SlotDefaults[4]) && growth.SlotCommand(2) == SkillCommandCatalog.SlotDefaults[4] &&
                growth.SlotCommand(4) == SkillCommandCatalog.SlotDefaults[2] && Rub(growth.SlotCommand(2)) == placed,
                $"录搓招 gives slot 3 {SkillCommandCatalog.Words(growth.SlotCommand(2), "、")} (slot 5 takes its old one) and the move follows");
            for (int f = 0; f < 3; f++) yield return null;
            RowStands("key 3's 搓招 changed", growth, player);
            level.SetSoloCommand(2, SkillCommandCatalog.SlotDefaults[2]);
            Give(8, 2);
            Check(growth.Level(other, 1) == 0 && growth.Level(other, 0) == 0 && growth.Level(main, 1) == 1,
                "with the gear back down, the other route's middle A and core come back off, the last learned first");
            Check(!level.MerchantHere && !level.TradeSolo(StudyResource.Order(main)[0], true), "no resource trade in the solo run");

            // 第九十二段: with all eight keys holding learned moves, the next move stays off the row; no key, no slot, but
            // its 搓招 casts it
            Give(100, 100, 100);
            int pops = hud ? hud.OffRowPops : 0;
            int offNode = -1;
            for (int node = 0; node < RunSkillGrowth.Nodes && offNode < 0; node++)
            {
                int r = node / RunSkillGrowth.Stages, st = node % RunSkillGrowth.Stages;
                if (st == 0 || !SkillLoadout.Learnable(hero, r, st)) continue;
                if (growth.Level(r, 0) <= 0) level.StudySoloSkill(r, 0);
                if (st == 3 && growth.Level(r, 1) <= 0 && growth.Level(r, 2) <= 0) continue;
                if (growth.Level(r, st) <= 0 && level.StudySoloSkill(r, st) && growth.KeyOf(node) < 0) offNode = node;
            }
            bool full = Enumerable.Range(0, RunSkillGrowth.Keys).All(k => growth.KeyNode(k) >= 0 && growth.Level(growth.KeyNode(k) / RunSkillGrowth.Stages, growth.KeyNode(k) % RunSkillGrowth.Stages) > 0);
            for (int f = 0; f < 3; f++) yield return null;
            RowStands("all eight keys learned", growth, player);
            Check(hud && hud.OffRowPops > pops, "the move learned past the eighth lights up past the row's end and folds away, with a chime");
            string offId = offNode < 0 ? null : PracticeSkillBook.GuideId(hero, offNode / RunSkillGrowth.Stages, offNode % RunSkillGrowth.Stages);
            var offSkill = offId != null ? player.Kit.OffRowSkill(offId) : null;
            Check(full && offNode >= 0 && offSkill != null && !Enumerable.Range(0, PracticeSkillBook.Slots).Any(i => player.Skills[i] == offSkill),
                $"all eight keys learned, the next move ({offId}) stays off the row but keeps its skill");
            // 5e: off the row it keeps its own 搓招 (or that one's stand-in when a slot uses it)
            string offFull = offNode < 0 ? "" : growth.Motion(offNode / RunSkillGrowth.Stages, offNode % RunSkillGrowth.Stages);
            bool offRuled = offFull.Length >= 2;
            char offPress = offRuled ? offFull[offFull.Length - 1] : '\0';
            string offDirections = offRuled ? offFull.Substring(0, offFull.Length - 1) : "";
            player.ResetCombatCommands();
            foreach (char step in offDirections)
            {
                player.SampleCombatDirections(step switch { 'F' => Vector2.right * player.Facing, 'B' => Vector2.left * player.Facing,
                    'U' => Vector2.up, _ => Vector2.down });
                player.SampleCombatDirections(Vector2.zero);
            }
            var offCommanded = offRuled ? player.FindCombatCommand(offPress, out _) : null;
            player.ResetCombatCommands();
            Check(offSkill != null && offCommanded == offSkill,
                $"its 搓招 {SkillCommandCatalog.Words(offFull, "、")} finds it off the row ({offCommanded?.name ?? "nothing"})");
            Give(8, 2);

            // The full build on a separate copy of the same hero: enough gear for the main branch at Lv5 and the other ultimates.
            Give(100, 100, 100);
            var simulated = new RunSkillGrowth();
            simulated.Ensure(hero, 1);
            simulated.bag = bag;
            simulated.AutoStudy(hero);
            var take = simulated.Used;
            Check(Enumerable.Range(0, RunSkillGrowth.Stages).All(stage => simulated.Level(main, stage) == RunSkillGrowth.MaxLevel) &&
                simulated.levels.Count(v => v > 0) == RunSkillGrowth.Stages && simulated.spent.Sum() == 0,
                $"companion auto study keeps to the main branch and maxes its four moves from the gear ({take})");
            player.BindRunSkills(simulated);
            Check(player.Skills.Count(s => s != null) == 4 && Enumerable.Range(0, 4).All(stage =>
                player.RunSkillLevel(PracticeSkillBook.GuideId(hero, main, stage)) == 5), "all four learned moves resolve on the live actor");
            yield return new WaitForSecondsRealtime(.3f);
            var core = player.Skills[main];
            int uses = core.Uses;
            player.PressSlot(main);
            float castDeadline = Time.realtimeSinceStartup + 8f;
            while (core.Uses == uses && Time.realtimeSinceStartup < castDeadline) yield return null;
            float expected = core.cooldown * RunSkillTuning.Cooldown(5) * player.GearCooldownScale;
            Check(core.Uses > uses && Mathf.Approximately(core.EffectiveCooldown, expected),
                $"cast the rank-five core with its level and the gear's cooldown cut ({core.EffectiveCooldown:0.###} vs {expected:0.###})");
            simulated.Ensure(hero, 2);
            Check(simulated.levels.Sum() == 1 && simulated.Level(main, 0) == 1 && simulated.order.Count == 0,
                "the next playthrough resets levels and the learning order");
            Give(8, 2);
            player.BindRunSkills(growth);

            // Defeat (CampaignState.Fall, the lead 12-17: back to camp, the next run starts at chapter 1): 经费 gone;
            // resources and levels kept. Waits until the save on disk says so, not for restingAtCamp (Fall clears it).
            RunState.Current.AddCurrency(100);
            int carried = RunState.Current.Currency;
            float invulnerable = Time.realtimeSinceStartup + 3f;
            while (player.Invulnerable && Time.realtimeSinceStartup < invulnerable) yield return null;
            player.TakeHit(99999, player.Body.x + 1, false);
            float fallDeadline = Time.realtimeSinceStartup + 5f;
            CampaignState saved = null;
            while (Time.realtimeSinceStartup < fallDeadline)
            {
                var now = CampaignState.Current;
                if (now.chapter == 0 && now.nextChapter == 1 && RunState.Current.Currency == 0)
                {
                    saved = JsonUtility.FromJson<CampaignState>(File.ReadAllText(CampaignState.SavePath));
                    if (saved.chapter == 0 && saved.nextChapter == 1) break;
                }
                yield return null;
            }
            disk = saved?.GrowthFor(hero);
            var after = CampaignState.Current;
            Check(carried > 0 && RunState.Current.Currency == 0 && after.chapter == 0 && after.nextChapter == 1 &&
                saved != null && saved.chapter == 0 && saved.nextChapter == 1 && disk.Level(main, 0) == 1,
                $"defeat returns to camp (chapter {after.chapter}, next {after.nextChapter}) and clears the 经费 ({RunState.Current.Currency})");
        }
    }
}
#endif
