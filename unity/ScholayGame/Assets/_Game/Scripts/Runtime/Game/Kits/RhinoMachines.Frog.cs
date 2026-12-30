using UnityEngine;

namespace ScholayGame
{
    /// 蛙腿发动机, 牛犀犀's middle summon A (rhino.fumbo.summon.a): a frog's legs in diving fins under an eel tank. 主创 12-23「蛙腿的行走
    /// 可以诡异一点， 奔跑 和弹跳都可以有， 左右踱步也有。 没目标的时候可以随便， 较远距离就可以索敌，索敌成功可以长蓄力 跳向目标自爆。」
    /// Nothing to fight: it roams about 牛犀犀 (paces, dashes, hops, twitches a leg). An enemy within FrogSight: it squats, its five lamps come
    /// on one by one, and one leap takes it to where that enemy stood; it blows up as it lands. After 15 seconds without one it
    /// does the same on the spot. It does not take the wheel of his cars.
    internal sealed partial class RhinoMachines
    {
        const string FrogArt = "rhino-frog-engine";
        /// DrawExplosion's and LanWorld.VehicleBlast's number for its blast, after the four cars'.
        internal const int FrogBlastKind = 4;
        const float FrogBlastRadius = 2.2f, FrogBlastDepth = 1.1f;
        /// One blast is all it deals: what the wooden ox dealt a second over its 15 + 5 seconds, over this one's shorter round
        /// (`do skilldamage k=rhino:r1`).
        const int FrogBlastDamage = 156;
        const float FrogSight = 9f, FrogFar = 30f, FrogCharge = 1.2f, FrogHome = 3f, FrogLost = 4f;
        const float FrogCreep = 1.05f, FrogRun = 4.6f;   // units a second; the creep is what the drawn steps cover

        /// What it is doing and the picture for it. Where it stands is the Machine's.
        sealed class FrogEngine
        {
            internal enum Act { Drop, Stand, Pace, Dash, Hop, Twitch, Follow, Charge, Leap }
            readonly LayeredClip idle, appear, walk, run, hop, twitch, charge, leap;
            readonly SpriteRenderer body, shadow;
            internal Act Now { get; private set; } = Act.Drop;
            internal Enemy Prey;
            /// The act's own length, and where a walk goes; Back: it goes there without turning round.
            internal float Length;
            internal Vector2 Goal;
            internal bool Back;
            /// Pace: the way back is still to come.
            internal bool Return;
            /// Hops still to come.
            internal int Hops;
            Act before;
            float since = Time.time, step, rise, stepped;
            bool running;
            Vector2 from, to;

            internal FrogEngine(GameAssets assets, Transform root, SpriteRenderer body)
            {
                this.body = body;
                idle = SummonDrop.Clip(assets, FrogArt, "idle");
                appear = SummonDrop.Clip(assets, FrogArt, "appear");
                walk = SummonDrop.Clip(assets, FrogArt, "move");
                run = SummonDrop.Clip(assets, FrogArt, "run");
                hop = SummonDrop.Clip(assets, FrogArt, "hop");
                twitch = SummonDrop.Clip(assets, FrogArt, "twitch");
                charge = SummonDrop.Clip(assets, FrogArt, "attack");
                leap = SummonDrop.Clip(assets, FrogArt, "leap");
                shadow = SummonDrop.Shadow(root);
                body.sprite = appear.body[0];
            }

            internal float T => Time.time - since;
            internal float DropSeconds => SummonDrop.ArriveSeconds(appear);
            internal bool Roaming => Now is Act.Stand or Act.Pace or Act.Dash or Act.Twitch or Act.Follow || Now == Act.Hop && T >= Length;
            float Push => leap.FrameStart(leap.impactFrame);

            internal void Begin(Act next, float length = 0f)
            {
                if (Now is Act.Pace or Act.Dash or Act.Hop or Act.Twitch) before = Now;
                Now = next; since = Time.time; Length = length;
            }

            /// The four things it does for no reason, in a new order each round and never the same one twice running.
            internal Act Another()
            {
                if (left == 0) left = whims.Length;
                int i = Random.Range(0, left);
                if (whims[i] == before) i = (i + 1) % left;
                left--;
                (whims[i], whims[left]) = (whims[left], whims[i]);
                return whims[left];
            }
            readonly Act[] whims = { Act.Pace, Act.Dash, Act.Hop, Act.Twitch };
            int left;

            internal void Jump(Vector2 start, Vector2 end)
            {
                from = start; to = end;
                float way = Vector2.Distance(start, end);
                rise = 1.2f + way * .2f;
                Begin(Act.Leap, Push + .35f + way * .04f);
            }

