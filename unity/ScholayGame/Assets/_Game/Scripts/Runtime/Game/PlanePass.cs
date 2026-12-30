using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Before an air-drop crate comes down, the ornithopter that brings it passes over the room (主创 12-20): its motor from
    /// afar, its shadow across the floor, and the crate let go as it passes above the spot. Under the open sky
    /// (SceneArt.outdoor) the hull goes along the top of the screen; indoors nobody sees it: the motor is muffled and a
    /// little dust is shaken loose overhead (FallingDust). Crates that fall together share one pass. Every co-op machine in that room draws and hears its own.
    internal sealed class PlanePass : MonoBehaviour
    {
        internal const float Lead = 1.2f;            // from the first sound of it to the first crate
        const float Speed = 13f, Size = .92f, Gone = 2.7f, DustHalf = 6.5f;
        static PlanePass running;

        Ornithopter plane;
        SpriteRenderer shadow;
        float x, depth, t;
        bool heard, shown, outdoor;
        float dusted;

        internal static bool Running => running;
        internal static float TestTime => running ? running.t : 0f;
        internal static int TestPasses { get; private set; }
        /// What the last pass showed here: the hull, its shadow alone, or nothing (this machine looks at another room).
        internal static string TestSeen { get; private set; } = "";

        /// The seconds until a crate for `x` leaves the plane; a new pass if none is on its way there.
        internal static float SecondsTo(Transform world, float x, float depth, out bool began)
        {
            began = !running || running.t > Lead + .6f;
            if (began) Begin(world, x, depth);
            return Mathf.Clamp(Lead + (x - running.x) / Speed, .55f, Lead + .5f) - running.t;
        }

        internal static void Begin(Transform world, float x, float depth)
        {
            if (running) Destroy(running.gameObject);
            running = new GameObject("飞机掠过").AddComponent<PlanePass>();
            running.transform.SetParent(world, false);
            running.x = x; running.depth = depth;
            running.outdoor = RoomSpace.Outdoor;
            running.dusted = x - DustHalf;
            if (running.shown = LanWorld.PartyRoomShown)
            {
                if (running.outdoor) running.plane = Ornithopter.Build(running.transform, 1700, ActorLighting.SharedMaterial);
                if (running.plane) running.plane.transform.localScale = Vector3.one * Size;
                running.shadow = WorldUtil.Rect(running.transform, "机影", Vector3.zero, Vector2.one, Color.clear, -10);
                running.shadow.sprite = Ornithopter.Shadow;
            }
            TestPasses++;
            TestSeen = running.plane ? "hull" : running.shadow && running.shadow.sprite ? "shadow" : "nothing";
            running.LateUpdate();
        }

        void LateUpdate()
        {
            float dt = LoadingScreen.Dark ? 0f : Time.deltaTime;   // a chapter's first crate: not before the room can be seen
            if (!heard && dt > 0f)
            {
                heard = true;
                if (shown && outdoor) GameAudio.At(GameAudio.Cue.PlanePass, x);
                else if (shown) GameAudio.Muffled(GameAudio.Cue.PlanePass, x);
            }
            t += dt;
            if (t > Gone) { Destroy(gameObject); return; }
            float at = x + Speed * (t - Lead);
            if (plane)
            {
                plane.Fly(Time.deltaTime, 4.2f);
                var cam = Camera.main;
                float top = cam ? cam.transform.position.y + cam.orthographicSize : 5.4f;
                float far = (at - x) / 10f;
                // lowest above the crate's spot; the screen's edge cuts it at the cockpit, which nobody sits in
                plane.transform.position = new Vector3(at, top - 2.75f + 1.5f * far * far + .07f * plane.Lift, 0f);
                plane.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Clamp(far * 7f, -7f, 7f));
            }
            if (shown && !outdoor)
                for (; dusted < at && dusted < x + DustHalf; dusted += .6f) FallingDust.Shake(transform.parent, dusted + Random.Range(-.3f, .3f), depth);
            if (shadow && shadow.sprite)
            {
                float scale = DepthBody.Scale(depth), wing = 1f + .22f * (plane ? plane.Lift : Mathf.Sin(t * 4.2f * Mathf.PI * 2f));
                // on the floor whole: a crate far back would have it climb the wall
                float y = Mathf.Min(DepthBody.ScreenY(depth), PaintedRoom.WallBaseY - 1.07f * scale);
                shadow.transform.position = new Vector3(at, y, 0f);
                var size = shadow.sprite.bounds.size;
                shadow.transform.localScale = new Vector3(7.6f * scale / size.x, 1.75f * scale * wing / size.y, 1f);
                shadow.color = new Color(.01f, .015f, .02f, .7f);
            }
        }

        void OnDestroy() { if (running == this) running = null; }
    }

    /// Dust shaken from the ceiling: a few grains that drop and a thin veil that hangs and drifts down after them, in the
    /// ambience's own soft dots. It outlives the pass.
    internal sealed class FallingDust : MonoBehaviour
    {
        sealed class Mote { internal SpriteRenderer sr; internal Vector2 pos, vel; internal float floor, wait, size, alpha, age, life; internal bool veil; }
        readonly List<Mote> motes = new();

        internal static void Shake(Transform world, float x, float depth)
        {
            var go = new GameObject("落灰");
            go.transform.SetParent(world, false);
            var d = go.AddComponent<FallingDust>();
            var cam = Camera.main;
            float top = cam ? cam.transform.position.y + cam.orthographicSize + .2f : RoomSpace.Top;
            for (int i = 0; i < 4; i++) d.Add(x, top, depth, i == 0);
        }

        void Add(float x, float top, float depth, bool veil)
        {
            float at = Mathf.Clamp(depth + Random.Range(-1f, 2.2f), 0f, DepthBody.MaxDepth);
            var go = new GameObject("mote");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SceneAmbience.Soft;
            sr.sortingOrder = DepthBody.Order(at);
            sr.color = Color.clear;
            motes.Add(new Mote
            {
                sr = sr, veil = veil, floor = DepthBody.ScreenY(at), wait = Random.Range(0f, .45f),
                pos = new Vector2(x + Random.Range(-.35f, .35f), top),
                vel = new Vector2(Random.Range(-.1f, .25f), veil ? -2.2f : Random.Range(-2.6f, -1.2f)),
                size = veil ? Random.Range(.8f, 1.2f) : Random.Range(.05f, .1f), alpha = veil ? .2f : Random.Range(.35f, .65f),
                life = veil ? 2.4f : 4f,
            });
        }

        void Update()
        {
            float dt = Time.deltaTime;
            bool any = false;
            foreach (var m in motes)
            {
                if (!m.sr) continue;
                any = true;
                if ((m.wait -= dt) > 0f) continue;
                m.age += dt;
                // grains gather speed until the air holds them; the veil slows and spreads
                m.vel.y = Mathf.MoveTowards(m.vel.y, m.veil ? -.6f : -5.5f, (m.veil ? 1.1f : 5f) * dt);
                m.pos += m.vel * dt;
                if (m.age >= m.life || m.pos.y <= m.floor) { Destroy(m.sr.gameObject); m.sr = null; continue; }
                float t = m.age / m.life, size = m.veil ? m.size * (1f + t) : m.size;
                m.sr.transform.position = m.pos;
                m.sr.transform.localScale = m.veil ? new Vector3(size * .7f, size * 1.6f, 1f) : new Vector3(size, size * 1.7f, 1f);
                float shade = m.veil ? (1f - t) * Mathf.Clamp01(t * 8f) : Mathf.Clamp01((m.pos.y - m.floor) / .4f);
                m.sr.color = new Color(.72f, .62f, .48f, m.alpha * shade);
            }
            if (!any) Destroy(gameObject);
        }
    }
}
