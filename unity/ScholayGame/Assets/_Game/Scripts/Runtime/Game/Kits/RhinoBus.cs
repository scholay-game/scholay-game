using UnityEngine;

namespace ScholayGame
{
    /// 牛犀犀的犀牛公交车, put together from its parts (主创 12-23): a bare iron deck with a rhino's head at either end, held up by a
    /// row of eight rocket nozzles, a rail along its back with straps, a gun on top of the rail and up to five 狐獴长矛手 holding
    /// on. It never turns round: the head it goes away from shuts its eye. Only the picture; RhinoMachines.Bus runs it.
    /// The spearmen, their straps and the jets move by themselves here: swaying, throwing, and off it when it breaks.
    internal sealed class RhinoBus
    {
        /// Where one stands on it, at scale 1: the deck's height over the floor, its ends, the driver's place, and how much
        /// nearer and farther than the bus itself (in floor depth) the feet may be. DeckFar: the spearmen's row.
        internal const float DeckUp = 1.737f, HalfDeck = 3.35f, Wheel = 3.07f, Front = -.2f, Back = .16f, DeckFar = .22f;
        internal const int Seats = 5;
        const int DeckUnder = 27, RailUnder = 26, GunUnder = 25, MenUnder = 24, SideOver = 42;   // draw orders from its own depth
        internal const int Over = SideOver + 3;   // over all of it

        /// From the ground point under its middle, at scale 1 (scripts/rhino_bus_cut.py prints them).
        static readonly Vector2 GunAt = new(0f, 4.563f), Muzzle = new(.966f, .1f), Eye = new(3.64f, 1.529f);
        static readonly float[] NozzleX = { -3.291f, -2.361f, -1.419f, -.477f, .477f, 1.419f, 2.355f, 3.291f };
        const float NozzleUp = .599f, Mouth = .389f, NozzleLean = 18f, ThrowUp = 1.014f, ThrowOn = .157f, StrapUp = 3.939f, HullUp = .661f;
        /// The straps they hold, and in which order the places are filled when there are fewer of them.
        static readonly float[] Straps = { -1.774f, -1.162f, -.557f, .599f, 1.805f };
        static readonly int[] Filled = { 2, 4, 0, 3, 1 };
        const float SpareStrap = 1.199f;   // the sixth, that nobody holds
        /// When each picture of a throw gives way to the next: the sixth holds until the spear leaves, at LetsGo.
        static readonly float[] ThrowEnds = { .05f, .1f, .16f, .22f, .27f, LetsGo, .4f, .47f, .55f, .65f, .75f, .86f, Thrown };
        internal const float LetsGo = .34f, Thrown = .96f;
        /// They sway with the bus, all much the same way, nobody quite in step.
        static readonly float[] SwayLate = { 0f, 1.6f, .7f, 2.3f, 1.1f };
        const float SwayRate = 8f, FlameRate = 14f;
        const float FistBack = .17f;   // the raised fist is this far behind his middle
        static readonly Color Shade = new(.015f, .025f, .022f, .95f);

        internal readonly SpriteRenderer Body;   // the near side; its colour is the whole bus's
        readonly SpriteRenderer deck, rail, gun;
        internal FloorShade Shadow { get; private set; }
        readonly SpriteRenderer[] shades = new SpriteRenderer[3];   // one long strip under the jets: a single blot stretched that far fades out at both ends
        readonly SpriteRenderer[] nozzles = new SpriteRenderer[8], flames = new SpriteRenderer[8], shut = new SpriteRenderer[2], men = new SpriteRenderer[Seats], straps = new SpriteRenderer[Seats + 1];
        readonly float[] strapTurn = new float[Seats + 1], strapSpeed = new float[Seats + 1];
        readonly float[] manFace = { 1f, 1f, 1f, 1f, 1f };
        readonly float[] throwing = { -1f, -1f, -1f, -1f, -1f };   // how long he has been at it; below 0: he holds on
        readonly Transform root, chassis;
        float clock, sway, sink, sinkSpeed, tilt, tiltSpeed, lean, gunAngle, gunFace = 1f, recoil, broken = -1f, scale = 1f, up;
        int aboard = Seats;

