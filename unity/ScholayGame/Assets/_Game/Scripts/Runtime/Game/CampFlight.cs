using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// Leaving the camp (主创 12-17 第七十四段, 12-20): all four run to 迦翌学妹's ornithopter, climb the two rope ladders into
    /// its cockpit, the wings unfold, and it takes off to the right; then the next room's loading screen. About four
    /// seconds, no words. The heroes nobody plays come along: the four always travel together.
    ///
    /// Every machine plays it for itself from where the heroes stood (co-op: the host's "world.flight"), with stand-ins; the
    /// real heroes are held and not drawn. Enter, space, J or Esc (gamepad: south, east, start) skips: alone at once, in co-op
    /// when everyone online has pressed it, like a story page.
    internal sealed class CampFlight : MonoBehaviour
    {
        internal const float Seconds = 4.25f;
        const float Climbing = .5f, FirstClimb = .7f, NextClimb = .32f, Opens = 1.75f, Starts = 2.15f, LiftsOff = 2.45f;
        const float PadX = 3750, PadFoot = 830, LadderFoot = 878;   // px of the painting
        static readonly float[] Ladders = { 1.55f, 2.6f };          // beside the cockpit, from the plane's middle
        static readonly float[] Seats = { 2.85f, 2.35f, 1.85f, 1.38f };   // from the nose back, in climbing order
        static CampFlight running;

        sealed class Rider
        {
            internal string id; internal GameObject go; internal DepthBody body; internal LayeredCharacterView view;
            internal LayeredClip idle, run, climb;
            internal Vector2 from; internal float at, scale;
        }

        LevelDirector level;
        Ornithopter plane;
        SpriteRenderer parked, shade;
        Vector2 stand;                // the plane's feet on the painting (world)
        float foot, t;
        int order, sounds;
        bool skipped, asked, hushed;
        readonly List<Rider> riders = new();
        readonly LiftRope[] ropes = new LiftRope[2];
        readonly List<Renderer> hidden = new();

        internal static bool Running => running;
        /// It has played through, or it was skipped.
        internal static bool Over => !running || running.skipped || running.t >= Seconds - .25f;   // the last quarter plays under the fade
        internal static void Skip() { if (running) running.skipped = true; }
        /// Where the camera looks meanwhile (x, y); null = at the hero as ever.
        internal static Vector2? Look => running ? new Vector2(running.stand.x + .5f, 99f) : null;

        internal static float LadderX => RoomSpace.StandardMinX + PadX / 100f + Ladders[0];

        internal struct Place { internal int hero; internal float x, depth; }

        /// `there`: the party's heroes where they stand, in boarding order. The others of the four come running from the side.
        internal static void Begin(LevelDirector level, IList<Place> there)
        {
            if (running || !Camp.Here) return;
            running = new GameObject("登机").AddComponent<CampFlight>();
            running.transform.SetParent(level.WorldRoot, false);
            running.Init(level, there);
        }

        void Init(LevelDirector l, IList<Place> there)
        {
            level = l;
            stand = new Vector2(RoomSpace.StandardMinX + PadX / 100f, RoomSpace.StandardTop - PadFoot / 100f);
            order = DepthBody.Order(DepthBody.DepthAt(stand.y)) - 3;
            foot = DepthBody.DepthAt(RoomSpace.StandardTop - LadderFoot / 100f);
            foreach (var r in level.WorldRoot.GetComponentsInChildren<SpriteRenderer>(true))
                if (r.name == "ornithopter") parked = r;
            plane = Ornithopter.Build(transform, order);
            if (plane) { plane.transform.position = stand; if (parked) parked.enabled = false; }
            shade = WorldUtil.Rect(transform, "影", stand, Vector2.one, Color.clear, -11);
            shade.sprite = Ornithopter.Shadow;

            var cam = Camera.main;
            float half = cam ? cam.orthographicSize * cam.aspect : 9.6f, middle = stand.x + .5f;
            var taken = new HashSet<int>();
            foreach (var p in there)
                if (taken.Add(p.hero)) Add(p.hero, new Vector2(Mathf.Clamp(p.x, middle - half - .6f, middle + half + .6f), p.depth));
            bool left = there.Count > 0 && there[0].x > stand.x;
            for (int i = 0; i < CharacterDef.Roster.Count; i++)
            {
                if (!taken.Add(i)) continue;
                Add(i, new Vector2(left ? middle - half - .6f : middle + half + .6f, foot - .7f + .5f * (riders.Count % 3)));
                left = !left;
            }
            for (int i = 0; i < 2; i++) ropes[i] = LiftRope.Build(transform, "lift-ladder");
            foreach (var h in level.Heroes) if (h) SkyLift.Hold(h);
            Tick(0f);
        }

        void Add(int hero, Vector2 from)
        {
            if (riders.Count >= Seats.Length || hero < 0 || hero >= CharacterDef.Roster.Count) return;
            var def = CharacterDef.Roster[hero];
            var go = level.SpawnNpc(LevelDirector.NpcPrefixOf(def), from.x, from.y, Resident.None);
            if (!go) return;
            go.name = "Boarding-" + def.id;
            var npc = go.GetComponent<NpcIdle>();
            npc.ownOnEach = true; npc.enabled = false;
            var a = level.assets;
            var idle = a.Clip(LevelDirector.NpcPrefixOf(def) + "-idle");
            riders.Add(new Rider
            {
                id = def.id, go = go, body = go.GetComponent<DepthBody>(), view = go.GetComponent<LayeredCharacterView>(), from = from,
                at = FirstClimb + NextClimb * riders.Count, idle = idle,
                run = a.Clip(def.groundRunId ?? def.id + "-run", def.walkClipId ?? def.id + "-walk") ?? idle,
                climb = a.Clip($"{def.id}-{def.weaponId}-{PlayerController.LadderClimb}", $"{def.id}-{PlayerController.LadderClimb}") ?? idle,
            });
        }

        void Update()
        {
            if (LoadingScreen.Showing)
            {   // this scene lives on under the loading screen: a skipped take-off must not be heard over it
                if (!hushed) GameAudio.FadeOut(GameAudio.Cue.PlaneTakeoff);
                hushed = true;
            }
            if (!asked && t > .25f && Pressed())
            {
                asked = true;
                if (LanSession.Active) LanWorld.AskSkipFlight(); else skipped = true;
            }
            if (!LanMenu.SoloPaused) Tick(Time.deltaTime);
        }

        static bool Pressed()
        {
            if (LanMenu.BlocksInput || (LanSession.Active && !LanWorld.Listening)) return false;
            var kb = Keyboard.current; var pad = Gamepad.current;   // Esc and start come from LanMenu, which would open the pause page
            return TouchPad.Down(GameKey.Fire) || kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || KeyBinds.Down(GameKey.Fire, pad: false)) ||
                pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame);
        }

        /// Esc or start while it plays (LanMenu): a skip, not the pause page.
        internal static bool TakesEscape()
        {
            if (!running) return false;
            if (!running.asked && running.t > .25f)
            {
                running.asked = true;
                if (LanSession.Active) LanWorld.AskSkipFlight(); else running.skipped = true;
            }
            return true;
        }

        static float Ease(float k) { k = Mathf.Clamp01(k); return k * k * (3f - 2f * k); }
        static int Frame(LayeredClip clip, float pace) => clip.FrameCount == 0 ? 0 : (int)Mathf.Repeat(pace, clip.FrameCount);

        void Tick(float dt)
        {
            t += dt;
            FlyPlane(dt);
            for (int i = 0; i < riders.Count; i++) Move(riders[i], i);
            for (int i = 0; i < 2; i++) Rope(i);
            Hide();
        }

        void Sound(int number, float when, System.Action play)
        {
            if (hushed || sounds != number || t < when) return;
            sounds++;
            play();
        }

        void FlyPlane(float dt)
        {
            if (!plane) return;
            Sound(0, .12f, () => GameAudio.At(GameAudio.Cue.RopeDrop, stand.x));
            Sound(1, Opens - .5f, () => GameAudio.At(GameAudio.Cue.PlaneTakeoff, stand.x));   // the motor turns over first
            float fly = Mathf.Max(0f, t - LiftsOff), k = fly / (Seconds - LiftsOff);
            if (t < Opens) plane.Unfold(0f);
            else if (t < Starts) plane.Unfold((t - Opens) / (Starts - Opens));
            else plane.Fly(dt, Mathf.Lerp(2.6f, 4.6f, (t - Starts) / 1.1f));
            Sound(2, LiftsOff, () =>
            {
                foreach (float side in new[] { -1f, 1f })   // the first beat blows the dust outward, both ways
                    for (int i = 0; i < 2; i++)
                        FxClip.Play("dash-dust", new Vector3(stand.x + side * (2.2f + 1.9f * i), stand.y - .1f * i, 0f), order + 20, width: 2.6f - .5f * i,
                            flip: side < 0f, tint: new Color(.5f, .5f, .48f, .8f), velocity: new Vector2(side * 2.4f, .15f));
                GameFeel.Shake(.045f, .3f);
            });
            float shiver = t > Opens - .3f && fly <= 0f ? .018f * Mathf.Sin(t * 70f) : 0f;   // the motor runs, still on its feet
            float up = 9.4f * Mathf.Pow(k, 2.1f) + (fly > 0f ? .1f * plane.Lift * Mathf.Clamp01(fly * 3f) : 0f);
            plane.transform.position = new Vector3(stand.x + 9.5f * Mathf.Pow(k, 2.5f), stand.y + shiver + Mathf.Max(0f, up), 0f);
            plane.transform.rotation = Quaternion.Euler(0f, 0f, 11f * Ease(k * 1.5f));
            float near = Mathf.Clamp01(1f - up / 6f), spread = 1f + .2f * plane.Lift * Mathf.Clamp01(fly * 3f);
            var size = shade.sprite.bounds.size;
            shade.transform.position = new Vector3(plane.transform.position.x, stand.y - .1f, 0f);
            shade.transform.localScale = new Vector3(8.6f / size.x, 1.9f * spread / size.y, 1f);
            shade.color = new Color(.01f, .015f, .02f, .6f * near * Mathf.Clamp01((t - Opens) / (Starts - Opens)));   // the painting has the folded one's
        }

        void Move(Rider r, int n)
        {
            float ladder = stand.x + Ladders[n % 2], local = t - r.at;
            var b = r.body;
            if (local < 0f)
            {   // to the foot of its ladder; whoever is early waits there for its turn
                float way = Vector2.Distance(r.from, new Vector2(ladder, foot)), time = Mathf.Min(r.at - .05f, way / 5.2f);
                float start = r.at - .05f - time, k = time <= .01f ? 1f : Mathf.Clamp01((t - start) / time);
                b.x = Mathf.Lerp(r.from.x, ladder, k);
                b.depth = Mathf.Lerp(r.from.y, foot, k);
                b.height = 0f;
                bool going = k > 0f && k < 1f;
                r.view.clip = going ? r.run : r.idle;
                r.view.frame = going ? Frame(r.run, k * way / 2.4f * r.run.FrameCount) : Frame(r.idle, t * 7f);
                if (going || t < .1f) Face(r, ladder >= r.from.x ? 1f : -1f);
                r.view.sortingOrder = b.SortingOrder;
            }
            else if (local < Climbing)
            {
                float k = local / Climbing;
                b.x = ladder; b.depth = foot;
                b.height = (stand.y + Ornithopter.Rim - .25f - DepthBody.ScreenY(foot)) * k;
                r.view.clip = r.climb;
                r.view.frame = Frame(r.climb, b.height / 1.7f * 8f);
                Face(r, 1f);
                r.view.sortingOrder = order + 22;
            }
            else
            {   // over the edge, and into its seat behind it
                float k = Ease((local - Climbing) / .22f);
                float edge = Ornithopter.Rim - .25f, hop = .5f * Mathf.Sin(k * Mathf.PI);
                var seat = new Vector2(Mathf.Lerp(Ladders[n % 2], Seats[n], k), Mathf.Lerp(edge, Ornithopter.Rim - .4f, k) + hop);
                var at = plane ? plane.transform.TransformPoint(seat) : new Vector3(ladder, stand.y);
                b.x = at.x; b.depth = foot; b.height = at.y - DepthBody.ScreenY(foot);
                r.go.transform.rotation = plane ? plane.transform.rotation : Quaternion.identity;
                r.view.clip = r.idle;
                r.view.frame = Frame(r.idle, t * 7f);
                Face(r, 1f);
                r.view.sortingOrder = k < .5f ? order + 22 : order + 5 - n;   // those in front sit nearer
            }
            if (b.shadow && b.shadow.TryGetComponent<ContactShadow>(out var dark)) dark.Fade = Mathf.Clamp01(1f - b.height * 1.5f);
            b.Sync();
        }

        static void Face(Rider r, float side)
        {
            var s = r.go.transform.localScale;
            s.x = Mathf.Abs(s.x) * side;
            r.go.transform.localScale = s;
        }

        void Rope(int i)
        {
            if (!ropes[i] || !plane) return;
            float ground = DepthBody.ScreenY(foot), rim = stand.y + Ornithopter.Rim;
            float last = 0f;   // the last to climb this one is up
            for (int n = i; n < riders.Count; n += 2) last = riders[n].at + Climbing;
            float down = Mathf.Clamp01((t - .1f - .08f * i) / .3f), up = Mathf.Clamp01((t - last - .05f) / .25f);
            float low = up > 0f ? Mathf.Lerp(ground, rim, up * up) : Mathf.Lerp(rim, ground, down * down);
            float x = stand.x + Ladders[i];
            ropes[i].Draw(low + .03f, rim, .8f, order + 12, s =>
                x + .1f * Mathf.Exp(-2.2f * t) * Mathf.Sin(t * 13f + s * 2f + i) * (1f - s / 3.5f) + .02f * Mathf.Sin(t * 8f + i) * (1f - s / 3.5f));
        }

        /// The real heroes are up there too, so they are not drawn on the ground (a guest's copies: LanWorldView).
        void Hide()
        {
            foreach (var h in level.Heroes)
            {
                if (!h) continue;
                foreach (var r in h.GetComponentsInChildren<Renderer>()) Off(r);
                if (h.Body.shadow) foreach (var r in h.Body.shadow.GetComponentsInChildren<Renderer>()) Off(r);
            }
            void Off(Renderer r) { if (!r.forceRenderingOff) { r.forceRenderingOff = true; hidden.Add(r); } }
        }

        /// The party stays after all (the co-op save could not be written): everything as it was.
        internal static void Cancel()
        {
            var f = running;
            if (!f) return;
            running = null;
            foreach (var r in f.hidden) if (r) r.forceRenderingOff = false;
            foreach (var r in f.riders) if (r.go) { if (r.body.shadow) Destroy(r.body.shadow.gameObject); Destroy(r.go); }
            if (f.parked) f.parked.enabled = true;
            foreach (var h in f.level.Heroes) if (h) SkyLift.Release(h);
            Destroy(f.gameObject);
        }

        // for the checks: how long the last one ran, and who sat where
        internal static float TestTime => running ? running.t : 0f;
        internal static float TestSeconds { get; private set; }
        internal static string TestTold { get; private set; }

        void OnDestroy()
        {
            TestSeconds = t;
            TestTold = string.Join(" ", riders.ConvertAll(r => $"{r.id}@{r.from.x:0.0},{r.from.y:0.0}"));
            if (running == this) running = null;
        }
    }
}
