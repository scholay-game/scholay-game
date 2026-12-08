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
            if (Only == "" || System.Array.IndexOf(Only.Split(','), "crowd") >= 0) yield return CrowdChecks(d, p);
#endif
            foreach (var def in BossCatalog.Defs)
            {
                if (Only != "" && System.Array.IndexOf(Only.Split(','), def.prefix) < 0) continue;
                d.ClearEnemies();
                yield return new WaitForSecondsRealtime(0.3f);
                p.Heal();
                p.Teleport(8f, 1.5f, 1f);
                var boss = d.SpawnBoss(15f, 1.5f, def.prefix);
                boss.maxHp = boss.hp = 1000000; boss.poiseMax = 100000000;   // nothing interrupts the first phase
                d.SnapCamera();
                yield return null;
                var view = boss.GetComponent<LayeredCharacterView>();
                Check(view.clip && view.clip.id.StartsWith(def.prefix + "-"), $"{def.prefix}: spawns with its own art ({(view.clip ? view.clip.id : "none")}), {def.moves.Length} moves");

                // ---- phase 1: every move that is not enraged-only
                var want = new HashSet<string>(); var wantEnraged = new HashSet<string>();
                foreach (var m in def.moves) (m.enragedOnly ? wantEnraged : want).Add(m.name);
                var seen = new HashSet<string>();
                int fired0 = Hazard.Fired, hits0 = p.HitsTaken;
                bool shot = false;
                Time.timeScale = Speed;
                yield return Fight(d, p, boss, want, seen, 70f, () =>
                {
                    if (!shot && boss.Telegraphing && boss.LastBossMove != "Bite") { shot = true; Capture(def.prefix + "-1-warning"); }
                });
                Time.timeScale = baseScale;
                var missing = new List<string>(want); missing.RemoveAll(seen.Contains);
                Check(missing.Count == 0, $"{def.prefix}: uses {string.Join(" / ", seen)}" + (missing.Count > 0 ? $"  MISSING {string.Join(" / ", missing)}" : ""));
                bool hasAreas = false;
                foreach (var m in def.moves) hasAreas |= !m.enragedOnly && (m.kind == BossMoveKind.Barrage || m.kind == BossMoveKind.Lanes || m.kind == BossMoveKind.Beam);
                if (hasAreas) Check(Hazard.Fired > fired0, $"{def.prefix}: warned areas went off ({Hazard.Fired - fired0})");
                Check(p.HitsTaken > hits0, $"{def.prefix}: its moves can hit the player ({p.HitsTaken - hits0} hits in the fight)");

                // ---- poise break shows the weak clip
                yield return Until(() => boss.State == EnemyState.Chase, 6f);
                boss.poiseMax = 160;
                boss.TakeHit(new HitInfo { damage = 1, type = HitType.Light, dirX = 1, point = boss.Center });           // sets Poise below the new maximum
                boss.TakeHit(new HitInfo { damage = boss.Poise + 500, type = HitType.Light, dirX = 1, point = boss.Center });
                yield return null; yield return null;
                Check(boss.State == EnemyState.Down && view.clip && view.clip.id == def.prefix + "-weak",
                      $"{def.prefix}: poise break drops it into its weak pose ({boss.State}, {(view.clip ? view.clip.id : "none")})");
                Capture(def.prefix + "-2-broken");
                yield return Until(() => boss.State == EnemyState.Chase, 5f);

                // ---- phase 2: enraged
                boss.poiseMax = 100000000;
                boss.hp = boss.maxHp / 2 - 1;
                Check(boss.Enraged, $"{def.prefix}: enraged below half health");
                if (wantEnraged.Count > 0)
                {
                    var seen2 = new HashSet<string>();
                    bool shot2 = false;
                    Time.timeScale = Speed;
                    yield return Fight(d, p, boss, wantEnraged, seen2, 60f, () =>
                    {
                        if (!shot2 && boss.Telegraphing && wantEnraged.Contains(boss.CurrentMoveName)) { shot2 = true; Capture(def.prefix + "-3-enraged"); }
                    });
                    Time.timeScale = baseScale;
                    var miss2 = new List<string>(wantEnraged); miss2.RemoveAll(seen2.Contains);
                    Check(miss2.Count == 0, $"{def.prefix}: enraged-only {string.Join(" / ", wantEnraged)}" + (miss2.Count > 0 ? $"  MISSING {string.Join(" / ", miss2)}" : ""));
                }

                // ---- defeat: nothing stays behind
                boss.TakeHit(new HitInfo { damage = 99999999, type = HitType.Light, dirX = 1, point = boss.Center });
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
            while (t < budget && boss && boss.Alive)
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
