using UnityEngine;

namespace ScholayGame
{
    /// 酸液飞弹车, put together from its parts (主创 12-23): the car never turns round. Three rubber balls carry it any way it
    /// drives, the four-tube launcher swings to the side its rider faces, and its tubes empty and fill with the acid left.
    /// Only the picture; RhinoMachines.Truck drives it.
    internal sealed class AcidTruckRig
    {
        /// The turntable and the balls from the ground point under the car's middle; how far a ball rolls in a quarter turn.
        static readonly Vector2 Turntable = new(-.779f, 1.738f);
        static readonly float[] BallX = { -1.584f, .032f, 1.687f };
        const float BallUp = .605f, QuarterRoll = .605f * Mathf.PI * .5f;
        const int RollFrames = 12;
        /// The tubes' mouths from the turntable, aimed right, in the order they fire.
        static readonly Vector2[] Mouths = { new(1.745f, 1.751f), new(2.028f, 1.809f), new(1.880f, 1.384f), new(2.176f, 1.448f) };
        static readonly Vector2 Barrel = new Vector2(.94f, .34f);
        /// Swinging round, the launcher is seen narrower and narrower, then end-on (TruckFront) while less than EndOn is left.
        const float SwingSeconds = .32f, Narrowest = .5f, EndOn = .42f;
        const float DropHeight = 5f, DropSeconds = .30f, Sole = .1f;

        internal readonly SpriteRenderer Body, Launcher;
        readonly SpriteRenderer[] balls = new SpriteRenderer[3];
        readonly Transform root, chassis;
        internal FloorShade Shadow { get; private set; }
        readonly SpriteRenderer[] shades = new SpriteRenderer[4];   // under each ball, and a wide one under the whole car
        static readonly Color Shade = new(.015f, .025f, .022f, 1f);
        readonly float[] ballSpeed = { -3.1f, .8f, 3.7f };
        float aim = 1f, aimTo = 1f, kick, pitch, pitchSpeed, sink, rolled, rolledDeep, bobbed;
        float landing;   // seconds until it stands, while it comes down
        bool deep;
        float broken = -1f;
        /// The side of the room the launcher is sent to.
        internal float Side => aimTo;
        internal bool Landed => landing <= 0f;
        /// The launcher stands on the side it was sent to and may fire.
        internal bool Aimed => Mathf.Abs(aim - aimTo) < .05f;
        /// How much the cockpit is off its rest height, for the rider.
        internal float Lift => chassis.localPosition.y;

        internal AcidTruckRig(Transform parent, float side, bool falls)
        {
            root = new GameObject("Truck").transform; root.SetParent(parent, false);
            chassis = new GameObject("Chassis").transform; chassis.SetParent(root, false);
            for (int i = 0; i < 3; i++)
            {
                balls[i] = RhinoRigArt.Layer(root, RhinoRigArt.TruckBall, "Ball");
                balls[i].transform.localPosition = new Vector3(BallX[i], BallUp, 0f);
            }
            for (int i = 0; i < 4; i++)
            {
                shades[i] = new GameObject("Shade").AddComponent<SpriteRenderer>();
                shades[i].transform.SetParent(root, false);
                shades[i].sprite = SceneAmbience.Contact;
                shades[i].sortingOrder = -10;   // on the floor, with the heroes' own (WorldUtil.Shadow)
            }
            Body = RhinoRigArt.Layer(chassis, RhinoRigArt.TruckBody, "Body");
            Launcher = RhinoRigArt.Layer(chassis, RhinoRigArt.TruckLauncher, "Launcher");
            foreach (var ball in balls) RoomStand.Dress(ball);
            RoomStand.Dress(Body); RoomStand.Dress(Launcher);
            aim = aimTo = side;
            landing = falls ? DropSeconds : 0f;
        }

        /// Swings the launcher to a side of the room (-1 left, 1 right). True when it starts to move.
        internal bool AimAt(float side)
        {
            side = side < 0f ? -1f : 1f;
            if (side == aimTo) return false;
            aimTo = side;
            return true;
        }

        /// A shot has left tube `tube`: where its mouth is on screen. The launcher jumps back and the car rocks.
        internal Vector3 Fire(int tube, float face)
        {
            var mouth = Mouths[Mathf.Clamp(tube, 0, 3)];
            var at = Launcher.transform.TransformPoint(new Vector3(mouth.x, mouth.y, 0f));
            kick = 1f;
            pitchSpeed += 26f * aimTo * face;
            return at;
        }

        /// It has run its time: the balls roll off, the launcher topples and the body drops onto the floor.
        internal void Break() { if (broken < 0f) broken = 0f; }

