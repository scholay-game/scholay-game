using System.Collections.Generic;
using Unity.Behavior;
using UnityEngine;

namespace ScholayGame
{
    /// 怪物群的脑子 (第五张清单第 17–21 条, 主创 12-19: 「就用 官方的behavior直接上」). A campaign grunt or elite that has one walks
    /// by a Unity Behavior graph (Resources/Behavior/MobBrain, built by Scholay/Build Mob Brain Graph): 没发现 → 发现（回头愣一下，
    /// 叫一声）→ 靠近 → 出手 → 收招, and back to 靠近; or, chased too far from its own patch, 走回原处. The graph only decides
    /// what comes next; the nodes call the methods below, and Enemy.Update still runs the wind-up, the strike, the recovery
    /// and every reaction to a hit (硬直、倒地、冰冻) as before. Bosses and the old Level01 rooms keep the hand-written Chase.
    ///
    /// No formation (主创 12-19: 「一直避让 + 一圈等位 … 非常不自然」): each mob has a temper. 直冲 walks straight in; 试探 comes
    /// closer slowly, stops a moment, then goes in; a shooter (Enemy.Ranged.cs) walks to where it can shoot and stands. One that
    /// finds every attack slot at its hero taken does something of its own where it is (breathes, sways, half a step back),
    /// never circling. They only keep from standing on the very same spot, and never push while winding up or striking.
    ///
    /// 仇恨: a mob in an ordinary maze room starts not having seen anyone. A hero within AlertRange (about half a screen) or a
    /// hit wakes it, and its whole pack (the few that spawned together) wakes with it, each a moment apart. It goes for the hero
    /// that has hurt it most (co-op), else the nearest. 拴绳: a hero LeashRange from its patch, none near it, and it walks back,
    /// forgets them and stands again, keeping its wounds. A locked room's mobs (an elite room, a boss's) are awake from the start.
    /// Host only in co-op: guests draw what the host sends, as before.
    public partial class Enemy
    {
        internal enum Temper { Rush, Stalk, Shooter }

        /// Tuning (enemy.alertRange: 0 is half the screen's width; enemy.leashRange; enemy.brain: 0 turns the graph off).
        public static float AlertRange = 0f, LeashRange = 12f;
        public static bool BrainOn = true;
        static BehaviorGraph brainGraph;
        static bool brainLoaded;

        sealed class Brain
        {
            public int pack;
            public bool arena, noticed, reacted, returning;
            public float wakeAt = -1f, pause, fidget, stalkPause, wander, speed = 1f;
            public int stalkPhase;
            public Vector2 home, fidgetTo, wanderTo;
            public Temper temper;
            public PlayerController sticky;
            public readonly Dictionary<PlayerController, float> threat = new();
        }
        Brain brain;

        /// Walked by the behaviour graph.
        internal bool Brained => brain != null;
        internal bool Noticed => brain == null || brain.noticed;
        internal Temper TemperOf => brain?.temper ?? Temper.Rush;
        internal int Pack => brain?.pack ?? -1;

        static BehaviorGraph BrainGraph
        {
            get
            {
                if (brainLoaded) return brainGraph;
                brainLoaded = true;
                var all = Resources.LoadAll<BehaviorGraph>("Behavior/MobBrain");
                brainGraph = all.Length > 0 ? all[0] : null;
                if (!brainGraph) Debug.LogWarning("[MobBrain] Resources/Behavior/MobBrain has no graph: mobs walk the old way");
                return brainGraph;
            }
        }

        /// Give a grunt or elite the graph (LevelDirector.SpawnCampaignEnemy, after Init). arena: awake at once (locked rooms).
        internal void GiveBrain(int pack, bool arena)
        {
            if (isBoss || brain != null || !BrainOn || !BrainGraph) return;
            brain = new Brain
            {
                pack = pack, arena = arena, noticed = arena, reacted = arena,
                home = new Vector2(body.x, body.depth),
                temper = shot != null ? Temper.Shooter : TemperFor(clipPrefix, isElite),
                speed = Random.Range(.88f, 1.1f),
                wander = Random.Range(1f, 3f),
            };
            if (!arena) facing = Random.value < .5f ? -1f : 1f;   // looking about, not at anyone yet
            var agent = gameObject.AddComponent<BehaviorGraphAgent>();
            agent.Graph = BrainGraph;
        }

        /// Its temper: elites feel their way in; of the grunts, some kinds mostly come straight and some mostly feel their way,
        /// and each one may be the other kind of its kind.
        static Temper TemperFor(string prefix, bool elite)
        {
            if (elite) return Random.value < .8f ? Temper.Stalk : Temper.Rush;
            int h = 17;
            foreach (char c in prefix ?? "") h = h * 31 + c;
            bool cautious = (h & 0x7fffffff) % 2 == 0;
            return Random.value < (cautious ? .65f : .3f) ? Temper.Stalk : Temper.Rush;
        }

