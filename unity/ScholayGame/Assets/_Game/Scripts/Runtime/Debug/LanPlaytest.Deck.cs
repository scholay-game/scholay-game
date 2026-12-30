#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario deck` (two players; also with --latency 30 --jitter 15 --loss 2): 牛犀犀 hosts, calls his 公交车 and gets on; the
    // guest gets on with F, stands while it goes to and fro, runs left and right on it, jumps, drives it from its right end and
    // lets go. Every frame the guest writes down where it draws its own hero, the host's hero and the bus. Against the bus:
    //   still  — standing or driving, how far apart the furthest two places are, and the largest step between two frames;
    //   back   — running, how far its hero was drawn moving against the key (the shake). On a poor network a turn that reaches the
    //            host late does that on the floor as well, so it first runs the same way on the floor, to compare.
    public sealed partial class LanPlaytest
    {
        const float DeckStill = 1.2f, DeckRun = 4.2f, DeckJump = 8.2f, DeckToWheel = 9.6f, DeckWheel = 10.8f, DeckDrive = 11.4f, DeckEnd = 14.4f;
        float deckGoAt = -1f, deckFloorAt = -1f, deckPressed = -1f, deckSpot = -9f;
        readonly List<(float t, Vector2 own, Vector2 host, Vector2 bus, float dir)> deckFloor = new();
        readonly List<(float t, Vector2 own, Vector2 host, Vector2 bus, float dir)> deckSamples = new();
        readonly System.Text.StringBuilder deckTrace = new("floor,t,dir,ownX,ownY,hostX,hostY,busX,busY,toldX,ack,tick,walked,unseen,sent\n");
        readonly List<(SpriteRenderer sr, string name)> deckPictures = new();

        void HandleDeck(int sender, string kind, string payload)
        {
            if (LanSession.IsHost) { if (kind == "qa/deck") Debug.Log($"[LanTest] seat {sender} {payload}"); return; }
            if (sender == 0 && kind == "qa/deck-floor") deckFloorAt = Time.realtimeSinceStartup + .3f - DeckRun;
            if (sender == 0 && kind == "qa/deck-go") deckGoAt = Time.realtimeSinceStartup + .3f;
        }

        float DeckInput(float t)
        {
            if (t >= DeckRun && t < DeckJump - .4f) return (t - DeckRun) % 1f < .5f ? -1f : 1f;
            if (t >= DeckToWheel && t < DeckToWheel + 1f) return deckSpot < 2.75f ? 1f : 0f;
            if (t >= DeckDrive && t < DeckEnd - .3f) return (t - DeckDrive) % 1.4f < .7f ? 1f : -1f;
            return 0f;
        }

        void DeckTick(float now)
        {
            if (ordinal == 0) { DeckHost(now); return; }
            if (sentProof) return;
            if (deckGoAt < 0f)
            {
                if (deckFloorAt >= 0f) LanWorld.TestInput(new Vector2(now - deckFloorAt < DeckJump ? DeckInput(now - deckFloorAt) : 0f, 0f));
                return;
            }
            float t = now - deckGoAt;
            bool Once(float at) { if (t < at || deckPressed >= at) return false; deckPressed = at; return true; }
            bool jump = Once(DeckJump), ride = !jump && (Once(0f) || Once(DeckWheel) || Once(DeckEnd));
            if (jump || ride) LanWorld.TestInput(new Vector2(DeckInput(t), 0f), jump: jump, ride: ride);
            else LanWorld.TestWalk(new Vector2(DeckInput(t), 0f));
            if (t < DeckEnd + .4f) return;
            string result = DeckResult(out bool good);
            System.IO.File.WriteAllText(System.IO.Path.Combine(LanProgress.DataPath, "deck.csv"), deckTrace.ToString());
            Debug.Log("[LanTest] deck " + result);
            LanSession.SendHost("qa/deck", result);
            if (!good) { Fail("the guest does not stand well on the bus: " + result); return; }
            sentProof = true;
            LanSession.SendHost("qa/proof", "");
        }

        /// The guest, every frame after the replicas are drawn.
        void SampleDeck()
        {
            if (scenario != "deck" || LanSession.IsHost || deckGoAt < 0f && deckFloorAt < 0f || sentProof) return;
            bool floor = deckGoAt < 0f;
            float t = Time.realtimeSinceStartup - (floor ? deckFloorAt : deckGoAt);
            if (t < 0f || t > DeckEnd) return;
            if (LanWorld.TestSeatPoint(LanSession.LocalSeat) is not { } own || LanWorld.TestSeatPoint(0) is not { } host) return;
            if (floor) { deckFloor.Add((t, own, host, Vector2.zero, DeckInput(t))); Trace(Vector2.zero); return; }
            LanWorld.TestSharedSprites(deckPictures);
            var side = deckPictures.FirstOrDefault(p => p.name != null && p.name.Contains("bus-side")).sr;
            if (!side) return;
            Vector2 bus = side.transform.position;
            deckSpot = own.x - bus.x;
            deckSamples.Add((t, own - bus, host - bus, bus, DeckInput(t)));
Trace(bus);
            void Trace(Vector2 under)
            {
                LanWorld.TrySeatState(LanSession.LocalSeat, out var told, out _, out _);
                var o = LanWorld.testOwn;
                deckTrace.AppendFormat(CultureInfo.InvariantCulture, "{0},{1:F4},{2},{3:F4},{4:F4},{5:F4},{6:F4},{7:F4},{8:F4},{9:F4},{10},{11},{12},{13:F4},{14}\n", floor ? 1 : 0, t, DeckInput(t),
                    own.x, own.y, host.x, host.y, under.x, under.y, told.x, o.ack, o.tick, o.predict ? 1 : 0, o.unseen, o.sent);
            }
        }

        string DeckResult(out bool good)
        {
            (float range, float step) Still(float from, float to, System.Func<(float t, Vector2 own, Vector2 host, Vector2 bus, float dir), Vector2> of)
            {
                var at = deckSamples.Where(s => s.t >= from && s.t < to).Select(of).ToList();
                if (at.Count < 20) return (99f, 99f);
                float step = 0f;
                for (int i = 1; i < at.Count; i++) step = Mathf.Max(step, (at[i] - at[i - 1]).magnitude);
                return (Mathf.Max(at.Max(p => p.x) - at.Min(p => p.x), at.Max(p => p.y) - at.Min(p => p.y)), step);
            }
            var carried = Still(DeckStill, DeckRun, s => s.own);
            var driving = Still(DeckDrive, DeckEnd, s => s.own);
            var other = Still(DeckStill, DeckEnd, s => s.host);
            var (ran, back, worst, sunk) = DeckRuns(deckSamples);
            var (_, floorBack, floorWorst, _) = DeckRuns(deckFloor);
            float went = deckSamples.Count > 0 ? deckSamples.Max(s => s.bus.x) - deckSamples.Min(s => s.bus.x) : 0f;
            float up = deckSamples.Where(s => s.t > DeckJump && s.t < DeckToWheel).Select(s => s.own.y).DefaultIfEmpty(0f).Max();
            float feet = deckSamples.Where(s => s.t >= DeckStill && s.t < DeckRun).Select(s => s.own.y).DefaultIfEmpty(-9f).Average();
            // Every hero and every picture is a message of its own: one lost, and for a frame the hero and the bus are drawn a
            // few hundredths apart, as anything else is. With nothing lost there is none of it.
            bool lossy = TapWalkLimits.SimulatedLoss() > 0;
            float range = lossy ? .2f : .1f, step = lossy ? .15f : .02f;
            good = deckSamples.Count > 300 && deckFloor.Count > 60 && went > 3f && carried.range < range && carried.step < step &&
                   driving.range < range + .03f && driving.step < step && other.range < range && other.step < step &&
                   ran > 5f && worst < (lossy ? .25f : .01f) && back < (lossy ? .7f : .05f) && sunk < .06f && up > feet + 1.2f && feet > 1.2f;
            return string.Format(CultureInfo.InvariantCulture,
                "frames {0}, the bus went {1:F1}: standing {2:F3} (step {3:F3}), the host's hero on it {4:F3} (step {5:F3}), driving {6:F3} (step {7:F3}), " +
                "ran {8:F1} with {9:F3} back (worst {10:F3}; on the floor {14:F3}, worst {15:F3}), up and down {11:F3}, stands {12:F2} up, jumped to {13:F2}",
                deckSamples.Count, went, carried.range, carried.step, other.range, other.step, driving.range, driving.step, ran, back, worst, sunk, feet, up, floorBack, floorWorst);
        }

        static (float ran, float back, float worst, float sunk) DeckRuns(List<(float t, Vector2 own, Vector2 host, Vector2 bus, float dir)> samples)
        {
            float back = 0f, worst = 0f, ran = 0f, sunk = 0f;
            for (int i = 1; i < samples.Count; i++)
            {
                var a = samples[i - 1]; var b = samples[i];
                if (b.t < DeckRun || b.t > DeckJump - .4f) continue;
                float into = (b.t - DeckRun) % .5f, moved = (b.own.x - a.own.x) * b.dir;
                sunk = Mathf.Max(sunk, Mathf.Abs(b.own.y - a.own.y));
                if (into < .1f || into > .48f) continue;   // turning
                if (moved < -.0005f) { back -= moved; worst = Mathf.Max(worst, -moved); }
                ran += Mathf.Max(0f, moved);
            }
            return (ran, back, worst, sunk);
        }

        void DeckHost(float now)
        {
            var level = FindAnyObjectByType<LevelDirector>();
            var guest = LanWorld.ForSeat(1);
            if (stage == 0)
            {
                if (!level || !level.Player || !guest || !LanWorld.Ready || now - roomAt < 1.5f) return;
                Enemy.AiPaused = true;
                level.ClearEnemies();
                level.Player.Teleport(3f, 1.4f, 1f);
                guest.Teleport(1f, 1.2f, 1f);
                LanSession.Broadcast("qa/deck-floor", "");
                stage = 10; nextAdvance = now + DeckJump - DeckRun + .8f;
            }
            else if (stage == 10 && now >= nextAdvance)
            {
                if (!RhinoMachines.Cast(level.Player, "rhino.fumbo.ride.ult")) { Fail("the bus did not come"); return; }
                stage = 1; nextAdvance = now + 1.6f;
            }
            else if (stage == 1 && now >= nextAdvance)
            {
                var kit = level.Player.GetComponent<RhinoMachines>();
                if (kit.BusNow is not { ready: true } bus || bus.men != 4) { Fail($"the bus is not there with four spearmen ({kit.BusNow?.men})"); return; }
                level.Player.Teleport(bus.at.x - 1.2f, bus.at.y - .6f, 1f);
                guest.Teleport(bus.at.x + .4f, bus.at.y - .7f, 1f);
                stage = 2; nextAdvance = now + .4f;
            }
            else if (stage == 2 && now >= nextAdvance)
            {
                if (!RhinoMachines.TryInteract(level.Player)) { Fail("F did not get the host on"); return; }
                LanSession.Broadcast("qa/deck-go", "");
                stage = 3; nextAdvance = now + DeckEnd + 1.5f;
            }
            else if (stage == 3 && proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .3f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (stage == 3 && finishAcks.Count == count - 1) Pass();
        }
    }
}
#endif
