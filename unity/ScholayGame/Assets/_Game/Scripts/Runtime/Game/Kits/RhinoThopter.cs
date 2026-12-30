using UnityEngine;

namespace ScholayGame
{
    /// 牛犀犀的扑翼机, put together from its parts (主创 12-23): a steel dragonfly with a rhino's horn. Standing, its four legs
    /// carry it and the eight blades lie folded along the tail; flying, the blades beat round their hubs behind it, the legs
    /// fold under the belly and it leans the way it speeds up. It never turns round: it flies backwards.
    /// Only the picture; RhinoMachines.Thopter flies it. (Ornithopter is the camp's plane, another thing.)
    internal sealed class RhinoThopter
    {
        internal const float Hover = 1.35f;   // how high the feet's ground line goes up, at scale 1
        /// The rider stands this much nearer than the machine: over its hull, under the pit's near side (thopter-sill).
        internal const float RiderNearer = .07f;
        const int HullUnder = 2, SillOver = 18;
        internal const int Over = SillOver + 12;   // over all of it

        /// From the ground point under its middle, at scale 1, facing right (scripts/rhino_thopter_cut.py prints them).
        static readonly Vector2 Middle = new(0f, 1.3f), UpperHub = new(-.726f, 1.764f), LowerHub = new(-.737f, 1.258f), PitFloor = new(1.46f, 1.10f);
        static readonly Vector2[] Exhausts = { new(-3.1f, 1.60f), new(-3.1f, 1.34f) };

        /// A blade: its hub, how far up it sweeps while flying (degrees from straight back), folded, and how much higher it lies then.
        struct Wing { internal bool upper, far; internal float spread, folded, stack, phase; }
        static readonly Wing[] Wings =
        {
            new() { upper = true, far = true, spread = 27f, folded = 2.5f, stack = .15f, phase = 2.2f },
            new() { upper = true, far = true, spread = 8f, folded = -2f, stack = -.04f, phase = 4.4f },
            new() { far = true, spread = -9f, folded = 2f, stack = .04f, phase = 1.1f },
            new() { far = true, spread = -29f, folded = -2.5f, stack = -.15f, phase = 3.4f },
            new() { upper = true, spread = 38f, folded = 1f, stack = .1f, phase = 0f },
            new() { upper = true, spread = 17f, folded = -1f, stack = 0f, phase = 1.7f },
            new() { spread = -17f, folded = 1f, stack = 0f, phase = 2.9f },
            new() { spread = -38f, folded = -1f, stack = -.1f, phase = 4.9f },
        };
        const float BladeLong = 2.25f, BeatsASecond = 8.5f, TiredBeats = 4.2f, BeatSwing = 16f, SmearLag = .85f;

        /// A leg: hip, where its ankle stands, where it hangs in the air (from the hip), and which way its knee points.
        struct Leg { internal Vector2 hip, tuck; internal float foot, knee; internal bool far; }
        static readonly Leg[] Legs =
        {
            new() { hip = new(-.43f, .742f), foot = -.62f, tuck = new(.18f, -.34f), knee = -1f, far = true },
            new() { hip = new(.688f, .742f), foot = .98f, tuck = new(-.18f, -.34f), knee = 1f, far = true },
            new() { hip = new(-1.065f, .85f), foot = -1.52f, tuck = new(.24f, -.36f), knee = -1f },
            new() { hip = new(1.398f, .85f), foot = 1.86f, tuck = new(-.24f, -.36f), knee = 1f },
        };
        const float Thigh = .623f, Shin = .495f, AnkleUp = .262f, FarFoot = .1f, Sole = .1f;
        const float ThighDrawn = -102.98f, ShinDrawn = -94.18f;   // the way the two bones point in their drawings
        static readonly Color Shade = new(.015f, .025f, .022f, 1f);