        /// Free to move on its own this frame (a node does nothing otherwise and keeps waiting).
        bool BrainCanAct => State == EnemyState.Chase && !AiPaused && !Frozen && !Held && Time.deltaTime > 0f;

        static float Alert
        {
            get
            {
                if (AlertRange > 0f) return AlertRange;
                var cam = Camera.main;
                return cam && cam.orthographic ? cam.orthographicSize * cam.aspect : 8f;
            }
        }

        bool HeroWithin(float range, Vector2 from, out PlayerController who)
        {
            who = null;
            if (!level) return false;
            float best = float.MaxValue;
            foreach (var hero in level.Heroes)
            {
                if (!LanWorld.Available(hero)) continue;
                float dx = (hero.X - from.x) / range, dd = (hero.Depth - from.y) / (range * .75f);
                float d = dx * dx + dd * dd;
                if (d <= 1f && d < best) { best = d; who = hero; }
            }
            return who;
        }

        /// It has seen someone (or been hit): it and, a moment later each, the rest of its pack.
        internal void WakeUp(PlayerController by, bool pack = true)
        {
            if (brain == null || brain.noticed) return;
            brain.noticed = true; brain.reacted = false; brain.returning = false; brain.wakeAt = -1f;
            if (by) target = by;
            if (!pack || brain.pack < 0 ) return;
            foreach (var e in All)
                if (e != this && e.brain != null && e.brain.pack == brain.pack && !e.brain.noticed && e.brain.wakeAt < 0f && e.Alive)
                {
                    e.brain.wakeAt = Time.time + Random.Range(.15f, .55f);
                    if (by) e.target = by;
                }
        }

        /// A hit from a hero (or the hero's summon): it remembers who, and it is awake.
        void BrainHurtBy(ICombatant attacker, int damage)
        {
            if (brain == null) return;
            var hero = attacker as PlayerController ?? (attacker as Summon)?.Owner;
            if (!hero) { WakeUp(null); return; }
            brain.threat.TryGetValue(hero, out float t);
            brain.threat[hero] = t + Mathf.Max(1, damage);
            if (!brain.noticed) WakeUp(hero);
            brain.returning = false;
        }

        /// Who it goes for: the hero that hurt it most (with a margin, so it does not flicker between two), else the nearest.
        PlayerController BrainTarget()
        {
            PlayerController best = null, nearest = level.NearestHero(body.x, body.depth);
            float most = 0f;
            foreach (var kv in brain.threat)
                if (LanWorld.Available(kv.Key) && kv.Value > most) { most = kv.Value; best = kv.Key; }
            if (!best) return brain.sticky = nearest;
            if (brain.sticky && brain.sticky != best && LanWorld.Available(brain.sticky) &&
                brain.threat.TryGetValue(brain.sticky, out float mine) && mine * 1.25f >= most) return brain.sticky;
            return brain.sticky = best;
        }

        // ---------------------------------------------------------------- the graph's nodes (Behavior/MobNodes.cs)

        /// 没发现：站着，或在自己那一片慢慢走。Success once it has noticed someone.
        internal bool BrainUnaware()
        {
            if (brain.noticed) return true;
            if (brain.wakeAt >= 0f && Time.time >= brain.wakeAt) { WakeUp(target, false); return true; }
            if (!BrainCanAct) return false;
            if (HeroWithin(Alert, new Vector2(body.x, body.depth), out var seen)) { WakeUp(seen); return true; }
            // a slow look about its own patch
            float dt = Time.deltaTime;
            if ((brain.wander -= dt) <= 0f)
            {
                brain.wander = Random.Range(2.5f, 5f);
                brain.wanderTo = brain.home + new Vector2(Random.Range(-1.3f, 1.3f), Random.Range(-.6f, .6f));
            }
            if (brain.wanderTo != Vector2.zero && Vector2.Distance(brain.wanderTo, new Vector2(body.x, body.depth)) > .15f)
                MoveTo(brain.wanderTo.x, brain.wanderTo.y, .32f, dt, true);
            else { brain.wanderTo = Vector2.zero; anim.Play(idle); }
            return false;
        }

