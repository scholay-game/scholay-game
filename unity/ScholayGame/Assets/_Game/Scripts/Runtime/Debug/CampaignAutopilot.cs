using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    public class CampaignAutopilot : MonoBehaviour
    {
        public static bool Requested, Done;
        public static string Report = "";
        const int MaxRooms = 160;
        const float StoryLimit = 120f;   // the longest scene (the liger's end) reads in well under a minute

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

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            Application.targetFrameRate = 60;
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../outputs/unity-campaign"));
            Directory.CreateDirectory(outDir);
            backup = File.Exists(CampaignState.SavePath) ? File.ReadAllText(CampaignState.SavePath) : null;
            collectionBackup = File.Exists(StoryCollection.SavePath) ? File.ReadAllText(StoryCollection.SavePath) : null;
            CampaignState.Reset();
            StoryCollection.Clear();
            StoryCard.AutoAdvanceSeconds = 1.0f;   // at least a second a page: a scene can end a room soon after a death,
            StoryCard.Log.Clear();                 // and reloading while death effects are pending deadlocks the editor
            Enemy.AiPaused = true;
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
                while (Time.realtimeSinceStartup - t0 < 10f)
                {
                    d = FindFirstObjectByType<LevelDirector>();
                    if (d && d != last && d.Player && d.Story) break;
                    yield return null;
                }
                if (!d || d == last || !d.Story) { Fail($"room {room}: level did not load"); break; }
                last = d;
                Enemy.AiPaused = true;
                d.Player.keyboardEnabled = false;
                var s = CampaignState.Current;
                var n = d.Node;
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
                float tc = Time.realtimeSinceStartup;
                while (d && !d.Cleared && !d.Completed && Time.realtimeSinceStartup - tc < StoryLimit)
                {
                    yield return new WaitForSecondsRealtime(0.3f);
                    if (!d) break;
                    Note(d);
                    if (d.CampaignBoss && d.CampaignBoss.Alive && seen.Add("boss-shot") && (firstVisit || n.kind == NodeKind.Final))
                        Capture(tag + "-boss");
                    foreach (var e in Enemy.All.ToArray())
                    {
                        if (!e.Alive) continue;
                        seen.Add(e.clipPrefix == e.gameObject.name ? e.gameObject.name : e.gameObject.name + "(no art)");
                        e.ApplyDamage(999999, new HitInfo { damage = 999999, type = HitType.Light }, null);
                    }
                }
                bool cleared = d && d.Cleared, completed = d && d.Completed;
                if (!cleared && !completed) { Fail($"{tag}: room never cleared"); break; }
                // the scenes the clear set off (a chapter card, a final's last scenes)
                yield return WatchStory(d);
                completed = !d || d.Completed;
                if (d && d.Story.Shown > before) line += $"  story {d.Story.Shown - before}";
                if (seen.Count > 0) { seen.Remove("boss-shot"); line += "  enemies " + string.Join(",", seen); }
                if (completed && !cleared) line += "  (the story moved on)";
                log.AppendLine(line);
                Debug.Log("[CampaignAutopilot] " + line);

                if (!completed)
                {   // walk out. Wait for the death effects' delayed Destroy calls first: reloading the scene while they
                    // are pending can deadlock the editor (PreloadManager vs. SpriteRenderer cleanup), which real play
                    // never hits because walking to the exit takes seconds.
                    yield return new WaitForSecondsRealtime(3f);
                    d.Player.Teleport(LevelDirector.ExitX, 1.2f, 1f);
                    float tw = Time.realtimeSinceStartup;
                    while (!d.Completed && Time.realtimeSinceStartup - tw < 5f) yield return null;
                    if (!d.Completed) { Fail($"{tag}: exit did not trigger"); break; }
                }
                var after = s.Route();
                if (after.Rooms[after.Current] != predictedNext)
                    Fail($"{tag}: map predicted {predictedNext}, reached {after.Rooms[after.Current]}");
                previous = n.kind;
                previousChapter = n.chapter?.number ?? 0;
                if (s.playthrough > Campaign.Playthroughs) { log.AppendLine("reached loop mode"); break; }
            }
            var end = CampaignState.Current;
            if (end.playthrough <= Campaign.Playthroughs || !end.hiddenCleared) Fail($"campaign not finished (playthrough {end.playthrough}, hidden {end.hiddenCleared})");
            CheckStory();
            Finish();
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
                if (!StoryCollection.Has(a.id)) Fail($"achievement 《{a.title}》 not unlocked");
        }

        void Fail(string msg) { fails++; log.AppendLine("FAIL " + msg); }

        void Finish()
        {
            log.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Report = log.ToString();
            File.WriteAllText(Path.Combine(outDir, "report.txt"), Report);
            Debug.Log("[CampaignAutopilot]\n" + Report);
            if (backup != null) File.WriteAllText(CampaignState.SavePath, backup);
            else if (File.Exists(CampaignState.SavePath)) File.Delete(CampaignState.SavePath);
            if (collectionBackup != null) File.WriteAllText(StoryCollection.SavePath, collectionBackup);
            else if (File.Exists(StoryCollection.SavePath)) File.Delete(StoryCollection.SavePath);
            StoryCollection.Forget();
            StoryCard.AutoAdvanceSeconds = 0;
            Done = true;
        }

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
