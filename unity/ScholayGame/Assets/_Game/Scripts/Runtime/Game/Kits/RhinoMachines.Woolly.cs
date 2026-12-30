using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 撞角披毛犀, 牛犀犀's ultimate summon (rhino.fumbo.summon.ult): a blindfolded woolly rhino with a steel ram for a horn.
    /// 主创 12-23: it does one thing, a charge with its head down. It walks onto its prey's row, lowers the ram and paws the
    /// ground, runs straight down that row and knocks down whatever is on it, each body once, runs a few steps on, skids to a
    /// halt and turns round. Walls stop it. It leaves when its time is up, after the charge it is in; it does not take the wheel of his cars.
    internal sealed partial class RhinoMachines
    {
        const string WoollyArt = "rhino-woolly";
        const float WoollyWalk = 4.9f, WoollyRun = 11f, WoollyRow = .3f;
        const float WoollySight = 30f;
        const float WoollyEvery = 2.5f;                       // seconds from one pawing to the next
        const float WoollyNear = 2.2f, WoollyFar = 6f;        // how far from its prey it likes to start
        const float WoollyPast = 2.4f, WoollyLongest = 13f;   // how far it runs past where its prey stood, and at most
        const float WoollySkid = .9f;
        const float WoollyBack = .9f, WoollyFront = 2.15f, WoollyWide = .62f;   // what the run hits, from the middle of its feet
        /// Six charges in its 15 seconds deal one enemy what the 化学三角龙 before it did: 1684 at level 1 (`do skilldamage k=rhino:r13`).
        const int WoollyDamage = 77;

        sealed class Woolly
        {
            internal enum Act { Drop, Free, Paw, Run, Skid }
            readonly LayeredClip idle, appear, walk, paw, run, skid;
            readonly SpriteRenderer body, shadow;
            internal readonly HashSet<Enemy> Struck = new();
            internal Act Now { get; private set; } = Act.Drop;
            internal float From, Length;   // the run: where it began, how long it is
            internal float NextAt, HomeAt = -1f;
            /// Whom the next charge is for, from which side, and since when: kept until it has run, or it would turn between two.
            internal Enemy Prey;
            internal float Side, ChosenAt;
            float since = Time.time, step, stepped = -1f;
            int foot = -1;

            internal Woolly(GameAssets assets, Transform root, SpriteRenderer body)
            {
                this.body = body;
                idle = SummonDrop.Clip(assets, WoollyArt, "idle");
                appear = SummonDrop.Clip(assets, WoollyArt, "appear");
                walk = SummonDrop.Clip(assets, WoollyArt, "move");
                paw = SummonDrop.Clip(assets, WoollyArt, "attack");
                run = SummonDrop.Clip(assets, WoollyArt, "charge");
                skid = SummonDrop.Clip(assets, WoollyArt, "stop");
                shadow = SummonDrop.Shadow(root);
                body.sprite = appear.body[0];
            }

            internal float T => Time.time - since;
            internal float DropSeconds => SummonDrop.ArriveSeconds(appear);
            internal float PawSeconds => paw.FrameStart(paw.FrameCount);
            internal float SkidSeconds => skid.FrameStart(skid.FrameCount);
            internal bool Landed;
            internal void Begin(Act next) { Now = next; since = Time.time; foot = -1; }
            internal void Walked(float dt) { step = Mathf.Repeat(step + dt, walk.FrameStart(walk.FrameCount)); stepped = Time.time; }

            internal void Draw(Machine m)
            {
                float height = 0f;
                body.sprite = Now switch
                {
                    Act.Drop => SummonDrop.Arriving(appear, T, out height),
                    Act.Paw => paw.body[paw.FrameAt(Mathf.Min(T, PawSeconds - .001f))],
                    Act.Run => run.body[run.FrameAt(Mathf.Repeat(T, run.FrameStart(run.FrameCount)))],
                    Act.Skid => skid.body[skid.FrameAt(Mathf.Min(T, SkidSeconds - .001f))],
                    _ => Time.time - stepped < .05f ? walk.body[walk.FrameAt(step)] : idle.body[idle.FrameAt(Mathf.Repeat(T, idle.FrameStart(idle.FrameCount)))],
                };
                if (Now == Act.Drop && !Landed && T >= SummonDrop.FallSeconds)
                {
                    Landed = true;
                    SummonDrop.Dust(m.Position.x, m.Position.y, 5f);
                    GameFeel.Shake(.12f, .22f);
                    GameAudio.Action(GameAudio.Cue.GroundSlam, m.Position.x, .85f);
                }
                if (Now == Act.Run)
                {   // two falls of the feet in a stride, dust with each
                    int beat = (int)(T / run.FrameStart(run.FrameCount) * 2f);
                    if (beat != foot)
                    {
                        foot = beat;
                        SummonDrop.Dust(m.Position.x - m.Face * 1.1f, m.Position.y, 1.7f);
                        GameAudio.Action(beat % 2 == 0 ? GameAudio.Cue.RunHeavyLeft : GameAudio.Cue.RunHeavyRight, m.Position.x, .8f);
                    }
                }
                float scale = DepthBody.Scale(m.Position.y);
                body.transform.localScale = new Vector3(scale * m.Face, scale, 1f);
                body.transform.position = Floor.Point(m.Position.x, m.Position.y, height);
                body.sortingOrder = Floor.Order(m.Position.y) + 6;
                SummonDrop.Shade(shadow, m.Position.x, m.Position.y, 3.3f, height, body);
            }
        }

        void TickWoolly(Machine m, float dt)
        {
            var w = m.Woolly;
            switch (w.Now)
            {
                case Woolly.Act.Drop:
                    if (w.T >= w.DropSeconds) w.Begin(Woolly.Act.Free);
                    break;
                case Woolly.Act.Paw:
                    if (w.T < w.PawSeconds) break;
                    w.From = m.Position.x;
                    w.Struck.Clear();
                    w.Begin(Woolly.Act.Run);
                    GameAudio.Action(GameAudio.Cue.ChargeRelease, m.Position.x, .8f);
                    break;
                case Woolly.Act.Run:
                    bool open = Slide(m, WoollyRun * dt);
                    Ram(m);
                    if (open && Mathf.Abs(m.Position.x - w.From) < w.Length) break;
                    if (!open) GameFeel.Shake(.08f, .15f);
                    w.Begin(Woolly.Act.Skid);
                    SummonDrop.Dust(m.Position.x + m.Face * .9f, m.Position.y, 2.6f);
                    break;
                case Woolly.Act.Skid:
                    float left = 1f - Mathf.Clamp01(w.T / w.SkidSeconds);
                    Slide(m, 2f * WoollySkid / w.SkidSeconds * left * dt);
                    if (w.T >= w.SkidSeconds) w.Begin(Woolly.Act.Free);
                    break;
                default:
                    if (Time.time >= m.expiresAt) { DismissPartner(); return; }
                    Stalk(m, dt);
                    break;
            }
            w.Draw(m);
        }

        /// Between charges: onto the prey's row, a run-up away from it, then down goes the ram; beside him when there is none.
        void Stalk(Machine m, float dt)
        {
            var w = m.Woolly;
            if (!w.Prey || !w.Prey.Alive)
            {   // the nearest it has a run-up to; else the nearest
                w.Prey = Quarry(m.Position);
                if (w.Prey) { w.Side = w.Prey.X >= m.Position.x ? 1f : -1f; w.ChosenAt = Time.time; }
            }
            var prey = w.Prey;
            if (!prey)
            {   // it stands clear of him: it is longer than he is wide
                var beside = SummonLegs.Beside(OwnerPosition, Offset(OwnerPosition, -owner.Facing * 2.95f, .12f));
                if ((Vector2.Distance(m.Position, OwnerPosition) > 3.8f || Time.time - w.HomeAt < .2f) && Vector2.Distance(m.Position, beside) > .25f)
                {
                    w.HomeAt = Time.time;
                    StepTo(m, beside, 5.6f, dt);
                }
                return;
            }
            float away = (prey.X - m.Position.x) * w.Side;
            if (away < -.5f) { w.Side = -w.Side; away = -away; }   // it has gone by
            bool late = Time.time - Mathf.Max(w.NextAt, w.ChosenAt) > .9f;   // no room to back off, or a prey that keeps moving
            if (Time.time >= w.NextAt && Mathf.Abs(prey.Depth - m.Position.y) <= WoollyRow && away <= WoollyFar && (away >= WoollyNear || late))
            {
                m.Face = w.Side;
                w.Length = Mathf.Min(WoollyLongest, away + WoollyPast);
                w.NextAt = Time.time + WoollyEvery;
                w.Prey = null;
                w.Begin(Woolly.Act.Paw);
                GameAudio.Action(GameAudio.Cue.WindupCharge, m.Position.x, .8f);
                return;
            }
            var stand = Offset(new Vector2(prey.X - w.Side * Mathf.Clamp(away, WoollyNear + .1f, WoollyFar - .4f), prey.Depth), 0f, 0f);
            if (Vector2.Distance(m.Position, stand) > .08f) StepTo(m, stand, WoollyWalk, dt);
            m.Face = w.Side;
        }

        static Enemy Quarry(Vector2 at)
        {
            Enemy best = null;
            float least = float.MaxValue;
            foreach (var e in Enemy.AttackTargets)
            {
                if (!e || !e.Alive || e.Cage) continue;
                float dx = Mathf.Abs(e.X - at.x), d = dx + 1.4f * Mathf.Abs(e.Depth - at.y) + (dx < WoollyNear ? WoollyNear : 0f);
                if (dx > WoollySight || d >= least) continue;
                least = d; best = e;
            }
            return best;
        }

        void StepTo(Machine m, Vector2 to, float speed, float dt)
        {
            var was = m.Position;
            m.WalkTo(to, speed, dt, owner);
            if ((m.Position - was).sqrMagnitude > .000001f) m.Woolly.Walked(dt);
        }

        /// Straight ahead on its row; false at a wall or the edge of the walkable ground.
        bool Slide(Machine m, float way)
        {
            float x = m.Position.x + m.Face * way;
            float held = Mathf.Clamp(x, owner.minX, owner.maxX);
            if (RoomSpace.Walk != null && !RoomSpace.Walk.Free(held, m.Position.y)) return false;
            m.Position.x = held;
            return Mathf.Abs(held - x) < .0001f;
        }

        /// Whoever stands on the row as it comes by goes down, once a charge.
        void Ram(Machine m)
        {
            var struck = m.Woolly.Struck;
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e || !e.Alive || struck.Contains(e) || Mathf.Abs(e.Depth - m.Position.y) > WoollyWide) continue;
                float ahead = (e.X - m.Position.x) * m.Face;
                if (ahead < -WoollyBack || ahead > WoollyFront) continue;
                struck.Add(e);
                CombatEvents.Attack(owner, owner, DamageSource.Summon, .45f);
                int damage = Scaled(WoollyDamage, m.Power);
                var result = DamageSystem.Deal(new DamagePacket {
                    attacker = owner, owner = owner, source = DamageSource.Summon, min = damage, max = damage + 6, procCoef = .45f, move = m.Id,
                    reaction = new HitInfo { type = HitType.Down, dirX = m.Face, knock = 6.5f, point = e.Center, shake = .15f }
                }, e);
                if (result.damage <= 0) continue;
                MachineHits++;
                GameAudio.Action(GameAudio.Cue.WoollyRam, e.X);
            }
        }

        /// The active summon goes: the ones that have a way out play it.
        void DismissPartner()
        {
            if (partner == null) return;
            if (partner.Woolly != null)
                SummonLeaving.Play(transform.parent, owner.assets, WoollyArt, partner.Position.x, partner.Position.y, partner.Face < 0f, partner.Body.sortingOrder, 3.3f);
            if (partner.Critter != null)
                SummonLeaving.Play(transform.parent, owner.assets, partner.Critter.Art, partner.Position.x, partner.Position.y, partner.Face < 0f, partner.Body.sortingOrder, partner.Critter.ShadeWidth);
            partner.Dispose();
            partner = null;
        }
    }
}
