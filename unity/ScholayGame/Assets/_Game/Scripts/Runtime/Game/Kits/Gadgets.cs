using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Shared bits for skill objects that live on the depth floor.
    static class Floor
    {
        public static Vector3 Point(float x, float depth, float h = 0f) => new Vector3(x, DepthBody.ScreenY(depth) + h, 0);
        public static int Order(float depth) => 1000 - Mathf.RoundToInt(depth * 100f);

        public static Enemy Nearest(float x, float depth, float maxDx = 12f, float maxDd = 3f, ICollection<Enemy> skip = null)
        {
            Enemy best = null; float bd = 1e9f;
            foreach (var e in Enemy.All)
            {
                if (!e.Alive || (skip != null && skip.Contains(e))) continue;
                float dx = Mathf.Abs(e.X - x), dd = Mathf.Abs(e.Depth - depth);
                if (dx > maxDx || dd > maxDd) continue;
                float d = dx + dd * 2f;
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        public static int HitArea(PlayerController owner, float x, float depth, float halfW, float halfD, int min, int max,
                                  HitType type, float knock, float procCoef, StatusDef status = null, int stacks = 1, Element element = Element.None,
                                  System.Action onDamage = null, MeleeStyle meleeStyle = MeleeStyle.None)
        {
            int n = 0;
            bool damagedEnemy = false;
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e.Alive || Mathf.Abs(e.X - x) > halfW || Mathf.Abs(e.Depth - depth) > halfD) continue;
                var hit = DamageSystem.Deal(new DamagePacket
                {
                    attacker = owner, owner = owner, source = DamageSource.Skill, element = element, min = min, max = max, procCoef = procCoef,
                    status = status, statusStacks = stacks,
                    reaction = new HitInfo { type = type, dirX = e.X >= x ? 1f : -1f, knock = knock, shake = 0.1f, point = e.Center,
                        meleeStyle = meleeStyle, meleeFinisher = meleeStyle != MeleeStyle.None },
                }, e);
                damagedEnemy |= hit.damage > 0;
                n++;
            }
            if (damagedEnemy) onDamage?.Invoke();
            return n;
        }
    }

    /// 牛犀犀's self-destruct robot: trundles to the nearest enemy and explodes (element of the current chamber).
    /// Placeholder art (glowing blob); a proper sprite can replace it later.
    public class BomberBot : MonoBehaviour
    {
        public static readonly List<BomberBot> All = new List<BomberBot>();
        PlayerController owner;
        StatusDef status;
        Color color;
        float x, depth, t, fuse = 4f;
        SpriteRenderer body, eye, shadow;
        Sprite[] art;   // drawn robot: walk A, walk B, about to blow (null = placeholder blob)
        public bool Exploded { get; private set; }
        public int Hits { get; private set; }

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public static BomberBot Spawn(PlayerController owner, float x, float depth, StatusDef status, Color color)
        {
            var go = new GameObject("BomberBot");
            var b = go.AddComponent<BomberBot>();
            b.owner = owner; b.x = x; b.depth = depth; b.status = status; b.color = color;
            b.shadow = WorldUtil.Rect(go.transform, "shadow", Vector3.zero, new Vector2(0.55f, 0.16f), new Color32(0x1E, 0x33, 0x2C, 0x66), 0, SpriteFactory.Kind.Circle);
            b.body = WorldUtil.Rect(go.transform, "body", Vector3.zero, new Vector2(0.5f, 0.42f), new Color(0.55f, 0.62f, 0.66f), 0, SpriteFactory.Kind.Blob);
            b.eye = WorldUtil.Rect(go.transform, "eye", Vector3.zero, new Vector2(0.2f, 0.2f), color, 0, SpriteFactory.Kind.Star);
            var a = GameSprites.Get("prop-bomber-a");
            if (a)
            {
                b.art = new[] { a, GameSprites.Get("prop-bomber-b") ?? a, GameSprites.Get("prop-bomber-c") ?? a };
                b.body.sprite = a; b.body.color = Color.white;
                float k = 0.62f / a.bounds.size.x;
                b.body.transform.localScale = new Vector3(k, k, 1f);
                b.eye.transform.localScale *= 0.6f;   // the eye becomes a small chamber-coloured spark on the fuse
            }
            b.Place();
            LanVisual.Track(b);
            return b;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0 || Exploded) return;
            t += dt;
            var target = Floor.Nearest(x, depth, 14f, 3f);
            if (target)
            {
                x += Mathf.Clamp(target.X - x, -3.6f * dt, 3.6f * dt);
                depth += Mathf.Clamp(target.Depth - depth, -2f * dt, 2f * dt);
                if (Mathf.Abs(target.X - x) < 0.6f && Mathf.Abs(target.Depth - depth) < 0.3f) { Explode(); return; }
            }
            if (t >= fuse) { Explode(); return; }
            Place();
        }

        void Place()
        {
            var g = Floor.Point(x, depth);
            int o = Floor.Order(depth);
            float hop = Mathf.Abs(Mathf.Sin(t * 14f)) * 0.08f;
            shadow.transform.position = g; shadow.sortingOrder = o - 1;
            bool late = t > fuse - 1f;
            eye.color = Mathf.Repeat(t * (late ? 10f : 3f), 1f) < 0.5f ? color : Color.white;   // blinks faster before it blows
            eye.sortingOrder = o + 1;
            if (art != null)
            {
                body.sprite = late ? art[2] : art[Mathf.FloorToInt(t * 8f) % 2];
                body.transform.position = g + Vector3.up * (body.sprite.bounds.size.y * body.transform.localScale.y * 0.5f + hop * 0.5f);
                body.sortingOrder = o;
                float top = body.sprite.bounds.size.y * body.transform.localScale.y;
                eye.transform.position = g + Vector3.up * (top + 0.02f + hop * 0.5f) + Vector3.right * 0.04f;   // spark on the fuse
                return;
            }
            body.transform.position = g + Vector3.up * (0.22f + hop); body.sortingOrder = o;
            eye.transform.position = g + Vector3.up * (0.27f + hop) + Vector3.right * 0.06f;
        }

        public void Explode()
        {
            if (Exploded) return;
            Exploded = true;
            var c = Floor.Point(x, depth, 0.3f);
            FxClip.Play("bomb-blast", c, 5000, width: 3.2f, share: true);
            GameFeel.Shake(0.22f, 0.2f);
            GameFeel.Blur(0.1f);
            Hits = Floor.HitArea(owner, x, depth, 1.7f, 0.6f, 45, 60, HitType.Launch, 6f, 0.5f, status, 2);
            Destroy(gameObject);
        }
    }

    /// 雅美's 天降箭矢: arrows fall over an area in front of her for a moment.
    public class ArrowRain : MonoBehaviour
    {
        PlayerController owner;
        float cx, cdepth, t, nextArrow;
        int left = 14, aimed;
        SpriteRenderer marker;
        readonly List<(SpriteRenderer sr, float x, float depth, float h)> arrows = new List<(SpriteRenderer, float, float, float)>();
        public int Hits { get; private set; }
        public const float HalfW = 1.6f, HalfD = 0.7f;

        /// The most recent rain (tests, dev panel).
        public static ArrowRain Last { get; private set; }

        public static ArrowRain Spawn(PlayerController owner, float x, float depth)
        {
            var r = new GameObject("ArrowRain").AddComponent<ArrowRain>();
            Last = r;
            r.owner = owner; r.cx = x; r.cdepth = depth;
            r.marker = WorldUtil.Rect(r.transform, "marker", Floor.Point(x, depth), new Vector2(HalfW * 2.2f, HalfD * 2.2f * DepthBody.ScreenPerDepth(depth)),
                                      new Color(0.6f, 1f, 0.6f, 0.18f), Floor.Order(depth) - 5, SpriteFactory.Kind.Circle);
            var mark = GameSprites.Get("prop-rain-target");
            if (FxClip.Loop(r.marker, "rain-target"))
            {   // animated target mark, laid flat over the area
                var size = FxClip.Size("rain-target");
                r.marker.color = new Color(1f, 1f, 1f, 0.85f);
                r.marker.transform.localScale = new Vector3(HalfW * 2.2f / size.x, HalfD * 2.2f * DepthBody.ScreenPerDepth(depth) / size.y, 1f);
            }
            else if (mark)
            {   // drawn target ellipse, stretched to the area
                r.marker.sprite = mark; r.marker.color = new Color(1f, 1f, 1f, 0.85f);
                r.marker.transform.localScale = new Vector3(HalfW * 2.2f / mark.bounds.size.x, HalfD * 2.2f * DepthBody.ScreenPerDepth(depth) / mark.bounds.size.y, 1f);
            }
            LanVisual.Track(r);
            return r;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            t += dt;
            if (left > 0 && (nextArrow -= dt) <= 0)
            {
                nextArrow = 0.1f; left--;
                float x = cx + Random.Range(-HalfW, HalfW), d = Mathf.Clamp(cdepth + Random.Range(-HalfD, HalfD), DepthBody.MinDepth, DepthBody.MaxDepth);
                if (left % 2 == 0)
                {   // every other arrow is aimed at an enemy in the area (taking turns), so nobody standing in it is left out
                    var inside = new List<Enemy>();
                    foreach (var e in Enemy.All)
                        if (e && e.Alive && Mathf.Abs(e.X - cx) <= HalfW + 0.6f && Mathf.Abs(e.Depth - cdepth) <= HalfD + 0.2f) inside.Add(e);   // a little past the edge too
                    if (inside.Count > 0)
                    {
                        var e = inside[aimed++ % inside.Count];
                        x = e.X + Random.Range(-0.25f, 0.25f);
                        d = Mathf.Clamp(e.Depth + Random.Range(-0.15f, 0.15f), DepthBody.MinDepth, DepthBody.MaxDepth);
                    }
                }
                var sr = GameSprites.World(transform, "arrow", "shot-arrow", Floor.Point(x, d, 4f), 0.7f, Color.white, Floor.Order(d) + 6, SpriteFactory.Kind.Bullet, new Vector2(0.5f, 0.14f));
                if (!GameSprites.Get("shot-arrow")) sr.color = new Color32(170, 240, 170, 255);
                sr.transform.rotation = Quaternion.Euler(0, 0, -90f);
                arrows.Add((sr, x, d, 4f));
                LanVisual.Refresh(this);
            }
            for (int i = arrows.Count - 1; i >= 0; i--)
            {
                var (sr, x, d, h) = arrows[i];
                h -= 14f * dt;
                if (h <= 0f)
                {
                    Hits += Floor.HitArea(owner, x, d, 0.5f, 0.35f, 12, 16, HitType.Light, 0.4f, 0.3f);   // tiny knock: the rain pins enemies instead of pushing them out
                    FxClip.Play("arrow-hit", Floor.Point(x, d, .3f), Floor.Order(d) + 6, width: .9f, angle: -90f, share: true);
                    Destroy(sr.gameObject);
                    arrows.RemoveAt(i);
                    continue;
                }
                sr.transform.position = Floor.Point(x, d, h);
                arrows[i] = (sr, x, d, h);
            }
            if (left == 0 && arrows.Count == 0) Destroy(gameObject);
        }
    }

    /// 雅美's 祝福法阵: a circle on the floor; standing in it gives a damage / attack-speed blessing and slow healing.
    public class BlessingCircle : MonoBehaviour
    {
        public static readonly StatusDef Blessing = new StatusDef
        {
            id = "blessing", name = "祝福", color = new Color32(255, 230, 140, 255), maxStacks = 1, duration = 0.8f,
            perStack = new[] { StatMod.Pct(Stat.Damage, 0.25f), StatMod.Pct(Stat.AttackSpeed, 0.2f) },
        };
        public const float HalfW = 1.8f, HalfD = 0.7f, Seconds = 8f;
        PlayerController owner;
        float x, depth, t, pulse;
        SpriteRenderer glow, ring1, ring2;

        /// The most recent circle (tests, dev panel).
        public static BlessingCircle Last { get; private set; }

        public static BlessingCircle Spawn(PlayerController owner, float x, float depth)
        {
            var c = new GameObject("BlessingCircle").AddComponent<BlessingCircle>();
            Last = c;
            c.owner = owner; c.x = x; c.depth = depth;
            int o = Floor.Order(depth) - 6;
            var g = Floor.Point(x, depth);
            var flat = new Vector2(HalfW * 2f, HalfD * 2f * DepthBody.ScreenPerDepth(depth));
            c.glow = WorldUtil.Rect(c.transform, "glow", g, flat, new Color(1f, 0.9f, 0.5f, 0.22f), o, SpriteFactory.Kind.Circle);
            c.ring1 = WorldUtil.Rect(c.transform, "ring1", g, flat, new Color(1f, 0.85f, 0.4f, 0.8f), o + 1, SpriteFactory.Kind.Ring);
            c.ring2 = WorldUtil.Rect(c.transform, "ring2", g, flat * 0.65f, new Color(1f, 0.95f, 0.7f, 0.6f), o + 1, SpriteFactory.Kind.Ring);
            var art = GameSprites.Get("prop-blessing");
            if (FxClip.Loop(c.ring1, "blessing-circle"))
            {   // the animated rune circle replaces the two plain rings; it is drawn in perspective, so it scales evenly
                float k = flat.x * 1.1f / FxClip.Size("blessing-circle").x;
                c.ring1.color = Color.white;
                c.ring1.transform.localScale = new Vector3(k, k, 1f);
                c.ring2.enabled = false;
            }
            else if (art)
            {   // the drawn rune circle replaces the two plain rings
                c.ring1.sprite = art; c.ring1.color = Color.white;
                c.ring1.transform.localScale = new Vector3(flat.x / art.bounds.size.x, flat.y / art.bounds.size.y, 1f);
                c.ring2.enabled = false;
            }
            LanVisual.Track(c);
            return c;
        }

        void Bless(PlayerController member)
        {
            if (!member || !member.gameObject.activeInHierarchy || !member.IsAlive || !Contains(member.X, member.Depth)) return;
            member.Status.Apply(Blessing, 1, owner);
            ((ICombatant)member).Heal(2);
        }

        public bool Contains(float px, float pd) => Mathf.Abs(px - x) <= HalfW && Mathf.Abs(pd - depth) <= HalfD;

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            t += dt;
            float k = 1f + 0.05f * Mathf.Sin(t * 4f);
            ring2.transform.localScale = new Vector3(HalfW * 2f * 0.65f / 0.32f * k, HalfD * 2f * DepthBody.ScreenPerDepth(depth) * 0.65f / 0.32f * k, 1);
            if ((pulse -= dt) <= 0)
            {
                pulse = 0.5f;
                if (owner && owner.Level)
                {
                    foreach (var member in owner.Level.Heroes) Bless(member);
                }
                else Bless(owner);
                FxClip.Play("draw-glint", Floor.Point(x + Random.Range(-HalfW, HalfW) * 0.8f, depth, 0.2f), Floor.Order(depth) + 5, width: .5f,
                    velocity: Vector2.up * .6f, seconds: .5f, share: true);
            }
            if (t > Seconds - 1f)
            {
                float a = Mathf.Clamp01(Seconds - t);
                glow.color = new Color(1f, 0.9f, 0.5f, 0.22f * a);
                ring1.color = new Color(1f, 0.85f, 0.4f, 0.8f * a);
                ring2.color = new Color(1f, 0.95f, 0.7f, 0.6f * a);
            }
            if (t >= Seconds) Destroy(gameObject);
        }
    }

    /// 热烈's 追踪法弹: orbs that steer to an enemy across depth lines (unlike normal shots).
    public class HomingOrb : MonoBehaviour
    {
        public static readonly List<HomingOrb> All = new List<HomingOrb>();
        PlayerController owner;
        Enemy target;
        float x, depth, h, vx, vd, vh, life = 3f;
        SpriteRenderer sr;
        public static int TotalHits;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public static HomingOrb Spawn(PlayerController owner, Enemy target, float x, float depth, float h, Vector3 kick, Color color)
        {
            var o = new GameObject("HomingOrb").AddComponent<HomingOrb>();
            o.owner = owner; o.target = target; o.x = x; o.depth = depth; o.h = h;
            o.vx = kick.x; o.vd = kick.y; o.vh = kick.z;
            o.sr = GameSprites.World(o.transform, "orb", "shot-homing", Vector3.zero, 0.55f, color, 0, SpriteFactory.Kind.Circle, new Vector2(0.32f, 0.32f));
            o.Place();
            LanVisual.Track(o);
            return o;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            if ((life -= dt) <= 0) { Destroy(gameObject); return; }
            if (!target || !target.Alive) target = Floor.Nearest(x, depth, 14f, 3f);
            if (target)
            {   // steer: accelerate toward the target, speed capped
                float th = target.Height + target.bodyHeight * 0.5f;
                Vector3 to = new Vector3(target.X - x, target.Depth - depth, th - h);
                Vector3 v = new Vector3(vx, vd, vh) + to.normalized * 40f * dt;
                v = Vector3.ClampMagnitude(v, 11f);
                vx = v.x; vd = v.y; vh = v.z;
                if (Mathf.Abs(to.x) < 0.4f && Mathf.Abs(to.y) < 0.35f && Mathf.Abs(to.z) < 0.6f)
                {
                    DamageSystem.Deal(new DamagePacket
                    {
                        attacker = owner, owner = owner, source = DamageSource.Skill, element = Element.None, min = 22, max = 30, procCoef = 0.5f,
                        reaction = new HitInfo { type = HitType.Light, dirX = Mathf.Sign(vx), knock = 3f, shake = 0.05f, point = target.Center },
                    }, target);
                    TotalHits++;
                    FxClip.Play("spell-flash", sr.transform.position, 5000, width: 1f, tint: sr.color, seconds: .25f, share: true);
                    Destroy(gameObject);
                    return;
                }
            }
            x += vx * dt; depth = Mathf.Clamp(depth + vd * dt, DepthBody.MinDepth, DepthBody.MaxDepth); h = Mathf.Max(0.1f, h + vh * dt);
            Place();
        }

        void Place()
        {
            sr.transform.position = Floor.Point(x, depth, h);
            sr.sortingOrder = Floor.Order(depth) + 6;
        }
    }
}
