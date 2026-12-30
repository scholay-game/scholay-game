#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Profiling;
using UnityEngine;

namespace ScholayGame
{
    /// What the three kinds of floor shadow cost (do shadowbench k=<file>&v=<rounds>, in the solo maze): a plain fight with
    /// 12 enemies, then the fullest there is (12 enemies, four heroes with three followers each, 雅美 as her giraffe, 牛犀犀 in
    /// his truck). The kinds take turns of 2 s, so what the fight happens to do falls on all three alike; 20 s each a round.
    /// On a guest's machine in co-op: the fullest alone. do graphicsbench: the same for 画质 高, 中 and 低 (GraphicsSettings).
    internal sealed class ShadowBench : MonoBehaviour
    {
        const float Slice = 2f, Settle = .3f, Seconds = 20f;
        static readonly string[] Shadows = { "0 now", "1 ellipse", "2 silhouette" }, Levels = { "high", "medium", "low" };
        bool levels;
        string[] Names => levels ? Levels : Shadows;
        void Turn(int kind)
        {
            if (levels) GraphicsSettings.SetPreset((GraphicsSettings.Quality)(2 - kind)); else FloorShadow.Kind = kind;
        }
        static ShadowBench running;
        LevelDirector level;
        bool full, guest;   // guest: only measured here, the host has staged the fullest (lan_playtest.py --scenario shadowbench)
        float next;
        internal static bool Staged => running && running.full;

        sealed class Tally
        {
            internal readonly List<float> ms = new(60000), gpu = new(60000), middles = new(), gpuMiddles = new();   // each frame's; each slice's median
            internal double passes, bytes, script, render, layers;
        }

        internal static bool Start(LevelDirector level, string file, int rounds, bool levels = false)
        {
            if (running || !level || string.IsNullOrEmpty(file)) return false;
            if (!(LanSession.InGame && !LanSession.IsHost) && (!level.Player || !level.CampaignMode || level.Node.chapter == null)) return false;   // a guest has none of these
            running = new GameObject("shadow bench").AddComponent<ShadowBench>();
            running.level = level; running.levels = levels;
            running.guest = LanSession.InGame && !LanSession.IsHost;
            running.StartCoroutine(running.Run(file, Mathf.Max(1, rounds)));
            return true;
        }

        /// The scenes alone, for looking at them and filming (do shadowstage).
        internal static bool Stage(LevelDirector level, bool full)
        {
            if (running) { Destroy(running.gameObject); running = null; }
            if (!level || !level.Player || !level.CampaignMode || level.Node.chapter == null) return false;
            running = new GameObject("shadow stage").AddComponent<ShadowBench>();
            running.level = level;
            running.Set(full);
            return true;
        }

        void Set(bool everybody)
        {
            Dev.SetGod(true);
            level.Player.Teleport((level.Player.minX + level.Player.maxX) * .5f, 2.6f, 1f);   // room on both sides of them
            if (everybody)
            {
                var p = level.Player;
                for (int i = 0, n = 0; i < CharacterDef.Roster.Count; i++)
                {
                    if (i == p.CharIndex) continue;
                    var mate = level.Heroes.Find(h => h && h.CharIndex == i);
                    if (!mate) mate = level.AddSoloCompanion(i);
                    n++;
                    if (mate) mate.Teleport(p.X - 1.6f * n, p.Depth + (n % 2 == 1 ? 1.1f : -.9f), 1f);
                }
            }
            level.DevCrowd(12, false);
            int k = 0;
            foreach (var e in Enemy.All)
            {   // all of them in the picture, round the hero
                e.maxHp = e.hp = 100000000;
                e.Body.x = level.Player.X + (k % 2 == 0 ? 1f : -1f) * (2.2f + .9f * (k / 2));
                e.Body.depth = .5f + 5f * ((k * 5) % 12) / 11f;
                k++;
            }
            full = everybody;
        }

        static void Learn(PlayerController hero, string guide)
        {
            if (hero.RunGrowth is { levels: not null } growth && PracticeSkillBook.TryFind(hero.Def.id, guide, out int route, out _))
                for (int stage = 0; stage < 4; stage++) growth.levels[RunSkillGrowth.Node(route, stage)] = 1;
        }

        static void Use(PlayerController hero, string guide)
        {
            Learn(hero, guide);
            var skill = hero.Kit.PracticeSkill(guide);
            if (skill == null) return;
            skill.ReadyAt = 0f;
            hero.UseSkillForTest(skill);
        }

        void Update()
        {
            if (guest || Time.time < next || !level || !level.Player) return;
            next = Time.time + .5f;
            for (int n = Enemy.All.Count(e => e && e.Alive); n < 12; n++)   // whatever dies all the same is replaced
            {
                var mobs = level.Node.chapter.mobs;
                var e = level.SpawnCampaignEnemy(mobs[n % mobs.Length], level.Player.X + (n % 2 == 0 ? 3f : -3f), .5f + n * .4f);
                e.maxHp = e.hp = 100000000;
            }
            if (!full) return;
            var foe = Enemy.All.FirstOrDefault(e => e && e.Alive);
            foreach (var hero in level.Heroes.ToArray())
            {
                if (!hero || !hero.IsAlive) continue;
                if (hero.Def.id == "rhino" && !RhinoMachines.OnVehicle(hero))
                {
                    if (RhinoMachines.CabOf(hero) is { } cab) { hero.Teleport(cab.x, cab.y, hero.Facing); RhinoMachines.TryInteract(hero); }
                    else { Learn(hero, "rhino.fumbo.ride.b"); RhinoMachines.Cast(hero, "rhino.fumbo.ride.b"); }
                }
                if (hero.Kit is YamiKit yami)
                {
                    if (!yami.Concealed) Use(hero, PracticeSkillBook.GuideId("giraffe", 0, 3));
                    else yami.Practice.ExpireForm(30f);
                }
                Learn(hero, PracticeSkillBook.GuideId(hero.Def.id, PlayerController.SummonSlot, 0));
                if (foe) for (int i = hero.Kit.Followers; i < 3; i++) if (!hero.Kit.AddFollower(foe)) break;   // without the fuse of the passive: they stay
            }
        }

