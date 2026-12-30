using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 乌斯塔 I（打铁花速射, Ua）的中级和终极, as the lead set them on 12-21: cast, get N shots, mash J. While they last J is
    /// the move (a FireSupply of the group Group: each tap one shot, 连点辅助 makes holding J tap); they end when the shots
    /// or 15 s run out, and only then the cooldown starts (5 s / 10 s, SkillRules via RhinoKit.BaseCooldown). Every shot is
    /// the normal attack's iron sparks (RhinoBatSpark.Volley: they fly, land, shatter and leave embers, synced to co-op
    /// guests like a bat swing, hits on the host), each carrying the current bullet attribute (NextBullet), damage times the
    /// move's level power taken at the cast. No homing, no picking a spot.
    /// - 火流星 (a, Meteor): 12 turns of a burning iron-spark chain swung one-handed; each J one full turn, sparks flung
    ///   off its upright circle land in a wide flat ellipse round him (RhinoBatSpark.PlanChain). He walks and jumps.
    ///   5 sparks a turn at 4-6 (about 25), 12 turns about 300.
    /// - 火树银花 (b, Fountain): 20 bat swings, each a narrow jet of sparks straight ahead, about 7 long. He walks slowly
    ///   (FountainWalk) and turns. 5 sparks at 2-4 (about 15), 20 about 300.
    /// - 铁花加特林 (ult, Gatling): 40 shots, each 3 sparks that come down near, in the middle and far (12-25,
    ///   RhinoBatSpark.PlanBands); every one that lands, or hits an enemy (总台 12-22: at its feet), leaves an ember for EmberSeconds. As each of the 40th shot's sparks comes down every
    ///   ember then glowing bursts (Finish), so it rolls outward: 120 once to each enemy beside one. 3 at 3-5 (about 12) × 40 + 120, about 600.
    /// The component stays on the hero (PlayerController.rhinoRapid): it draws his pose after each shot (AfterMotion,
    /// called by the controller after it moved him), slows his walk and runs the gatling's finish.
    /// 美术的特效接口: SkillMoments.Release at the cast (Cast); each shot's 每段回调 is FireSupply's (Segment, Last on the 40th).
    internal sealed partial class RhinoRapidBuff : MonoBehaviour, ISkillSupply
    {
        internal const string Group = "rhino.ustadi.rapid";
        internal const string MeteorId = "rhino.ustadi.rapid.a", FountainId = "rhino.ustadi.rapid.b", GatlingId = "rhino.ustadi.rapid.ult";
        internal const float WindowSeconds = 15f;
        internal const float EmberSeconds = .5f;
        const float ProcPerSpark = .1f;
        const float FountainWalk = .4f, GatlingWalk = .12f;
        // the 铁花加特林's finish: on each enemy within reach of a glowing ember, once
        const int FinishMin = 108, FinishMax = 132;
        const float FinishRadius = .9f, FinishDepth = .45f, FinishWait = 3f;

        enum Move { None, Meteor, Fountain, Gatling }

        struct Load { public int shots, sparks, min, max; public float cadence, hold; public BatSwing swing; }

        static Load LoadOf(Move m) => m switch
        {
            Move.Meteor => new Load { shots = 12, cadence = .2f, hold = .26f, swing = BatSwing.Chain, sparks = 5, min = 4, max = 6 },
            Move.Fountain => new Load { shots = 20, cadence = .13f, hold = .2f, swing = BatSwing.Jet, sparks = 5, min = 2, max = 4 },
            _ => new Load { shots = 40, cadence = .09f, hold = .3f, swing = BatSwing.Gatling, sparks = 3, min = 3, max = 5 },
        };

        /// For tests: shots the moves have fired, and finishes burst (with how many embers the last one had).
        internal static int ShotsFired, Finishes, LastFinishEmbers;
        internal static int Shots(string id) => LoadOf(MoveOf(id)).shots;

        PlayerController p;
        Skill skill;
        Move move;
        Load load;
        float power = 1f, lastShot = float.NegativeInfinity, walk = 1f;
        int shot;
        float hold = .3f;   // the last shot's pose, seconds
        LayeredClip sweep, walkHit, air, flurry, gatling, smash, rise, iai, backhop, walkCharge;
        // 主创 12-21「每段的动作都要独立有区别」: the pose shot n shows (SegmentMotions: the art's clip for the move's segment,
        // else these stand-ins in turn), picked when it fires
        LayeredClip shotClip;
        // the finish: the last shot's sparks still flying, until when it waits for them, and what it carries
        int finaleLeft;
        bool finaleDown;   // one of them has come down since the last look
        readonly HashSet<Enemy> finaleStruck = new();
        float finaleBy = -1f, finalePower = 1f;
        BulletMod finaleBullet;

        static readonly List<(PlayerController owner, float x, float depth, float until)> Embers = new();

        static Move MoveOf(string id) => id switch { MeteorId => Move.Meteor, FountainId => Move.Fountain, GatlingId => Move.Gatling, _ => Move.None };

        /// One of the three moves is loaded and J spends it.
        internal static bool Spending(PlayerController player) => player && player.rhinoRapid && player.rhinoRapid.skill != null;

        /// Kept for the controller's older callers (and PlayerController.Supply's type): the moves are FireSupply's now,
        /// so this never holds a supply of its own and all of these say no.
        internal static bool Active(PlayerController player) => false;
        public bool SupplyActive => false;
        public int SupplyRemaining => 0;
        public int SupplyCapacity => 0;
        public bool SupplyExpiring => false;
        public string SupplyLabel => "";
        internal bool IsUsing(Skill action) => false;
        internal bool CanReplaceWith(Skill action) => false;
        internal bool FireEdge(bool pressed) => false;
        internal bool HoldAltitude => false;
        internal void TickWindow() { }

        internal static bool Cast(PlayerController player, int stage, Skill action)
        {
            if (!player || !player.IsAlive || player.Kit is not RhinoKit kit || !player.gameObject.activeInHierarchy ||
                action == null || kit.Storm || RhinoStrikes.Busy(player)) return false;
            var m = MoveOf(action.id);
            if (m == Move.None || (int)m != stage) return false;
            if (!player.rhinoRapid) player.rhinoRapid = player.gameObject.AddComponent<RhinoRapidBuff>();
            var buff = player.rhinoRapid;
            var l = LoadOf(m);
            l.shots = player.GearRapid(l.shots);
            // another of the three still loaded ends first (its cooldown starts, Ended stops its pose), then this one
            if (!FireSupply.Begin(player, action, Group, l.shots, "发", WindowSeconds, l.cadence, n => buff.Shot(n),
                    () => buff.Ended(action))) return false;
            buff.Arm(player, action, m, l);
            SkillMoments.Release(player, action.id);   // 出手时刻: the shots are loaded and J is the move
            return true;
        }

        /// Ends the move now (its cooldown starts).
        internal static void Withdraw(PlayerController player)
        {
            if (Spending(player)) FireSupply.Withdraw(player);
        }

        void Arm(PlayerController player, Skill action, Move m, Load l)
        {
            p = player; skill = action; move = m; load = l; shot = 0;
            power = RunSkillTuning.Power(player, action.id);
            lastShot = float.NegativeInfinity;
            sweep = player.assets.Clip("rhino-schoolbag-bat-sweep");
            walkHit = player.assets.Clip("rhino-schoolbag-bat-walk-hit") ?? sweep;
            air = player.assets.Clip("rhino-schoolbag-bat-air") ?? sweep;
            flurry = player.assets.Clip("rhino-schoolbag-bat-flurry") ?? sweep;
            gatling = player.assets.Clip("rhino-strike-gatling");
            if (gatling && !gatling.HasBakedWeapon) gatling = null;
            smash = player.assets.Clip("rhino-schoolbag-bat-smash");
            rise = player.assets.Clip("rhino-schoolbag-bat-rise");
            iai = player.assets.Clip("rhino-schoolbag-bat-iai");
            backhop = player.assets.Clip("rhino-schoolbag-bat-backhop-hit");
            walkCharge = player.assets.Clip("rhino-schoolbag-bat-walk-charge");
            shotClip = null;
            TakeOut();
            Walk(m == Move.Fountain ? FountainWalk : 1f);
        }

        void Ended(Skill action)
        {
            if (skill != action) return;
            PutAway();
            skill = null; move = Move.None;
            Walk(1f);
        }

        void Walk(float factor)
        {
            if (!p || Mathf.Approximately(factor, walk)) return;
            p.Stats.RemoveSource(this);
            if (factor < 1f) p.Stats.Add(StatMod.Mul(Stat.MoveSpeed, factor), this);
            walk = factor;
        }

        SoundLoop gun, chain;
        void Shot(int n)
        {
            if (!p || skill == null) return;
            shot = n;
            lastShot = Time.time;
            hold = load.hold / p.ActionPace;   // the pose runs with the beat
            var bullet = p.NextBullet();
            shotClip = ShotClip(n);
            Vector3 from;
            float height;
            if (move == Move.Meteor)
            {   // the chain's hub, beside him at chest height (in the air or the cockpit too)
                height = p.Body.height + p.Body.seatLift + RhinoBatSpark.ChainHeight;
                from = Floor.Point(p.X + p.Facing * RhinoBatSpark.ChainHub, p.Depth, height);
                p.RapidShot();
            }
            else if (move == Move.Fountain) from = p.RapidBat(shotClip, Release(shotClip), out height);
            else from = p.RapidBat(shotClip, GatlingLoop ? n % gatling.FrameCount : Release(shotClip), out height);
            RhinoBatSpark.Volley(p, from, height, load.swing, 1f, bullet, DamageSource.Skill, load.sparks, load.min, load.max, power, ProcPerSpark);
            ShotsFired++;
            if (move == Move.Gatling && n == load.shots - 1)
            {   // the 40th: as each of its sparks comes down, every ember then glowing bursts (one glows for half a second, and the
                // far spark is down a second after the near one)
                if (finaleBy > 0f) Finish(true);   // one cast right on the last
                finaleLeft = 0; finaleDown = false; finaleStruck.Clear(); LastFinishEmbers = 0;
                foreach (var spark in RhinoBatSpark.Thrown) { spark.Gone = () => { finaleLeft--; finaleDown = true; }; finaleLeft++; }
                finaleBy = Time.time + FinishWait;
                finalePower = power;
                finaleBullet = bullet;
            }
        }

        /// Shot n's pose. 火流星 (stand-in until the chain-spinning action is drawn): a different bat swing each turn, by
        /// whether he stands, walks or is in the air. 火树银花: four different swings in turn. 铁花加特林: the gun clip's frames
        /// run on one a shot (a shot never repeats the last one's pose); without it, three swings in turn.
        LayeredClip ShotClip(int n) => move switch
        {
            Move.Meteor => SegmentMotions.Clip(p, MeteorId, n, p.State == PlayerState.Air ? new[] { air, backhop }
                : p.Moving ? new[] { walkHit, walkCharge } : new[] { sweep, smash, rise, iai }),
            Move.Fountain => SegmentMotions.Clip(p, FountainId, n, new[] { flurry, sweep }),   // a burst: two motions, 10 shots each
            _ => SegmentMotions.Clip(p, GatlingId, n, gatling ? new[] { gatling } : new[] { flurry, smash, sweep })
        };

        /// 铁花加特林 drawn with its own gun clip (no art for its shots yet): frame n of the loop, not the swing.
        bool GatlingLoop => move == Move.Gatling && gatling && shotClip == gatling;

        static int Release(LayeredClip clip) =>
            !clip || clip.FrameCount == 0 ? 0 : Mathf.Clamp(clip.projectileReleaseFrame >= 0 ? clip.projectileReleaseFrame : clip.FrameCount / 2, 0, clip.FrameCount - 1);

        void Update()
        {
            if (finaleBy > 0f && (finaleDown || Time.time >= finaleBy)) { finaleDown = false; Finish(finaleLeft <= 0 || Time.time >= finaleBy); }
            if (!p) return;
            // the 铁花加特林 plants him while it fires; between bursts he walks
            bool firing = Time.time - lastShot <= Mathf.Max(hold, .2f);
            if (move == Move.Gatling) Walk(Time.time - lastShot <= hold ? GatlingWalk : 1f);
            if (move == Move.Gatling && firing) gun.Tick(GameAudio.Cue.GatlingLoop, p.X);
            else if (gun.End(GameAudio.Cue.GatlingLoop, p.X, .12f)) GameAudio.Action(GameAudio.Cue.GatlingStop, p.X);
            if (move == Move.Meteor && (firing || p.RapidFireHeld)) chain.Tick(GameAudio.Cue.ChainLoop, p.X);
            else chain.End(GameAudio.Cue.ChainLoop, p.X, .25f);
        }

        /// After the controller moved him: the swing or the gun of the last shot, for a moment after it.
        internal void AfterMotion()
        {
            if (!p) return;
            if (skill == null) { Stowing(); return; }
            if (!p.IsAlive || p.State is not (PlayerState.Free or PlayerState.Air)) return;
            float since = Time.time - lastShot;
            if (since < 0f || since > hold) { Carrying(); return; }
            if (SegmentMotions.Moving(p, shotClip, out int step) is LayeredClip loop) { p.ShowRhinoPose(loop, step); return; }
            float t = Mathf.Clamp01(since / hold);
            switch (move)
            {
                case Move.Meteor when shot < load.shots - 1 && p.RapidFireHeld:
                    WhirlOn(since);
                    break;
                case Move.Meteor:
                case Move.Fountain:
                    if (shotClip) p.ShowRhinoPose(shotClip, Swing(shotClip, t));   // the shot's swing, played fast
                    break;
                case Move.Gatling:
                    if (GatlingLoop) p.ShowRhinoPose(gatling, shot % gatling.FrameCount);
                    else if (shotClip) p.ShowRhinoPose(shotClip, Swing(shotClip, t));
                    break;
            }
        }

        /// 火流星 with J held: the shot let go, then round again for the next one: its own swing from the start, so that it reaches its throw
        /// just as that shot leaves.
        void WhirlOn(float since)
        {
            const float Thrown = .35f;   // of a beat
            float beat = hold * load.cadence / load.hold;
            var next = ShotClip(shot + 1);
            int throws = Release(shotClip), wind = Release(next) - 1;
            if (!next || wind < 1 || since < beat * Thrown)
            {
                if (shotClip) p.ShowRhinoPose(shotClip, Mathf.Min(shotClip.FrameCount - 2, throws + (since < beat * Thrown * .5f ? 0 : 1)));
                return;
            }
            p.ShowRhinoPose(next, Mathf.Min(wind, 1 + (int)((since / beat - Thrown) / (1f - Thrown) * wind)));
        }

        /// From the frame where the bat meets the ball to the end of the swing as t runs 0 to 1.
        static int Swing(LayeredClip clip, float t)
        {
            int from = Release(clip);
            return Mathf.Min(clip.FrameCount - 1, from + Mathf.FloorToInt(t * (clip.FrameCount - from)));
        }

        /// A 铁花加特林 spark came down or hit an enemy at (x, depth): an ember glows there for EmberSeconds (its look is the landing's).
        internal static void Ember(PlayerController owner, float x, float depth)
        {
            float now = Time.time;
            Embers.RemoveAll(e => !e.owner || e.until < now - 1f);
            Embers.Add((owner, x, depth, now + EmberSeconds));
        }

        /// A spark of the 40th shot is down (last: all of them): every ember of his now glowing bursts, and each enemy beside one
        /// takes the finish, once in all.
        void Finish(bool last)
        {
            if (last) { finaleBy = -1f; finaleLeft = 0; Finishes++; }
            if (!p) { Embers.Clear(); return; }
            float now = Time.time;
            int burst = 0;
            for (int i = Embers.Count - 1; i >= 0; i--)
            {
                var e = Embers[i];
                if (e.owner && e.owner != p) continue;
                Embers.RemoveAt(i);
                if (!e.owner || e.until < now) continue;
                burst++;
                FxClip.Play("lava-burst", Floor.Point(e.x, e.depth), Floor.Order(e.depth) + 4, width: 1.3f, share: true);
                foreach (var enemy in Enemy.AttackTargets.ToArray())
                {
                    if (!enemy || !enemy.Alive || enemy.Height > 1.2f || finaleStruck.Contains(enemy)) continue;
                    if (Mathf.Abs(enemy.X - e.x) > FinishRadius + enemy.halfWidth || Mathf.Abs(enemy.Depth - e.depth) > FinishDepth) continue;
                    finaleStruck.Add(enemy);
                    float dir = Mathf.Abs(enemy.X - e.x) > .05f ? Mathf.Sign(enemy.X - e.x) : p.Facing;
                    DamageSystem.Deal(new DamagePacket
                    {
                        attacker = p, owner = p, source = DamageSource.Skill, element = finaleBullet.element,
                        min = Mathf.RoundToInt(FinishMin * finalePower), max = Mathf.RoundToInt(FinishMax * finalePower), procCoef = .5f, move = GatlingId,
                        status = finaleBullet.status, statusStacks = finaleBullet.stacks,
                        reaction = new HitInfo { type = HitType.Heavy, dirX = dir, knock = 2.2f, shake = .08f, point = enemy.Center },
                    }, enemy);
                }
            }
            bool first = LastFinishEmbers == 0;
            LastFinishEmbers += burst;
            if (burst == 0) return;
            if (first) CombatEvents.Attack(p, p, DamageSource.Skill);
            GameAudio.At(GameAudio.Cue.IronCrack, p.X, .7f, louder: 1.4f);
            GameFeel.Shake(.12f, .2f);
        }

        void OnDisable()
        {
            if (p) { p.Stats.RemoveSource(this); gun.End(GameAudio.Cue.GatlingLoop, p.X); chain.End(GameAudio.Cue.ChainLoop, p.X); }
            walk = 1f;
        }
    }

    public partial class PlayerController
    {
        internal RhinoRapidBuff rhinoRapid;
        internal bool RapidFireHeld => FireButtonHeld;

        /// A Ua shot from the bat (or the gun's muzzle): shows `pose` at `frame` and gives where the sparks leave and how
        /// high above the floor (the bat clips have no muzzle mount: in front of the chest, up in the air or the cockpit).
        internal Vector3 RapidBat(LayeredClip pose, int frame, out float height)
        {
            if (pose) { ShowRhinoPose(pose, frame); ShowNow(0f); }
            var ground = body.GroundPoint;
            var bat = view.MuzzleWorld() ?? ground + new Vector3(facing * .7f, 1f + body.height + body.seatLift, 0f);
            height = Mathf.Max(.2f, bat.y - ground.y);
            RapidShot();
            return bat;
        }

        /// A Ua shot counts as one attack (the meter and on-attack effects see it).
        internal void RapidShot()
        {
            ShotsFired++;
            LastRangedPower = 1f;
            CombatEvents.Attack(this, this, DamageSource.Skill);
        }
    }
}
