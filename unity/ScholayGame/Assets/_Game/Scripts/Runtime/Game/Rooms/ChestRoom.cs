using System;
using UnityEngine;

namespace ScholayGame
{
    /// 宝箱房的样子 (第 7 阶段 7e；房间线问题 1 的建议，主创定之前照默认做): each 宝箱房 one of three by the seed —
    /// 直接落箱子；先解一个小机关才落（拉杆顺序，或天平配重）；穿过本章的机关房到对面拿（ChestTrap，一章一种）。
    public enum ChestStyle { Plain, Levers, Balance, Trap }

    public static class ChestStyles
    {
        /// Checks (RoomsCheck): every 宝箱房 played as this style while set.
        internal static ChestStyle? DevForce;

        /// The style of the 宝箱房 at `cell` in chapter `chapter` of the run dealt from `seed`. The run's 宝 cells as
        /// dealt (before any change), chapter after chapter in cell order, take the three in turn from a start the seed
        /// picks; a mechanism's turn is levers and balance by turns. A room a maze change made a 宝箱房 takes one by the
        /// seed and its cell alone. Every co-op machine works it out the same.
        internal static ChestStyle Dealt(uint seed, int chapter, string cell)
        {
            uint h = ChallengeRules.Hash(seed + ":chest");
            int turn = -1, before = 0;
            var cells = ChallengeRules.DealtCells(seed, "宝");
            for (int c = 1; c < chapter; c++) if (cells.TryGetValue(c, out var earlier)) before += earlier.Count;
            if (cells.TryGetValue(chapter, out var mine)) { int i = mine.IndexOf(cell); if (i >= 0) turn = before + i; }
            int kind, face;
            if (turn >= 0) { kind = (int)((h % 3 + (uint)turn) % 3); face = (int)(((h >> 9) + (uint)turn / 3) & 1); }
            else { uint k = ChallengeRules.Hash(seed + ":" + chapter + ":" + cell + ":chest"); kind = (int)(k % 3); face = (int)((k >> 5) & 1); }
            return kind == 0 ? ChestStyle.Plain : kind == 1 ? (face == 0 ? ChestStyle.Levers : ChestStyle.Balance) : ChestStyle.Trap;
        }

        /// What the room is played as (the dealt style; checks may force one).
        internal static ChestStyle Of(uint seed, int chapter, string cell) => DevForce ?? Dealt(seed, chapter, cell);

        internal static string Name(ChestStyle s) => s switch
        {
            ChestStyle.Plain => "直接落箱",
            ChestStyle.Levers => "拉杆顺序",
            ChestStyle.Balance => "天平配重",
            _ => "机关房",
        };
    }

    /// A 宝箱房 with a mechanism: the room's crate waits (LevelDirector.RoomHoldsCrate) until the mechanism is solved,
    /// then falls once where the mechanism points. The doors stay open: a party that leaves first leaves the crate
    /// behind (the room counts as cleared, 「一间房只落一次」). The one player or the co-op host judges; guests show
    /// the host's word (room.chest) and their E reaches the host as input.
    public sealed class ChestRoom : MonoBehaviour
    {
        internal static ChestRoom Current { get; private set; }
        internal static bool Judges => !LanSession.Active || LanSession.IsHost;
        internal static int MySeat => LanSession.Active ? Mathf.Max(0, LanSession.LocalSeat) : 0;
        /// The seat a prompt or an E is for: the hero's (the judge), else this machine's (a guest reads only).
        internal static int SeatOf(PlayerController hero) => hero ? Mathf.Max(0, hero.LanSeat) : MySeat;

        internal LevelDirector Level { get; private set; }
        internal string Cell { get; private set; }
        internal ChestStyle Style { get; private set; }
        internal bool Solved { get; private set; }
        /// The mechanism's own dice: the run's seed, the chapter and the cell (every machine rolls the same).
        internal uint Seed { get; private set; }
        internal ChestLevers Levers { get; private set; }
        internal ChestBalance Balance { get; private set; }
        internal ChestTrap Trap { get; private set; }
        /// Crates the mechanism has let fall (the checks want exactly one).
        internal int Released { get; private set; }

        float shareIn;
        bool dirty = true;
        string notice;
        float noticeLeft, resultLeft;

        internal static ChestRoom Attach(LevelDirector level, string cell, ChestStyle style, uint runSeed, int chapter)
        {
            var c = new GameObject("Chest room").AddComponent<ChestRoom>();
            c.Level = level; c.Cell = cell; c.Style = style;
            c.Seed = ChallengeRules.Hash(runSeed + ":" + chapter + ":" + cell + ":mechanism");
            Current = c;
            if (style == ChestStyle.Levers) c.Levers = ChestLevers.Build(c);
            else if (style == ChestStyle.Balance) c.Balance = ChestBalance.Build(c);
            else if (style == ChestStyle.Trap)
                c.Trap = ChestTrap.Build(c, ChestTraps.Of(chapter), ChestTrap.DirFor(CampaignState.Current.mazeEnteredBy, c.Seed));
            Debug.Log($"[Rooms] chest room {cell}: {ChestStyles.Name(style)}");
            return c;
        }

