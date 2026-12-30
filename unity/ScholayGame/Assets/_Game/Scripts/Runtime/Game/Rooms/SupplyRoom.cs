using System;
using UnityEngine;

namespace ScholayGame
{
    /// 补给房 (策划稿: 不打架，回血；喝对浓度的才回血，太浓反而扣血——渗透压；房间线问题 3 的建议): three bottles, pale,
    /// middling and dark. The middling one is as strong as blood (等渗) and heals the most; the pale one a little; the
    /// dark one is too strong and takes some (never the last point). Each hero drinks each bottle once; a heal at full
    /// health keeps the bottle for later. Which bottle stands where is the room's dice. The backdrop by chapter: 医务室
    /// (the medicine cabinet), 饮水机, 圣水池 (房间线问题 2 的建议).
    /// Dealt from the bag, one a chapter, in the half of the way away from the entry (「补」 on the scope, a bottle;
    /// 第一百三十五段); the developer panel puts one in any room (DevApi supply). Who drank what is kept in the save
    /// (CampaignState.mazeBottles): walking out and back in brings no fresh bottles and loses none. The one player or the
    /// co-op host judges; guests show (room.supply).
    public sealed class SupplyRoom : MonoBehaviour
    {
        /// Heal (or loss) as a share of full health: pale, middling, dark.
        internal static float HealPale = .15f, HealMid = .4f, HurtDark = .1f;

        internal static SupplyRoom Current { get; private set; }
        internal static readonly string[] BottleArt = { "room-potion-pale", "room-potion-medium", "room-potion-dark" };
        static readonly string[] BottleName = { "浅色", "中间", "深色" };

        LevelDirector level;
        internal string Cell { get; private set; }
        /// Which bottle (0 pale, 1 middling, 2 dark) stands in each of the three places, left to right.
        internal readonly int[] placed = new int[3];
        /// Each bottle: the seats that drank it (bit per seat).
        internal readonly int[] drank = new int[3];
        readonly SupplyBottle[] bottles = new SupplyBottle[3];
        SpriteRenderer backdrop, extra;
        string backdropArt;
        float frameClock;
        float shareIn;
        bool dirty = true;
        string notice;
        float noticeLeft;

        internal float Depth { get; private set; }

        internal static SupplyRoom Attach(LevelDirector level, string cell, uint seed, int chapter)
        {
            var r = new GameObject("Supply room").AddComponent<SupplyRoom>();
            r.level = level; r.Cell = cell ?? "";
            Current = r;
            r.Depth = DepthBody.Stretch(2.0f);
            uint h = ChallengeRules.Hash(seed + ":" + chapter + ":" + r.Cell + ":supply");
            for (int i = 0; i < 3; i++) r.placed[i] = i;
            for (int i = 2; i > 0; i--) { int j = (int)(h % (uint)(i + 1)); h = h / 5u + 0x51u * (uint)i; (r.placed[i], r.placed[j]) = (r.placed[j], r.placed[i]); }
            var kept = CampaignState.Current?.BottlesDrank(r.Cell);   // back in the room: what was drunk stays drunk
            if (kept != null) Array.Copy(kept, r.drank, 3);
            r.Build(chapter);
            Debug.Log($"[Rooms] supply room {r.Cell}: bottles {r.placed[0]}{r.placed[1]}{r.placed[2]} (0 pale, 1 middling, 2 dark)");
            return r;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        void Build(int chapter)
        {
            float x = LevelDirector.MidX;
            backdropArt = chapter switch
            {
                1 or 3 => "room-c1-medicine-cabinet-on",
                6 => "room-c6-holy-font-on",
                _ => "room-c4-water-dispenser",
            };
            // beside the bottles, not behind them: the middle of the wall is the up door's
            backdrop = RoomArt.Stand(transform, "Supply " + backdropArt, backdropArt, x + 3.4f, Depth + .9f);
            if (chapter == 1 || chapter == 3)
            {
                extra = RoomArt.Stand(transform, "Supply bed", "room-c1-infirmary-bed", x - 3.4f, Depth + .7f);
                RoomArt.Stand(transform, "Supply screen", "room-c1-infirmary-screen", x - 5.4f, Depth + .9f);
            }
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("Supply bottle " + i);
                go.transform.SetParent(transform);
                var b = go.AddComponent<SupplyBottle>();
                b.owner = this; b.place = i;
                b.x = x + (i - 1) * 1.3f; b.depth = Depth; b.reachX = .6f; b.reachDepth = .75f;
                b.art = RoomArt.Stand(go.transform, "art", BottleArt[placed[i]], b.x, b.depth);
                bottles[i] = b;
            }
        }

        static int Bit(int seat) => 1 << Mathf.Clamp(seat, 0, 7);
        internal bool Drank(int bottle, int seat) => (drank[bottle] & Bit(seat)) != 0;
        /// Where bottle `bottle` (0 pale, 1 middling, 2 dark) stands.
        internal Vector2 Spot(int bottle)
        {
            for (int i = 0; i < 3; i++) if (placed[i] == bottle && bottles[i]) return new Vector2(bottles[i].x, bottles[i].depth);
            return default;
        }

        internal string Hint(int place, PlayerController hero)
        {
            int bottle = placed[place], seat = ChestRoom.SeatOf(hero);
            return Drank(bottle, seat) ? "这瓶你喝过了" : "E 喝这瓶";
        }

