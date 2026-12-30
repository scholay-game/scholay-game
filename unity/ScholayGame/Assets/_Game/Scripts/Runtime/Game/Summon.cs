using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// How one summon style plays (Yami's three styles are three of these; "只换参数包，不换模型").
    public class SummonStyle
    {
        public string id, name, hint;
        public int count = 1;
        public float scale = 1f;
        public Color tint = Color.white;
        public int hp = 60;
        public int dmgMin = 10, dmgMax = 14;
        public float attackInterval = 1f;
        public HitType hit = HitType.Light;
        public float knock = 3f;
        public StatusDef aura;          // applied to enemies touching the summon
        public float auraRadius = 1.1f, auraEvery = 0.8f;
    }

    /// A summon (SYSTEMS.md 二 / 三): its own small fighter that flies with its master, picks the nearest enemy and
    /// dive-attacks it. Every attack and hit is broadcast as the MASTER's, with the summon proc coefficient, so the
    /// master's items work on summons too. Death never costs the master anything; the kit respawns it after a while.
    /// Needs 4 clips: owl-idle / owl-move / owl-attack / owl-hurt (falls back to a tinted mini Yami until they exist).
    [RequireComponent(typeof(LayeredCharacterView), typeof(DepthBody))]
    public class Summon : MonoBehaviour, ICombatant
    {
        public static readonly List<Summon> All = new List<Summon>();
        enum S { Follow, Approach, Attack, Hurt, Dead }

        PlayerController owner;
        SummonStyle style;
        int slot;
        LayeredCharacterView view;
        DepthBody body;
        ClipPlayer anim;
        LayeredClip idle, move, attack, hurt;
        S state;
        Enemy target;
        int hp;
        float facing = 1f, atkCd, timer, think, auraClock, bob, fade = 1f;
        bool struck, fallbackArt;

        public StatBlock Stats { get; } = new StatBlock();
        public StatusHost Status { get; private set; }
        public Team Team => Team.Player;
        public string Name => "猫头鹰";
        public bool Alive => state != S.Dead;
        public float X => body.x;
        public float Depth => body.depth;
        public Vector3 Center => body.GroundPoint + Vector3.up * (body.height + 0.35f * style.scale);
        public PlayerController Owner => owner;
        public int Slot => slot;
        public int Hits { get; private set; }

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public static Summon Spawn(PlayerController owner, SummonStyle style, int slot)
        {
            var go = new GameObject("Summon");
            go.transform.SetParent(owner.transform.parent);
            go.AddComponent<DepthBody>();
            go.AddComponent<LayeredCharacterView>();
            var s = go.AddComponent<Summon>();
            s.Init(owner, style, slot);
            return s;
        }

        void Init(PlayerController o, SummonStyle st, int i)
        {
            owner = o; style = st; slot = i;
            view = GetComponent<LayeredCharacterView>();
            body = GetComponent<DepthBody>();
            var a = o.assets;
            view.holds = a.holds;
            view.SetMaterial(a.flashMaterial);
            idle = a.Clip("owl-idle");
            fallbackArt = idle == null;
            if (fallbackArt) { idle = a.Clip("giraffe-idle"); move = a.Clip("giraffe-walk"); attack = a.Clip("giraffe-melee", "giraffe-idle"); hurt = a.Clip("giraffe-hurt", "giraffe-idle"); }
            else { move = a.Clip("owl-move", "owl-idle"); attack = a.Clip("owl-attack", "owl-idle"); hurt = a.Clip("owl-hurt", "owl-idle"); }
            anim = new ClipPlayer(view);
            Status = gameObject.AddComponent<StatusHost>();
            Status.Init(this);
            hp = st.hp;
            float sc = st.scale * (fallbackArt ? 0.5f : 1f);
            transform.localScale = new Vector3(sc, sc, 1);
            body.x = o.X - o.Facing * (0.8f + i * 0.5f);
            body.depth = Mathf.Clamp(o.Depth + ((i % 2 == 0) ? 0.3f : -0.3f), DepthBody.MinDepth, DepthBody.MaxDepth);
            body.height = 1.1f;
            body.shadow = WorldUtil.Shadow(transform, 0.45f * st.scale);
            atkCd = 0.4f + i * 0.25f;
            anim.Play(idle);
            FxClip.Play("summon-poof", Center, body.SortingOrder + 5, width: 1.5f, share: true);
            Refresh();
        }

        public bool ApplyDamage(int damage, HitInfo info, ICombatant attacker)
        {
            if (!Alive) return false;
            hp -= damage;
            if (hp <= 0) { state = S.Dead; timer = 0; anim.Hold(hurt, 0); return true; }
            if (!info.tick) { state = S.Hurt; timer = 0.25f; anim.Hold(hurt, 0); }
            return true;
        }

        public void Heal(int amount) { if (Alive) hp = Mathf.Min(style.hp, hp + Mathf.Max(0, amount)); }

        /// Can an enemy swing from (x, depth) facing `dir` reach this summon? (summons fly low, so ground swings reach them)
        public bool CanBeHitBy(float x, float depth, float dir, float reach, float depthRange)
        {
            float ahead = (body.x - x) * dir;
            return Alive && LanWorld.Available(owner) && ahead > -0.2f && ahead < reach && Mathf.Abs(body.depth - depth) <= depthRange;
        }

        internal void SetLanPresence(bool online)
        {
            gameObject.SetActive(online);
            if (body.shadow) body.shadow.gameObject.SetActive(online);
        }

        public void Despawn()
        {
            if (body && body.shadow) Destroy(body.shadow.gameObject);
            Destroy(gameObject);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0 || !LanWorld.Available(owner)) { Refresh(); return; }
            bob += dt;
            atkCd -= dt;
            if (state == S.Dead)
            {
                timer += dt;
                body.height = Mathf.Max(0f, body.height - 3f * dt);
                fade = Mathf.Clamp01(1f - timer / 0.6f);
                Refresh();
                if (timer > 0.6f) Despawn();
                return;
            }
            body.height = Mathf.Lerp(body.height, 1.1f + Mathf.Sin(bob * 3f + slot) * 0.08f, 1f - Mathf.Pow(0.01f, dt));

            if ((think -= dt) <= 0) { think = 0.25f; PickTarget(); }
            if (style.aura != null && (auraClock -= dt) <= 0) { auraClock = style.auraEvery; Aura(); }

            switch (state)
            {
                case S.Hurt:
                    if ((timer -= dt) <= 0) state = S.Follow;
                    break;
                case S.Attack:
                    timer += dt;
                    int f = timer < 0.12f ? 0 : timer < 0.3f ? 1 : 2;
                    anim.Hold(attack, f);
                    if (f == 1) { body.x += facing * 3.5f * dt; if (!struck) { struck = true; Strike(); } }
                    if (timer >= 0.45f) { state = S.Follow; atkCd = style.attackInterval; }
                    break;
                default:
                    float wantX, wantD;
                    if (target && target.Alive)
                    {
                        state = S.Approach;
                        facing = target.X >= body.x ? 1f : -1f;
                        wantX = target.X - facing * 0.75f;
                        wantD = target.Depth;
                        if (Mathf.Abs(target.X - body.x) < 0.95f && Mathf.Abs(target.Depth - body.depth) < 0.25f && atkCd <= 0)
                        {
                            state = S.Attack; timer = 0; struck = false;
                            CombatEvents.Attack(this, owner, DamageSource.Summon, CombatEvents.SummonProcCoef);
                            break;
                        }
                    }
                    else
                    {
                        state = S.Follow;
                        wantX = owner.X - owner.Facing * (0.9f + slot * 0.6f);
                        wantD = Mathf.Clamp(owner.Depth + ((slot % 2 == 0) ? 0.3f : -0.3f), DepthBody.MinDepth, DepthBody.MaxDepth);
                        if (Mathf.Abs(wantX - body.x) > 0.1f) facing = Mathf.Sign(wantX - body.x);
                    }
                    float sp = 5.2f;
                    float dx = Mathf.Clamp(wantX - body.x, -sp * dt, sp * dt);
                    float dd = Mathf.Clamp(wantD - body.depth, -sp * 0.6f * dt, sp * 0.6f * dt);
                    body.x += dx; body.depth = Mathf.Clamp(body.depth + dd, DepthBody.MinDepth, DepthBody.MaxDepth);
                    bool moving = Mathf.Abs(dx) > 0.01f || Mathf.Abs(dd) > 0.01f;
                    anim.Play(moving ? move : idle);
                    anim.Tick(dt);
                    break;
            }
            Refresh();
        }

        void PickTarget()
        {
            target = null;
            float best = 1e9f;
            foreach (var e in Enemy.All)
            {
                if (!e.Alive || e.Height > 1.6f) continue;
                if (Mathf.Abs(e.X - owner.X) > 8f || Mathf.Abs(e.Depth - owner.Depth) > 1.8f) continue;   // stay near the master
                float d = Mathf.Abs(e.X - body.x) + Mathf.Abs(e.Depth - body.depth) * 2f;
                if (d < best) { best = d; target = e; }
            }
        }

        void Strike()
        {
            GameAudio.Action(GameAudio.Cue.FamiliarSwipe, body.x, 1.12f);
            if (!target || !target.Alive) return;
            if (Mathf.Abs(target.X - body.x) > 1.3f || Mathf.Abs(target.Depth - body.depth) > 0.4f) return;
            float mul = owner.Stats.Get(Stat.Damage);   // summons inherit their master's damage buffs
            var round = Round;
            var aff = round != null ? round.Main : AmmoAffix.Pierce;
            int min = Mathf.RoundToInt(style.dmgMin * mul), max = Mathf.RoundToInt(style.dmgMax * mul);
            DamageSystem.Deal(new DamagePacket
            {
                attacker = this, owner = owner, source = DamageSource.Summon, min = min, max = max,
                procCoef = CombatEvents.SummonProcCoef,
                element = round != null ? round.Element : Element.None,
                status = round != null ? AmmoAffixes.StatusOf(aff) : null, statusStacks = round != null ? round.Level(aff) : 0,
                reaction = new HitInfo { type = style.hit, dirX = facing, knock = style.knock, shake = 0.04f, point = target.Center },
            }, target);
            if (round != null && aff == AmmoAffix.Explode && target)
                AmmoMelee.Blast(owner, target.Center, target, round.Level(aff), (min + max) / 2);
            Hits++;
        }

        /// 3b: each of 雅美's owls carries one affix of hers for good, handed out in turn by slot (猫头鹰每只固定一种属性).
        /// First version: the element and 爆炸 act on its strike, the rest only colour it. Null without affixes.
        internal AmmoRound Round
        {
            get
            {
                if (!owner) return null;
                var a = owner.Rounds.Active();
                return a.Count == 0 ? null : new AmmoRound(a[slot % a.Count]);
            }
        }

        void Aura()
        {
            foreach (var e in Enemy.All)
                if (e.Alive && Mathf.Abs(e.X - body.x) < style.auraRadius && Mathf.Abs(e.Depth - body.depth) < 0.45f)
                    e.Status.Apply(style.aura, 1, owner);
        }

        void Refresh()
        {
            var s = transform.localScale; s.x = Mathf.Abs(s.x) * (facing >= 0 ? 1 : -1); transform.localScale = s;
            body.Sync();
            view.sortingOrder = CagedPupilRoom.OrderOf(body);
            var t = style.tint;
            var r = Round;
            if (r != null) t = Color.Lerp(t, r.Color, .35f);
            view.tint = new Color(t.r, t.g, t.b, (fallbackArt ? 0.8f : 1f) * fade);
            view.Apply();
        }
    }
}
