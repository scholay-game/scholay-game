#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// 起手录像 (待定清单 5 第 15、16、22–26 条; do windupfilm k=<dir>, or lan_playtest.py --scenario windup): films this
    /// machine's picture and its own sound into a folder (30 jpgs a second and sound.wav, which set the clock; nothing
    /// reaches the loudspeakers), while Stage, on the solo machine or the LAN host, has one enemy after another wind up.
    /// Every machine also notes what it showed and played (red and white flashes, wind-up sounds, rifts), so that a
    /// guest's can be held against the host's.
    [DefaultExecutionOrder(32000)]
    internal sealed partial class WindupFilm : MonoBehaviour
    {
        const int Fps = 30;
        /// The frames' size: 720p for the checks, 1080p for a film shown to the lead (DevApi filmsize).
        internal static int Width = 1280, Height = 720;

        internal static WindupFilm Current { get; private set; }
        /// "step|red|white|cues…" for each step so far, on this machine.
        internal readonly Dictionary<string, Seen> steps = new();
        internal sealed class Seen { internal int red, white, glow, rift; internal readonly List<GameAudio.Cue> cues = new(); internal float loudest, spark; }

        string dir, step = "start";
        int frames;
        float began;
        Ear ear;
        AudioListener listener;
        RenderTexture target;
        Texture2D small;
        readonly List<Task> writing = new();
        readonly Dictionary<int, int> lit = new();   // per enemy view: 0 none, 1 white, 2 red, 3 a faint red glow
        readonly HashSet<int> riftsSeen = new();
        bool stopped, steady;

        /// A size given here is for this film; without one it keeps the size set before (DevApi filmsize, 720p at first).
        /// Steady: every game frame is a sixtieth of a second and the sound is rendered along with it, so a busy machine
        /// films slowly but leaves no picture out.
        internal static WindupFilm Begin(string dir, int width = 0, int height = 0, bool steady = false)
        {
            if (Current) return null;
            Directory.CreateDirectory(dir);
            var film = new GameObject("wind-up film").AddComponent<WindupFilm>();
            film.dir = dir; film.steady = steady;
            if (width > 0 && height > 0) { Width = width; Height = height; }
            Current = film;
            return film;
        }

        /// The sound this machine's listener hears, kept and then silenced.
        sealed class Ear : MonoBehaviour
        {
            internal readonly List<float> heard = new();
            internal int channels = 2;
            internal bool rendered;   // the film renders the sound itself (steady)
            void OnAudioFilterRead(float[] data, int count)
            {
                if (rendered) return;
                lock (heard) { channels = count; heard.AddRange(data); }
                Array.Clear(data, 0, data.Length);
            }
        }

        void Start()
        {
            // both the screen's picture (FilmScreen) and the camera's come in as light and are encoded on their way in
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            small = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            // a listener of its own: GameAudio's shares its object with the sources, where the tap would hear one of them only
            listener = FindObjectsByType<AudioListener>(FindObjectsSortMode.None).FirstOrDefault(l => l.isActiveAndEnabled);
            if (listener) listener.enabled = false;
            gameObject.AddComponent<AudioListener>();
            ear = gameObject.AddComponent<Ear>();
            if (steady)
            {
                ear.rendered = true; ear.channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
                Time.captureDeltaTime = 1f / 60f; AudioRenderer.Start();
            }
            GameAudio.Played += OnPlayed;
            began = Time.realtimeSinceStartup;
            if (!Application.isBatchMode) StartCoroutine(FilmScreen());
        }

        void OnPlayed(GameAudio.Cue cue, float volume)
        {
            if (cue < GameAudio.Cue.WindupMelee || cue > GameAudio.Cue.WindupBlink) return;
            Now.cues.Add(cue);
            Now.loudest = Mathf.Max(Now.loudest, volume);
        }

        Seen Now => steps.TryGetValue(step, out var s) ? s : steps[step] = new Seen();
        internal int Frames => frames;
        internal string StepName => step;
        internal void Step(string name) { step = name; _ = Now; Debug.Log($"[WindupFilm] step {name} from frame {frames}"); }

        void LateUpdate()
        {
            if (stopped) return;
            foreach (var view in FindObjectsByType<LayeredCharacterView>(FindObjectsSortMode.None))
            {
                bool red = view.flashColor.g < .5f;
                int now = view.flash < (red ? .02f : .05f) ? 0 : red ? (view.flash < .05f ? 3 : 2) : 1;   // an enraged boss glows up to .045; its wind-up starts at .08
                int id = view.GetInstanceID();
                lit.TryGetValue(id, out int was);
                if (now != was) { if (now == 1) Now.white++; else if (now == 2) Now.red++; else if (now == 3 && was == 0) Now.glow++; }
                lit[id] = now;
            }
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (!sr.enabled || !sr.sprite) continue;
                if (sr.sprite.name.Contains("void-rift") && riftsSeen.Add(sr.gameObject.GetInstanceID())) Now.rift++;
                if (sr.sprite.name.Contains("punch-flash")) Now.spark = Mathf.Max(Now.spark, sr.bounds.size.x);
            }
            if (Application.isBatchMode) Take(RenderRoom);
        }

        IEnumerator FilmScreen()
        {
            var end = new WaitForEndOfFrame();
            while (!stopped)
            {
                yield return end;
                Take(() =>
                {
                    // on the graphics card all the way: a full-size read-back took a game at 4K down to 15 frames a second
                    var full = RenderTexture.GetTemporary(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                    ScreenCapture.CaptureScreenshotIntoRenderTexture(full);
                    Graphics.Blit(full, target, new Vector2(1f, -1f), new Vector2(0f, 1f));   // it comes upside down
                    RenderTexture.ReleaseTemporary(full);
                });
            }
        }

        void Take(Action draw)
        {
            if (steady)
            {
                using var part = new Unity.Collections.NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame() * ear.channels, Unity.Collections.Allocator.Temp);
                if (AudioRenderer.Render(part)) ear.heard.AddRange(part);
            }
            double at = Time.realtimeSinceStartup - began;
            if (ear) lock (ear.heard) if (ear.heard.Count > 0) at = ear.heard.Count / (double)ear.channels / AudioSettings.outputSampleRate;
            int due = (int)(at * Fps);
            if (frames >= due) return;
            draw();
            var active = RenderTexture.active;
            RenderTexture.active = target;
            small.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            RenderTexture.active = active;
            byte[] raw = small.GetRawTextureData();
            int from = frames;
            frames = due;
            writing.Add(Task.Run(() =>
            {
                byte[] jpg = ImageConversion.EncodeArrayToJPG(raw, GraphicsFormat.R8G8B8A8_SRGB, (uint)Width, (uint)Height, 0, 90);
                for (int i = from; i < due; i++) File.WriteAllBytes(Path.Combine(dir, $"f{i:00000}.jpg"), jpg);
            }));
        }

        // Without a window: the room's camera into the picture (LanPlaytest.SaveScreen says why each renderer has its
        // own material; here they keep it, the film is all this run is for).
        readonly HashSet<int> owns = new();
        void RenderRoom()
        {
            var cam = Camera.main;
            if (!cam) return;
            foreach (var r in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                if (r.sharedMaterial && owns.Add(r.GetInstanceID())) r.sharedMaterial = new Material(r.sharedMaterial);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
        }

        /// The room is left while it films (a door walked through): what it has is still written.
        void OnDestroy() => End();

        internal void End()
        {
            if (stopped) return;
            stopped = true;
            GameAudio.Played -= OnPlayed;
            if (steady) { Time.captureDeltaTime = 0f; AudioRenderer.Stop(); }
            Task.WaitAll(writing.ToArray());
            int samples = 0;
            if (ear)
                lock (ear.heard)
                {
                    samples = ear.heard.Count;
                    using var w = new BinaryWriter(File.Create(Path.Combine(dir, "sound.wav")));
                    int rate = AudioSettings.outputSampleRate, bytes = samples * 2;
                    w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVEfmt ".ToCharArray()); w.Write(16);
                    w.Write((short)1); w.Write((short)ear.channels); w.Write(rate); w.Write(rate * ear.channels * 2);
                    w.Write((short)(ear.channels * 2)); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(bytes);
                    foreach (float v in ear.heard) w.Write((short)(Mathf.Clamp(v, -1f, 1f) * 32767f));
                }
            if (listener) listener.enabled = true;
            foreach (var (name, s) in steps) Debug.Log($"[WindupFilm] {name}: {Line(s)}");
            Debug.Log($"[WindupFilm] done: {frames} frames, {samples} samples in {dir}");
            target.Release(); Destroy(target); Destroy(small);
            Current = null;
            Destroy(gameObject);
        }

        static string Line(Seen s) => $"red {s.red} white {s.white} glow {s.glow} rift {s.rift} spark {s.spark:0.00} loudest {s.loudest:0.00} sounds {string.Join(",", s.cues)}";

        // ------------------------------------------------------------------ what is filmed (solo, or the LAN host)

        /// The moves in turn: name, enemy, how far off it starts.
        static readonly (string name, string prefix, float far)[] Moves =
        {
            ("melee", "shieldmech", 2.5f), ("elite", "twintether", 3f), ("pounce", "hopper", 4f), ("dash", "rusher", 5f),
            ("hook", "tether", 4f), ("shot", "armturret", 4f), ("spit", "indicator", 4.5f), ("seals", "twinseal", 4f),
            ("blink-predict", "predictor", 5f), ("blink-behind", "doorkeeper", 5f),
        };

        static void SetFloat(Enemy e, string field, float value) =>
            typeof(Enemy).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(e, value);

        static Enemy Spawn(LevelDirector level, string prefix, float far, PlayerController hero) =>
            level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == prefix), hero.X + far, hero.Depth, moves: 2);   // with the second playthrough's pounce, hook and spit

        /// `say` hears each step's name as it begins.
        internal static IEnumerator Stage(LevelDirector level, Action<string> say)
        {
            bool paused = Enemy.AiPaused, god = Dev.God;
            Dev.SetGod(true);
            // nothing a hero wears or keeps may strike the enemy out of its wind-up
            foreach (var hero in level.Heroes)
                if (hero) { hero.Gear?.Clear(); hero.TickGearNow(); hero.ClearFollowers(); }
            if (!LanSession.Active)   // the solo run's AI teammate would shoot the enemy
                foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                    if (other != level.Player) other.gameObject.SetActive(false);
            float centre = Mathf.Clamp(18f, LevelDirector.PlayerMinX + 6f, LevelDirector.PlayerMaxX - 8f);
            void Begin(string name)
            {
                level.ClearEnemies();
                float x = centre;
                foreach (var hero in level.Heroes) if (hero) { hero.Teleport(x, 2f, 1f); x -= 1.2f; }
                say(name);
            }
            IEnumerator One(string name, string prefix, float far)
            {
                Begin(name);
                yield return new WaitForSeconds(.6f);
                Enemy.AiPaused = false;
                var e = Spawn(level, prefix, far, level.Player);
                e.maxHp = e.hp = 100000;
                foreach (string cd in new[] { "blinkCd", "dashCd", "hookCd", "pounceCd", "spitCd", "shotCd" }) SetFloat(e, cd, 0f);
                SetFloat(e, "attackCd", 0f);
                if (prefix is "hopper" or "tether" or "indicator")
                {   // it would rather walk up and swing: its own move, from where it stands
                    Enemy.AiPaused = true;
                    yield return new WaitForSeconds(.4f);
                    Enemy.AiPaused = false;
                    if (prefix == "hopper") e.StartPounce(); else if (prefix == "tether") e.StartHook(); else e.StartSpit();
                }
                for (float t = 0f; t < 9f && e && e.WindupFlashes == 0; t += Time.deltaTime) yield return null;
                Debug.Log($"[WindupFilm] staged {name}: {(e && e.WindupFlashes > 0 ? $"flash {(e.WindupFlashRed ? "red" : "white")} {e.WindupFlashCameAt:0.00} s before the strike, sound {e.WindupCue}" : "NO FLASH")}");
                for (float t = 0f; t < 1.4f; t += Time.deltaTime) yield return null;
                Enemy.AiPaused = true;
            }
            foreach (var (name, prefix, far) in Moves) yield return One(name, prefix, far);

            Begin("boss-bite");
            Enemy.AiPaused = true;
            var boss = level.SpawnBoss(level.Player.X + 2.2f, 2f, "liger");   // its bite, and its pounce for the charge it no longer has
            boss.maxHp = boss.hp = 100000;
            yield return new WaitForSeconds(1.6f);
            boss.BeginBossMove(boss.bossDef.moves.First(m => m.id == "bite"));
            yield return new WaitForSeconds(2.2f);
            boss.Teleport(level.Player.X + 5f, 2f);
            say("boss-charge");
            yield return new WaitForSeconds(.5f);
            boss.BeginBossMove(boss.bossDef.moves.First(m => m.id == "pounce"));
            yield return new WaitForSeconds(3f);
            boss.Teleport(level.Player.X + 2.6f, 2f);
            yield return new WaitForSeconds(.5f);
            say("boss-enraged");
            boss.hp = boss.maxHp / 4;
            yield return new WaitForSeconds(4f);

            level.ClearEnemies();
            say("end");
            yield return new WaitForSeconds(.5f);
            Enemy.AiPaused = paused; Dev.SetGod(god);
        }

        internal static bool Solo(LevelDirector level, string dir)
        {
            if (!level || !level.Player || string.IsNullOrEmpty(dir)) return false;
            var film = Begin(dir);
            if (!film) return false;
            film.StartCoroutine(film.SoloRun(level));
            return true;
        }

        IEnumerator SoloRun(LevelDirector level)
        {
            yield return Stage(level, Step);
            End();
        }

        /// What a machine showed and played, for the other side to compare (cues in order, flashes by colour, rifts, how big the sparks of a blow were).
        internal string Report() => string.Join(";", steps.Where(s => s.Key != "start" && s.Key != "settle" && s.Key != "end").Select(s =>
            $"{s.Key}={(s.Value.red > 0 ? "red " : "")}{(s.Value.white > 0 ? "white " : "")}{(s.Value.glow > 0 ? "glow " : "")}{(s.Value.rift > 0 ? "rift " : "")}" +
            (s.Value.spark > 1.2f ? "boss-sparks " : s.Value.spark > 0f ? "sparks " : "") +
            string.Join(",", s.Value.cues.Distinct())));
        internal float Loudest(string name) => steps.TryGetValue(name, out var s) ? s.loudest : 0f;
    }
}
#endif
