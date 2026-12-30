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
        int motionEpoch = -1;
        float motionStart;
        bool turned, witnessed;

        // smoke (12-21, from the old school-route): every machine writes where each enemy of the challenge room is meant to
        // be and, on a guest, where it is drawn; lan_playtest.py checks the guests draw the host's chase smoothly.
        static void BeginMotionTrace()
        {
            Directory.CreateDirectory(LanProgress.DataPath);
            motionTrace = File.CreateText(Path.Combine(LanProgress.DataPath, "enemy-motion.csv"));
            motionTrace.WriteLine("room,epoch,tick,id,boss,chase,x,depth,face,shownX,shownDepth,shownFace");
        }
        static void EndMotionTrace() { motionTrace?.Dispose(); motionTrace = null; }
        void LateUpdate()
        {
            if (motionTrace != null && LanWorld.Ready && !LanSession.IsHost) LanWorld.Current.TraceRenderedEnemies();
            if (LanWorld.Ready) { SampleTapWalk(); SampleDeck(); }
        }
        internal static void TraceEnemy(NodeKind room, int epoch, int tick, int id, bool boss, bool chase,
            float x, float depth, float facing, float shownX, float shownDepth, float shownFacing)
        {
            if (motionTrace == null || room != NodeKind.Elite) return;
            motionTrace.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4},{5},{6:F4},{7:F4},{8},{9:F4},{10:F4},{11}", room, epoch, tick, id,
                boss ? 1 : 0, chase ? 1 : 0, x, depth, Math.Sign(facing), shownX, shownDepth, Math.Sign(shownFacing)));
        }

        /// Host, smoke's challenge room: the enemies live 8 s and chase the party, which moves to the far side after 4 s so
        /// they turn round; only then are they killed.
        bool ObserveEnemyChase(LevelDirector director, float now)
        {
            if (director.Cleared || director.Node.kind != NodeKind.Elite) return false;
            if (motionEpoch != LanSession.RoomEpoch)
            {
                motionEpoch = LanSession.RoomEpoch;
                motionStart = now;
                witnessed = turned = false;
                if (director.EnemiesAlive == 0) { Fail("the challenge room had no enemies to chase"); return true; }
            }
            if (witnessed) return false;
            float elapsed = now - motionStart;
            foreach (var player in director.Heroes) if (player && player.IsAlive && player.Hp < player.maxHp / 2) player.Heal();
            if (elapsed >= 4f && !turned)
            {
                float middle = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) / 2f;
                foreach (var player in director.Heroes)
                    if (player) player.Teleport(player.Body.x < middle ? LevelDirector.PlayerMaxX - 2f : LevelDirector.PlayerMinX + 2f, player.Depth, 1f);
                turned = true;
            }
            if (elapsed < 8f) return true;
            Debug.Log($"[LanTest] the challenge room's enemies chased the party for {elapsed:F1} s");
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
