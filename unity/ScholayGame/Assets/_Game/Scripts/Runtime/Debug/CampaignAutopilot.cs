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
    public partial class CampaignAutopilot : MonoBehaviour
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
        //   Gear -campaign-gear <0, 3 or 5> (the hero wears that many pieces of one set all run long, 0 = never a set's
        //   rule: CampaignGear), GearSet -campaign-gear-set <chapter 1-6> (whose set; unless given, the first one
        //   of the attribute the studied school takes: CampaignGear.OwnSet).
        //   Seed -campaign-seed <1 or more> (the maze, the drops and the dice at each room's start are the same in every run of
        //   that seed; the fights still part ways, as they run in real time).
        //   Bring -campaign-bring <0 or 1> (首领宝箱: crates of rooms nobody fought never / always come along: to measure what they are worth).
        //   -1 / null = not set.
        public static int Seed = -1;
        public static int Hero = -1, Cycle = -1, Chapter = -1, UntilChapter = -1, MaxDeaths = -1, UntilCycle = -1, Gear = -1, GearSet = -1, Route = -1, Bring = -1;
        public static bool? RealCombat, Shop, Continue, Rides;
        /// The save as it stood before the game was started, set by the batch entry point (CampaignPlaytest): entering
        /// a room can write the save again before this component starts, and -campaign-continue checks against the
        /// file an earlier version wrote. Null: read the file when the run starts.
        public static string SaveBefore;
        public static string Bosses;
        public static float Reaction = -1f, Hold = -1f;
        const int MaxRooms = 480;   // the maze chapters walk more rooms than the old five-room chapters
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
        int studyRoute = -1;
        int seed;   // -campaign-seed, 0: none
        void Dice(int room)
        {
            if (seed <= 0) return;
            Random.InitState(seed * 1000 + room);
            DamageSystem.Rng = new System.Random(seed * 1000 + room);
        }
        // what the merchant sold the hero per playthrough: [文献, 数据, 样本, 经费 paid] (Shop)
        readonly SortedDictionary<int, int[]> boughtByCycle = new SortedDictionary<int, int[]>();
        int maxDeaths;
        string[] bosses;   // -campaign-bosses
        int gearTier = -1, gearSet = 1;   // -campaign-gear, -campaign-gear-set (CampaignGear)

        // real combat, per playthrough and chapter
        sealed class ChapterCombat
        {
            public float fight;              // seconds of fighting (story pages and walking to the exit left out)
            public int rooms, tries, deaths, assisted, hits, dodges, skills, mashed;
            public string levels = "";       // the hero's skill levels when the chapter was left
            public string spent = "", held = "";   // study resources spent so far and left in the backpack (文献/数据/样本)
            // the run's gear as the chapter was left (智力/技艺/体能, pieces worn and carried, chapter rules lit), the share of
            // HP the hero walked on with and its max, the lowest share any fight of the chapter brought it to, plates eaten
            public string gear = "", rules = "", sets = "", packAttrs = "";
            public int worn, pack, maxHp;
            public float hpLeft = 1f, hpLow = 1f;
            public int plates;
            public int funds = -1;           // 经费 in hand when the chapter was left (the bot spends none on gear)
            public int foodPaid;             // 经费 the bot paid the merchant for food this chapter (BuyFood)
            public readonly Dictionary<string, int> hitsBy = new Dictionary<string, int>();   // HitSource -> hits
            // damage the hero and its summons dealt while the bot fought, by source; the bot's seconds by what it was doing
            public readonly Dictionary<DamageSource, long> dealt = new Dictionary<DamageSource, long>();
            public readonly Dictionary<string, float> doing = new Dictionary<string, float>();
            // 主创 12-21 整局难度: damage by kind (普攻近战 K, 普攻远程 J and air shots, 召唤, 技能 by the route of the bot's
            // last cast, 状态, 效果), and each boss fight: seconds, poise breaks, times down, stunned, launched, frozen
            public readonly Dictionary<string, long> kind = new Dictionary<string, long>();
            public readonly List<string> bosses = new List<string>();
            // the same damage and seconds by the scene: a boss room, three or more enemies about, one or two (SCENE rows)
            public readonly Dictionary<string, (long dealt, float seconds)> scenes = new Dictionary<string, (long, float)>();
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

        void CountPlate(int tier) { if (real) Combat(CampaignState.Current).plates++; }

        void OnDestroy()
        {
            ResourceField.Dropped -= CountDrop;
            GearField.Ate -= CountPlate;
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
            studyRoute = Option(Route, "-campaign-route");   // 0-5 (Fa Fb Ua Ub Ta Tb): the bot studies that route instead of the hero's main one
            seed = Mathf.Max(0, Option(Seed, "-campaign-seed"));
            MazeRng.FixedSeed = seed > 0 ? unchecked((uint)seed * 2654435761u) | 1u : 0u;
            Dice(0);
            BeginRides();
            LevelDirector.BringForChecks = Option(Bring, "-campaign-bring");
            gearTier = Option(Gear, "-campaign-gear");
            gearSet = Option(GearSet, "-campaign-gear-set");   // below 1: the hero's own, once it is known
            if (gearTier >= 0 && !CampaignGear.Valid(gearTier))
            {
                Fail($"-campaign-gear {gearTier}: 0, 3 or 5");
                Finish();
                yield break;
            }
            bosses = Option(Bosses, "-campaign-bosses").Split(new[] { ',', '/' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (hero >= 0 && hero < CharacterDef.Roster.Count) { CampaignState.Current.soloCharacter = hero; CampaignState.Current.Save(); }
            if (!continued && (startCycle > 1 || startChapter > 0)) CampaignState.JumpTo(startChapter, startCycle);
            var def = CharacterDef.Roster[Mathf.Clamp(CampaignState.Current.soloCharacter, 0, CharacterDef.Roster.Count - 1)];
            if (gearSet < 1) gearSet = CampaignGear.OwnSet(studyRoute is >= 0 and < RunSkillGrowth.Routes ? studyRoute : SkillLoadout.OpenRoute(def.id));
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
                               (shop ? "; at the merchant it buys what its next study is short of" : "") +
                               (seed > 0 ? $"; seed {seed}" : "") +
                               (gearTier < 0 ? "" : gearTier == 0 ? "; gear tier 0: never two pieces of one set"
                                   : $"; gear tier {gearTier}: {gearTier} pieces of chapter {gearSet}'s set from the first room on"));
            if (continued) CheckLoadedGrowth(def.id);
            else StoryCollection.Clear();   // a continued save keeps the cards its player had
            ResourceField.Dropped += CountDrop;
            GearField.Ate -= CountPlate;
            GearField.Ate += CountPlate;
            StoryStage.AutoAdvanceSeconds = .25f;   // a beat; the actions around a scene keep their own time: a scene can end a room soon after a death,
            StoryStage.Log.Clear();                 // and reloading while death effects are pending deadlocks the editor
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
                Dice(room + 1);
                if (real) WatchDoor(d);
                // Real combat leaves the pause to the game: a scene at the door holds the enemies (StoryStage), as in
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
                bool maze = s.UsesMaze && !s.restingAtCamp;
                var route = s.Route();
                if (!maze && route.Rooms[route.Current] != n.kind)
                    Fail($"room {room}: the route does not match the loaded room {n.kind}");
                var predictedNext = route.Rooms[route.Next];
                string tag = $"p{s.playthrough}-{room:D3}-{d.CurrentRoom}" + (maze && !s.mazeInterlude ? $"@{s.MazeCell}{s.MazeCode(s.MazeCell)}" : "");
                if (maze) CheckMazeRoom(d, s, tag);

                // the flow between chapters: boss -> interlude (chapters 1-5) -> straight into the next chapter
                if (previous == NodeKind.Boss && previousChapter < Campaign.Chapters.Length && n.kind != NodeKind.Interlude)
                    Fail($"{tag}: chapter {previousChapter} boss led to {n.kind}, not its interlude");
                if (previous == NodeKind.Interlude && n.kind != NodeKind.Normal)
                    Fail($"{tag}: an interlude led to {n.kind}, not the next chapter");
                if (n.kind == NodeKind.Normal && (maze ? s.MazeCell == s.MazeEntry && !n.revisit : s.step == 0) && n.chapter?.number == 4 && s.playthrough == 3 && d.CurrentRoom != n.chapter.hiddenNormal)
                    Fail($"{tag}: the third journey's chapter 4 is not the hidden area");

                yield return new WaitForSecondsRealtime(0.6f);
                CheckKept(d, s, tag);
                bool painted = d.assets.Room(d.CurrentRoom) != null;
                var line = $"{tag,-28} {n.kind,-9} art {(painted ? "yes" : "NO ")}";
                // photograph each room the first time it shows up (the hidden area only exists on the third journey)
                // and every final
                bool firstVisit = photographed.Add("room-" + d.CurrentRoom);
                if (firstVisit || n.kind == NodeKind.Final) Capture(tag);

                // the four travel together: whoever is not in the party stands in the camp, by an interlude's exit and
                // behind the party at a final
                if (n.kind == NodeKind.Hub || n.kind == NodeKind.Interlude || n.kind == NodeKind.Final) CheckBystanders(d, tag);

                if (rides) CheckRideArrival(d, tag);

                // the story at the door (an opening, the interlude's talk, a final's first words) turns itself
                int before = d.Story.Shown;
                yield return WatchStory(d);

                if (!real && FormsWalk) yield return WearForm(d, tag, room);

                // clear every wave (a story boss holds at zero and its scene may end the room by itself)
                var seen = new HashSet<string>();
                if (real)
                {
                    KeepGearTier(d, s, tag);
                    if (rides) LearnRides(d, tag);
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
                        if (d.Story.CurrentScene == "3-F-2" && d.Story.CurrentKey != "" && s.Seen("3-F-2"))
                            Fail($"{tag}: interrupted mandrill dialogue would be skipped on reload");
                    }
                }
                bool cleared = d && d.Cleared, completed = d && d.Completed;
                if (!cleared && !completed) { Fail($"{tag}: room never cleared"); break; }
                // and once the room is clear they wait by the exit; a boss room's 首领宝箱 falls first and they come down after
                // it, so there they are counted when everything is down (below, after TakeGear)
                bool spoilsFirst = cleared && !completed && d.SpoilsComing;
                if (cleared && !completed && !spoilsFirst && n.kind != NodeKind.Hub) CheckBystanders(d, tag + " cleared");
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
                    if (rides && d && d.Player) RhinoMachines.LeaveSeat(d.Player);   // a teleport does not take him out of it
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
                        int main = studyRoute is >= 0 and < RunSkillGrowth.Routes ? studyRoute : SkillLoadout.OpenRoute(d.Player.Def.id);
                        var paid = new int[StudyResource.Count + 1];
                        for (int guard = 0; guard < 64; guard++)
                        {
                            int pick = -1;
                            for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
                                if (growth.StudyBlock(d.Player.Def.id, main, stage) == null &&
                                    !(stage == 0 && growth.Level(main, 0) > 0 && !AnyMiddle(growth) &&
                                      CampaignGear.KeepsForMiddle(growth, d.Player.Gear, d.Player.Def.id, main, growth.Level(main, 0) + 1)) &&
                                    (pick < 0 || growth.Level(main, stage) < growth.Level(main, pick))) pick = stage;
                            // 主创 12-21: the first middle move waits for every core, so while it does the bot learns the
                            // other branches' cores first (one level each), as a player has to
                            if (growth.MiddleWaitsForCores(1))
                            {
                                int core = -1;
                                for (int r = 0; r < RunSkillGrowth.Routes && core < 0; r++)
                                    if (growth.Level(r, 0) <= 0 && growth.StudyBlock(d.Player.Def.id, r, 0) == null) core = r;
                                if (core >= 0) { if (!d.StudySoloSkill(core, 0)) { Fail($"{tag}: could not study the core of route {core}"); break; } continue; }
                            }
                            if (pick < 0 && !(shop && BuyForStudy(d, growth, main, paid))) break;
                            if (pick < 0) continue;
                            bool firstMiddle = pick is 1 or 2 && !AnyMiddle(growth);
                            if (!d.StudySoloSkill(main, pick)) { Fail($"{tag}: could not study stage {pick}"); break; }
                            if (firstMiddle)
                            {   // 主创 12-21 六核门槛: which room the first middle move comes in
                                string first = $"{tag} first middle move (stage {pick}) learned after {room} rooms";
                                log.AppendLine(first);
                                Debug.Log("[CampaignAutopilot] " + first);
                            }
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
                            if (growth.Occupies)
                            {   // the maze: a learned level takes attribute points, not 文献/数据/样本 (those no longer drop)
                                var used = growth.Used;
                                int known = 0, lv = 0;
                                for (int node = 0; node < RunSkillGrowth.Nodes; node++)
                                {
                                    int l = growth.Level(node / RunSkillGrowth.Stages, node % RunSkillGrowth.Stages);
                                    if (l > 0) { known++; lv += l; }
                                }
                                chapterStats.spent = $"{used.i:0}/{used.t:0}/{used.p:0}";
                                chapterStats.held = $"{known} moves {lv} levels";
                            }
                            else
                            {
                                chapterStats.spent = $"{growth.Spent(0)}/{growth.Spent(1)}/{growth.Spent(2)}";
                                chapterStats.held = $"{growth.Held(0)}/{growth.Held(1)}/{growth.Held(2)}";
                            }
                        }
                    }
                    if (d && !d.Completed) yield return TakeGear(d, s, tag);
                    if (spoilsFirst && d && !d.Completed)
                    {
                        if (d.SpoilsComing) Fail($"{tag}: the boss chest and the crates brought along were not all down after 40 s");
                        CheckBystanders(d, tag + " cleared");
                    }
                    KeepsNow(d, s);
                    if (d && !d.Completed && d.MazeDoorsActive)
                    {   // the maze: walk through the door towards the boss (with one detour off the entry a chapter)
                        var (side, to) = MazeStep(s);
                        mazeTarget = to;
                        var spot = LevelDirector.MazeDoorSpot(side);
                        if (rides) yield return RideThroughDoor(d, spot, tag);
                        if (d && !d.Completed) d.Player.Teleport(spot.x, spot.y, 1f);
                        float tw = Time.realtimeSinceStartup;
                        while (d && !d.Completed && Time.realtimeSinceStartup - tw < 5f) yield return null;
                        if (d && !d.Completed) { Fail($"{tag}: the {side} door did not trigger"); break; }
                        if (s.MazeCell != to) { Fail($"{tag}: walked through the {side} door into {s.MazeCell}, not {to}"); break; }
                    }
                    else if (d && !d.Completed)
                    {
                        LevelDirector.StandAtExit(d.Player, s.FirstChapterPracticeRoom ? DepthBody.MaxDepth - .2f : 1.2f);
                        float tw = Time.realtimeSinceStartup;
                        while (d && !d.Completed && Time.realtimeSinceStartup - tw < 5f) yield return null;
                        if (d && !d.Completed) { Fail($"{tag}: exit did not trigger"); break; }
                    }
                }
                var after = s.Route();
                if (maze) { }   // the maze checks its own way (CheckMazeRoom on arrival, the door above)
                else if (predictedNext == NodeKind.RandomRoom)
                {
                    if (!s.ChosenSchoolBranch.HasValue) Fail($"{tag}: upper exit did not draw the next encounter");
                    else predictedNext = s.ChosenSchoolBranch.Value;
                }
                if (!maze && !s.UsesMaze && after.Rooms[after.Current] != predictedNext)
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

        // ---------------------------------------------------------------- maze (phase 1)
        static string mazeTarget;
        static readonly HashSet<string> mazeDetoured = new();

        /// The loaded room is the one the save says, its kind follows its code, and only seen rooms were walked into.
        void CheckMazeRoom(LevelDirector d, CampaignState s, string tag)
        {
            if (s.mazeInterlude) return;
            var n = d.Node;
            if (n.cell != s.MazeCell) Fail($"{tag}: loaded cell {n.cell}, the save says {s.MazeCell}");
            if (mazeTarget != null && mazeTarget != s.MazeCell && s.MazeCell != s.MazeEntry) Fail($"{tag}: expected {mazeTarget}");
            mazeTarget = null;
            string code = s.MazeCode(s.MazeCell);
            NodeKind want = code switch
            {
                "挑" => NodeKind.Elite, "王" => NodeKind.Boss, "商" => NodeKind.Shop, "宝" => NodeKind.Chest, "剧" => NodeKind.Story, "补" => NodeKind.Supply,
                "固" => NodeKind.Fixed, "趣" => n.kind == NodeKind.Fun ? NodeKind.Fun : NodeKind.Curio, _ => NodeKind.Normal,
            };
            if (n.kind != want) Fail($"{tag}: code {code} loaded as {n.kind}, not {want}");
            if (n.revisit != s.mazeCleared.Contains(s.MazeCell)) Fail($"{tag}: revisit flag {n.revisit} but cleared {s.mazeCleared.Contains(s.MazeCell)}");
            // minesweeper sight: before this room is cleared, nothing beyond the cleared rooms' doors shows
            foreach (var c in s.MazeSeen())
            {
                bool ok = c == s.MazeCell || s.mazeCleared.Contains(c) || s.mazeCleared.Exists(x => s.MazeDoors(x).Exists(e => e.to == c));
                if (!ok) Fail($"{tag}: {c} is seen without a cleared neighbour");
            }
        }

        /// Which door to take: the next room on the shortest corridor path to the boss; once a chapter, from the entry,
        /// first a side room off that path and back again (a revisit).
        static (CampaignState.MazeSide side, string to) MazeStep(CampaignState s)
        {
            var adj = s.MazeAdjacency();   // the doors as they are now (迷宫变换 may have changed them)
            string boss = s.Dealt.boss, here = s.MazeCell;
            var dist = MazeDeal.Distances(adj, boss);
            var doors = s.MazeOpenDoors();
            string key = $"{s.playthrough}/{s.chapter}/{s.mazeSeed}";
            if (here == s.MazeEntry && mazeDetoured.Add(key))
            {
                int dh = dist.TryGetValue(here, out var v0) ? v0 : 999;
                foreach (var dd in doors)
                    if ((dist.TryGetValue(dd.to, out var v) ? v : 999) >= dh && s.MazeCode(dd.to) != "王") return dd;
            }
            (CampaignState.MazeSide, string) best = doors[0];
            int bestD = int.MaxValue;
            foreach (var dd in doors)
            {
                int v = dist.TryGetValue(dd.to, out var x) ? x : 999;
                if (v < bestD) { bestD = v; best = dd; }
            }
            return best;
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
        static bool AnyMiddle(RunSkillGrowth g)
        {
            for (int r = 0; r < RunSkillGrowth.Routes; r++) if (g.Level(r, 1) > 0 || g.Level(r, 2) > 0) return true;
            return false;
        }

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
            string k = e.source switch
            {
                DamageSource.Melee => "普攻近战",
                DamageSource.Weapon or DamageSource.AirShot => "普攻远程",
                DamageSource.Summon => "召唤",
                DamageSource.Skill => "技能·" + SkillRoute(),
                DamageSource.Status => "状态",
                _ => "效果",
            };
            fightStats.kind.TryGetValue(k, out long m);
            fightStats.kind[k] = m + e.damage;
            AddScene(fightStats, e.damage, 0f);
        }

        string scene;   // the scene of the frame just gone; null: nobody left to hit
        void AddScene(ChapterCombat c, long dealt, float seconds)
        {
            if (scene == null) return;
            c.scenes.TryGetValue(scene, out var s);
            c.scenes[scene] = (s.dealt + dealt, s.seconds + seconds);
        }

        static string SceneNow(bool boss)
        {
            int about = 0;
            foreach (var e in Enemy.AttackTargets) if (e && e.Alive && !e.Cage) about++;
            return about == 0 ? null : boss ? "首领房" : about >= 3 ? "怪多(3只起)" : "怪少(1-2只)";
        }

        /// The route code of the bot's last cast, from the skill row slot it used (the run's growth places middle moves).
        string SkillRoute()
        {
            if (bot == null || !fighter || fighter.Def == null) return "?";
            var growth = fighter.RunGrowth;
            if (SkillLoadout.Locate(fighter.Def.id, bot.LastSlot, -1, growth, out int r, out _) && r >= 0) return PracticeSkillBook.Codes[r];
            int byId = PracticeSkillBook.RouteOfSkill(bot.LastSkill);
            return byId >= 0 ? PracticeSkillBook.Codes[byId] : "?";
        }

        // the boss of the fight going on, and what has happened to it so far
        Enemy watchedBoss;
        EnemyState bossState;
        bool bossFrozen;
        int bossDowns, bossStuns, bossAir, bossFreezes, bossBreaksAtStart;
        float bossSeen;
        string bossName;   // kept here: a beaten boss may be destroyed before its room is over
        int bossBreaks;

        void WatchBoss(LevelDirector d)
        {
            var b = d ? d.CampaignBoss : null;
            if (!b) return;
            if (b != watchedBoss)
            {
                watchedBoss = b; bossName = b.clipPrefix; bossState = b.State; bossFrozen = b.Frozen; bossSeen = Time.time;
                bossDowns = bossStuns = bossAir = bossFreezes = 0; bossBreaksAtStart = b.PoiseBreaks;
            }
            bossBreaks = b.PoiseBreaks - bossBreaksAtStart;
            if (b.State != bossState)
            {
                if (b.State == EnemyState.Down && bossState != EnemyState.Air) bossDowns++;
                if (b.State == EnemyState.Stun) bossStuns++;
                if (b.State == EnemyState.Air) { bossAir++; bossDowns++; }
                bossState = b.State;
            }
            if (b.Frozen && !bossFrozen) bossFreezes++;
            bossFrozen = b.Frozen;
        }

        void EndBoss(ChapterCombat stats, bool won)
        {
            if (bossName == null) return;
            stats.bosses.Add($"{bossName}	{(won ? "won" : "lost")}	{Time.time - bossSeen:0}	{bossBreaks}	" +
                             $"{bossDowns}	{bossStuns}	{bossAir}	{bossFreezes}");
            watchedBoss = null; bossName = null;
        }

        /// "prince·Charge 3, hopper 1": most hits first.
        static string HitList(Dictionary<string, int> hits) =>
            string.Join(", ", hits.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Select(p => $"{p.Key} {p.Value}"));

        /// One attempt at a room with the enemies fighting back: CampaignBot plays until the room is clear, the hero falls,
        /// or the attempt runs out of time. A room that already cost maxDeaths defeats (or one that runs out of time) is
        /// finished off by the autopilot.
        /// The solo maze's gear (phase 3): open the room's crates, take the piece that raises the desk's 当量 most (a 2 选 1
        /// crate sends the rest away), eat the plates the hero needs, then wear what the desk's greedy player would
        /// (GearBag.AutoEquip). Records the gear and HP the chapter is left with (GEAR rows).
        IEnumerator TakeGear(LevelDirector d, CampaignState s, string tag)
        {
            var bag = d.Player ? d.Player.Gear : null;
            if (bag == null) yield break;
            // a boss room: 首领宝箱, then the crates brought along
            for (float t0 = Time.time; d && !d.Completed && d.SpoilsComing && Time.time - t0 < 40f;) { if (d.Story && d.Story.Showing) break; yield return null; }
            if (!d || d.Completed || !d.Player) yield break;
            string hero = d.Player.Def.id;
            for (int guard = 0; guard < 60 && d && !d.Completed && d.GearFloor; guard++)
            {
                var next = d.GearFloor.NextFor(d.Player, o => gearTier >= 0 && !CampaignGear.May(bag, o.item, gearTier, gearSet)
                    ? -1 : bag.ScoreWith(o, hero));   // (a fixed gear tier: a set piece it may not wear comes last)
                if (next == null) break;
                d.Player.Teleport(next.Value.x, next.Value.y, 1f);
                yield return null; yield return null; yield return null;
                if (!d.GearFloor.OpenAt(d.Player)) d.GearFloor.TakeAt(d.Player);   // F at its crate, E at a piece (主创 12-22)
                yield return null;
            }
            if (!d || d.Completed || !d.Player) yield break;
            KeepGearTier(d, s, tag);   // before the greedy player sees them: set pieces beyond the tier are gone
            // a piece for an attribute the next moves lack beats a stronger one, as for a player reading the study board
            // (12-23: half the runs reached chapter 3 without a middle move while the backpack was full of other pieces)
            var growth = d.SoloGrowth;
            int main = studyRoute is >= 0 and < RunSkillGrowth.Routes ? studyRoute : SkillLoadout.OpenRoute(hero);
            System.Func<GearLoadout, double> lacking = null;
            if (growth != null && growth.Occupies && main >= 0)
            {
                var need = CampaignGear.Needs(growth, hero, main);
                // the tier's own pieces stay on (KeepGearTier would put them back and undo the choice)
                var kit = gearTier > 0 ? CampaignGear.Kit(gearTier, gearSet, hero) : new List<GearItem>();
                lacking = l => 6 * CampaignGear.Short(GearMath.AttrsOf(DesignData.Current.gear, l), need)   // 6: gear.json keepSkill
                               + 1000 * CampaignGear.Missing(l, kit);
            }
            if (bag.AutoEquip(hero, lacking) > 0) s.Save();
            KeepGearTier(d, s, tag);   // and after it: the tier's own pieces are back on
            if (!real) yield break;
            var c = Combat(s);
            if (d.Node.kind == NodeKind.Shop) c.foodPaid += BuyFood(d, s, bag);
            var a = bag.Attrs();
            c.gear = $"{a.i:0}/{a.t:0}/{a.p:0}";
            c.worn = bag.worn.Count;
            c.pack = bag.pack.Count;
            c.rules = string.Join(",", bag.Rules());
            c.sets = CampaignGear.Sets(bag);
            c.packAttrs = CampaignGear.PackAttrs(bag);
            c.hpLeft = d.Player.maxHp > 0 ? d.Player.Hp / (float)d.Player.maxHp : 1f;
            c.maxHp = d.Player.maxHp;
            c.funds = RunState.Current?.Currency ?? -1;
        }

        /// The fixed gear tier (-campaign-gear): what the hero wears brought to it. Fails the run when it cannot be.
        void KeepGearTier(LevelDirector d, CampaignState s, string tag)
        {
            var bag = gearTier >= 0 && d && d.Player ? d.Player.Gear : null;
            if (bag == null) return;
            string hero = d.Player.Def.id;
            if (CampaignGear.Keep(bag, hero, gearTier, gearSet)) s.Save();
            string wrong = CampaignGear.Wrong(bag, hero, gearTier, gearSet);
            if (wrong != null && gearWrong.Add(wrong)) Fail($"{tag}: gear tier {gearTier}: {wrong}");
        }
        readonly HashSet<string> gearWrong = new HashSet<string>();   // each complaint once, not in every room

        /// At the merchant, as a careful player would: HP carries from room to room in the solo maze and only food heals,
        /// so buy plates (the big one first while it all fits) until the hero is at 70% or the 经费 runs out. Returns what it paid.
        static int BuyFood(LevelDirector d, CampaignState s, GearBag bag)
        {
            var p = d.Player; var run = RunState.Current;
            if (!p || run == null) return 0;
            int paid = 0;
            for (int guard = 0; guard < 12 && p.IsAlive && p.Hp < p.maxHp * .7f; guard++)
            {
                float missing = 1f - p.Hp / (float)p.maxHp;
                int tier = missing >= GearField.FoodShare(2) ? 2 : missing >= GearField.FoodShare(1) ? 1 : 0;
                int before = run.Currency;
                bool ok = false;
                for (int t = tier; t >= 0 && !ok; t--) ok = StallTrade.Do(StallDeal.Food, t, bag, run, p, s.chapter, 0);
                if (!ok) break;
                paid += before - run.Currency;
            }
            if (paid > 0) s.Save();
            return paid;
        }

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
            if (d.Chest && d.Chest.HoldsCrate) d.Chest.DevSolve();   // a 宝箱房's mechanism: solved, as a player would (第 7 阶段 7e)
            var stats = Combat(s);
            if (!peaceful) stats.tries++;
            fightStats = peaceful ? null : stats;
            CombatEvents.Hit -= OnHit;
            CombatEvents.Hit += OnHit;
            // (the camp a defeat leads to keeps the lost room's place in the save: never count it as that room)
            bool assist = !peaceful && defeats >= maxDeaths && !(rides && FirstRideAtBoss(d));
            if (assist) { fightAssisted = true; fightWhy = $"{defeats} defeats"; }
            bool boss = n.kind == NodeKind.Boss || n.kind == NodeKind.Final;
            float limit = boss ? BossRoomLimit : RoomLimit;
            bot = new CampaignBot(d.Player);
            int deathsBefore = RunState.Current?.Data.Deaths ?? 0;
            float started = Time.time, nextLook = 0f;
            scene = null;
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
                    if (d.Story.CurrentScene == "3-F-2" && d.Story.CurrentKey != "" && s.Seen("3-F-2"))
                        Fail($"{tag}: interrupted mandrill dialogue would be skipped on reload");
                }
                if (!assist)
                {
                    if (!peaceful)
                    {   // the frame just gone, spent on what the bot chose last tick
                        stats.doing.TryGetValue(bot.Doing, out float spentDoing);
                        stats.doing[bot.Doing] = spentDoing + Time.deltaTime;
                        AddScene(stats, 0, Time.deltaTime);
                        scene = SceneNow(boss);
                        if (d.Player.maxHp > 0) stats.hpLow = Mathf.Min(stats.hpLow, d.Player.Hp / (float)d.Player.maxHp);
                    }
                    WatchBoss(d);
                    bot.Tick();
                }
                yield return null;
            }
            if (!peaceful) EndBoss(stats, d && d.Player.IsAlive);
            watchedBoss = null; bossName = null;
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
                stats.mashed += bot.Mashed;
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
            while (d && !d.Completed && d.Story && (d.Story.Showing || d.Stroll && !d.Stroll.Over) && Time.realtimeSinceStartup - t < StoryLimit)
            {
                Note(d);
                yield return null;
            }
            if (d && !d.Completed && d.Story && (d.Story.Showing || d.Stroll && !d.Stroll.Over)) Fail($"story still on screen after {StoryLimit:0} s");
        }

        void Note(LevelDirector d)
        {
            string key = d && d.Story ? d.Story.CurrentKey : "";
            if (key == "") return;
            if (key[0] == '@' && cardsChecked.Add(key))
            {
                string picture = StoryScript.Main ? StoryScript.Main.Achievement(key.Substring(1))?.image : null;
                if (string.IsNullOrEmpty(picture) || !GameSprites.Get(picture)) missingArt.Add($"achievement {key} picture '{picture}'");
            }
            string id = key[0] == '@' ? "achievement-" + key.Substring(1) : d.Story.CurrentScene;
            if (photographed.Add(id)) Capture("scene-" + id);
        }

        /// Every scene of the script was read, in the order of the script's own list, and the achievement unlocked.
        void CheckStory()
        {
            var played = new List<string>();
            foreach (var key in StoryStage.Log)
            {
                if (key.StartsWith("!")) continue;
                string id = key.StartsWith("@") ? key : key.Split('#')[0];
                if (played.Count == 0 || played[played.Count - 1] != id) played.Add(id);
            }
            var script = StoryScript.Main;
            if (!script) { Fail("no story script (Resources/Story)"); return; }
            int pages = 0;
            foreach (var key in StoryStage.Log) if (!key.StartsWith("!")) pages++;
            log.AppendLine($"story: {played.Count} scene runs, {pages} pages, order {string.Join(" ", played)}");
            foreach (var scene in script.scenes)
                if (!played.Contains(scene.id)) Fail($"scene {scene.id} never played");
            var repeats = new HashSet<string>();
            foreach (var id in played) if (!repeats.Add(id) && !id.Contains("-F") && !id.StartsWith("3-H")) Fail($"scene {id} played twice");
            foreach (var a in script.achievements)
                if (!StoryCollection.Has(a.id) || StoryStage.Log.FindAll(key => key == "@" + a.id).Count != 1)
                    Fail($"achievement 《{a.title}》 must be shown once and unlocked");
        }

        void CheckBystanders(LevelDirector d, string tag)
        {
            var absent = d.AbsentHeroes();
            int standing = d.Bystanders.Count(b => b && b.activeInHierarchy);
            if (standing != absent.Count)
                Fail($"{tag}: {absent.Count} heroes are not in the party but {standing} stand in the room");
        }

        void Fail(string msg) { fails++; log.AppendLine("FAIL " + msg); }

        static string ChapterName(int chapter) => chapter == 0 ? "camp" : chapter == 7 ? "final" : chapter == 8 ? "hidden" : "ch" + chapter;

        void Finish()
        {
            if (rides) ReportRides();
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
            StoryStage.AutoAdvanceSeconds = 0;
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
            log.AppendLine("  levels = the main branch's General / middle A / middle B / ultimate; spent, held = study resources 文献/数据/样本 spent so far and left;\n" +
                          "  in the maze (no study drops) spent = 智力/技艺/体能 the learned moves take, held = moves known on every branch and their levels");
            log.AppendLine("CHAPTER\tplaythrough\tchapter\tfight_s\trooms\ttries\tdeaths\tassisted\thits\tdodges\tskills\t文献\t数据\t样本\tlost\tlevels\tspent\theld\tmashed");
            var total = new ChapterCombat();
            var totalDrops = new int[StudyResource.Count + 1];
            foreach (var pair in combat)
            {
                var c = pair.Value;
                if (c.tries == 0 && c.rooms == 0) continue;   // the camp and the interludes: nothing to fight
                dropsByChapter.TryGetValue(pair.Key, out var t);
                t ??= new int[StudyResource.Count + 1];
                log.AppendLine($"CHAPTER\t{pair.Key.cycle}\t{ChapterName(pair.Key.chapter)}\t{c.fight:0}\t{c.rooms}\t{c.tries}\t{c.deaths}\t{c.assisted}\t" +
                               $"{c.hits}\t{c.dodges}\t{c.skills}\t{t[0]}\t{t[1]}\t{t[2]}\t{t[3]}\t{c.levels}\t{c.spent}\t{c.held}\t{c.mashed}");
                total.fight += c.fight; total.rooms += c.rooms; total.tries += c.tries; total.deaths += c.deaths;
                total.assisted += c.assisted; total.hits += c.hits; total.dodges += c.dodges; total.skills += c.skills;
                foreach (var d in c.dealt) { total.dealt.TryGetValue(d.Key, out long n); total.dealt[d.Key] = n + d.Value; }
                foreach (var d in c.kind) { total.kind.TryGetValue(d.Key, out long n); total.kind[d.Key] = n + d.Value; }
                foreach (var d in c.scenes) { total.scenes.TryGetValue(d.Key, out var n); total.scenes[d.Key] = (n.dealt + d.Value.dealt, n.seconds + d.Value.seconds); }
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
            // the same by kind (主创 12-21 整局难度): 普攻 vs skills, and the skills by the route of the bot's last cast
            log.AppendLine("KIND\tplaythrough\tchapter\tdealt\tby kind (share)");
            foreach (var pair in combat)
                if (pair.Value.fight > 0.05f) log.AppendLine(KindRow(pair.Key.cycle, ChapterName(pair.Key.chapter), pair.Value));
            log.AppendLine(KindRow(startCycle, "all", total));
            // the same by scene (主创 12-22 强弱表): damage a second in boss rooms, in a crowd, with one or two about
            log.AppendLine("SCENE\tplaythrough\tchapter\tscene\tdealt\tseconds\tper_s");
            foreach (var pair in combat)
                foreach (var row in pair.Value.scenes) log.AppendLine(SceneRow(pair.Key.cycle, ChapterName(pair.Key.chapter), row.Key, row.Value));
            foreach (var row in total.scenes) log.AppendLine(SceneRow(startCycle, "all", row.Key, row.Value));
            // every boss fight: who, won or lost, seconds, poise breaks, times down (launches included), stuns, launches, freezes
            log.AppendLine("BOSS\tplaythrough\tchapter\tboss\tresult\tseconds\tbreaks\tdowns\tstuns\tlaunched\tfrozen");
            foreach (var pair in combat)
                foreach (var row in pair.Value.bosses) log.AppendLine($"BOSS\t{pair.Key.cycle}\t{ChapterName(pair.Key.chapter)}\t{row}");
            // where the bot's fighting seconds went (CampaignBot.Doing)
            foreach (var pair in combat)
                if (pair.Value.doing.Count > 0) log.AppendLine($"DOING\t{pair.Key.cycle}\t{ChapterName(pair.Key.chapter)}\t{DoingList(pair.Value.doing)}");
            log.AppendLine($"DOING\t{startCycle}\tall\t{DoingList(total.doing)}");
            // the solo maze's gear and health (phase 3: HP carries from room to room, only food and the hookah heal):
            // attributes 智力/技艺/体能, pieces worn and carried, chapter rules lit, the HP share the chapter was left with,
            // the lowest share a fight of it reached (0 = a defeat), max HP, plates eaten
            log.AppendLine("GEAR\tplaythrough\tchapter\tattrs\tworn\tpack\trules\thp_left\thp_low\tmax_hp\tplates\tfunds\tfood_paid\tsets\tpack_attrs");
            foreach (var pair in combat)
            {
                var c = pair.Value;
                if (c.tries == 0 && c.rooms == 0 && c.gear == "") continue;
                log.AppendLine($"GEAR\t{pair.Key.cycle}\t{ChapterName(pair.Key.chapter)}\t{c.gear}\t{c.worn}\t{c.pack}\t{c.rules}\t" +
                               $"{c.hpLeft * 100:0}%\t{c.hpLow * 100:0}%\t{c.maxHp}\t{c.plates}\t{c.funds}\t{c.foodPaid}\t{c.sets}\t{c.packAttrs}");
            }
        }

        static string DamageRow(int cycle, string chapter, ChapterCombat c)
        {
            long dealt = c.dealt.Values.Sum();
            return $"DAMAGE\t{cycle}\t{chapter}\t{dealt}\t{dealt / Mathf.Max(1f, c.fight):0}\t" +
                   string.Join(", ", c.dealt.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"));
        }

        static string KindRow(int cycle, string chapter, ChapterCombat c)
        {
            long dealt = c.kind.Values.Sum();
            return $"KIND\t{cycle}\t{chapter}\t{dealt}\t" + string.Join(", ", c.kind.OrderByDescending(p => p.Value)
                .Select(p => $"{p.Key} {p.Value} ({100f * p.Value / Mathf.Max(1, dealt):0}%)"));
        }

        static string SceneRow(int cycle, string chapter, string name, (long dealt, float seconds) s) =>
            $"SCENE\t{cycle}\t{chapter}\t{name}\t{s.dealt}\t{s.seconds:0}\t{s.dealt / Mathf.Max(.1f, s.seconds):0}";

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
