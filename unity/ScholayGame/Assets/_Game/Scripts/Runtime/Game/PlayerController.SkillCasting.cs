using UnityEngine;

namespace ScholayGame
{
    public partial class PlayerController
    {
        public Skill CastingSkill { get; private set; }
        public string CastingGuideId { get; private set; }
        public float CastDuration { get; private set; }
        public float CastRemaining => CastingSkill == null ? 0f : Mathf.Max(0f, CastDuration - castElapsed);
        public int CastSerial { get; private set; }
        public int CompletedCastSerial { get; private set; }
        public string CastCommandLabel => CommandShown ? castCommand : null;
        /// The same 搓招 as glyph codes for the bar over the head (CommandMotion).
        internal string CastCommandMotion => CommandShown ? castMotion : null;
        bool CommandShown => CastingSkill != null || Time.time < commandLabelUntil;
        public float CastProgress => CastingSkill == null ? -1f : Mathf.Clamp01(castElapsed / CastDuration);
        public int CastsInterrupted { get; private set; }
        const float CommandEchoSeconds = .65f;
        float castElapsed, commandLabelUntil;
        int castingSlot, castStartFrame;
        string castCommand, castMotion;
        bool airborneCast, committingSkill, castFromApex;

        /// Automated tests: cast a skill object directly, as the hotbar would.
        internal bool UseSkillForTest(Skill skill) => UseResolvedSkill(skill, -1);
        /// The route (0–5, Fa Fb Ua Ub Ta Tb) of MoveNow, -1 before any: the school a hit that names no move grows with
        /// (SchoolGrowth). 主创 12-28 「改掉」: until then only a move with a wind-up set it, so 35 moves grew with the move before.
        internal int CastRoute => PracticeSkillBook.RouteOfSkill(MoveNow) is var route && route >= 0 ? route : slotRoute;
        int slotRoute = -1;   // the hotbar slot's route, for a move whose id is in no route
        /// The move (field guide id) this hero's skill hits belong to now: the last one cast, or the stance or supply it went back to.
        internal string MoveNow { get; set; }

        bool UseResolvedSkill(Skill skill, int slot, string commandLabel = null, string commandMotion = null)
        {
            if (skill == null) { Deny(slot); return false; }
            if (RunSkillLevel(SkillCastTimings.GuideId(Def.id, skill)) <= 0) { Deny(slot); return false; }
            if (RhinoMachines.ExplosiveId(skill.id) && RhinoMachines.HandleDetonationPress(this,skill.id,VehicleControl(slot,commandLabel))) return true;
            if (skill.passive) { Deny(slot); return false; }
            bool recoverable = State == PlayerState.Attack && seqIndex >= 1;
            if (CastingSkill != null || committingSkill || !isActiveAndEnabled || !IsAlive || Hp <= 0 ||
                Stats.Has(ActorFlag.Frozen) || (State != PlayerState.Free && !recoverable && !((skill.allowAir || airTrigger) && State == PlayerState.Air)))
            { Deny(slot); return false; }
            if (!SkillAvailable(skill, slot: slot)) return false;
            if (skill.WaitingForEnd && skill.turnBack != null)
            {   // out of the form: no cast, no voice, nothing that answers a cast
                if (!skill.turnBack()) { Deny(slot); return false; }
                SetCommandEcho(commandLabel, commandMotion);
                return true;
            }
            // a press while the move's effect is still on (Skill.lasting) only steers that effect (the car comes back, the
            // summon drives, the aim is confirmed): no second wind-up, it acts now or the slot shakes
            float seconds = skill.WaitingForEnd ? 0f : SkillCastTimings.Duration(Def.id, skill);
            if (seconds <= 0f)
            {
                if (!CommitSkill(skill, slot))
                {   // a move still waiting for its effect to end (Skill.lasting) that its kit would not recast: the slot shakes
                    if (skill.WaitingForEnd) Deny(slot);
                    return false;
                }
                GameAudio.Incant(this, skill); // after the switch skills have moved to their new chamber or owl style
                SetCommandEcho(commandLabel, commandMotion);
                CompletedCastSerial = ++CastSerial;
                BeginCastPresentation(SkillCastTimings.GuideId(Def.id, skill), 0f);
                if (FireButtonHeld) ResumeSkillFire();
                return true;
            }
            airborneCast = State == PlayerState.Air;
            castFromApex = airTrigger;
            CastingGuideId = SkillCastTimings.GuideId(Def.id, skill) ?? skill.id;
            CastingSkill = skill;
            CastSerial++;
            castingSlot = slot;
            castStartFrame = Time.frameCount;
            CastDuration = seconds;
            castElapsed = 0f;
            castCommand = commandLabel;
            castMotion = commandMotion;
            commandLabelUntil = 0f;
            CancelRangedInput();
            seqIndex = -1;
            Moving = false;
            State = PlayerState.Cast;
            castDone = false;
            activeCast = skill.castAnim ? assets.Clip(Skin == null ? skill.id : Skin + "-" + skill.id) ?? c.cast : null;
            if (activeCast)
            {
                Armed = true;
                sheathe = SheatheSeconds;
                stowAfterCast = !activeCast.HasWeapon;
                showWeapon = activeCast.HasWeapon;
                Frame(activeCast, 0);
            }
            BeginCastPresentation(CastingGuideId, CastDuration);
            GameAudio.Incant(this, skill);
            return true;
        }

