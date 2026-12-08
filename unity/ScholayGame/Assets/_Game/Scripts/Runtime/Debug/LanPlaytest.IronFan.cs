#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario ironfan` (打铁花 after the 0.2.0 playtest): every guest sees the rhino's 打铁花 as the host does, and it
    // costs the guests one message per swing plus one per spark that hits. The host is the rhino (seat 0): with a grunt
    // ahead of him he taps J three times, holds J and lets go (the charged swings, one per ball), then jumps and bats in
    // the air. Then he sends how many swings he batted and how many hits he sent (qa/ironfan-count). Each guest must
    // have replayed exactly those swings, seen every kind (ground: 16 sparks, charged: 12 per ball, air: 16), made a copy
    // of every damage spark, shown a full shower of streaks, got exactly the host's world.ironspark and no iron spark
    // sprite by sprite (world.sprite), and afterwards be left with no copy and no shower.
    public sealed partial class LanPlaytest
    {
        const int IronTaps = 3;
        float ironGoAt = -1f, ironTapAt, ironSampleAt, ironStageAt, ironCountAt = -1f;
        int ironTaps, ironFansAtGo, ironFansCharged, ironStrikesAtGo, ironPeakStreaks, ironPeakCopies, ironSpriteFrames, ironStrikes,
            ironFanMessages, ironSparksSent, ironHostFans = -1, ironHostStrikes = -1;
        readonly Dictionary<int, int> ironKinds = new();   // swing -> sparks in each fan of it (-1 when they differed)

        void HandleIronFan(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/ironfan") Debug.Log($"[LanTest] seat {sender} {payload}");
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/ironfan-go") ironGoAt = Time.realtimeSinceStartup;
            else if (kind == "qa/ironfan-count" && payload.Split('|') is { Length: 2 } c &&
                     int.TryParse(c[0], out int fans) && int.TryParse(c[1], out int strikes))
            { ironHostFans = fans; ironHostStrikes = strikes; ironCountAt = Time.realtimeSinceStartup; }
            else if (kind == "world.ironfan")
            {
                ironFanMessages++;
                var fan = JsonUtility.FromJson<RhinoIronShower.Fan>(payload);
                ironSparksSent += fan.n;
                ironKinds[fan.swing] = ironKinds.TryGetValue(fan.swing, out int n) && n != fan.n ? -1 : fan.n;
            }
            else if (kind == "world.ironspark") ironStrikes++;
            else if (kind == "world.sprite" && payload.Contains("fxlib-iron")) ironSpriteFrames++;
        }

        void IronFanTick(float now)
        {
            if (ordinal == 0) { IronFanHost(now); return; }
            if (sentProof || ironGoAt < 0f || now < ironSampleAt) return;
            ironSampleAt = now + .03f;
            int streaks = 0;
            foreach (var r in FindObjectsByType<SpriteRenderer>())
                if (r.enabled && r.sprite && r.sprite.name.StartsWith("fxlib-iron-comet", System.StringComparison.Ordinal)) streaks++;
            ironPeakStreaks = Mathf.Max(ironPeakStreaks, streaks);
            ironPeakCopies = Mathf.Max(ironPeakCopies, RhinoIronShower.Copies);
            if (ironCountAt < 0f) return;
            // the last sparks still fly when the count arrives: wait for them, a few seconds at most
            bool settled = RhinoIronShower.Copies == 0 && RhinoIronShower.LiveShowers == 0;
            if (!settled && now - ironCountAt < 6f) return;

            int ground = -2, charged = -2, air = -2;
            foreach (var k in ironKinds)
            {
                if (k.Key <= (int)BatSwing.Smash) ground = ground == -2 || ground == k.Value ? k.Value : -1;
                else if (k.Key == (int)BatSwing.Charged) charged = k.Value;
                else if (k.Key == (int)BatSwing.Air) air = k.Value;
            }
            string seen = $"host batted {ironHostFans} swings and sent {ironHostStrikes} hits; here {RhinoIronShower.Replayed} replayed " +
                          $"({ironFanMessages} world.ironfan: ground {ground}, charged {charged}, air {air} sparks a fan), " +
                          $"{RhinoIronShower.CopiesMade} spark copies made for {ironSparksSent} sent, most at once {ironPeakCopies}, " +
                          $"most streaks on screen {ironPeakStreaks}, world.ironspark {ironStrikes}, iron sprites sent one by one " +
                          $"{ironSpriteFrames}, left over: {RhinoIronShower.Copies} copies, {RhinoIronShower.LiveShowers} showers";
            if (ironFanMessages != ironHostFans || RhinoIronShower.Replayed != ironHostFans || ironStrikes != ironHostStrikes ||
                ground != RhinoBatSpark.Sparks || charged != RhinoBatSpark.ChargedSparks || air != RhinoBatSpark.Sparks ||
                RhinoIronShower.CopiesMade != ironSparksSent || ironPeakStreaks < RhinoIronShower.Looks / 2 ||
                ironSpriteFrames > 0 || ironStrikes < 1 || !settled)
            { Fail("the guest does not see 打铁花 as the host does, or it costs too many messages: " + seen); return; }
            Debug.Log("[LanTest] 打铁花 replays here from one message a swing: " + seen);
            LanSession.SendHost("qa/ironfan", seen);
            sentProof = true;
            LanSession.SendHost("qa/proof", "");
        }

        void IronFanHost(float now)
        {
            var level = FindAnyObjectByType<LevelDirector>();
            var rhino = level ? level.Player : null;
            if (stage == 0)
            {
                if (!rhino || !rhino.IsAlive || !LanWorld.Ready) return;
                if (rhino.Def?.id != "rhino") { Fail("the host is not the rhino: " + rhino.Def?.id); return; }
                if (!rhino.Def.ThrowsBall) { Fail("the host rhino does not bat 打铁花 (no schoolbag)"); return; }
                Enemy.AiPaused = true;
                level.ClearEnemies();
                rhino.Teleport(-4f, 1.2f, 1f);
                level.SpawnEnemy(rhino.X + 4f, rhino.Depth, 90000);
                ironFansAtGo = RhinoBatSpark.Fans;
                ironStrikesAtGo = RhinoIronShower.Strikes;
                ironGoAt = ironTapAt = now + .6f;
                LanSession.Broadcast("qa/ironfan-go", "");
                Debug.Log("[LanTest] the rhino faces a grunt: three taps of J, a charged swing, a swing in the air");
                stage++;
            }
            else if (stage == 1)
            {   // a tap, released the next tick, every 1.2 s
                bool tap = now >= ironTapAt && ironTaps < IronTaps;
                LanWorld.TestInput(Vector2.zero, fireTap: tap);
                if (tap) { ironTaps++; ironTapAt = now + 1.2f; }
                if (ironTaps == IronTaps && now > ironTapAt)
                {
                    if (RhinoBatSpark.Fans - ironFansAtGo != IronTaps)
                    { Fail($"the rhino batted {RhinoBatSpark.Fans - ironFansAtGo} swings for {IronTaps} taps"); return; }
                    ironStageAt = now;
                    stage++;
                }
            }
            else if (stage == 2)
            {   // hold J for a second (balls come out of the schoolbag), let go: one charged swing per ball
                LanWorld.TestInput(Vector2.zero, fire: now - ironStageAt < 1f);
                if (now - ironStageAt > 4f)
                {
                    if (RhinoBatSpark.Fans - ironFansAtGo <= IronTaps) { Fail("holding J and letting go batted no charged swing"); return; }
                    ironFansCharged = RhinoBatSpark.Fans;
                    ironStageAt = now;
                    stage++;
                }
            }
            else if (stage == 3)
            {   // jump, and tap J while rising: a swing in the air, forward and down
                float t = now - ironStageAt;
                LanWorld.TestInput(Vector2.zero, jump: t < .1f, fireTap: t > .15f && t < .25f);
                if (t > 3f)
                {
                    int fans = RhinoBatSpark.Fans - ironFansAtGo, strikes = RhinoIronShower.Strikes - ironStrikesAtGo;
                    if (RhinoBatSpark.Alive > 0 && t < 5f) return;   // the last sparks are still flying
                    if (RhinoBatSpark.Fans == ironFansCharged) { Fail("the jump batted no swing in the air"); return; }
                    LanSession.Broadcast("qa/ironfan-count", $"{fans}|{strikes}");
                    Debug.Log($"[LanTest] {fans} swings batted here, {strikes} hits sent");
                    stage++;
                }
            }
            else if (stage == 4 && proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .3f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (stage == 4 && finishAcks.Count == count - 1) Pass();
        }
    }
}
#endif