        internal readonly SpriteRenderer Body;
        readonly SpriteRenderer sill, shade;
        readonly SpriteRenderer[] shades;
        internal FloorShade Shadow { get; private set; }
        readonly SpriteRenderer[] blades = new SpriteRenderer[8], smears = new SpriteRenderer[4];
        readonly SpriteRenderer[,] bones = new SpriteRenderer[4, 3];
        readonly Transform root, chassis;
        float beat, lean, leanSpeed, sink, sinkSpeed, clock, broken = -1f, brokeAt;
        /// Where the rider's feet are from the ground point, at scale 1, facing right.
        internal Vector2 Seat { get; private set; } = PitFloor;

        internal RhinoThopter(Transform parent)
        {
            root = new GameObject("Thopter").transform; root.SetParent(parent, false);
            chassis = new GameObject("Chassis").transform; chassis.SetParent(root, false);
            shade = new GameObject("Shade").AddComponent<SpriteRenderer>();
            shade.transform.SetParent(root, false);
            shade.sprite = SceneAmbience.Contact;
            shade.sortingOrder = -10;   // on the floor, with the heroes' own (WorldUtil.Shadow)
            shades = new[] { shade };
            Body = Part(chassis, RhinoRigArt.ThopterHull, "Body");
            sill = Part(chassis, RhinoRigArt.ThopterSill, "Sill");
            Body.transform.localPosition = sill.transform.localPosition = -(Vector3)Middle;
            for (int i = 0; i < 8; i++) blades[i] = Part(chassis, RhinoRigArt.ThopterBlade, "Blade");
            for (int i = 0; i < 4; i++) { smears[i] = Part(chassis, RhinoRigArt.ThopterBlade, "Blade smear"); smears[i].enabled = false; }
            for (int i = 0; i < 4; i++)
            {
                bones[i, 0] = Part(root, RhinoRigArt.ThopterThigh, "Thigh");
                bones[i, 1] = Part(root, RhinoRigArt.ThopterShin, "Shin");
                bones[i, 2] = Part(root, RhinoRigArt.ThopterFoot, "Foot");
            }
        }

        static SpriteRenderer Part(Transform on, string part, string name)
        {
            var sr = RhinoRigArt.Layer(on, part, name);
            RoomStand.Dress(sr);
            return sr;
        }

        /// It has run its time: it drops out of the air, the blades fly off their hubs and the legs give way.
        internal void Break() { if (broken < 0f) broken = 0f; }
        /// Its own blast covers all of it, the parts drawn over the rider too.
        internal void Bury()
        {
            foreach (var part in root.GetComponentsInChildren<SpriteRenderer>()) part.sortingOrder = Mathf.Min(part.sortingOrder, Body.sortingOrder);
        }
        /// The floor takes it: it goes down on its legs and comes up again.
        internal void Touch(float hard) => sinkSpeed = -hard;
        /// The mouth of one of the two exhausts, on screen.
        internal Vector3 Exhaust(int i) => Body.transform.TransformPoint(Exhausts[i]);

