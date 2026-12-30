using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// What somebody on a back is doing, one set for heroes and monsters (骑乘规范, 主创 12-24: 「让主角和怪物的骑乘都共享一种状态机组」).
    /// A picture is looked for under <who>-ride-<state>, then among the stills of <who>-ride (scripts/cut_ride.py); one that
    /// is not drawn falls back to Sit. Heroes have no Cut, Rear or Fall (K is the mount's; a fall is their own knockdown), and
    /// monsters no Draw or Reload. 猿骑士's pictures are drawn whole with his horse and played by Enemy.ApeKnight.
    internal enum RideState { Sit, Shoot, Aim, Recover, Lean, Draw, Reload, Cut, Rear, Fall }

    /// Where a mount's saddle is in every frame of its sheets: pixels from its feet, ahead and up.
    internal sealed class Saddle
    {
        const float Sinks = .36f;   // the rider's feet hang this far under the seat (feet_y in cut_ride.py), 8 pixels deep in the saddle
        readonly System.Func<int, Vector2> at; readonly int count; readonly float pixels;
        /// How far ahead of its feet the mount reaches, and how many drawing orders its pictures take up.
        internal readonly float Reach; internal const int Over = 41;
        internal Saddle(int count, System.Func<int, Vector2> at, float pixels, float reach) { this.count = count; this.at = at; this.pixels = pixels; Reach = reach; }
        internal Vector2 Seat(int frame) => at(Mathf.Clamp(frame, 0, count - 1));

        /// `rider` on this saddle in this frame, at the mount's size for its depth. lift: the mount's own height off the floor.
        internal void Place(PlayerController rider, PlayerController mount, int frame, float face, float lift, bool rushing)
        {
            var seat = Seat(frame) / pixels; float k = DepthBody.Scale(mount.Depth);
            rider.Body.x = mount.X + seat.x * k * face; rider.Body.depth = mount.Depth - .04f;
            rider.Body.seatLift = lift + (seat.y - Sinks) * k - rider.Body.height;
            rider.Body.Sync();
            rider.Ride(this, mount, face, rushing);
        }
    }

    public partial class PlayerController
    {
        int saddledAt = -9;
        /// On a friend's back: their own feet touch nothing (the saddle pose sets the run back to its first frame every frame,
        /// and 巴克's run plants a foot in that one: dust and a footstep each frame).
        internal bool OnSaddle => Time.frameCount - saddledAt <= 1;
        const float LeapSpeed = .7f, LeapAhead = 2f;   // of a jump's speed; units a second the way they press, or face
        float leapUntil = -9f;
        /// Riding (主创 12-24): J shoots, a jump leaps off its back into their own jump, F gets down (TryRide). Walking, K, L and
        /// skills wait: those are the mount's. A companion never leaps off by itself.
        void KeepToSaddle(ref Vector2 move, ref bool jump, ref bool hop, ref bool melee, ref int slot, ref int page)
        {
            if (!OnSaddle) return;
            if (jump && Companion == null) leapUntil = Time.time + JumpBufferSeconds;
            float ahead = Mathf.Abs(move.x) > .2f ? Mathf.Sign(move.x) : facing;
            move = Vector2.zero;
            jump = hop = melee = false; slot = page = -1; jumpBuffer = 0f;
            jPressed = kPressed = lPressed = padChord = false; lanChord = -1;   // no J+L / K+L, no 长按 K
            meleeHeldFrom = -1f; holdArmed = false;
            if (InCatchStance) DropCatch();
            if (Time.time <= leapUntil && (State == PlayerState.Free || State == PlayerState.Attack && seqIndex >= 1)) LeapOff(ahead);
        }
        /// May `who` get up on `mount`'s back: standing free in the same room, not in a form, a car or another saddle.
        internal static bool CanSit(PlayerController mount, PlayerController who) =>
            who && who != mount && who.gameObject.activeInHierarchy && who.IsAlive && !who.OnSaddle && !(who.Kit != null && who.Kit.Concealed) &&
            !RhinoMachines.OnVehicle(who) && !SkyLift.Holding(who) &&
            (!LanSession.InGame || !LanWorld.Away(who.LanSeat) && !LanWorld.Away(mount.LanSeat));
        /// Taken elsewhere (a door walked through alone, the ladder): off the back they sit on, and whoever sits on theirs gets down.
        void PartSaddle()
        {
            if (Level && (YamiPracticeCombat.LetGo(this) || WizardPractice.LetGo(this))) { saddledAt = -9; body.seatLift = 0f; body.Sync(); }
            if (Kit is YamiKit yami && yami.Practice) yami.Practice.SetDown();
            if (Kit is WizardKit wizard && wizard.Practice) wizard.Practice.SetDown();
        }
        void LeapOff(float ahead)
        {
            if (!YamiPracticeCombat.LetGo(this) && !WizardPractice.LetGo(this)) return;
            CancelRangedInput();
            leapUntil = saddledAt = -9; seqIndex = -1; State = PlayerState.Free;
            body.height += body.seatLift; body.seatLift = 0f;   // from where they sat
            facing = ahead;
            Jump();
            vz = JumpSpeed * LeapSpeed; airVx = ahead * LeapAhead;
            body.Sync();
        }

        // ---- the pictures
        const float DrawTime = .14f, StowTime = .32f, ShootTime = .14f, RecoverTime = .14f;
        readonly Dictionary<string, LayeredClip> rideClips = new();
        Saddle seatOn; PlayerController seatMount;
        float drawn, rideShotAt = -9f, swingAt; int rideShots;   // swingAt: how far into -fire they are
        /// 牛犀犀's -fire opens with the bat upright, just before the blow (the others' with the shot itself), so it begins that
        /// much before the sparks: the hit-stop then holds the blow, not the bat in the air.
        float SwingLead(LayeredClip fire) => fire && Def.ThrowsBall ? fire.FrameStart(1) : 0f;
        /// Seconds until a shot on its way leaves (TickGroundRelease).
        float ReleaseIn => State == PlayerState.Attack && seqIndex < 0 && groundReleaseClip is { } clip && clip
            ? (clip.projectileReleaseFrame / (float)clip.FrameCount - seqTime) * FireInterval : float.PositiveInfinity;

        LayeredClip RideClip(string name)
        {
            string id = Def.id + "-ride" + name;
            if (!rideClips.TryGetValue(id, out var clip)) rideClips[id] = clip = assets.Clip(id);
            return clip;
        }
        internal RideState Riding { get; private set; }

        RideState RidingNow(bool rushing)
        {
            if (ShotsFired != rideShots) { rideShots = ShotsFired; rideShotAt = Time.time; }
            var fire = RideClip("-fire"); float lead = SwingLead(fire), until = ReleaseIn, since = Time.time - rideShotAt + lead;
            swingAt = until < lead ? lead - until : since;
            if (Reloading) return RideState.Reload;
            if (until < lead || since < (fire ? fire.FrameStart(fire.FrameCount) : ShootTime) || State is PlayerState.Melee or PlayerState.Cast or PlayerState.Punch) return RideState.Shoot;
            if (IsChargingRanged || State == PlayerState.Attack && seqIndex < 0) return RideState.Aim;
            if (!fire && since < ShootTime + RecoverTime) return RideState.Recover;
            if (drawn > 0f && RideClip("-draw")) return RideState.Draw;
            return rushing ? RideState.Lean : RideState.Sit;
        }

        /// On a mount's saddle this frame (Saddle.Place): the picture of what they are doing.
        internal void Ride(Saddle on, PlayerController mount, float direction, bool rushing)
        {
            if (!OnSaddle) { drawn = 0f; rideShots = ShotsFired; rideShotAt = -9f; }
            facing = direction; saddledAt = Time.frameCount; seatOn = on; seatMount = mount;
            Riding = RidingNow(rushing);
            // a weapon that is drawn and put away: out from J until a second after the last shot (Armed), and never late for the shot
            var draw = RideClip("-draw");
            bool shot = Riding is RideState.Shoot or RideState.Reload;
            drawn = shot ? 1f : Mathf.MoveTowards(drawn, Armed || Riding == RideState.Aim ? 1f : 0f, Time.deltaTime / (Armed || Riding == RideState.Aim ? DrawTime : StowTime));
            LayeredClip clip = null; int frame = 0;
            if (draw && Kit is BuckKit { Combat: { } combat } && combat.SaddleSwap(out bool empty) && RideClip("-catch") is { } swap && swap)
            {   // 装弹手 throws him a full gun: the empty one leaves his hand, which waits there for it, and he goes on with that
                Armed = true; sheathe = SheatheSeconds; drawn = .5f; Riding = RideState.Reload;
                (clip, frame) = empty ? (swap, 0) : (draw, draw.FrameCount / 2);
            }
            if (clip) { }
            else if (Riding == RideState.Shoot && RideClip("-fire") is { } fire && fire) (clip, frame) = (fire, fire.FrameAt(swingAt));
            else if (Riding == RideState.Reload && RideClip("-reload") is { } load && load) (clip, frame) = (load, Mathf.Min((int)(ReloadProgress * load.FrameCount), load.FrameCount - 1));
            else if (draw && Riding is RideState.Draw or RideState.Aim or RideState.Reload or RideState.Shoot) (clip, frame) = (draw, Mathf.RoundToInt(drawn * (draw.FrameCount - 1)));
            if (!clip)
            {
                clip = RideClip(""); if (!clip) return;
                frame = (int)(Riding == RideState.Reload ? RideState.Recover : Riding); if (frame >= clip.FrameCount) frame = 0;
            }
            Frame(clip, frame);
            showWeapon = false;
            ShowNow(0f);
        }

        /// The hand held up for a gun that is thrown to them on a friend's back (BuckGunExchange).
        internal Vector3? CatchHand => OnSaddle && RideClip("-catch") is { } swap && swap ? view.transform.TransformPoint(swap.bakedMuzzle[0]) : null;

        /// Where the shot leaves while riding: the muzzle, or the tip of the hand that throws.
        internal Vector3? SaddleHand
        {
            get
            {
                if (!OnSaddle) return null;
                var clip = RideClip("-fire"); int frame = 0;
                if (!clip) { clip = RideClip(""); frame = (int)RideState.Shoot; }
                return clip && frame < clip.bakedMuzzle.Length ? view.transform.TransformPoint(clip.bakedMuzzle[frame]) : null;
            }
        }

        const float AimReach = 9f;
        /// The nearest enemy ahead of somebody high up, the way 牛犀犀 bats from the 公交车's deck.
        internal static Enemy NearestBelow(float x, float depth, float facing, float reach)
        {
            Enemy best = null; float least = float.PositiveInfinity;
            foreach (var e in Enemy.AttackTargets)
            {
                if (!e || !e.Alive || e.Cage) continue;
                float dx = (e.X - x) * facing, dd = Mathf.Abs(e.Depth - depth), far = Mathf.Abs(dx) + dd * 1.6f;
                if (dx < -e.halfWidth || dx > reach || far >= least) continue;
                least = far; best = e;
            }
            return best;
        }

        /// A shot from a friend's back is seen to come down on the nearest enemy ahead, and goes level when there is none.
        /// What it hits is the same: a shot from the floor or a saddle counts by the lanes, not by its height (Shot.Update).
        internal void ComeDown(Shot shot)
        {
            if (!shot || SaddleHand is not { } hand) return;
            float height = hand.y - body.GroundPoint.y, fall = 0f;
            if (NearestBelow(hand.x, body.depth, facing, AimReach) is { } e && e)
                fall = Mathf.Min(0f, e.Height + e.bodyHeight * .5f - height) / Mathf.Max(.6f, (e.X - hand.x) * facing);
            shot.From(hand.x, height, Mathf.Max(fall, -2.2f));
        }

        /// How far a shot fired in the air has to come down: to the nearest enemy ahead, or `free` with none.
        internal float DropAhead(float fromX, float way, float free) =>
            NearestBelow(fromX, body.depth, way, free) is { } e && e ? Mathf.Clamp((e.X - fromX) * way - e.halfWidth, .8f, free) : free;

        /// Riding: the drawing order over the whole mount, and how far it reaches the way they face (RhinoBatSpark.FromAbove).
        internal bool ShootsFromSaddle(out int over, out float to)
        {
            over = 0; to = 0f;
            if (!OnSaddle || !seatMount || seatOn == null) return false;
            over = seatMount.Body.SortingOrder + Saddle.Over;
            to = seatMount.X + seatOn.Reach * facing * DepthBody.Scale(seatMount.Depth);
            return true;
        }
    }
}
