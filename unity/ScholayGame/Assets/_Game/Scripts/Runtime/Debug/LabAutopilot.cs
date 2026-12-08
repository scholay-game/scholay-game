using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Quick shooting check in the real game: Level01 without the campaign (room c1a, the chapter 1 shield mechs),
    /// schoolbag Rhino batting at two still grunts (打铁花: every swing knocks a fan of sparks off a ball), one on her
    /// depth line and one further back. It checks the swing's sparks hit, deal damage without freezing the clock and
    /// push the target back; that every swing hits the aligned grunt and never the one behind; that walking onto the
    /// back line hits only that one; and that a swing to the left hits neither. Screenshots and report.txt go to
    /// <repo>/outputs/unity-lab/. Only runs when Requested.
    public class LabAutopilot : MonoBehaviour
    {
        public static bool Requested;
        public static bool Done;
        public static string Report = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested || FindFirstObjectByType<LabAutopilot>()) return;
            Done = false;
            new GameObject("LabAutopilot").AddComponent<LabAutopilot>();
        }

        string outDir;
        readonly StringBuilder log = new StringBuilder();
        readonly HashSet<int> ownMaterial = new HashSet<int>();
        int failures;
        LevelDirector d;
        PlayerController p;
        Enemy front, back;
        /// Sparks that landed on each grunt. Unlike hitsTaken this leaves out burn ticks (they have no attacker).
        int frontSparks, backSparks;

        void CountSpark(HitEvent e)
        {
            if (e.damage <= 0 || !ReferenceEquals(e.attacker, p)) return;
            if (ReferenceEquals(e.target, front)) frontSparks++;
            else if (ReferenceEquals(e.target, back)) backSparks++;
        }

        void OnDestroy() => CombatEvents.Hit -= CountSpark;

        IEnumerator Start()
        {
            Application.targetFrameRate = 60;
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../outputs/unity-lab"));
            Directory.CreateDirectory(outDir);
            foreach (var old in Directory.GetFiles(outDir, "*.png")) File.Delete(old);
            yield return new WaitForSecondsRealtime(0.5f);
            d = FindFirstObjectByType<LevelDirector>();
            if (!d || !d.Player || d.CampaignMode) { Finish("FAIL: Level01 without the campaign is not running"); yield break; }
            d.AutoWaves = false; d.RestartEnabled = false;
            d.ClearEnemies();
            p = d.Player;
            foreach (var h in d.Heroes.ToArray())
                if (h && h != p) { if (h.Body && h.Body.shadow) Destroy(h.Body.shadow.gameObject); Destroy(h.gameObject); }
            d.Heroes.RemoveAll(h => h != p);
            Enemy.AiPaused = true;
            p.keyboardEnabled = false;
            // the editor keeps the last hero played (tools/unity check supply ends on 热烈): start from Rhino
            float wait = Time.time + 8f;
            while (p.CharIndex != 0 && Time.time < wait) { if (p.SwitchTo(0)) break; yield return new WaitForSeconds(.25f); }
            while ((p.Def.id != "rhino" || p.State != PlayerState.Free) && Time.time < wait) yield return null;
            p.maxHp = 1000000; p.Heal();
            Check(p.Def.id == "rhino" && p.Def.ThrowsBall, $"schoolbag Rhino in room {d.CurrentRoom} ({p.Def.id})");

            p.Teleport(-2f, 1f, 1f);
            front = d.SpawnEnemy(p.X + 4f, p.Depth, 9000);
            back = d.SpawnEnemy(front.X, p.Depth + 1.4f, 9000);
            CombatEvents.Hit += CountSpark;
            d.SnapCamera();
            yield return Wait(0.6f);
            Capture("00_ready");

            // one swing: its sparks land, deal damage, the clock keeps running and the grunt is pushed back
            int hp0 = front.hp;
            float restingX = front.X;
            int shots = p.ShotsFired;
            p.autoFirePress = true;
            yield return Until(() => p.ShotsFired > shots, 1f);
            Check(p.ShotsFired > shots, "first throw released");
            Capture("01_throw");
            // A swing is a fan of sparks and every spark is a hit of its own. How many arrive in the frame of the first
            // contact depends on how long that frame is (one or two at 60 fps, most of the fan after a slow screenshot),
            // so count the swing's own sparks, from one up to the whole fan.
            yield return Until(() => frontSparks > 0, 1.5f);
            int atContact = frontSparks;
            Check(atContact >= 1 && atContact <= RhinoBatSpark.Sparks,
                $"sparks hit the grunt on the same depth line ({atContact} of {RhinoBatSpark.Sparks} at first contact)");
            Check(front.hp < hp0 && Time.timeScale > 0.5f, $"hit dealt damage ({hp0 - front.hp}) while the combat clock kept running");
            Capture("02_hit");
            yield return Wait(0.2f);
            Check(front.X > restingX, $"grunt pushed back in the throw direction ({front.X - restingX:0.00})");
            Capture("03_after_hit");
            // the whole fan is down: no spark landed twice, none strayed onto the other line
            yield return Until(() => RhinoBatSpark.Alive == 0, 2.5f);
            Check(RhinoBatSpark.Alive == 0 && frontSparks <= RhinoBatSpark.Sparks && backSparks == 0,
                $"one swing lands each spark at most once ({frontSparks} of {RhinoBatSpark.Sparks} on the aligned grunt, {backSparks} on the other line)");

            // a string of throws: every one hits the aligned grunt, none the one behind
            yield return Until(() => p.State == PlayerState.Free, 1.5f);
            int hitsBefore = front.hitsTaken, shotsBefore = p.ShotsFired;
            yield return TapUntil(() => p.ShotsFired >= shotsBefore + 5, 4f);
            yield return Wait(0.8f);
            int thrown = p.ShotsFired - shotsBefore, landed = front.hitsTaken - hitsBefore;
            Check(thrown >= 5 && landed >= thrown, $"every throw hit ({landed} hits incl. burn ticks for {thrown} throws), grunt HP {front.hp}/{front.maxHp}");
            Check(back.hitsTaken == 0, "grunt on another depth line was never hit");
            Capture("04_string");

            // walk up to the back line and throw: only the back grunt is hit
            yield return Until(() => p.State == PlayerState.Free, 1.5f);
            p.autoMove = new Vector2(0, 1);
            float t = 0;
            while (p.Depth < back.Depth - 0.05f && t < 3f) { t += Time.unscaledDeltaTime; yield return null; }
            p.autoMove = Vector2.zero;
            yield return Wait(0.2f);
            Check(Mathf.Abs(p.Depth - back.Depth) < 0.3f, $"walked to depth {p.Depth:0.00} (back grunt at {back.Depth:0.00})");
            yield return Calm(front, back);
            int backBefore = back.hitsTaken, frontBefore = front.hitsTaken;
            shots = p.ShotsFired;
            p.autoFirePress = true;
            yield return Until(() => back.hitsTaken > backBefore, 1.5f);
            yield return Wait(0.3f);
            Check(back.hitsTaken > backBefore && front.hitsTaken == frontBefore,
                $"throw on the back line hits only the back grunt (back +{back.hitsTaken - backBefore}, front +{front.hitsTaken - frontBefore}, throws {p.ShotsFired - shots})");
            Capture("05_back_line");

            // turn around and throw away from both grunts
            yield return Until(() => p.State == PlayerState.Free, 1.5f);
            p.autoMove = new Vector2(-1, 0);
            yield return Wait(0.35f);
            p.autoMove = Vector2.zero;
            yield return Wait(0.1f);
            Check(p.Facing < 0, "faces left after moving left");
            yield return Calm(front, back);
            int both = front.hitsTaken + back.hitsTaken;
            shots = p.ShotsFired;
            p.autoFirePress = true;
            yield return Until(() => p.ShotsFired > shots, 1f);
            Capture("06_face_left_throw");
            yield return Wait(0.8f);
            Check(p.ShotsFired > shots && front.hitsTaken + back.hitsTaken == both,
                $"throw to the left hits neither grunt on the right (throws {p.ShotsFired - shots}, hits +{front.hitsTaken + back.hitsTaken - both})");

            Enemy.AiPaused = false;
            Finish(failures == 0 ? "OK" : "FAILED CHECKS");
        }

        IEnumerator TapUntil(Func<bool> cond, float timeout)
        {
            float end = Time.unscaledTime + timeout, nextTap = Time.time;
            while (!cond() && Time.unscaledTime < end)
            {
                if (Time.time >= nextTap) { p.autoFirePress = true; nextTap = Time.time + .12f; }
                yield return null;
            }
            p.CancelRangedInput();
        }

        /// Rhino's default fire rounds burn, and every burn tick counts in hitsTaken: put the fire out before
        /// counting hits that must not happen.
        static IEnumerator Calm(params Enemy[] enemies)
        {
            foreach (var e in enemies) if (e && e.Status) e.Status.ClearAll();
            yield return null;
        }

        static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

        static IEnumerator Until(Func<bool> cond, float timeout)
        {
            float end = Time.unscaledTime + timeout;
            while (!cond() && Time.unscaledTime < end) yield return null;
        }

        void Check(bool ok, string what)
        {
            if (!ok) failures++;
            log.AppendLine((ok ? "PASS " : "FAIL ") + what);
        }

        void Finish(string status)
        {
            log.AppendLine("STATUS " + status);
            Report = log.ToString();
            File.WriteAllText(Path.Combine(outDir, "report.txt"), Report);
            Debug.Log("[Autopilot]\n" + Report);
            Done = true;
        }

        void Capture(string name)
        {
            // batch-mode captures mix up textures when sprites share a material: give each renderer its own
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                if (ownMaterial.Add(sr.GetInstanceID()) && sr.sharedMaterial) sr.material = new Material(sr.sharedMaterial);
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