        internal RhinoBus(Transform parent)
        {
            root = new GameObject("Bus").transform; root.SetParent(parent, false);
            chassis = new GameObject("Chassis").transform; chassis.SetParent(root, false);
            for (int i = 0; i < shades.Length; i++)
            {
                var shade = shades[i] = new GameObject("Shade").AddComponent<SpriteRenderer>();
                shade.transform.SetParent(root, false);
                shade.transform.localPosition = new Vector3((i - 1) * 2.35f, -.07f, 0f);
                shade.transform.localScale = new Vector3(4.4f, .62f, 1f);
                shade.sprite = SceneAmbience.Contact;
                shade.sortingOrder = -10;   // on the floor, with the heroes' own (WorldUtil.Shadow)
                shade.color = Shade;
            }
            deck = Part(chassis, RhinoRigArt.BusDeck, "Deck");
            rail = Part(chassis, RhinoRigArt.BusRail, "Rail");
            gun = Part(chassis, RhinoRigArt.BusGun, "Gun");
            Body = Part(chassis, RhinoRigArt.BusSide, "Near side");
            for (int i = 0; i < 2; i++)
            {
                shut[i] = Part(chassis, RhinoRigArt.BusEye, "Shut eye");
                shut[i].transform.localPosition = new Vector3(i == 0 ? -Eye.x : Eye.x, Eye.y, 0f);
                shut[i].enabled = false;
            }
            for (int i = 0; i < 8; i++)
            {
                nozzles[i] = Part(chassis, RhinoRigArt.BusNozzle, "Nozzle");
                nozzles[i].transform.localPosition = new Vector3(NozzleX[i], NozzleUp, 0f);
                flames[i] = RhinoRigArt.Layer(nozzles[i].transform, RhinoRigArt.BusFlame, "Flame");   // burns by itself, takes no room light
                flames[i].transform.localPosition = new Vector3(0f, -Mouth, 0f);
            }
            for (int i = 0; i < straps.Length; i++)
            {
                straps[i] = Part(rail.transform, RhinoRigArt.BusStrap, "Strap");   // folds down with the rail
                straps[i].transform.localPosition = new Vector3(i < Seats ? Straps[i] : SpareStrap, StrapUp, 0f);
            }
            for (int i = 0; i < Seats; i++) men[i] = Part(chassis, RhinoRigArt.Spearman, "Spearman");
        }

        static SpriteRenderer Part(Transform on, string part, string name)
        {
            var sr = RhinoRigArt.Layer(on, part, name);
            RoomStand.Dress(sr);
            return sr;
        }

        /// The deck's height over the floor under it, as drawn, at `x` along it (scale 1).
        internal float DeckLift(float x) => scale * (DeckUp + up + Mathf.Tan(tilt * Mathf.Deg2Rad) * x);
        /// It comes to rest: the jets take the weight and it swings once.
        internal void Touch(float hard) => sinkSpeed = -hard;

        internal void SetMen(int count) => aboard = Mathf.Clamp(count, 0, Seats);
        internal bool HasMan(int i) { for (int k = 0; k < aboard; k++) if (Filled[k] == i) return true; return false; }
        internal void Pose(int i, bool throws, float face)
        {
            if (throws && throwing[i] < 0f) strapSpeed[i] = -110f * (face != 0f ? face : manFace[i]);   // he lets the strap fly
            throwing[i] = throws ? 0f : -1f;
            if (face != 0f) manFace[i] = face;
        }
        float ManX(int i) => Straps[i] + FistBack * manFace[i];
        /// The middle of the spear he is about to let go of, on screen.
        internal Vector3 Hand(int i) => chassis.TransformPoint(new Vector3(ManX(i) + ThrowOn * manFace[i], DeckUp + .17f + ThrowUp, 0f));

