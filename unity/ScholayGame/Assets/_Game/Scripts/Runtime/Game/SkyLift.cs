using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 迦翌学妹's flapping-wing plane over a maze room (planning/地牢关卡与装备-2026-12-17.md 第六十五、六十六段): the living come
    /// down a rope ladder (云梯) and leave by it; when the whole party is down, her claw (飞爪) takes everyone out and throws
    /// them back on the camp's landing pad. Only what hangs from above the screen is drawn: the plane itself is in the camp.
    ///
    /// The ladder and the chain are strips bent along a swinging curve (LiftRope), the claw is a head with four fingers on
    /// hinges; all of them stand in the room's light as the heroes do.
    ///
    /// On the machine that runs the heroes (solo, or the co-op host) a lift also moves them: it holds each hero (no input,
    /// no hits), sets its place, height and pose. A co-op guest only draws the ropes, at the places the host's snapshots
    /// bring; the poses come with those snapshots too.
    internal sealed class SkyLift : MonoBehaviour
    {
        internal enum Kind { LadderDown, LadderUp, ClawTake, ClawThrow, LadderHang }

        public const float Rise = 6.5f, Descend = 1.0f, Stagger = .18f, Retract = .35f;
        public const float ClawDown = .7f, ClawGrip = .25f, ClawUp = 1.3f;
        public static float ClawSeconds => ClawDown + ClawGrip + ClawUp + .2f;
        // down the ladder: unrolled at once, then hand under hand to LetGo above the floor, and a drop
        const float Unroll = .24f, Climb = .8f, LetGo = .62f;
        // up the ladder: it falls, the hero turns and grabs it, climbs while it is hauled up
        internal const float UpFall = .3f;
        const float UpMount = .3f, UpClimb = 1.1f, Grabbed = .3f;
        // the claw's throw: in from above with the hero in it, opens, the fall, flat on the ground until the hero may move
        const float ThrowIn = .5f, ThrowFall = .28f, ThrowLie = .3f, ThrowHigh = .75f, ThrowTop = 7.5f;
        public const float UpSeconds = UpFall + UpMount + UpClimb;
        /// How long `heroes` ladders let down one after the other take to carry everyone out of sight.
        internal static float UpTime(int heroes) => UpSeconds + Stagger * Mathf.Max(0, heroes - 1) + .1f;
        public const float ThrowSeconds = ThrowIn + ThrowFall + ThrowLie;

        static readonly HashSet<PlayerController> held = new();
        /// The claw has taken the party: the next camp begins with the throw (LevelDirector.ThrownOnThePad).
        internal static bool CarriedOff;
        /// Co-op 分头行动: whether this machine shows the room the hero is in (LanWorld sets it); null = always.
        internal static Func<PlayerController, bool> ShowFor;
        /// The hero is on the ladder or in the claw: it takes no input and no hits.
        internal static bool Holding(PlayerController p) => p && held.Contains(p);

        sealed class Line
        {
            internal PlayerController actor;      // moved by this lift (authority), or null
            internal Rider rider;                 // or a hero nobody plays, who comes down with the air-drop (DownWith)
            internal float high = Rise, climb = Climb;   // where the way down begins, and how long it takes to LetGo
            internal string hero;                 // whose back the claw holds (GripOf)
            internal Func<Vector3?> at;           // x, depth, height of whoever hangs on it; null = nobody (gone offline)
            internal float delay, baseX, depth, height, seed, facing = 1f;
            internal bool placed, freed;
            internal bool hung;                   // up a ladder that hung there already (WayUp): the hero steps over to it from here
            internal float fromX, fromDepth;
            internal int beat;                    // the sounds and dust already given
            internal Transform root;
            internal LiftRope rope;
            internal SpriteRenderer head, left, right, front, back, shade;
        }

        /// 同行的主角 who is no fighter here: its idle player (and body) and the two clips.
        internal struct Rider { internal NpcIdle npc; internal LayeredClip climb, land; }
        /// One after the other, each on a ladder of its own; from the first ladder to the last one standing 2.1 s for three.
        internal const float RiderStagger = .45f, RiderClimb = 1f;
        Func<bool> until;                         // the ladders wait for this (the crate on the floor)

        /// The heroes nobody plays come down where they stand (主创 12-22: with the air-drop, never running in from a door);
        /// the ladders fall once `ready` says so. They stay out of sight above until then. Solo only.
        internal static SkyLift DownWith(Transform parent, IList<Rider> riders, Func<bool> ready)
        {
            var go = new GameObject("云梯同行");
            go.transform.SetParent(parent, false);
            var lift = go.AddComponent<SkyLift>();
            lift.kind = Kind.LadderDown; lift.until = ready;
            for (int i = 0; i < riders.Count; i++)
            {
                var r = riders[i];
                var body = r.npc.Body;
                var line = new Line { rider = r, delay = i * RiderStagger, seed = i * 1.7f, climb = RiderClimb, baseX = body.x, depth = body.depth, placed = true };
                line.at = () => r.npc ? new Vector3(body.x, body.depth, body.height) : null;
                lift.Build(line, go.transform);
                lift.lines.Add(line);
            }
            lift.Tick(0f);
            return lift;
        }

        /// The people of a story climb away (StoryTheatre), each on a ladder of its own; the first takes the one that hangs at
        /// `hung`. They stay up there until the lift is destroyed. Every machine moves its own.
        internal static SkyLift UpWith(Transform parent, IList<Rider> riders, Vector2? hung = null)
        {
            var go = new GameObject("云梯剧情");
            go.transform.SetParent(parent, false);
            var lift = go.AddComponent<SkyLift>();
            lift.kind = Kind.LadderUp;
            for (int i = 0; i < riders.Count; i++)
            {
                var r = riders[i];
                var body = r.npc.Body;
                var line = new Line { rider = r, delay = i * RiderStagger, seed = i * 1.7f, baseX = body.x, depth = body.depth, fromX = body.x, fromDepth = body.depth, placed = true };
                line.at = () => r.npc ? new Vector3(body.x, body.depth, body.height) : null;
                if (i == 0 && hung is { } spot) { line.hung = true; line.beat = 1; line.delay = -UpFall; line.baseX = spot.x; line.depth = spot.y; }
                lift.Build(line, go.transform);
                lift.lines.Add(line);
            }
            lift.Tick(0f);
            return lift;
        }
        internal static float RidersUp(int riders) => UpSeconds + RiderStagger * Mathf.Max(0, riders - 1) + .1f;

        Kind kind;
        bool Claws => kind is Kind.ClawTake or Kind.ClawThrow;
        float t, dark;
        bool view;                                // a co-op guest's: it only draws
        readonly List<Line> lines = new();

        /// Heroes come down the ladder into this room; `actors` are moved, held until they stand.
        internal static SkyLift Ladder(Transform parent, IList<PlayerController> actors) => Make(parent, Kind.LadderDown, actors, null);
        /// Heroes leave by the ladder: it falls beside them, they climb and are hauled up with it. They stay up there, held,
        /// until the room goes (UpSeconds, plus Stagger for each hero after the first).
        /// `hung`: the first of them takes the ladder that hangs there (WayUp).
        internal static SkyLift Up(Transform parent, IList<PlayerController> actors, Vector2? hung = null)
        {
            foreach (var a in actors) if (a) a.GetOffForLift();   // out of a car, out of a form, before the places are read
            return Make(parent, Kind.LadderUp, actors, null, hung);
        }
        /// The way out of a won boss room (WayUp): a ladder falls to this spot and hangs there until it is taken away.
        internal static SkyLift Hang(Transform parent, float x, float depth) =>
            Make(parent, Kind.LadderHang, null, new (string, Func<Vector3?>)[] { (null, () => new Vector3(x, depth, 0f)) });
        /// The hanging ladder has reached the floor.
        internal bool Down => kind == Kind.LadderHang && t >= UpFall;
        /// Nothing lifts it: it boards the ornithopter (CampFlight) and takes no more part in the camp.
        internal static void Hold(PlayerController p) { p.GetOffForLift(); held.Add(p); }
        /// Let go of this hero where it stands: gone offline on the way up, or the party stays after all.
        internal static void Release(PlayerController p)
        {
            if (!held.Remove(p)) return;
            foreach (var lift in FindObjectsByType<SkyLift>(FindObjectsSortMode.None))
                foreach (var line in lift.lines)
                {
                    if (line.actor != p) continue;
                    p.Body.height = 0f; p.Body.x = line.baseX;
                    lift.lines.Remove(line);
                    if (line.root) Destroy(line.root.gameObject);
                    if (lift.lines.Count == 0) Destroy(lift.gameObject);
                    break;
                }
        }
        /// The claw takes these heroes (the whole party, down) up and away.
        internal static SkyLift Claw(Transform parent, IList<PlayerController> actors) => Make(parent, Kind.ClawTake, actors, null);
        /// The claw throws these heroes down where they stand (the camp's landing pad, after a fall).
        internal static SkyLift Throw(Transform parent, IList<PlayerController> actors) => Make(parent, Kind.ClawThrow, actors, null);
        /// A co-op guest's view of the host's ladder or claw: one line per seat that has a hero.
        internal static SkyLift View(Transform parent, Kind kind, IList<(string hero, Func<Vector3?> at)> seats, Vector2? hung = null) =>
            Make(parent, kind, null, seats, hung);

        static SkyLift Make(Transform parent, Kind kind, IList<PlayerController> actors, IList<(string hero, Func<Vector3?> at)> seats, Vector2? hung = null)
        {
            var go = new GameObject(kind switch { Kind.LadderDown => "云梯", Kind.LadderUp => "云梯上", Kind.LadderHang => "云梯挂着", Kind.ClawTake => "飞爪", _ => "飞爪扔下" });
            go.transform.SetParent(parent, false);
            var lift = go.AddComponent<SkyLift>();
            lift.kind = kind;
            if (kind == Kind.ClawTake && actors != null) CarriedOff = true;
            lift.view = actors == null;
            if (lift.view && (kind == Kind.ClawTake || kind == Kind.LadderUp)) lift.t = -.1f;   // a guest draws the host's heroes that much later
            int n = actors?.Count ?? seats.Count;
            for (int i = 0; i < n; i++)
            {
                var line = new Line { delay = i * Stagger, seed = i * 1.7f };
                if (actors != null)
                {
                    var a = actors[i];
                    if (!a) continue;
                    line.actor = a; line.hero = a.Def?.id;
                    line.facing = a.Facing >= 0f ? 1f : -1f;
                    line.baseX = a.Body.x; line.depth = a.Depth; line.placed = true;
                    line.at = () => a && a.gameObject.activeInHierarchy ? new Vector3(a.X, a.Depth, a.Body.height) : null;
                    held.Add(a);
                }
                else (line.hero, line.at) = seats[i];
                line.fromX = line.baseX; line.fromDepth = line.depth;
                if (i == 0 && hung is { } spot)
                {
                    line.hung = line.placed = true; line.beat = 1;
                    line.delay = -UpFall;   // it is down already
                    line.baseX = spot.x; line.depth = spot.y;
                }
                lift.Build(line, go.transform);
                lift.lines.Add(line);
            }
            lift.Tick(0f);
            foreach (var line in lift.lines) if (line.actor) line.actor.Body.Sync();
            return lift;
        }

        // ---- the art, 100 px a unit, drawn beside the 161 px 牛犀犀
        static Sprite Part(ref Sprite cache, string id, Vector2 pivot)
        {
            if (cache) return cache;
            var src = GameSprites.Get(id);
            if (!src) return null;
            return cache = Sprite.Create(src.texture, src.rect, pivot, 100f, 0, SpriteMeshType.FullRect);
        }
        static Sprite headArt, sideArt, frontArt;

        void Build(Line line, Transform parent)
        {
            line.root = new GameObject("绳").transform;
            line.root.SetParent(parent, false);
            line.rope = LiftRope.Build(line.root, Claws ? "lift-chain" : "lift-ladder");
            line.shade = WorldUtil.Rect(line.root, "影", Vector3.zero, Vector2.one, Color.clear, -11);
            line.shade.sprite = SceneAmbience.Soft;
            if (!Claws) return;
            line.back = Piece(line.root, "后指", Part(ref frontArt, "lift-claw-front", FrontHinge));
            line.head = Piece(line.root, "爪头", Part(ref headArt, "lift-claw-head", HeadRing));
            line.left = Piece(line.root, "左指", Part(ref sideArt, "lift-claw-side", SideHinge));
            line.right = Piece(line.root, "右指", Part(ref sideArt, "lift-claw-side", SideHinge));
            line.front = Piece(line.root, "前指", Part(ref frontArt, "lift-claw-front", FrontHinge));
            line.back.color = Color.white;   // the look the lead passed: until 12-23 the shader dropped this tint, and it stays undimmed
        }

        static SpriteRenderer Piece(Transform parent, string name, Sprite sprite)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            if (ActorLighting.SharedMaterial) r.sharedMaterial = ActorLighting.SharedMaterial;
            return r;
        }

        // where the parts hang, in fractions of their pictures and units of the head's own space (its ring at 0,0)
        static readonly Vector2 HeadRing = new(.502f, .95f), SideHinge = new(.807f, .905f), FrontHinge = new(.521f, .906f);
        const float HingeX = .23f, HingeY = -.75f;
        /// The claw's ring above the floor when it holds the hero's back: lying, and hanging with the toes on the floor
        /// (measured on the pictures: the back's top in claw-grab's first frame and in claw-hang, plus .82).
        static (float lying, float hanging) GripOf(string hero) => hero switch
        {
            "gorilla" => (1.74f, 2.45f),
            "giraffe" => (1.69f, 2.22f),
            "zebra" => (1.42f, 1.81f),
            _ => (1.68f, 2.5f),
        };

        static float SkyY
        {
            get
            {
                var cam = Camera.main;
                return cam ? cam.transform.position.y + cam.orthographicSize + 1f : 12f;
            }
        }

        void Update() { if (!view) Tick(Time.deltaTime); }
        /// A guest hangs its ropes on the heroes after they have been drawn in their places for this frame.
        void LateUpdate() { if (view) Tick(Time.deltaTime); }

        void Tick(float dt)
        {
            // the way in waits for the loading screen to clear, or it would be half over before anyone sees it
            if (t <= 0f && dt > 0f && kind is Kind.LadderDown or Kind.ClawThrow && (dark += Time.unscaledDeltaTime) < 2f && Waits()) dt = 0f;
            if (until != null && dt > 0f) { if (until()) until = null; else dt = 0f; }
            t += dt;
            bool busy = false;
            foreach (var line in lines)
            {
                float local = t - line.delay;
                if (!line.placed && line.at() is { } first) { line.baseX = first.x; line.depth = first.y; line.placed = true; }
                busy |= kind switch
                {
                    Kind.LadderDown => LadderDown(line, local),
                    Kind.LadderUp => LadderUp(line, local),
                    Kind.LadderHang => LadderHang(line, local),
                    Kind.ClawTake => ClawTake(line, local, dt),
                    _ => ClawThrow(line, local),
                };
            }
            if (!busy && t > .1f) Finish();
        }

        /// On the machine that moves the heroes, its own loading screen; on a guest, the host's hero still hanging at the top.
        bool Waits()
        {
            foreach (var line in lines)
            {
                if (line.actor || line.rider.npc) return LoadingScreen.Dark;
                if (line.at() is { } seat) return dark < .1f || seat.z >= (kind == Kind.ClawThrow ? ThrowTop : Rise) - .02f;
            }
            return LoadingScreen.Dark;
        }

        static float Ease(float k) { k = Mathf.Clamp01(k); return k * k * (3f - 2f * k); }
        /// A swing that dies down.
        static float Ring(float time, float hertz, float decay) => time <= 0f ? 0f : Mathf.Sin(time * hertz * 2f * Mathf.PI) * Mathf.Exp(-decay * time);

        /// The place this line stands at and whether to draw it at all.
        bool Where(Line line, out float ground, out float sky, out float scale, out int order)
        {
            var pos = line.at();
            if (line.actor && ShowFor != null && !ShowFor(line.actor)) pos = null;   // in a room this machine does not show
            if (pos != null) { if (!line.hung) line.depth = pos.Value.y; line.height = pos.Value.z; }
            bool on = line.placed && (pos != null || line.freed || (Claws && !line.actor));
            line.root.gameObject.SetActive(on);
            ground = DepthBody.ScreenY(line.depth); sky = SkyY; scale = DepthBody.Scale(line.depth);
            order = DepthBody.Order(line.depth);
            return on;
        }

        void Beat(Line line, int number, GameAudio.Cue cue, float gain = 1f)
        {
            if (line.beat >= number) return;
            line.beat = number;
            if (line.root.gameObject.activeSelf) GameAudio.At(cue, line.baseX, louder: gain);   // every machine plays its own
        }

        static void Dust(DepthBody body, float width)
        {
            var at = body.GroundPoint;
            FxClip.Play("land-dust", at, body.SortingOrder - 1, width: width * 1.5f, share: true);
            FxClip.Play("hop-dust", at + new Vector3(-width * .42f, .02f, 0f), body.SortingOrder + 8, width: width * .62f, share: true);
            FxClip.Play("hop-dust", at + new Vector3(width * .42f, .02f, 0f), body.SortingOrder + 8, width: width * .62f, flip: true, share: true);
            GameAudio.Action(GameAudio.Cue.Land, body.x);
        }

        void Shade(Line line, float x, float ground, float width, float near)
        {
            line.shade.transform.position = new Vector3(x, ground + .02f, 0);
            var size = line.shade.sprite.bounds.size;
            line.shade.transform.localScale = new Vector3(width * (1.5f - .5f * near) / size.x, width * .34f / size.y, 1f);
            line.shade.color = new Color(.015f, .025f, .022f, .6f * near);
        }

        // ------------------------------------------------------------------ 云梯
        /// The ladder's sideways place at `up` units above its foot: the whole of it swings from the sky, a ripple runs
        /// down it, and below the hero, where nothing pulls it straight, the ripple is bigger.
        static float Sway(Line line, float local, float up, float length, float hero)
        {
            float low = Mathf.Clamp01(1f - up / Mathf.Max(1f, length));   // 0 in the sky, 1 at the foot
            float swing = .34f * low * Ring(local + .08f, .95f, 1.5f);
            float loose = Mathf.Clamp01((hero - up) / 1.6f);               // below the hero
            float ripple = (.05f + .26f * loose) * low * Mathf.Exp(-1.4f * Mathf.Max(0f, local)) *
                Mathf.Sin(local * 15f - up * 2.1f + line.seed);
            // whoever climbs rocks it from side to side
            float rock = hero > .05f && hero < 8.5f ? .07f * Mathf.Sin(local * 8.5f + line.seed) * Mathf.Sqrt(low) : 0f;
            return swing + ripple + rock;
        }

        bool LadderDown(Line line, float local)
        {
            var a = line.actor;
            if (a && !line.freed)
            {
                float k = Mathf.Clamp01(local / Climb), drop = Mathf.Clamp01((local - Climb) / (Descend - Climb));
                float h = local < Climb ? Mathf.Lerp(Rise, LetGo, 1f - Mathf.Pow(1f - k, 1.7f)) : LetGo * (1f - drop * drop);
                a.Body.height = h;
                float length = SkyY - DepthBody.ScreenY(a.Depth);
                a.Body.x = line.baseX + Sway(line, local, h + 1f, length, h) * Ease(h / LetGo);
                if (local < Climb) a.LiftPose(PlayerController.LadderClimb, Mathf.FloorToInt(h / 1.7f * 8f), true);
                else a.LiftPose(PlayerController.LadderLand, Mathf.Min(2, Mathf.FloorToInt(drop * 3f)));
                if (local >= Descend)
                {
                    a.Body.height = 0f; a.Body.x = line.baseX;
                    held.Remove(a);
                    line.freed = true;
                    a.LiftRelease(PlayerController.LadderLand, 3);
                    Dust(a.Body, 1.5f);
                }
            }
            var npc = line.rider.npc;
            if (npc && !line.freed) Ride(line, local);
            float descend = line.climb + Descend - Climb;
            if (!Where(line, out float ground, out float sky, out float scale, out int order)) return local < descend + Retract;
            if (!a && !npc && line.height > .05f && line.at() is { } seat)   // a guest: hang the ladder where the host's hero hangs on it
                line.baseX = Mathf.Lerp(line.baseX, seat.x - Sway(line, local, line.height + 1f, sky - ground, line.height) * Ease(line.height / LetGo), .2f);
            // it unrolls ahead of the hero, reaches the floor, and is pulled up with a jerk once the hero is off
            if (local > 0f) Beat(line, 1, GameAudio.Cue.RopeDrop);
            float roll = Mathf.Clamp01(local / Unroll), pull = Mathf.Clamp01((local - descend) / Retract);
            float foot = Mathf.Lerp(ground + line.high - .4f, ground + .04f, roll * roll);
            if (pull > 0f) { foot = Mathf.Lerp(ground + .04f, sky, pull * pull); Beat(line, 2, GameAudio.Cue.RopeHaul, .8f); }
            float hero = line.freed || pull > 0f ? 9f : line.height;
            float kick = pull > 0f ? .4f : 0f;
            line.rope.Draw(foot, sky, scale, order - 6, s =>
                line.baseX + Sway(line, local, s + (foot - ground), sky - ground, hero) + kick * Ring(pull * Retract, 2.4f, 1f) * Mathf.Clamp01(1f - s / 3f));
            Shade(line, line.baseX, ground, 1.1f, Mathf.Clamp01(1f - (foot - ground) / 2.4f) * .7f);
            return local < descend + Retract;
        }

        /// The same way down as a hero's, from above the top of the screen: the room is in plain sight all the while.
        void Ride(Line line, float local)
        {
            var r = line.rider;
            var body = r.npc.Body;
            float length = SkyY - DepthBody.ScreenY(body.depth), fall = Descend - Climb;
            if (local <= 0f) line.high = Mathf.Max(Rise, length);   // the camera follows the player until it starts
            r.npc.Aloft(local <= 0f);
            float k = Mathf.Clamp01(local / line.climb), drop = Mathf.Clamp01((local - line.climb) / fall);
            float h = local < line.climb ? Mathf.Lerp(line.high, LetGo, 1f - Mathf.Pow(1f - k, 1.7f)) : LetGo * (1f - drop * drop);
            body.height = h;
            body.x = line.baseX + Sway(line, local, h + 1f, length, h) * Ease(h / LetGo);
            if (local < line.climb) r.npc.Pose(r.climb, Mathf.FloorToInt(h / 1.7f * 8f), true);
            else r.npc.Pose(r.land, Mathf.Min(2, Mathf.FloorToInt(drop * 3f)));
            if (local < line.climb + fall) return;
            Stand(line);
            r.npc.Release(r.land, 3);
            Dust(body, 1.5f);
        }

        static void Stand(Line line)
        {
            line.freed = true;
            if (!line.rider.npc) return;
            line.rider.npc.Aloft(false);
            line.rider.npc.Body.height = 0f; line.rider.npc.Body.x = line.baseX;
        }

        bool LadderUp(Line line, float local)
        {
            var a = line.actor;
            float mount = Mathf.Clamp01((local - UpFall) / UpMount), v = Mathf.Clamp01((local - UpFall - UpMount) / UpClimb);
            float h = Grabbed * Ease(mount * 2f - 1f) + 11.4f * Mathf.Pow(v, 1.9f);
            float swing = line.hung ? local - UpFall - .08f : local;   // one that hangs still starts to swing as it is grabbed
            if (a)
            {
                float over = 1f - Ease(mount * 1.6f);   // the step over to a ladder that hangs there
                a.Body.height = h;
                if (line.hung) a.Body.depth = Mathf.Lerp(line.depth, line.fromDepth, over);
                a.Body.x = line.baseX + (line.fromX - line.baseX) * over + Sway(line, swing, h + 1f, SkyY - DepthBody.ScreenY(a.Depth), h) * Ease((h - Grabbed) / 1f);
                if (v > 0f) a.LiftPose(PlayerController.LadderClimb, Mathf.FloorToInt(h / 1.7f * 8f), true);
                else a.LiftPose(PlayerController.LadderMount, Mathf.FloorToInt(mount * 4.99f));
            }
            if (line.rider.npc && local > 0f)
            {
                var body = line.rider.npc.Body;
                float over = 1f - Ease(mount * 1.6f);
                body.height = h;
                if (line.hung) body.depth = Mathf.Lerp(line.depth, line.fromDepth, over);
                body.x = line.baseX + (line.fromX - line.baseX) * over + Sway(line, swing, h + 1f, SkyY - DepthBody.ScreenY(body.depth), h) * Ease((h - Grabbed) / 1f);
                if (v > 0f || !line.rider.land) line.rider.npc.Pose(line.rider.climb, Mathf.FloorToInt(h / 1.7f * 8f), true);
                else line.rider.npc.Pose(line.rider.land, Mathf.FloorToInt(mount * 4.99f));   // on the way up `land` is the mount
            }
            if (!Where(line, out float ground, out float sky, out float scale, out int order)) return true;
            if (!a && !line.rider.npc && !line.hung && v <= 0f && line.at() is { } seat) line.baseX = seat.x;   // a guest sees the hero reach its spot a moment later
            if (local > 0f) Beat(line, 1, GameAudio.Cue.RopeDrop);
            if (v > 0f) Beat(line, 2, GameAudio.Cue.RopeHaul);
            float roll = line.hung ? 1f : Mathf.Clamp01(local / UpFall);
            float foot = v > 0f ? ground + Mathf.Max(.04f, line.height - 1.5f) : Mathf.Lerp(sky, ground + .04f, roll * roll);
            line.rope.Draw(foot, sky, scale, order - 6, s => line.baseX + Sway(line, swing, s + (foot - ground), sky - ground, line.height));
            Shade(line, line.baseX, ground, 1.1f, Mathf.Clamp01(1f - (foot - ground) / 2.4f) * .7f);
            return !view || local < UpSeconds + .4f;   // up there, held, until the room goes
        }

        /// It falls, its swing dies down, and then it only stirs in the air.
        bool LadderHang(Line line, float local)
        {
            if (!Where(line, out float ground, out float sky, out float scale, out int order)) return true;
            if (local > 0f) Beat(line, 1, GameAudio.Cue.RopeDrop);
            float roll = Mathf.Clamp01(local / UpFall), length = sky - ground;
            float foot = Mathf.Lerp(sky, ground + .04f, roll * roll);
            line.rope.Draw(foot, sky, scale, order - 6, s =>
            {
                float up = s + (foot - ground);
                return line.baseX + Sway(line, local, up, length, 0f) + .09f * Mathf.Clamp01(1f - up / length) * Mathf.Sin(local * 1.5f - up * .25f);
            });
            Shade(line, line.baseX, ground, 1.1f, Mathf.Clamp01(1f - (foot - ground) / 2.4f) * .7f);
            return true;
        }

        // ------------------------------------------------------------------ 飞爪
        bool ClawTake(Line line, float local, float dt)
        {
            float lift = local - ClawDown - ClawGrip;
            const float Off = .34f;   // the back comes up, the body folds over the claw, the toes leave the floor
            float fold = Mathf.Clamp01(lift / Off), up = Mathf.Clamp01((lift - Off) / (ClawUp - Off));
            float carry = (Rise + 4f) * up * up;
            // the load swings under the plane: slow, wider as the chain gets going, with the jerk of the start in it
            float swing = lift <= 0f ? 0f : .3f * Mathf.Sin(lift * 5.2f) * Ease(lift / .5f);
            var a = line.actor;
            if (a)
            {
                if (lift <= 0f) a.LiftFall(dt);
                else if (fold < 1f) a.LiftPose(PlayerController.ClawGrab, Mathf.FloorToInt(fold * 4.99f));
                else a.LiftPose(PlayerController.ClawHang, Mathf.FloorToInt((lift - Off) * 11f), true);
                a.Body.height = carry;
                a.Body.x = line.baseX + swing * Ease(fold);
            }
            if (!Where(line, out float ground, out float sky, out float scale, out int order)) return local < ClawSeconds;
            if (!a && line.at() is { } seat) { carry = line.height; if (lift > 0f) swing = seat.x - line.baseX; }
            if (local > 0f) Beat(line, 1, GameAudio.Cue.ClawChain);
            if (local > ClawDown + ClawGrip * .35f) Beat(line, 2, GameAudio.Cue.ClawClamp);

            float down = Mathf.Clamp01(local / ClawDown), grip = Mathf.Clamp01((local - ClawDown) / ClawGrip);
            var (lying, hanging) = GripOf(line.hero);
            float low = ground + lying * scale;
            float ring = local < ClawDown
                ? Mathf.Lerp(sky + .8f, low, 1f - Mathf.Pow(1f - down, 2.2f)) + .22f * Ring(local - ClawDown * .62f, 3.2f, 7f)
                : ground + Mathf.Lerp(lying, hanging, Ease(fold)) * scale + carry - .07f * Mathf.Sin(grip * Mathf.PI);
            float x = line.baseX + (lift > 0f ? swing : .42f * Ring(local + .1f, 1.2f, 2.2f) * (1f - down * .6f));
            // the fingers spread on the way down, snap shut past the body and settle, then the weight tightens them
            float open = local < ClawDown ? Mathf.Lerp(6f, 34f, Ease(down * 1.6f))
                : Mathf.Lerp(34f, -3f, Mathf.Pow(grip, 2.4f)) + 5f * Ring(lift + ClawGrip * .1f, 7f, 9f) - 3f * Ease(fold);
            // the chain hangs slack for the moment the claw lies on the body, and snaps straight with the load
            float slack = local < ClawDown ? .1f * down : lift < 0f ? .2f : .2f * Ring(lift + .05f, 5f, 8f);
            DrawClaw(line, x, ring, sky, ground, scale, order, open, slack, local);
            Shade(line, line.baseX, ground, 1.2f, lift > Off ? 0f : Mathf.Clamp01(1f - (ring - low) / 3.5f) * .6f);
            return local < ClawSeconds;
        }

        bool ClawThrow(Line line, float local)
        {
            float into = Mathf.Clamp01(local / ThrowIn), fall = Mathf.Clamp01((local - ThrowIn) / ThrowFall);
            float face = line.facing;
            // it comes in on a swing from behind and lets go as it swings forward
            float path = local < ThrowIn ? Mathf.Lerp(-2.1f, -.95f, Ease(into)) : -.95f + .5f * Mathf.Sin((local - ThrowIn) * 4.4f);
            float carry = Mathf.Lerp(ThrowTop, ThrowHigh, 1f - Mathf.Pow(1f - into, 2f));
            var a = line.actor;
            if (a && !line.freed)
            {
                if (local < ThrowIn)
                {
                    a.Body.height = carry; a.Body.x = line.baseX + path * face;
                    a.LiftPose(PlayerController.ClawHang, Mathf.FloorToInt(Mathf.Max(0f, local) * 11f), true);
                }
                else
                {
                    a.Body.height = ThrowHigh * (1f - fall * fall);
                    a.Body.x = line.baseX - .95f * (1f - fall) * face;
                    float lie = local - ThrowIn - ThrowFall;
                    a.LiftPose(PlayerController.ClawThrown, lie < 0f ? Mathf.FloorToInt(fall * 3.99f) : Mathf.Min(6, 4 + Mathf.FloorToInt(lie * 10f)));
                    if (lie >= 0f && line.beat < 3)
                    {
                        line.beat = 3;
                        Dust(a.Body, 2.1f);
                        GameFeel.Shake(.08f, .1f);
                    }
                    if (local >= ThrowSeconds)
                    {
                        a.Body.height = 0f; a.Body.x = line.baseX;
                        held.Remove(a);
                        line.freed = true;
                        a.LiftRelease(PlayerController.ClawThrown, 7);
                    }
                }
            }
            if (!Where(line, out float ground, out float sky, out float scale, out int order)) return local < ThrowSeconds;
            if (!a && local < ThrowIn && line.at() is { } seat) { line.baseX = seat.x - path * face; carry = line.height; }   // a guest: where the host's hero hangs
            if (local > 0f) Beat(line, 1, GameAudio.Cue.ClawChain);
            if (local > ThrowIn) Beat(line, 2, GameAudio.Cue.ClawClamp, .7f);
            float leave = Mathf.Clamp01((local - ThrowIn - .2f) / .7f);
            float ring = ground + GripOf(line.hero).hanging * scale + carry + .3f * Ring(local - ThrowIn, 2.6f, 5f) + (sky - ground) * leave * leave;
            float open = local < ThrowIn ? -5f : Mathf.Lerp(-5f, 38f, Mathf.Clamp01((local - ThrowIn) / .09f)) - 24f * leave;
            DrawClaw(line, line.baseX + path * face, ring, sky, ground, scale, order, open, local < ThrowIn ? 0f : .16f * Ring(local - ThrowIn, 4f, 6f), local);
            Shade(line, line.baseX, ground, .8f, 0f);
            return local < ThrowIn + .95f;
        }

        void DrawClaw(Line line, float x, float ring, float sky, float ground, float scale, int order, float open, float slack, float local)
        {
            // the chain is fixed up in the plane over baseX: the claw leans with it
            float tall = Mathf.Max(.01f, sky - ring), lean = Mathf.Atan2(x - line.baseX, Mathf.Max(3f, sky + 3f - ring)) * Mathf.Rad2Deg;
            line.rope.Draw(ring - .06f * scale, sky, scale, order + 11, s =>
            {
                float k = Mathf.Clamp01(s / tall);
                return Mathf.Lerp(x, line.baseX, k * tall / (tall + 3f)) + slack * Mathf.Sin(k * Mathf.PI * 2f) * (1f - k * .4f);
            });
            var turn = Quaternion.Euler(0f, 0f, lean);
            var at = new Vector3(x, ring, 0f);
            void Put(SpriteRenderer r, Vector2 hinge, float angle, float flip, float length, int layer)
            {
                if (!r) return;
                r.transform.SetPositionAndRotation(at + turn * (Vector3)(hinge * scale), turn * Quaternion.Euler(0f, 0f, angle));
                r.transform.localScale = new Vector3(flip * scale, length * scale, 1f);
                r.sortingOrder = layer;
            }
            float spread = Mathf.InverseLerp(-6f, 36f, open);
            Put(line.back, new Vector2(0f, HingeY + .03f), 0f, 1f, Mathf.Lerp(.92f, .74f, spread), order - 6);
            Put(line.head, Vector2.zero, 0f, 1f, 1f, order + 12);
            Put(line.left, new Vector2(-HingeX, HingeY), -open, 1f, 1f, order + 13);
            Put(line.right, new Vector2(HingeX, HingeY), open, -1f, 1f, order + 13);
            Put(line.front, new Vector2(0f, HingeY - .02f), 0f, 1f, Mathf.Lerp(1f, .78f, spread), order + 14);
        }

        void Finish()
        {
            // (one let go already may be on its next ladder by now: that hold is not this lift's)
            foreach (var line in lines) if (line.actor && !line.freed && kind == Kind.LadderDown) { line.actor.Body.height = 0f; held.Remove(line.actor); }
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            bool roomGoes = !gameObject.scene.isLoaded;   // everyone goes with it: nobody is left to stand up
            foreach (var line in lines)
            {
                if (line.actor && !line.freed) held.Remove(line.actor);
                if (roomGoes) continue;
                if (line.rider.npc && !line.freed) { Stand(line); line.rider.npc.Release(null, 0); }   // cut short: it stands there
            }
        }
    }

    /// A long picture hung from above and bent along a curve: 云梯's ropes and rungs, 飞爪's chain. The picture's foot is its
    /// bottom edge; it is long enough for the tallest room, and only as much of it as hangs on the screen is drawn.
    internal sealed class LiftRope : MonoBehaviour
    {
        const int Rows = 72;
        Mesh mesh;
        Material material;
        MeshRenderer mr;
        float wide, tall;
        readonly Vector3[] points = new Vector3[(Rows + 1) * 2];
        readonly Vector2[] uv = new Vector2[(Rows + 1) * 2];

        internal static LiftRope Build(Transform parent, string id)
        {
            var go = new GameObject("索", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            var rope = go.AddComponent<LiftRope>();
            rope.mr = go.GetComponent<MeshRenderer>();
            var art = GameSprites.Get(id);
            rope.mr.enabled = art;
            if (!art) return rope;
            rope.wide = art.rect.width / 100f; rope.tall = art.rect.height / 100f;
            rope.material = ActorLighting.SharedMaterial ? new Material(ActorLighting.SharedMaterial) : new Material(Shader.Find("Sprites/Default"));
            rope.material.mainTexture = art.texture;
            rope.mr.sharedMaterial = rope.material;
            rope.mesh = new Mesh { name = id };
            rope.mesh.MarkDynamic();
            var white = new Color[rope.points.Length];
            var tri = new int[Rows * 6];
            for (int i = 0; i < white.Length; i++) white[i] = Color.white;
            for (int i = 0, n = 0; i < Rows; i++)
            {
                int v = i * 2;
                tri[n++] = v; tri[n++] = v + 2; tri[n++] = v + 1; tri[n++] = v + 1; tri[n++] = v + 2; tri[n++] = v + 3;
            }
            rope.mesh.vertices = rope.points; rope.mesh.uv = rope.uv; rope.mesh.colors = white; rope.mesh.triangles = tri;
            go.GetComponent<MeshFilter>().sharedMesh = rope.mesh;
            return rope;
        }

        /// Hang it from `sky` down to `foot`; `x` gives its sideways place at a height above the foot.
        internal void Draw(float foot, float sky, float scale, int order, Func<float, float> x)
        {
            if (!mesh) return;
            float length = Mathf.Min(sky - foot, tall * scale);
            mr.enabled = length > .05f;
            if (!mr.enabled) return;
            mr.sortingOrder = order;
            float step = length / Rows, half = wide * scale * .5f;
            for (int i = 0; i <= Rows; i++)
            {
                float s = i * step;
                var along = new Vector2(x(s + .04f) - x(s - .04f), .08f).normalized;
                var side = new Vector3(along.y, -along.x, 0f) * half;
                var at = new Vector3(x(s), foot + s, 0f);
                points[i * 2] = at - side; points[i * 2 + 1] = at + side;
                uv[i * 2] = new Vector2(0f, s / (tall * scale)); uv[i * 2 + 1] = new Vector2(1f, s / (tall * scale));
            }
            mesh.vertices = points; mesh.uv = uv;
            mesh.RecalculateBounds();
        }

        void OnDestroy() { if (mesh) Destroy(mesh); if (material) Destroy(material); }
    }
}