        /// quiet: a passive proc checks without telling the player why not; otherwise slot `slot` shakes (Deny).
        bool SkillAvailable(Skill skill, bool quiet = false, int slot = -1)
        {
            if (skill.CooldownLeft > 0f) { if (!quiet) Deny(slot); return false; }
            if (RhinoRapidBuff.Active(this) && skill.id != RhinoGatling.SkillId && !rhinoRapid.CanReplaceWith(skill))
            { if (!quiet) Deny(slot); return false; }
            if (skill.activate != null && (RhinoStrikes.Busy(this) ||
                (Kit is BuckKit buck && buck.Combat && !buck.Combat.CanCastSkill))) return false;
            string reason = skill.blocked?.Invoke();
            if (reason == null) return true;
            if (!quiet) Deny(slot);
            return false;
        }

        bool CommitSkill(Skill skill, int slot)
        {
            committingSkill = true;
            string moveBefore = MoveNow;
            int slotRouteBefore = slotRoute;
            MoveNow = SkillCastTimings.GuideId(Def.id, skill);   // whose hits they are from here on (PlayMoves), wind-up or not
            slotRoute = PracticeSkillBook.RouteOfSkill(MoveNow) < 0 && SkillLoadout.Locate(Def.id, slot, -1, RunGrowth, out int route, out _) ? route : -1;
            bool went = false;
            try
            {
                if (skill.activate != null)
                {
                    if (!skill.activate()) return false;
                    if (Kit is BuckKit buck && buck.Combat) buck.Combat.Slot = slot;
                }
                else
                {
                    CancelRangedInput();
                    seqIndex = -1;
                    if (State == PlayerState.Attack) State = PlayerState.Free;
                    skill.run?.Invoke();
                }
                skill.Used(RunSkillLevel(SkillCastTimings.GuideId(Def.id, skill)), GrowthCooldownScale, this);
                LastSkill = skill;
                CombatEvents.Attack(this, this, DamageSource.Skill);
                PlayRecorder.Cast(this, MoveNow);
                return went = true;
            }
            finally { committingSkill = false; if (!went) { MoveNow = moveBefore; slotRoute = slotRouteBefore; } }
        }

        void TickSkillWindup(float dt)
        {
            CheckCastInterrupted();
            if (CastingSkill == null) return;
            // The frame's delta elapsed before this input. Even a short cast starts at zero.
            if (Time.frameCount == castStartFrame)
            {
                showWeapon = activeCast && activeCast.HasWeapon;
                return;
            }
            if (airborneCast)
            {
                vz -= JumpGravityAt(vz) * dt;
                body.height = Mathf.Max(0f, body.height + vz * dt);
                body.x = Mathf.Clamp(body.x + airVx * dt, minX, maxX);
                if (body.height <= 0f && vz <= 0f)
                {
                    airborneCast = false;
                    vz = airVx = 0f;
                    ResetAirMelee(false);
                    Landed?.Invoke();
                    CheckCastInterrupted();
                    if (CastingSkill == null) return;
                }
            }
            castElapsed += dt;
            if (activeCast)
            {
                showWeapon = activeCast.HasWeapon;
                int release = activeCast.castReleaseFrame;
                Frame(activeCast, release > 0 ? Mathf.Min(release - 1, (int)(release * CastProgress)) : 0);
            }
            if (castElapsed < CastDuration) return;

            var skill = CastingSkill;
            int slot = castingSlot;
            string label = castCommand, motion = castMotion;
            var releaseClip = activeCast;
            bool inAir = airborneCast, apex = castFromApex;
            EndWindup();
            State = inAir ? PlayerState.Air : PlayerState.Free;
            airTrigger = apex;   // 空格+L after the wind-up: the kit still sees it came from the jump's peak (ApexTrigger)
            bool committed = SkillAvailable(skill, slot: slot) && CommitSkill(skill, slot);
            airTrigger = false;
            if (!committed)
            {
                if (skill.WaitingForEnd) Deny(slot);
                castCommand = castMotion = null;
                CastsInterrupted++;
                return;
            }
            CompletedCastSerial = CastSerial;
            SetCommandEcho(label, motion);
            if (releaseClip && State == PlayerState.Free)
            {
                activeCast = releaseClip;
                State = PlayerState.Cast;
                castDone = true;
                timer = 0f;
                kick = 12f;
                Frame(activeCast, Mathf.Clamp(activeCast.castReleaseFrame, 0, activeCast.FrameCount-1));
            }
            if (FireButtonHeld) ResumeSkillFire();
        }

