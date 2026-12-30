using System;
using UnityEngine;

namespace ScholayGame
{
    /// A 趣味房's play (第 7 阶段 7f), built on every machine from the seed. The one player or the co-op host judges and
    /// pays; guests show the host's word (room.fun), and their E reaches the host as input (RoomProp), their K too (the
    /// host plays every seat's hero). Each hero plays for itself and gets its own (联机时每人拿自己的): 经费 into its own
    /// purse, gear on the floor only it can take. No words while playing (第五张清单, 12-19): no line at the top; the prompt
    /// over a hero is a key cap with icons and numbers (PromptArt); what happened shows over the hero it happened to as
    /// light and sound, on every machine (Outcome), with 经费 as the funds icon and a number.
    public abstract class FunPlay : MonoBehaviour
    {
        internal static FunPlay Current { get; private set; }

        protected LevelDirector level;
        internal string Cell { get; private set; }
        internal int Chapter { get; private set; }
        internal FunKind Kind { get; private set; }
        protected uint seed;
        /// The host has news for the guests (sent at once, else once a second).
        protected bool dirty = true;
        float shareIn;

        internal const int Seats = 4;
        /// What happened to a seat's hero, shown on every machine by light and sound (the judge's word; no text).
        internal enum Outcome
        {
            None,
            /// the purse is short: a red funds icon, the denied sound
            Broke,
            /// it cannot be done (nothing to put on a clamp …): the denied sound
            Nope,
            /// a go came to nothing (a blank card, a fish gone, a cross that failed): the denied sound
            Miss,
            /// a win (the star, the jackpot, a cross): the treasure burst, the bounty sound
            Win,
            /// 经费 in (n): the funds icon and +n, the pickup sound
            Funds,
            /// a piece laid for it: the pickup sound
            Piece,
            /// HP or max HP paid (n): the hurt sound
            Blood,
            /// a lever or a line moved: a click
            Click,
        }
        // what happened over each seat's hero: the judge's word, shown on every machine
        readonly int[] saidWhat = new int[Seats], saidN = new int[Seats];
        readonly int[] saidCount = new int[Seats], shownCount = new int[Seats];

        internal static FunPlay Attach(LevelDirector level, string cell, FunKind kind, uint seed, int chapter)
        {
            var go = new GameObject("Fun room " + FunRooms.Key(kind));
            FunPlay r = kind switch
            {
                FunKind.Fish => go.AddComponent<FunFishing>(),
                FunKind.Skinner => go.AddComponent<FunSkinner>(),
                FunKind.Table => go.AddComponent<FunTable>(),
                FunKind.Trolley => go.AddComponent<FunTrolley>(),
                FunKind.Counter => go.AddComponent<FunCounter>(),
                FunKind.Mendel => go.AddComponent<FunMendel>(),
                _ => null,
            };
            if (!r) { Destroy(go); return null; }
            r.level = level; r.Cell = cell ?? ""; r.Kind = kind; r.seed = seed; r.Chapter = Mathf.Clamp(chapter, 1, 6);
            Current = r;
            r.Build();
            Debug.Log($"[Rooms] fun room {r.Cell}: {FunRooms.Name(kind, r.Chapter)} ({FunRooms.Key(kind)}), gear {FunRooms.GearId(r.Chapter, kind) ?? "none"}");
            return r;
        }

        protected abstract void Build();

        // ---------------------------------------------------------------- the painted rooms
        // Each play has a room painted whole (FunRooms.RoomOf; outputs/2026-12-20-趣味房整间/说明.md): what stands in it is the
        // painting's, and what changes is a patch of the painting laid over it, its box in the painting's pixels.
        /// Over the backdrop and under the floor and everyone on it (DoorPaint); a thing on the wall, and what lies over it.
        protected const int PieceOrder = -39, OnWallOrder = -38;
        /// Over the painted floor, under the shadows and what lies on it.
        protected const int FloorPieceOrder = -35;
        /// The row by the wall, where a hero stands at what is painted there.
        protected static float WallDepth => DepthBody.MaxDepth - .5f;
        protected static float PaintX(float px) => LevelDirector.RoomMinX + px / 100f;
        protected static float PaintY(float py) => PaintedRoom.RoomTop - py / 100f;
        /// The depth of the floor at a row of the painting.
        protected static float PaintDepth(float py) => DepthBody.DepthAt(PaintY(py));

