#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 剧情演出录像 (do storyfilm k=<dir>): films the story from now until the players have the room back or it is left, 1080p,
    /// with its sound. A line is read at a reader's pace, then confirmed the way a key press would. In a boss room that is
    /// still fought, the boss falls first. v=1: nothing is filmed, only checked; v=2: the scene is skipped after its fourth line;
    /// v=3: small and quick, for a look at every scene. In every mode but 1 and 2 StoryWatch looks at each line's picture; what it
    /// finds wrong is in the console, v=3 also keeps the picture (<dir>-<line>.png). Where they talk as they walk, it holds the way to the right.
    /// v=4: no film, but a picture of every line (<dir>/<line>.png). A built player does that by itself, and quits:
    ///   <player> -story-shots <scene>[,<scene>…] <dir> -scholayDataPath <empty dir>
    internal sealed class StoryFilm : MonoBehaviour
    {
        static StoryFilm running;

        internal static bool Start(LevelDirector level, string dir, int mode)
        {
            if (running || !level || !level.Story || mode is 0 or 3 or 4 && string.IsNullOrEmpty(dir)) return false;
            running = new GameObject("story film").AddComponent<StoryFilm>();
            running.StartCoroutine(running.Run(level, mode is 0 or 3 or 4 ? dir : null, mode));
            return true;
        }

        static int Wrong, Lines; static bool Passed;

        /// Into the room where a scene of the script plays, still to be played.
        internal static bool Into(string key, int hero)
        {
            var at = StoryScript.Main ? StoryScript.Main.Scene(key ?? "") : null;
            if (at == null) return false;
            int trip = key[0] - '0'; char where = key[2];
            int ch = where == 'F' || where == '6' && trip != 2 ? 7 : where is 'H' or 'E' ? 8 : where - '0';
            CampaignState.JumpTo(ch, trip);
            var cs = CampaignState.Current;
            bool inBoss = key is "2-6" or "3-4";
            cs.seenBeats.RemoveAll(b => b == key || b == "3-E" && where == 'H' || b.StartsWith(key + "-"));
            if (where == 'F' && !key.EndsWith("2") && trip != 2) cs.MarkSeen(trip + "-6");
            if (key.EndsWith("F-2")) { cs.MarkSeen(trip + "-6"); cs.MarkSeen(trip + "-F-1"); }
            if (key is "3-H-2" or "3-E") cs.MarkSeen("3-H-1");
            if (key == "3-E") cs.MarkSeen("3-H-2");
            if (ch is >= 1 and <= 6 && inBoss) cs.mazeCell = System.Linq.Enumerable.First(cs.MazeRoomCells(), c => cs.MazeCode(c) == "王");
            else if (ch is >= 1 and <= 6) cs.mazeInterlude = true;
            cs.Save();
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == LanMenu.LobbyScene) LanMenu.StartSolo(hero);
            else UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-story-shots");
            if (Application.isEditor || i < 0 || i + 2 >= args.Length || GameObject.Find("story shots")) return;
            if (System.Array.IndexOf(args, "-scholayDataPath") < 0) { Debug.LogError("[StoryShots] FAIL: give an empty -scholayDataPath"); Application.Quit(2); return; }
            var go = new GameObject("story shots"); DontDestroyOnLoad(go);
            Application.runInBackground = true;
            go.AddComponent<StoryFilm>().StartCoroutine(Shots(args[i + 1].Split(','), args[i + 2]));
        }

        static IEnumerator Shots(string[] scenes, string dir)
        {
            bool ok = true;
            foreach (var key in scenes)
            {
                yield return new WaitForSecondsRealtime(2f);
                Passed = false; Lines = Wrong = 0;
                bool began = false;
                if (Into(key, 0))
                    for (float until = Time.realtimeSinceStartup + 60f; !began && Time.realtimeSinceStartup < until;)
                    {
                        yield return new WaitForSecondsRealtime(1f);
                        began = Start(FindAnyObjectByType<LevelDirector>(), System.IO.Path.Combine(dir, key), 4);
                    }
                while (running) yield return null;
                bool good = began && Passed && Lines > 0 && Wrong == 0;
                ok &= good;
                Debug.Log($"[StoryShots] {(good ? "PASS" : "FAIL")} {key}: {Lines} lines, {Wrong} pictures wrong");
            }
            Debug.Log("[StoryShots] " + (ok ? "PASS" : "FAIL"));
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit(ok ? 0 : 1);
        }

        IEnumerator Run(LevelDirector level, string dir, int mode)
        {
            if (mode == 4) System.IO.Directory.CreateDirectory(dir);
            var film = dir != null && mode != 4 ? WindupFilm.Begin(dir, mode == 3 ? 640 : 1920, mode == 3 ? 360 : 1080) : null;
            float start = Time.time, kill = start + 1f;
            bool fight = !level.Cleared && !level.Story.Showing;
            while (level && !level.Completed && !level.Story.Showing && !level.Cleared && Time.time < start + 60f)
            {
                if (fight && Time.time >= kill) { DevMode.KillAll(); kill = Time.time + .5f; }
                yield return null;
            }
            int lines = 0; string was = null; bool looked = false; int bad = 0; float read = 0f, quiet = 0f, longest = 0f, beat = 0f;
            TestDevices keys = level.Stroll ? new TestDevices("story film") : null; bool held = false; string said = null; float saidAt = 0f;
            while (level && !level.Completed && quiet < 2.5f && Time.time < start + 400f)
            {
                var story = level.Story;
                bool talks = level.Stroll && !level.Stroll.Over;
                if (keys != null)
                {
                    var stroll = level.Stroll;
                    bool go = talks && level.CompanionsStand && stroll.Saying == null && level.Player.X < (stroll.Ladder?.x ?? LevelDirector.ExitX - 1f);
                    if (go != held) { held = go; InputSystem.QueueStateEvent(keys.kb, go ? new KeyboardState(Key.D) : new KeyboardState()); }
                    if (stroll && stroll.Saying != said) { said = stroll.Saying; saidAt = Time.time; if (said != null) lines++; }
                    if (said != null && saidAt > 0f && Time.time > saidAt + .9f && mode is 0 or 3 or 4)
                    {
                        saidAt = 0f;
                        if (StoryWatch.Walking(stroll) is { } off) { bad++; Debug.Log($"[StoryWatch] {stroll.Key}: {off}"); if (mode == 3) ScreenCapture.CaptureScreenshot($"{dir}-{stroll.Key.Replace('#', '_')}.png"); }
                        if (mode == 4) ScreenCapture.CaptureScreenshot($"{dir}/{stroll.Key.Replace('#', '_')}.png");
                    }
                }
                quiet = story.Showing || talks ? 0f : quiet + Time.deltaTime;
                if (story.CurrentKey != was)
                {
                    was = story.CurrentKey; read = beat = 0f; looked = false;
                    if (was != "") Debug.Log($"[StoryFilm] {Time.time - start:0.0} s {was}");
                }
                beat += Time.deltaTime;
                if (story.Reading)
                {
                    read += Time.deltaTime;
                    if (!looked && read >= .9f && mode is 0 or 3 or 4 && story.Theatre)
                    {
                        looked = true;
                        if (mode == 4) ScreenCapture.CaptureScreenshot($"{dir}/{was.Replace('#', '_')}.png");
                        if (StoryWatch.Look(story.Theatre, story.Theatre.Speaking, story.Line) is { } wrong)
                        {
                            bad++; Debug.Log($"[StoryWatch] {was}: {wrong}");
                            if (mode == 3) ScreenCapture.CaptureScreenshot($"{dir}-{was.Replace('#', '_')}.png");
                        }
                    }
                    if (read >= (mode == 0 ? story.ReadingTime : mode is 3 or 4 ? 1.2f : .1f)) { read = 0f; lines++; if (mode == 2 && lines == 4) story.SkipScene(); else story.Advance(); }
                }
                else if (story.Showing) longest = Mathf.Max(longest, beat);
                yield return null;
            }
            keys?.Dispose();
            if (film) film.End();
            Wrong = bad; Lines = lines; Passed = quiet >= 2.5f || !level || level.Completed;
            Debug.Log($"[StoryFilm] {(quiet >= 2.5f || !level || level.Completed ? "PASS" : "FAIL still on screen: " + was)} {lines} lines, {Time.time - start:0} s, longest beat without a line {longest:0.0} s, {bad} pictures wrong");
            Destroy(gameObject);
        }
    }
}
#endif
