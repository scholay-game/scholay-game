using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Loose clutter on a room's floor (puddles, cracks, paper, pebbles, bones ...) and the small critters that live in it
    /// (cockroaches in huddles, rats, flies). Pure decoration: nothing here can be hit, blocks anyone or counts for anything.
    /// Where things lie comes from a seed (the room's name, plus MazeSeed in a maze room), so every machine in a LAN game
    /// lays the same room; the critters' movements are local to each machine.
    /// Most of it goes to the room's two ends and along the foot of the back wall; the middle, where the fighting is, stays
    /// almost clear. Everything is dimmed a little so it never reads as a pickup.
    public static class FloorDressing
    {
        /// Mixed into the room's seed: a maze sets it per cell so rooms that share their art are dressed differently.
        public static int MazeSeed;

        const float EndZone = 6.5f;            // how far from each end the busy part reaches
        const float FlatOrder = -30;           // over the floor and its seam shade, under light spills, mats and telegraphs
        static readonly Color FlatTint = new Color(0.86f, 0.86f, 0.86f, 0.92f), StandTint = new Color(0.82f, 0.82f, 0.82f, 1f);
        static readonly float[] KeepClear = { -7.8f, 36.6f };   // the side door openings at the back wall's ends

        public static void Build(SceneArt art, Transform world, float exitX)
        {
            if (art.dressing.Length == 0 && art.critters.Length == 0) return;
            var root = new GameObject("Floor Dressing").transform;
            root.SetParent(world, false);
            var rng = new System.Random(Hash(art.name) ^ MazeSeed);
            var flats = new List<SceneArt.Piece>(); var stands = new List<SceneArt.Piece>(); SceneArt.Piece carcass = null;
            foreach (var p in art.dressing)
            {
                if (!p.sprite) continue;
                if (p.anchor == "flat") flats.Add(p);
                else if (p.anchor == "carcass") carcass = p;
                else stands.Add(p);
            }

            var taken = new List<Vector2>();
            for (int i = 0, n = 9 + rng.Next(4); i < n && flats.Count > 0; i++)
                if (Spot(rng, taken, exitX, false, out var s)) Flat(root, flats[rng.Next(flats.Count)], s, rng);
            for (int i = 0, n = 6 + rng.Next(4); i < n && stands.Count > 0; i++)
                if (Spot(rng, taken, exitX, true, out var s)) Stand(root, stands[rng.Next(stands.Count)], s, rng);

            Vector2? flyHome = null;
            if (carcass != null && rng.NextDouble() < 0.75 && Spot(rng, taken, exitX, true, out var c))
            {   // flies buzz over it
                Stand(root, carcass, c, rng);
                flyHome = c;
            }
            foreach (var kind in art.critters)
            {
                if (kind.frames == null || kind.frames.Length == 0) continue;
                if (kind.kind == "fly")
                {
                    if (flyHome == null) continue;
                    for (int i = 0, n = 2 + rng.Next(2); i < n; i++) Critter.Fly(root, kind, flyHome.Value, rng.Next());
                }
                else if (kind.kind == "swarm")
                {   // one or two loose huddles of three to five that scatter together and gather again somewhere else
                    for (int g = 0, groups = 1 + rng.Next(2); g < groups; g++)
                    {
                        if (!Spot(rng, taken, exitX, false, out var s)) continue;
                        var swarm = new Critter.Swarm { centre = s };
                        for (int i = 0, n = 3 + rng.Next(3); i < n; i++)
                        {
                            var at = s + new Vector2((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 1f - 0.5f);
                            Critter.Crawl(root, kind, at, rng.Next()).swarm = swarm;
                        }
                    }
                }
                else
                    for (int i = 0, n = 2 + rng.Next(2); i < n; i++)
                        if (Spot(rng, taken, exitX, false, out var s)) Critter.Crawl(root, kind, s, rng.Next());
            }
        }

        /// A free spot (x, depth): mostly near the two ends or along the back wall, rarely in the middle of the floor.
        static bool Spot(System.Random rng, List<Vector2> taken, float exitX, bool standing, out Vector2 spot)
        {
            float min = LevelDirector.RoomMinX + 0.6f, max = LevelDirector.RoomMaxX - 0.6f;
            for (int tries = 0; tries < 30; tries++)
            {
                double roll = rng.NextDouble();
                float x, depth;
                if (roll < 0.6)
                {   // one of the ends, anywhere in depth
                    float into = (float)rng.NextDouble() * EndZone;
                    x = rng.Next(2) == 0 ? min + into : max - into;
                    depth = 0.3f + (float)rng.NextDouble() * (DepthBody.MaxDepth - 0.5f);
                }
                else if (roll < 0.9)
                {   // the foot of the back wall
                    x = Mathf.Lerp(min, max, (float)rng.NextDouble());
                    depth = DepthBody.MaxDepth - 0.15f - (float)rng.NextDouble() * 0.9f;
                }
                else
                {   // the odd one in the open: only flat marks there
                    if (standing) continue;
                    x = Mathf.Lerp(min, max, (float)rng.NextDouble());
                    depth = 0.4f + (float)rng.NextDouble() * (DepthBody.MaxDepth - 1.2f);
                }
                bool clear = true;
                if (standing && depth > DepthBody.MaxDepth - 1.4f)
                {   // doors in the back wall: walk-in space stays clear
                    if (Mathf.Abs(x - exitX) < 2f) clear = false;
                    foreach (var k in KeepClear) if (Mathf.Abs(x - k) < 1.6f) clear = false;
                }
                foreach (var t in taken)
                    if (Mathf.Abs(t.x - x) < 1.1f && Mathf.Abs(t.y - depth) < 0.7f) { clear = false; break; }
                if (!clear) continue;
                spot = new Vector2(x, depth);
                taken.Add(spot);
                return true;
            }
            spot = default;
            return false;
        }

        static void Flat(Transform root, SceneArt.Piece p, Vector2 s, System.Random rng)
        {
            var go = new GameObject(p.sprite.name);
            go.transform.SetParent(root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = p.sprite;
            sr.sortingOrder = (int)FlatOrder;
            sr.color = FlatTint;
            sr.flipX = rng.Next(2) == 0;
            float k = DepthBody.Scale(s.y);
            go.transform.position = new Vector3(s.x, DepthBody.ScreenY(s.y), 0);
            go.transform.localScale = new Vector3(k, k, 1f);
        }

        static void Stand(Transform root, SceneArt.Piece p, Vector2 s, System.Random rng)
        {
            var go = new GameObject(p.sprite.name);
            go.transform.SetParent(root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = p.sprite;
            sr.color = StandTint;
            sr.flipX = rng.Next(2) == 0;
            var body = go.AddComponent<DepthBody>();
            body.x = s.x; body.depth = s.y;
            body.Sync();
            sr.sortingOrder = body.SortingOrder - 3;   // an actor at the same depth draws in front
        }

        /// FNV-1a: string.GetHashCode differs between runs and machines.
        internal static int Hash(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char ch in s ?? "") { h ^= ch; h *= 16777619; }
                return (int)h;
            }
        }
    }

    /// One small animated critter: a crawler that wanders the floor and scuttles off when a hero comes close, or a fly
    /// circling a carcass that scatters and comes back. Purely visual and local to each machine.
    public class Critter : MonoBehaviour
    {
        const float CrawlSpeed = 0.55f, FleeSpeed = 3.2f, FleeRange = 1.8f, FlyScatter = 1.3f;

        /// The spot a huddle of crawlers keeps to. When a hero comes near, the whole huddle runs off to a new spot.
        internal class Swarm { public Vector2 centre; public float movedAt = -10f; }
        internal Swarm swarm;

        SceneArt.Critter kind;
        DepthBody body;
        SpriteRenderer sr;
        System.Random rng;
        bool fly;
        Vector2 home, target;
        float wait, frameTime, phase, scatter, nextLook, spin = 1f;
        int frame;
        static readonly List<PlayerController> heroes = new();
        static float heroesAt = -1f;

        internal static Critter Crawl(Transform root, SceneArt.Critter kind, Vector2 at, int seed) => Make(root, kind, at, seed, false);
        internal static Critter Fly(Transform root, SceneArt.Critter kind, Vector2 home, int seed) => Make(root, kind, home, seed, true);

        static Critter Make(Transform root, SceneArt.Critter kind, Vector2 at, int seed, bool fly)
        {
            var go = new GameObject(kind.name);
            go.transform.SetParent(root, false);
            var c = go.AddComponent<Critter>();
            c.kind = kind; c.fly = fly; c.rng = new System.Random(seed);
            c.sr = go.AddComponent<SpriteRenderer>();
            c.sr.sprite = kind.frames[0];
            c.sr.color = new Color(0.85f, 0.85f, 0.85f, fly ? 0.9f : 1f);
            c.body = go.AddComponent<DepthBody>();
            c.home = at; c.target = at;
            c.body.x = at.x; c.body.depth = at.y;
            c.phase = (float)c.rng.NextDouble() * 10f;
            c.spin = (0.65f + (float)c.rng.NextDouble() * 0.7f) * (c.rng.Next(2) == 0 ? 1f : -1f);   // flies circle at their own pace and way
            c.frame = c.rng.Next(kind.frames.Length);
            c.wait = (float)c.rng.NextDouble() * 2f;
            if (fly) c.body.height = 0.5f;
            c.body.Sync();
            return c;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            var near = NearestHero(out float dist);
            bool moving = fly ? FlyStep(dt, near, dist) : CrawlStep(dt, near, dist);
            sr.sortingOrder = body.SortingOrder - 2;
            frameTime += dt * (fly ? 24f : moving ? 14f : 0f);
            if (frameTime >= 1f) { frameTime -= 1f; frame = (frame + 1) % kind.frames.Length; sr.sprite = kind.frames[frame]; }
        }

        bool CrawlStep(float dt, Vector2? hero, float dist)
        {
            Vector2 at = new Vector2(body.x, body.depth);
            float speed = CrawlSpeed;
            if (swarm != null && hero.HasValue && dist < FleeRange)
            {   // the first to notice moves the huddle's spot away from the hero; each runs there by its own path
                if (Time.time - swarm.movedAt > 1f)
                {
                    var off = (swarm.centre - hero.Value).normalized;
                    if (off == Vector2.zero) off = Vector2.right;
                    swarm.centre += off * 3f;
                    swarm.centre.x = Mathf.Clamp(swarm.centre.x, LevelDirector.RoomMinX + 0.8f, LevelDirector.RoomMaxX - 0.8f);
                    swarm.centre.y = Mathf.Clamp(swarm.centre.y, 0.4f, DepthBody.MaxDepth - 0.4f);
                    swarm.movedAt = Time.time;
                }
                target = swarm.centre + new Vector2((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 1f - 0.5f);
                speed = FleeSpeed * (0.8f + (float)rng.NextDouble() * 0.4f); wait = 0f;
            }
            else if (hero.HasValue && dist < FleeRange)
            {   // run straight away from the hero, then settle somewhere new
                var away = (at - hero.Value).normalized;
                if (away == Vector2.zero) away = Vector2.right;
                target = at + away * 2.5f;
                speed = FleeSpeed; wait = 0f;
            }
            else if (wait > 0f) { wait -= dt; return false; }
            target.x = Mathf.Clamp(target.x, LevelDirector.RoomMinX + 0.3f, LevelDirector.RoomMaxX - 0.3f);
            target.y = Mathf.Clamp(target.y, 0.2f, DepthBody.MaxDepth - 0.1f);
            var step = Vector2.MoveTowards(at, target, speed * dt);
            if ((step - at).sqrMagnitude < 1e-8f)
            {   // arrived: pause, then wander a little
                wait = 0.6f + (float)rng.NextDouble() * 2.5f;
                target = swarm != null
                    ? swarm.centre + new Vector2((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 1f - 0.5f)
                    : at + new Vector2((float)rng.NextDouble() * 3f - 1.5f, (float)rng.NextDouble() * 1.2f - 0.6f);
                if (swarm != null) wait *= 0.5f;
                return false;
            }
            if (Mathf.Abs(step.x - at.x) > 1e-4f) sr.flipX = step.x > at.x;   // the art faces left
            body.x = step.x; body.depth = step.y;
            return true;
        }

        bool FlyStep(float dt, Vector2? hero, float dist)
        {
            phase += dt * Mathf.Abs(spin);
            if (hero.HasValue && dist < FlyScatter) scatter = Mathf.Min(1f, scatter + dt * 3f);
            else scatter = Mathf.Max(0f, scatter - dt * 0.4f);
            float r = 0.8f + scatter * 1.6f;
            float x = home.x + Mathf.Sin(phase * 2.3f * Mathf.Sign(spin)) * r + Mathf.Sin(phase * 5.1f) * 0.08f;
            float d = home.y + Mathf.Cos(phase * 1.7f) * r * 0.5f;
            float prev = body.x;
            body.x = x; body.depth = Mathf.Clamp(d, 0f, DepthBody.MaxDepth);
            body.height = 0.35f + 0.25f * Mathf.Sin(phase * 3.3f) + scatter * 0.8f;
            sr.flipX = x > prev;
            return true;
        }

        Vector2? NearestHero(out float dist)
        {
            if (Time.time - heroesAt > 0.5f || heroesAt > Time.time)
            {
                heroes.Clear();
                heroes.AddRange(FindObjectsByType<PlayerController>(FindObjectsSortMode.None));
                heroesAt = Time.time;
            }
            Vector2? best = null; dist = float.MaxValue;
            foreach (var h in heroes)
            {
                if (!h) continue;
                var b = h.GetComponent<DepthBody>();
                if (!b) continue;
                var p = new Vector2(b.x, b.depth);
                float d = Vector2.Distance(p, new Vector2(body.x, body.depth));
                if (d < dist) { dist = d; best = p; }
            }
            return best;
        }
    }
}
