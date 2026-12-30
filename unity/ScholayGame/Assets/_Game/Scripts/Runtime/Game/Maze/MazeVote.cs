using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The co-op door vote (planning/地牢关卡与装备-2026-12-17.md 第六十三段 「五」): whoever stands in a door to a room
    /// not yet open votes for that room. One player alone reads 5 seconds (主创 12-22: the die counts 5→1; it was 6), two 4.5, each more for the same
    /// room takes 1.5 off, never under 2. Each room reads on its own, so at 2:2 the one that finishes first wins. Stepping out cancels its
    /// reading (it starts over when someone steps in again); a room that gains or loses a voter keeps the share it has
    /// read and goes on at the new pace. The party may have split up (分头行动), so voters for one room can stand in
    /// different rooms' doors; the first one's door is the one the party takes. The host ticks it (LanWorld) and sends
    /// the state to the guests.
    public sealed class MazeVote
    {
        public const float Alone = 5f, Pair = 6f, PerExtra = 1.5f, Shortest = 2f;
        public const int Slots = 8;

        /// Seconds a room reads with this many voters for it.
        public static float Seconds(int voters) => voters <= 0 ? float.PositiveInfinity : voters == 1 ? Alone : Mathf.Max(Shortest, Pair - PerExtra * (voters - 1));

        /// Per slot: the room voted for, the door taken to it (CampaignState.MazeSide) and the room that door is in,
        /// how far it has read (0–1) and how many stand for it.
        public readonly string[] Target = new string[Slots], From = new string[Slots];
        public readonly int[] Side = new int[Slots];
        public readonly float[] Progress = new float[Slots];
        public readonly int[] Voters = new int[Slots];
        /// Per seat: the slot it votes for (-1: none), its own door's side and the room that door is in (null: the party's).
        public readonly int[] BySeat = { -1, -1, -1, -1 }, SeatSide = new int[4];
        public readonly string[] SeatFrom = new string[4];
        /// The party is about to go: a room has this little left to read.
        public const float GoTime = .45f;
        public bool Going
        {
            get { for (int i = 0; i < Slots; i++) if (Voters[i] > 0 && Left(i) <= GoTime) return true; return false; }
        }
        /// This seat votes now.
        public bool Votes(int seat) => seat >= 0 && seat < 4 && BySeat[seat] >= 0 && Voters[BySeat[seat]] > 0;

        public bool Any
        {
            get { foreach (int n in Voters) if (n > 0) return true; return false; }
        }

        /// One voter: the room it votes for, by which door, standing in which room.
        public readonly struct Ballot
        {
            public readonly string target, from; public readonly int side, seat;
            public Ballot(string target, int side, string from, int seat = -1) { this.target = target; this.side = side; this.from = from; this.seat = seat; }
        }

        /// Advance every room by `dt` with these voters. Returns the slot that finished, or -1: when two finish in the
        /// same frame, the one further past its line.
        public int Tick(IReadOnlyList<Ballot> ballots, float dt)
        {
            var count = new Dictionary<string, int>();
            foreach (var b in ballots) count[b.target] = (count.TryGetValue(b.target, out int n) ? n : 0) + 1;
            for (int i = 0; i < Slots; i++)
                if (Target[i] != null && !count.ContainsKey(Target[i])) { Target[i] = From[i] = null; Progress[i] = 0f; Voters[i] = 0; }
            foreach (var b in ballots)
            {
                if (System.Array.IndexOf(Target, b.target) >= 0) continue;
                int free = System.Array.IndexOf(Target, null);
                if (free < 0) continue;
                Target[free] = b.target; Side[free] = b.side; From[free] = b.from; Progress[free] = 0f;
            }
            for (int seat = 0; seat < BySeat.Length; seat++) BySeat[seat] = -1;
            foreach (var b in ballots) if (b.seat >= 0 && b.seat < BySeat.Length) { BySeat[b.seat] = SlotOf(b.target); SeatSide[b.seat] = b.side; SeatFrom[b.seat] = b.from; }
            int won = -1; float best = 0f;
            for (int i = 0; i < Slots; i++)
            {
                if (Target[i] == null) { Voters[i] = 0; continue; }
                Voters[i] = count[Target[i]];
                Progress[i] += dt / Seconds(Voters[i]);
                if (Progress[i] >= 1f && Progress[i] > best) { best = Progress[i]; won = i; }
            }
            return won;
        }

        /// Voters by door of one room (up, right, down, left): the test's short form, each door's neighbour named by its side.
        public int Tick(int[] bySide, float dt)
        {
            var ballots = new List<Ballot>();
            for (int side = 0; side < bySide.Length; side++)
                for (int k = 0; k < bySide[side]; k++) ballots.Add(new Ballot(side.ToString(), side, null));
            return Tick(ballots, dt);
        }

        public void Clear()
        {
            for (int i = 0; i < Slots; i++) { Target[i] = From[i] = null; Side[i] = 0; Progress[i] = 0f; Voters[i] = 0; }
            for (int seat = 0; seat < BySeat.Length; seat++) BySeat[seat] = -1;
        }

        /// The slot voting for this room, or -1.
        public int SlotOf(string target) => target == null ? -1 : System.Array.IndexOf(Target, target);

        /// Seconds left on a slot at its current pace.
        public float Left(int slot) => Voters[slot] <= 0 ? 0f : (1f - Progress[slot]) * Seconds(Voters[slot]);
    }
}
