using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class BuckFumboCompanion : MonoBehaviour, ICombatant, ISummonEntrance
    {
        static readonly CharacterDef browning = new CharacterDef {
            id = "buck-monkey-browning", weaponName = "勃朗宁", bulletSpeed = 26f, range = 10f,
            dmgMin = 15, dmgMax = 19, shotSprite = SpriteFactory.Kind.ShotTracer, knock = 1.8f };
        BuckSkillCombat combat;
        PlayerController owner;
        CharacterDef gun = browning;   // the Browning at this pet's power
        float power = 1f;
        /// When an active summon leaves (BuckSkillCombat.TickFumbo); never for the recorder's loader, a follower's fuse times it.
        internal float LeaveAt { get; private set; } = float.PositiveInfinity;
        LayeredClip poses;
        internal Enemy Engaged;   // the enemy this brawler is closing on, read by SlotOf to fan the troop out
        internal bool Follows => role != "pet-recorder";
        internal bool Brawler => Follows && role != "pet-harmonica";
        // PixelLab bodies: 拆件猴 (the passive's gunner), 装弹手, 越狱猩猩, 大圣 and his young ones (summons-v2); null keeps the Codex sheet. Picked by what the pet is doing: a strike plays attack, walking plays move, else idle.
        // One with an appear clip drops in from above and starts to act once it stands (SummonDrop).
        LayeredClip drawnIdle, drawnMove, drawnAttack, drawnAppear, drawnLoad, drawnToss, drawnRun;   // 装弹手: his head down over the next gun, throwing one up
        string drawnName;
        SpriteRenderer shade;
        float ShadeWidth => role switch { "pet-sage" => 1.6f, "pet-recorder" => 1.25f, "pet-retinue" => .9f, "pet-orangutan" => 1.5f, _ => .95f };
        /// How far off its foe a brawler stands: the staff is long, and so are the cell door and the young ones' bars.
        float Reach => role is "pet-sage" or "pet-orangutan" ? 1.3f : role == "pet-retinue" && drawnIdle ? 1.55f : 1.12f;
        float strikeWait;   // from the start of a blow to where it lands; 0: at once
        float bornAt;
        bool landed;
        bool Arriving => drawnAppear && Time.time - bornAt < SummonDrop.ArriveSeconds(drawnAppear);
        public bool HasEntrance => drawnAppear;
        bool strolling;
        static string DrawnName(string role) => role switch {
            "pet-harmonica" => "buck-stripper-monkey", "pet-orangutan" => "buck-jailbreaker", "pet-recorder" => "buck-loader",
            "pet-sage" => "buck-sage", "pet-retinue" => "buck-kid-baboon", _ => null };
        Enemy strikeTarget;
        SpriteRenderer art;
        string role;
        int index;
        readonly SummonLegs legs = new();   // the whole troop walks, the sage too
        float x, depth, facing, nextAttack, attackedAt = float.NegativeInfinity;
        internal string Instrument { get; private set; }
        public Team Team => Team.Player;
        public string Name => role;
        public bool Alive => owner && owner.IsAlive;
        public float X => x;
        public float Depth => depth;
        public Vector3 Center => Floor.Point(x, depth, .5f);
        public StatBlock Stats => owner.Stats;
        public StatusHost Status => null;
        public bool ApplyDamage(int damage, HitInfo reaction, ICombatant attacker) => false;
        public void Heal(int amount) { }

        internal void Bind(BuckSkillCombat source, PlayerController player, string instrument, string clip, int order,
            float startX, float startDepth)
        {
            combat = source;
            owner = player;
            Instrument = instrument;
            role = clip;
            poses = BuckSkillCombat.FumboClip(clip);
            art = gameObject.AddComponent<SpriteRenderer>();
            if (DrawnName(clip) is string drawn && owner.assets && owner.assets.Clip("summon-" + drawn + "-idle") is LayeredClip drawnClip)
            {
                drawnIdle = drawnClip;
                drawnMove = owner.assets.Clip("summon-" + drawn + "-move");
                drawnAttack = owner.assets.Clip("summon-" + drawn + "-attack");
                drawnAppear = SummonDrop.Clip(owner.assets, drawn, "appear");
                drawnLoad = SummonDrop.Clip(owner.assets, drawn, "load");
                drawnToss = SummonDrop.Clip(owner.assets, drawn, "toss");
                drawnRun = SummonDrop.Clip(owner.assets, drawn, "run");
                stride = SummonStride.For(drawn);
                if (clip == "pet-recorder") BindRun(drawn);
                drawnName = drawn;
                bornAt = Time.time;
                if (drawnAppear) shade = SummonDrop.Shadow(transform);
                if (ActorLighting.SharedMaterial) art.sharedMaterial = ActorLighting.SharedMaterial;
            }
            index = order;
            x = startX;
            depth = startDepth;
            facing = owner.Facing;
            nextAttack = Time.time + .14f + index * .12f + SummonDrop.ArriveSeconds(drawnAppear);
            if (role == "pet-orangutan" && drawnAttack) strikeWait = drawnAttack.FrameStart(drawnAttack.impactFrame);
            if (instrument == "golden-hair")
            {
                strikeWait = drawnAttack ? drawnAttack.FrameStart(drawnAttack.impactFrame) : BuckFumboMotion.PetWindup;
            }
            if (Guards) BindGuard();
            Place(0);
            LanVisual.Track(art);
        }

        /// 主创 12-21: when it leaves, and its blows × the skill's level taken at the cast.
        internal void Summoned(float leaveAt, float skillPower)
        {
            LeaveAt = leaveAt;
            power = skillPower;
            gun = power == 1f ? browning : new CharacterDef {
                id = browning.id, weaponName = browning.weaponName, bulletSpeed = browning.bulletSpeed, range = browning.range,
                dmgMin = Mathf.RoundToInt(browning.dmgMin * power), dmgMax = Mathf.RoundToInt(browning.dmgMax * power),
                shotSprite = browning.shotSprite, knock = browning.knock };
        }

        Enemy Target()
        {
            Enemy best = null;
            float distance = float.PositiveInfinity;
            foreach (var e in Enemy.AttackTargets)
            {
                if (!e || !e.Alive || e.Cage || e.gameObject.scene != owner.gameObject.scene ||
                    Mathf.Abs(e.X - owner.X) > 14f || Mathf.Abs(e.Depth - owner.Depth) > 3.3f) continue;
                float d = Mathf.Abs(e.X - x) + 2f * Mathf.Abs(e.Depth - depth);
                if (role == "pet-retinue") d += 2.5f * combat.OnFoe(this, e);   // they share out the foes standing close together
                if (d < distance) { best = e; distance = d; }
            }
            return best;
        }

        /// Its time is up, or its instrument calls again: the owner drops it now, its body jumps out of the picture by itself.
        internal void Leave()
        {
            if (drawnName != null) SummonLeaving.Play(transform.parent, owner.assets, drawnName, x, depth, facing < 0f, art.sortingOrder, ShadeWidth);
        }

        internal void Step(float dt)
        {
            if (Arriving) { Place(0); return; }
            if (Guards) { StepGuard(dt); TickSlap(); Place(0); return; }   // 越狱猩猩 (BuckFumboCompanion.Guard.cs)
            bool loader = role == "pet-recorder";
            bool gunner = role == "pet-harmonica";
            var enemy = loader ? null : Target();
            int slot = combat.SlotOf(this, enemy, out int rank);
            Engaged = gunner ? null : enemy;
            var spot = SummonSlots.Follow(owner.X, owner.Depth, owner.Facing, rank);
            float desiredX = spot.x;
            float desiredDepth = spot.y;
            if (Instrument == "golden-hair" && drawnIdle && !enemy)
            {   // 大圣 at Buck's back, his young ones in file behind him; further back when the loader stands there
                float back = (index == 0 ? 1.6f : 2f + .75f * index) + (combat.LoaderOut ? 1.1f : 0f);
                desiredX = owner.X - owner.Facing * back;
                desiredDepth = owner.Depth + (index % 2 == 0 ? .14f : -.14f);
            }
            else if (role == "pet-retinue" && drawnIdle && enemy)
            {   // the young ones stand clear of him: beyond the foe, in front of his staff, and beyond and nearer
                float near = owner.X <= enemy.X ? -1f : 1f;
                desiredX = enemy.X + (index == 1 ? -near * 1.05f : index == 2 ? near * .8f : -near * 1.5f);
                desiredDepth = enemy.Depth + (index == 1 ? 0f : -.2f);
            }
            else if (enemy && !gunner)
            {
                // reference Buck's side, not the pet's own x, so a pet that crosses to the far side keeps its slot
                spot = SummonSlots.Around(enemy, slot, owner.X, Reach);
                desiredX = spot.x;
                desiredDepth = spot.y;
            }
            else if (enemy)
            {
                float side = enemy.X >= x ? -1f : 1f;
                desiredX = enemy.X + side * 3f;
                // Keep a firing lane visible when Buck and the gunner approach the same target.
                if (gunner && Mathf.Abs(desiredX - owner.X) < 1.45f && Mathf.Abs(enemy.Depth - owner.Depth) < .55f)
                {
                    float close = Mathf.Clamp(enemy.X + side * 1.35f, owner.minX, owner.maxX);
                    float far = Mathf.Clamp(enemy.X + side * 4.65f, owner.minX, owner.maxX);
                    desiredX = Mathf.Abs(close - owner.X) >= Mathf.Abs(far - owner.X) ? close : far;
                }
                desiredDepth = enemy.Depth;
            }
            float oldX = x, oldDepth = depth;
            bool committed = strikeWait > 0f && Time.time - attackedAt < (role == "pet-orangutan" ? ClipSeconds(drawnAttack) : strikeWait + BuckFumboMotion.PetRecovery);
            if (loader) StepLoader(dt);
            else if (!committed)
            {
                var master = new Vector2(owner.X, owner.Depth);
                var at = new Vector2(x, depth);
                var spotTo = new Vector2(Mathf.Clamp(desiredX, owner.minX, owner.maxX), desiredDepth);
                var goal = enemy ? SummonLegs.Beside(new Vector2(enemy.X, enemy.Depth), spotTo) : legs.Follow(master, spotTo);
                if (enemy && gunner)
                {   // his bullets cross a fence and the river: a firing line on his own side will do, no walking round
                    var here = SummonLegs.Beside(at, spotTo);
                    if (Mathf.Abs(enemy.Depth - here.y) < .2f && Mathf.Abs(enemy.X - here.x) <= 7.5f) goal = here;
                }
                var aim = legs.Aim(ref at, goal, master);
                // a step or two on the spot, with nothing to chase: he walks it
                float far = (goal - at).magnitude;
                strolling = stride != null && (!enemy || InReach(enemy)) && far < (strolling ? 1f : Stepping ? 0f : .6f);
                at = SummonLegs.Hold(at, new Vector2(Mathf.MoveTowards(at.x, aim.x, dt * (strolling ? SummonStride.StrollPace : 5.6f)),
                    Mathf.MoveTowards(at.y, aim.y, dt * (strolling ? SummonStride.StrollPace : 3.3f))));
                float along = at.x - x, across = at.y - depth;
                x = at.x; depth = at.y;
                if (enemy) facing = enemy.X >= x ? 1f : -1f;
                if ((!enemy || !gunner && !strolling) && Mathf.Abs(along) > .002f) facing = Mathf.Sign(along);
                if (along != 0f || across != 0f) { restless = Time.time + .05f; Stride(along, across, dt); }
                else if (Time.time >= restless) stride?.Stand();
            }

            if (strikeWait > 0f) TickFormationStrike(enemy);
            else if (enemy && Time.time >= nextAttack && Mathf.Abs(enemy.Depth - depth) < .26f &&
                Mathf.Abs(enemy.X - x) <= (gunner ? 8f : 1.12f))
            {
                attackedAt = Time.time;
                facing = enemy.X >= x ? 1f : -1f;
                if (gunner) FireAt(enemy);
                else Strike(enemy);
                nextAttack = Time.time + (gunner ? .52f : .85f);
            }
            int frame = 0;
            float age = Time.time - attackedAt;
            if (age < .24f) frame = age < .09f ? 2 : 3;
            else if (Mathf.Abs(x - oldX) > .001f) frame = (int)(Time.time * 8f) % 2;
            Place(frame);
        }

        float restless;   // a frame or two without a step do not stop his legs
        bool InReach(Enemy target) => role == "pet-harmonica" ? Mathf.Abs(target.Depth - depth) < .26f && Mathf.Abs(target.X - x) <= 8f : InStrikeRange(target);

        bool InStrikeRange(Enemy target) => target && target.Alive && Mathf.Abs(target.Depth - depth) < .26f &&
            Mathf.Abs(target.X - x) <= Reach;

        void TickFormationStrike(Enemy enemy)
        {
            if (strikeTarget && Time.time - attackedAt >= strikeWait)
            {
                if (InStrikeRange(strikeTarget) && (strikeTarget.X - x) * facing >= 0f) Strike(strikeTarget);
                strikeTarget = null;
            }
            if (Time.time + BuckFumboMotion.PetWindup < nextAttack || !InStrikeRange(enemy)) return;
            strikeTarget = enemy;
            facing = enemy.X >= x ? 1f : -1f;
            attackedAt = Time.time;
            stride?.Stand();
            // heard as it winds up, so that the weight of the sound falls on the blow
            if (role == "pet-orangutan") GameAudio.Action(GameAudio.Cue.ApeDoor, x, 1f, Mathf.Max(0f, strikeWait - .16f));
            else if (role == "pet-sage") GameAudio.Action(GameAudio.Cue.StaffSweep, x, 1f, Mathf.Max(0f, strikeWait - .09f), .75f);
            else if (role == "pet-retinue") GameAudio.Action(GameAudio.Cue.BaboonSwipe, x, 1f, Mathf.Max(0f, strikeWait - .06f));
            nextAttack = attackedAt + BuckFumboMotion.PetWindup + (role == "pet-orangutan" ? .65f : .85f);
        }

        void FireAt(Enemy enemy)
        {
            // the mouth of the big gun he carries, in the first frame of his attack clip
            float size = DepthBody.Scale(depth);
            bool runs = Stepping && drawnRun && !stride.Walking;   // he leans into the run, and holds the gun further out and higher
            float muzzleX = x + facing * 1.04f * size, height = (runs ? .83f : .61f) * size;
            var muzzle = Floor.Point(muzzleX + (runs ? facing * .3f * size : 0f), depth, height);
            // The same projectile collision code is used by the player's weapons and the training dummies.
            Shot.Spawn(gun, muzzleX, depth, height, facing, 0f, false, PlayerController.DepthTolerance,
                owner: owner, source: DamageSource.Summon, procCoef: CombatEvents.SummonProcCoef, attacker: this, move: BuckSkillCombat.FumboGuide(Instrument));
            CombatEvents.Attack(this, owner, DamageSource.Summon, CombatEvents.SummonProcCoef);
            Fx.MuzzleFlash(muzzle, facing > 0 ? 0 : 180, art.sortingOrder + 2, .8f, share: true);
            GameAudio.Action(GameAudio.Cue.ScrapGun, x);
            combat.RecordPetAttack(true);
        }

        void Strike(Enemy target)
        {
            bool heavy = role == "pet-orangutan" || role == "pet-sage";
            int min = Mathf.RoundToInt((heavy ? 30 : 12) * power);
            int max = Mathf.RoundToInt((heavy ? 40 : 18) * power);
            DamageSystem.Deal(new DamagePacket {
                attacker = this, owner = owner, source = DamageSource.Summon, min = min, max = max,
                procCoef = CombatEvents.SummonProcCoef, move = BuckSkillCombat.FumboGuide(Instrument),
                reaction = new HitInfo { type = heavy ? HitType.Heavy : HitType.Light, dirX = facing,
                    knock = heavy ? 3f : 1f, shake = .05f, point = target.Center }
            }, target);
            CombatEvents.Attack(this, owner, DamageSource.Summon, CombatEvents.SummonProcCoef);
            combat.RecordPetAttack(false);
        }

        Sprite DrawnFrame(out float height)
        {
            height = 0f;
            if (Arriving)
            {
                float t = Time.time - bornAt;
                if (!landed && t >= SummonDrop.FallSeconds)
                {
                    landed = true;
                    SummonDrop.Dust(x, depth, ShadeWidth * 1.6f);
                    GameAudio.Action(GameAudio.Cue.Land, x, .9f);
                }
                return SummonDrop.Arriving(drawnAppear, t, out height);
            }
            if (role == "pet-recorder") return LoaderFrame();
            float sinceStrike = Time.time - attackedAt;
            if (Guards && GuardFrame() is Sprite braced && braced) return braced;
            bool going = Stepping && drawnMove;
            // on the move his legs show, whatever is left of the blow; the gunner fires on the move, his gun lies level then too
            if (going) return (stride.Walking || !drawnRun ? drawnMove : drawnRun).body[stride.Picture];
            if (drawnAttack && sinceStrike < ClipSeconds(drawnAttack)) return At(drawnAttack, sinceStrike, false);
            return At(drawnIdle, Time.time + index * .37f, true);
        }

        static float ClipSeconds(LayeredClip c) { float t = 0f; foreach (var s in c.frameSeconds) t += s; return t; }

        static Sprite At(LayeredClip c, float t, bool loop)
        {
            float total = ClipSeconds(c);
            if (loop) t = Mathf.Repeat(t, total); else if (t >= total) return c.body[c.FrameCount - 1];
            for (int i = 0; i < c.FrameCount; i++) { t -= c.frameSeconds[i]; if (t < 0f) return c.body[i]; }
            return c.body[c.FrameCount - 1];
        }

        void Place(int frame)
        {
            float height = 0f;
            var drawn = drawnIdle ? DrawnFrame(out height) : null;
            transform.position = Floor.Point(x - (stride?.Back ?? 0f) - Nudge, depth, height);
            if (shade)
            {
                transform.localScale = Vector3.one * DepthBody.Scale(depth);
                SummonDrop.Shade(shade, x, depth, ShadeWidth, height, art);
            }
            art.sprite = drawn ? drawn : poses.body[Mathf.Clamp(frame, 0, poses.FrameCount - 1)];
            art.flipX = facing < 0;
            art.sortingOrder = Guards ? GuardOrder(Floor.Order(depth) + index) : Floor.Order(depth) + index;
        }
    }
}
