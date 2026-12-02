using UnityEngine;

namespace ScholayGame
{
    internal sealed class BuckFumboCompanion : MonoBehaviour, ICombatant
    {
        static readonly CharacterDef browning = new CharacterDef {
            id = "buck-monkey-browning", weaponName = "勃朗宁", bulletSpeed = 26f, range = 10f,
            dmgMin = 15, dmgMax = 19, shotSprite = SpriteFactory.Kind.ShotTracer, knock = 1.8f };
        BuckSkillCombat combat;
        PlayerController owner;
        LayeredClip poses;
        internal Enemy Engaged;   // the enemy this brawler is closing on, read by SlotOf to fan the troop out
        internal bool Follows => role != "pet-recorder";
        internal bool Brawler => Follows && role != "pet-harmonica";
        // PixelLab bodies (summons-v1) for the harmonica monkey, the orangutan and the zombie monkey; null keeps the
        // Codex sheet. Picked by what the pet is doing: a strike plays attack, walking plays move, else idle.
        LayeredClip drawnIdle, drawnMove, drawnAttack;
        float drawnLastX = float.NaN, drawnMovingUntil;
        static string DrawnName(string role) => role switch {
            "pet-harmonica" => "buck-harmonica-monkey", "pet-orangutan" => "buck-orangutan",
            "pet-zombie" => "buck-zombie-monkey", _ => null };
        LayeredClip enterPose, idlePose, runPose, strikePose, formationPose;
        Enemy strikeTarget;
        float appearedAt, gaitStarted;
        int formationFrame;
        SpriteRenderer art, outbound, inbound, carriedGun, frontHand;
        string role;
        int index;
        float x, depth, facing, nextAttack, attackedAt = float.NegativeInfinity;
        float handedAt = float.NegativeInfinity;
        Vector3 thrownFromBuck, thrownFromMonkey;
        float thrownFacing;
        float outboundStart, inboundStart, petCatchFacing, buckCatchFacing;
        BuckRecorderArt.Track petTrack;
        int petFrame;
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
                if (ActorLighting.SharedMaterial) art.sharedMaterial = ActorLighting.SharedMaterial;
            }
            index = order;
            x = startX;
            depth = startDepth;
            facing = owner.Facing;
            nextAttack = Time.time + .14f + index * .12f;
            if (instrument == "golden-hair")
            {
                bool sage = clip == "pet-sage";
                enterPose = BuckFumboMotion.Clip(sage ? "sage-enter" : "retinue-enter");
                idlePose = BuckFumboMotion.Clip(sage ? "sage-idle" : "retinue-idle");
                runPose = BuckFumboMotion.Clip(sage ? "sage-run" : "retinue-run");
                strikePose = BuckFumboMotion.Clip(sage ? "sage-strike" : "retinue-strike");
                appearedAt = Time.time;
                SetFormationPose(false);
            }
            if (clip == "pet-recorder")
            {
                outbound = Prop("接枪");
                inbound = Prop("递枪");
                carriedGun = Prop("随身双管霰弹枪");
                frontHand = Prop("手指与袋沿");
                var shotgun = owner.assets.Weapon("shotgun-basic");
                if (shotgun) outbound.sprite = inbound.sprite = carriedGun.sprite = shotgun.sprite;
                // In Buck's ordinary firing pose the grip-to-muzzle span is about 82 px; the closed prop is 108 px.
                float gunScale = .76f * Mathf.Abs(owner.View.transform.lossyScale.x);
                outbound.transform.localScale = inbound.transform.localScale = carriedGun.transform.localScale = Vector3.one * gunScale;
                petTrack = BuckRecorderArt.Monkey(float.PositiveInfinity, -1f, out petFrame);
            }
            Place(0);
            if (carriedGun) PositionRelay(float.PositiveInfinity);
            LanVisual.Track(art);
        }

        SpriteRenderer Prop(string label)
        {
            var t = new GameObject(label).transform;
            t.SetParent(transform, false);
            var sr = t.gameObject.AddComponent<SpriteRenderer>();
            sr.enabled = false;
            return sr;
        }

        Enemy Target()
        {
            Enemy best = null;
            float distance = float.PositiveInfinity;
            foreach (var e in Enemy.AttackTargets)
            {
                if (!e || !e.Alive || e.gameObject.scene != owner.gameObject.scene ||
                    Mathf.Abs(e.X - owner.X) > 14f || Mathf.Abs(e.Depth - owner.Depth) > 3.3f) continue;
                float d = Mathf.Abs(e.X - x) + 2f * Mathf.Abs(e.Depth - depth);
                if (d < distance) { best = e; distance = d; }
            }
            return best;
        }

        internal void Step(float dt)
        {
            bool loader = role == "pet-recorder";
            bool gunner = role == "pet-harmonica";
            var enemy = loader ? null : Target();
            int slot = combat.SlotOf(this, enemy, out int rank);
            Engaged = gunner ? null : enemy;
            var spot = SummonSlots.Follow(owner.X, owner.Depth, owner.Facing, rank);
            float desiredX = spot.x;
            float desiredDepth = spot.y;
            if (enemy && !gunner)
            {
                // reference Buck's side, not the pet's own x, so a pet that crosses to the far side keeps its slot
                spot = SummonSlots.Around(enemy, slot, owner.X, 1.12f);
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
            // Stand opposite Buck's extended hand, at the spacing used by the hand-off art.
            bool rear = loader && BuckRecorderArt.SpinActive;
            if (loader) desiredX = rear ? BuckRecorderSpin.RearX(owner.X,owner.Facing,owner.minX,owner.maxX) : owner.X + owner.Facing * 1.52f;
            if (rear) desiredDepth = BuckRecorderSpin.RearDepth(owner.Depth,Mathf.Abs(owner.X-desiredX));
            float oldX = x, oldDepth = depth;
            bool committed = strikePose && Time.time - attackedAt < BuckFumboMotion.PetWindup + BuckFumboMotion.PetRecovery;
            if (!committed)
            {
                x = rear ? desiredX : Mathf.MoveTowards(x, Mathf.Clamp(desiredX, owner.minX, owner.maxX), dt * (loader ? 10f : 5.6f));
                depth = rear ? desiredDepth : Mathf.MoveTowards(depth, desiredDepth, dt * 3.3f);
                if (rear) facing = owner.Facing;
                else if (enemy) facing = enemy.X >= x ? 1f : -1f;
                else if (loader) facing = owner.X >= x ? 1f : -1f;
                else if (Mathf.Abs(x - oldX) > .002f) facing = Mathf.Sign(x - oldX);
            }

            if (strikePose) TickFormationStrike(enemy);
            else if (enemy && Time.time >= nextAttack && Mathf.Abs(enemy.Depth - depth) < .26f &&
                Mathf.Abs(enemy.X - x) <= (gunner ? 8f : 1.12f))
            {
                attackedAt = Time.time;
                if (gunner) FireAt(enemy);
                else Strike(enemy);
                nextAttack = Time.time + (gunner ? .52f : role == "pet-orangutan" ? .65f : .85f);
            }
            int frame = 0;
            if (loader)
            {
                float t = Time.time - handedAt;
                petTrack = BuckRecorderArt.Monkey(t, combat.RelayShellProgress, out petFrame);
                Place(0);
                PositionRelay(t);
            }
            else
            {
                float age = Time.time - attackedAt;
                if (age < .24f) frame = age < .09f ? 2 : 3;
                else if (Mathf.Abs(x - oldX) > .001f) frame = (int)(Time.time * 8f) % 2;
                if (Instrument == "golden-hair") SetFormationPose(Mathf.Abs(x - oldX) + Mathf.Abs(depth - oldDepth) > .001f);
                Place(frame);
            }
        }

        bool InStrikeRange(Enemy target) => target && target.Alive && Mathf.Abs(target.Depth - depth) < .26f &&
            Mathf.Abs(target.X - x) <= 1.12f;

        void TickFormationStrike(Enemy enemy)
        {
            if (strikeTarget && Time.time - attackedAt >= BuckFumboMotion.PetWindup)
            {
                if (InStrikeRange(strikeTarget) && (strikeTarget.X - x) * facing >= 0f) Strike(strikeTarget);
                strikeTarget = null;
            }
            if (Time.time + BuckFumboMotion.PetWindup < nextAttack || !InStrikeRange(enemy)) return;
            strikeTarget = enemy;
            facing = enemy.X >= x ? 1f : -1f;
            attackedAt = Time.time;
            nextAttack = attackedAt + BuckFumboMotion.PetWindup + .85f;
        }

        void SetFormationPose(bool moving)
        {
            float age = Time.time - attackedAt;
            if (!strikePose && age < .24f) { formationPose = null; return; }
            bool striking = strikePose && age < BuckFumboMotion.PetWindup + BuckFumboMotion.PetRecovery;
            bool entering = enterPose && Time.time - appearedAt < BuckSkillCombat.FrameTime(enterPose, enterPose.FrameCount);
            var clip = striking ? strikePose : entering ? enterPose : moving ? runPose : idlePose;
            if (formationPose != clip) gaitStarted = Time.time;
            formationPose = clip;
            if (!clip) return;
            float elapsed = striking ? age : entering ? Time.time - appearedAt : Time.time - gaitStarted;
            formationFrame = BuckFumboMotion.At(clip, elapsed, !striking && !entering);
        }

        void FireAt(Enemy enemy)
        {
            float muzzleX = x + facing * .63f;
            const float height = .62f;
            var muzzle = Floor.Point(muzzleX, depth, height);
            // The same projectile collision code is used by the player's weapons and the training dummies.
            Shot.Spawn(browning, muzzleX, depth, height, facing, 0f, false, PlayerController.DepthTolerance,
                owner: owner, source: DamageSource.Summon, procCoef: CombatEvents.SummonProcCoef, attacker: this);
            CombatEvents.Attack(this, owner, DamageSource.Summon, CombatEvents.SummonProcCoef);
            Fx.MuzzleFlash(muzzle, facing > 0 ? 0 : 180, art.sortingOrder + 2, .6f);
            GameAudio.Action(GameAudio.Cue.Shot, x, 1.25f);
            combat.RecordPetAttack(true);
        }

        void Strike(Enemy target)
        {
            bool heavy = role == "pet-orangutan" || role == "pet-sage";
            int min = heavy ? 30 : 12;
            int max = heavy ? 40 : 18;
            DamageSystem.Deal(new DamagePacket {
                attacker = this, owner = owner, source = DamageSource.Summon, min = min, max = max,
                procCoef = CombatEvents.SummonProcCoef,
                reaction = new HitInfo { type = heavy ? HitType.Heavy : HitType.Light, dirX = facing,
                    knock = heavy ? 3f : 1f, shake = .05f, point = target.Center }
            }, target);
            CombatEvents.Attack(this, owner, DamageSource.Summon, CombatEvents.SummonProcCoef);
            combat.RecordPetAttack(false);
        }

        Sprite DrawnFrame()
        {
            if (!float.IsNaN(drawnLastX) && Mathf.Abs(x - drawnLastX) > .001f) drawnMovingUntil = Time.time + .12f;
            drawnLastX = x;
            float sinceStrike = Time.time - attackedAt;
            if (drawnAttack && sinceStrike < ClipSeconds(drawnAttack)) return At(drawnAttack, sinceStrike, false);
            if (drawnMove && Time.time < drawnMovingUntil) return At(drawnMove, Time.time, true);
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
            transform.position = Floor.Point(x, depth);
            art.sprite = petTrack != null ? petTrack.clip.body[petFrame] :
                formationPose ? formationPose.body[formationFrame] :
                drawnIdle ? DrawnFrame() : poses.body[Mathf.Clamp(frame, 0, poses.FrameCount - 1)];
            art.flipX = role == "pet-recorder" ? facing > 0 : facing < 0;
            art.sortingOrder = Floor.Order(depth) + index;
            if (frontHand)
            {
                frontHand.sprite = petTrack != null ? petTrack.clip.over[petFrame] : null;
                frontHand.enabled = frontHand.sprite;
                frontHand.flipX = art.flipX;
                frontHand.sortingOrder = art.sortingOrder + 2;
            }
        }

        internal void Relay()
        {
            handedAt = Time.time;
            if (BuckRecorderArt.SpinActive) return;
            thrownFromBuck = BuckHand(0);
            thrownFromMonkey = carriedGun.enabled ? carriedGun.transform.position : MonkeyHand();
            thrownFacing = owner.Facing;
            outbound.transform.position = thrownFromBuck;
            inbound.transform.position = thrownFromMonkey;
            outboundStart = inboundStart = 0f;
            petCatchFacing = facing;
            buckCatchFacing = owner.Facing;
        }

        Vector3 BuckHand(float age)
        {
            var track = BuckRecorderArt.Buck(age, out int frame);
            var foot = owner.Body.GroundPoint + Vector3.up * owner.Body.height;
            var scale = owner.View.transform.lossyScale;
            return track != null ? track.Socket(frame, foot, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)), owner.Facing) :
                foot + new Vector3(owner.Facing * .25f, 1.02f);
        }

        Vector3 MonkeyHand() => petTrack != null
            ? petTrack.Socket(petFrame, transform.position, Vector2.one, facing < 0 ? 1f : -1f)
            : transform.position + new Vector3(facing * .25f, .61f);

        void PositionRelay(float age)
        {
            if (BuckRecorderArt.SpinActive) { PositionSpin(age); return; }
            const float flight = .16f;
            bool flying = age < flight;
            bool heldByBuck = !flying && combat.ShowingRelayCatch && petTrack != null;
            outbound.enabled = flying;
            inbound.enabled = flying || heldByBuck;
            carriedGun.enabled = !flying;
            if (!flying)
            {
                var cell = petTrack?.frames[petFrame];
                carriedGun.transform.position = MonkeyHand();
                carriedGun.flipX = facing > 0f;
                carriedGun.transform.rotation = Quaternion.Euler(0,0,(facing > 0 ? -1 : 1) * (cell?.propAngleDeg ?? 12f));
                carriedGun.sortingOrder = art.sortingOrder + (cell?.bagOccludesProp == true && !frontHand.enabled ? -1 : 1);
                if (heldByBuck && BuckRecorderArt.Buck(age, out int frame) is BuckRecorderArt.Track track)
                {
                    inbound.transform.position = BuckHand(age);
                    inbound.flipX = owner.Facing < 0;
                    inbound.transform.rotation = Quaternion.Euler(0,0,owner.Facing * track.frames[frame].propAngleDeg);
                    inbound.sortingOrder = owner.View.sortingOrder + 1;
                }
                return;
            }
            float t = Mathf.Clamp01(age / flight);
            float arc = 4f * t * (1f - t);
            var catching = BuckRecorderArt.Monkey(flight, -1f, out int catchFrame);
            Vector3 catchHand = catching?.Socket(catchFrame, transform.position, Vector2.one, facing < 0 ? 1f : -1f) ?? MonkeyHand();
            // On a turn, continue from the current gun grip for the remaining part of the same flight.
            outbound.transform.position = FlightPoint(outbound, catchHand, facing, .34f, t, ref thrownFromBuck, ref outboundStart, ref petCatchFacing);
            inbound.transform.position = FlightPoint(inbound, BuckHand(flight), owner.Facing, .12f, t, ref thrownFromMonkey, ref inboundStart, ref buckCatchFacing);
            outbound.flipX = inbound.flipX = thrownFacing < 0;
            outbound.transform.rotation = Quaternion.Euler(0,0,thrownFacing * (5f + 23f * arc));
            inbound.transform.rotation = Quaternion.Euler(0,0,thrownFacing * (2f - 12f * arc));
            // Match the nearest actor's held-weapon layer as the guns leave or reach its palm.
            outbound.sortingOrder = (t < .5f ? owner.View.sortingOrder : art.sortingOrder) + 1;
            inbound.sortingOrder = (t < .5f ? art.sortingOrder : owner.View.sortingOrder) + 1;
        }

        void PositionSpin(float age)
        {
            float side = Mathf.Sign(owner.Facing);
            bool passing = age >= 0f && age < BuckRecorderSpin.Finish;
            bool showBuck = passing ? age < BuckRecorderSpin.Contact || combat.ShowingRelayCatch : combat.ShowingRelayCatch;
            outbound.enabled = passing;
            inbound.enabled = passing && age < BuckRecorderSpin.Contact || showBuck;
            carriedGun.enabled = !passing;
            var mark = petTrack?.frames[petFrame];
            if (!passing)
            {
                if (mark != null && petTrack.id == "pet-shell")
                {
                    // The published shell service art has an authored normal firing-grip attachment.
                    carriedGun.transform.position = MonkeyHand();
                    carriedGun.flipX = facing > 0f;
                    carriedGun.transform.rotation = Quaternion.Euler(0,0,-side * mark.propAngleDeg);
                    carriedGun.sortingOrder = art.sortingOrder + 1;
                }
                else ApplyHeld(carriedGun, MonkeyHand(), mark?.propAngleDeg ?? 0f, side, art.sortingOrder);
                if (showBuck && BuckRecorderArt.Buck(age,out int f) is BuckRecorderArt.Track buck)
                    ApplyHeld(inbound, BuckHand(age), buck.frames[f].propAngleDeg, side, owner.View.sortingOrder);
                return;
            }
            var pose = BuckRecorderArt.Buck(age, out int heroFrame);
            float heroAngle = pose.frames[heroFrame].propAngleDeg;
            float petAngle = mark.propAngleDeg;
            bool airborne = age >= BuckRecorderSpin.Release && age < BuckRecorderSpin.Contact;
            if (!airborne)
            {
                bool sending = age < BuckRecorderSpin.Release;
                ApplyHeld(sending ? outbound : inbound, BuckHand(age), heroAngle, side, owner.View.sortingOrder);
                ApplyHeld(sending ? inbound : outbound, MonkeyHand(), petAngle, side, art.sortingOrder);
                return;
            }
            float progress = Mathf.InverseLerp(BuckRecorderSpin.Release, BuckRecorderSpin.Contact, age);
            var petThrow = BuckRecorderArt.Get("pet-offer");
            int releaseFrame = petThrow.At(BuckRecorderSpin.Release);
            var scale = (Vector2)outbound.transform.lossyScale;
            var start = BuckRecorderSpin.CenterAtPalm(BuckHand(BuckRecorderSpin.Release),22f,side,scale);
            var petPalm = petThrow.Socket(releaseFrame,transform.position,Vector2.one,-side);
            var end = BuckRecorderSpin.CenterAtPalm(petPalm,22f,side,scale);
            int heroOrder = owner.View.sortingOrder, petOrder = art.sortingOrder;
            BuckRecorderSpin.Apply(outbound,BuckRecorderSpin.Arc(start,end,progress,.68f),
                22f+progress*360f,side,(progress<.5f ? heroOrder : petOrder)+1);
            BuckRecorderSpin.Apply(inbound,BuckRecorderSpin.Arc(end,start,progress,-.57f),
                22f-progress*360f,side,(progress<.5f ? petOrder : heroOrder)+1);
        }

        static void ApplyHeld(SpriteRenderer gun, Vector3 palm, float angle, float side, int order)
        {
            var center = BuckRecorderSpin.CenterAtPalm(palm,angle,side,(Vector2)gun.transform.lossyScale);
            BuckRecorderSpin.Apply(gun,center,angle,side,order+1);
        }

        static Vector3 FlightPoint(SpriteRenderer gun, Vector3 destination, float facing, float height, float t,
            ref Vector3 start, ref float startTime, ref float previousFacing)
        {
            if (previousFacing != facing)
            {
                start = gun.transform.position;
                startTime = t;
                previousFacing = facing;
            }
            float progress = Mathf.InverseLerp(startTime, 1f, t);
            float arc = 4f * progress * (1f - progress) * (1f - startTime);
            return Vector3.Lerp(start, destination, progress) + Vector3.up * (height * arc);
        }
    }
}
