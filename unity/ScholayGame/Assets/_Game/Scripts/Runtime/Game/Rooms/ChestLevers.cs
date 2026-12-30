using UnityEngine;

namespace ScholayGame
{
    /// 拉杆顺序 (策划稿: 拉杆顺序就是接通一条电路；房间线问题 3: 三根地面拉杆，灯先按顺序闪一遍，照着扳；扳错全部弹回、冒火花，
    /// 不扣血): three floor levers in a row and the lock at the end of it. While none is pulled, the levers' lamps light
    /// one after another, over and over: the order. Pull them in that order (E) and the circuit closes: the lock's lamp
    /// lights and the crate falls before it. A wrong one throws them all back with a spark; no harm done.
    internal sealed class ChestLevers
    {
        internal const int Count = 3;
        /// The demonstration: each lamp on this long, this gap between, and this pause before it starts again.
        internal static float ShowOn = .55f, ShowGap = .2f, ShowPause = 2.4f, AfterWrong = 1.1f;

        readonly ChestRoom room;
        /// The order the levers go in (lever indices, left to right 0..2).
        internal readonly int[] order = new int[Count];
        /// How many are pulled right so far, the lever the demonstration lights now (-1 none), wrong pulls so far and
        /// the last one's lever.
        internal int done, showing = -1, wrong, wrongAt = -1;
        float clock = -1.2f;   // the judge: time into the demonstration (it waits while negative)
        int sparked;           // wrong pulls this machine has sparked for
        readonly ChestLever[] levers = new ChestLever[Count];
        SpriteRenderer lockArt;
        internal float LockX { get; private set; }
        internal float Depth { get; private set; }

        internal static ChestLevers Build(ChestRoom room)
        {
            var l = new ChestLevers(room);
            l.Depth = DepthBody.Stretch(1.5f);
            // the order: a shuffle of the three by the room's dice
            for (int i = 0; i < Count; i++) l.order[i] = i;
            uint h = room.Seed;
            for (int i = Count - 1; i > 0; i--) { int j = (int)(h % (uint)(i + 1)); h = h / 7u + 0x9E37u * (uint)i; (l.order[i], l.order[j]) = (l.order[j], l.order[i]); }
            var parent = room.transform;
            for (int i = 0; i < Count; i++)
            {
                float x = LevelDirector.MidX + (i - 1) * 2.6f;
                var go = new GameObject("Chest lever " + i);
                go.transform.SetParent(parent);
                var lever = go.AddComponent<ChestLever>();
                lever.owner = l; lever.index = i; lever.x = x; lever.depth = l.Depth; lever.reachX = .9f; lever.reachDepth = .8f;
                lever.art = RoomArt.Stand(go.transform, "art", "room-floor-lever-left", x, l.Depth);
                l.levers[i] = lever;
            }
            l.LockX = LevelDirector.MidX + 5.2f;
            l.lockArt = RoomArt.Stand(parent, "Chest lock", RoomArt.Lock(false), l.LockX, l.Depth);
            return l;
        }

        ChestLevers(ChestRoom room) { this.room = room; }

        bool On(int lever)
        {
            for (int i = 0; i < done; i++) if (order[i] == lever) return true;
            return false;
        }

        /// Where the crate falls: before the lock.
        internal Vector2 CrateSpot => new Vector2(LockX - .3f, Mathf.Max(DepthBody.MinDepth + .4f, Depth - 1.3f));
        internal Vector2 Spot(int lever) => levers[lever] ? new Vector2(levers[lever].x, levers[lever].depth) : default;

        internal string Hint(int lever) => room.Solved || On(lever) ? null : "E 扳拉杆";

        /// A hero pulled `lever` (the judge).
        internal bool Pull(int lever, PlayerController hero)
        {
            if (room.Solved || On(lever) || !ChestRoom.Judges) return false;
            showing = -1;
            if (order[done] == lever)
            {
                done++;
                GameAudio.Play(GameAudio.Cue.Click);
                if (done >= Count) { var at = CrateSpot; room.Solve(at.x, at.y); }
                room.Changed();
                return true;
            }
            wrong++; wrongAt = lever; done = 0; clock = -AfterWrong;
            GameAudio.Play(GameAudio.Cue.Denied);
            room.Notice("顺序不对，拉杆全弹回去了");
            room.Changed();
            return true;
        }

        /// The judge: the demonstration, while none is pulled.
        internal void JudgeTick(float dt)
        {
            int was = showing;
            showing = -1;
            if (!room.Solved && done == 0)
            {
                clock += dt;
                float step = ShowOn + ShowGap, run = Count * step;
                if (clock >= run + ShowPause) clock -= run + ShowPause;
                if (clock >= 0f && clock < run)
                {
                    int i = Mathf.FloorToInt(clock / step);
                    if (clock - i * step < ShowOn) showing = order[Mathf.Clamp(i, 0, Count - 1)];
                }
            }
            if (showing != was) room.Changed();
        }

        /// Every machine: the lamps as the judge has them, a spark for a new wrong pull.
        internal void Draw()
        {
            for (int i = 0; i < Count; i++)
                if (levers[i]) RoomArt.Show(levers[i].art, On(i) || showing == i || room.Solved ? "room-floor-lever-right" : "room-floor-lever-left", Depth);
            RoomArt.Show(lockArt, room.Solved ? RoomArt.Lock(true) : RoomArt.Lock(false), Depth);
            if (sparked == wrong) return;
            sparked = wrong;
            if (wrongAt < 0 || wrongAt >= Count || !levers[wrongAt]) return;
            var lever = levers[wrongAt];
            FxClip.Play("hit-shock", new Vector3(lever.x, DepthBody.ScreenY(Depth) + .5f * DepthBody.Scale(Depth), 0f), RoomArt.Order(Depth) + 6, width: 1.1f);
            if (!ChestRoom.Judges) { room.Notice("顺序不对，拉杆全弹回去了"); GameAudio.Play(GameAudio.Cue.Denied); }   // guests hear it too
        }

        internal void Write(ChestRoom.Note n)
        {
            n.order = (int[])order.Clone(); n.done = done; n.showing = showing; n.wrong = wrong; n.wrongAt = wrongAt;
        }

        internal void Read(ChestRoom.Note n)
        {
            if (n.order != null && n.order.Length == Count) System.Array.Copy(n.order, order, Count);
            done = Mathf.Clamp(n.done, 0, Count); showing = n.showing; wrongAt = n.wrongAt;
            if (n.wrong < wrong) sparked = n.wrong;   // a host that started again
            wrong = n.wrong;
        }

        /// Checks: pull the levers in the right order (the judge), as heroes would.
        internal void DevSolve() { while (!room.Solved && done < Count) Pull(order[done], null); }
    }

    /// One floor lever: E pulls it.
    internal sealed class ChestLever : RoomProp
    {
        internal override bool Wordless => true;   // the key cap, or nothing (no text in play)
        internal ChestLevers owner;
        internal int index;
        internal SpriteRenderer art;

        internal override string Hint(Vector2 at, PlayerController hero) => owner?.Hint(index);
        internal override bool Use(Vector2 at, PlayerController hero) => owner != null && owner.Pull(index, hero);
    }
}