            const int HopAir = 6;   // frames of the hop off the floor

            /// 0 until the fins leave the floor, 1 from the landing.
            float Flight => Mathf.Clamp01((T - Push) / Mathf.Max(.01f, Length - Push));
            internal Vector2 InLeap => Vector2.Lerp(from, to, Flight);

            /// The feet move as far as it goes: `way` units since the last frame, negative backwards.
            internal void Step(Machine m, float way, bool fast)
            {
                if (fast != running) { running = fast; step = 0f; }
                var gait = fast ? run : walk;
                float cycle = gait.FrameStart(gait.FrameCount), was = step;
                step = Mathf.Repeat(step + way / (fast ? FrogRun : FrogCreep), cycle);
                stepped = Time.time;
                // a fin comes down flat twice in a cycle
                foreach (int down in fast ? RunSlaps : Slaps)
                {
                    float at = gait.FrameStart(down);
                    if (Mathf.Repeat(at - was, cycle) < Mathf.Repeat(step - was, cycle) && way > 0f) GameAudio.Action(GameAudio.Cue.FinSlap, m.Position.x);
                }
            }
            static readonly int[] Slaps = { 6, 14 }, RunSlaps = { 3, 7 };

            internal void Draw(Machine m)
            {
                float height = 0f;
                switch (Now)
                {
                    case Act.Drop: body.sprite = SummonDrop.Arriving(appear, T, out height); break;
                    case Act.Charge: body.sprite = charge.body[Mathf.Min(charge.FrameCount - 1, (int)(T / FrogCharge * charge.FrameCount))]; break;
                    case Act.Leap:
                        float f = Flight;
                        int air = leap.impactFrame;
                        body.sprite = leap.body[T < Push ? leap.FrameAt(T) : Mathf.Min(leap.FrameCount - 1, air + (int)(f * (leap.FrameCount - air)))];
                        height = 4f * f * (1f - f) * rise;
                        break;
                    case Act.Hop:   // push off, up with the fins trailing, down
                        float off = hop.FrameStart(hop.impactFrame), up = Mathf.Clamp01((T - off) / (Length - 2f * off));
                        body.sprite = hop.body[up <= 0f ? hop.FrameAt(T) :
                            up < 1f ? hop.impactFrame + (int)(up * HopAir) : Mathf.Min(hop.FrameCount - 1, hop.impactFrame + HopAir + (int)((T - Length + off) / .045f))];
                        height = 4f * up * (1f - up) * .75f;
                        break;
                    case Act.Twitch:   // one leg jerks up, kicks out and falls back
                        body.sprite = T < twitch.FrameStart(twitch.FrameCount) ? twitch.body[twitch.FrameAt(T)] : idle.body[0];
                        break;
                    default:
                        body.sprite = Time.time - stepped < .05f ? (running ? run : walk).body[(running ? run : walk).FrameAt(step)] : idle.body[0];
                        break;
                }
                float scale = DepthBody.Scale(m.Position.y);
                body.transform.localScale = new Vector3(scale * m.Face, scale, 1f);
                body.transform.position = Floor.Point(m.Position.x, m.Position.y, height);
                body.sortingOrder = Floor.Order(m.Position.y) + 6;
                SummonDrop.Shade(shadow, m.Position.x, m.Position.y, 1.5f, height, body);
            }
        }

        void TickFrog(Machine m, float dt)
        {
            var frog = m.Frog;
            bool over = m.expiresAt - Time.time <= FrogCharge;
            switch (frog.Now)
            {
                case FrogEngine.Act.Drop:
                    if (frog.T >= frog.DropSeconds) frog.Begin(FrogEngine.Act.Stand, .2f);
                    break;
                case FrogEngine.Act.Leap:
                    m.Position = frog.InLeap;
                    if (frog.T >= frog.Length) { BlowFrog(m); return; }
                    break;
                case FrogEngine.Act.Charge:
                    if (!frog.Prey || !frog.Prey.Alive) frog.Prey = Closest(m.Position, FrogSight);   // the charge goes on for the next one
                    if (frog.Prey) Toward(m, frog.Prey.X);
                    else if (!over) { frog.Begin(FrogEngine.Act.Stand, .3f); break; }
                    if (frog.T < FrogCharge) break;
                    if (!frog.Prey) { BlowFrog(m); return; }
                    frog.Jump(m.Position, Offset(At(frog.Prey), 0f, 0f));
                    GameAudio.Action(GameAudio.Cue.FrogLeap, m.Position.x);
                    break;
                default:
                    if (frog.Roaming)
                    {
                        var prey = Closest(m.Position, FrogSight);
                        if (prey || over)
                        {
                            frog.Prey = prey;
                            frog.Begin(FrogEngine.Act.Charge);
                            GameAudio.Action(GameAudio.Cue.FrogCharge, m.Position.x);
                            break;
                        }
                        prey = Closest(m.Position, FrogFar);
                        if (prey) { frog.Begin(FrogEngine.Act.Follow); FrogWalk(m, At(prey), FrogRun, dt); break; }
                    }
                    Roam(m, dt);
                    break;
            }
            frog.Draw(m);
        }