        /// The gun follows a point on screen; true once it looks at it. Null: it comes back to level.
        internal bool Aim(Vector3? at, float dt)
        {
            float want = 0f;
            if (at is { } goal)
            {
                var to = goal - gun.transform.position;
                if (Mathf.Abs(to.x) > .15f) { float face = Mathf.Sign(to.x); if (face != gunFace) { gunFace = face; gunAngle = -gunAngle * .3f; } }
                want = Mathf.Clamp(Mathf.Atan2(to.y, Mathf.Abs(to.x)) * Mathf.Rad2Deg, -72f, 40f);
            }
            gunAngle = Mathf.MoveTowardsAngle(gunAngle, want, 260f * dt);
            return Mathf.Abs(gunAngle - want) < 7f;
        }
        internal Vector3 GunMouth(int barrel) => gun.transform.TransformPoint(new Vector3(Muzzle.x, Muzzle.y + (barrel % 2 == 0 ? .075f : -.085f), 0f));
        internal float GunAngle => gunFace > 0f ? gunAngle : 180f - gunAngle;
        internal void Kick() => recoil = .07f;

        internal void Break() { if (broken < 0f) broken = 0f; }
        /// Its own blast covers all of it.
        internal void Bury()
        {
            foreach (var part in root.GetComponentsInChildren<SpriteRenderer>()) part.sortingOrder = Mathf.Min(part.sortingOrder, deck.sortingOrder);
        }

