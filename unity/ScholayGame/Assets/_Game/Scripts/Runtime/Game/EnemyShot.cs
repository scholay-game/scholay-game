using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// A grunt's or elite's shot (Enemy.Ranged.cs). It leaves the muzzle, drops to a low flight and flies down the depth
    /// line it was fired along at a steady speed, bursting on the first hero or summon it runs into. A hero rolling
    /// through it or lying on the floor lets it pass, a hero in the air above it (AttackFootprint.ClearHeight) is not
    /// touched, and a precise catch (精准接招) stops it. It bursts at the end of its range or at a wall. Each hero can be
    /// hit once. Co-op guests see it fly and burst (shared FxClips); the campaign statistics bot steps out of its path.
    /// A hook (拖索机, Enemy.Hook.cs) flies the same way with nothing drawn on it (the cable lashing out shows it): the
    /// hero it hurts is dragged back to its thrower, and it bites (its burst) only when it catches something.
    /// A sweep (王子 贴地一鞭, Enemy.Prince.cs) slides along the floor and goes on through whoever it hits, to its end.
    [DefaultExecutionOrder(30)]
    public class EnemyShot : MonoBehaviour
    {
        public static readonly List<EnemyShot> All = new List<EnemyShot>();
        public static int Fired { get; private set; }
        /// What it hits: this far along its line either side of its centre, this far across it.
        internal const float HalfWidth = .3f, HalfDepth = .28f;
        /// How high it flies (below ClearHeight: a jump clears it), and how fast it drops there from the muzzle.
        internal const float FlyHeight = .5f, Drop = 4f, HighFly = 1.9f;   // HighFly: at a hero in the 扑翼机 ahead

        Enemy owner;
        float x, depth, dir, speed, end, height, minX, maxX, burstWidth;
        float setOff;   // where its thrower stood, until its first step: a door between there and the muzzle stops it (Enemy.Door.cs)
        int damage, createdFrame;
        bool heavy, floorBurst, hook, sweep;
        string burst;
        readonly HashSet<PlayerController> heroes = new HashSet<PlayerController>();
        readonly HashSet<Summon> summons = new HashSet<Summon>();

        public Enemy Owner => owner;
        public float X => x;
        public float Depth => depth;
        public float Direction => dir;
        public float Speed => speed;
        public float Height => height;

        /// The path still ahead of it, and how long until its front reaches atX (0 once it is there). False once it is
        /// spent. The campaign statistics bot (CampaignBot) steps out of the path.
        internal bool Warns(float atX, out AttackFootprint path, out float inSeconds)
        {
            path = Path(x, end);
            inSeconds = Mathf.Max(0f, (atX - x) * dir - HalfWidth) / Mathf.Max(.1f, speed);
            return enabled;
        }

        AttackFootprint Path(float from, float to) => AttackFootprint.Forward(from, to, dir, HalfWidth, depth, HalfDepth, minX, maxX);

        int Order => DepthBody.Order(depth) + 6;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { All.Clear(); Fired = 0; }

        /// Fires a shot from the muzzle (x, depth, at height) along dir; it flies range units at speed units a second.
        /// fly loops while it flies (flyWidth wide, the head at the front; none for null), burst plays where it ends (on
        /// the floor for floorBurst). A hook drags the hero it hurts to its owner (Enemy.HookCaught).
        internal static EnemyShot Fire(Enemy owner, float x, float depth, float height, float dir, float range, float speed,
                                       int damage, bool heavy, string fly, float flyWidth, string burst, float burstWidth, bool floorBurst,
                                       bool hook = false, bool sweep = false)
        {
            var go = new GameObject("Enemy shot");
            go.transform.SetParent(owner.transform.parent, false);
            var s = go.AddComponent<EnemyShot>();
            s.owner = owner; s.x = x; s.depth = depth; s.height = height; s.dir = dir < 0f ? -1f : 1f; s.speed = speed;
            s.minX = owner.minX; s.maxX = owner.maxX;
            s.setOff = owner.X;
            s.end = Mathf.Clamp(x + s.dir * range, owner.minX, owner.maxX);
            s.damage = damage; s.heavy = heavy;
            s.burst = burst; s.burstWidth = burstWidth; s.floorBurst = floorBurst; s.hook = hook; s.sweep = sweep;
            s.createdFrame = Time.frameCount;
            s.Place();
            // the clip's middle sits a quarter of its width behind the shot, so its bright head is where it hits
            if (!string.IsNullOrEmpty(fly))
                FxClip.Play(fly, go.transform.position - Vector3.right * (sweep ? 0f : s.dir * flyWidth * .25f), s.Order, width: flyWidth,
                    flip: s.dir < 0f, loop: true, follow: go.transform, share: true);
            Fired++;
            return s;
        }

        void Place() => transform.position = new Vector3(x, DepthBody.ScreenY(depth) + height, 0f);

        void Update()
        {
            if (!owner) { Burst(false); return; }   // its shooter is gone: the shot bursts where it is instead of vanishing mid-air
            float dt = Time.deltaTime;
            if (dt <= 0f || Time.frameCount == createdFrame) return;
            float from = x;
            x = Mathf.MoveTowards(x, end, speed * dt);
            if (!sweep) height = Mathf.MoveTowards(height, RhinoMachines.AloftIn(Path(x, end)) ? HighFly : FlyHeight, Drop * dt);
            Place();
            float first = setOff; setOff = float.NaN;
            if (owner.MeetsDoor(Path(from, x), heavy, dir, heroes, summons, out float door, height, first) && !sweep) { x = door; Place(); Burst(true); return; }   // on 越狱猩猩's door
            if (owner.StrikeArea(Path(from, x), damage, heavy, dir, heroes, summons, hook ? owner.HookCaught : null, shot: !sweep) > 0 && !sweep) { Burst(true); return; }
            if (Mathf.Approximately(x, end)) Burst(false);
        }

        void Burst(bool hit)
        {
            if (!enabled) return;
            enabled = false;
            if (sweep || (hook && !hit)) { Destroy(gameObject); return; }   // an empty hook is reeled back in (the cable's lash ends)
            var at = floorBurst ? new Vector3(x, DepthBody.ScreenY(depth), 0f) : transform.position;
            FxClip.Play(burst, at, Order + 1, width: burstWidth * (hit ? 1f : .7f), flip: dir < 0f, share: true);
            Destroy(gameObject);
        }
    }
}
