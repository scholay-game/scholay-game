using UnityEngine;

namespace ScholayGame
{
    /// Walking through a maze room's left or right door (主创 12-21: 「贴到场景中的门上再触发…背身行走进门…出门…就用现有的
    /// 左右行走的」, no ladder between side rooms). The side doors are painted in the back wall near the room's ends
    /// (DoorPaint); a hero who stands against one walks in with its back to the camera and fades into the doorway, and in
    /// the next room walks out of the matching door with its own side walk, towards the middle of the room. A hero who
    /// keeps pushing into the room's end is drawn up to the door the same way (「一直向左或者向右撞到地图边缘，就自动朝上吸到
    /// 门里面背身走进去」). Meanwhile it is held like a hero on the ladder (SkyLift.Hold): no input, no hits. The back walk
    /// goes by name as the ladder's clips do, {hero}-door-in; a hero without it walks with its own walk.
    internal sealed class DoorWalk : MonoBehaviour
    {
        internal const string In = "door-in";
        internal const float InSeconds = .8f, OutSeconds = .7f;
        const float FrameSeconds = .11f, ExtraPerUnit = .3f;
        /// How long a hero keeps pushing into the room's end before the door draws it in.
        internal const float EdgePushSeconds = .3f;

        /// A sample for the lead (12-22, 侧门方向 C, dev action sidewalk): the hero leaves by a side door sideways, out of
        /// the picture, the camera slides a little after it, and it walks into the next room from that room's edge.
        internal static bool Sideways;
        /// The same with the door in the side wall (sample A): into its dark at this x, the camera stays.
        internal static float SideWallX = float.NaN;
        internal const float SlideSeconds = .95f;
        /// How far the camera goes along: not where the room ends in painted dark (SideWay.EdgeDark).
        static float SlideBy => SideWay.Now == SideWay.Way.Painted ? 0f : 1.5f;
        internal static float OffSeconds => float.IsNaN(SideWallX) ? SlideSeconds : .5f;
        /// How far the camera has slid past the room's end.
        internal static float Lean { get; private set; }

        enum Kind { Enter, Approach, Leave, Off, On, IntoSide, OutOfSide }
        PlayerController hero;
        Kind kind;
        float t, seconds;
        Vector2 from, to;

        /// Seconds the walk in from where the hero stands to the door at `doorX` takes.
        internal static float EnterSeconds(PlayerController hero, float doorX) =>
            InSeconds + ExtraPerUnit * Mathf.Max(0f, Vector2.Distance(new Vector2(hero.Body.x, hero.Body.depth), Doorway(doorX)) - .6f);

        static Vector2 Doorway(float doorX) => new(doorX, DepthBody.MaxDepth);

        /// The hero walks into the door whose middle is at `doorX` and stays out of sight, held, until the room goes.
        internal static void Enter(Transform parent, PlayerController hero, float doorX) =>
            Make(parent, hero, Kind.Enter, new Vector2(hero.Body.x, hero.Body.depth), Doorway(doorX), EnterSeconds(hero, doorX));

        /// Co-op: the hero is drawn back-turned to stand in the door at `doorX`, then let go there (the door vote does the rest).
        internal static void Approach(Transform parent, PlayerController hero, float doorX)
        {
            var at = new Vector2(doorX, DepthBody.MaxDepth - .2f);
            var here = new Vector2(hero.Body.x, hero.Body.depth);
            Make(parent, hero, Kind.Approach, here, at, .25f + ExtraPerUnit * Vector2.Distance(here, at));
        }

        /// The hero comes out of the door at `doorX` with its side walk and walks to where it stands now.
        internal static void Leave(Transform parent, PlayerController hero, float doorX) =>
            Make(parent, hero, Kind.Leave, Doorway(doorX) - new Vector2(0f, .1f), new Vector2(hero.Body.x, hero.Body.depth), OutSeconds);

        /// Sideways out of the room: straight on at the depth it walks, past the edge of the picture.
        internal static void WalkOff(Transform parent, PlayerController hero, bool right)
        {
            if (!float.IsNaN(SideWallX))
            {
                Make(parent, hero, Kind.Off, new Vector2(hero.Body.x, hero.Body.depth), new Vector2(SideWallX, hero.Body.depth), OffSeconds + .1f);
                return;
            }
            Dark(parent, right);
            float edge = right ? LevelDirector.RoomMaxX + SlideBy + .9f : LevelDirector.RoomMinX - SlideBy - .9f;
            Make(parent, hero, Kind.Off, new Vector2(hero.Body.x, hero.Body.depth), new Vector2(edge, hero.Body.depth), SlideSeconds + .1f);
        }