        /// at: the floor under its middle. above: higher (coming down) or lower (fallen) than it hovers, at scale 1.
        /// lean: how fast it goes of its full speed, -1 to 1 along the room. jets: 0 out, 1 hovering, more when it rushes.
        /// heading: the way it goes (0: both eyes open).
        internal void Place(Vector2 at, float above, float going, float speedUp, float jets, int heading, Color tint, float dt)
        {
            clock += dt;
            scale = DepthBody.Scale(at.y);
            root.position = Floor.Point(at.x, at.y, 0f);
            root.localScale = new Vector3(scale, scale, 1f);
            sinkSpeed += (-sink * 150f - sinkSpeed * 13f) * dt;
            sink = Mathf.Clamp(sink + sinkSpeed * dt, -.22f, .12f);
            float want = broken >= 0f ? 1.6f : Mathf.Clamp(-speedUp * .05f, -1.2f, 1.2f);   // stopping short, the end ahead dips
            tiltSpeed += ((want - tilt) * 50f - tiltSpeed * 10f) * dt;
            tilt = Mathf.Clamp(tilt + tiltSpeed * dt, -1.8f, 1.8f);
            float bob = broken >= 0f ? 0f : Mathf.Sin(clock * 2.1f) * .022f + Mathf.Sin(clock * 3.7f + 1f) * .008f;
            up = above + bob + sink;
            chassis.localPosition = new Vector3(0f, up, 0f);
            chassis.localRotation = Quaternion.Euler(0f, 0f, tilt);
            var dark = Shade; dark.a *= Mathf.Clamp01(1.15f - above * .2f); 
            for (int i = 0; i < shades.Length; i++)
            {
                shades[i].color = dark;
                shades[i].transform.localPosition = new Vector3((i - 1) * 2.35f, -.07f, 0f);
                shades[i].transform.localScale = new Vector3(4.4f, .62f, 1f);
            }
            Shadow = FloorShadow.Rig(root, shades, 1, 9f * scale, root.position, Mathf.Max(0f, up * scale));

            int order = Floor.Order(at.y);
            deck.sortingOrder = order - DeckUnder; rail.sortingOrder = order - RailUnder; gun.sortingOrder = order - GunUnder;
            Body.sortingOrder = order + SideOver;
            deck.color = rail.color = gun.color = Body.color = tint;
            for (int i = 0; i < 2; i++)
            {
                shut[i].enabled = jets <= 0f || heading != 0 && heading > 0 == (i == 0);
                shut[i].sortingOrder = order + SideOver + 1;
                shut[i].color = tint;
            }

            recoil = Mathf.MoveTowards(recoil, 0f, .7f * dt);
            var turn = Quaternion.Euler(0f, 0f, gunAngle * gunFace);
            gun.transform.localPosition = (Vector3)GunAt + turn * new Vector3(-recoil * gunFace, 0f, 0f);
            gun.transform.localRotation = turn;
            gun.transform.localScale = new Vector3(gunFace, 1f, 1f);

            lean = Mathf.MoveTowards(lean, -going * NozzleLean, 90f * dt);
            for (int i = 0; i < 8; i++)
            {
                var nozzle = nozzles[i];
                nozzle.transform.localRotation = Quaternion.Euler(0f, 0f, lean + Mathf.Sin(clock * 5f + i * 1.7f) * .8f);
                nozzle.sortingOrder = order + SideOver - 1;
                nozzle.color = tint;
                float long_ = jets * (.88f + .16f * Mathf.PerlinNoise(clock * 5f, i * 3.1f)) * (.82f + .3f * Mathf.Abs(going));
                var burn = RhinoRigArt.Frames(RhinoRigArt.BusFlame);
                if (burn.Length > 0) flames[i].sprite = burn[(int)(clock * FlameRate + i * 3.3f) % burn.Length];
                flames[i].enabled = long_ > .08f;
                flames[i].transform.localScale = new Vector3(Mathf.Lerp(.7f, 1f, Mathf.Clamp01(jets)), long_, 1f);
                flames[i].sortingOrder = order + SideOver - 2;
            }

            sway += SwayRate * (1f + .35f * Mathf.Abs(going)) * dt;
            for (int i = 0; i < straps.Length; i++)
            {
                bool held = broken < 0f && i < Seats && HasMan(i) && throwing[i] < 0f;
                // an empty one swings on, and is thrown back when the bus pulls away
                strapSpeed[i] += ((held ? 0f : Mathf.Clamp(-speedUp * 1.6f, -22f, 22f) + 3.5f * Mathf.Sin(sway * .52f - i)) - strapTurn[i]) * (held ? 160f : 45f) * dt
                    - strapSpeed[i] * (held ? 16f : 2.2f) * dt;
                strapTurn[i] = Mathf.Clamp(strapTurn[i] + strapSpeed[i] * dt, -38f, 38f);
                straps[i].transform.localRotation = Quaternion.Euler(0f, 0f, strapTurn[i]);
                straps[i].sortingOrder = rail.sortingOrder;
                straps[i].color = tint;
            }
            for (int i = 0; i < Seats; i++)
            {
                var man = men[i];
                man.enabled = HasMan(i);
                if (!man.enabled || broken >= 0f) continue;
                Sprite[] frames;
                int frame;
                if (throwing[i] >= 0f)
                {
                    frames = RhinoRigArt.Frames(RhinoRigArt.SpearmanThrow);
                    for (frame = 0; frame < ThrowEnds.Length - 1 && throwing[i] >= ThrowEnds[frame]; frame++) { }
                    throwing[i] += dt;
                }
                else
                {
                    frames = RhinoRigArt.Frames(RhinoRigArt.Spearman);
                    frame = (int)(sway + SwayLate[i] + (manFace[i] < 0f ? 6f : 0f)) % 12;   // whoever faces the other way still leans the same way
                }
                if (frame < frames.Length) man.sprite = frames[frame];
                man.transform.localPosition = new Vector3(ManX(i), DeckUp + .17f, 0f);
                man.transform.localScale = new Vector3(manFace[i], 1f, 1f);
                man.sortingOrder = order - MenUnder;
                man.color = tint;
            }
            if (broken >= 0f) { broken += dt; ComeOff(); for (int i = 0; i < Seats; i++) if (men[i].enabled) JumpClear(i, order, tint); }
        }