        /// The crate waits for the mechanism (the trap: for a hero at the lock).
        internal bool HoldsCrate => Style != ChestStyle.Plain && !Solved;

        /// A guest: the host laid another trap (another kind for a check, the lock at the other end): lay that one.
        void Relay(TrapKind kind, int dir)
        {
            Trap?.Remove();
            Trap = ChestTrap.Build(this, kind, dir);
        }

        void OnDestroy() { if (Current == this) Current = null; }

        /// The judge: the mechanism is solved; the crate falls at (x, depth), once.
        internal void Solve(float x, float depth)
        {
            if (Solved || !Judges) return;
            Solved = true; dirty = true; resultLeft = 6f;
            GameAudio.Play(GameAudio.Cue.Clear);
            Released++;
            Debug.Log($"[Rooms] chest room {Cell}: solved, the crate falls at {x:0.0},{depth:0.0}");
            if (Level) Level.ReleaseRoomCrate(x, depth, Trap != null ? Trap.CrateSpotOf : null);   // co-op: past a trap's goal
        }

        /// Checks and the campaign autopilot: solved as heroes would (the judge).
        internal void DevSolve() { Levers?.DevSolve(); Balance?.DevSolve(); Trap?.DevSolve(); }

        /// What it would say for a while (this machine), for the checks only: never drawn.
        internal void Notice(string words, float seconds = 3f) { notice = words; noticeLeft = seconds; }
        /// The judge: tell the guests now.
        internal void Changed() => dirty = true;

        void Update()
        {
            float dt = Time.deltaTime;
            if (noticeLeft > 0f) noticeLeft -= dt;
            if (resultLeft > 0f) resultLeft -= dt;
            if (Judges) { Levers?.JudgeTick(dt); Balance?.JudgeTick(); }
            Levers?.Draw();
            Balance?.Draw(dt);
            Trap?.Tick(dt);
            Share();
        }

        // ---------------------------------------------------------------- the room's state in words
        /// The room's state in words, for the checks and the developer panel only: nothing is written on screen in play
        /// (the lead, 12-18). Players read the lamps, the balance and the trap's own pictures; the crate falling with
        /// the clear sound says it is solved.
        internal string StatusLine(out Color color)
        {
            color = new Color32(255, 236, 190, 255);
            if (Solved)
            {
                if (resultLeft <= 0f) return null;
                color = new Color32(150, 240, 170, 255);
                return Style switch
                {
                    ChestStyle.Levers => "宝箱房 · 电路接通，箱子落下来了",
                    ChestStyle.Balance => "宝箱房 · 天平平了，箱子落下来了",
                    _ => Trap?.SolvedLine,
                };
            }
            return Style switch
            {
                ChestStyle.Levers => "宝箱房 · 看灯亮的顺序，照着扳三根拉杆，箱子才会落下",
                ChestStyle.Balance => $"宝箱房 · 往右边秤盘放配重，把天平配平{Balance?.TiltWords()}",
                ChestStyle.Trap => Trap?.Line,
                _ => null,
            };
        }

        internal string NoticeLine => noticeLeft > 0f && !string.IsNullOrEmpty(notice) ? notice : null;


        // ---------------------------------------------------------------- co-op: the host's word, the guests' copy
        [Serializable]
        internal sealed class Note
        {
            public int epoch;
            public string cell;
            public int style;
            public bool solved;
            // 拉杆
            public int[] order;
            public int done, showing, wrong, wrongAt;
            // 天平
            public int target;
            public int[] where, carrier, pan;
            public float[] wx, wd;
            // 机关房
            public int kind, dir;
            public float clock;
            public int[] mirrors, hits, lost;
        }

        void Share()
        {
            if (!LanSession.Active || !LanSession.IsHost) return;
            if ((shareIn -= Time.unscaledDeltaTime) > 0f && !dirty) return;
            shareIn = 1f;
            dirty = false;
            var n = new Note { epoch = LanSession.RoomEpoch, cell = Cell, style = (int)Style, solved = Solved };
            Levers?.Write(n);
            Balance?.Write(n);
            Trap?.WriteAll(n);
            LanWorld.ShareRoom("room.chest", JsonUtility.ToJson(n));
        }

        /// A guest: the host's word about the room's mechanism.
        internal static void Receive(string json)
        {
            var c = Current;
            if (!c || Judges) return;
            var n = JsonUtility.FromJson<Note>(json);
            if (n == null || n.epoch != LanSession.RoomEpoch || n.cell != c.Cell || n.style != (int)c.Style) return;
            if (n.solved && !c.Solved) { c.Solved = true; c.resultLeft = 6f; GameAudio.Play(GameAudio.Cue.Clear); }
            c.Levers?.Read(n);
            c.Balance?.Read(n);
            if (c.Trap != null && n.dir != 0 && (n.dir != c.Trap.Dir || n.kind != (int)c.Trap.Kind)) c.Relay((TrapKind)n.kind, n.dir);
            c.Trap?.ReadAll(n);
        }
    }
}
