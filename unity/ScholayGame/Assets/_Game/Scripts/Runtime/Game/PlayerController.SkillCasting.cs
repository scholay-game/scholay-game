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
        public string CastCommandLabel => CastingSkill != null || Time.time < commandLabelUntil ? castCommand : null;
        public float CastProgress => CastingSkill == null ? -1f : Mathf.Clamp01(castElapsed / CastDuration);
        public int CastsInterrupted { get; private set; }
        internal string CastLabel => CastingSkill?.name;
        const float CommandEchoSeconds = .65f;
        float castElapsed, commandLabelUntil;
        int castingSlot, castStartFrame;
        string castCommand;
        bool airborneCast, committingSkill;

        /// Automated tests: cast a skill object directly, as the hotbar would.
        internal bool UseSkillForTest(Skill skill) => UseResolvedSkill(skill, -1);

        bool UseResolvedSkill(Skill skill, int slot, string commandLabel = null)
        {
            if (skill == null) { Say("此技能位待定"); return false; }
            if (RhinoMachines.ExplosiveId(skill.id) && RhinoMachines.HandleDetonationPress(this,skill.id,VehicleControl(slot,commandLabel))) return true;
            if (skill.passive) { Say($"{skill.name} · 被动生效"); return false; }
            bool recoverable = State == PlayerState.Attack && seqIndex >= 1;
            if (CastingSkill != null || committingSkill || !isActiveAndEnabled || !IsAlive || Hp <= 0 ||
                Stats.Has(ActorFlag.Frozen) || (State != PlayerState.Free && !recoverable && !(skill.allowAir && State == PlayerState.Air)))
            { Say("现在不能放技能"); return false; }
            if (!SkillAvailable(skill)) return false;
            float seconds = SkillCastTimings.Duration(Def.id, skill);
            if (seconds <= 0f)
            {
                if (!CommitSkill(skill, slot)) return false;
                GameAudio.Incant(this, skill); // after the switch skills have moved to their new chamber or owl style
                SetCommandEcho(commandLabel);
                CompletedCastSerial = ++CastSerial;
                BeginCastPresentation(SkillCastTimings.GuideId(Def.id, skill), 0f);
                return true;
            }
            airborneCast = State == PlayerState.Air;
            CastingGuideId = SkillCastTimings.GuideId(Def.id, skill) ?? skill.id;
            CastingSkill = skill;
            CastSerial++;
            castingSlot = slot;
            castStartFrame = Time.frameCount;
            CastDuration = seconds;
            castElapsed = 0f;
            castCommand = commandLabel;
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

        bool SkillAvailable(Skill skill)
        {
            if (skill.CooldownLeft > 0f) { Say($"{skill.name} 冷却中 {skill.CooldownLeft:0.0} 秒"); return false; }
            if (RhinoRapidBuff.Active(this) && skill.id != RhinoGatling.SkillId && !rhinoRapid.CanReplaceWith(skill))
            { Say("速射生效中"); return false; }
            if (skill.activate != null && (RhinoStrikes.Busy(this) ||
                (Kit is BuckKit buck && buck.Combat && !buck.Combat.CanCastSkill))) return false;
            string reason = skill.blocked?.Invoke();
            if (reason == null) return true;
            Say(reason);
            return false;
        }

        bool CommitSkill(Skill skill, int slot)
        {
            committingSkill = true;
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
                skill.Used();
                LastSkill = skill;
                CombatEvents.Attack(this, this, DamageSource.Skill);
                return true;
            }
            finally { committingSkill = false; }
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
                vz -= Gravity * dt;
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
            string label = castCommand;
            var releaseClip = activeCast;
            bool inAir = airborneCast;
            EndWindup();
            State = inAir ? PlayerState.Air : PlayerState.Free;
            if (!SkillAvailable(skill) || !CommitSkill(skill, slot))
            {
                castCommand = null;
                CastsInterrupted++;
                return;
            }
            CompletedCastSerial = CastSerial;
            SetCommandEcho(label);
            if (releaseClip && State == PlayerState.Free)
            {
                activeCast = releaseClip;
                State = PlayerState.Cast;
                castDone = true;
                timer = 0f;
                kick = 12f;
                Frame(activeCast, Mathf.Clamp(activeCast.castReleaseFrame, 0, activeCast.FrameCount-1));
            }
            if (slot < 0 && !string.IsNullOrEmpty(label) && commandButton == 'J' && FireButtonHeld)
                ResumeSkillFire();
        }

        void ResumeSkillFire()
        {
            if (RhinoGatling.Active(this)) RhinoGatling.FireEdge(this,true);
            else if (RhinoRapidBuff.Active(this)) rhinoRapid.FireEdge(true);
            else if (Kit is BuckKit buck && buck.Combat && buck.Combat.RangedSkillId is "ts-12" or "origin-12" or "twin-uzi" or "flamethrower")
                buck.Combat.ConsumeRangedFire(true);
        }

        void EndWindup()
        {
            CastingSkill = null;
            CastDuration = castElapsed = 0f;
            CastingGuideId = null;
            activeCast = null;
            airborneCast = false;
            EndCastPresentation();
        }

        void SetCommandEcho(string label)
        {
            castCommand = label;
            commandLabelUntil = string.IsNullOrEmpty(label) ? 0f : Time.time + CommandEchoSeconds;
        }

        void CancelSkillWindup(bool announce = false)
        {
            SetCommandEcho(null);
            if (CastingSkill == null) return;
            if (announce) Say($"{CastingSkill.name} 被打断");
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