        /// height: of the ground line under its feet, at scale 1. open: how far the blades have spread (0 folded along the
        /// tail, 1 beating). aboard: somebody stands in the pit.
        /// tired: 1 when it is about to give up. ready: crouching for the jump, 0 to 1. speed, speedUp: along the floor, units a second.
        internal void Place(Vector2 at, float face, float height, float open, float ready, Vector2 speed, float speedUp, bool aboard, float tired, Color tint, float dt)
        {
            clock += dt;
            float scale = DepthBody.Scale(at.y);
            root.position = Floor.Point(at.x, at.y, 0f);
            root.localScale = new Vector3(scale * face, scale, 1f);
            float air = Mathf.Clamp01(height / .4f);

            // nose down as it speeds up and while it flies ahead, tail down going back
            float want = Mathf.Clamp(-speed.x * face * 1.05f - speedUp * face * .12f, -10f, 9f) * air;
            leanSpeed += ((want - lean) * 60f - leanSpeed * 12f) * dt;
            lean = Mathf.Clamp(lean + leanSpeed * dt, -13f, 12f);
            sinkSpeed += ((-.16f * ready - sink) * 210f - sinkSpeed * 17f) * dt;
            sink = Mathf.Clamp(sink + sinkSpeed * dt, -.34f, .12f);
            float bob = air * (Mathf.Sin(clock * 2.6f) * .055f + Mathf.Sin(clock * 4.3f + 1f) * .025f - .12f * tired * Mathf.Abs(Mathf.Sin(clock * 7f)));
            float up = height + bob + sink;

            float fallen = 0f;
            if (broken >= 0f)
            {
                broken += dt;
                if (brokeAt <= 0f && height <= 0f) brokeAt = broken;
                fallen = brokeAt > 0f ? Mathf.Clamp01((broken - brokeAt) / .2f) : 0f;
                up -= .5f * fallen * fallen;
                lean = Mathf.Lerp(lean, height > 0f ? -9f : -5f, Mathf.Min(1f, dt * 9f));
            }
            chassis.localPosition = new Vector3(Middle.x, Middle.y + up, 0f);
            chassis.localRotation = Quaternion.Euler(0f, 0f, lean);
            Vector2 OnHull(Vector2 p) => (Vector2)chassis.localPosition + (Vector2)(chassis.localRotation * (p - Middle));
            Seat = OnHull(PitFloor);

            shade.transform.localPosition = new Vector3(.05f, .04f, 0f);
            shade.transform.localScale = new Vector3(Mathf.Lerp(5.2f, 3f, air), .36f, 1f);
            var dark = Shade; dark.a = Mathf.Lerp(.62f, .55f, air);
            shade.color = dark;
            Shadow = FloorShadow.Rig(root, shades, 0, Mathf.Lerp(5.2f, 4.2f, air) * scale, root.position, Mathf.Max(0f, height * scale), Sole * scale);

            int order = Floor.Order(at.y);
            Body.sortingOrder = order + HullUnder; sill.sortingOrder = order + (aboard ? SillOver : HullUnder);   // nobody in the pit: nobody passing by is in it either
            Body.color = sill.color = tint;
            var behind = tint * .62f; behind.a = tint.a;

            // the blades round their hubs: dragonfly fashion, no two together; half a beat behind each near one a fainter one
            beat += dt * Mathf.Lerp(BeatsASecond, TiredBeats, tired) * Mathf.PI * 2f * Mathf.Lerp(.35f, 1f, open);
            float spread = open * open * (3f - 2f * open);
            for (int i = 0; i < 8; i++)
            {
                var w = Wings[i];
                var hub = (w.upper ? UpperHub : LowerHub) + new Vector2(w.far ? .12f : 0f, w.stack * (1f - spread)) - Middle;
                float angle = Mathf.Lerp(w.folded, w.spread, spread), swing = BeatSwing * open;
                float now = angle + Mathf.Sin(beat + w.phase) * swing;
                var blade = blades[i];
                blade.transform.localPosition = hub;
                blade.transform.localRotation = Quaternion.Euler(0f, 0f, -now);
                blade.sortingOrder = w.far ? order - 2 : order + SillOver + 1 + (i - 4);
                blade.color = w.far ? behind : tint;
                if (w.far) continue;
                var smear = smears[i - 4];
                smear.enabled = open > .7f && broken < 0f;
                if (!smear.enabled) continue;
                smear.transform.localPosition = hub;
                smear.transform.localRotation = Quaternion.Euler(0f, 0f, -(angle + Mathf.Sin(beat + w.phase - SmearLag) * swing));
                smear.sortingOrder = order + SillOver;
                var faint = tint; faint.a *= .3f; smear.color = faint;
            }

            for (int i = 0; i < 4; i++)
            {
                var leg = Legs[i];
                var hip = OnHull(leg.hip);
                var stand = new Vector2(leg.foot + leg.knee * .3f * fallen, AnkleUp + (leg.far ? FarFoot : 0f));
                var hang = hip + (Vector2)(chassis.localRotation * leg.tuck);
                float lifted = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((height - .12f) / .5f));
                Bend(i, hip, Vector2.Lerp(stand, hang, lifted), leg.knee, -24f * lifted + lean * lifted);
                for (int b = 0; b < 3; b++)
                {
                    bones[i, b].color = leg.far ? behind : tint;
                    bones[i, b].sortingOrder = leg.far ? order - 6 + b : order + SillOver + 6 + b;
                }
            }
            if (broken >= 0f) ComeOff();
        }