        /// 发现：回头，愣一下，叫一声（没有字）。Success when the pause is over.
        internal bool BrainNotice()
        {
            if (brain.reacted) return true;
            if (!BrainCanAct) return false;
            if (brain.pause <= 0f)
            {   // the first frame: turn to the hero and cry out
                if (target) facing = Mathf.Sign(target.X - body.x) is var s && s != 0f ? s : facing;
                brain.pause = Random.Range(.35f, .7f);
                anim.Play(idle);
                GameAudio.Action(Mechanical(clipPrefix) ? GameAudio.Cue.NoticeMech : GameAudio.Cue.NoticeBeast, body.x);
                noticeFlash = .08f;   // a small start, the only sign
                return false;
            }
            if ((brain.pause -= Time.deltaTime) > 0f) { anim.Play(idle); return false; }
            brain.pause = 0f; brain.reacted = true;
            attackCd = Mathf.Max(attackCd, Random.Range(.2f, .6f));
            return true;
        }

        /// 拴绳：false while nobody has run off with it (the graph tries 靠近 instead); true when it is home again.
        internal bool? BrainLeash()
        {
            if (brain.arena) return false;
            if (!brain.returning)
            {
                if (!target || Mathf.Abs(target.X - brain.home.x) <= LeashRange ||
                    HeroWithin(Alert * .6f, new Vector2(body.x, body.depth), out _)) return false;
                brain.returning = true;
            }
            if (!BrainCanAct) return null;
            float dt = Time.deltaTime;
            var here = new Vector2(body.x, body.depth);
            if (Vector2.Distance(here, brain.home) > .2f) { MoveTo(brain.home.x, brain.home.y, .8f, dt, false); return null; }
            // home: it forgets them and stands again, keeping its wounds
            brain.returning = false; brain.noticed = false; brain.reacted = false; brain.threat.Clear(); brain.sticky = null;
            brain.stalkPhase = 0; anim.Play(idle);
            return true;
        }

        /// 靠近（按脾气）。Success as soon as it has started something (any attack), or a hit has taken it out of Chase.
        internal bool BrainApproach()
        {
            if (State != EnemyState.Chase) return true;
            if (!BrainCanAct || Fleeing || ambushing) return false;   // running away, or cloaked on its way round: Chase does those
            float dt = Time.deltaTime;
            if (!target || !target.IsAlive) { anim.Play(idle); return false; }
            gearDownRolled = false;
            float dx = target.Body.x - body.x, dd = target.Body.depth - body.depth;
            if (Mathf.Abs(dx) > .05f && brain.fidget <= 0f) facing = Mathf.Sign(dx);
            if (brain.fidget > 0f) { Fidget(dt); return false; }
            if (attackCd <= 0 && Mathf.Abs(dx) < 1.05f * visualScale && Mathf.Abs(dd) < .25f)
            {
                if (!SlotFree()) { attackCd = Random.Range(.5f, 1.1f); BeginFidget(); return false; }
                StartMelee();
                return true;
            }
            if (attackCd <= 0 && StuckAtDoor && SlotFree()) { StartMelee(); return true; }   // 越狱猩猩's door is in its way (Enemy.Door.cs)
            if (TryShoot(dt, dx, dd) || TryDash(dt, dx, dd) || TryBlink(dx) || TryAmbush(dx) || TryPounce(dx, dd) ||
                TryHook(dt, dx, dd) || TrySpit(dx, dd))
                return State != EnemyState.Chase;
            // close, and every attack slot at its hero is taken: it waits where it is, not pressing in
            if (Mathf.Abs(dx) < 2.6f * visualScale && !SlotFree()) { BeginFidget(); return false; }
            TemperWalk(dt, dx);
            return false;
        }

        /// 出手：the wind-up and the strike run in Update; Success when they are over.
        internal bool BrainStrike() => State != EnemyState.Windup && State != EnemyState.Strike;

        /// 收招：the recovery (and any hit reaction) runs in Update; Success when it walks again.
        internal bool BrainRecover()
        {
            if (State != EnemyState.Chase) return false;
            brain.stalkPhase = 0;
            return true;
        }

        /// A grunt's or elite's ordinary swing begins: the wind-up and its floor warning. The one place for both, for the old
        /// walk (Chase) and the graph's (BrainApproach).
        void StartMelee()
        {
            State = EnemyState.Windup; timer = windupTotal = GearWarn(MeleeWindup, "普攻", false);
            hitHeroes.Clear(); hitSummons.Clear(); vx = 0f;
            WarnForward(Rooted ? 0f : .44f, .14f, 1.15f * visualScale, MeleeWindup, TeleRed);   // a turret swings without a step
            BeginWindup(isElite ? GameAudio.Cue.WindupHeavy : GameAudio.Cue.WindupMelee, isElite);   // an elite's swing is a heavy one
        }

