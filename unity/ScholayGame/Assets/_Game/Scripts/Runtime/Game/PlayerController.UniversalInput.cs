using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    // 技能栏通用输入 (planning/0.2.0版本计划.md, M2). On the nine-slot row the six route cores answer to fixed inputs
    // and keys 1-3 cast slots 7-9 (the main route's middle A, B and ultimate):
    //   slot 1  ride / transform  空格+L: L in the air within ApexWindow of the jump's peak (a small second hop, then the
    //                             skill; the rhino's car lands under him and he drops into the seat, RhinoMachines)
    //   slot 2  summon            被动: a kill of a normal enemy may add one follower of the summon (PassiveChance, at
    //                             most MaxFollowers each; they leave with the room)
    //   slot 3  rapid             J+L
    //   slot 4  charge            长按 J: already passive (the charged shot), nothing to route
    //   slot 5  technique         长按 K: 接招, a stance after HoldMeleeSeconds with three outcomes (PlayerController.Catch)
    //   slot 6  combo             K+L
    // J, K and L still act on the press. When the other key of a chord follows within ChordWindow, the back-hop, dodge,
    // swing or ranged hold the first key started is taken back and the chord skill cast in its place. J+L (居合) may also
    // cut off the hero's own attack or cast, leaving the frozen afterimage of the back-hop cancel. A trigger whose skill
    // cannot start now leaves the keys doing what they always did, so no input is swallowed.
    // A LAN guest judges its chords on its own machine and sends them with the second key (LanWorld); the host judges
    // the jump's peak, the hold of K and the kills.
    public partial class PlayerController
    {
        // the first-pass numbers of the version plan (第六节), tunable in the developer panel (Tuning, group global)
        internal static float ChordWindow = .07f, ApexWindow = .12f, HoldMeleeSeconds = .22f, PassiveChance = .15f;
        internal const int RideSlot = 0, SummonSlot = 1, RapidSlot = 2, ChargeSlot = 3, TechniqueSlot = 4, ComboSlot = 5;
        /// Keys 1-3 cast slots 7-9.
        internal const int NumberKeys = SkillLoadout.Count - SkillLoadout.Cores;
        const float ApexHopSpeed = 3.6f;     // the small second hop before the ride or transform
        // how old an opening may be when its chord arrives (a guest's comes a little late)
        static float ChordTakeBack => Mathf.Max(.2f, ChordWindow * 2f);
        const float HoldMeterDelay = .08f;   // a K tap does not flash the bar over the head

        static readonly string[] TriggerLabels = { "空格+L", "被动", "J+L", "长按J", "长按K", "K+L" };
        // short: the hover tip gives them one line beside the route's name
        static readonly string[] TriggerHints = { "跳起后在最高点附近按 L", "击杀小怪有概率多一个随从", "J、L 一起按",
            "按住 J 蓄力，松开放出", "按住 K 接招，松开放出", "K、L 一起按" };

        /// What casts row slot i: a core's universal input, or the number key of slots 7-9.
        internal static string TriggerLabel(int slot) => slot >= 0 && slot < SkillLoadout.Cores ? TriggerLabels[slot] :
            (slot - SkillLoadout.Cores + 1).ToString();

        internal static string TriggerHint(int slot) => slot >= 0 && slot < SkillLoadout.Cores ? TriggerHints[slot] :
            "按 " + TriggerLabel(slot);

        /// Gamepad: the D-pad walks the number-key slots (7-9) and RB casts the one it points at.
        internal static int StepPadSlot(int slot, int step)
        {
            int i = Mathf.Clamp(slot - SkillLoadout.Cores, 0, NumberKeys - 1);
            return SkillLoadout.Cores + ((i + step) % NumberKeys + NumberKeys) % NumberKeys;
        }

        readonly ChordReader chords = new();
        bool jPressed, kPressed, lPressed, padChord;   // this frame's presses, sampled before anything uses them
        float openingAt = float.NegativeInfinity, openingX, openingDepth;
        float meleeHeldFrom = -1f;
        bool holdArmed, apexCued, airTrigger;
        int lanChord = -1;

        internal int ChordCasts { get; private set; }
        internal int ApexCasts { get; private set; }
        /// How often the 空格+L cue (a flash and a tone as the window opens) went off.
        internal int ApexCues { get; private set; }
        internal int HoldCasts { get; private set; }
        internal int FollowersAdded { get; private set; }
        /// The skill being committed came from 空格+L (also after a wind-up): the rhino's car lands under him.
        internal bool ApexTrigger => airTrigger;

        /// The rhino's 空格+L brought the car under him: the jump ends where he is, and he drops into the seat.
        internal void EndJumpForSeat()
        {
            if (!IsAlive) return;
            body.height = 0f;
            vz = airVx = hover = 0f;
            ResetAirMelee(false);
            if (State == PlayerState.Air) State = PlayerState.Free;
        }

        /// The nine-slot row is up (camp trial, solo campaign, a co-op run); the old item pages keep keys 1-0.
        bool UsesUniversalInputs => CampSkillBar != null || UsesRunSkills;
        /// Chords, the jump's peak and the held K come from a player's keys; a solo companion's AI presses its slots itself.
        bool ReadsUniversalInputs => Companion == null && UsesUniversalInputs;

        /// The skill on row slot i, or null (an empty or unlearned slot).
        Skill RowSkill(int slot)
        {
            var bar = CampSkillBar;
            if (bar != null) return bar.At(slot)?.skill;
            var list = Kit?.Skills;
            return UsesRunSkills && list != null && slot >= 0 && slot < list.Count ? list[slot] : null;
        }

        /// The trigger's skill could start now: learned, active, available (cooldown, a running 速射 ...), and the hero
        /// free (after taking back a fresh opening). air: casting in the air (空格+L). cut: the hero's own attack or cast
        /// may be cut off. A trigger that is not ready leaves its keys alone.
        bool TriggerReady(int slot, bool air = false, bool cut = false)
        {
            var skill = RowSkill(slot);
            if (skill == null || skill.passive || !IsAlive || Hp <= 0 || committingSkill || Stats.Has(ActorFlag.Frozen) ||
                RunSkillLevel(SkillCastTimings.GuideId(Def.id, skill)) <= 0 || !SkillAvailable(skill, quiet: true)) return false;
            if (air) return State == PlayerState.Air && CastingSkill == null && !RhinoMachines.RideBusy(this);
            if (CastingSkill != null) return cut;
            if (State == PlayerState.Free || State == PlayerState.Attack && seqIndex >= 1) return true;
            bool fresh = Time.time - openingAt <= ChordTakeBack;
            if (fresh && (State == PlayerState.Air && backHopping || State == PlayerState.Dodge)) return true;
            return (fresh || cut) && State is PlayerState.Melee or PlayerState.Punch ||
                cut && State is PlayerState.Attack or PlayerState.Cast;
        }

        /// Undo what the first key of a chord started a moment ago; cutting, also end the hero's own attack or cast.
        void TakeBackOpening(bool cut)
        {
            bool fresh = Time.time - openingAt <= ChordTakeBack;
            openingAt = float.NegativeInfinity;
            if (fresh && State == PlayerState.Air && backHopping)
            {
                body.x = openingX; body.height = 0f;
                vz = airVx = hover = 0f;
                ResetAirMelee(false);
                State = PlayerState.Free;
            }
            else if (fresh && State == PlayerState.Dodge)
            {
                body.x = openingX; body.depth = openingDepth;
                timer = 0f;
                State = PlayerState.Free;
            }
            else if ((fresh || cut) && State is PlayerState.Melee or PlayerState.Punch || cut && State is PlayerState.Attack or PlayerState.Cast)
            {
                GhostFade.CancelAfterimage(view);
                if (CastingSkill != null) CancelSkillWindup();
                seqIndex = -1;
                meleeQueued = punchQueued = false;
                State = PlayerState.Free;
            }
        }

        bool NearApex => Mathf.Abs(hover > 0f ? pausedVz : vz) <= Gravity * ApexWindow;
        /// In a jump (not the back-hop) and inside the 空格+L window.
        internal bool AtJumpPeak => State == PlayerState.Air && !backHopping && NearApex;

        // Holding K already means something: 连点辅助 repeating a melee buff, a stance taking K taps, Buck's K command
        // held down, a rhino strike or Buck's skill swing or heavy armour reading K, Yami's form, aim or move sequence,
        // Relie aiming a spell, or the rhino seated in (or aiming) his car.
        bool HoldMeleeClaimed =>
            TapAssist && (Kit is YamiKit yami && yami.Practice && yami.Practice.MeleeBuffActive ||
                          Kit is WizardKit wizard && wizard.Practice && wizard.Practice.MeleeBuffActive) ||
            TryGetComponent<ComboStance>(out var stance) && stance.SupplyActive || commandButton == 'K' || RhinoStrikes.Busy(this) ||
            Kit is BuckKit buck && buck.Combat && (buck.Combat.MeleeActive || buck.Combat.FumboArmor != null) ||
            Kit is YamiKit archer && archer.Practice && archer.Practice.OccupiesControls ||
            Kit is WizardKit caster && caster.Practice && caster.Practice.OccupiesControls ||
            RhinoMachines.HidesActor(this) || TryGetComponent<RhinoMachines>(out var machines) && machines.AimingDetonation;

        bool HoldMeleeShown => meleeHeldFrom >= 0f && Time.time - meleeHeldFrom >= HoldMeterDelay && RowSkill(TechniqueSlot) != null &&
            !HoldMeleeClaimed;
        float HoldMeleeProgress => Mathf.Clamp01((Time.time - meleeHeldFrom) / HoldMeleeSeconds);

        /// Before anything acts on this frame's presses: note J, K and L going down (LB on a gamepad makes J and K chords).
        void SampleUniversalKeys(bool hop)
        {
            var kb = keyboardEnabled ? Keyboard.current : null;
            var gp = keyboardEnabled ? Gamepad.current : null;
            jPressed = autoFirePress || kb?.jKey.wasPressedThisFrame == true ||
                gp?.buttonWest.wasPressedThisFrame == true || gp?.rightTrigger.wasPressedThisFrame == true;
            kPressed = autoMeleePress || kb?.kKey.wasPressedThisFrame == true || gp?.buttonNorth.wasPressedThisFrame == true;
            lPressed = hop || autoBackHopPress || autoDodgePress;
            padChord = gp?.leftShoulder.isPressed == true;
        }

        /// LAN host: a guest's J+L or K+L, judged on its machine. False when the skill cannot start, and the second key
        /// then acts as usual.
        internal bool QueueLanChord(int slot)
        {
            if (slot != RapidSlot && slot != ComboSlot || !ReadsUniversalInputs || !TriggerReady(slot, cut: slot == RapidSlot)) return false;
            lanChord = slot;
            autoBackHopPress = autoDodgePress = autoMeleePress = false;   // a first key that has not acted yet does not act
            lanHopDirection = null;
            return true;
        }

        /// Turns this frame's presses into a row slot (a chord, L at the jump's peak, letting go of a held K) and clears
        /// the presses the trigger used. Returns the slot to press, or -1.
        int ResolveUniversalInputs(ref bool melee, ref bool hop)
        {
            if (!ReadsUniversalInputs)
            {
                meleeHeldFrom = -1f; holdArmed = false; lanChord = -1;
                catchFrom = -1f; catchCharge = 0; counterPending = false;
                return -1;
            }
            float now = Time.time;
            if (counterPending)
            {   // 精准接招: the counter on the frame after the catch
                counterPending = false;
                if (TriggerReady(TechniqueSlot, cut: true))
                {
                    TakeBackOpening(true);
                    melee = false;
                    HoldCasts++;
                    ArmCatchBonus(CatchResult.Precise, 0);
                    return TechniqueSlot;
                }
            }
            int slot = -1;
            if (lanChord >= 0) { slot = lanChord; lanChord = -1; }
            else if (LanSeat < 0 || !LanSession.InGame)
            {
                int chord = chords.Read(now, jPressed, kPressed, lPressed, padChord);
                if (chord >= 0 && TriggerReady(chord, cut: chord == RapidSlot)) slot = chord;
            }
            if (slot >= 0)
            {
                TakeBackOpening(slot == RapidSlot);
                melee = hop = false;
                DropCatch();
                ChordCasts++;
                return slot;
            }
            if (hop && State == PlayerState.Air && !backHopping && NearApex && TriggerReady(RideSlot, air: true))
            {
                hop = false;
                hover = 0f; vz = ApexHopSpeed;
                airTrigger = true;
                ApexCasts++;
                return RideSlot;
            }
            if (kPressed)
            {
                if (InCatchStance) DropCatch();
                meleeHeldFrom = now; holdArmed = false;
            }
            if (meleeHeldFrom >= 0f)
            {
                bool held = MeleeButtonHeld;
                if (held && !holdArmed && now - meleeHeldFrom >= HoldMeleeSeconds)
                {
                    if (HoldMeleeClaimed || RowSkill(TechniqueSlot) == null) meleeHeldFrom = -1f;
                    else
                    {
                        holdArmed = true;
                        // 接招: the stance only when the core could start (a core on cooldown keeps the old hold)
                        if (TriggerReady(TechniqueSlot, cut: true)) BeginCatch();
                        GameAudio.Action(GameAudio.Cue.ChargeReady, body.x, 1.15f);
                    }
                }
                else if (!held)
                {
                    bool armed = holdArmed, stance = InCatchStance;
                    int charge = catchCharge;
                    meleeHeldFrom = -1f; holdArmed = false;
                    catchFrom = -1f; catchCharge = 0;
                    if (armed && !HoldMeleeClaimed && TriggerReady(TechniqueSlot, cut: true))
                    {
                        TakeBackOpening(true);
                        melee = false;
                        HoldCasts++;
                        ArmCatchBonus(stance && charge > 0 ? CatchResult.Tanked : CatchResult.Plain, charge);
                        return TechniqueSlot;
                    }
                }
            }
            if (hop || melee) { openingAt = now; openingX = body.x; openingDepth = body.depth; }
            return -1;
        }

        /// Every frame after the presses: the cue for the jump's peak, and the 接招 stance ending when something took
        /// the hero.
        void TickUniversalInputs()
        {
            HookPassiveFollowers();
            CheckCatchStance();
            if (!UsesUniversalInputs) return;
            if (State != PlayerState.Air || backHopping || !ReadsUniversalInputs) apexCued = false;
            else if (!apexCued && NearApex && TriggerReady(RideSlot, air: true))
            {
                apexCued = true;
                ApexCues++;
                flash = Mathf.Max(flash, .05f);
                GameAudio.Action(GameAudio.Cue.ChargeReady, body.x, 1.35f);
            }
        }

        // ------------------------------------------------------------------ 被动: kills may add a follower
        /// At most this many of the passive's followers per hero; they leave with the room (each room is a new scene).
        internal const int MaxFollowers = 3;
        static int passiveHookedAt = -1;

        /// Automated playtests keep their kills deterministic (a summon joining in would change hit counts): the
        /// passive stays off in batch runs and tools/unity checks unless a check turns it on. Probes that keep the real
        /// growth (not DeveloperSkillAccess.EditorAutopilot, e.g. runskill) mute it with PassiveOffInProbe.
        internal static bool PassiveInAutopilot, PassiveOffInProbe;
        static bool PassiveMuted => !PassiveInAutopilot &&
            (PassiveOffInProbe || Application.isBatchMode || DeveloperSkillAccess.EditorAutopilot);

        // CombatEvents is cleared when a run starts; hook again after each clear.
        static void HookPassiveFollowers()
        {
            if (passiveHookedAt == CombatEvents.Clears) return;
            passiveHookedAt = CombatEvents.Clears;
            CombatEvents.Killed -= PassiveKill;
            CombatEvents.Killed += PassiveKill;
        }

        // A kill of a normal enemy (grunts are drawn at MobScale, elites larger) by the hero or its summons.
        static void PassiveKill(HitEvent e)
        {
            if (e.owner is not PlayerController p || !p || e.target is not Enemy enemy || enemy.isBoss ||
                enemy.visualScale >= Enemy.EliteScale || LanSession.Active && !LanSession.IsHost || !p.UsesUniversalInputs || PassiveMuted) return;
            if (Random.value < PassiveChance) p.AddFollower(enemy);
        }

        /// The passive's followers still on the field.
        internal int Followers => Kit?.Followers ?? 0;
        /// Automated checks: send the followers away (in play they leave with the room).
        internal void ClearFollowers() => Kit?.ClearFollowers();

        /// 被动「多一个随从」: one more follower of the summon core from a kill of `victim`, where it fell. Needs the core
        /// learned and fewer than MaxFollowers out; the summon core's own cooldown is not touched. Automated tests call
        /// it without the chance roll.
        internal bool AddFollower(Enemy victim)
        {
            var skill = RowSkill(SummonSlot);
            if (skill == null || !IsAlive || Kit == null || RunSkillLevel(SkillCastTimings.GuideId(Def.id, skill)) <= 0 ||
                Kit.Followers >= MaxFollowers || !Kit.AddFollower(victim)) return false;
            FollowersAdded++;
            Say($"{skill.name} · 多一个随从（{Kit.Followers}/{MaxFollowers}）");
            return true;
        }
    }

    /// J+L and K+L: the second key within PlayerController.ChordWindow of the first, or J / K with LB held on a gamepad.
    /// Returns the chord's row slot once and forgets the presses, or -1 and remembers them.
    internal sealed class ChordReader
    {
        float j = float.NegativeInfinity, k = float.NegativeInfinity, l = float.NegativeInfinity;

        internal int Read(float now, bool jDown, bool kDown, bool lDown, bool padChord)
        {
            float w = PlayerController.ChordWindow;
            bool jl = jDown && (lDown || padChord || now - l <= w) || lDown && now - j <= w;
            bool kl = kDown && (lDown || padChord || now - l <= w) || lDown && now - k <= w;
            int chord = jl && kl ? (kDown || k >= j ? PlayerController.ComboSlot : PlayerController.RapidSlot) :
                jl ? PlayerController.RapidSlot : kl ? PlayerController.ComboSlot : -1;
            if (chord >= 0) j = k = l = float.NegativeInfinity;
            else
            {
                if (jDown) j = now;
                if (kDown) k = now;
                if (lDown) l = now;
            }
            return chord;
        }
    }
}
