using UnityEngine;

namespace ScholayGame
{
    /// One shot of the 酸液飞弹车: a glob of acid thrown in an arc from a tube, following its enemy most of the way, that
    /// splashes on the floor and leaves a small pool (AcidPool).
    internal sealed class AcidShell : MonoBehaviour
    {
        internal const float Range = 9.5f;
        const float Speed = 11f, Fps = 14f;
        RhinoMachines machines;
        Enemy target;
        Vector2 from, goal;
        float start, seconds, lived, arc, power;
        SpriteRenderer art;

        internal static AcidShell Launch(RhinoMachines owner, Vector3 mouth, float depth, Vector2 goal, Enemy target, float power)
        {
            var art = RhinoRigArt.Layer(null, RhinoRigArt.AcidShot, "Acid shell");
            var shell = art.gameObject.AddComponent<AcidShell>();
            shell.machines = owner; shell.art = art; shell.target = target; shell.goal = goal; shell.power = power;
            shell.from = new Vector2(mouth.x, depth);
            shell.start = mouth.y - DepthBody.ScreenY(depth);
            shell.seconds = Mathf.Clamp(Mathf.Abs(goal.x - mouth.x) / Speed, .38f, .8f);
            shell.arc = .5f + shell.seconds * 1.1f;
            shell.Place(0f);
            LanVisual.Track(shell);
            return shell;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || LanMenu.SoloPaused) return;
            if (!machines) { Destroy(gameObject); return; }
            lived += dt;
            float t = lived / seconds;
            if (t < .7f && target && target.Alive)
                goal = Vector2.MoveTowards(goal, new Vector2(target.X, target.Depth), 7f * dt);
            if (t >= 1f)
            {
                AcidPool.Spill(machines, goal, power);
                Destroy(gameObject);
                return;
            }
            Place(t);
        }

        void Place(float t)
        {
            var was = transform.position;
            var at = Vector2.Lerp(from, goal, t);
            transform.position = Floor.Point(at.x, at.y, Mathf.Lerp(start, 0f, t * t) + 4f * t * (1f - t) * arc * .5f);
            var way = transform.position - was;
            if (t > 0f && way.sqrMagnitude > .000001f) transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            else transform.rotation = Quaternion.Euler(0f, 0f, goal.x < from.x ? 160f : 20f);
            art.flipY = goal.x < from.x;   // its light stays on top
            var frames = RhinoRigArt.Frames(RhinoRigArt.AcidShot);
            if (frames.Length > 0) art.sprite = frames[(int)(lived * Fps) % frames.Length];
            art.sortingOrder = Floor.Order(at.y) + 14;
        }
    }

    /// Where an acid shell came down: the splash, then the pool on the floor that eats at whoever stands in it.
    internal sealed class AcidPool : MonoBehaviour
    {
        internal const int Splash = 60, Bite = 10;
        internal const float PoolSeconds = 2f, BiteEvery = .5f, HalfWidth = .95f, HalfDepth = .45f;
        const float SplashFps = 16f, PoolFps = 5f, FadeSeconds = .35f;
        static readonly Color Light = new Color32(165, 235, 60, 255);
        RhinoMachines machines;
        SpriteRenderer art;
        Vector2 at;
        float born, bites, power;

        internal static void Spill(RhinoMachines owner, Vector2 at, float power)
        {
            var art = RhinoRigArt.Layer(null, RhinoRigArt.AcidSplash, "Acid pool");
            var pool = art.gameObject.AddComponent<AcidPool>();
            pool.machines = owner; pool.art = art; pool.at = at; pool.power = power;
            pool.born = Time.time; pool.bites = BiteEvery;
            float scale = DepthBody.Scale(at.y);
            art.transform.position = Floor.Point(at.x, at.y);
            art.transform.localScale = new Vector3(Random.value < .5f ? -scale : scale, scale, 1f);
            pool.Show();
            LanVisual.Track(pool);
            owner.Strike(at, HalfWidth + .1f, HalfDepth + .05f, Mathf.RoundToInt(Splash * power), HitType.Heavy, Element.Life);
            SkillFx.Flash(Floor.Point(at.x, at.y, .4f), Light, 2f, .9f, .3f, share: true);
            GameAudio.Action(GameAudio.Cue.AcidSplat, at.x);
            GameFeel.Shake(.06f, .08f);
        }

        void Update()
        {
            if (Time.deltaTime <= 0f || LanMenu.SoloPaused) { born += Time.unscaledDeltaTime * (LanMenu.SoloPaused ? 1f : 0f); return; }
            if (!machines || !Show()) { Destroy(gameObject); return; }
            if ((bites -= Time.deltaTime) > 0f) return;
            bites += BiteEvery;
            machines.AcidBite(at, HalfWidth, HalfDepth, Mathf.Max(1, Mathf.RoundToInt(Bite * power)));
        }

        /// False once the pool has dried up.
        bool Show()
        {
            float t = Time.time - born;
            var splash = RhinoRigArt.Frames(RhinoRigArt.AcidSplash);
            int i = (int)(t * SplashFps);
            if (i < splash.Length)
            {
                art.sprite = splash[i];
                art.sortingOrder = Floor.Order(at.y) + 8;   // thrown up round whoever stands there
                return true;
            }
            t -= splash.Length / SplashFps;
            var pool = RhinoRigArt.Frames(RhinoRigArt.AcidPuddle);
            if (pool.Length > 0) art.sprite = pool[(int)(t * PoolFps) % pool.Length];
            art.sortingOrder = -15;   // on the floor, under everyone
            art.color = new Color(1f, 1f, 1f, Mathf.Clamp01((PoolSeconds - t) / FadeSeconds));
            return t < PoolSeconds;
        }
    }
}
