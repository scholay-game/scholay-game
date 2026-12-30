#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario shadows` (two players, or four for everything at once; --shots <dir>): the host runs ShadowTour, both machines film (seat0, seat1), and at the
    // end of each step the guest has laid every shadow the host laid for a while, and none the host did not.
    public sealed partial class LanPlaytest
    {
        const float ShadowMoment = .4f;
        readonly Dictionary<string, float> shadowHeld = new();
        readonly List<string> shadowNow = new();
        WindupFilm shadowFilm;
        bool shadowsBegun, shadowsOver;
        int shadowsHeard;

        void HandleShadows(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind != "qa/shadows-seen") return;
                CompareShadows(payload);
                if (++shadowsHeard == count - 1 && !finishing) LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/shadows-keys") { int cut = payload.IndexOf('|'); if (payload.Substring(0, cut) == LanSession.LocalSeat.ToString()) ShadowTour.Pressed(payload.Substring(cut + 1)); }
            if (kind != "qa/shadows-step") return;
            shadowFilm ??= WindupFilm.Begin(System.IO.Path.Combine(shots, "seat" + ordinal), ordinal < 2 ? 1920 : 640, ordinal < 2 ? 1080 : 360);
            Debug.Log($"[LanTest] shadows: {shadowFilm.Frames} {payload}");
            if (payload != "end") return;
            shadowFilm.End(); shadowsOver = true; sentProof = true;
            LanSession.SendHost("qa/shadows-seen", ShadowList());
        }

        string ShadowList() => string.Join(";", shadowHeld.OrderBy(s => s.Key, System.StringComparer.Ordinal).Select(s => s.Key + "=" + Seconds(s.Value)));

        void WatchShadows()
        {
            LanWorld.TestShades(shadowNow);
            foreach (string thing in shadowNow.Select(name => VisualName(name)).Distinct())
            {
                shadowHeld.TryGetValue(thing, out float held);
                shadowHeld[thing] = held + Time.unscaledDeltaTime;
            }
        }

        void CompareShadows(string guest)
        {
            var there = guest.Split(';').Where(s => s != "").ToDictionary(s => s.Substring(0, s.LastIndexOf('=')),
                s => float.Parse(s.Substring(s.LastIndexOf('=') + 1), System.Globalization.CultureInfo.InvariantCulture));
            var wrong = new List<string>();
            foreach (string thing in shadowHeld.Keys.Union(there.Keys).OrderBy(s => s, System.StringComparer.Ordinal))
            {
                shadowHeld.TryGetValue(thing, out float host); there.TryGetValue(thing, out float seen);
                bool same = !(host >= ShadowMoment && seen <= 0f || seen >= ShadowMoment && host <= 0f);
                if (!same) wrong.Add(thing);
                Debug.Log($"[LanTest] shadows: {(same ? "as on the host" : "NOT AS ON THE HOST")}: {thing}, host {Seconds(host)} s, guest {Seconds(seen)} s");
            }
            if (wrong.Count > 0) Fail("shadows not as on the host: " + string.Join(", ", wrong));
        }

        void ShadowsTick(float now)
        {
            if (shadowsBegun || shadowFilm != null && !shadowsOver) WatchShadows();
            if (ordinal != 0) return;
            var level = FindAnyObjectByType<LevelDirector>();
            if (!level || now - roomAt < 2.5f) return;
            if (!shadowsBegun)
            {
                if (!LanProgress.Campaign.UsesMaze)
                {   // camp: everyone walks out to the right
                    if (!level.Cleared || !LanProgress.CanAdvance) return;
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } actor) LevelDirector.StandAtExit(actor);
                    return;
                }
                if (!level.Cleared) { DevMode.KillAll(); return; }
                shadowsBegun = true;
                deadline = now + 260f;
                bool cars = LanWorld.ForSeat(0).CharIndex == 0;
                ShadowTour.Start(level, System.IO.Path.Combine(shots, "seat0"), count == 4 ? new[] { 4 } : cars ? new[] { 0, 1 } : new[] { 2, 3 });
                return;
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        // `--scenario shadowbench` (four players, --shots <dir>): the host stages the fullest fight (ShadowBench.Stage) and seat 1,
        // the one with a window, measures the three kinds of shadow on its guest's screen into <dir>/guest.txt.
        bool benchStaged, benchTold, benchSent;
        string BenchFile => System.IO.Path.Combine(shots, "guest.txt");

        void HandleShadowBench(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/shadowbench-done") LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                return;
            }
            if (sender != 0 || kind != "qa/shadowbench-go") return;
            sentProof = true; deadline = Time.realtimeSinceStartup + 400f;
            if (ordinal == 1 && !ShadowBench.Start(FindAnyObjectByType<LevelDirector>(), BenchFile, 2)) Fail("shadowbench: not begun");
        }

        void ShadowBenchTick(float now)
        {
            LanWorld.TestInput(Vector2.zero);
            if (ordinal == 1 && !benchSent && System.IO.File.Exists(BenchFile) && System.IO.File.ReadAllText(BenchFile).Contains("DONE")) { benchSent = true; LanSession.SendHost("qa/shadowbench-done", ""); }
            if (ordinal != 0) return;
            var level = FindAnyObjectByType<LevelDirector>();
            if (!level || now - roomAt < 2.5f) return;
            if (!benchStaged)
            {
                if (!LanProgress.Campaign.UsesMaze)
                {
                    if (!level.Cleared || !LanProgress.CanAdvance) return;
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } actor) LevelDirector.StandAtExit(actor);
                    return;
                }
                if (!level.Cleared) { DevMode.KillAll(); return; }
                benchStaged = true; nextAdvance = now + 8f; deadline = now + 420f;
                DeveloperSkillAccess.DevCast = true;
                if (!ShadowBench.Stage(level, true)) Fail("shadowbench: not staged");
                return;
            }
            if (!benchTold && now > nextAdvance) { benchTold = true; LanSession.Broadcast("qa/shadowbench-go", ""); }
            if (finishAcks.Count == count - 1) Pass();
        }
    }
}
#endif