        /// J went down during the wind-up, where its edge is dropped (QueueRangedEdge), and is still held: the guns and the loaded
        /// shots the move brought take it as pressed now. Before, they were dead until J was let go and pressed again (12-28).
        void ResumeSkillFire()
        {
            if (RhinoGatling.Active(this)) RhinoGatling.FireEdge(this,true);
            else if (RhinoRapidBuff.Active(this)) rhinoRapid.FireEdge(true);
            else if (Kit is BuckKit buck && buck.Combat && buck.Combat.RangedSkillId is "ts-12" or "origin-12" or "twin-uzi")
                buck.Combat.ConsumeRangedFire(true);
            else if (TryGetComponent<FireSupply>(out var supply) && supply.FireEdge(true) && !supply.HoldRepeats) TapBuffCharge(true);
        }

        void EndWindup()
        {
            CastingSkill = null;
            CastDuration = castElapsed = 0f;
            CastingGuideId = null;
            activeCast = null;
            airborneCast = castFromApex = false;
            EndCastPresentation();
        }

        void SetCommandEcho(string label, string motion = null)
        {
            castCommand = label;
            castMotion = motion;
            commandLabelUntil = string.IsNullOrEmpty(label) ? 0f : Time.time + CommandEchoSeconds;
        }

        /// A 搓招 label ("后 上 前 + K", "冲刺 + K", SkillCommandCatalog.Format) as the glyphs over the head draw it.
        /// Directions in numpad notation, the way the keys were pressed on screen: 6 right, 4 left, 8 up, 2 down (9 7 3 1
        /// the diagonals, for an eight-way 搓招), 前 and 后 against `facing`, the way he faced at the first press. A
        /// sprint is < or >. The button is the gamepad's (主创 12-06): A for J, B for K, C for L; D is drawn and spare.
        internal static string CommandMotion(string label, float facing)
        {
            if (string.IsNullOrEmpty(label)) return null;
            var motion = new System.Text.StringBuilder(6);
            char forward = facing < 0f ? '4' : '6', back = facing < 0f ? '6' : '4';
            if (label.StartsWith("冲刺", System.StringComparison.Ordinal)) motion.Append(facing < 0f ? '<' : '>');
            foreach (char c in label)
                motion.Append(c switch { '前' => forward, '后' => back, '上' => '8', '下' => '2', _ => '\0' });
            motion.Replace("\0", "");
            char button = label[label.Length - 1] switch { 'J' => 'A', 'K' => 'B', 'L' => 'C', _ => '\0' };
            if (button != '\0') motion.Append(button);
            return motion.ToString();
        }

        void CancelSkillWindup(bool announce = false)
        {
            SetCommandEcho(null);
            if (CastingSkill == null) return;
            if (announce)
            {   // 被打断: the cast light breaks and the slot shakes with the block sound, no words (the lead 12-18)
                FxClip.Play("blink-out", body.GroundPoint, body.SortingOrder + 6, width: 1.6f, share: true);
                Deny(castingSlot, interrupted: true);
            }
            if (State == PlayerState.Cast) State = airborneCast ? PlayerState.Air : PlayerState.Free;
            EndWindup();
            CastsInterrupted++;
            DamageNumbers.HideActionMeter(MeterSeat);
        }

        void CheckCastInterrupted()
        {
            if (CastingSkill != null && (State != PlayerState.Cast || !IsAlive || Hp <= 0 || Stats.Has(ActorFlag.Frozen)))
                CancelSkillWindup(true);
        }
    }
}
