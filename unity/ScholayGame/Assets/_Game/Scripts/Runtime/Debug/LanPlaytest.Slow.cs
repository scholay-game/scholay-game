#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario slow` (12-20), run it with --latency 250 --loss 3 (and without, for a good network): a fight goes on for
    // 75 s and nobody dies. Every guest must stay in the game, and what it draws must not fall ever further behind the host.
    // In the middle the script stops player 1's process for 7 s (a machine that hangs, a network that drops out): shorter than
    // the 10 s after which the transport gives up, so that player must still be there and catch up at once.
    public sealed partial class LanPlaytest
    {
        const float SlowSeconds = 75f, SlowHoldAt = 35f;
        bool slowFight, slowHeld;
        float slowAt, slowSaid, slowTold;
        long slowReliable, slowLoose;
        string slowTick = "0";
        // per seat, there and back: how old its newest snapshot was, and its newest message of those that must arrive
        readonly float[] slowBehind = new float[4], slowQueued = new float[4];

        void HandleSlow(int sender, string kind, string payload)
        {
            if (kind == "qa/slow" && LanSession.IsHost)
            {
                var times = payload.Split(' ');
                slowBehind[sender] = Time.unscaledTime - float.Parse(times[0], CultureInfo.InvariantCulture);
                slowQueued[sender] = Time.unscaledTime - float.Parse(times[1], CultureInfo.InvariantCulture);
            }
            else if (kind == "qa/slow-tick" && sender == 0) slowTick = payload;
            else if (kind == "qa/slow-end" && sender == 0 && !LanSession.IsHost) Pass();
        }

        void SlowTick(float now)
        {
            if (ordinal != 0)
            {
                if (now < slowTold) return;
                slowTold = now + .25f;
                LanSession.SendHost("qa/slow", LanWorld.Current.TestLastHostTime.ToString("R", CultureInfo.InvariantCulture) + " " + slowTick);
                return;
            }
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level || now - roomAt < 1.5f) return;
            var s = LanProgress.Campaign;
            if (!slowFight)
            {
                if (level.Node.kind == NodeKind.Normal && level.EnemiesAlive > 0)
                {
                    slowFight = true; slowAt = now; slowReliable = LanSession.TestReliable; slowLoose = LanSession.TestLoose;
                    return;
                }
                if (!level.Cleared) { LiftClear(level); return; }
                if (!LanProgress.CanAdvance) return;
                if (s.UsesMaze && !Camp.Here)
                {
                    Dev.SetGod(true);
                    string cell = s.Dealt.types.First(t => t.Value == "战" && t.Key != s.MazeCell).Key;
                    if (!LanWorld.Current.TestEnterCell(cell)) Fail("slow: could not put the party in a fight");
                    return;
                }
                foreach (var slot in LanSession.Slots)
                    if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } a) LevelDirector.StandAtExit(a);
                return;
            }
            float t = now - slowAt;
            string behind = string.Join(", ", Enumerable.Range(1, count - 1).Select(i => $"{i + 1}P {slowBehind[i]:0.00}/{slowQueued[i]:0.00} s"));
            int there = LanSession.Slots.Count(x => x.online);
            if (there != count) { Fail($"slow: {count - there} thrown out after {t:0} s; behind: {behind}"); return; }
            if (now >= slowTold) { slowTold = now + .25f; LanSession.Broadcast("qa/slow-tick", Time.unscaledTime.ToString("R", CultureInfo.InvariantCulture)); }
            if (now - slowSaid > 5f)
            {
                slowSaid = now;
                float per = 1024f * Mathf.Max(t, .1f) * (count - 1);
                Debug.Log($"[LanTest] slow: {t:0} s, {level.EnemiesAlive} enemies; a guest gets {(LanSession.TestReliable - slowReliable) / per:0} KB/s that must arrive and {(LanSession.TestLoose - slowLoose) / per:0} KB/s that may be lost (the longest {LanSession.TestLongest} bytes, {LanSession.TestTooLong} too long for a packet); behind (snapshot/message): {behind}");
            }
            if (!slowHeld && t > SlowHoldAt) { slowHeld = true; Debug.Log("[LanTest] slow: hold player 1 now"); }
            if (t < SlowSeconds) return;
            if (Mathf.Max(slowBehind.Max(), slowQueued.Max()) > 3f) { Fail("slow: too far behind: " + behind); return; }
            if (LanSession.TestTooLong > 0) { Fail($"slow: {LanSession.TestTooLong} snapshots too long for one packet, the longest {LanSession.TestLongest} bytes"); return; }
            LanSession.Broadcast("qa/slow-end", "");
            Pass();
        }
    }
}
#endif