        void TemperWalk(float dt, float dx)
        {
            float speed = Stats.Get(Stat.MoveSpeed) * brain.speed;
            float px = Mathf.Clamp(target.Body.x - Mathf.Sign(dx == 0f ? -facing : dx) * .85f * visualScale, minX, maxX), pd = target.Body.depth;
            if (RoundDoor(ref px, ref pd)) { MoveTo(px, pd, speed, dt, true); return; }   // Enemy.Door.cs
            if (brain.temper == Temper.Stalk)
            {
                float gap = Mathf.Abs(dx);
                switch (brain.stalkPhase)
                {
                    case 0:   // closer, slowly, to a little way off
                        if (gap > 2.8f * visualScale) { MoveTo(px, pd, speed * .55f, dt, true); return; }
                        brain.stalkPhase = 1; brain.stalkPause = Random.Range(.5f, 1.2f);
                        goto case 1;
                    case 1:   // stops a moment, watching
                        if ((brain.stalkPause -= dt) > 0f) { anim.Play(idle); return; }
                        brain.stalkPhase = 2;
                        goto case 2;
                    case 2:   // then in
                        if (gap > 4.5f * visualScale) brain.stalkPhase = 0;
                        MoveTo(px, pd, speed * 1.15f, dt, true);
                        return;
                }
            }
            MoveTo(px, pd, speed, dt, true);
        }

        /// Every attack slot at its hero is taken: something of its own where it stands, then back to it.
        void BeginFidget()
        {
            brain.fidget = Random.Range(.6f, 1.3f);
            float away = target ? -Mathf.Sign(target.X - body.x) : -facing;
            brain.fidgetTo = Random.value switch
            {
                < .4f => new Vector2(body.x, body.depth),                                         // breathes
                < .7f => new Vector2(body.x + away * Random.Range(.25f, .45f), body.depth),         // half a step back
                _ => new Vector2(body.x, Mathf.Clamp(body.depth + Random.Range(-.3f, .3f), DepthBody.MinDepth, DepthBody.MaxDepth)),   // sways aside
            };
        }

        void Fidget(float dt)
        {
            brain.fidget -= dt;
            if (Vector2.Distance(brain.fidgetTo, new Vector2(body.x, body.depth)) > .05f) MoveTo(brain.fidgetTo.x, brain.fidgetTo.y, .45f, dt, false);
            else anim.Play(idle);
        }

        /// Walk straight to a point (no arcs: each mob its own line), slowing at the end. avoid: keep off another's very spot.
        void MoveTo(float px, float pd, float speedScale, float dt, bool avoid)
        {
            float x = body.x, depth = body.depth;
            float speedX = Mathf.Max(.001f, moveSpeed), speedD = Mathf.Max(.001f, depthSpeed);
            var steering = Vector2.ClampMagnitude(new Vector2((px - x) / speedX, (pd - depth) / speedD) * 4f, 1f);
            if (avoid) steering = Vector2.ClampMagnitude(steering + OnTopOfAnother(), 1f);
            walkVelocity = Vector2.MoveTowards(walkVelocity, steering, 5f * dt);
            body.x = Mathf.Clamp(x + walkVelocity.x * moveSpeed * speedScale * dt, minX, maxX);
            body.depth = Mathf.Clamp(depth + walkVelocity.y * depthSpeed * speedScale * dt, DepthBody.MinDepth, DepthBody.MaxDepth);
            if (Mathf.Abs(body.x - x) > .002f) facing = Mathf.Sign(body.x - x);
            anim.Play(Mathf.Abs(body.x - x) + Mathf.Abs(body.depth - depth) > .01f * dt ? move : idle);
        }

        /// Only against standing on the very same spot: a little apart, one behind another, is fine. One that is winding up or
        /// striking is not pushed and pushes nobody.
        Vector2 OnTopOfAnother()
        {
            Vector2 away = Vector2.zero;
            foreach (var other in All)
            {
                if (other == this || !other.Alive || !other.body || other.isBoss) continue;
                if (other.State == EnemyState.Windup || other.State == EnemyState.Strike) continue;
                // the two bodies' half widths (already drawn size): closer than that, one stands on the other
                float rx = (halfWidth + other.halfWidth) * .8f, rd = .32f;
                var delta = new Vector2((body.x - other.body.x) / rx, (body.depth - other.body.depth) / rd);
                float distance = delta.magnitude;
                if (distance >= 1f) continue;
                if (distance < .001f) away.y += walkOrder < other.walkOrder ? -1f : 1f;
                else away += delta * ((1f - distance) / distance);
            }
            return Vector2.ClampMagnitude(away, 1f) * .9f;
        }
    }
}
