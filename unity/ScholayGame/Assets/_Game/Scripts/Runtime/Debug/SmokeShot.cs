using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Build smoke test, only active when the player is started with `-smoke-shot <png path>`:
    /// waits for the level to settle, fires a few shots, saves a screenshot and quits.
    /// `-smoke-dev` additionally opens the developer panel and hit boxes (development builds only).
    /// Example: ScholayGame.app/Contents/MacOS/ScholayGame -screen-fullscreen 0 -smoke-shot /tmp/shot.png -smoke-dev
    public class SmokeShot : MonoBehaviour
    {
        string path;
        bool dev;
        bool releaseSmoke;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-smoke-shot");
            bool release = Array.IndexOf(args, "-release-smoke") >= 0;
            if (!release && (i < 0 || i + 1 >= args.Length)) return;
            int data = Array.IndexOf(args, "-scholayDataPath");
            if (release && (data < 0 || data + 1 >= args.Length || !Path.IsPathRooted(args[data + 1])))
            {
                Debug.LogError("[ReleaseSmoke] A disposable -scholayDataPath is required.");
                Application.Quit(1);
                return;
            }
            Application.runInBackground = true;   // the test window may not get focus; the game pauses without focus otherwise
            var s = new GameObject("SmokeShot").AddComponent<SmokeShot>();
            s.releaseSmoke = release;
            if (!release) s.path = args[i + 1];
            s.dev = Array.IndexOf(args, "-smoke-dev") >= 0;
            DontDestroyOnLoad(s.gameObject);
        }

        IEnumerator Start()
        {
            if (releaseSmoke)
            {
                yield return RunReleaseSmoke();
                yield break;
            }
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == LanMenu.LobbyScene)
            {
                LanMenu.StartSolo(0);
                yield return null;
            }
            Debug.Log($"[SmokeShot] started, dev mode available: {Dev.Available}");
            yield return new WaitForSecondsRealtime(2.5f);
            var level = FindFirstObjectByType<LevelDirector>();
            var p = level ? level.Player : null;
            Debug.Log($"[SmokeShot] level {(level ? "ok" : "MISSING")}, player {(p ? p.Def.displayName : "MISSING")}, enemies {(level ? level.EnemiesAlive : -1)}");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (dev)
            {   // the panel lives in its own window now: check its server answers from inside the built game
                Dev.ShowHitboxes = true;
                string url = DevServer.Url, got = null;
                var t = System.Threading.Tasks.Task.Run(() => { using (var wc = new System.Net.WebClient { Encoding = System.Text.Encoding.UTF8 }) got = wc.DownloadString(url + "api/state"); });
                float until = Time.realtimeSinceStartup + 4f;
                while (!t.IsCompleted && Time.realtimeSinceStartup < until) yield return null;
                Debug.Log($"[SmokeShot] dev panel server {url}: {(got != null && got.Contains("\"player\"") ? "ok" : "NO ANSWER")} ({got?.Length ?? 0} bytes)");
            }
