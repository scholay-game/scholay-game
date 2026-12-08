#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    public sealed partial class LanPlaytest
    {
        static StreamWriter motionTrace;
        int motionEpoch = -1, initialHits;
        float motionStart;
        bool turned, witnessed;

        static void BeginMotionTrace()
        {
            Directory.CreateDirectory(LanProgress.DataPath);
            motionTrace = File.CreateText(Path.Combine(LanProgress.DataPath, "school-motion.csv"));
            motionTrace.WriteLine("room,epoch,tick,id,boss,chase,x,depth,face,shownX,shownDepth,shownFace");
        }
        static void EndMotionTrace() { motionTrace?.Dispose(); motionTrace = null; }
        void LateUpdate()
        {
            if (motionTrace != null && LanWorld.Ready && !LanSession.IsHost) LanWorld.Current.TraceRenderedEnemies();
        }
        internal static void TraceEnemy(NodeKind room, int epoch, int tick, int id, bool boss, bool chase,
            float x, float depth, float facing, float shownX, float shownDepth, float shownFacing)
        {
            if (motionTrace == null || (room != NodeKind.Fun && room != NodeKind.Boss)) return;
            motionTrace.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4},{5},{6:F4},{7:F4},{8},{9:F4},{10:F4},{11}", room, epoch, tick, id,
                boss ? 1 : 0, chase ? 1 : 0, x, depth, Math.Sign(facing), shownX, shownDepth, Math.Sign(shownFacing)));
        }

        bool ObserveSchoolEnemies(LevelDirector director, float now)
        {
            var kind = director.Node.kind;
            if (director.Cleared || (kind != NodeKind.Fun && kind != NodeKind.Boss)) return false;
            int hits() => director.Heroes.Sum(player => player ? player.HitsTaken : 0);
            if (motionEpoch != LanSession.RoomEpoch)
            {
                motionEpoch = LanSession.RoomEpoch;
                motionStart = now;
                witnessed = turned = false;
                initialHits = hits();
                if (kind == NodeKind.Fun && director.EnemiesAlive != 5) { Fail("lab did not spawn five mechs"); return true; }
                // Give the real boss room to chase in both directions, with the same depth initially.
                if (kind == NodeKind.Boss) director.CampaignBoss.Teleport(23f, director.Player.Depth);
            }
            float elapsed = now - motionStart;
            if (kind == NodeKind.Fun)
            {
                if (elapsed > 24f && hits() <= initialHits) { Fail("lab mechs never hit the party"); return true; }
                if (elapsed < 5f || hits() <= initialHits) return true;
                if (!witnessed) Debug.Log($"[LanTest] five moving lab mechs, party hits={hits()-initialHits}");
            }
            else
            {
                if (elapsed >= 4f && !turned)
                {
                    foreach (var player in director.Heroes) if (player) player.Teleport(36f, player.Depth, -1f);
                    turned = true;
                }
                if (elapsed < 8f) return true;
                // Leave the ordinary exit before clearing the boss so all peers can verify the last reward in this room.
                if (!witnessed)
                    foreach (var player in director.Heroes) if (player) player.Teleport(0f, player.Depth, 1f);
            }
            witnessed = true;
            return false;
        }
    }

    public sealed partial class LanWorld
    {
        // Called after RenderReplicas so the trace includes the position and facing actually presented to this guest.
        internal void TraceRenderedEnemies()
        {
            foreach (var replica in replicas.Values)
            {
                var frame = replica.actor;
                if (frame == null || frame.seat >= 0 || frame.maxHp <= 0 || !replica.body) continue;
                LanPlaytest.TraceEnemy(level.Node.kind, frame.epoch, frame.tick, frame.id, !string.IsNullOrEmpty(frame.boss), false,
                    frame.x, frame.d, frame.sx, replica.body.x, replica.body.depth, replica.go.transform.localScale.x);
            }
        }
    }
}
#endif
