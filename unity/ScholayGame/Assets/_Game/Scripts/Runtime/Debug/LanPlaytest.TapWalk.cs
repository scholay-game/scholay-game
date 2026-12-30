#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario tap-walk` (after the 12-17 playtest: a guest's own hero shook on short presses). Two players; run it
    // with --latency/--jitter/--loss to feel like Wi-Fi. With the enemies gone the guest taps right six times (0.1 s down,
    // 0.4 s up), then left six times, then holds right and left; meanwhile the host walks right and left. Every frame the
    // guest writes down where it draws its own hero and the host's. It measures:
    //   backtrack — how far its own hero was drawn moving against the tap's direction (the shake: forward, back, forward);
    //   response  — from pressing to the hero being drawn 0.02 further on;
    //   settle    — at the end of each tap, how far the drawn hero is from where the host has it;
    //   stalls    — frames in the middle of the host's walk where the host's hero is drawn standing still;
    //   blocked   — walks in which the host's hero itself got nowhere (something in the room stood in its way). That says
    //               nothing about the network, so it fails under its own name.
    // It runs in the camp, which has walkable ground of its own since 12-20 (WalkMap): both heroes start on the clear strip
    // in front of the middle (x 19 to 31 at depths 4 and 5), as far from its ends as they walk.
    public sealed partial class LanPlaytest
    {
        const float TapPeriod = .5f, TapDown = .1f, TapBlock = 6 * TapPeriod, HoldStart = 2 * TapBlock, HoldSeconds = 1.2f,
            TapWalkEnd = HoldStart + 2 * HoldSeconds + 1.2f;
        // the host walks right, left, right, left in these windows (seconds after go)
        static readonly (float from, float to, float dir)[] HostWalks = { (1f, 2.5f, 1f), (2.5f, 4f, -1f), (6f, 7.5f, 1f), (7.5f, 9f, -1f) };
        const float TapLeadIn = .8f;
        float tapGoAt = -1f;
        readonly List<(float t, float own, float host, float told, float hostTold, float dir)> tapSamples = new();
        readonly System.Text.StringBuilder tapTrace = new("t,dir,own,told,host,hostTold,frameDt,ack,tick,predict,unseen,sent\n");

        void HandleTapWalk(int sender, string kind, string payload)
        {
            if (LanSession.IsHost) { if (kind == "qa/tapwalk") Debug.Log($"[LanTest] seat {sender} {payload}"); return; }
            if (sender == 0 && kind == "qa/tapwalk-go") tapGoAt = Time.realtimeSinceStartup + TapLeadIn;   // as the host counts
        }

        /// The direction the guest presses at `t` seconds after go (0: none).
        static float TapInput(float t)
        {
            if (t < 0f) return 0f;
            if (t < 2 * TapBlock) return (t % TapPeriod) < TapDown ? (t < TapBlock ? 1f : -1f) : 0f;
            if (t < HoldStart + HoldSeconds) return 1f;
            if (t < HoldStart + 2 * HoldSeconds) return -1f;
            return 0f;
        }

        static float HostInput(float t)
        {
            foreach (var w in HostWalks) if (t >= w.from && t < w.to) return w.dir;
            return 0f;
        }

        void TapWalkTick(float now)
        {
            if (ordinal == 0) { TapWalkHost(now); return; }
            if (sentProof || tapGoAt < 0f) return;
            float t = now - tapGoAt;
            LanWorld.TestInput(new Vector2(TapInput(t), 0f));
            if (t < TapWalkEnd) return;
            LanWorld.TestInput(Vector2.zero);
            string result = TapWalkResult(out bool good);
            System.IO.File.WriteAllText(System.IO.Path.Combine(LanProgress.DataPath, "tap-walk.csv"), tapTrace.ToString());
            Debug.Log("[LanTest] tap-walk " + result);
            LanSession.SendHost("qa/tapwalk", result);
            if (!good) { Fail("the guest's walking does not feel right: " + result); return; }
            sentProof = true;
            LanSession.SendHost("qa/proof", "");
        }

        /// Guests, every frame after the replicas are drawn.
        void SampleTapWalk()
        {
            if (scenario != "tap-walk" || LanSession.IsHost || tapGoAt < 0f || sentProof) return;
            float t = Time.realtimeSinceStartup - tapGoAt;
            if (t < 0f || t > TapWalkEnd) return;
            if (!LanWorld.TryShownSeat(LanSession.LocalSeat, out var own) || !LanWorld.TryShownSeat(0, out var host)) return;
            if (!LanWorld.TrySeatState(LanSession.LocalSeat, out var told, out _, out _)) return;
            LanWorld.TrySeatState(0, out var hostTold, out _, out _);
            tapSamples.Add((t, own.x, host.x, told.x, hostTold.x, TapInput(t)));
            var o = LanWorld.testOwn;
            tapTrace.AppendFormat(CultureInfo.InvariantCulture, "{0:F4},{1},{2:F4},{3:F4},{4:F4},{5:F4},{6:F4},{7},{8},{9},{10:F4},{11}\n", t, TapInput(t), own.x, told.x, host.x, hostTold.x, Time.unscaledDeltaTime,
                o.ack, o.tick, o.predict ? 1 : 0, o.unseen, o.sent);
        }

        string TapWalkResult(out bool good)
        {
            float backtrack = 0f, worstBack = 0f;
            var responses = new List<float>();
            var settles = new List<float>();
            int stalls = 0, walking = 0;
            for (int i = 1; i < tapSamples.Count; i++)
            {
                var a = tapSamples[i - 1]; var b = tapSamples[i];
                // own hero: in a tap block, any step against the block's direction is the shake
                if (b.t < 2 * TapBlock)
                {
                    float dir = b.t < TapBlock ? 1f : -1f;
                    float back = -(b.own - a.own) * dir;
                    if (back > 0.0005f) { backtrack += back; worstBack = Mathf.Max(worstBack, back); }
                }
                // host hero: the middle of each of its walks
                foreach (var w in HostWalks)
                    if (b.t > w.from + .35f && b.t < w.to - .2f)
                    {
                        walking++;
                        if (Mathf.Abs(b.host - a.host) < 0.0005f) stalls++;
                    }
            }
            for (int tap = 0; tap < 12; tap++)
            {
                float start = tap * TapPeriod, dir = tap < 6 ? 1f : -1f;
                var at = tapSamples.FindIndex(s => s.t >= start);
                if (at < 0) continue;
                float from = tapSamples[at].own;
                var moved = tapSamples.FindIndex(at, s => s.t < start + TapPeriod && (s.own - from) * dir > .02f);
                responses.Add(moved < 0 ? TapPeriod : tapSamples[moved].t - start);
                // where it was drawn at the end of the tap against where the host has it just before the next press: a lost
                // snapshot or two can leave the host's word stale for a while right after the hero stops
                var end = tapSamples.FindLastIndex(s => s.t < start + TapPeriod - .02f);
                var later = tapSamples.FindIndex(s => s.t >= start + TapPeriod + .02f);
                if (end >= 0 && later >= 0) settles.Add(Mathf.Abs(tapSamples[end].own - tapSamples[later].told));
            }
            var blocked = new List<string>();
            foreach (var w in HostWalks)
            {
                var first = tapSamples.Find(s => s.t > w.from + .35f); var last = tapSamples.FindLast(s => s.t < w.to - .2f);
                if ((last.hostTold - first.hostTold) * w.dir < TapWalkLimits.HostWalk) blocked.Add(last.hostTold.ToString("F1", CultureInfo.InvariantCulture));
            }
            float response = responses.Count > 0 ? responses.Average() : -1f, settle = settles.Count > 0 ? settles.Max() : -1f;
            float stallShare = walking > 0 ? stalls / (float)walking : 1f;
            good = tapSamples.Count > 200 && responses.Count == 12 && backtrack < TapWalkLimits.Backtrack && worstBack <= TapWalkLimits.WorstStep &&
                   response <= TapWalkLimits.Response &&
                   settle <= TapWalkLimits.Settle && stallShare <= TapWalkLimits.Stalls && blocked.Count == 0;
            return string.Format(CultureInfo.InvariantCulture,
                "frames {0}: backtrack {1:F3} (worst step {2:F3}), response {3:F3} s, settle worst {4:F3}, host stalls {5:P0} of {6} frames{7}",
                tapSamples.Count, backtrack, worstBack, response, settle, stallShare, walking,
                blocked.Count == 0 ? "" : $"; the host's own hero was blocked in {blocked.Count} of {HostWalks.Length} walks, at x {string.Join(", ", blocked)}: the test needs a clearer place");
        }

        /// What counts as feeling right. Before LanSmoothing (12-17) twelve taps drew the hero 1.7 back on one machine and
        /// 3.0 back with --latency 30 --jitter 15 --loss 2, a quarter of a step at once on every tap, and the host's hero
        /// stood still in half the frames. After it a tap leaves a few hundredths, eased out over a tenth of a second.
        /// On a poor network (--latency 60 --jitter 30 --loss 5) three or four snapshots in a row can go missing and a
        /// press or a release can reach the host late, so the host's hero really walks a little shorter or further than
        /// the tap (up to about 0.3); the guest then walks to it without stepping back (WorstStep still holds).
        static class TapWalkLimits
        {
            internal const float Backtrack = .7f, WorstStep = .05f, Response = .08f, Stalls = .05f, HostWalk = 2f;
            internal static float Settle => SimulatedLoss() >= 5 ? .4f : .1f;

            internal static int SimulatedLoss()
            {
                var args = LaunchArgs.Get();
                int i = System.Array.IndexOf(args, "-lanLoss");
                return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int loss) ? loss : 0;
            }
        }

        void TapWalkHost(float now)
        {
            var level = FindAnyObjectByType<LevelDirector>();
            if (stage == 0)
            {
                if (!level || !level.Player || !LanWorld.Ready || now - roomAt < 1.5f) return;
                Enemy.AiPaused = true;
                level.ClearEnemies();
                level.Player.Teleport(21f, 4f, 1f);
                var guest = LanWorld.ForSeat(1);
                if (guest) guest.Teleport(21f, 5f, 1f);
                tapGoAt = now + TapLeadIn;
                LanSession.Broadcast("qa/tapwalk-go", "");
                Debug.Log("[LanTest] tap-walk: the guest taps right and left while the host walks");
                stage++;
            }
            else if (stage == 1)
            {
                LanWorld.TestInput(new Vector2(HostInput(now - tapGoAt), 0f));
                if (now - tapGoAt > TapWalkEnd) { LanWorld.TestInput(Vector2.zero); stage++; }
            }
            else if (stage == 2 && proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .3f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (stage == 2 && finishAcks.Count == count - 1) Pass();
        }
    }
}
#endif
