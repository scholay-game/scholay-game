using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// The camp as it was painted in one piece (12-19; game-assets/camp-kit, scripts/camp_scene.py): where things and people
    /// are, in pixels of the painting from its top left corner. The counter, the archive tent and
    /// the stone circle open pages (CampPoint); the repair bench in the workshop does nothing yet.
    internal static class Camp
    {
        /// This machine shows the painted camp.
        internal static bool Here => RoomSpace.Walk != null;

        /// A spot of the painting as (x, depth).
        internal static Vector2 At(float px, float py) => new(RoomSpace.StandardMinX + px / 100f, DepthBody.DepthAt(RoomSpace.StandardTop - py / 100f));

        internal static Vector2 Bench => At(3690, 1680);
        internal static Vector2 Trader => At(1965, 1445);   // behind the market's counter
        internal static Vector2 Lookout => At(1060, 690);
        internal static Vector2 Sentry => At(3480, 2135);
        internal static Vector2 Chief => At(3010, 2060);
        internal static Vector2 Den(int kid) => kid switch { 0 => At(640, 2140), 1 => At(900, 2010), _ => At(1180, 2180) };
        /// Where a hero who is not in the party passes the time, by roster index: 牛犀犀 at the workshop, 巴克 on the shooting
        /// range, 雅美 by the hunting shed, 热烈 at the stone circle.
        internal static Vector2 HomeOf(int hero) => hero switch { 0 => At(5420, 950), 1 => At(7480, 1250), 2 => At(4330, 2060), _ => At(5760, 2130) };

        /// The first time a new save comes here the big gate stands open and the heroes come in through it; afterwards it is
        /// shut and they land on the pad. Settled when the camp is built.
        internal static bool GateOpen { get; private set; }

        internal static void Build(LevelDirector level, Transform world)
        {
            var s = CampaignState.Current;
            GateOpen = LanMenu.CampPractice == null && s.playthrough == 1 && s.chapter == 0 && s.nextChapter == 1 && !s.Seen("1-0");
            if (!GateOpen)
            {   // nobody stands behind the closed leaves
                Vector2 left = At(3360, 2500), right = At(3930, 2190);
                RoomSpace.Walk.Close(left.x, right.x, left.y, right.y);
            }
            CampPad.Build(level, world);
            CampPoint.Build(world);
            var bench = new GameObject("换人长凳").AddComponent<CampBench>();
            bench.transform.SetParent(world, false);
            bench.Init(level);
        }

        /// Where a seat's hero arrives.
        internal static Vector2 Arrival(int seat)
        {
            var at = LanMenu.CampPractice != null ? At(4790 - 60 * (seat % 2), 1270 + 55 * (seat / 2))
                : GateOpen ? At(3570 + 110 * (seat % 2), 2410 - 80 * (seat / 2))
                : At(3640 + 110 * (seat % 2), 985 + 60 * (seat / 2));
            return RoomSpace.Walk.Nearest(at);
        }
    }

    /// The bench by the fire: changing heroes in the camp trial, alone.
    internal sealed class CampBench : RoomProp
    {
        LevelDirector level;
        internal void Init(LevelDirector l) { level = l; x = Camp.Bench.x; depth = Camp.Bench.y; reachX = 1.7f; reachDepth = .8f; }
        internal override string Hint(Vector2 at, PlayerController hero) => CampTrainingRange.InHeroSwitchZone(hero) ? "E [swap]" : null;
        internal override bool Use(Vector2 at, PlayerController hero) => LanMenu.OpenPracticeHeroPicker(level);
    }

    /// The landing pad, the way out of the camp: E on one of its three landings boards the ornithopter. Alone the party
    /// leaves at once. In co-op each player boards on E (stepping off the landing gets down again) and the party leaves
    /// when the countdown of the door votes has read through, faster with everyone aboard (MazeVote, LanWorld.TickPad).
    internal sealed class CampPad : RoomProp
    {
        /// How a boarding vote is named on the wire (MazeVote.Target).
        internal const string Target = "pad";
        static readonly float[] Landings = { 3400, 3750, 4100 };
        static CampPad pad;

        LevelDirector level;
        readonly bool[] aboard = new bool[4];
        bool boarded;          // this machine's player pressed E here and has not stepped off
        readonly SpriteRenderer[] marks = new SpriteRenderer[3];

        internal static void Build(LevelDirector level, Transform world)
        {
            pad = new GameObject("停机坪").AddComponent<CampPad>();
            pad.transform.SetParent(world, false);
            pad.level = level;
            var middle = Camp.At(3750, 900);
            pad.x = middle.x; pad.depth = middle.y; pad.reachX = 4.2f; pad.reachDepth = .8f;
            for (int i = 0; i < 3; i++)
            {
                var at = Camp.At(Landings[i], 900);
                pad.marks[i] = FloorDecal.NewZone(pad.transform, "落点", SpriteFactory.Kind.PickupGlow, at.x, at.y, .62f,
                    FloorDecal.ItemHalfDepth(.62f, at.y), Color.clear, -19);
            }
        }

        /// Where the claw throws the party down after a fall: one landing each, the fourth between two.
        internal static Vector2 Landing(int index) =>
            RoomSpace.Walk.Nearest(index < Landings.Length ? Camp.At(Landings[index], 900) : Camp.At(3575, 985));

        static bool OnLanding(Vector2 at)
        {
            foreach (float px in Landings)
            {
                var l = Camp.At(px, 900);
                if (Mathf.Abs(at.x - l.x) <= .85f && Mathf.Abs(at.y - l.y) <= .75f) return true;
            }
            return false;
        }

        internal override bool InReach(Vector2 at) => OnLanding(at);

        internal override string Hint(Vector2 at, PlayerController hero)
        {
            if (!level || !level.Cleared || level.Completed || SkyLift.Holding(hero)) return null;
            if (hero && LanSession.InGame) return aboard[hero.LanSeat] ? null : "E ";   // the co-op host asks for a seat
            return boarded ? null : "E ";
        }

        internal override bool Use(Vector2 at, PlayerController hero)
        {
            if (SkyLift.Holding(hero)) return false;   // still in the claw's hands
            if (LanSession.InGame) aboard[hero.LanSeat] = true;
            else boarded = true;
            hero.InteractPose();
            GameAudio.At(GameAudio.Cue.Click, hero.X);
            return true;
        }

        /// The one player is aboard (LevelDirector's exit check).
        internal static bool SoloAboard => pad && pad.boarded;
        /// The co-op host: this seat's hero is aboard; stepping off the landing takes it back.
        internal static bool Aboard(PlayerController p)
        {
            if (!pad || !pad.aboard[p.LanSeat]) return false;
            return pad.aboard[p.LanSeat] = OnLanding(new Vector2(p.X, p.Depth));
        }

        void Update()
        {
            bool on = false;
            if (LanSession.InGame)
            {
                if (LanWorld.TrySeatState(LanSession.LocalSeat, out var at, out int hp, out _) && hp > 0) on = OnLanding(new Vector2(at.x, at.y));
                if (on && !LanMenu.BlocksInput && !LanWorld.StoryVisible && level.Cleared &&
                    KeyBinds.Down(GameKey.Interact)) boarded = true;
            }
            else if (level.Player) on = OnLanding(new Vector2(level.Player.X, level.Player.Depth));
            if (!on) boarded = false;
            else if (LanSession.InGame && level.Cleared && !boarded) TouchPad.Offer();
            // the landings' paint comes up as the party boards: how far the countdown has read
            var vote = level.ShownVote;
            int slot = LanSession.InGame && vote != null ? vote.SlotOf(Target) : -1;
            float read = slot >= 0 ? vote.Progress[slot] : level.Completed ? 1f : 0f;
            foreach (var m in marks)
            {
                var c = Color.Lerp(new Color(.95f, .86f, .62f, .34f), new Color(1f, .8f, .4f, .95f), read);
                m.color = level.Cleared && !CampFlight.Running ? c : Color.clear;   // off as soon as they board
            }
        }

        /// Checks and the release smoke test: onto a landing, and aboard.
        internal static void TestBoard(PlayerController p, bool press)
        {
            var at = Camp.At(Landings[Mathf.Clamp(p.LanSeat, 0, 2)], 900);
            p.Teleport(at.x, at.y, 1f);
            if (press && pad.level.Cleared && !(LanSession.InGame ? pad.aboard[p.LanSeat] : pad.boarded)) pad.Use(at, p);
        }
    }
}