        /// The patch `id` of the play's room, over its box.
        protected SpriteRenderer Piece(string id, int x0, int y0, int x1, int y1, int order = PieceOrder) =>
            DoorPaint.Stretch(transform, id, $"room-{FunRooms.RoomOf(Kind, Chapter)}-{id}", x0, y0, x1, y1, order, -.1f);

        /// The room's keeper standing by the wall at painted column `px`.
        protected GameObject Keeper(string npc, float px)
        {
            var keeper = level ? level.SpawnNpc(npc, PaintX(px), DepthBody.MaxDepth - .35f, Resident.None) : null;
            if (keeper) keeper.transform.SetParent(transform, true);
            return keeper;
        }

        protected virtual void OnDestroy() { if (Current == this) Current = null; }

        /// This machine judges (solo, or the co-op host).
        internal static bool Judges => !LanSession.Active || LanSession.IsHost;
        internal static int SeatOf(PlayerController hero) => ChestRoom.SeatOf(hero);
        /// What happened over seat `seat`'s hero last, and its number (checks).
        internal Outcome SaidTo(int seat) => seat >= 0 && seat < Seats ? (Outcome)saidWhat[seat] : Outcome.None;
        internal int SaidN(int seat) => seat >= 0 && seat < Seats ? saidN[seat] : 0;
        internal static int MySeat => ChestRoom.MySeat;
        protected static int Bit(int seat) => 1 << Mathf.Clamp(seat, 0, 7);

        /// Plays here: the one player (not a computer teammate) or a co-op seat's hero, alive.
        protected bool Plays(PlayerController hero) =>
            hero && hero.IsAlive && (LanSession.Active ? hero.LanSeat >= 0 : level && hero == level.Player);

        protected float Seed01(string salt) => (FunRooms.Mix(seed + ":" + Chapter + ":" + Cell + ":" + salt) >> 8) / (float)0x1000000;

        // ---------------------------------------------------------------- 经费 and gear (the judge)
        /// Takes `funds` from the hero's purse; false (and shows it over it) when it has not that much.
        protected bool Pay(PlayerController hero, int funds)
        {
            if (funds <= 0) return true;
            var run = RunState.For(hero);
            if (run == null || !run.Spend(funds)) { Say(SeatOf(hero), Outcome.Broke); return false; }
            Saved();
            return true;
        }

        protected void Earn(PlayerController hero, int funds)
        {
            if (funds <= 0) return;
            RunState.For(hero)?.AddCurrency(funds);
            Saved();
        }

        /// What the room's line in gear.json gives the hero for `outcome` (GearFun; once a run per room and hero), laid
        /// at (x, depth) for it alone. Returns how many pieces.
        protected int RoomGear(PlayerController hero, string outcome, float x, float depth) =>
            level ? level.FunGear(hero, FunRooms.GearId(Chapter, Kind), outcome, x, depth) : 0;

        /// A purse changed: saved now (co-op: the voyage, sent out), as the shop and the gear floor do.
        protected static void Saved()
        {
            if (!LanSession.Active) CampaignState.Current?.Save();
            else if (LanSession.IsHost) LanProgress.GearChanged();
        }

        // ---------------------------------------------------------------- what happened, over the heroes
        /// The judge: `what` happened to seat `seat`'s hero (n: its number), shown on every machine.
        private protected void Say(int seat, Outcome what, int n = 0)
        {
            if (seat < 0 || seat >= Seats || what == Outcome.None) return;
            PlayRecorder.Fun(level, seat, FunRooms.Name(Kind, Chapter), what.ToString(), n);
            saidWhat[seat] = (int)what; saidN[seat] = n; saidCount[seat]++;
            dirty = true;
        }

        /// Where seat `seat`'s hero is drawn on this machine (x, depth), if it is in the room.
        internal bool SeatSpot(int seat, out Vector2 at)
        {
            at = default;
            if (!LanSession.Active)
            {
                var p = level ? level.Player : null;
                if (!p || seat != 0) return false;
                at = new Vector2(p.X, p.Depth);
                return true;
            }
            var hero = LanWorld.ForSeat(seat);
            if (hero) { at = new Vector2(hero.X, hero.Depth); return true; }
            return LanWorld.TryShownSeat(seat, out at);
        }