        static float Middle(List<float> of, int from)
        {
            if (of.Count <= from) return 0f;
            var part = of.GetRange(from, of.Count - from);
            part.Sort();
            return part[part.Count / 2];
        }
        /// The middle one of the differences, turn by turn: what else the machine does moves both of a turn alike.
        static float Apart(List<float> a, List<float> b) => Middle(a.Zip(b, (x, y) => x - y).ToList(), 0);

        IEnumerator Run(string file, int rounds)
        {
            int rate = Application.targetFrameRate, sync = QualitySettings.vSyncCount, was = FloorShadow.Kind;
            Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            Debug.developerConsoleEnabled = false;
            var urp = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            float drawn = urp.renderScale;
            urp.renderScale = 1080f / Screen.height;   // a window this large does not fit every screen: as many pixels as 1080p all the same
            var timing = new FrameTiming[1];
            var said = new StringBuilder($"window {Screen.width}x{Screen.height}, drawn at 1080p (x{urp.renderScale:0.00}), vsync off, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, chapter {(guest ? "1, on a guest" : level.Node.chapter.name)}\n");
            foreach (bool everybody in guest ? new[] { true } : new[] { false, true })
            {
                if (!guest) Set(everybody);
                yield return new WaitForSecondsRealtime(8f);
                for (int round = 1; round <= rounds; round++)
                {
                    var tally = new[] { new Tally(), new Tally(), new Tally() };
                    using var passes = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
                    using var bytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                    using var render = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Render Thread Frame Time");
                    using var script = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "Floor shadows", 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame);
                    int bodies = 0, looks = 0;
                    for (int slice = 0; slice < Seconds / Slice * 3; slice++)
                    {
                        int turn = slice / 3, kind = (slice + turn) % 3;   // 0 1 2, 1 2 0, 2 0 1
                        Turn(kind);
                        float t = 0f;
                        while (t < Settle) { yield return null; t += Time.unscaledDeltaTime; }
                        var into = tally[kind];
                        int from = into.ms.Count, fromGpu = into.gpu.Count;
                        var shapes = FindObjectsByType<Silhouette>(FindObjectsSortMode.None);
                        for (t = 0f; t < Slice;)
                        {
                            yield return null;
                            float dt = Time.unscaledDeltaTime;
                            t += dt;
                            into.ms.Add(dt * 1000f);
                            FrameTimingManager.CaptureFrameTimings();
                            if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0) into.gpu.Add((float)timing[0].gpuFrameTime);
                            into.passes += passes.LastValue; into.bytes += bytes.LastValue;
                            into.render += render.LastValue * 1e-6; into.script += script.LastValue * 1e-6;
                        }
                        into.middles.Add(Middle(into.ms, from)); into.gpuMiddles.Add(Middle(into.gpu, fromGpu));
                        if (kind == (levels ? 0 : 2)) { foreach (var s in shapes) if (s && s.Drawn > 0) { bodies++; into.layers += s.Drawn; } looks++; }
                    }
                    said.Append($"\n{(everybody ? "FULL" : "PLAIN")} round {round}: {Enemy.All.Count(e => e && e.Alive)} enemies, {level.Heroes.Count(h => h && h.IsAlive)} heroes, {bodies / (float)Mathf.Max(1, looks):0.0} silhouettes in view, {level.Heroes.Sum(h => h && h.Kit != null ? h.Kit.Followers : 0)} followers, form {level.Heroes.Any(h => h && h.Kit is YamiKit { Concealed: true })}, driving {level.Heroes.Any(h => h && RhinoMachines.OnVehicle(h))}\n");
                    said.Append("kind | frames | ms median | ms mean | slowest 1% ms | against 0, same turn: median ms | GPU ms median | GPU against 0 | render thread ms | shadow scripts ms | set pass | extra sprites | GC bytes\n");
                    for (int kind = 0; kind < 3; kind++)
                    {
                        var x = tally[kind];
                        int n = Mathf.Max(1, x.ms.Count), worst = Mathf.Max(1, n / 100);
                        float mean = x.ms.Sum() / n, more = Apart(x.middles, tally[0].middles), moreGpu = Apart(x.gpuMiddles, tally[0].gpuMiddles);
                        float middle = Middle(x.ms, 0), gpu = Middle(x.gpu, 0);
                        float slow = x.ms.OrderByDescending(v => v).Take(worst).Sum() / worst;
                        said.Append($"{Names[kind]} | {n} | {middle:0.000} | {mean:0.000} | {slow:0.00} | {more:+0.000;-0.000} | {gpu:0.000} | {moreGpu:+0.000;-0.000} | {x.render / n:0.000} | {x.script / n:0.0000} | {x.passes / n:0.0} | {x.layers / Mathf.Max(1, looks):0.0} | {x.bytes / n:0}\n");
                    }
                    System.IO.File.WriteAllText(file, said.ToString());
                }
            }
            if (levels) GraphicsSettings.SetPreset(GraphicsSettings.Quality.High);
            FloorShadow.Kind = was; urp.renderScale = drawn;
            Application.targetFrameRate = rate; QualitySettings.vSyncCount = sync;
            System.IO.File.WriteAllText(file, said + "\nDONE\n");
            Debug.Log("[ShadowBench] " + said);
            Destroy(gameObject);
        }
    }
}
#endif
