using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// How a guest draws what moves, the usual way for a host-run game (Valve's Source networking; Gabriel Gambetta,
    /// "Fast-Paced Multiplayer"):
    ///  - everything the host sends (heroes, enemies, shared pictures) is drawn a little in the past, between the two
    ///    snapshots around that moment, on the host's own clock (its time in each snapshot). A late or lost snapshot then no longer
    ///    makes things stop and jump (entity interpolation);
    ///  - the guest's own hero, while it walks freely, is drawn where the host will have it: the host's latest position
    ///    plus the walking the host has not seen yet, replayed from the directions this guest sent after the last one the
    ///    host says it has applied (client-side prediction and reconciliation). Where the two disagree the difference
    ///    fades out over a tenth of a second instead of jumping. Damage, dodges, knockback and everything else stay the
    ///    host's (the hero is drawn as the host has it then).
    public sealed partial class LanWorld
    {
        /// Seconds between two snapshots (PublishSnapshot).
        internal const float SnapshotPeriod = .067f;

        // ------------------------------------------------------------------ the host's clock

        float clockOffset, snapshotInterval = SnapshotPeriod, lastHostTime = -1f;   // host time = now + offset
        bool clockSet;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal float TestLastHostTime => lastHostTime;
#endif

        /// A snapshot taken at host time `hostTime` arrived now. The clock follows the earliest arrivals quickly and late
        /// ones slowly, so jitter makes the picture wait (Delay) rather than run back and forth.
        /// Every picture in a snapshot carries the same time: the first of them counts. Counted each, a score of them moved the clock
        /// all the way at once, and everything on the screen went two frames' way in one (12-25).
        void ObserveHostTime(float hostTime)
        {
            if (hostTime <= lastHostTime && clockSet && lastHostTime - hostTime < 2f) return;
            if (lastHostTime >= 0f && hostTime > lastHostTime && hostTime - lastHostTime < .5f)
                snapshotInterval += (hostTime - lastHostTime - snapshotInterval) * .1f;
            lastHostTime = hostTime;
            float sample = hostTime - Time.unscaledTime;
            if (!clockSet || Mathf.Abs(sample - clockOffset) > 2f) { clockOffset = sample; clockSet = true; return; }
            clockOffset += (sample - clockOffset) * (sample > clockOffset ? .25f : .05f);
        }

        /// How far in the past the guest draws the host's world: a snapshot interval and some, so the next one is
        /// usually there when it is needed.
        float Delay => snapshotInterval * 1.25f + .02f;
        float RenderTime => Time.unscaledTime + clockOffset - Delay;

        /// The last few positions the host sent for one replica, by host time.
        internal sealed class Trail
        {
            const int Size = 6;
            readonly float[] times = new float[Size];
            readonly Vector3[] points = new Vector3[Size];
            int count, head;

            internal void Reset() => count = 0;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            internal float TestNewest => count == 0 ? -1f : Get(count - 1).time;
#endif

            internal void Add(float time, Vector3 at)
            {
                if (count > 0 && time <= times[(head + Size - 1) % Size]) return;
                times[head] = time; points[head] = at;
                head = (head + 1) % Size;
                count = Mathf.Min(count + 1, Size);
            }

            (float time, Vector3 at) Get(int i) { int k = (head - count + i + Size * 2) % Size; return (times[k], points[k]); }

            /// Where the replica was at `time`: between two snapshots, or a little past the last (half an interval at most,
            /// then it waits).
            internal bool Sample(float time, float interval, out Vector3 at)
            {
                at = default;
                if (count == 0) return false;
                var first = Get(0);
                if (count == 1 || time <= first.time) { at = first.at; return true; }
                for (int i = 1; i < count; i++)
                {
                    var b = Get(i);
                    if (time > b.time) continue;
                    var a = Get(i - 1);
                    at = Vector3.Lerp(a.at, b.at, (time - a.time) / Mathf.Max(.001f, b.time - a.time));
                    return true;
                }
                var last = Get(count - 1); var before = Get(count - 2);
                float over = Mathf.Min(time - last.time, interval * .5f);
                at = last.at + (last.at - before.at) / Mathf.Max(.001f, last.time - before.time) * over;
                return true;
            }
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        /// The checks: how far past the host's last word on this picture it is drawn (over 0: guessed, over half an interval: waiting),
        /// and what the host last sent for it.
        internal (float past, string sent) TestReplica(SpriteRenderer drawn)
        {
            foreach (var r in replicas.Values)
                if (r.sr == drawn && r.sprite != null) return (RenderTime - r.trail.TestNewest, r.sprite.sprite);
            return (0f, "");
        }
#endif

        // ------------------------------------------------------------------ the guest's own hero
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        internal static (int ack, int tick, bool predict, float unseen, int sent) testOwn;
#endif

        readonly List<(int seq, float at, Vector2 move)> sentMoves = new();
        float roundTrip = .1f;
        int roundTripAck = -1;
        Vector3 ownShown, ownCorrection;
        int ownTick = -1;
        bool ownShownSet, ownPredicted, ownOnDeck;
        Vector3 ownUnder;   // where the deck under it was drawn last

        /// Guests: a direction went to the host as move `seq`.
        void RecordSentMove(int seq, Vector2 move)
        {
            sentMoves.Add((seq, Time.unscaledTime, move));
            while (sentMoves.Count > 0 && Time.unscaledTime - sentMoves[0].at > 2f) sentMoves.RemoveAt(0);
        }

        static Vector2 Walking(Vector2 move) => move.magnitude > .2f ? move : Vector2.zero;   // PlayerController's dead zone

        /// How far the hero walks from the moment the host last applied this guest's input before taking `f` until now.
        Vector2 UnseenWalk(ActorFrame f, float arrival)
        {
            int k = sentMoves.FindLastIndex(m => m.seq <= f.ack);
            if (k < 0) return Vector2.zero;   // older than what is kept: trust the host
            if (f.ack != roundTripAck)
            {   // an upper bound of the round trip; keep near the least seen, let it drift up slowly
                roundTripAck = f.ack;
                float sample = arrival - sentMoves[k].at;
                roundTrip = sample < roundTrip ? sample : roundTrip + (sample - roundTrip) * .05f;
            }
            float next = k + 1 < sentMoves.Count ? sentMoves[k + 1].at : Time.unscaledTime;
            float from = Mathf.Clamp(arrival - roundTrip, sentMoves[k].at, next);
            var walk = Vector2.zero;
            for (int i = k; i < sentMoves.Count; i++)
            {
                float a = Mathf.Max(from, sentMoves[i].at);
                float b = i + 1 < sentMoves.Count ? sentMoves[i + 1].at : Time.unscaledTime;
                if (b <= a) continue;
                var m = Walking(sentMoves[i].move);
                walk += new Vector2(m.x * f.vx, m.y * f.vd) * (b - a);
            }
            return walk;
        }

        /// Where the guest draws its own hero this frame. `interpolated` is where the host had it a moment ago.
        Vector3 OwnHero(ActorFrame f, float arrival, Vector3 interpolated, bool predict, Trail deck)
        {
            // On 牛犀犀的公交车 he walks about on something that is itself drawn a moment in the past: his place on it is the
            // latest (and walked ahead), the deck under him is where this screen shows it.
            Vector3 under = default;
            bool onDeck = f.deck && deck.Sample(RenderTime, snapshotInterval, out under);
            if (onDeck && ownOnDeck && ownShownSet) ownShown += under - ownUnder;
            ownUnder = under; ownOnDeck = onDeck;
            var carried = onDeck ? new Vector3(under.x - f.rideX, under.y - f.rideD, 0f) : Vector3.zero;
            Vector3 target;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            testOwn = (f.ack, f.tick, predict, 0f, sentMoves.Count > 0 ? sentMoves[^1].seq : -1);
#endif
            if (predict)
            {
                var walk = UnseenWalk(f, arrival);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                testOwn.unseen = walk.x;
#endif
                target = new Vector3(Mathf.Clamp(f.x + walk.x, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX),
                    Mathf.Clamp(f.d + walk.y, DepthBody.MinDepth, DepthBody.MaxDepth), interpolated.z);
                if (onDeck)
                {
                    var on = RhinoMachines.HoldOnDeck(new Vector2(target.x, target.y), new Vector2(f.rideX, f.rideD));
                    target = new Vector3(on.x, on.y, target.z);
                }
                else if (RoomSpace.Walk != null && RoomSpace.Walk.Free(f.x, f.d))
                {   // fences and houses hold the host's hero (WalkGuard): do not walk this copy through them
                    var slid = RoomSpace.Walk.Slide(new Vector2(f.x, f.d), target);
                    target = new Vector3(slid.x, slid.y, target.z);
                }
                else if (RoomSpace.Walk == null && LanWorld.Current)
                {   // and the energy pool's basin (BasinGuard)
                    var off = FunFishing.OffBasin(target, LanWorld.Current.LocalCell);
                    target = new Vector3(off.x, off.y, target.z);
                }
            }
            else target = interpolated;
            target += carried;
            float dt = Time.unscaledDeltaTime;
            if (!ownShownSet || !predict && f.rooted) ownCorrection = Vector3.zero;   // held by the host: where it says
            else if (f.tick != ownTick || predict != ownPredicted)
            {   // new word from the host (or a switch between the two ways): carry on from where the hero is drawn
                var step = predict ? (Vector3)(Walking(localMove) * new Vector2(f.vx, f.vd) * dt) : Vector3.zero;
                ownCorrection = ownShown + step - target;
                ownCorrection.z = 0f;
                if (ownCorrection.sqrMagnitude > 1.5f * 1.5f) ownCorrection = Vector3.zero;   // a jump on the host (teleport, knockback)
            }
            ownTick = f.tick; ownPredicted = predict; ownShownSet = true;
            ownCorrection *= Mathf.Exp(-dt / .09f);
            ownShown = target + ownCorrection;
            return ownShown;
        }
    }
}
