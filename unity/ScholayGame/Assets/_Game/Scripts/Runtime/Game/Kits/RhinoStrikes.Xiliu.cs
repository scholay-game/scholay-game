using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 犀流 (0.2.0 M3; rhino.tajriba.combo.a, .b, .ult): three stances of Rhino's own combo strings, no longer split by
    // element (planning/四角色主流派局内成长.md). The skill enters the stance (ComboStance). Each tap of K plays one
    // round and spends a layer, hit or miss.
    //   一式「推山」, 6 layers: a straight punch, a knife hand, two closing punches (4 blows), a pace forward each round.
    //                Many light rounds that push along the floor.
    //   二式「掀天」, 3 layers: a hook, a rising uppercut that lifts, then a jump and a smash whose shock reaches a small
    //                ring around her. Few heavy rounds that work up and down.
    //   终式「万犀」, 3 layers, played in order: a charged wide arc that sweeps a crowd away, a rush in with 8 blows,
    //                then a punch into the floor that sends a herd of rhinos running along it.
    public sealed partial class RhinoStrikes
    {
        internal const string PushMountainClip = "rhino-schoolbag-xiliu-1", LiftSkyClip = "rhino-schoolbag-xiliu-2",
            TenThousandArcClip = "rhino-schoolbag-xiliu-ult-arc", TenThousandRushClip = "rhino-schoolbag-xiliu-ult-rush",
            TenThousandShockClip = "rhino-schoolbag-xiliu-ult-shock";
        internal const int PushMountainLayers = 6, LiftSkyLayers = 3, TenThousandLayers = 3;
        // game-assets/<clip>.json m3.hits
        static readonly int[] PushMountainHits = { 4, 9, 13, 14 }, LiftSkyHits = { 2, 7, 10 }, ArcHits = { 5 },
            RushHits = { 4, 5, 6, 7, 9, 10, 12, 13 }, ShockHits = { 3 };
        internal const float PushMountainStep = .55f, RushDash = 1.9f, LiftSkyJump = .75f;
        // 主创 12-21, at skill level 1 against one target: a 推山 round 12+12+12+14 = 50, a 掀天 round 26+32+42 = 100,
        // 万犀 the arc 100, the rush 7×22+46 = 200, the stampede 300 (RhinoStampede.Damage).
        const int ArcDamage = 100, RushDamage = 22, RushLastDamage = 46;
        int[] xiliuHits;
        int xiliuNext, segment, xiliuRound;
        string xiliuId;
        // 主创 12-21「每段的动作都要独立有区别」: the round is drawn with SegmentMotions' clip for it (the art's, else these
        // stand-ins in turn), stretched over the designed clip (`clip`), which keeps the round's clock, steps and blows.
        LayeredClip xiliuShown;
        static readonly string[] PushMountainMotions = { PushMountainClip, TenThousandRushClip, "rhino-strike-quick" };
        static readonly string[] LiftSkyMotions = { LiftSkyClip, "rhino-schoolbag-horn-flip", "rhino-strike-vault-kick" };
        float stepDone;
        /// The frame of each drawn motion where the round's blows land, then the last one of its final strike: the drawing keeps time with the
        /// blows (12-25; before, the heaviest blow of 推山 came with the arms already down).
        static readonly Dictionary<string, int[]> DrawnBlows = new()
        {
            // six rounds, six strings (scripts/rhino_fists.py, fists.drawn_blows in their json)
            ["rhino-xiliu-push-1"] = new[] { 5, 7, 13, 14, 15 },
            ["rhino-xiliu-push-2"] = new[] { 6, 9, 13, 14, 15 },
            ["rhino-xiliu-push-3"] = new[] { 4, 7, 11, 12, 13 },
            ["rhino-xiliu-push-4"] = new[] { 4, 7, 12, 13, 14 },
            ["rhino-xiliu-push-5"] = new[] { 4, 7, 13, 14, 15 },
            ["rhino-xiliu-push-6"] = new[] { 4, 7, 12, 13, 14 },
            // three rounds, three strings; 万犀's three segments
            ["rhino-xiliu-lift-1"] = new[] { 1, 6, 11, 12 },
            ["rhino-xiliu-lift-2"] = new[] { 2, 8, 11, 12 },
            ["rhino-xiliu-lift-3"] = new[] { 1, 5, 11, 12 },
            ["rhino-xiliu-wan-1"] = new[] { 6, 7 },
            ["rhino-xiliu-wan-2"] = new[] { 4, 5, 6, 7, 9, 10, 12, 13, 14 },
            ["rhino-xiliu-wan-3"] = new[] { 3, 4 },
        };

        int XiliuFrame(int frame, float within = 0f)
        {
            if (!xiliuShown || !DrawnBlows.TryGetValue(xiliuShown.id, out var drawn) || drawn.Length != xiliuHits.Length + 1)
                return SegmentMotions.MapFrame(clip, xiliuShown, frame, within);
            float at = frame + Mathf.Clamp01(within), t0 = 0f, s0 = 0f;
            for (int i = 0; i <= drawn.Length; i++)
            {   // from one blow to the next; the last strike stays for a frame of the round, then he straightens up
                float t1 = i < xiliuHits.Length ? xiliuHits[i] : i < drawn.Length ? xiliuHits[^1] + 1 : clip.FrameCount;
                float s1 = i < drawn.Length ? drawn[i] : xiliuShown.FrameCount;
                if (at < t1) return Mathf.Clamp((int)Mathf.Lerp(s0, s1, (at - t0) / (t1 - t0)), 0, xiliuShown.FrameCount - 1);
                t0 = t1; s0 = s1;
            }
            return xiliuShown.FrameCount - 1;
        }

        /// The 万犀 segment a round plays (0 the arc, 1 the rush, 2 the stampede), by how many layers are spent.
        static int TenThousandSegment(PlayerController p) =>
            p.TryGetComponent<ComboStance>(out var s) && s.SupplyActive ? Mathf.Clamp(s.SupplyCapacity - s.SupplyRemaining, 0, 2) : 0;

        static string XiliuClip(Move m, int seg) => m switch
        {
            Move.PushMountain => PushMountainClip,
            Move.LiftSky => LiftSkyClip,
            _ => seg == 0 ? TenThousandArcClip : seg == 1 ? TenThousandRushClip : TenThousandShockClip
        };

        /// For tests: the last round's segment of 万犀 and the blows that landed in it.
        internal int LastXiliuSegment { get; private set; } = -1;
        internal int XiliuLanded { get; private set; }

        // Each round of 推山 is drawn on from the last one's blow. After a pause there is no last blow to go on from: he steps in as the first
        // round does (`cold`). And when no round follows he comes back to his stand by the round's "-end" clip (12-25).
        // 掀天's second and third begin low, where the smash before left him: after a pause he goes in from a half crouch instead (HalfUp, frame 1).
        const string FirstPush = "rhino-xiliu-push-1", HalfUp = "rhino-xiliu-lift-2";
        const float CarriesOn = .12f;
        LayeredClip stepsIn, straightens;
        float endedAt = -9f, straightensAt;
        bool steppedDown;

        void StraightenUp(string from) { straightensAt = Time.time; straightens = player.assets.Clip(from + "-end"); }

        /// Straightening up after the last round, for as long as he does nothing else; after the player's own drawing (PlayerController).
        internal void AfterMotion()
        {
            if (!straightens) return;
            float since = Time.time - straightensAt;
            if (move != Move.None || !player || !player.IsAlive || player.State != PlayerState.Free || player.Moving || player.InCatchStance || player.IsChargingRanged ||
                player.CastingSkill != null || player.Body.height > .05f || since >= straightens.FrameStart(straightens.FrameCount)) { straightens = null; return; }
            player.ShowRhinoPose(straightens, straightens.FrameAt(since));
        }

        void StartXiliu()
        {
            duration = clip.FrameStart(clip.FrameCount);
            xiliuHits = move switch
            {
                Move.PushMountain => PushMountainHits,
                Move.LiftSky => LiftSkyHits,
                _ => segment == 0 ? ArcHits : segment == 1 ? RushHits : ShockHits
            };
            xiliuNext = 0;
            stepDone = 0f;
            XiliuLanded = 0;
            LastXiliuSegment = move == Move.TenThousand ? segment : -1;
            xiliuShown = SegmentMotions.Clip(player, xiliuId, xiliuRound, move switch
            {
                Move.PushMountain => PushMountainMotions,
                Move.LiftSky => LiftSkyMotions,
                _ => new[] { "rhino-xiliu-wan-" + (segment + 1) }
            });
            if (!xiliuShown) xiliuShown = clip;
            bool cold = Time.time - endedAt > CarriesOn && DrawnBlows.ContainsKey(xiliuShown.id);
            stepsIn = !cold ? null : move == Move.PushMountain && xiliuShown.id != FirstPush ? player.assets.Clip(FirstPush)
                : move == Move.LiftSky && xiliuRound % LiftSkyLayers > 0 ? player.assets.Clip(HalfUp) : null;
            straightens = null; steppedDown = false;
            if (move == Move.TenThousand && segment == 0) GameAudio.Action(GameAudio.Cue.SwingHeavy, player.X, .8f);
        }

        void TickXiliu()
        {
            ShowXiliu(clip.FrameAt(elapsed));
            if (move == Move.PushMountain)
            {
                StepIn(PushMountainStep, clip.FrameStart(2), clip.FrameStart(4));
                if (!steppedDown && elapsed >= clip.FrameStart(3))
                {
                    steppedDown = true;
                    FxBurst.Play("fist-step", player.Body.GroundPoint + Vector3.right * player.Facing * .2f, player.Body.SortingOrder + 2, player.Facing < 0f, share: true);
                }
            }
            else if (move == Move.TenThousand && segment == 1) StepIn(RushDash, clip.FrameStart(1), clip.FrameStart(4));
            else if (move == Move.LiftSky)
            {   // the jump between the uppercut and the smash
                float up = clip.FrameStart(7), down = clip.FrameStart(10);
                player.Body.height = elapsed > up && elapsed < down ? LiftSkyJump * Mathf.Sin(Mathf.PI * (elapsed - up) / (down - up)) : 0f;
            }
            while (xiliuNext < xiliuHits.Length && elapsed >= clip.FrameStart(xiliuHits[xiliuNext]))
            {
                player.ShowRhinoPose(xiliuShown, XiliuFrame(xiliuHits[xiliuNext]));
                XiliuBlow(xiliuNext++);
            }
            if (elapsed < duration) return;
            endedAt = Time.time;
            StraightenUp(xiliuShown.id);
            Finish(true);
        }

        /// The round's drawing at the designed clip's `frame` (and how far through it the clock is).
        void ShowXiliu(int frame)
        {
            float from = clip.FrameStart(frame), to = clip.FrameStart(frame + 1);
            if (stepsIn && xiliuNext == 0)
            {
                if (stepsIn.id == HalfUp) { player.ShowRhinoPose(stepsIn, 1); return; }
                // the first round's step, then this round's own drawing just before its first blow
                int steps = DrawnBlows[FirstPush][0], at = (int)(Mathf.Clamp01(elapsed / clip.FrameStart(xiliuHits[0])) * steps);
                if (at < steps - 1) player.ShowRhinoPose(stepsIn, at); else player.ShowRhinoPose(xiliuShown, DrawnBlows[xiliuShown.id][0] - 1);
                return;
            }
            player.ShowRhinoPose(xiliuShown, XiliuFrame(frame, to > from ? (elapsed - from) / (to - from) : 0f));
        }

        /// Paces forward `length` between `from` and `to`, stopping short of whoever is in the way.
        void StepIn(float length, float from, float to)
        {
            float want = length * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, elapsed)) - stepDone;
            if (want <= 0f) return;
            stepDone += want;
            float facing = player.Facing, allowed = want;
            foreach (var enemy in Enemy.AttackTargets)
            {
                if (!enemy || !enemy.Alive || enemy.LetsPast || enemy.Height > 1.8f || Mathf.Abs(enemy.Depth - player.Depth) > .48f) continue;
                float ahead = (enemy.X - player.X) * facing;
                if (ahead >= 0f) allowed = Mathf.Min(allowed, Mathf.Max(0f, ahead - enemy.halfWidth - .41f));
            }
            Shift(Vector2.right * facing, allowed);
        }

        void XiliuBlow(int i)
        {
            player.Body.Sync();
            player.View.Apply();
            float f = player.Facing;
            int order = player.Body.SortingOrder + 10;
            int tall = xiliuRound % LiftSkyLayers + 1;   // 掀天's round, each heavier than the last
            bool last = i == xiliuHits.Length - 1;
            int landed;
            switch (move)
            {
                case Move.PushMountain:
                    landed = Blow(.75f, .7f, .48f, last ? 14 : 12, HitType.Light, last ? 3.6f : .8f, last);
                    PushedAir(last ? Mathf.Clamp(xiliuRound, 0, PushMountainLayers - 1) : -1, order);
                    GameAudio.Action(landed > 0 ? GameAudio.Cue.RhinoJab : GameAudio.Cue.SwingHoof, player.X);
                    break;
                case Move.LiftSky when i < 2:
                    // the hook, then the uppercut that lifts
                    landed = Blow(.75f, .7f, .5f, i == 0 ? 26 : 32, i == 0 ? HitType.Light : HitType.Launch, i == 0 ? 1.2f : 2f,
                        i == 1, top: 2.4f);
                    if (i == 0) PushedAir(-1, order);
                    else FxBurst.Play("lift-up-" + tall, player.Body.GroundPoint + new Vector3(f * 1.15f, .7f), order, f < 0f, share: true);
                    GameAudio.Action(landed > 0 ? GameAudio.Cue.RhinoEmber : GameAudio.Cue.SwingHoof, player.X);
                    break;
                case Move.LiftSky:
                    // the smash: the shock reaches a small ring around her
                    landed = Blow(.35f, 1.35f, .62f, 42, HitType.Down, 4f, true, top: 2.4f);
                    FxBurst.Play("lift-down-" + tall, player.Body.GroundPoint + Vector3.right * f * .85f, order, f < 0f, share: true);
                    GameAudio.Action(GameAudio.Cue.GroundSlam, player.X);
                    GameFeel.Shake(.08f + .02f * tall, .12f);
                    break;
                case Move.TenThousand when segment == 0:
                    // the charged arc: wide, sweeps the crowd away
                    landed = Blow(1.25f, 1.6f, .85f, ArcDamage, HitType.Heavy, 7.5f, true);
                    FxBurst.Play("wan-arc", player.Body.GroundPoint + new Vector3(f * 1.05f, .7f), order, f < 0f, share: true);
                    GameFeel.Shake(.1f, .12f);
                    break;
                case Move.TenThousand when segment == 1:
                    landed = Blow(.75f, .75f, .5f, last ? RushLastDamage : RushDamage, last ? HitType.Launch : HitType.Light, last ? 4f : .6f, last);
                    if (last) FxBurst.Play("wan-burst", player.Body.GroundPoint + new Vector3(f * 1.3f, 1.05f), order, f < 0f, share: true);
                    else PushedAir(-1, order);
                    GameAudio.Action(landed > 0 ? GameAudio.Cue.RhinoRake : GameAudio.Cue.SwingHoof, player.X);
                    break;
                default:
                    // the punch into the floor: a stampede of phantom rhinos runs out along it
                    landed = 0;
                    RhinoStampede.Run(player, strikePower);
                    break;
            }
            XiliuLanded += landed;
        }

        // where each round's last blow is on the screen, from his feet: fist, elbow, shoulder, low fist, uppercut, palms
        static readonly Vector2[] PushedFrom = { new(1.05f, .7f), new(.8f, .72f), new(.7f, .7f), new(1f, .35f), new(.75f, 1.1f), new(1f, .7f) };

        /// The air a blow of 推山 pushes out, and the floor's dust and stones: a small one, or the round's own at its last blow, heavier every round.
        void PushedAir(int round, int order)
        {
            float f = player.Facing;
            var from = round < 0 ? new Vector2(1f, .7f + Random.Range(-.12f, .12f)) : PushedFrom[round];
            FxBurst.Play(round < 0 ? "fist-jab" : "fist-" + (round + 1), player.Body.GroundPoint + new Vector3(f * from.x, from.y), order, f < 0f, share: true, angle: round < 0 ? Random.Range(-8f, 8f) : 0f);
            if (round == PushMountainLayers - 1) GameFeel.Shake(.09f, .12f);
        }

        /// One blow of the 犀流 strings: everyone in an ellipse `ahead` of her (xRadius by laneRadius), up to `top` high.
        int Blow(float ahead, float xRadius, float laneRadius, int damage, HitType type, float knock, bool accent, float top = 1.8f)
        {
            int hits = 0;
            float f = player.Facing, cx = player.X + f * ahead;
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || enemy.Height > top) continue;
                float dx = Mathf.Max(0f, Mathf.Abs(enemy.X - cx) - enemy.halfWidth) / xRadius;
                float dy = (enemy.Depth - player.Depth) / laneRadius;
                if (dx * dx + dy * dy > 1f) continue;
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = player, owner = player, source = DamageSource.Skill, move = xiliuId, procCoef = .4f,
                    min = Mathf.RoundToInt(damage * strikePower), max = Mathf.RoundToInt((damage + 3) * strikePower),
                    reaction = new HitInfo { type = type, dirX = f, knock = knock, point = enemy.Center, meleeStyle = MeleeStyle.Fist,
                        meleeFinisher = accent, shake = accent ? .12f : .05f }
                }, enemy);
                hits++;
            }
            return hits;
        }
    }

    /// 万犀's last segment: a shock runs along the floor from Rhino's fist and a few phantom rhinos stampede with it.
    /// Everyone the front passes on the floor is hit once and knocked down. Shared visuals; the hits run on the host.
    internal sealed class RhinoStampede : MonoBehaviour
    {
        internal const float Reach = 6.5f, Speed = 10f, LaneRadius = .7f;
        internal const int Damage = 300;   // 12-21: 万犀 = arc 100, rush 200, stampede 300
        PlayerController owner;
        float startX, lane, facing, travelled, power;
        SpriteRenderer[] rhinos;
        int strides;
        readonly System.Collections.Generic.HashSet<Enemy> trampled = new();

        internal static void Run(PlayerController owner, float power)
        {
            var go = new GameObject("万犀 · 犀牛幻影");
            go.transform.SetParent(owner.Level.transform, false);
            var s = go.AddComponent<RhinoStampede>();
            s.owner = owner; s.power = power;
            s.facing = owner.Facing; s.lane = owner.Depth; s.startX = owner.X + .6f * owner.Facing;
            s.rhinos = new SpriteRenderer[Herd.Length];
            for (int i = 0; i < Herd.Length; i++)
            {
                s.shadows[i] = WorldUtil.Rect(go.transform, "影子", Vector3.zero, new Vector2(Herd[i].width * .8f, .3f), Color.clear, 0, SpriteFactory.Kind.Blob);
                var r = s.rhinos[i] = new GameObject("犀牛").AddComponent<SpriteRenderer>();
                r.transform.SetParent(go.transform, false);
                r.sprite = Running(0f);
                r.flipX = s.facing < 0f;
                r.transform.localScale = Vector3.one * (Herd[i].width / Mathf.Max(.01f, r.sprite.bounds.size.x));
            }
            s.Place();
            LanVisual.Track(s);
            FxBurst.Play("wan-floor", Floor.Point(s.startX + s.facing * .3f, s.lane), Floor.Order(s.lane) + 12, s.facing < 0f, share: true);
            GameAudio.Action(GameAudio.Cue.GroundSlam, owner.X, .8f);
            GameAudio.Action(GameAudio.Cue.Herd, owner.X, delay: .08f);
            GameFeel.Shake(.14f, .16f);
        }

        // each at its own place in the herd, its own size and its own point of the stride: a lane off the middle, so far behind the front, so wide
        static readonly (float lane, float lag, float width, float stride)[] Herd = { (.08f, 0f, 2.5f, 0f), (.42f, .95f, 1.95f, .4f), (-.36f, .6f, 2.2f, .7f), (.24f, 2.3f, 2.1f, .15f), (-.18f, 1.8f, 1.8f, .55f) };
        const float StrideLength = 3.4f;
        readonly SpriteRenderer[] shadows = new SpriteRenderer[Herd.Length];

        /// A picture of the gallop (scripts/rhino_fists.py herd), at that point of the stride.
        internal static Sprite Running(float stride)
        {
            var art = GameSprites.Get("fx-rhino-herd-" + (1 + (int)(Mathf.Repeat(stride, 1f) * 7.99f)));
            return art ? art : SpriteFactory.Get(SpriteFactory.Kind.Blob);
        }

        void Place()
        {
            for (int i = 0; i < rhinos.Length; i++)
            {
                var (off, lag, width, stride) = Herd[i];
                float ran = travelled - lag, d = lane + off, x = startX + facing * (ran - .4f), at = ran / StrideLength + stride;
                // each out of the dust the fist raised, clear of him, and gone at the far end
                float seen = Mathf.InverseLerp(.45f, 1.1f, ran) * (1f - Mathf.InverseLerp(Reach - 1.1f, Reach, ran));
                rhinos[i].sprite = Running(at);
                float lift = .05f * Mathf.Abs(Mathf.Sin(at * 2f * Mathf.PI));
                rhinos[i].transform.position = Floor.Point(x, d, rhinos[i].bounds.extents.y + lift);
                rhinos[i].sortingOrder = Floor.Order(d) + 8;
                rhinos[i].color = new Color(.93f, .88f, .86f, seen);
                shadows[i].transform.position = Floor.Point(x, d, .02f);
                shadows[i].sortingOrder = Floor.Order(d) + 1;
                shadows[i].color = new Color(.1f, .08f, .1f, .42f * seen);
            }
        }

        void Update()
        {
            if (!owner || !owner.IsAlive) { Destroy(gameObject); return; }
            float from = travelled;
            travelled += Speed * Time.deltaTime;   // the front stops hitting at Reach; the last of the herd still runs that far
            if (Mathf.Repeat(travelled, .8f) < Mathf.Repeat(from, .8f))
            {
                var one = Herd[strides++ % Herd.Length];   // under one of them, then another
                FxBurst.Play("wan-herd", Floor.Point(startX + facing * (travelled - one.lag - .5f), lane + one.lane), Floor.Order(lane + one.lane) + 9, facing < 0f, share: true);
            }
            float front = Mathf.Min(Reach, travelled);
            if (from < Reach) foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || trampled.Contains(enemy) || enemy.Height > 1.4f) continue;
                float ahead = (enemy.X - startX) * facing;
                if (ahead + enemy.halfWidth < from - .2f || ahead - enemy.halfWidth > front) continue;
                if (Mathf.Abs(enemy.Depth - lane) > LaneRadius) continue;
                trampled.Add(enemy);
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = owner, owner = owner, source = DamageSource.Skill, move = "rhino.tajriba.combo.ult", procCoef = .5f,
                    min = Mathf.RoundToInt(Damage * power), max = Mathf.RoundToInt((Damage + 6) * power),
                    reaction = new HitInfo { type = HitType.Down, dirX = facing, knock = 6f, point = enemy.Center,
                        meleeStyle = MeleeStyle.Horn, meleeFinisher = true, shake = .1f }
                }, enemy);
            }
            Place();
            if (travelled >= Reach + 2.3f) Destroy(gameObject);
        }
    }
}