        /// Into the door painted in the left side wall (SideWay.Painted), side on, and out of it.
        internal static float SideSeconds(PlayerController hero) =>
            .55f + .22f * Vector2.Distance(new Vector2(hero.Body.x, hero.Body.depth), SideWay.Doorway);
        internal static void IntoSide(Transform parent, PlayerController hero) =>
            Make(parent, hero, Kind.IntoSide, new Vector2(hero.Body.x, hero.Body.depth), SideWay.Doorway, SideSeconds(hero));
        internal static void OutOfSide(Transform parent, PlayerController hero) =>
            Make(parent, hero, Kind.OutOfSide, SideWay.Doorway, new Vector2(hero.Body.x, hero.Body.depth), OutSeconds + .2f);

        /// And into the next one from its edge.
        internal static void WalkOn(Transform parent, PlayerController hero, bool right)
        {
            Dark(parent, right);
            Lean = right ? SlideBy : -SlideBy;
            float edge = right ? LevelDirector.RoomMaxX + 1f : LevelDirector.RoomMinX - 1f;
            Make(parent, hero, Kind.On, new Vector2(edge, hero.Body.depth), new Vector2(hero.Body.x, hero.Body.depth), SlideSeconds);
        }

        /// Past the room's end nothing is painted: dark there, and the picture falls off into it.
        static void Dark(Transform parent, bool right)
        {
            if (SlideBy == 0f) return;
            const int W = 64;
            const float Out = 5f, In = 1.1f;   // units solid past the end, and fading inside it
            var t = new Texture2D(W, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < W; i++) t.SetPixel(i, 0, new Color(.02f, .02f, .03f, Mathf.SmoothStep(1f, 0f, ((i + .5f) / W * (Out + In) - Out + .1f) / In)));
            t.Apply();
            var sr = new GameObject("Past the edge").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            sr.sprite = Sprite.Create(t, new Rect(0, 0, W, 1), new Vector2(0f, .5f), 1f);
            sr.sortingOrder = 3000;
            sr.transform.position = new Vector3(right ? LevelDirector.RoomMaxX + Out : LevelDirector.RoomMinX - Out, 0f, 0f);
            sr.transform.localScale = new Vector3((right ? -1f : 1f) * (Out + In) / W, 40f, 1f);
        }

        static void Make(Transform parent, PlayerController hero, Kind kind, Vector2 from, Vector2 to, float seconds)
        {
            if (!hero) return;
            if (kind is not (Kind.Off or Kind.On)) Lean = 0f;   // the slide out of the last room is over
            SkyLift.Hold(hero);
            if (kind is not (Kind.Enter or Kind.Approach)) hero.FaceWater(to.x - from.x);   // into the room
            var go = new GameObject(kind == Kind.Leave ? "出门" : "进门");
            go.transform.SetParent(parent, false);
            var w = go.AddComponent<DoorWalk>();
            (w.hero, w.kind, w.from, w.to, w.seconds) = (hero, kind, from, to, seconds);
            w.Step(0f);
        }

        void Update() => Step(Time.deltaTime);

        void Step(float dt)
        {
            if (!hero) { Destroy(gameObject); return; }
            if (kind is Kind.Leave or Kind.On or Kind.OutOfSide && LoadingScreen.Showing) dt = 0f;   // out of the door once the room is in sight, not under the card
            t += dt;
            float k = Mathf.Clamp01(t / seconds);
            hero.Body.x = Mathf.Lerp(from.x, to.x, k);
            hero.Body.depth = Mathf.Lerp(from.y, to.y, k);
            hero.Body.height = 0f;
            int frame = Mathf.FloorToInt(t / FrameSeconds);
            if (kind is not (Kind.Enter or Kind.Approach) || !hero.LiftPose(In, frame, true)) hero.LiftPose("walk", frame, true);
            // into the dark of the doorway over the last .45 s; out of it over the first third
            hero.DoorFade = kind switch
            {
                Kind.Enter => 1f - Mathf.SmoothStep(0f, 1f, (t - (seconds - .45f)) / .45f),
                Kind.Leave or Kind.OutOfSide => Mathf.SmoothStep(0f, 1f, k / .3f),
                Kind.IntoSide => 1f - Mathf.SmoothStep(0f, 1f, (k - .55f) / .45f),
                _ => 1f,
            };
            if (kind == Kind.Off && !float.IsNaN(SideWallX)) hero.DoorFade = 1f - Mathf.SmoothStep(0f, 1f, (k - .6f) / .4f);
            else if (kind == Kind.Off) Lean = Mathf.Sign(to.x - from.x) * SlideBy * Mathf.SmoothStep(0f, 1f, (k - .15f) / .85f);
            if (kind == Kind.On) Lean = -Mathf.Sign(to.x - from.x) * SlideBy * (1f - Mathf.SmoothStep(0f, 1f, k));
            hero.Body.Sync();
            if (k < 1f) return;
            if (kind is not (Kind.Enter or Kind.Off or Kind.IntoSide))
            {
                hero.DoorFade = 1f;
                SkyLift.Release(hero);
                hero.LiftRelease("-", 0);   // no such clip: back to standing
            }
            Destroy(gameObject);   // one gone in stays held and hidden until the next room loads
        }
    }
}