#endif
            if (p)
            {   // a couple of shots so the screenshot shows the weapon out
                p.keyboardEnabled = false;
                p.autoFirePress = true;
                yield return new WaitForSeconds(Mathf.Max(.12f, p.FireInterval));
                p.autoFirePress = true;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-smoke-blur") >= 0)
            {   // show the hit blur at full strength in the screenshot
                GameFeel.BlurSeconds = 5f;
                GameFeel.Blur(0.3f);
            }
            yield return new WaitForSecondsRealtime(0.15f);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(1.5f);
            Debug.Log($"[SmokeShot] screenshot {(File.Exists(path) ? "saved" : "MISSING")}: {path}");
            Application.Quit(0);
        }

        IEnumerator RunReleaseSmoke()
        {
            if (SceneManager.GetActiveScene().name != LanMenu.LobbyScene || !FindFirstObjectByType<LanMenu>())
            {
                Debug.LogError("[ReleaseSmoke] The release did not start in the lobby.");
                Application.Quit(1);
                yield break;
            }

            // The version line a player would quote in a bug report must be on the lobby panel.
            string line = BuildInfo.Line;
            bool shown = Array.Exists(FindObjectsByType<Text>(FindObjectsSortMode.None), t => t.isActiveAndEnabled && t.text == line);
            if (!shown || BuildInfo.Number == "")
            {
                Debug.LogError($"[ReleaseSmoke] The lobby does not show a stamped version line (\"{line}\", shown {shown}).");
                Application.Quit(1);
                yield break;
            }
            Debug.Log($"[ReleaseSmoke] lobby version {line} · {BuildInfo.Commit}");

            // -release-smoke-updates <folder>: first click through the 更新内容 page as a player would, leaving a
            // screenshot of every page in the folder (that needs a window: without a graphics device only the text is checked).
            string[] args = Environment.GetCommandLineArgs();
            int updatesArg = Array.IndexOf(args, "-release-smoke-updates");
            if (updatesArg >= 0)
            {
                string failure = null;
                yield return WalkUpdates(updatesArg + 1 < args.Length ? args[updatesArg + 1] : "", why => failure = why);
                if (failure != null)
                {
                    Debug.LogError("[ReleaseSmoke] 更新内容: " + failure);
                    Application.Quit(1);
                    yield break;
                }
            }

            // -release-smoke-continue: the data folder holds a copy of a solo save. Continue it through the lobby's own
            // buttons and walk out of camp into the room it stands at.
            if (Array.IndexOf(args, "-release-smoke-continue") >= 0)
            {
                string failure = null;
                yield return ContinueSave(why => failure = why);
                if (failure != null)
                {
                    Debug.LogError("[ReleaseSmoke] 继续游戏: " + failure);
                    Application.Quit(1);
                    yield break;
                }
                Debug.Log("[ReleaseSmoke] PASS lobby, gameplay scene and player");
                Application.Quit(0);
                yield break;
            }

            // A new solo adventure (the profile is disposable): camp first, then walk out into chapter 1.
            // -release-smoke-cycle 2 puts that camp at the start of the second playthrough, as if the first were done.
            int cycle = 1;
            int cycleArg = Array.IndexOf(Environment.GetCommandLineArgs(), "-release-smoke-cycle");
            if (cycleArg >= 0 && (cycleArg + 1 >= Environment.GetCommandLineArgs().Length ||
                                  !int.TryParse(Environment.GetCommandLineArgs()[cycleArg + 1], out cycle) || cycle < 1 || cycle > Campaign.Playthroughs))
            {
                Debug.LogError("[ReleaseSmoke] -release-smoke-cycle needs a playthrough number (1-3).");
                Application.Quit(1);
                yield break;
            }
            if (cycle > 1)
            {
                CampaignState.JumpTo(0, cycle);
                Debug.Log($"[ReleaseSmoke] starting playthrough {cycle} at camp");
            }
            StoryStage.AutoAdvanceSeconds = .05f;
            LanMenu.StartSolo(0);
            float deadline = Time.realtimeSinceStartup + 60f;
            LevelDirector level = null;
            while (Time.realtimeSinceStartup < deadline &&
                   (SceneManager.GetActiveScene().name != LanMenu.GameScene || !(level = FindFirstObjectByType<LevelDirector>())))
                yield return null;

            yield return null; // allow the loaded level to complete its first Start and Update
            if (SceneManager.GetActiveScene().name != LanMenu.GameScene || !level || !level.Story ||
                !level.Player || level.Player.Def == null || !level.Player.IsAlive || !level.CampaignMode)
            {
                Debug.LogError("[ReleaseSmoke] The gameplay scene or its player did not initialize.");
                Application.Quit(1);
                yield break;
            }
            Debug.Log($"[ReleaseSmoke] solo adventure loaded {level.Node.kind} {level.CurrentRoom}, hero {level.Player.Def.id}");

            deadline = Time.realtimeSinceStartup + 90f;
            var camp = level;
            while (Time.realtimeSinceStartup < deadline)
            {
                level = FindFirstObjectByType<LevelDirector>();
                if (level && level != camp && level.Player && level.Node.kind != NodeKind.Hub && level.EnemiesAlive > 0) break;
                // Walk the hero to the open door whenever no story page holds them back.
                if (level && level == camp && level.Cleared && level.Player && level.Player.IsAlive && !(level.Story && level.Story.Showing))
                    LevelDirector.StandAtExit(level.Player, level.Player.Body.depth);
                yield return null;
            }
            var campaign = CampaignState.Current;
            if (!level || level == camp || level.Node.kind == NodeKind.Hub || level.EnemiesAlive <= 0 || campaign.chapter != 1 ||
                campaign.playthrough != cycle || !level.Player || !level.Player.IsAlive)
            {
                Debug.LogError($"[ReleaseSmoke] The solo adventure did not reach a chapter 1 fight (playthrough {campaign.playthrough}, " +
                               $"chapter {campaign.chapter}, room {(level ? level.CurrentRoom : "none")}).");
                Application.Quit(1);
                yield break;
            }
            Debug.Log($"[ReleaseSmoke] chapter 1 fight started: {level.Node.kind} {level.CurrentRoom}, {level.EnemiesAlive} enemies");
            if (cycle > 1)
            {
                string failure = null;
                yield return WalkFirstChapter(level, cycle, why => failure = why);
                if (failure != null)
                {
                    Debug.LogError($"[ReleaseSmoke] Playthrough {cycle} chapter 1: {failure}");
                    Application.Quit(1);
                    yield break;
                }
            }
            Debug.Log("[ReleaseSmoke] PASS lobby, gameplay scene and player");
            Application.Quit(0);
        }

        /// Presses the lobby button of that name, as a click would. False when no such button can be pressed.
        static bool Click(string name)
        {
            var button = Array.Find(FindObjectsByType<Button>(),
                b => b.isActiveAndEnabled && b.interactable && b.name == name);
            if (button) button.onClick.Invoke();
            return button;
        }

        /// 单人游戏 › 继续游戏 through the lobby's buttons, on the solo save in the data folder, straight into the room the save
        /// stands at (a save at camp: 单人游戏 › 出发, then out of camp into chapter 1). Nothing of the save may be lost on the way: playthrough, chapter, step, hero, and
        /// the hero's study record (a 0.1.0 save's four levels land on the hero's main route).
        IEnumerator ContinueSave(Action<string> fail)
        {
            if (!CampaignState.HasSave) { fail("the data folder has no solo save"); yield break; }
            CampaignState onDisk;
            try { onDisk = JsonUtility.FromJson<CampaignState>(File.ReadAllText(CampaignState.SavePath)); }
            catch (Exception e) { fail("the save file does not parse: " + e.Message); yield break; }
            if (onDisk == null) { fail("the save file is empty"); yield break; }
            var saved = CampaignState.Current;
            int playthrough = saved.playthrough, chapter = saved.chapter, step = saved.step;
            int hero = Mathf.Clamp(saved.soloCharacter, 0, CharacterDef.Roster.Count - 1);
            string heroId = CharacterDef.Roster[hero].id, summary = saved.Summary();
            if (playthrough != onDisk.playthrough || chapter != onDisk.chapter || step != onDisk.step || saved.soloCharacter != onDisk.soloCharacter)
            {
                fail($"the save loaded as playthrough {playthrough} chapter {chapter} step {step}, the file says " +
                     $"{onDisk.playthrough}/{onDisk.chapter}/{onDisk.step}");
                yield break;
            }
            Debug.Log($"[ReleaseSmoke] save found: {summary} (playthrough {playthrough}, chapter {chapter}, step {step})");

            if (!Click("单人游戏")) { fail("the lobby has no 单人游戏 button"); yield break; }
            yield return null;
            yield return null;
            bool underWay = saved.HasRun;
            if (underWay && !Array.Exists(FindObjectsByType<Text>(), t => t.isActiveAndEnabled && t.text == summary))
            { fail($"the save page does not show \"{summary}\""); yield break; }
            StoryStage.AutoAdvanceSeconds = .05f;
            string go = underWay ? "继续游戏" : "出发";
            if (!Click(go)) { fail($"no {go} button after 单人游戏"); yield break; }

            float deadline = Time.realtimeSinceStartup + 60f;
            LevelDirector camp = null;
            while (Time.realtimeSinceStartup < deadline &&
                   (SceneManager.GetActiveScene().name != LanMenu.GameScene || !(camp = FindAnyObjectByType<LevelDirector>())))
                yield return null;
            yield return null;   // allow the loaded level to complete its first Start and Update
            if (!camp || !camp.Player || camp.Player.Def == null || !camp.Player.IsAlive || !camp.CampaignMode)
            { fail("the gameplay scene or its player did not initialize"); yield break; }
            var now = CampaignState.Current;
            if (camp.Player.Def.id != heroId || now.playthrough != playthrough || now.chapter != chapter || now.step != step)
            {
                fail($"continued as {camp.Player.Def.id} at playthrough {now.playthrough} chapter {now.chapter} step {now.step}, " +
                     $"the save is {heroId} at {playthrough}/{chapter}/{step}");
                yield break;
            }

            // the study record in play against the file's
            static string Join(int[] values) => values == null ? "-" : string.Join("/", values);
            int main = SkillLoadout.OpenRoute(heroId);
            var growth = camp.Player.RunGrowth;
            var file = onDisk.heroGrowth?.Find(g => g != null && g.heroId == heroId);
            string record = "no study record in the file yet";
            if (growth == null) { fail("the hero has no study record in play"); yield break; }
            if (file != null && file.playthrough == playthrough)
            {
                bool old = file.levels != null && file.levels.Length == RunSkillGrowth.Stages;   // 0.1.0: the main route's four stages
                for (int route = 0; route < RunSkillGrowth.Routes; route++)
                    for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
                    {
                        int node = RunSkillGrowth.Node(route, stage);
                        int want = old ? route == main ? Mathf.Clamp(file.levels[stage], stage == 0 ? 1 : 0, RunSkillGrowth.MaxLevel) : -1
                            : file.levels != null && node < file.levels.Length ? file.levels[node] : -1;
                        if (want >= 0 && growth.Level(route, stage) != want)
                        { fail($"the save's level {want} of route {route} stage {stage} is {growth.Level(route, stage)} in play"); yield break; }
                    }
                for (int r = 0; r < StudyResource.Count; r++)
                    if (file.resources != null && r < file.resources.Length && growth.Held(r) != Mathf.Max(0, file.resources[r]) ||
                        file.spent != null && r < file.spent.Length && growth.Spent(r) != Mathf.Max(0, file.spent[r]))
                    { fail($"the save's {StudyResource.Names[r]} (held {Join(file.resources)}, spent {Join(file.spent)}) changed in play"); yield break; }
                var levels = new int[RunSkillGrowth.Stages];
                for (int stage = 0; stage < levels.Length; stage++) levels[stage] = growth.Level(main, stage);
                record = $"study record version {file.version} in the file, {growth.version} in play, main route {Join(levels)}, " +
                         $"backpack {growth.Held(0)}/{growth.Held(1)}/{growth.Held(2)}, spent {growth.Spent(0)}/{growth.Spent(1)}/{growth.Spent(2)}, as saved";
            }
            else if (file != null)
            {
                // an earlier playthrough's record: this playthrough's must be an empty one
                if (!CampaignAutopilot.StartsFromNothing(growth, heroId))
                { fail($"the file's study record is of playthrough {file.playthrough}, yet playthrough {playthrough} does not start from nothing"); yield break; }
                record = $"the file's study record is of playthrough {file.playthrough}: this one starts from nothing (checked)";
            }
            Debug.Log($"[ReleaseSmoke] continued: {now.Summary()}, hero {heroId}; {record}");

            // a run under way is in its room already; from camp, out of the door into chapter 1
            deadline = Time.realtimeSinceStartup + 90f;
            LevelDirector room = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                var level = FindAnyObjectByType<LevelDirector>();
                if (underWay && level && level.Player && level.Node.kind != NodeKind.Hub) { room = level; break; }
                if (level && level != camp && level.Player && level.Node.kind != NodeKind.Hub &&
                    (level.EnemiesAlive > 0 || level.Node.kind == NodeKind.Interlude)) { room = level; break; }
                if (level && level == camp && level.Cleared && level.Player && level.Player.IsAlive && !(level.Story && level.Story.Showing))
                    LevelDirector.StandAtExit(level.Player, level.Player.Body.depth);
                yield return null;
            }
            now = CampaignState.Current;
            int wantChapter = Mathf.Max(chapter, 1);
            if (!room || !room.Player.IsAlive || now.playthrough != playthrough || now.chapter != wantChapter || (chapter > 0 && now.step != step))
            {
                fail($"the save did not lead to chapter {wantChapter} step {step} (playthrough {now.playthrough}, chapter {now.chapter}, " +
                     $"step {now.step}, room {(room ? room.CurrentRoom : "none")})");
                yield break;
            }
            string boss = "";
            foreach (var e in Enemy.All)
                if (e && e.Alive && e.isBoss) boss = $", boss {e.clipPrefix} hp {e.maxHp}";
            Debug.Log($"[ReleaseSmoke] the save's room: playthrough {now.playthrough} chapter {now.chapter} step {now.step}, " +
                      $"{room.Node.kind} {room.CurrentRoom}, {room.EnemiesAlive} enemies{boss}");
        }

        /// The 更新内容 page through its own buttons: 下一页 until it greys out, a screenshot a page. Every page must show
        /// where the keyboard focus is and hold its notes inside their boxes above the buttons; then every note of
        /// Resources/Changelog.txt must have been on a page, word for word. Leaves the lobby back on its home page.
        IEnumerator WalkUpdates(string folder, Action<string> fail)
        {
            static string Bare(string text) => string.Concat(text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            bool shots = Path.IsPathRooted(folder) && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (shots) Directory.CreateDirectory(folder);
            var menu = FindAnyObjectByType<LanMenu>();
            if (!Click("更新内容")) { fail("the lobby has no 更新内容 button"); yield break; }
            var shown = new System.Text.StringBuilder();
            int pages = 0;
            while (true)
            {
                yield return null;
                yield return null;
                pages++;
                // These clicks come after the frame's Update calls, the one case in which a redrawn page lost its frame.
                if (!menu || menu.FramedControl == null) { fail($"page {pages} of 更新内容 does not show where the keyboard focus is"); yield break; }
                var back = Array.Find(FindObjectsByType<Button>(), b => b.isActiveAndEnabled && b.name == "返回");
                if (!back) { fail($"page {pages} of 更新内容 has no 返回 button"); yield break; }
                float floor = -((RectTransform)back.transform).anchoredPosition.y;
                foreach (var text in FindObjectsByType<Text>())
                {
                    if (!text.isActiveAndEnabled || text.name != "Entry") continue;
                    shown.Append(text.text).Append('\n');
                    string wrong = SoloSaveProbe.OutsideBox(text, floor);
                    if (wrong != null) { fail($"a note on page {pages} of 更新内容 is outside its box: {wrong}"); yield break; }
                }
                if (shots)
                {
                    string file = Path.Combine(folder, $"updates-{pages:00}.png");
                    if (File.Exists(file)) File.Delete(file);
                    ScreenCapture.CaptureScreenshot(file);
                    float until = Time.realtimeSinceStartup + 5f;
                    while (!File.Exists(file) && Time.realtimeSinceStartup < until) yield return null;
                }
                if (pages >= 200 || !Click("下一页")) break;
            }
            string all = Bare(shown.ToString());
            var sections = BuildInfo.Changelog();
            int notes = 0;
            foreach (var (heading, body) in sections)
                foreach (string raw in body.Split('\n'))
                {
                    string note = raw.Trim();
                    if (note == "") continue;
                    notes++;
                    if (note.StartsWith("- ")) note = note.Substring(2);
                    if (!all.Contains(Bare(note))) { fail($"a note under 「{heading}」 is not on any page word for word: {note}"); yield break; }
                }
            if (notes == 0) { fail("the page has no notes"); yield break; }
            Debug.Log($"[ReleaseSmoke] 更新内容 walked: {notes} notes under {sections.Count} headings on {pages} pages, " +
                      "each note inside its box, the keyboard focus drawn on every page" +
                      (shots ? $", a screenshot of each in {folder}" : ", no screenshots (no graphics device or folder)"));
            Click("返回");
            yield return null;
            yield return null;
        }

        /// The rest of a later playthrough's first chapter, from its first fight: every enemy is finished off as it
        /// appears (bosses included, through the damage system like a real kill), the story turns itself, and the hero
        /// walks out of each cleared room (the upper door in the school's practice room) until the chapter's interlude.
        IEnumerator WalkFirstChapter(LevelDirector room, int cycle, Action<string> fail)
        {
            int rooms = 0;
            string boss = null;
            float deadline = Time.realtimeSinceStartup + 240f;
            while (true)
            {
                string where = $"{room.Node.kind} {room.CurrentRoom}";
                while (room && !room.Cleared && !room.Completed && Time.realtimeSinceStartup < deadline)
                {
                    foreach (var e in Enemy.All.ToArray())
                    {
                        if (!e || !e.Alive) continue;
                        if (e.isBoss && boss == null)
                        {
                            boss = e.clipPrefix;
                            Debug.Log($"[ReleaseSmoke] playthrough {CampaignState.Current.playthrough} boss {e.clipPrefix} hp {e.maxHp} in {where}");
                        }
                        var finisher = new HitInfo { damage = 999999, type = HitType.Light };
                        DamageSystem.Deal(new DamagePacket { attacker = room.Player, owner = room.Player, source = DamageSource.Melee,
                            min = finisher.damage, max = finisher.damage, noCrit = true, reaction = finisher }, e);
                    }
                    yield return new WaitForSecondsRealtime(.2f);
                }
                if (!room || (!room.Cleared && !room.Completed)) { fail($"{where} was never cleared"); yield break; }
                if (!room.Player.IsAlive) { fail($"the hero fell in {where}"); yield break; }
                rooms++;
                Debug.Log($"[ReleaseSmoke] playthrough {CampaignState.Current.playthrough} room {where} cleared");
                // Leave once the clear's story is read. Wait for the death effects' delayed Destroy calls first (reloading
                // the scene while they are pending can deadlock, see CampaignAutopilot).
                yield return new WaitForSecondsRealtime(3f);
                var previous = room;
                room = null;
                while (Time.realtimeSinceStartup < deadline)
                {
                    var next = FindAnyObjectByType<LevelDirector>();
                    if (next && next != previous && next.Player) { room = next; break; }
                    if (previous && previous.Cleared && !previous.Completed && previous.Player && previous.Player.IsAlive &&
                        !(previous.Story && previous.Story.Showing))
                        LevelDirector.StandAtExit(previous.Player, CampaignState.Current.FirstChapterPracticeRoom ? DepthBody.MaxDepth - .2f : previous.Player.Body.depth);
                    yield return null;
                }
                if (!room) { fail($"no room after {where}"); yield break; }
                yield return null;   // let the new room run its first Start and Update
                if (room.Node.kind == NodeKind.Interlude || CampaignState.Current.chapter != 1)
                {
                    if (boss == null) { fail("the chapter ended without a boss fight"); yield break; }
                    if (CampaignState.Current.playthrough != cycle) { fail($"the save moved on to playthrough {CampaignState.Current.playthrough}"); yield break; }
                    Debug.Log($"[ReleaseSmoke] playthrough {cycle} chapter 1 walked: {rooms} rooms, boss {boss}, " +
                              $"then {room.Node.kind} {room.CurrentRoom}");
                    yield break;
                }
            }
        }
    }
}
