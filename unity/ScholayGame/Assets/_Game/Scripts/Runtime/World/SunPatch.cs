using UnityEngine;

namespace ScholayGame
{
    /// 第 6 章日影 (主创 12-22's hub): the light of two stained windows with the bell tower's shadow biting into the second, one
    /// thing on the back wall (or, for the stairs down, on the floor). It hangs still while the room is fought; when the
    /// room is cleared it slides to a door: Aim.Light over the shut one that opens, Aim.Shadow over the open one that
    /// shuts. Only draws, on this machine. The pictures are scripts/maze_sun_art.py's.
    internal sealed class SunPatch : MonoBehaviour
    {
        internal enum Aim { Light, Shadow }

        const float Cell = .05f, InDoor = .2f;
        // on the picture, in cells from its left and bottom: the middle of the clear light, the middle of the tower
        static readonly Vector2 WallLight = new(27f, 0f), WallShadow = new(89f, 0f), FloorLight = new(62f, 22f), FloorShadow = new(136f, 24f);

        Material glow;
        bool floor, mirrored;
        float wide, from, to, t = -1f, seconds;

        /// `mirrored`: the light on the right, the tower on the left.
        internal static SunPatch Build(Transform world, bool floor, bool mirrored)
        {
            var s = new GameObject("Sun").AddComponent<SunPatch>();
            s.transform.SetParent(world, false);
            s.floor = floor; s.mirrored = mirrored;
            string art = floor ? "sun-floor-" : "sun-wall-";
            // over the doors on the wall and what hangs there, under everyone; on the floor under the shadows and warnings
            int order = floor ? -26 : DepthBody.Order(DepthBody.MaxDepth) - 3;
            s.Layer(art + "shade", order, null);
            s.glow = new Material(Shader.Find("Scholay/SunLight"));
            s.Layer(art + "light", order + 1, s.glow);
            return s;
        }

        void OnDestroy() { if (glow) Destroy(glow); }

        void Layer(string art, int order, Material light)
        {
            var sr = new GameObject(art).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = GameSprites.Get(art);
            sr.sortingOrder = order; sr.flipX = mirrored;
            if (light) sr.sharedMaterial = light;
            wide = sr.sprite ? sr.sprite.rect.width : 0f;
            if (sr.sprite)
            {
                var b = sr.sprite.bounds;
                float k = Cell * sr.sprite.rect.width / b.size.x;
                sr.transform.localScale = new Vector3(k, k, 1f);
                sr.transform.localPosition = new Vector3(-b.min.x * k, -b.min.y * k, 0f);   // this object is the left bottom corner
            }
        }

        Vector2 Spot(Aim aim)
        {
            var at = floor ? aim == Aim.Light ? FloorLight : FloorShadow : aim == Aim.Light ? WallLight : WallShadow;
            return new Vector2(mirrored ? wide - at.x : at.x, at.y) * Cell;
        }

        /// Puts its light or its tower on a point of the wall's foot (or of the floor) at once.
        internal void Put(Aim aim, Vector2 point) { var s = Spot(aim); transform.position = new Vector3(point.x - s.x, point.y - s.y, -.12f); t = -1f; }

        /// Slides it along till its light or its tower lies on `x`.
        internal void Slide(Aim aim, float x, float over = 1f) { from = transform.position.x; to = x - Spot(aim).x; seconds = over; t = 0f; }

        /// The doorway in the wall it may lie over (world). Open, only a fifth of the light shows in it, so the depth
        /// keeps its dark; shut, all of it. `over`: that long to change (a door on its way: DoorShift.Seconds).
        internal void Doorway(Rect opening, bool open, float over = 0f)
        {
            glow.SetVector("_Hole", new Vector4(opening.xMin, opening.yMin, opening.xMax, opening.yMax));
            goal = open ? InDoor : 1f;
            pace = over > 0f ? (1f - InDoor) / over : 0f;
            if (over <= 0f) dim = goal;
            glow.SetFloat("_InHole", dim);
        }

        float dim = 1f, goal = 1f, pace;

        void LateUpdate()
        {
            if (dim != goal) glow.SetFloat("_InHole", dim = Mathf.MoveTowards(dim, goal, pace * Time.deltaTime));
            if (t < 0f) return;
            t += Time.deltaTime;
            float u = Mathf.SmoothStep(0f, 1f, t / seconds);
            float x = Mathf.Lerp(from, to, u);
            transform.position = new Vector3(u < 1f ? Mathf.Round(x / Cell) * Cell : to, transform.position.y, transform.position.z);
            if (u >= 1f) t = -1f;
        }
    }
}