        /// A hero drank the bottle at `place` (the judge). The heal at full health keeps the bottle.
        internal bool Drink(int place, PlayerController hero)
        {
            if (!hero || !hero.IsAlive || (LanSession.Active && !LanSession.IsHost)) return false;
            int bottle = placed[place], seat = ChestRoom.SeatOf(hero);
            if (Drank(bottle, seat)) return false;
            var over = hero.Center + Vector3.up * (1.2f * DepthBody.Scale(hero.Depth));
            if (bottle == 2)
            {
                int take = Mathf.CeilToInt(hero.maxHp * HurtDark);
                hero.GearLoseHp(take);
                DamageNumbers.Word(over, "-" + take, new Color32(196, 120, 255, 255));   // the number only (no text in play)
                FxClip.Play("acid-splash", hero.Center, DepthBody.Order(hero.Depth) + 9, width: 1.1f, share: true);
                GameAudio.Play(GameAudio.Cue.Hurt);
            }
            else
            {
                float share = bottle == 1 ? HealMid : HealPale;
                if (!hero.HealFraction(share))
                {
                    if (hero == (level ? level.Player : null)) { Notice("血是满的，这瓶先留着"); Wobble(place); GameAudio.Play(GameAudio.Cue.Denied); }
                    return true;   // E did something: the bottle shook it off
                }
                GameAudio.Play(GameAudio.Cue.Potion);   // the heal's own sparkle says how much (no words in play)
            }
            drank[bottle] |= Bit(seat);
            dirty = true;
            Keep();
            Debug.Log($"[Rooms] supply room: seat {seat} drank the {BottleName[bottle]} bottle, HP {hero.Hp}/{hero.maxHp}");
            return true;
        }

        /// What it would have said, for the checks only: nothing is written on screen in play (the lead, 12-18).
        void Notice(string words) { notice = words; noticeLeft = 2.5f; }

        readonly float[] wobble = new float[3];
        /// A bottle that will not be drunk now shakes for a moment.
        void Wobble(int place) { if (place >= 0 && place < 3) wobble[place] = .45f; }

        /// Into the save at once (the one player, the co-op host's voyage): quitting in the room brings no fresh bottles.
        void Keep()
        {
            var s = CampaignState.Current;
            if (s == null) return;
            s.NoteBottles(Cell, drank);
            if (LanSession.Active) LanProgress.MazeChanged();
            else s.Save();
        }

        void Update()
        {
            if (noticeLeft > 0f) noticeLeft -= Time.deltaTime;
            if (backdropArt == "room-c4-water-dispenser")
            {   // the water jug bubbles: three pictures in turn
                frameClock += Time.deltaTime;
                int f = Mathf.FloorToInt(frameClock / .22f) % 3;
                RoomArt.Show(backdrop, f == 0 ? "room-c4-water-dispenser" : f == 1 ? "room-c4-water-dispenser-a" : "room-c4-water-dispenser-b", Depth + .9f);
            }
            int me = ChestRoom.MySeat;
            for (int i = 0; i < 3; i++)
            {
                if (!bottles[i] || !bottles[i].art) continue;
                bottles[i].art.color = Drank(placed[i], me) ? new Color(1f, 1f, 1f, .35f) : Color.white;
                if (wobble[i] > 0f) wobble[i] = Mathf.Max(0f, wobble[i] - Time.deltaTime);
                bottles[i].art.transform.localEulerAngles = new Vector3(0f, 0f, wobble[i] > 0f ? 9f * Mathf.Sin(wobble[i] * 40f) * wobble[i] / .45f : 0f);
            }
            Share();
        }


        // ---------------------------------------------------------------- co-op
        [Serializable]
        internal sealed class Note
        {
            public int epoch;
            public string cell;
            public int[] placed, drank;
        }

        void Share()
        {
            if (!LanSession.Active || !LanSession.IsHost) return;
            if ((shareIn -= Time.unscaledDeltaTime) > 0f && !dirty) return;
            shareIn = 1f; dirty = false;
            LanWorld.ShareRoom("room.supply", JsonUtility.ToJson(new Note
            {
                epoch = LanSession.RoomEpoch, cell = Cell, placed = (int[])placed.Clone(), drank = (int[])drank.Clone(),
            }));
        }

        internal static void Receive(string json)
        {
            var r = Current;
            if (!r || !LanSession.Active || LanSession.IsHost) return;
            var n = JsonUtility.FromJson<Note>(json);
            if (n == null || n.epoch != LanSession.RoomEpoch || n.cell != r.Cell || n.drank == null || n.drank.Length != 3) return;
            Array.Copy(n.drank, r.drank, 3);
            if (n.placed != null && n.placed.Length == 3) Array.Copy(n.placed, r.placed, 3);
        }
    }

    /// One bottle: E drinks it.
    internal sealed class SupplyBottle : RoomProp
    {
        internal override bool Wordless => true;   // the key cap, or nothing (no text in play)
        internal SupplyRoom owner;
        internal int place;
        internal SpriteRenderer art;

        internal override string Hint(Vector2 at, PlayerController hero) => owner ? owner.Hint(place, hero) : null;
        internal override bool Use(Vector2 at, PlayerController hero) => owner && owner.Drink(place, hero);
    }
}