        /// The two bones from the hip to the ankle, the knee out to its own side; reached no further than they are long.
        void Bend(int i, Vector2 hip, Vector2 ankle, float knee, float toes)
        {
            var to = ankle - hip;
            float far = Mathf.Clamp(to.magnitude, Mathf.Abs(Thigh - Shin) + .03f, Thigh + Shin - .004f);
            to = to.sqrMagnitude > 1e-6f ? to.normalized : Vector2.down;
            ankle = hip + to * far;
            float line = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
            float open = Mathf.Acos(Mathf.Clamp((Thigh * Thigh + far * far - Shin * Shin) / (2f * Thigh * far), -1f, 1f)) * Mathf.Rad2Deg;
            float upper = line + knee * open;
            var joint = hip + new Vector2(Mathf.Cos(upper * Mathf.Deg2Rad), Mathf.Sin(upper * Mathf.Deg2Rad)) * Thigh;
            var down = ankle - joint;
            float lower = Mathf.Atan2(down.y, down.x) * Mathf.Rad2Deg;
            Bone(bones[i, 0], hip, upper, ThighDrawn, knee > 0f);
            Bone(bones[i, 1], joint, lower, ShinDrawn, knee > 0f);
            bones[i, 2].transform.localPosition = ankle;
            bones[i, 2].transform.localRotation = Quaternion.Euler(0f, 0f, toes);
        }

        /// Drawn for a knee to the left; mirrored for one to the right.
        static void Bone(SpriteRenderer sr, Vector2 at, float angle, float drawn, bool mirrored)
        {
            sr.transform.localPosition = at;
            sr.transform.localScale = new Vector3(mirrored ? -1f : 1f, 1f, 1f);
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, angle - (mirrored ? -180f - drawn : drawn));
        }

        /// The blades let go one after another, spin away behind it and come down on the floor.
        void ComeOff()
        {
            for (int i = 0; i < 8; i++)
            {
                float t = broken - .05f * ((i * 3) % 8);
                if (t <= 0f) continue;
                var w = Wings[i];
                float out_ = (w.upper ? 1.5f : 1f) + .22f * i, rise = w.upper ? 2.6f : .6f;
                var from = chassis.localPosition + (Vector3)((w.upper ? UpperHub : LowerHub) - Middle);
                float y = from.y + rise * t - 9f * t * t, floor = .1f + .03f * i;
                float land = (rise + Mathf.Sqrt(rise * rise + 36f * Mathf.Max(0f, from.y - floor))) / 18f, air = Mathf.Min(t, land);
                var blade = blades[i].transform;
                blade.position = root.TransformPoint(new Vector3(from.x - out_ * air, Mathf.Max(floor, y), 0f));
                // it turns as it falls, and lies down along the floor rather than stand into it
                float turn = Mathf.Repeat(-w.spread * .6f + (w.upper ? 210f : -120f) * air + 90f, 360f) - 90f;
                float flat = Mathf.Asin(Mathf.Clamp01((y - floor) / BladeLong)) * Mathf.Rad2Deg;
                if (turn > flat && turn < 180f - flat) turn = turn < 90f ? flat : 180f - flat;
                if (t >= land) turn = turn > 90f ? 180f : 0f;
                blade.localRotation = Quaternion.Inverse(chassis.localRotation) * Quaternion.Euler(0f, 0f, turn + (t >= land ? (i % 3 - 1) * 1.5f : 0f));
            }
        }
    }
}
