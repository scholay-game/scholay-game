using UnityEngine;

namespace ScholayGame
{
    /// Builds a place that is one whole painting (SceneArt.space: the camp) around the painting itself: what stands in it
    /// is cut out of it and laid over it again at the same spot (SceneArt.Standing), so people walk behind it.
    public static class PaintedPlace
    {
        internal static void Build(SceneArt art, Transform world, RuntimeSprites cuts)
        {
            foreach (var p in art.backdrop) Put(world, "Backdrop", p.sprite, p.x, p.y, -40);
            if (art.water) Water(art, world);

            var root = new GameObject("Standing").transform;
            root.SetParent(world, false);
            var made = new System.Collections.Generic.Dictionary<Rect, Sprite[]>();
            foreach (var s in art.standing)
            {
                if (!made.TryGetValue(s.rect, out var frames))
                {
                    made[s.rect] = frames = new Sprite[Mathf.Max(1, s.frames)];
                    float w = s.rect.width / frames.Length;
                    for (int i = 0; i < frames.Length; i++)
                        (frames[i] = cuts.Cut(art.pieces, new Rect(s.rect.x + i * w, s.rect.y, w, s.rect.height))).name = s.name + "-" + i;
                }
                var sr = Put(root, s.name, frames[0], s.x, s.y, DepthBody.Order(DepthBody.DepthAt(s.foot)) - 3 + s.over);   // someone on the same line stands in front
                if (s.when.Length > 0) sr.gameObject.AddComponent<StandsWhen>().state = s.when;
                if (frames.Length > 1) sr.gameObject.AddComponent<FrameLoop>().Init(frames, s.fps, Mathf.Abs(s.x * .37f));
                if (s.see) sr.gameObject.AddComponent<SeeThrough>().foot = s.foot;
            }
            SceneAmbience.Build(art, world, null);
        }

        static SpriteRenderer Put(Transform parent, string name, Sprite sprite, float x, float y, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, y, 0);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        static void Water(SceneArt art, Transform world)
        {
            var shader = Resources.Load<Shader>("WaterGlint");
            if (!shader) return;
            var go = new GameObject("Water");
            go.transform.SetParent(world, false);
            go.AddComponent<WaterGlint>().Init(art, shader);
        }
    }

    /// The moving light over the painted water; the mesh and material go with the room.
    sealed class WaterGlint : MonoBehaviour
    {
        Mesh mesh;
        Material material;

        internal void Init(SceneArt art, Shader shader)
        {
            const float Grain = .03f;   // a texel is one 3 px block of the painting
            float w = art.water.width * Grain, h = art.water.height * Grain, x = art.waterAt.x, y = art.waterAt.y;
            mesh = new Mesh
            {
                vertices = new[] { new Vector3(x, y, 0), new Vector3(x + w, y, 0), new Vector3(x, y + h, 0), new Vector3(x + w, y + h, 0) },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one },
                triangles = new[] { 0, 2, 1, 1, 2, 3 },
            };
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(shader);
            material.SetTexture("_Flow", art.water);
            var r = gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.sortingOrder = -39;
        }

        void OnDestroy() { Destroy(mesh); Destroy(material); }
    }

    /// Scenery shown only in one state of the place: the big gate "closed" or "open", "lan" in co-op.
    sealed class StandsWhen : MonoBehaviour
    {
        internal string state;
        void Start() => gameObject.SetActive(state switch { "open" => Camp.GateOpen, "closed" => !Camp.GateOpen, "lan" => LanSession.Active, _ => true });
    }

    sealed class FrameLoop : MonoBehaviour
    {
        SpriteRenderer sr;
        Sprite[] frames;
        float fps, phase;
        internal void Init(Sprite[] f, float rate, float start) { sr = GetComponent<SpriteRenderer>(); frames = f; fps = rate; phase = start; }
        void Update() => sr.sprite = frames[(int)((Time.time + phase) * fps) % frames.Length];
    }

    /// Something large that hides people: it fades while a hero stands behind it.
    sealed class SeeThrough : MonoBehaviour
    {
        internal float foot;
        SpriteRenderer sr;
        void Awake() => sr = GetComponent<SpriteRenderer>();

        void LateUpdate()
        {
            bool behind = false;
            var box = sr.bounds;
            foreach (var b in DepthBody.All)
            {
                var feet = b.GroundPoint;
                if (feet.y > foot && box.min.x < feet.x && feet.x < box.max.x && box.min.y < feet.y + .9f && feet.y + .5f < box.max.y &&
                    b.TryGetComponent<LayeredCharacterView>(out _) && !b.TryGetComponent<NpcIdle>(out _)) { behind = true; break; }
            }
            var c = sr.color;
            c.a = Mathf.MoveTowards(c.a, behind ? .45f : 1f, Time.unscaledDeltaTime * 4f);
            sr.color = c;
        }
    }
}