        static void Toward(Machine m, float x) { if (Mathf.Abs(x - m.Position.x) > .04f) m.Face = Mathf.Sign(x - m.Position.x); }

        /// Nothing to fight: whatever comes into its head, close to him.
        void Roam(Machine m, float dt)
        {
            var frog = m.Frog;
            float away = Vector2.Distance(m.Position, OwnerPosition);
            if (frog.Now == FrogEngine.Act.Follow || away > FrogLost && frog.Roaming)
            {
                if (frog.Now != FrogEngine.Act.Follow) frog.Begin(FrogEngine.Act.Follow);
                if (away > 1.8f) FrogWalk(m, SummonLegs.Beside(OwnerPosition, Offset(OwnerPosition, m.Position.x < owner.X ? -1.3f : 1.3f, 0f)), FrogRun, dt);
                if (away <= 1.8f || frog.T > 4f) frog.Begin(FrogEngine.Act.Stand, .25f);
                return;
            }
            bool arrived = frog.Now is FrogEngine.Act.Pace or FrogEngine.Act.Dash &&
                !FrogWalk(m, frog.Goal, frog.Now == FrogEngine.Act.Dash ? FrogRun : FrogCreep, dt, frog.Back);
            if (frog.T < frog.Length && !arrived) return;
            switch (frog.Now)
            {
                case FrogEngine.Act.Hop when frog.Hops-- > 0: frog.Begin(FrogEngine.Act.Hop, .55f); return;
                case FrogEngine.Act.Stand when frog.Return:   // back the way it came: turned round, or now and then backwards
                    frog.Return = false;
                    frog.Back = Random.value < .35f;
                    FrogPace(m, -m.Face);
                    return;
                case FrogEngine.Act.Stand: break;
                default: frog.Begin(FrogEngine.Act.Stand, frog.Return ? .3f : Random.Range(.15f, .5f)); return;
            }
            frog.Back = false;
            // back to him from the end of its tether, either way when it is beside him
            float side = away > FrogHome * .7f ? Mathf.Sign(owner.X - m.Position.x) : Random.value < .5f ? -1f : 1f;
            switch (frog.Another())
            {
                case FrogEngine.Act.Pace: frog.Return = true; FrogPace(m, side); break;
                case FrogEngine.Act.Dash:
                    frog.Goal = Offset(m.Position, side * Random.Range(2f, 3f), Random.Range(-.3f, .3f));
                    frog.Begin(FrogEngine.Act.Dash, .8f);
                    break;
                case FrogEngine.Act.Hop: frog.Hops = Random.Range(0, 2); frog.Begin(FrogEngine.Act.Hop, .55f); break;
                default: frog.Begin(FrogEngine.Act.Twitch, .75f); break;
            }
        }

        /// Two to four creeping steps to one side.
        void FrogPace(Machine m, float side)
        {
            float seconds = Random.Range(2, 5) * .56f;
            m.Frog.Goal = Offset(m.Position, side * seconds * FrogCreep, 0f);
            m.Frog.Begin(FrogEngine.Act.Pace, seconds);
        }

        /// One frame on its way to `goal`, round whatever a painted place puts between; false once it is there.
        bool FrogWalk(Machine m, Vector2 goal, float speed, float dt, bool back = false)
        {
            Vector2 was = m.Position;
            float face = m.Face;
            m.WalkTo(goal, speed, dt, owner);
            if (back) m.Face = face;
            float way = Vector2.Distance(was, m.Position);
            if (way < .0001f) return false;
            m.Frog.Step(m, back ? -way : way, speed > 2f);
            return (goal - m.Position).sqrMagnitude > .0025f;
        }

        void BlowFrog(Machine m)
        {
            partner = null;
            m.Dispose();
            PartnerExplosions++;
            DrawExplosion(m.Position, FrogBlastRadius, Chem, FrogBlastKind, m.Face);
            LanWorld.VehicleBlast(m.Position, FrogBlastRadius, Chem, FrogBlastKind, m.Face);
            Strike(m.Position, FrogBlastRadius, FrogBlastDepth, Scaled(FrogBlastDamage, m.Power), HitType.Down, Element.Life, true, true);
        }

