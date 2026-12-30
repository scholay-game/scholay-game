using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    public partial class PlayerController
    {
        // Each sample contains only newly pressed axes. A diagonal pressed in one sample is one step,
        // while pressing forward over an older held down input is a distinct second step.
        struct DirectionPress
        {
            internal int axes;
            internal float at, facing;
            internal bool Matches(char direction, float originFacing)
            {
                int bit = direction switch {
                    'U' => 1, 'D' => 2, 'F' => originFacing > 0 ? 4 : 8,
                    'B' => originFacing > 0 ? 8 : 4, _ => 0
                };
                return (axes & bit) != 0;
            }
        }

        readonly DirectionPress[] commandHistory = new DirectionPress[SkillCommandCatalog.MaxDirections];
        int commandCount, commandAxes;
        Vector2 commandMove;
        char commandButton;
        bool sprintCommandUsed;
        internal bool NetworkMeleeHeld { get; set; }
        const float DirectionWindow = .43f, ButtonWindow = .34f;

        internal static int CombatDirectionMask(Vector2 movement, int previous)
        {
            // An analog stick must come close to neutral before another press in the same direction.
            float Threshold(int bit) => (previous & bit) != 0 ? .23f : .45f;
            return (movement.y > Threshold(1) ? 1 : movement.y < -Threshold(2) ? 2 : 0) |
                   (movement.x > Threshold(4) ? 4 : movement.x < -Threshold(8) ? 8 : 0);
        }

        internal void SampleCombatDirections(Vector2 movement)
        {
            if (Companion != null || !IsAlive) return;
            commandMove = movement;
            int axes = CombatDirectionMask(movement,commandAxes);
            int pressed = axes & ~commandAxes;
            commandAxes = axes;
            if (CastingSkill != null || TryGetComponent<RhinoMachines>(out var machine) && machine.AimingDetonation)
            {
                commandCount=0;
                return;
            }
            if (Mathf.Abs(movement.x) < .45f || movement.x*Facing < 0f) sprintCommandUsed = false;
            if (pressed == 0) return;
            if (commandCount > 0 && Time.time - commandHistory[commandCount-1].at > DirectionWindow) commandCount = 0;
            if (commandCount == commandHistory.Length)
            {
                System.Array.Copy(commandHistory, 1, commandHistory, 0, commandHistory.Length - 1);
                commandCount--;
            }
            commandHistory[commandCount++] = new DirectionPress { axes = pressed, at = Time.time, facing = Facing };
        }

        /// 触屏 (TouchMotion): the thumb's motion comes whole, with the button it ends on, and takes the place of the keys' presses.
        internal void TakeTouchMotion(Vector2 movement, int motion)
        {
            if (Companion != null || !IsAlive) return;
            commandMove = movement;
            commandCount = commandAxes = 0;
            if (Mathf.Abs(movement.x) < .45f || movement.x*Facing < 0f) sprintCommandUsed = false;
            if (motion == 0 || CastingSkill != null || TryGetComponent<RhinoMachines>(out var machine) && machine.AimingDetonation) return;
            foreach (char way in TouchMotion.Unpack(motion, out float faced))
                commandHistory[commandCount++] = new DirectionPress { at = Time.time, facing = faced,
                    axes = way switch { 'U' => 1, 'D' => 2, 'F' => faced > 0f ? 4 : 8, _ => faced > 0f ? 8 : 4 } };
        }

        bool MatchesCombatDirections(string sequence)
        {
            int length = sequence.Length;
            if (length < 1 || length > commandCount || Time.time-commandHistory[commandCount-1].at > ButtonWindow) return false;
            int start = commandCount-length;
            float originFacing = commandHistory[start].facing;
            bool middle = length >= 3;
            if (middle && Time.time - commandHistory[start].at > .72f + (length - 3) * .3f) return false;   // a recorded one may have four
            for (int i = 0; i < length; i++)
            {
                var press = commandHistory[start+i];
                // A newly pressed diagonal has no definite first axis. It cannot stand in for a deliberate middle-skill step.
                if (middle && (press.axes & (press.axes - 1)) != 0) return false;
                if (!press.Matches(sequence[i],originFacing)) return false;
            }
            return true;
        }

        Skill EquippedCommandSkill(string id)
        {
            if (Kit == null) return null;
            var camp = CampSkillBar;
            if (camp != null) return camp.ResolveKnown(id) ?? Kit.OffRowSkill(id);   // 第 9 招起: not on the row, still 搓 out
            var equipped = Kit.Skills;
            if (equipped == null) return Kit.OffRowSkill(id);
            var commandSkill = Kit.PracticeSkill(id);
            foreach (var known in equipped)
                if (known != null && (known == commandSkill || known.id == id || known.id == commandSkill?.id)) return known;
            return Kit.OffRowSkill(id);   // 第 9 招起 (a co-op seat on the host comes this way, with no camp bar)
        }

        internal Skill FindCombatCommand(char button, out bool chosenSprint) =>
            FindCombatCommand(button, out chosenSprint, out _);

        Skill FindCombatCommand(char button, out bool chosenSprint, out string directions)
        {
            chosenSprint=false;
            directions=null;
            // the main branch's A, B and ultimate answer only to 搓招 (no number keys since 2026-12-11), always on and
            // with the player's own choice from the 技能板 (RunSkillGrowth.Command); the cores' 搓招 stay behind the setting
            if (Companion != null || Def == null || !IsAlive) return null;
            bool coreCombos = GameSettings.ComboCommands;
            var growth = RunGrowth;
            bool sprint = coreCombos && button=='K' && !sprintCommandUsed && Def.id=="gorilla" && State==PlayerState.Free &&
                          moveTime>=RunDelay && commandMove.x*Facing>.45f;
            if (commandCount == 0 && !sprint) return null;
            var rules = SkillCommandCatalog.ForHero(Def.id);
            int priority=0;
            Skill chosen=null;
            if (rules != null)
            {
                for (int i=0; i<rules.Count; i++)
                {
                    var rule=rules[i];
                    bool core=rule.id.EndsWith(".core");
                    if (core && !coreCombos) continue;
                    // 5e: a middle move or ultimate answers to its slot's 搓招 (or its own off the row), button and all
                    if (!core && PracticeSkillBook.TryFind(Def.id, rule.id, out int bigRoute, out int bigStage))
                    {
                        string motion = CommandMotionOf(growth, bigRoute, bigStage, rule.id);
                        if (motion.Length < 2) continue;
                        rule.directions = motion.Substring(0, motion.Length - 1);
                        rule.button = motion[motion.Length - 1];
                    }
                    if (rule.button!=button || rule.directions.Length==0 || rule.directions.Length<=priority) continue;
                    bool exact=MatchesCombatDirections(rule.directions);
                    bool alias=!exact && sprint && rule.id=="gorilla.tajriba.technique.core" && rule.directions=="FF";
                    if (!exact && !alias) continue;
                    var candidate=EquippedCommandSkill(rule.id);
                    if (candidate == null || candidate.passive) continue;
                    priority=rule.directions.Length;
                    chosen=candidate;
                    chosenSprint=alias;
                    directions=rule.directions;
                }
            }
            return chosen;
        }

        /// The 搓招 (directions + button) a middle move or ultimate answers to: in a run RunSkillGrowth.Motion; in the camp
        /// trial (no run growth) its quick key's default, or its own off the row.
        string CommandMotionOf(RunSkillGrowth growth, int route, int stage, string id)
        {
            if (growth != null) return growth.Motion(route, stage);
            int slot = SkillLoadout.SlotOf(Def.id, route, stage, SkillLoadout.PracticeRoute(Def.id), null);
            if (LanSession.InGame && LanSeat != LanSession.LocalSeat)   // another machine's hero: its recording is not here
                return slot >= SkillLoadout.Cores ? SkillCommandCatalog.SlotDefaults[slot - SkillLoadout.Cores] : SkillCommandCatalog.Own(id);
            return slot >= SkillLoadout.Cores ? SlotCommands.Of(Def.id, slot - SkillLoadout.Cores) : SlotCommands.OffRow(Def.id, SkillCommandCatalog.Own(id));
        }

        /// For the checks: the move `directions` + `button` casts for this hero now, or null.
        internal string CommandSkillOf(string directions, char button)
        {
            TakeTouchMotion(commandMove, TouchMotion.Pack(directions, Facing));
            string id = FindCombatCommand(button, out _)?.id;
            commandCount = 0;
            return id;
        }

        internal bool TryCombatCommand(char button)
        {
            if (CastingSkill != null || TryGetComponent<RhinoMachines>(out var machine) && machine.AimingDetonation) return true;
            if (Kit is WizardKit beast && beast.Practice && beast.Practice.Gallops) return false;   // 木之灵 runs and holds J or K: no 搓招 in that
            if (OnSaddle) return false;   // no 搓招 on a friend's back: J shoots, K is the mount's
            Skill chosen=FindCombatCommand(button,out bool chosenSprint,out string directions);
            // 前 and 后 were read against the way he faced at the first press (MatchesCombatDirections); the arrows over
            // his head show them that way round on screen
            float origin=!chosenSprint && directions!=null && directions.Length<=commandCount ? commandHistory[commandCount-directions.Length].facing : Facing;
            commandCount=0;
            if (chosen == null) return false;
            string label=chosenSprint ? "冲刺 + " + button : SkillCommandCatalog.Format(directions,button," ");
            if (!UseResolvedSkill(chosen,-1,label,CommandMotion(label,origin)))
                return RhinoRapidBuff.Active(this) && (rhinoRapid.IsUsing(chosen) || rhinoRapid.CanReplaceWith(chosen));
            commandButton=button;
            if (chosenSprint) sprintCommandUsed=true;
            if (button=='J' && !FireButtonHeld && CastingSkill == null) ResumeSkillFire();   // held: UseResolvedSkill has done it
            return true;
        }

        internal void ResetCombatCommands()
        {
            commandCount=commandAxes=0;
            commandButton='\0';
            commandMove=Vector2.zero;
            sprintCommandUsed=false;
            NetworkMeleeHeld=false;
            NetworkHopHeld=false;
        }

        bool HoldingBuckCommand()
        {
            if (commandButton=='J') return FireButtonHeld;
            return commandButton=='K' && (keyboardEnabled
                ? KeyBinds.Held(GameKey.Melee)
                : NetworkMeleeHeld);
        }
    }
}
