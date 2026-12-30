using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 第 3 章 水位 (方案第四节第 5 条; 总台 12-22: 「漫地」). A challenge room (挑) of chapter 3 entered for the first time
    /// floods: water creeps in over the floor from the lower edge and its front reaches the old red tide mark at the foot
    /// of the wall after Par seconds on the challenge's own clock (from the first wave). The room has its two doors
    /// standing from the moment the party walks in (MazeTriggerRoom). Cleared before the front is at the mark: the gate
    /// opens (that door) and the water runs out by it; too late: nothing changes and the water sinks slowly (只开不关).
    /// No vote, no number, no words: the water is the clock. A room without such a pair of doors does not flood.
    /// This class is the clock and its sync; World/FloodWater draws it from Here / Progress / Now / EndedAt / DoorTo.
    /// The host (or the single player) runs it; guests get "maze.flood".
    internal sealed class MazeFlood : MonoBehaviour
    {
        internal const int Chapter = 3;
        /// The time for two waves (with elites); a room of more waves gets its share.
        internal const float ParSeconds = 75f;
        internal static float Par(int waves) => ParSeconds * Mathf.Max(1, waves) / 2f;
        /// How long the water takes to go once the room is clear.
        internal const float DrainSeconds = 2f;

        internal enum Phase { None, Rising, Drained, Flooded }

        /// This room floods (its tide mark shows), and where it stands.
        internal static Phase Now { get; private set; }
        internal static bool Here => Now != Phase.None;
        /// 0: dry; 1: the front is at the tide mark. Stays where it was once the room is clear.
        internal static float Progress => Now == Phase.Rising ? Mathf.Clamp01(progress + (Time.time - progressAt) * rate) : progress;
        /// Time.time when the room was cleared (Drained / Flooded).
        internal static float EndedAt { get; private set; }
        /// The room behind the door the outcome moves (the gate that opened, or the door that shut); "" before.
        internal static string DoorTo { get; private set; } = "";
        internal static string Cell { get; private set; } = "";
        /// 0 up, 1 right, 2 down, 3 left of DoorTo from this room; -1 none.
        internal static int DoorSide
        {
            get
            {
                if (DoorTo == "" || Cell == "") return -1;
                var (r, c) = MazeDeal.Parse(Cell); var (r2, c2) = MazeDeal.Parse(DoorTo);
                return r2 < r ? 0 : c2 > c ? 1 : r2 > r ? 2 : 3;
            }
        }

        static float progress, progressAt, rate;
        static float par = ParSeconds, startedAt;
        static MazeFlood ticker;
        float nextSend;

        [Serializable] sealed class FloodData { public int epoch; public string cell = ""; public int phase; public float progress, rate; public string door = ""; }

        static bool Runs => !LanSession.Active || LanSession.IsHost;

        static void Reset()
        {
            Now = Phase.None; progress = 0; rate = 0; DoorTo = ""; Cell = ""; EndedAt = 0;
            if (ticker) Destroy(ticker);
            ticker = null;
        }

        /// A guest built another room.
        internal static void RoomLoaded() { if (!Runs) Reset(); }

        /// A room was built (host / single player): a first-time challenge room of chapter 3 with a pair of doors floods.
        internal static void RoomBuilt(LevelDirector level)
        {
            Reset();
            if (!Runs || !level || !level.CampaignMode || LanMenu.CampPractice != null) return;
            var s = CampaignState.Current;
            if (!s.UsesMaze || s.mazeInterlude || s.chapter != Chapter || level.Node.cell == null || level.Node.revisit) return;
            if (s.MazeCode(s.MazeCell) != "挑") return;
            Start(level, s, ParSeconds);
        }

        static bool Start(LevelDirector level, CampaignState s, float seconds)
        {
            if (!MazeTriggerRoom.Armed(s) && !MazeTriggerRoom.Arm(level)) return false;
            Now = Phase.Rising; Cell = s.MazeCell; par = seconds; startedAt = Time.time;
            progress = 0; progressAt = Time.time; rate = 0;
            ticker = level.gameObject.AddComponent<MazeFlood>();
            Debug.Log($"[Maze] flood: {Cell} floods in {par:0.#} s on the challenge's clock");
            return true;
        }

        void Update()
        {
            if (ticker != this || Now != Phase.Rising || !Runs) return;
            // the challenge room's clock when it has one (from the first wave), else the room's since it loaded
            var challenge = ChallengeRoom.Current;
            bool own = challenge && challenge.Cell == Cell;
            float p = own ? challenge.Elapsed / Par(challenge.Waves) : (Time.time - startedAt) / par;
            float was = progress;
            progress = Mathf.Clamp01(p); 
            rate = Time.deltaTime > 0 ? Mathf.Max(0, (progress - was) / Time.deltaTime) : rate;   // 0 while the clock stands (the ladder in)
            progressAt = Time.time;
            if (LanSession.Active && Time.unscaledTime >= nextSend) { nextSend = Time.unscaledTime + .5f; Send(false); }
        }

        static void Send(bool reliable) =>
            LanSession.Broadcast("maze.flood", JsonUtility.ToJson(new FloodData
            { epoch = LanSession.RoomEpoch, cell = Cell, phase = (int)Now, progress = progress, rate = rate, door = DoorTo }), reliable);

        /// The room was cleared: in time the gate opens, too late the other door shuts.
        internal static void RoomCleared(LevelDirector level)
        {
            if (!Runs || Now != Phase.Rising) return;
            var s = CampaignState.Current;
            if (s.MazeCell != Cell) { Reset(); return; }
            bool made = Progress < 1f;
            progress = Progress; rate = 0;
            string door = s.Layout.planOpen;
            bool noted = MazeTriggerRoom.Resolve(s, made, "drain");
            Now = made ? Phase.Drained : Phase.Flooded; EndedAt = Time.time; DoorTo = noted && made ? door : "";
            Debug.Log($"[Maze] flood: cleared with the water at {progress:P0} → {(made ? "the gate opens" : "nothing changes")} ({(noted ? "noted" : "not armed")})");
            if (LanSession.Active) Send(true);
        }

        /// A guest gets the water's state from the host.
        internal static void Receive(LevelDirector level, string json)
        {
            var d = JsonUtility.FromJson<FloodData>(json);
            if (d == null || !level || d.epoch != LanSession.RoomEpoch) return;
            var was = Now;
            Now = (Phase)d.phase; Cell = d.cell; DoorTo = d.door ?? "";
            progress = d.progress; rate = d.rate; progressAt = Time.time;
            if (was == Phase.Rising && Now is Phase.Drained or Phase.Flooded) EndedAt = Time.time;
        }

        void OnDestroy() { if (ticker == this) ticker = null; }

        /// The dev action and the LAN check: this room floods now, in `seconds` (any chapter, any room with a pair of doors).
        internal static bool DevStart(LevelDirector level, float seconds, out string why)
        {
            var s = CampaignState.Current;
            why = "";
            if (!Runs || !s.UsesMaze) { why = "不在迷宫里或不是主机"; return false; }
            Reset();
            if (!Start(level, s, seconds)) { why = "这间房没有能开的门"; return false; }
            why = $"开 {s.Layout.planOpen}";
            return true;
        }

        /// What the dev page shows.
        internal static string Describe() => $"{Now} {Progress:0.00} door {DoorTo} sound {GameAudio.BedVolume(GameAudio.Cue.FloodRise):0.00}";

        // ---------------------------------------------------------------- the vote is gone (12-22): what the scope still asks
        internal const float VoteSeconds = 8f;
        internal static bool Voting => false;
        internal static IReadOnlyList<string> Targets => Array.Empty<string>();
        internal static string Mine => null;
        internal static float SecondsLeft => 0;
        internal static int VotesFor(string cell) => 0;
        internal static void Cast(string cell) { }
    }
}