        /// The tank bursting (summon-rhino-frog-engine-blast), once, where it stood. Each LAN peer plays its own from the blast
        /// event, like RoadsterBlast; the damage is the host's.
        sealed class FrogBlast : MonoBehaviour
        {
            LayeredClip clip;
            SpriteRenderer sr;
            float birth;
            readonly Fin[] fins = new Fin[2];

            /// One of its diving fins, thrown out to one side, turning over as it flies; it slaps down flat and slides.
            sealed class Fin
            {
                LayeredClip clip;
                SpriteRenderer art;
                Vector2 from;
                float side, spin;
                bool down;
                const float Rise = 5.2f, Fall = 15f, Fly = .78f, Rest = 1.5f, Gone = 1.9f;

                internal static Fin Throw(Transform parent, LayeredClip clip, Vector2 at, float side, float spin)
                {
                    if (!clip || clip.FrameCount == 0) return null;
                    var go = new GameObject("fin");
                    go.transform.SetParent(parent, false);
                    var fin = new Fin { clip = clip, art = go.AddComponent<SpriteRenderer>(), from = at, side = side, spin = spin };
                    fin.art.enabled = false;
                    return fin;
                }

                /// `t` seconds since it flew off; false once it is gone.
                internal bool Tick(float t, float speed)
                {
                    if (t < 0f) return true;
                    if (t >= Gone) { art.enabled = false; return false; }
                    float air = Mathf.Min(t, Fly), slide = 1f - Mathf.Clamp01((t - Fly) / .35f);
                    float x = from.x + side * (speed * air + (t > Fly ? .45f * (1f - slide * slide) : 0f));
                    float height = Mathf.Max(.12f, .5f + Rise * air - Fall * .5f * air * air);
                    if (!down && t >= Fly) { down = true; GameAudio.Action(GameAudio.Cue.FinSlap, x, .9f); }
                    int last = clip.FrameCount - 1;
                    art.enabled = true;
                    art.sprite = clip.body[t < Fly ? (int)(t / .09f) % last : last];
                    art.color = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01((t - Rest) / (Gone - Rest)));
                    art.sortingOrder = Floor.Order(from.y) + (t < Fly ? 15 : -1);
                    art.transform.position = Floor.Point(x, from.y, height * DepthBody.Scale(from.y));
                    art.transform.rotation = Quaternion.Euler(0f, 0f, -side * spin * 360f * (1f - air / Fly));
                    return true;
                }
            }

            internal static bool Play(Vector2 point, float facing)
            {
                var level = FindFirstObjectByType<LevelDirector>();
                var clip = SummonDrop.Clip(level ? level.assets : null, FrogArt, "blast");
                if (!clip || clip.FrameCount == 0) return false;
                var go = new GameObject("蛙腿发动机爆炸");
                var blast = go.AddComponent<FrogBlast>();
                blast.clip = clip;
                blast.birth = Time.time;
                blast.sr = go.AddComponent<SpriteRenderer>();
                blast.sr.sprite = clip.body[0];
                blast.sr.sortingOrder = Floor.Order(point.y) + 13;
                float scale = DepthBody.Scale(point.y);
                go.transform.position = Floor.Point(point.x, point.y);
                go.transform.localScale = new Vector3(facing < 0f ? -scale : scale, scale, 1f);
                float ahead = facing < 0f ? -1f : 1f;   // the far fin flies ahead, the near one back
                blast.fins[0] = Fin.Throw(go.transform, SummonDrop.Clip(level.assets, FrogArt, "fin-near"), point, -ahead, 1.6f);
                blast.fins[1] = Fin.Throw(go.transform, SummonDrop.Clip(level.assets, FrogArt, "fin-far"), point, ahead, 2.1f);
                SkillFx.Flash(Floor.Point(point.x, point.y, .7f), RoadsterLight, FrogBlastRadius + 2f, 2f, .5f, peakAt: .12f);
                // dust along the floor as far as the blast reaches
                FxClip.Play("land-dust", Floor.Point(point.x, point.y), Floor.Order(point.y) - 1, width: FrogBlastRadius * 2f, first: 1);
                return true;
            }

            void LateUpdate()
            {
                float t = Time.time - birth, off = t - clip.FrameStart(3);   // the fire ball throws them out
                bool flying = false;
                for (int i = 0; i < fins.Length; i++) flying |= fins[i] != null && fins[i].Tick(off, i == 0 ? 2.7f : 3.3f);
                bool burning = t < clip.FrameStart(clip.FrameCount);
                sr.enabled = burning;
                if (burning) sr.sprite = clip.body[clip.FrameAt(t)];
                else if (!flying) Destroy(gameObject);
            }
        }
    }
}