        /// The fall: how far under its hovering height the hull comes to lie.
        internal const float Fallen = HullUp - .1f;

        /// One of them as it breaks: down on his haunches, over the near side to the floor, and away from it before it blows up.
        void JumpClear(int i, int order, Color tint)
        {
            const float Springs = .1f, Lands = .46f, Again = .58f, Gone = .92f;
            float side = Straps[i] < 0f ? -1f : 1f, t = broken - SwayLate[i] * .02f;
            float from = ManX(i), down = Straps[i] * 1.5f + side * 1.3f, off = down + side * 2.6f, x, y;
            float deckNow = DeckUp + .17f, floor = -up - .3f;   // in the chassis's own height
            int frame;
            if (t < Springs) { x = from; y = deckNow; frame = t < Springs * .5f ? 0 : 1; }
            else if (t < Lands)
            {
                float k = (t - Springs) / (Lands - Springs);
                x = Mathf.Lerp(from, down, k); y = Mathf.Lerp(DeckUp + .17f - up, floor, k * k) + 1.5f * k * (1f - k); frame = k < .4f ? 2 : k < .72f ? 3 : 4;
            }
            else if (t < Again) { x = down; y = floor; frame = t < (Lands + Again) * .5f ? 6 : 5; }
            else
            {
                float k = Mathf.Clamp01((t - Again) / (Gone - Again));
                x = Mathf.Lerp(down, off, k); y = floor + 3.2f * k * (1f - k); frame = k < .6f ? 2 : 3;
                tint.a *= Mathf.Clamp01((Gone - t) / .14f);
            }
            var man = men[i];
            var frames = RhinoRigArt.Frames(RhinoRigArt.SpearmanLeap);
            if (frame < frames.Length) man.sprite = frames[frame];
            man.transform.localPosition = new Vector3(x, y, 0f);
            man.transform.localScale = new Vector3(side, 1f, 1f);
            man.sortingOrder = t < Springs ? order - MenUnder : order + Over + i;
            man.color = tint;
        }

        /// The gun and the nozzles come loose as it hits the floor, the rail folds down behind it.
        void ComeOff()
        {
            float floor = .12f - up;   // in the chassis's own height
            float t = Mathf.Max(0f, broken - .12f);
            var from = (Vector3)GunAt;
            float y = from.y + 1.6f * t - 11f * t * t;
            gun.transform.localPosition = new Vector3(from.x + 2.1f * Mathf.Min(t, .72f), Mathf.Max(floor + .5f, y), 0f);
            gun.transform.localRotation = Quaternion.Euler(0f, 0f, -170f * Mathf.Min(t, .72f));
            float fold = Mathf.Clamp01((broken - .2f) / .35f); fold *= fold;
            rail.transform.localPosition = new Vector3(.25f * fold, 1.35f * fold, 0f);
            rail.transform.localScale = new Vector3(1f, 1f - .62f * fold, 1f);
            rail.transform.localRotation = Quaternion.Euler(0f, 0f, -3f * fold);
            for (int i = 0; i < 8; i++)
            {
                float late = Mathf.Max(0f, broken - .05f * ((i * 3) % 8) * .6f), side = i < 4 ? -1f : 1f;
                float out_ = side * (.5f + .3f * Mathf.Abs(i - 3.5f));
                nozzles[i].transform.localPosition = new Vector3(NozzleX[i] + out_ * Mathf.Min(late, .45f), Mathf.Max(floor + .14f, NozzleUp + 1.1f * late - 11f * late * late), 0f);
                nozzles[i].transform.localRotation = Quaternion.Euler(0f, 0f, -side * 200f * Mathf.Min(late, .45f));
            }
        }
    }
}
