using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Automated fight against every boss in BossCatalog, one after the other in the legacy room: the player is moved
    /// between far / near / off-lane spots so each move gets its range, the boss is broken, enraged and killed.
    /// Per boss it checks: its art loads, every move of its list is used, warned areas go off, the poise break shows
    /// its "weak" clip, enraged-only moves appear below half health, and nothing is left on the floor after it dies.
    /// Screenshots and report.txt go to <repo>/outputs/unity-boss/. Before the bosses, BossAutopilot.Crowd.cs checks how
    /// grunts and elites fight (attack frames, wind-up armor, elite poise, attack slots), BossAutopilot.Dash.cs how the
    /// chargers charge, BossAutopilot.Ranged.cs how the shooters shoot, BossAutopilot.Blink.cs how the blinkers blink,
    /// BossAutopilot.Ambush.cs how the ambushers sneak round and BossAutopilot.ExtraMoves.cs the second-playthrough pounce,
    /// hook and spit (on its own: -bosses crowd).
    public partial class BossAutopilot : MonoBehaviour
    {
        public static bool Requested, Done;
        public static string Report = "";
        /// Optional: only these prefixes (comma separated); empty = all.
        public static string Only = "";
        const float Speed = 4f;
        /// Every fight draws the same dice and runs in the same steps, so that it goes the same way every run (12-22: 王子
        /// missed the hero altogether in one run of seven: each move used once, while the hero changed spots).
        const int FightSeed = 2;
        /// Right before an enemy acts, every time: shakes and sounds throw the same dice by the clock, and must not shift its throws.
        int throws;
        void Throw() => Random.InitState((FightSeed * 1000 + throws++) * 7919);
        void OnDestroy() => Enemy.BeforeTick = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested || FindFirstObjectByType<BossAutopilot>()) return;
            Done = false;
            new GameObject("BossAutopilot").AddComponent<BossAutopilot>();
        }

        readonly StringBuilder log = new StringBuilder();
        string outDir;
        int fails;

        void Check(bool ok, string what)
        {
            if (!ok) fails++;
            log.AppendLine((ok ? "ok   " : "FAIL ") + what);
            Debug.Log("[BossAutopilot] " + (ok ? "ok   " : "FAIL ") + what);
        }

        IEnumerator Start()
        {
            Application.targetFrameRate = 60;
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../outputs/unity-boss"));
            Directory.CreateDirectory(outDir);
            yield return null;
            var d = FindFirstObjectByType<LevelDirector>();
            if (!d || d.CampaignMode) { Check(false, "legacy level not running"); Finish(); yield break; }
            d.AutoWaves = false;
            d.RestartEnabled = false;
            d.ClearEnemies();
            var p = d.Player;
            // solo play brings the other three heroes along as AI companions: this test fights each boss alone
            foreach (var h in d.Heroes.ToArray())
                if (h && h != p) { if (h.Body && h.Body.shadow) Destroy(h.Body.shadow.gameObject); Destroy(h.gameObject); }
            d.Heroes.RemoveAll(h => h != p);
            p.keyboardEnabled = false;
            p.maxHp = 1000000; p.Heal();
            // the room's dust and flickering lamps throw the same dice as the bosses (FightSeed), by the clock: off
            foreach (var dust in FindObjectsByType<AmbientEmitter>(FindObjectsSortMode.None)) dust.enabled = false;
            foreach (var lamp in FindObjectsByType<GlowAnim>(FindObjectsSortMode.None)) lamp.enabled = false;
            float baseScale = Time.timeScale;
#if UNITY_EDITOR
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-attackIndicators") >= 0)
            {
                outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../outputs/attack-indicators"));
                Directory.CreateDirectory(outDir);
                yield return IndicatorChecks(d, p);
                Finish();
                yield break;
            }
            if (Only == "" || System.Array.IndexOf(Only.Split(','), "crowd") >= 0) { yield return CrowdChecks(d, p); yield return StruckColours(d, p); }
#endif
            foreach (var def in BossCatalog.Defs)
            {
                if (Only != "" && System.Array.IndexOf(Only.Split(','), def.prefix) < 0) continue;
                d.ClearEnemies();
                yield return new WaitForSecondsRealtime(0.3f);
                p.Heal();
                p.Teleport(8f, 1.5f, 1f);
                float capture = Time.captureDeltaTime;
                Time.captureDeltaTime = 1f / 60f;
                yield return null;
                throws = 0; Throw(); Enemy.BeforeTick = Throw; DamageSystem.Rng = new System.Random(FightSeed);   // before it is there: its first wait is a throw too
                var boss = d.SpawnBoss(15f, 1.5f, def.prefix);
                boss.maxHp = boss.hp = 1000000; boss.poiseMax = 100000000;   // nothing interrupts the first phase
                boss.NetDone = true;   // 咒之蛹's 天罗地网: PupaCheck
                d.SnapCamera();
                yield return null;
                var view = boss.GetComponent<LayeredCharacterView>();
                string look = def.firstLook ?? def.prefix;   // the look it fights its first phase in
                Check(view.clip && view.clip.id.StartsWith(look + "-"), $"{def.prefix}: spawns with its own art ({(view.clip ? view.clip.id : "none")}), {def.moves.Length} moves");

                // ---- phase 1: every move that is not enraged-only
                var want = new HashSet<string>(); var wantEnraged = new HashSet<string>();
                foreach (var m in def.moves) if (!m.scripted && m.kind != BossMoveKind.Climb && m.id != "grab" && m.id != "drink")   // 白昼 drinks only once it is hurt: BaizhouCheck; 虫之蛹 climbs only close to a wall, and this hero's spots keep it in the middle: BugCheck; 讲解员 grabs only who keeps hitting it up close, with the fangs: ConciergeCheck
                    (m.enragedOnly ? wantEnraged : want).Add(m.name);
                var seen = new HashSet<string>();
                var clips = new HashSet<string>();
                int fired0 = Hazard.Fired, hits0 = p.HitsTaken;
                bool shot = false;
                Time.timeScale = Speed;
                var ape = boss.Kit<Enemy.ApeKnightKit>();
                var afoot = new HashSet<string>(); var last = new HashSet<string>();   // 猿骑士's own moves without the horse, and the one of his last stand
                if (ape != null) foreach (var m in def.moves) if (!m.scripted && m.id is "guard" or "counter" or "leap" or "spin") { want.Remove(m.name); (m.id == "spin" ? last : afoot).Add(m.name); }
                yield return Fight(d, p, boss, want, seen, 70f, () =>
                {
                    if (view.clip) clips.Add(view.clip.id);
                    if (!shot && boss.Telegraphing && boss.LastBossMove != "Bite") { shot = true; Capture(def.prefix + "-1-warning"); }
                });
                if (ape != null)
                {   // nothing hurts him here, so the horse is taken away by hand once its moves are seen
                    for (float w = 0f; w < 20f && boss.State != EnemyState.Chase; w += Time.deltaTime) yield return null;
                    ape.Dismount();
                    yield return Fight(d, p, boss, afoot, seen, 60f, () =>
                    {   // 反击斩 answers a blow from the front on his raised blade
                        if (boss.State == EnemyState.Strike && boss.CurrentMoveName == "架势") boss.TakeHit(new HitInfo { damage = 1, type = HitType.Light, dirX = -(int)boss.Facing, point = boss.Center });
                    });
                    int full = boss.hp; boss.hp = Mathf.RoundToInt(boss.maxHp * .2f);
                    yield return Fight(d, p, boss, last, seen, 60f, null);
                    boss.hp = full; want.UnionWith(afoot); want.UnionWith(last);
                }
                Time.timeScale = baseScale;
                Time.captureDeltaTime = capture; Enemy.BeforeTick = null;
                var missing = new List<string>(want); missing.RemoveAll(seen.Contains);
                Check(missing.Count == 0, $"{def.prefix}: uses {string.Join(" / ", seen)}" + (missing.Count > 0 ? $"  MISSING {string.Join(" / ", missing)}" : ""));
                if (def.firstLook != null)
                {
                    var other = new List<string>(clips); other.RemoveAll(c => c.StartsWith(def.firstLook + "-"));
                    Check(other.Count == 0, $"{def.prefix}: fights the first phase in its first look ({string.Join(" / ", clips)})" +
                                            (other.Count > 0 ? $"  NOT IN IT {string.Join(" / ", other)}" : ""));
                }
                bool hasAreas = false;
                foreach (var m in def.moves) hasAreas |= !m.enragedOnly && (m.kind == BossMoveKind.Barrage || m.kind == BossMoveKind.Lanes || m.kind == BossMoveKind.Beam);
                if (hasAreas) Check(Hazard.Fired > fired0, $"{def.prefix}: warned areas went off ({Hazard.Fired - fired0})");
                if (boss.Kit<Enemy.BossKit>() == null || p.HitsTaken > hits0)   // a kit's moves are struck one by one in BossCheck; here its list may end before one lands
                    Check(p.HitsTaken > hits0, $"{def.prefix}: its moves can hit the player ({p.HitsTaken - hits0} hits in the fight)");

                // ---- 主创 12-21 (Enemy.BossBaseline.cs): no poise breaks; below PressureAt1 a pressure phase (red, takes less),
                // then the big opening shows the weak clip and takes more
                if (def.prefix is not ("prince" or "cursepupa" or "bugpupa") && boss.Kit<Enemy.BossKit>() == null)   // their own phases: PrinceCheck, PupaCheck, BugCheck, BossCheck
                {
                    yield return Until(() => boss.State == EnemyState.Chase, 6f);
                    int breaks0 = boss.PoiseBreaks;
                    boss.TakeHit(new HitInfo { damage = 5000, type = HitType.Light, dirX = 1, point = boss.Center });
                    yield return null;
                    bool unbroken = boss.State != EnemyState.Down && boss.PoiseBreaks == breaks0;
                    float pressureSeconds = Enemy.PressureSeconds;
                    Enemy.PressureSeconds = .6f;
                    boss.hp = Mathf.RoundToInt(boss.maxHp * (Enemy.PressureAt1 - .01f));
                    yield return Until(() => boss.Pressing, 3f);
                    bool pressed = boss.Pressing && boss.Hasted;
                    float pressTaken = boss.Stats.Get(Stat.DamageTaken);
                    yield return Until(() => boss.Open, 6f);
                    yield return null; yield return null;
                    float openTaken = boss.Stats.Get(Stat.DamageTaken);
                    Enemy.PressureSeconds = pressureSeconds;
                    Check(unbroken && pressed && Mathf.Abs(pressTaken - Enemy.PressureTaken) < .01f && boss.Open && boss.State == EnemyState.Down &&
                          view.clip && view.clip.id == look + "-weak" && Mathf.Abs(openTaken - Enemy.OpeningTaken) < .01f && boss.PoiseBreaks == breaks0 + 1,
                          $"{def.prefix}: a heavy blow does not break it ({unbroken}); below {Enemy.PressureAt1:0.##} a pressure phase (pressing {pressed}, takes " +
                          $"×{pressTaken:0.00}), then the opening drops it into its weak pose ({boss.State}, {(view.clip ? view.clip.id : "none")}, takes ×{openTaken:0.00})");
                    Capture(def.prefix + "-2-broken");
                    yield return Until(() => boss.State == EnemyState.Chase, 5f);
                }
                if (def.prefix == "cursepupa" || (Only == def.prefix && def.prefix != "prince"))
                {   // freezes and breakers, once
                    yield return Until(() => boss.State == EnemyState.Chase, 8f);
                    boss.Status.Freeze(1.5f, p);
                    yield return null;
                    float held = 0f;
                    while (boss.Frozen && held < 2f) { held += Time.deltaTime; yield return null; }
                    boss.Status.Freeze(1.5f, p);
                    yield return null;
                    bool again = boss.Frozen;
                    boss.BreakPoise(1f);
                    yield return null;
                    float breakerTaken = boss.Stats.Get(Stat.DamageTaken);
                    Check(held > .2f && held <= Enemy.BossFreezeCap + .1f && !again && boss.State != EnemyState.Down &&
                          Mathf.Abs(breakerTaken - Enemy.BreakerBonus) < .01f,
                          $"{def.prefix}: a freeze holds it {held:0.00} s (at most {Enemy.BossFreezeCap:0.#}), another within {Enemy.BossControlGap:0} s " +
                          $"does not ({!again}); a breaker does not drop it ({boss.State}) but it takes ×{breakerTaken:0.00}");
                    yield return new WaitForSeconds(Enemy.BreakerWindow + .2f);
                }

                // ---- phase 2: enraged
                boss.poiseMax = 100000000;
                boss.hp = boss.maxHp / 2 - 1;
                Check(boss.Enraged, $"{def.prefix}: enraged below half health");
                if (def.firstLook != null) yield return TransformChecks(d, def, boss, view);
                if (wantEnraged.Count > 0)
                {
                    var seen2 = new HashSet<string>();
                    var clips2 = new HashSet<string>();
                    bool shot2 = false;
                    Time.timeScale = Speed;
                    yield return Fight(d, p, boss, wantEnraged, seen2, 60f, () =>
                    {
                        if (view.clip) clips2.Add(view.clip.id);
                        if (!shot2 && boss.Telegraphing && wantEnraged.Contains(boss.CurrentMoveName)) { shot2 = true; Capture(def.prefix + "-3-enraged"); }
                    });
                    Time.timeScale = baseScale;
                    var miss2 = new List<string>(wantEnraged); miss2.RemoveAll(seen2.Contains);
                    Check(miss2.Count == 0, $"{def.prefix}: enraged-only {string.Join(" / ", wantEnraged)}" + (miss2.Count > 0 ? $"  MISSING {string.Join(" / ", miss2)}" : ""));
                    if (def.firstLook != null)
                    {
                        var back = new List<string>(clips2); back.RemoveAll(c => !c.StartsWith(def.firstLook + "-") && c != def.prefix + "-transform");
                        Check(back.Count == 0, $"{def.prefix}: fights on in its own clips ({string.Join(" / ", clips2)})" +
                                               (back.Count > 0 ? $"  FIRST LOOK AGAIN {string.Join(" / ", back)}" : ""));
                    }
                }

                // ---- defeat: nothing stays behind
                for (float w = 0f; w < 12f && boss.Kit<Enemy.BossKit>() is { Untouchable: true }; w += Time.deltaTime) yield return null;   // 讲解员's tour of the room: nothing reaches it
                for (int i = 0; i < 24 && boss.Alive; i++)   // 誓约圣像 takes it only on the side that is awake, and its slabs a blow each
                {
                    boss.TakeHit(new HitInfo { damage = 99999999, type = HitType.Light, dirX = i % 2 == 0 ? 1 : -1, point = boss.Center });
                    if (boss.Alive) yield return new WaitForSeconds(.12f);
                }
                yield return new WaitForSecondsRealtime(0.4f);
                int left = 0; foreach (var h in Hazard.All) if (h) left++;
                Check(!boss.Alive && left == 0, $"{def.prefix}: defeated, {left} warned areas left on the floor");
                yield return new WaitForSecondsRealtime(3f);   // let the death effects go before the next one (see CampaignAutopilot)
                if (def.yields)
                {
                    // a boss that gives up stays on the floor in its own yield pose instead of fading out
                    Check(boss && view.clip && view.clip.id == def.prefix + "-yield",
                          $"{def.prefix}: yields and stays on the floor ({(boss && view.clip ? view.clip.id : "gone")})");
                    Capture(def.prefix + "-4-yield");
                    d.ClearEnemies();
                    yield return new WaitForSecondsRealtime(0.5f);
                }
            }
            Finish();
        }

        /// Moves the player through three spots (far on the boss's lane, right next to it, off its lane) until every wanted
        /// move has been seen or the game-time budget runs out.
        IEnumerator Fight(LevelDirector d, PlayerController p, Enemy boss, HashSet<string> want, HashSet<string> seen, float budget, System.Action eachFrame)
        {
            float t = 0, spotClock = 0; int spot = 0;
            while (t < budget && boss && boss.Living)   // out of the picture (猿骑士 between two runs) is not dead
            {
                float dt = Time.deltaTime;
                t += dt; spotClock -= dt;
                string mv = boss.CurrentMoveName;
                if (mv != "") seen.Add(mv);
                bool all = true; foreach (var w in want) all &= seen.Contains(w);
                if (all && boss.State == EnemyState.Chase) break;
                if (spotClock <= 0 && boss.State == EnemyState.Chase)
                {
                    spotClock = 2.2f; spot = (spot + 1) % 3;
                    float side = boss.X > 14f ? -1f : 1f;
                    float k = boss.visualScale, grow = 1.5f * (k - 1f);   // spots keep their distance from the (scaled) body
                    float x = spot == 0 ? boss.X + side * (6f + grow) : spot == 1 ? boss.X + side * 1.4f * k : boss.X + side * (4f + grow);
                    float depth = spot == 2 ? (boss.Depth > 1.5f ? 0.4f : 2.6f) : boss.Depth;
                    p.Teleport(Mathf.Clamp(x, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX), depth, -side);
                    d.SnapCamera();
                }
                if (p.Hp < p.maxHp / 2) p.Heal();
                eachFrame?.Invoke();
                yield return null;
            }
        }

        /// A boss with a first look (BossDef.firstLook) turns at the enrage line: it plays its transform clip from the first
        /// frame to the last, takes no damage meanwhile (a heavy hit and a status tick), then wears its own clips.
        IEnumerator TransformChecks(LevelDirector d, BossDef def, Enemy boss, LayeredCharacterView view)
        {
            float capture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;   // the same frames every run: the screenshot below stalls a slow runner, and a long frame would step over clip frames
            yield return null; yield return null;
            string clip = def.prefix + "-transform";
            Check(boss.Transforming && view.clip && view.clip.id == clip,
                  $"{def.prefix}: transforms at the enrage line ({boss.State}, {(view.clip ? view.clip.id : "none")})");
            int hp = boss.hp;
            boss.TakeHit(new HitInfo { damage = 500, type = HitType.Heavy, dirX = 1, point = boss.Center });
            DamageSystem.Tick(boss, null, 500, Element.Fire);
            Check(boss.hp == hp && boss.Transforming, $"{def.prefix}: takes no damage while it transforms ({hp - boss.hp} taken)");
            var frames = new HashSet<int>();
            bool shot = false;
            float t0 = Time.time;
            while (boss.Transforming && Time.time - t0 < 6f)
            {
                if (view.clip && view.clip.id == clip) frames.Add(view.frame);
                if (!shot && Time.time - t0 > .9f) { shot = true; Capture(def.prefix + "-2b-transform"); }
                yield return null;
            }
            Time.captureDeltaTime = capture;
            var turn = d.assets.Clip(clip);
            int count = turn ? turn.FrameCount : 0;
            Check(count > 0 && frames.Count == count, $"{def.prefix}: the transform shows all {count} frames ({frames.Count} seen, {Time.time - t0:0.00} s)");
            Check(boss.State == EnemyState.Chase && boss.Look == def.prefix && view.clip &&
                  (view.clip.id == def.prefix + "-enraged-idle" || view.clip.id == def.prefix + "-idle"),
                  $"{def.prefix}: then wears its own clips ({boss.State}, {boss.Look}, {(view.clip ? view.clip.id : "none")})");
            Capture(def.prefix + "-2c-turned");
            if (d.assets.Clip(def.prefix + "-angry-idle"))
            {   // its own look gets angry for a moment when hit (Enemy.Anger)
                boss.TakeHit(new HitInfo { damage = 1, type = HitType.Light, dirX = 1, point = boss.Center });
                yield return null;
                Check(view.clip && view.clip.id.StartsWith(def.prefix + "-angry-"), $"{def.prefix}: a hit makes it angry ({(view.clip ? view.clip.id : "none")})");
                Capture(def.prefix + "-2d-angry");
                yield return new WaitForSeconds(1.3f);
                Check(view.clip && !view.clip.id.Contains("-angry-"), $"{def.prefix}: and it calms down again ({(view.clip ? view.clip.id : "none")})");
            }
        }

        IEnumerator Until(System.Func<bool> cond, float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!cond() && Time.realtimeSinceStartup - t0 < seconds) yield return null;
        }

        void Finish()
        {
            log.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Report = log.ToString();
            File.WriteAllText(Path.Combine(outDir, "report.txt"), Report);
            Debug.Log("[BossAutopilot]\n" + Report);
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