        void ShowWords()
        {
            for (int seat = 0; seat < Seats; seat++)
            {
                if (shownCount[seat] == saidCount[seat]) continue;
                shownCount[seat] = saidCount[seat];
                if (!SeatSpot(seat, out var at)) continue;
                var what = (Outcome)saidWhat[seat];
                int n = saidN[seat];
                var over = new Vector3(at.x, DepthBody.ScreenY(at.y) + 2.3f * DepthBody.Scale(at.y), 0f);
                switch (what)
                {
                    case Outcome.Broke:
                        DamageNumbers.Icon(over, PromptArt.FundsSprite, null, new Color(1f, .35f, .3f), Color.white);
                        GameAudio.Play(GameAudio.Cue.Denied);
                        break;
                    case Outcome.Nope:
                    case Outcome.Miss:
                        GameAudio.Play(GameAudio.Cue.Denied);
                        break;
                    case Outcome.Win:
                        FxClip.Play("treasure-burst", over + Vector3.down * .6f, RoomArt.Order(at.y) + 30, width: 1.6f);
                        GameAudio.Play(GameAudio.Cue.Bounty);
                        break;
                    case Outcome.Funds:
                        DamageNumbers.Icon(over, PromptArt.FundsSprite, "+" + n, Color.white, new Color32(255, 214, 110, 255));
                        GameAudio.Play(GameAudio.Cue.Pickup);
                        break;
                    case Outcome.Piece:
                        GameAudio.Play(GameAudio.Cue.Pickup);
                        break;
                    case Outcome.Blood:
                        GameAudio.Play(GameAudio.Cue.Hurt);
                        break;
                    case Outcome.Click:
                        GameAudio.Play(GameAudio.Cue.Click);
                        break;
                }
                Showed(seat, what, n, at);
            }
        }

        /// Every machine, once a thing happened to seat `seat`'s hero (at its x, depth): the room's own light on its props.
        private protected virtual void Showed(int seat, Outcome what, int n, Vector2 at) { }

        // ---------------------------------------------------------------- every frame
        protected virtual void Update()
        {
            ShowWords();
            Share();
        }

        // ---------------------------------------------------------------- co-op
        /// What every note carries: the room it is about and the words over the heroes. Each room's note adds its own.
        [Serializable]
        internal class FunNote
        {
            public int epoch;
            public string cell, kind;
            public int[] saidWhat, saidN, saidCount;
        }

        /// The host: this room's note (FunNote with the room's own fields).
        private protected abstract FunNote Note();
        /// A guest: the room's own fields of the host's note (`json` is the whole note).
        private protected abstract void Read(string json);

        void Share()
        {
            if (!LanSession.Active || !LanSession.IsHost) return;
            if ((shareIn -= Time.unscaledDeltaTime) > 0f && !dirty) return;
            shareIn = 1f; dirty = false;
            var n = Note();
            n.epoch = LanSession.RoomEpoch; n.cell = Cell; n.kind = FunRooms.Key(Kind);
            n.saidWhat = (int[])saidWhat.Clone(); n.saidN = (int[])saidN.Clone(); n.saidCount = (int[])saidCount.Clone();
            LanWorld.ShareRoom("room.fun", JsonUtility.ToJson(n));
        }

        internal static void Receive(string json)
        {
            var r = Current;
            if (!r || !LanSession.Active || LanSession.IsHost) return;
            var n = JsonUtility.FromJson<FunNote>(json);
            if (n == null || n.epoch != LanSession.RoomEpoch || n.cell != r.Cell || n.kind != FunRooms.Key(r.Kind)) return;
            if (n.saidWhat != null && n.saidCount != null && n.saidN != null && n.saidWhat.Length == Seats && n.saidCount.Length == Seats && n.saidN.Length == Seats)
            {
                Array.Copy(n.saidWhat, r.saidWhat, Seats); Array.Copy(n.saidN, r.saidN, Seats);
                for (int i = 0; i < Seats; i++)
                {
                    if (r.saidCount[i] == 0 && r.shownCount[i] == 0 && n.saidCount[i] > 0 && r.firstNote) r.shownCount[i] = n.saidCount[i];   // joined late: old outcomes stay unshown
                    r.saidCount[i] = n.saidCount[i];
                }
            }
            r.firstNote = false;
            r.Read(json);
        }

        bool firstNote = true;
    }
}
