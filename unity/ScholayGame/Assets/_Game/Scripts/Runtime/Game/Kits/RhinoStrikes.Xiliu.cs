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
    //                then a punch into the floor that sends a stampede of phantom rhinos running along it.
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
        int[] xiliuHits;
        int xiliuNext, segment;
        float stepDone;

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
            if (move == Move.TenThousand && segment == 0) GameAudio.Action(GameAudio.Cue.SwingHeavy, player.X, .8f);
        }

        void TickXiliu()
        {
            player.ShowRhinoPose(clip, clip.FrameAt(elapsed));
            if (move == Move.PushMountain) StepIn(PushMountainStep, clip.FrameStart(2), clip.FrameStart(4));
            else if (move == Move.TenThousand && segment == 1) StepIn(RushDash, clip.FrameStart(1), clip.FrameStart(4));
            else if (move == Move.LiftSky)
            {   // the jump between the uppercut and the smash
                float up = clip.FrameStart(7), down = clip.FrameStart(10);
                player.Body.height = elapsed > up && elapsed < down ? LiftSkyJump * Mathf.Sin(Mathf.PI * (elapsed - up) / (down - up)) : 0f;
            }
            while (xiliuNext < xiliuHits.Length && elapsed >= clip.FrameStart(xiliuHits[xiliuNext]))
            {
                player.ShowRhinoPose(clip, xiliuHits[xiliuNext]);
                XiliuBlow(xiliuNext++);
            }
            if (elapsed >= duration) Finish(true);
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
                if (!enemy || !enemy.Alive || enemy.Height > 1.8f || Mathf.Abs(enemy.Depth - player.Depth) > .48f) continue;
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
            var fist = player.Body.GroundPoint + new Vector3(f * 1.05f, player.Body.height + .95f);
            bool last = i == xiliuHits.Length - 1;
            int landed;
            switch (move)
            {
                case Move.PushMountain:
                    landed = Blow(.75f, .7f, .48f, last ? 14 : 12, HitType.Light, last ? 3.6f : .8f, last);
                    FxClip.Play("punch-flash", fist, order, width: .75f, share: true);
                    if (last) FxClip.Play("blast-wind", fist, order, width: 1.5f, flip: f < 0f, share: true);
                    GameAudio.Action(landed > 0 ? GameAudio.Cue.RhinoJab : GameAudio.Cue.SwingHoof, player.X);
                    break;
                case Move.LiftSky when i < 2:
                    // the hook, then the uppercut that lifts
                    landed = Blow(.75f, .7f, .5f, i == 0 ? 24 : 30, i == 0 ? HitType.Light : HitType.Launch, i == 0 ? 1.2f : 2f,
                        i == 1, top: 2.4f);
                    FxClip.Play("punch-flash", fist + (i == 1 ? Vector3.up * .3f : Vector3.zero), order, width: .9f, share: true);
                    GameAudio.Action(landed > 0 ? GameAudio.Cue.RhinoEmber : GameAudio.Cue.SwingHoof, player.X);
                    break;
                case Move.LiftSky:
                    // the smash: the shock reaches a small ring around her
                    landed = Blow(.35f, 1.35f, .62f, 42, HitType.Down, 4f, true, top: 2.4f);
                    FxClip.Play("ground-slam", player.Body.GroundPoint + Vector3.right * f * .55f, order - 2, width: 2.4f,
                        squash: DepthBody.DepthToScreen, share: true);
                    GameAudio.Action(GameAudio.Cue.GroundSlam, player.X);
                    GameFeel.Shake(.1f, .12f);
                    break;
                case Move.TenThousand when segment == 0:
                    // the charged arc: wide, sweeps the crowd away
                    landed = Blow(1.25f, 1.6f, .85f, 70, HitType.Heavy, 7.5f, true);
                    FxClip.Play("slash-crescent", player.Body.GroundPoint + new Vector3(f * 1.3f, .9f), order, width: 2.8f,
                        angle: -20f * f, flip: f < 0f, share: true);
                    GameFeel.Shake(.1f, .12f);
                    break;
                case Move.TenThousand when segment == 1:
                    landed = Blow(.75f, .75f, .5f, last ? 40 : 18, last ? HitType.Launch : HitType.Light, last ? 4f : .6f, last);
                    FxClip.Play(last ? "hit-crit" : "punch-flash", fist, order, width: last ? 1.4f : .75f, share: true);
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
                    attacker = player, owner = player, source = DamageSource.Skill, procCoef = .4f,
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
        internal const int Damage = 110;
        PlayerController owner;
        float startX, lane, facing, travelled, power;
        SpriteRenderer[] rhinos;
        readonly System.Collections.Generic.HashSet<Enemy> trampled = new();

        internal static void Run(PlayerController owner, float power)
        {
            var go = new GameObject("万犀 · 犀牛幻影");
            go.transform.SetParent(owner.Level.transform, false);
            var s = go.AddComponent<RhinoStampede>();
            s.owner = owner; s.power = power;
            s.facing = owner.Facing; s.lane = owner.Depth; s.startX = owner.X + .6f * owner.Facing;
            var art = GameSprites.Get("fx-rhino-headbutt-phantom");
            float[] lanes = { -.35f, 0f, .35f };
            s.rhinos = new SpriteRenderer[lanes.Length];
            for (int i = 0; i < lanes.Length; i++)
            {
                var r = new GameObject("幻影").AddComponent<SpriteRenderer>();
                r.transform.SetParent(go.transform, false);
                r.sprite = art ? art : SpriteFactory.Get(SpriteFactory.Kind.Blob);
                r.color = new Color32(224, 197, 255, 170);
                r.flipX = s.facing < 0f;
                float width = i == 1 ? 2.1f : 1.6f;
                r.transform.localScale = Vector3.one * (width / Mathf.Max(.01f, r.sprite.bounds.size.x));
                s.rhinos[i] = r;
            }
            s.Place();
            LanVisual.Track(s);
            FxClip.Play("rock-impact", Floor.Point(s.startX, s.lane), Floor.Order(s.lane) + 3, width: 2.2f, squash: .8f, share: true);
            GameAudio.Action(GameAudio.Cue.GroundSlam, owner.X, .8f);
            GameFeel.Shake(.14f, .16f);
        }

        void Place()
        {
            float[] lanes = { -.35f, 0f, .35f };
            for (int i = 0; i < rhinos.Length; i++)
            {
                float lag = i == 1 ? 0f : .45f;   // the middle one leads
                float x = startX + facing * Mathf.Max(0f, travelled - lag);
                float bob = .12f * Mathf.Abs(Mathf.Sin((travelled + i) * 5f));
                float d = lane + lanes[i];
                rhinos[i].transform.position = Floor.Point(x, d, .55f + bob);
                rhinos[i].sortingOrder = Floor.Order(d) + 8;
                rhinos[i].color = new Color(.88f, .77f, 1f, .7f * (1f - Mathf.InverseLerp(Reach * .75f, Reach, travelled)));
            }
        }

        void Update()
        {
            if (!owner || !owner.IsAlive) { Destroy(gameObject); return; }
            float from = travelled;
            travelled = Mathf.Min(Reach, travelled + Speed * Time.deltaTime);
            if (Mathf.Repeat(travelled, .9f) < Mathf.Repeat(from, .9f))
                FxClip.Play("dash-dust", Floor.Point(startX + facing * travelled, lane), Floor.Order(lane) + 2, width: 1.1f,
                    flip: facing > 0f, share: true);
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || trampled.Contains(enemy) || enemy.Height > 1.4f) continue;
                float ahead = (enemy.X - startX) * facing;
                if (ahead + enemy.halfWidth < from - .2f || ahead - enemy.halfWidth > travelled) continue;
                if (Mathf.Abs(enemy.Depth - lane) > LaneRadius) continue;
                trampled.Add(enemy);
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = owner, owner = owner, source = DamageSource.Skill, procCoef = .5f,
                    min = Mathf.RoundToInt(Damage * power), max = Mathf.RoundToInt((Damage + 6) * power),
                    reaction = new HitInfo { type = HitType.Down, dirX = facing, knock = 6f, point = enemy.Center,
                        meleeStyle = MeleeStyle.Horn, meleeFinisher = true, shake = .1f }
                }, enemy);
            }
            Place();
            if (travelled >= Reach) Destroy(gameObject);
        }
    }
}
