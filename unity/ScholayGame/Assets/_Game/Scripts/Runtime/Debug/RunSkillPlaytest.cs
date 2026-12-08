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
        }

        void OnDestroy() => PlayerController.PassiveOffInProbe = false;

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
                Enumerable.Range(0, RunSkillGrowth.Keys).All(key => two.KeyNode(key) == RunSkillGrowth.Node(route, key + 1)),
                "a version 2 save moves its four levels onto the main branch, keeps its backpack and spend, and puts A, B, ultimate on keys 1-3");
            int side = (route + 1) % RunSkillGrowth.Routes;
            var empty = new RunSkillGrowth();
            empty.Ensure("rhino", 1);
            Check(Enumerable.Range(0, RunSkillGrowth.Routes).All(r =>
                    RunSkillGrowth.Recipe(r, 0, 1).Sum() == 1 && RunSkillGrowth.Recipe(r, 0, 1)[StudyResource.Order(r)[0]] == 1) &&
                two.StudyBlock("rhino", side, 0) == null && two.StudyBlock("rhino", side, 1) == "未开放" &&
                empty.StudyBlock("rhino", side, 0) == StudyResource.Names[StudyResource.Order(side)[0]] + "不足",
                "every route's core is learnable for one of its own resource; other branches' middle moves stay closed");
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
            Check(Enumerable.Range(0, SkillLoadout.Count).All(slot => (SkillLoadout.Unlearned(player, slot) != null) == (slot != main)) &&
                SkillLoadout.Unlearned(player, SkillLoadout.Cores + 2) == PracticeSkillBook.GuideId(hero, main, 3),
                "the row shows the other five cores and the main branch's A, B, ultimate greyed until learned");

            int companion = (index + 1) % CharacterDef.Roster.Count;
            Check(level.ToggleRecruit(companion), "recruit an independent companion at camp");
            CampaignState.Current.Save();
            player.Teleport(LevelDirector.ExitX, 1.2f, 1);
            yield return PlaytestReadiness.Room(Campaign.Chapters[0].roomNormal, level);
            level = FindFirstObjectByType<LevelDirector>();
            growth = level.SoloGrowth;
            player = level.Player;
            Check(!level.StudyOpen || level.EnemiesAlive == 0, "study stays closed while enemies are alive");
            if (level.EnemiesAlive > 0) Check(!level.StudySoloSkill(main, 0), "a study request mid-fight is refused");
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
            float meters = growth.meters.Sum() + growth.HeldTotal + ResourceField.Solo.Sum(d => d.amount);
            float allyMeters = ally.RunGrowth.meters.Sum() + ally.RunGrowth.HeldTotal + ally.RunGrowth.spent.Sum();
            Check(meters > .5f && allyMeters > .5f, $"kills filled the leader's ({meters:0.##}) and the companion's ({allyMeters:0.##}) drop meters");

            // Fixture: exactly one middle move's worth of resources.
            var order = StudyResource.Order(main);
            foreach (var d in ResourceField.Solo.ToArray()) { player.Teleport(d.x, d.depth, 1); yield return null; yield return null; }
            Check(ResourceField.Solo.Count == 0, "walking over the drops picks them up");
            for (int r = 0; r < StudyResource.Count; r++) growth.Take(r, growth.Held(r));
            growth.Add(order[0], 1); growth.Add(order[1], 2);
            Check(!level.StudySoloSkill(main, 3) && !level.StudySoloSkill(main, 2), "reject the ultimate before a middle move and middle B without its resource");
            Check(level.StudySoloSkill(main, 1) && !level.StudySoloSkill(main, 1), "study middle A once, then the backpack is empty");
            Check(player.Skills.Count(s => s != null) == 2 && player.Skills[SkillLoadout.Cores] != null && growth.HeldTotal == 0 &&
                growth.Spent(order[0]) == 1 && growth.Spent(order[1]) == 2, "middle A on key 1 (slot 7), its recipe paid and counted as spent");
            var disk = JsonUtility.FromJson<CampaignState>(File.ReadAllText(CampaignState.SavePath)).GrowthFor(hero);
            Check(disk.Level(main, 1) == 1 && disk.HeldTotal == 0 && disk.Spent(order[1]) == 2, "the new level and the spend were saved together");

            // The tree's General layer: another route's core costs one of its own resource and lands on its universal input.
            int other = (main + 3) % RunSkillGrowth.Routes, otherResource = StudyResource.Order(other)[0];
            growth.Add(otherResource, 1);
            Check(level.StudySoloSkill(other, 0) && growth.Held(otherResource) == 0 && player.Skills[other] != null &&
                player.Kit.KnowsGuide(PracticeSkillBook.GuideId(hero, other, 0)) && !level.StudySoloSkill(other, 1),
                $"learn the {PlayerController.TriggerLabel(other)} core for one {StudyResource.Names[otherResource]}; its branch's middle moves stay closed");

            // Dragging on the row: number keys 1 and 3 trade moves; middle A keeps its live skill (and cooldown).
            var middleA = player.Skills[SkillLoadout.Cores];
            Check(level.ArrangeSoloKeys(0, 2) && player.Skills[SkillLoadout.Cores + 2] == middleA && player.Skills[SkillLoadout.Cores] == null &&
                SkillLoadout.Unlearned(player, SkillLoadout.Cores) == PracticeSkillBook.GuideId(hero, main, 3) &&
                player.CampSkillBar.At(SkillLoadout.Cores + 2)?.skill == middleA,
                "dragging key 1 onto key 3 moves middle A there with its live skill; key 1 shows the ultimate greyed");
            disk = JsonUtility.FromJson<CampaignState>(File.ReadAllText(CampaignState.SavePath)).GrowthFor(hero);
            Check(disk.KeyNode(0) == RunSkillGrowth.Node(main, 3) && disk.KeyNode(2) == RunSkillGrowth.Node(main, 1) &&
                level.ArrangeSoloKeys(0, 2) && player.Skills[SkillLoadout.Cores] == middleA, "the key order is saved; dragging back restores it");

            // Backpack drop: the dropper cannot re-take it until stepping away; then anyone can.
            growth.Add(order[2], 1);
            Check(level.DropSoloResource(order[2]) && growth.Held(order[2]) == 0 && ResourceField.Solo.Count == 1, "drop one resource on the floor");
            yield return null; yield return null;
            Check(ResourceField.Solo.Count == 1, "the dropper does not pick it straight back up");
            var pile = ResourceField.Solo[0];
            player.Teleport(pile.x + 3f, pile.depth, 1); yield return null; yield return null;
            player.Teleport(pile.x, pile.depth, 1); yield return null; yield return null;
            Check(ResourceField.Solo.Count == 0 && growth.Held(order[2]) == 1, "after stepping away it can be picked up again");
            RunState.Current.AddCurrency(100);
            Check(!level.MerchantHere && !level.TradeSolo(order[0], true), "no merchant in an ordinary room");

            // The full build on a separate copy of the same hero.
            var simulated = new RunSkillGrowth();
            simulated.Ensure(hero, 1);
            for (int r = 0; r < StudyResource.Count; r++) simulated.Add(r, 30);
            simulated.AutoStudy(hero);
            int spent = simulated.spent.Sum();
            Check(Enumerable.Range(0, RunSkillGrowth.Stages).All(stage => simulated.Level(main, stage) == RunSkillGrowth.MaxLevel) &&
                simulated.levels.Count(v => v > 0) == RunSkillGrowth.Stages && spent == 52,
                $"companion auto study keeps to the main branch and maxes its four moves for 52 ({spent})");
            Check(Enumerable.Range(0, 3).All(r => simulated.Tier(r) == 2) && simulated.Crossed(0, 1) && simulated.Crossed(1, 2) && simulated.Crossed(0, 2),
                "every discipline at tier 2 and all three crossings active");
            player.BindRunSkills(simulated);
            Check(player.Skills.Count(s => s != null) == 4 && Enumerable.Range(0, 4).All(stage =>
                player.RunSkillLevel(PracticeSkillBook.GuideId(hero, main, stage)) == 5), "all four learned moves resolve on the live actor");
            Check(player.maxHp == 120, $"塔吉巴 tier 2 raises max HP to 120 ({player.maxHp})");
            yield return new WaitForSecondsRealtime(.3f);
            var core = player.Skills[main];
            int uses = core.Uses;
            player.PressSlot(main);
            float castDeadline = Time.realtimeSinceStartup + 8f;
            while (core.Uses == uses && Time.realtimeSinceStartup < castDeadline) yield return null;
            float expected = core.cooldown * RunSkillTuning.Cooldown(5) * (1f - GrowthBonuses.CooldownCut[2]);
            Check(core.Uses > uses && Mathf.Approximately(core.EffectiveCooldown, expected),
                $"cast the rank-five core with level and 符巫姆 cooldown cuts ({core.EffectiveCooldown:0.###} vs {expected:0.###})");
            simulated.Ensure(hero, 2);
            Check(simulated.levels.Sum() == 1 && simulated.Level(main, 0) == 1 && simulated.HeldTotal == 0 && simulated.spent.Sum() == 0,
                "the next playthrough resets levels, resources and discipline spend");
            player.BindRunSkills(growth);

            // Defeat: back to camp, 经费 gone; resources and levels kept.
            int carried = RunState.Current.Currency;
            float invulnerable = Time.realtimeSinceStartup + 3f;
            while (player.Invulnerable && Time.realtimeSinceStartup < invulnerable) yield return null;
            player.TakeHit(99999, player.Body.x + 1, false);
            float fallDeadline = Time.realtimeSinceStartup + 3f;
            while (!CampaignState.Current.restingAtCamp && Time.realtimeSinceStartup < fallDeadline) yield return null;
            disk = JsonUtility.FromJson<CampaignState>(File.ReadAllText(CampaignState.SavePath)).GrowthFor(hero);
            Check(carried > 0 && RunState.Current.Currency == 0 && CampaignState.Current.restingAtCamp && disk.Level(main, 1) == 1 && disk.Held(order[2]) == 1,
                "defeat returns to camp, clears the 经费, keeps resources and levels");
        }
    }
}
#endif
