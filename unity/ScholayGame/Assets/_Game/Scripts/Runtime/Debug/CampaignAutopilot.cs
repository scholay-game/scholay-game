using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Automated walk through the whole campaign (all three playthroughs and the hidden fight): every room is entered,
    /// photographed, cleared and left through its exit, and every story page turns itself. Checks the flow, not the
    /// combat: the interlude after chapters 1-5 and no camp between chapters, the hidden area on the third journey,
    /// every scene of the story script played (planning/剧情脚本.md), the 《阿魈》 card unlocked. The player's save and
    /// collection are backed up and restored. Screenshots (each room, each scene's first page) and report.txt go to
    /// <repo>/outputs/unity-campaign/.
    ///
    /// Real combat (-campaign-real, 0.2.0 M4): the enemies fight back and CampaignBot plays the hero with the real skill
    /// row, so the report gets each chapter's fighting time, defeats (RunData.Deaths) and drops. A defeat goes back to
    /// camp and the room is fought again, as in play; after -campaign-max-deaths defeats in one room (or a room that
    /// outlasts its time limit) the autopilot clears that room itself and the chapter counts it as assisted. Runs one
    /// playthrough, from -campaign-cycle / -campaign-chapter to the playthrough's final. Story and art checks stay on.
    ///
    /// An older save (-campaign-continue, 0.2.0 M6): the run does not start a fresh save, it walks on from the one already
    /// in -scholayDataPath (a copy of a save an earlier version wrote), to the campaign's end or through playthrough
    /// -campaign-until-cycle. It checks that the save's study levels, backpack and spend survived the load, and leaves the
    /// save it ended on beside the report (continued-campaign.json). A fresh batch process only: the save is read once.
    public class CampaignAutopilot : MonoBehaviour
    {
        public static bool Requested, Done;
        public static string Report = "";
        static CampaignAutopilot running;
        /// The report so far (tools/unity check campaign prints it while the walk goes on).
        public static string Partial => running ? running.log.ToString() : Report;
        // Options. The batch run (CampaignPlaytest) reads them from the command line; the editor's check runner sets them.
        //   Hero -campaign-hero <roster index>, Cycle -campaign-cycle <1-3>, Chapter -campaign-chapter <0-8>
        //   (0 = the playthrough's camp), UntilChapter -campaign-until-chapter <n>, MaxDeaths -campaign-max-deaths <n>,
        //   RealCombat -campaign-real, Bosses -campaign-bosses <prefix,prefix> (a chapter whose pool has one of them draws
        //   it instead of a random one: runs to compare meet the same bosses), Reaction -campaign-reaction <seconds> (how long
        //   after a warning shows the bot acts on it: CampaignBot.Reaction, .25 unless set), Hold -campaign-hold <seconds>
        //   (the bot holds J that long for a charged shot instead of tapping: CampaignBot.Hold), Shop -campaign-shop (at the
        //   merchant the hero spends its 经费 on what its next study is short of; by default it never trades),
        //   UntilCycle -campaign-until-cycle <1-3> (stop once that playthrough is finished, instead of the starting one),
        //   Continue -campaign-continue (keep the save in the data folder and walk on from where it stands).
        //   -1 / null = not set.
        public static int Hero = -1, Cycle = -1, Chapter = -1, UntilChapter = -1, MaxDeaths = -1, UntilCycle = -1;
        public static bool? RealCombat, Shop, Continue;
        /// The save as it stood before the game was started, set by the batch entry point (CampaignPlaytest): entering
        /// a room can write the save again before this component starts, and -campaign-continue checks against the
        /// file an earlier version wrote. Null: read the file when the run starts.
        public static string SaveBefore;
        public static string Bosses;
        public static float Reaction = -1f, Hold = -1f;
        const int MaxRooms = 160;
        const float StoryLimit = 120f;   // the longest scene (the liger's end) reads in well under a minute
        // real combat: a room attempt longer than this is stuck (the bot cannot reach or hurt something)
        const float RoomLimit = 300f, BossRoomLimit = 600f;

        /// How long the batch run may take before CampaignPlaytest gives up.
        public static double TimeLimit => Option(RealCombat, "-campaign-real") ? 3 * 3600 : 1800;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested || FindFirstObjectByType<CampaignAutopilot>()) return;
            Done = false;
            new GameObject("CampaignAutopilot").AddComponent<CampaignAutopilot>();
        }

        readonly StringBuilder log = new StringBuilder();
        readonly HashSet<string> photographed = new HashSet<string>();
        string outDir, backup, collectionBackup;
        int fails;
        readonly SortedDictionary<int, int> resourcesByCycle = new SortedDictionary<int, int>();
        // the leader's floor drops per playthrough and chapter (0 = camp, 7 = final, 8 = hidden fight): [文献, 数据, 样本, lost]
        readonly SortedDictionary<(int cycle, int chapter), int[]> dropsByChapter = new SortedDictionary<(int, int), int[]>();
        readonly HashSet<string> cardsChecked = new HashSet<string>();
        readonly List<string> missingArt = new List<string>();
        // command line: -campaign-hero <roster index> picks the solo hero, -campaign-until-chapter <n> stops the starting
        // journey once chapter n is done (a short run that only checks the opening chapters)
        int hero = -1, untilChapter;
        bool stoppedEarly;
        // where the run starts and whether it walks every journey (the default) or only the starting one
        int startCycle = 1, startChapter, endCycle = 1;
        bool real, wholeCampaign, cycleDone, shop, continued;
        // what the merchant sold the hero per playthrough: [文献, 数据, 样本, 经费 paid] (Shop)
        readonly SortedDictionary<int, int[]> boughtByCycle = new SortedDictionary<int, int[]>();
        int maxDeaths;
        string[] bosses;   // -campaign-bosses

        // real combat, per playthrough and chapter
        sealed class ChapterCombat
        {
            public float fight;              // seconds of fighting (story pages and walking to the exit left out)
            public int rooms, tries, deaths, assisted, hits, dodges, skills;
            public string levels = "";       // the hero's skill levels when the chapter was left
            public string spent = "", held = "";   // study resources spent so far and left in the backpack (文献/数据/样本)
            public readonly Dictionary<string, int> hitsBy = new Dictionary<string, int>();   // HitSource -> hits
            // damage the hero and its summons dealt while the bot fought, by source; the bot's seconds by what it was doing
            public readonly Dictionary<DamageSource, long> dealt = new Dictionary<DamageSource, long>();
            public readonly Dictionary<string, float> doing = new Dictionary<string, float>();
        }
        readonly SortedDictionary<(int cycle, int chapter), ChapterCombat> combat = new SortedDictionary<(int, int), ChapterCombat>();
        readonly Dictionary<string, int> roomDefeats = new Dictionary<string, int>();   // "playthrough/chapter/step" -> defeats there

        int roomDrops;

        int[] Tally(CampaignState s)
        {
            if (!dropsByChapter.TryGetValue((s.playthrough, s.chapter), out var t))
                dropsByChapter[(s.playthrough, s.chapter)] = t = new int[StudyResource.Count + 1];
            return t;
        }

        ChapterCombat Combat(CampaignState s)
        {
            if (!combat.TryGetValue((s.playthrough, s.chapter), out var c)) combat[(s.playthrough, s.chapter)] = c = new ChapterCombat();
            return c;
        }

        void CountDrop(ResourceDrop drop)
        {
            if (drop.lockSeat >= 0) return;   // put back down from the backpack, not new
            Tally(CampaignState.Current)[drop.resource] += drop.amount;
            roomDrops += drop.amount;
        }

        void OnDestroy()
        {
            ResourceField.Dropped -= CountDrop;
            CombatEvents.Hurt -= OnHurt;
            CombatEvents.Hit -= OnHit;
            if (running == this) running = null;
        }

        static int Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name && int.TryParse(args[i + 1], out int v)) return v;
            return -1;
        }

        static int Option(int set, string name) => set >= 0 ? set : Arg(name);
        static string Option(string set, string name)
        {
            if (set != null) return set;
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : "";
        }
        static bool Option(bool? set, string name) => set ?? System.Array.IndexOf(System.Environment.GetCommandLineArgs(), name) >= 0;
        static float Option(float set, string name)
        {
            if (set > 0f) return set;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                                                      System.Globalization.CultureInfo.InvariantCulture, out float v)) return v;
            return -1f;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            running = this;
            Application.targetFrameRate = 60;
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../outputs/unity-campaign"));
            Directory.CreateDirectory(outDir);
            backup = SaveBefore ?? (File.Exists(CampaignState.SavePath) ? File.ReadAllText(CampaignState.SavePath) : null);
            SaveBefore = null;
            collectionBackup = File.Exists(StoryCollection.SavePath) ? File.ReadAllText(StoryCollection.SavePath) : null;
            continued = Option(Continue, "-campaign-continue");
            if (continued && backup == null)
            {
                Fail($"-campaign-continue: no save at {CampaignState.SavePath}");
                Finish();
                yield break;
            }
            if (!continued) CampaignState.Reset();
            hero = Option(Hero, "-campaign-hero");
            untilChapter = Mathf.Max(0, Option(UntilChapter, "-campaign-until-chapter"));
            real = Option(RealCombat, "-campaign-real");
            int cycle = Option(Cycle, "-campaign-cycle"), chapter = Option(Chapter, "-campaign-chapter");
            int untilCycle = Option(UntilCycle, "-campaign-until-cycle");
            if (continued)
            {   // the save decides where the walk starts
                cycle = chapter = -1;
                startCycle = Mathf.Clamp(CampaignState.Current.playthrough, 1, Campaign.Playthroughs);
                startChapter = Mathf.Clamp(CampaignState.Current.chapter, 0, 8);
            }
            else
            {
                startCycle = Mathf.Clamp(cycle < 0 ? 1 : cycle, 1, Campaign.Playthroughs);
                startChapter = Mathf.Clamp(chapter < 0 ? 0 : chapter, 0, 8);
            }
            endCycle = untilCycle > 0 ? Mathf.Clamp(untilCycle, startCycle, Campaign.Playthroughs) : startCycle;
            wholeCampaign = !real && cycle < 0 && chapter < 0 && untilCycle <= 0;
            int defeats = Option(MaxDeaths, "-campaign-max-deaths");
            maxDeaths = defeats > 0 ? defeats : 3;
            float reaction = Option(Reaction, "-campaign-reaction");
            CampaignBot.Reaction = reaction > 0f ? reaction : CampaignBot.DefaultReaction;
            float hold = Option(Hold, "-campaign-hold");
            CampaignBot.Hold = hold > 0f ? hold : 0f;
            shop = Option(Shop, "-campaign-shop");
            bosses = Option(Bosses, "-campaign-bosses").Split(new[] { ',', '/' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (hero >= 0 && hero < CharacterDef.Roster.Count) { CampaignState.Current.soloCharacter = hero; CampaignState.Current.Save(); }
            if (!continued && (startCycle > 1 || startChapter > 0)) CampaignState.JumpTo(startChapter, startCycle);
            var def = CharacterDef.Roster[Mathf.Clamp(CampaignState.Current.soloCharacter, 0, CharacterDef.Roster.Count - 1)];
            log.AppendLine($"hero {def.id} {def.displayName}" + (real ? ", real combat (solo, no companions)" : "") +
                           (continued ? $", continuing the save 「{CampaignState.Current.Summary()}」" : "") +
                           (wholeCampaign && !continued ? "" : $", from playthrough {startCycle} {Where(startChapter)}") +
                           (wholeCampaign ? "" : $" through playthrough {endCycle}") +
                           (untilChapter > 0 ? $", stopping after chapter {untilChapter}" : "") +
                           (bosses.Length > 0 ? ", bosses " + string.Join(",", bosses) + " where a chapter has them" : ""));
            if (real)
                log.AppendLine($"tuning: playthrough strength {CycleBalance.StrengthOf(startCycle):0.##}, boss enrage at " +
                               $"{CycleBalance.EnrageOf(startCycle):0.##} health, {CycleBalance.ElitesOf(startCycle)} elite(s) per elite wave; " +
                               $"a room is cleared for the hero after {maxDeaths} defeat(s) or {RoomLimit:0} s ({BossRoomLimit:0} s for a boss); " +
                               $"the bot acts {CampaignBot.Reaction:0.00} s after a warning shows" +
                               (CampaignBot.Hold > 0f ? $" and holds J {CampaignBot.Hold:0.00} s for each shot" : "") +
                               (shop ? "; at the merchant it buys what its next study is short of" : ""));
            if (continued) CheckLoadedGrowth(def.id);
            else StoryCollection.Clear();   // a continued save keeps the cards its player had
            ResourceField.Dropped += CountDrop;
            StoryCard.AutoAdvanceSeconds = 1.0f;   // at least a second a page: a scene can end a room soon after a death,
            StoryCard.Log.Clear();                 // and reloading while death effects are pending deadlocks the editor
            if (real && DeveloperSkillAccess.Enabled)
            {   // batch mode hands out every skill and no drops unless asked not to
                Fail("real combat plays the real skill row and drops: add -campaign-progression");
                Finish();
                yield break;
            }
            if (real && !CampaignBot.CanSeeWarnings)
            {
                Fail("CampaignBot cannot read the enemies' warned areas (Enemy.markedArea / timer / bossMove renamed?)");
                Finish();
                yield break;
            }
            Enemy.AiPaused = !real;
            // the scene was built before the reset: reload it so it shows the fresh save's first room
            LevelDirector last = FindFirstObjectByType<LevelDirector>();
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
            yield return null;

            NodeKind previous = NodeKind.Hub;
            int previousChapter = 0;
            for (int room = 0; room < MaxRooms; room++)
            {
                float t0 = Time.realtimeSinceStartup;
                LevelDirector d = null;
                while (Time.realtimeSinceStartup - t0 < (real ? 20f : 10f))   // a defeat fades out before the camp loads
                {
                    d = FindFirstObjectByType<LevelDirector>();
                    if (d && d != last && d.Player && d.Story) break;
                    yield return null;
                }
                if (!d || d == last || !d.Story) { Fail($"room {room}: level did not load"); break; }
                last = d;
                if (real) WatchDoor(d);
                // Real combat leaves the pause to the game: a story page at the door holds the enemies (StoryCard), as in
                // play. Until 2026-12-06 this unpaused them under the page, and the 猿骑士 charged the waiting hero (the
                // 12-05 baseline's hits "from nowhere" in the second final, planning/二周目数值台账.md).
                if (!real) Enemy.AiPaused = true;
                d.Player.keyboardEnabled = false;
                var s = CampaignState.Current;
                var n = d.Node;
                // the chapter's boss is drawn once and kept in the save until its room: naming it before then is enough
                if (n.chapter != null && n.kind != NodeKind.Boss)
                    foreach (var b in n.chapter.bosses)
                        if (System.Array.IndexOf(bosses, b.prefix) >= 0) s.bossPick = b.prefix;
                if (untilChapter > 0 && s.playthrough == startCycle && n.kind == NodeKind.Normal && (n.chapter?.number ?? 0) > untilChapter)
                {
                    log.AppendLine($"stopped at chapter {n.chapter.number} as asked");
                    stoppedEarly = true;
                    break;
                }
                var route = s.Route();
                if (route.Rooms[route.Current] != n.kind)
                    Fail($"room {room}: the route does not match the loaded room {n.kind}");
                var predictedNext = route.Rooms[route.Next];
                string tag = $"p{s.playthrough}-{room:D3}-{d.CurrentRoom}";

                // the flow between chapters: boss -> interlude (chapters 1-5) -> straight into the next chapter
                if (previous == NodeKind.Boss && previousChapter < Campaign.Chapters.Length && n.kind != NodeKind.Interlude)
                    Fail($"{tag}: chapter {previousChapter} boss led to {n.kind}, not its interlude");
                if (previous == NodeKind.Interlude && n.kind != NodeKind.Normal)
                    Fail($"{tag}: an interlude led to {n.kind}, not the next chapter");
                if (n.kind == NodeKind.Normal && s.step == 0 && n.chapter?.number == 4 && s.playthrough == 3 && d.CurrentRoom != n.chapter.hiddenNormal)
                    Fail($"{tag}: the third journey's chapter 4 is not the hidden area");

                yield return new WaitForSecondsRealtime(0.6f);
                bool painted = d.assets.Room(d.CurrentRoom) != null;
                var line = $"{tag,-28} {n.kind,-9} art {(painted ? "yes" : "NO ")}";
                // photograph each room the first time it shows up (the hidden area only exists on the third journey)
                // and every final
                bool firstVisit = photographed.Add("room-" + d.CurrentRoom);
                if (firstVisit || n.kind == NodeKind.Final) Capture(tag);

                // the story at the door (an opening, the interlude's talk, a final's first words) turns itself
                int before = d.Story.Shown;
                yield return WatchStory(d);

                // clear every wave (a story boss holds at zero and its scene may end the room by itself)
                var seen = new HashSet<string>();
                if (real)
                {
                    yield return RealFight(d, s, n, tag, firstVisit, seen);
                    if (fightDefeated)
                    {   // back to camp, and the room again after it (the camp keeps the checkpoint)
                        line += $"  DEFEATED after {fightSeconds:0} s" + (seen.Count > 0 ? "  enemies " + string.Join(",", seen.Where(x => x != "boss-shot")) : "") +
                                $"  hit by {fightHits}";
                        log.AppendLine(line);
                        Debug.Log("[CampaignAutopilot] " + line);
                        previous = NodeKind.Hub;
                        previousChapter = 0;
                        continue;
                    }
                    line += fightAssisted ? $"  ASSISTED ({fightWhy}) after {fightSeconds:0} s" : fightSeconds > 0.05f ? $"  fight {fightSeconds:0} s" : "";
                }
                else
                {
                    float tc = Time.realtimeSinceStartup;
                    while (d && !d.Cleared && !d.Completed && Time.realtimeSinceStartup - tc < StoryLimit)
                    {
                        yield return new WaitForSecondsRealtime(0.3f);
                        if (!d) break;
                        Note(d);
                        if (d.CampaignBoss && d.CampaignBoss.Alive && seen.Add("boss-shot") && (firstVisit || n.kind == NodeKind.Final))
                            Capture(tag + "-boss");
                        Finisher(d, seen);
                        if (d.Story.CurrentPage?.Segment?.key == "finish" && d.Story.CurrentPage.sceneId == "3-F" &&
                            s.Seen("3-F/finish"))
                            Fail($"{tag}: interrupted mandrill dialogue would be skipped on reload");
                    }
                }
                bool cleared = d && d.Cleared, completed = d && d.Completed;
                if (!cleared && !completed) { Fail($"{tag}: room never cleared"); break; }
                // the scenes the clear set off (a chapter card, a final's last scenes)
                yield return WatchStory(d);
                completed = !d || d.Completed;
                if (roomDrops > 0) line += $"  drops {roomDrops}";
                roomDrops = 0;
                if (completed)
                {   // the room ended before anyone could pick these up
                    int lost = 0;
                    foreach (var drop in ResourceField.Solo) lost += drop.amount;
                    if (lost > 0) { Tally(s)[StudyResource.Count] += lost; line += $" ({lost} lost)"; }
                }
                if (d && d.Story.Shown > before) line += $"  story {d.Story.Shown - before}";
                if (seen.Count > 0) { seen.Remove("boss-shot"); line += "  enemies " + string.Join(",", seen); }
                if (real && fightHits != "") line += "  hit by " + fightHits;
                if (completed && !cleared) line += "  (the story moved on)";
                log.AppendLine(line);
                Debug.Log("[CampaignAutopilot] " + line);

                if (!completed)
                {   // walk out. Wait for the death effects' delayed Destroy calls first: reloading the scene while they
                    // are pending can deadlock the editor (PreloadManager vs. SpriteRenderer cleanup), which real play
                    // never hits because walking to the exit takes seconds.
                    yield return new WaitForSecondsRealtime(3f);
                    // pick up this room's drops, then study like a companion would (new moves first, then the lowest).
                    // Left to right: a drop on the door mat (a fight that ended at the exit) walks the hero out, last.
                    var growth = d.SoloGrowth;
                    if (growth != null)
                    {
                        foreach (var drop in ResourceField.Solo.OrderBy(r => r.x).ToArray())
                        {
                            if (!d || d.Completed) break;
                            d.Player.Teleport(drop.x, drop.depth, 1f);
                            yield return null; yield return null;
                        }
                        if (!d || d.Completed) growth = null;   // out through the door: the next room studies
                        else if (ResourceField.Solo.Count > 0) { Fail($"{tag}: {ResourceField.Solo.Count} resource drops could not be picked up"); break; }
                    }
                    if (growth != null)
                    {
                        // the main branch only, so the 一周目能学到几成 numbers stay comparable with earlier runs
                        int main = SkillLoadout.OpenRoute(d.Player.Def.id);
                        var paid = new int[StudyResource.Count + 1];
                        for (int guard = 0; guard < 64; guard++)
                        {
                            int pick = -1;
                            for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
                                if (growth.StudyBlock(d.Player.Def.id, main, stage) == null && (pick < 0 || growth.Level(main, stage) < growth.Level(main, pick))) pick = stage;
                            if (pick < 0 && !(shop && BuyForStudy(d, growth, main, paid))) break;
                            if (pick < 0) continue;
                            if (!d.StudySoloSkill(main, pick)) { Fail($"{tag}: could not study stage {pick}"); break; }
                        }
                        if (paid[StudyResource.Count] > 0)
                        {
                            if (!boughtByCycle.TryGetValue(s.playthrough, out var sum)) boughtByCycle[s.playthrough] = sum = new int[StudyResource.Count + 1];
                            for (int i = 0; i < paid.Length; i++) sum[i] += paid[i];
                            string bought = $"{tag} bought {paid[0]}/{paid[1]}/{paid[2]} for {paid[StudyResource.Count]} 经费, " +
                                            $"{RunState.Current?.Currency ?? 0} left";
                            log.AppendLine(bought);
                            Debug.Log("[CampaignAutopilot] " + bought);
                        }
                        int total = growth.HeldTotal;
                        for (int r = 0; r < StudyResource.Count; r++) total += growth.Spent(r);
                        resourcesByCycle[s.playthrough] = total;
                        if (real)
                        {
                            var chapterStats = Combat(s);
                            chapterStats.levels = Levels(growth, main);
                            chapterStats.spent = $"{growth.Spent(0)}/{growth.Spent(1)}/{growth.Spent(2)}";
                            chapterStats.held = $"{growth.Held(0)}/{growth.Held(1)}/{growth.Held(2)}";
                        }
                    }
                    if (d && !d.Completed)
                    {
                        d.Player.Teleport(LevelDirector.ExitX, s.FirstChapterPracticeRoom ? DepthBody.MaxDepth - .2f : 1.2f, 1f);
                        float tw = Time.realtimeSinceStartup;
                        while (d && !d.Completed && Time.realtimeSinceStartup - tw < 5f) yield return null;
                        if (d && !d.Completed) { Fail($"{tag}: exit did not trigger"); break; }
                    }
                }
                var after = s.Route();
                if (predictedNext == NodeKind.RandomRoom)
                {
                    if (!s.ChosenSchoolBranch.HasValue) Fail($"{tag}: upper exit did not draw the next encounter");
                    else predictedNext = s.ChosenSchoolBranch.Value;
                }
                if (after.Rooms[after.Current] != predictedNext)
                    Fail($"{tag}: map predicted {predictedNext}, reached {after.Rooms[after.Current]}");
                previous = n.kind;
                previousChapter = n.chapter?.number ?? 0;
                if (!wholeCampaign && s.playthrough > endCycle) { log.AppendLine($"playthrough {endCycle} finished"); cycleDone = true; break; }
                if (s.playthrough > Campaign.Playthroughs) { log.AppendLine("reached loop mode"); break; }
            }
            var end = CampaignState.Current;
            if (stoppedEarly) { }
            else if (!wholeCampaign) { if (!cycleDone) Fail($"playthrough {endCycle} not finished (now playthrough {end.playthrough}, chapter {end.chapter})"); }
            else if (end.playthrough <= Campaign.Playthroughs || !end.hiddenCleared) Fail($"campaign not finished (playthrough {end.playthrough}, hidden {end.hiddenCleared})");
            // a continued save has part of the story behind it: the every-scene-once check needs a walk from the start
            if (wholeCampaign && !stoppedEarly && !continued) CheckStory();
            if (continued) log.AppendLine($"the save now stands at 「{end.Summary()}」");
            Finish();
        }

        static string Where(int chapter) => chapter == 0 ? "camp" : chapter == 7 ? "final" : chapter == 8 ? "hidden fight" : "chapter " + chapter;

        /// -campaign-continue: what the save file holds for this hero against what the game made of it on loading.
        /// A save from before the two-layer tree (version 2: the main route's four levels) must keep those levels on the
        /// main branch, with its backpack and its spend (RunSkillGrowth.Upgrade).
        void CheckLoadedGrowth(string heroId)
        {
            CampaignState onDisk;
            try { onDisk = JsonUtility.FromJson<CampaignState>(backup); }
            catch (System.Exception e) { Fail("the save file does not parse: " + e.Message); return; }
            var old = onDisk?.heroGrowth?.Find(g => g != null && g.heroId == heroId);
            if (old == null) { log.AppendLine($"save file: no study record for {heroId} yet"); return; }
            static string Join(int[] values) => values == null ? "-" : string.Join("/", values);
            log.AppendLine($"save file: study record version {old.version} of playthrough {old.playthrough}, " +
                           $"{old.levels?.Length ?? 0} levels {Join(old.levels)}, backpack {Join(old.resources)}, spent {Join(old.spent)}");
            var s = CampaignState.Current;
            if (old.playthrough != s.playthrough)
            {
                // an earlier playthrough's record: this playthrough's must be an empty one
                if (StartsFromNothing(s.GrowthFor(heroId), heroId)) log.AppendLine("  (an earlier playthrough's record: the new one starts from nothing, checked)");
                else Fail($"the save's study record is of playthrough {old.playthrough}, yet playthrough {s.playthrough} does not start from nothing");
                return;
            }
            var now = s.GrowthFor(heroId);
            int main = SkillLoadout.OpenRoute(heroId);
            log.AppendLine($"loaded:    version {now.version}, main branch {Levels(now, main)}, backpack {now.Held(0)}/{now.Held(1)}/{now.Held(2)}, " +
                           $"spent {now.Spent(0)}/{now.Spent(1)}/{now.Spent(2)}");
            if (now.version != RunSkillGrowth.Version) Fail($"the study record stayed at version {now.version}");
            if (old.version != 2 || old.levels == null || old.levels.Length != RunSkillGrowth.Stages) return;
            for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
            {
                int want = Mathf.Clamp(old.levels[stage], stage == 0 ? 1 : 0, RunSkillGrowth.MaxLevel);
                if (now.Level(main, stage) != want) Fail($"the save's level {want} of main-branch stage {stage} loaded as {now.Level(main, stage)}");
            }
            for (int r = 0; r < StudyResource.Count; r++)
            {
                if (old.resources != null && r < old.resources.Length && now.Held(r) != Mathf.Max(0, old.resources[r]))
                    Fail($"the save's {old.resources[r]} {StudyResource.Names[r]} in the backpack loaded as {now.Held(r)}");
                if (old.spent != null && r < old.spent.Length && now.Spent(r) != Mathf.Max(0, old.spent[r]))
                    Fail($"the save's {old.spent[r]} {StudyResource.Names[r]} spent loaded as {now.Spent(r)}");
            }
        }

        /// The studied route's levels, one per stage (the bot studies the main route only).
        /// A study record nothing has been learned or picked up on: only the main route's first move, at level 1.
        internal static bool StartsFromNothing(RunSkillGrowth growth, string heroId)
        {
            if (growth == null) return false;
            int main = SkillLoadout.OpenRoute(heroId);
            for (int r = 0; r < StudyResource.Count; r++)
                if (growth.Held(r) != 0 || growth.Spent(r) != 0) return false;
            for (int route = 0; route < RunSkillGrowth.Routes; route++)
                for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
                    if (growth.Level(route, stage) != (route == main && stage == 0 ? 1 : 0)) return false;
            return true;
        }

        static string Levels(RunSkillGrowth growth, int route)
        {
            var levels = new string[RunSkillGrowth.Stages];
            for (int stage = 0; stage < levels.Length; stage++) levels[stage] = growth.Level(route, stage).ToString();
            return string.Join("/", levels);
        }

        /// Shop runs, at the merchant: buy what the lowest move the bot would study next is short of (the next one that
        /// the 经费 covers), as a player spending everything on the main branch would. `paid` adds up 文献/数据/样本/经费.
        static bool BuyForStudy(LevelDirector d, RunSkillGrowth growth, int main, int[] paid)
        {
            var run = RunState.Current;
            if (run == null || !d.MerchantHere) return false;
            var stages = new List<int>();
            for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
                if (growth.Level(main, stage) < RunSkillGrowth.MaxLevel && SkillLoadout.Playable(d.Player.Def.id, main, stage) &&
                    SkillStudyRules.CanStudyStage(stage, growth.Level(main, 0) > 0, growth.Level(main, 1) > 0, growth.Level(main, 2) > 0))
                    stages.Add(stage);
            foreach (int stage in stages.OrderBy(st => growth.Level(main, st)))
            {
                var cost = growth.NextRecipe(main, stage);
                int short_ = 0;
                for (int r = 0; r < StudyResource.Count; r++) short_ += Mathf.Max(0, cost[r] - growth.Held(r));
                if (short_ == 0 || short_ * Merchant.BuyPrice > run.Currency) continue;
                for (int r = 0; r < StudyResource.Count; r++)
                    while (growth.Held(r) < cost[r])
                    {
                        if (!d.TradeSolo(r, true)) return false;
                        paid[r]++;
                        paid[StudyResource.Count] += Merchant.BuyPrice;
                    }
                return true;
            }
            return false;
        }

        /// Kill whatever stands, through the damage system, so the kill reaches CombatEvents and drops study resources like a real one.
        static void Finisher(LevelDirector d, HashSet<string> seen)
        {
            foreach (var e in Enemy.All.ToArray())
            {
                if (!e.Alive) continue;
                seen.Add(e.clipPrefix == e.gameObject.name ? e.gameObject.name : e.gameObject.name + "(no art)");
                var finisher = new HitInfo { damage = 999999, type = HitType.Light };
                DamageSystem.Deal(new DamagePacket { attacker = d.Player, owner = d.Player, source = DamageSource.Melee,
                    min = finisher.damage, max = finisher.damage, noCrit = true, reaction = finisher }, e);
            }
        }

        // the outcome of the last RealFight
        bool fightDefeated, fightAssisted;
        float fightSeconds;
        string fightWhy, fightHits = "";
        // what hit the hero during the current attempt
        PlayerController fighter;
        CampaignBot bot;
        readonly Dictionary<string, int> attemptHits = new Dictionary<string, int>();
        // what hit it before the bot took the controls: the room's first moments and a story page at its door. HITS lists
        // these with "(door)" after the source.
        readonly Dictionary<string, int> doorHits = new Dictionary<string, int>();
        bool atDoor;
        LevelDirector doorLevel;
        float roomLoadedAt;
        ChapterCombat fightStats;   // the chapter the bot is fighting for (damage dealt), null between fights

        /// Real combat, as soon as a room has loaded: count what hits the hero until the bot plays (RealFight).
        void WatchDoor(LevelDirector d)
        {
            doorHits.Clear();
            atDoor = true;
            doorLevel = d;
            fighter = d.Player;
            roomLoadedAt = Time.time;
            CombatEvents.Hurt -= OnHurt;   // (each level clears the listeners when it loads)
            CombatEvents.Hurt += OnHurt;
        }

        /// "prince·Charge" for a boss (its move kind), the prefix for anything else.
        static string HitSource(ICombatant attacker) => attacker is Enemy e
            ? e.isBoss ? e.clipPrefix + "·" + (string.IsNullOrEmpty(e.LastBossMove) ? "?" : e.LastBossMove) : e.clipPrefix
            : attacker == null ? "(none)" : attacker.GetType().Name;

        void OnHurt(HurtEvent e)
        {
            if (!fighter || !ReferenceEquals(e.victim, fighter) || e.damage <= 0) return;
            string who = HitSource(e.attacker);
            var hits = atDoor ? doorHits : attemptHits;
            hits.TryGetValue(who, out int n);
            hits[who] = n + 1;
            if (e.attacker is Enemy en)
                Debug.Log($"[CampaignBot] hit by {who} for {e.damage}, hp {fighter.Hp}/{fighter.maxHp}, bot " +
                          (atDoor ? $"not playing yet ({Time.time - roomLoadedAt:0.0} s into the room" +
                                    (doorLevel && doorLevel.Story && doorLevel.Story.Showing ? ", story page up" : "") + ")" : bot?.Doing) +
                          $", dx {en.X - fighter.X:0.0} dd {en.Depth - fighter.Depth:0.00}, state {fighter.State}");
        }

        /// Damage the hero and its summons deal while the bot fights.
        void OnHit(HitEvent e)
        {
            if (fightStats == null || !fighter || e.damage <= 0 || !ReferenceEquals(e.owner, fighter)) return;
            fightStats.dealt.TryGetValue(e.source, out long n);
            fightStats.dealt[e.source] = n + e.damage;
        }

        /// "prince·Charge 3, hopper 1": most hits first.
        static string HitList(Dictionary<string, int> hits) =>
            string.Join(", ", hits.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Select(p => $"{p.Key} {p.Value}"));

        /// One attempt at a room with the enemies fighting back: CampaignBot plays until the room is clear, the hero falls,
        /// or the attempt runs out of time. A room that already cost maxDeaths defeats (or one that runs out of time) is
        /// finished off by the autopilot.
        IEnumerator RealFight(LevelDirector d, CampaignState s, CampaignState.Node n, string tag, bool firstVisit, HashSet<string> seen)
        {
            fightDefeated = fightAssisted = false;
            fightSeconds = 0f;
            fightWhy = fightHits = "";
            fighter = d.Player;
            attemptHits.Clear();
            foreach (var pair in doorHits) attemptHits[pair.Key + "(door)"] = pair.Value;   // they count with this attempt
            doorHits.Clear();
            atDoor = false;
            CombatEvents.Hurt -= OnHurt;   // (each level clears the listeners when it loads)
            CombatEvents.Hurt += OnHurt;
            string key = $"{s.playthrough}/{s.chapter}/{s.step}";
            roomDefeats.TryGetValue(key, out int defeats);
            bool peaceful = d.Peaceful || d.Cleared;
            var stats = Combat(s);
            if (!peaceful) stats.tries++;
            fightStats = peaceful ? null : stats;
            CombatEvents.Hit -= OnHit;
            CombatEvents.Hit += OnHit;
            // (the camp a defeat leads to keeps the lost room's place in the save: never count it as that room)
            bool assist = !peaceful && defeats >= maxDeaths;
            if (assist) { fightAssisted = true; fightWhy = $"{defeats} defeats"; }
            bool boss = n.kind == NodeKind.Boss || n.kind == NodeKind.Final;
            float limit = boss ? BossRoomLimit : RoomLimit;
            bot = new CampaignBot(d.Player);
            int deathsBefore = RunState.Current?.Data.Deaths ?? 0;
            float started = Time.time, nextLook = 0f;
            while (d && !d.Cleared && !d.Completed && d.Player.IsAlive)
            {
                float now = Time.time;
                if (!assist && now - started > limit) { assist = fightAssisted = true; fightWhy = $"over {limit:0} s"; }
                if (Time.unscaledTime >= nextLook)
                {
                    nextLook = Time.unscaledTime + .3f;
                    Note(d);
                    if (d.CampaignBoss && d.CampaignBoss.Alive && seen.Add("boss-shot") && (firstVisit || n.kind == NodeKind.Final))
                        Capture(tag + "-boss");
                    foreach (var e in Enemy.All)
                        if (e && e.Alive) seen.Add(e.clipPrefix == e.gameObject.name ? e.gameObject.name : e.gameObject.name + "(no art)");
                    // the autopilot's finishing blows are not the hero's damage (DAMAGE rows)
                    if (assist) { bot.Release(); fightStats = null; Finisher(d, seen); }
                    if (d.Story.CurrentPage?.Segment?.key == "finish" && d.Story.CurrentPage.sceneId == "3-F" && s.Seen("3-F/finish"))
                        Fail($"{tag}: interrupted mandrill dialogue would be skipped on reload");
                }
                if (!assist)
                {
                    if (!peaceful)
                    {   // the frame just gone, spent on what the bot chose last tick
                        stats.doing.TryGetValue(bot.Doing, out float spentDoing);
                        stats.doing[bot.Doing] = spentDoing + Time.deltaTime;
                    }
                    bot.Tick();
                }
                yield return null;
            }
            bot.Release();
            CombatEvents.Hurt -= OnHurt;
            CombatEvents.Hit -= OnHit;
            fightStats = null;
            fighter = null;
            if (!peaceful)
            {
                fightSeconds = Time.time - started;
                stats.fight += fightSeconds;
                stats.dodges += bot.Dodges;
                stats.skills += bot.SkillsUsed;
                if (d) stats.hits += d.Player.HitsTaken;
                foreach (var pair in attemptHits)
                {
                    stats.hitsBy.TryGetValue(pair.Key, out int before);
                    stats.hitsBy[pair.Key] = before + pair.Value;
                }
                fightHits = HitList(attemptHits);
            }
            if (!d || d.Player.IsAlive) { if (!peaceful) stats.rooms++; if (fightAssisted) stats.assisted++; yield break; }

            // a defeat: the run data counts it a moment later (LevelDirector), then the level fades back to camp
            fightDefeated = true;
            roomDefeats[key] = defeats + 1;
            float waited = Time.realtimeSinceStartup;
            while ((RunState.Current?.Data.Deaths ?? 0) == deathsBefore && Time.realtimeSinceStartup - waited < 3f) yield return null;
            int counted = (RunState.Current?.Data.Deaths ?? 0) - deathsBefore;
            if (counted != 1) Fail($"{tag}: the hero fell but RunData.Deaths moved by {counted}");
            stats.deaths += Mathf.Max(0, counted);
            int lost = 0;
            foreach (var drop in ResourceField.Solo) lost += drop.amount;   // left on the floor: the room starts over
            if (lost > 0) Tally(s)[StudyResource.Count] += lost;
            roomDrops = 0;
        }

        /// Wait while the story plays, photographing the first page of each scene.
        IEnumerator WatchStory(LevelDirector d)
        {
            float t = Time.realtimeSinceStartup;
            while (d && d.Story && d.Story.Showing && Time.realtimeSinceStartup - t < StoryLimit)
            {
                Note(d);
                yield return null;
            }
            if (d && d.Story && d.Story.Showing) Fail($"story still on screen after {StoryLimit:0} s");
        }

        void Note(LevelDirector d)
        {
            var page = d && d.Story ? d.Story.CurrentPage : null;
            if (page == null) return;
            if (page.IsCard && cardsChecked.Add(page.Key))
            {
                string panelId = page.achievement != null
                    ? (StoryScript.Main ? StoryScript.Main.Achievement(page.achievement)?.image : null)
                    : page.Shot?.panel;
                if (string.IsNullOrEmpty(panelId) || !GameSprites.Get(panelId))
                {
                    int cycle = CampaignState.Current.playthrough;
                    string what = $"p{cycle} card {page.Key} panel '{panelId}'";
                    missingArt.Add(what);
                    if (cycle == 1) Fail("no illustration (插图待补): " + what);
                }
            }
            string id = page.achievement != null ? "achievement-" + page.achievement : page.sceneId;
            if (photographed.Add(id)) Capture("scene-" + id);
        }

        /// Every scene of the script was read, in the order of the script's own list, and the achievement unlocked.
        void CheckStory()
        {
            var played = new List<string>();
            foreach (var key in StoryCard.Log)
            {
                if (key.StartsWith("!")) continue;
                string id = key.StartsWith("@") ? key : key.Split('|')[0];
                if (played.Count == 0 || played[played.Count - 1] != id) played.Add(id);
            }
            var script = StoryScript.Main;
            if (!script) { Fail("no story script (Resources/Story)"); return; }
            int pages = 0;
            foreach (var key in StoryCard.Log) if (!key.StartsWith("!")) pages++;
            log.AppendLine($"story: {played.Count} scene runs, {pages} pages, order {string.Join(" ", played)}");
            foreach (var scene in script.scenes)
                if (!played.Contains(scene.id)) Fail($"scene {scene.id} never played");
            var repeats = new HashSet<string>();
            foreach (var id in played) if (!repeats.Add(id) && !id.EndsWith("-F") && id != "3-H") Fail($"scene {id} played twice");
            foreach (var a in script.achievements)
                if (!StoryCollection.Has(a.id) || StoryCard.Log.FindAll(key => key == "@" + a.id).Count != 1)
                    Fail($"achievement 《{a.title}》 must be shown once and unlocked");
        }

        void Fail(string msg) { fails++; log.AppendLine("FAIL " + msg); }

        static string ChapterName(int chapter) => chapter == 0 ? "camp" : chapter == 7 ? "final" : chapter == 8 ? "hidden" : "ch" + chapter;

        void Finish()
        {
            log.AppendLine($"story cards checked: {cardsChecked.Count}, without art: {missingArt.Count}");
            foreach (var m in missingArt) log.AppendLine("  no art: " + m);
            log.AppendLine("drops by chapter (leader, floor): playthrough chapter 文献 数据 样本 total (lost)");
            var sums = new SortedDictionary<int, int[]>();
            foreach (var pair in dropsByChapter)
            {
                var t = pair.Value;
                log.AppendLine($"  p{pair.Key.cycle} {ChapterName(pair.Key.chapter),-6} {t[0],3} {t[1],3} {t[2],3} {t[0] + t[1] + t[2],4}" + (t[3] > 0 ? $"  ({t[3]} lost)" : ""));
                if (!sums.TryGetValue(pair.Key.cycle, out var sum)) sums[pair.Key.cycle] = sum = new int[StudyResource.Count + 1];
                for (int i = 0; i < t.Length; i++) sum[i] += t[i];
            }
            foreach (var pair in sums)
                log.AppendLine($"  p{pair.Key} total  {pair.Value[0],3} {pair.Value[1],3} {pair.Value[2],3} {pair.Value[0] + pair.Value[1] + pair.Value[2],4}" +
                               (pair.Value[3] > 0 ? $"  ({pair.Value[3]} lost)" : ""));
            foreach (var pair in resourcesByCycle) log.AppendLine($"playthrough {pair.Key}: {pair.Value} study resources earned (picked up + bought)");
            if (real) CombatTable();
            log.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Report = log.ToString();
            File.WriteAllText(Path.Combine(outDir, "report.txt"), Report);
            if (real)
            {   // one file per hero and playthrough, so the runs behind a ledger sit side by side
                var def = CharacterDef.Roster[Mathf.Clamp(CampaignState.Current.soloCharacter, 0, CharacterDef.Roster.Count - 1)];
                File.WriteAllText(Path.Combine(outDir, $"real-p{startCycle}-{def.id}.txt"), Report);
            }
            Debug.Log("[CampaignAutopilot]\n" + Report);
            // the save the continued walk ended on, for a look; the data folder gets its starting save back like any run
            if (continued && File.Exists(CampaignState.SavePath))
                File.Copy(CampaignState.SavePath, Path.Combine(outDir, "continued-campaign.json"), true);
            if (backup != null) File.WriteAllText(CampaignState.SavePath, backup);
            else if (File.Exists(CampaignState.SavePath)) File.Delete(CampaignState.SavePath);
            if (collectionBackup != null) File.WriteAllText(StoryCollection.SavePath, collectionBackup);
            else if (File.Exists(StoryCollection.SavePath)) File.Delete(StoryCollection.SavePath);
            StoryCollection.Forget();
            StoryCard.AutoAdvanceSeconds = 0;
            Enemy.AiPaused = false;
            CampaignBot.Reaction = CampaignBot.DefaultReaction;
            CampaignBot.Hold = 0f;
            Done = true;
        }

        /// Real combat: one line per chapter (CHAPTER rows are tab-separated for scripts), then the playthrough's total.
        void CombatTable()
        {
            log.AppendLine("real combat by chapter: fight = seconds of fighting (retries included); tries = attempts at its fights;");
            log.AppendLine("  assisted = rooms the autopilot cleared after the defeats or time ran out; drops as in the table above");
            log.AppendLine("  levels = the main branch's General / middle A / middle B / ultimate; spent, held = study resources 文献/数据/样本 spent so far and left");
            log.AppendLine("CHAPTER\tplaythrough\tchapter\tfight_s\trooms\ttries\tdeaths\tassisted\thits\tdodges\tskills\t文献\t数据\t样本\tlost\tlevels\tspent\theld");
            var total = new ChapterCombat();
            var totalDrops = new int[StudyResource.Count + 1];
            foreach (var pair in combat)
            {
                var c = pair.Value;
                if (c.tries == 0 && c.rooms == 0) continue;   // the camp and the interludes: nothing to fight
                dropsByChapter.TryGetValue(pair.Key, out var t);
                t ??= new int[StudyResource.Count + 1];
                log.AppendLine($"CHAPTER\t{pair.Key.cycle}\t{ChapterName(pair.Key.chapter)}\t{c.fight:0}\t{c.rooms}\t{c.tries}\t{c.deaths}\t{c.assisted}\t" +
                               $"{c.hits}\t{c.dodges}\t{c.skills}\t{t[0]}\t{t[1]}\t{t[2]}\t{t[3]}\t{c.levels}\t{c.spent}\t{c.held}");
                total.fight += c.fight; total.rooms += c.rooms; total.tries += c.tries; total.deaths += c.deaths;
                total.assisted += c.assisted; total.hits += c.hits; total.dodges += c.dodges; total.skills += c.skills;
                foreach (var d in c.dealt) { total.dealt.TryGetValue(d.Key, out long n); total.dealt[d.Key] = n + d.Value; }
                foreach (var d in c.doing) { total.doing.TryGetValue(d.Key, out float n); total.doing[d.Key] = n + d.Value; }
                for (int i = 0; i < t.Length; i++) totalDrops[i] += t[i];
            }
            log.AppendLine($"TOTAL\t{startCycle}\tall\t{total.fight:0}\t{total.rooms}\t{total.tries}\t{total.deaths}\t{total.assisted}\t" +
                           $"{total.hits}\t{total.dodges}\t{total.skills}\t{totalDrops[0]}\t{totalDrops[1]}\t{totalDrops[2]}\t{totalDrops[3]}\t");
            // what the hits came from, per chapter (a boss as "<prefix>·<move kind>")
            foreach (var pair in combat)
                if (pair.Value.hitsBy.Count > 0)
                    log.AppendLine($"HITS\t{pair.Key.cycle}\t{ChapterName(pair.Key.chapter)}\t{HitList(pair.Value.hitsBy)}");
            // damage the hero and its summons dealt while the bot fought: total, per fighting second, by source
            log.AppendLine("DAMAGE\tplaythrough\tchapter\tdealt\tper_s\tby source");
            foreach (var pair in combat)
                if (pair.Value.fight > 0.05f) log.AppendLine(DamageRow(pair.Key.cycle, ChapterName(pair.Key.chapter), pair.Value));
            log.AppendLine(DamageRow(startCycle, "all", total));
            // where the bot's fighting seconds went (CampaignBot.Doing)
            foreach (var pair in combat)
                if (pair.Value.doing.Count > 0) log.AppendLine($"DOING\t{pair.Key.cycle}\t{ChapterName(pair.Key.chapter)}\t{DoingList(pair.Value.doing)}");
            log.AppendLine($"DOING\t{startCycle}\tall\t{DoingList(total.doing)}");
        }

        static string DamageRow(int cycle, string chapter, ChapterCombat c)
        {
            long dealt = c.dealt.Values.Sum();
            return $"DAMAGE\t{cycle}\t{chapter}\t{dealt}\t{dealt / Mathf.Max(1f, c.fight):0}\t" +
                   string.Join(", ", c.dealt.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"));
        }

        static string DoingList(Dictionary<string, float> doing) =>
            string.Join(", ", doing.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value:0}"));

        void Capture(string name)
        {
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                if (sr.sharedMaterial) sr.material = new Material(sr.sharedMaterial);
            var cam = Camera.main;
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev; }
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            rt.Release();
        }
    }
}