        /// moved: world units this frame (x, depth); speedUp: change of speed along x, units a second squared.
        internal bool Place(Vector2 at, float face, Vector2 moved, float speedUp, float acid, Color tint, float dt)
        {
            float scale = DepthBody.Scale(at.y);
            bool touchdown = false;
            float up = 0f;
            if (landing > 0f)
            {
                landing -= dt;
                if (landing <= 0f) { touchdown = true; sink = -.16f; }
                else { float t = landing / DropSeconds; up = DropHeight * (1f - (1f - t) * (1f - t)); }
            }
            root.position = Floor.Point(at.x, at.y, up);
            root.localScale = new Vector3(scale * face, scale, 1f);

            float high = Mathf.Clamp01(up / 2.4f);
            for (int i = 0; i < 4; i++)
            {
                bool wide = i == 3;
                shades[i].transform.localPosition = new Vector3(wide ? 0f : balls[i].transform.localPosition.x, -up / scale + (wide ? .04f : 0f), 0f);
                shades[i].transform.localScale = wide ? new Vector3(5.9f, .34f, 1f) : new Vector3(1.25f * (1f + .3f * high), .2f, 1f);
                var dark = Shade; dark.a = (wide ? .5f : .72f) * (1f - .8f * high);
                shades[i].color = dark;
            }
            Shadow = FloorShadow.Rig(root, shades, 3, 5.6f * scale, Floor.Point(at.x, at.y, 0f), up, Sole * scale);

            // the rubber balls: rolling along the car or under it toward the viewer, by the way it goes further on screen
            float along = moved.x * face / scale, toward = -moved.y / scale;
            if (moved != Vector2.zero) deep = Mathf.Abs(toward) * DepthBody.DepthToScreen > Mathf.Abs(along);
            // never more than two fifths of a block a frame, or the tread seems to run backwards
            const float most = .13f * QuarterRoll;
            rolled += Mathf.Clamp(along, -most, most);
            rolledDeep += Mathf.Clamp(toward, -most, most);
            var frames = RhinoRigArt.Frames(RhinoRigArt.TruckBall);
            int frame = Mathf.FloorToInt(Mathf.Repeat((deep ? rolledDeep : rolled) / QuarterRoll, 1f) * RollFrames) % RollFrames + (deep ? RollFrames : 0);

            // the body on its springs: it dips the way it brakes, rocks after a shot and shakes a pixel over the stones
            float pull = Mathf.Clamp(speedUp * face * .055f, -1.6f, 1.6f);
            pitchSpeed += ((pull - pitch) * 190f - pitchSpeed * 17f) * dt;
            pitch = Mathf.Clamp(pitch + pitchSpeed * dt, -3f, 3f);
            bobbed += (Mathf.Abs(along) + Mathf.Abs(toward)) * 2.3f;
            sink = Mathf.MoveTowards(sink, 0f, dt * .9f);
            float bob = moved != Vector2.zero && Mathf.Repeat(bobbed, 1f) < .5f ? .012f : 0f;
            chassis.localPosition = new Vector3(0f, sink + bob, 0f);
            chassis.localRotation = Quaternion.Euler(0f, 0f, pitch);

            // the launcher: narrower as it swings through, and back along its own barrel after a shot
            aim = Mathf.MoveTowards(aim, aimTo, dt * 2f / SwingSeconds);
            kick = Mathf.MoveTowards(kick, 0f, dt * 5f);
            float side = (aim < 0f ? -1f : 1f) * face;
            float push = .16f * kick * kick;
            Launcher.transform.localPosition = new Vector3(Turntable.x - Barrel.x * push * side, Turntable.y - Barrel.y * push, 0f);
            bool endOn = Mathf.Abs(aim) < EndOn;
            Launcher.transform.localScale = new Vector3(endOn ? 1f : side * Mathf.Max(Narrowest, Mathf.Abs(aim)), 1f, 1f);
            Launcher.transform.localRotation = Quaternion.identity;
            var loads = RhinoRigArt.Frames(RhinoRigArt.TruckLauncher);
            var front = endOn ? RhinoRigArt.Frames(RhinoRigArt.TruckFront) : null;
            if (front is { Length: > 1 }) Launcher.sprite = front[acid >= 2f ? 1 : 0];
            else if (loads.Length > 0) Launcher.sprite = loads[Mathf.Clamp(Mathf.FloorToInt(acid * 2f + .01f), 0, loads.Length - 1)];

            if (broken >= 0f) FallApart(dt, side);
            int order = Floor.Order(at.y) + 6;
            Body.sortingOrder = order; Launcher.sortingOrder = order + 1;
            Body.color = Launcher.color = tint;
            foreach (var ball in balls)
            {
                ball.sortingOrder = broken < 0f ? order - 1 : order + 2;   // still over a rider standing behind the door; come off, in front of the heap
                if (frames.Length > 0 && broken < 0f) ball.sprite = frames[frame];
            }
            return touchdown;
        }

        void FallApart(float dt, float side)
        {
            broken += dt;
            float fall = Mathf.Min(1f, broken / .22f), down = fall * fall * .56f;
            float bounce = broken > .22f ? Mathf.Abs(Mathf.Sin((broken - .22f) * 14f)) * .09f * Mathf.Max(0f, 1f - (broken - .22f) * 3f) : 0f;
            chassis.localPosition = new Vector3(0f, -down + bounce, 0f);
            chassis.localRotation = Quaternion.Euler(0f, 0f, -3.5f * fall);
            float topple = Mathf.Min(1f, broken / .42f);
            Launcher.transform.localRotation = Quaternion.Euler(0f, 0f, side * (-34f * topple * topple));
            Launcher.transform.localPosition += new Vector3(side * .25f * topple, -.12f * topple * topple, 0f);
            var frames = RhinoRigArt.Frames(RhinoRigArt.TruckBall);
            for (int i = 0; i < 3; i++)
            {
                bool nearer = i == 1;   // the middle one rolls out toward the viewer, the others off each end
                float gone = ballSpeed[i] * broken * (1f - .35f * Mathf.Min(1f, broken)), roll = nearer ? 2.2f * broken : gone;
                balls[i].transform.localPosition = new Vector3(BallX[i] + gone, BallUp - (nearer ? .5f : .16f) * Mathf.Min(1f, broken * 2.2f)
                    + (nearer ? 0f : .22f * Mathf.Abs(Mathf.Sin(broken * 9f)) * Mathf.Max(0f, 1f - broken * 1.6f)), 0f);
                if (frames.Length > 0) balls[i].sprite = frames[Mathf.FloorToInt(Mathf.Repeat(roll / QuarterRoll, 1f) * RollFrames) % RollFrames + (nearer ? RollFrames : 0)];
            }
        }
    }
}
