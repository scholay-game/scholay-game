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

        readonly DirectionPress[] commandHistory = new DirectionPress[3];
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
                commandHistory[0] = commandHistory[1];
                commandHistory[1] = commandHistory[2];
                commandCount--;
            }
            commandHistory[commandCount++] = new DirectionPress { axes = pressed, at = Time.time, facing = Facing };
        }

        bool MatchesCombatDirections(string sequence)
        {
            int length = sequence.Length;
            if (length < 1 || length > commandCount || Time.time-commandHistory[commandCount-1].at > ButtonWindow) return false;
            int start = commandCount-length;
            float originFacing = commandHistory[start].facing;
            bool middle = length == 3;
            if (middle && Time.time - commandHistory[start].at > .72f) return false;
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
            if (camp != null) return camp.ResolveKnown(id);
            var equipped = Kit.Skills;
            if (equipped == null) return null;
            var commandSkill = Kit.PracticeSkill(id);
            foreach (var known in equipped)
                if (known != null && (known == commandSkill || known.id == id || known.id == commandSkill?.id)) return known;
            return null;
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
                    if (!core && growth != null && PracticeSkillBook.TryFind(Def.id, rule.id, out int bigRoute, out int bigStage) &&
                        bigRoute == SkillLoadout.OpenRoute(Def.id))
                        rule.directions=growth.Command(bigStage);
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

        internal bool TryCombatCommand(char button)
        {
            if (CastingSkill != null || TryGetComponent<RhinoMachines>(out var machine) && machine.AimingDetonation) return true;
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
            if (button=='J' && CastingSkill == null) ResumeSkillFire();
            return true;
        }

        internal void ResetCombatCommands()
        {
            commandCount=commandAxes=0;
            commandButton='\0';
            commandMove=Vector2.zero;
            sprintCommandUsed=false;
            NetworkMeleeHeld=false;
        }

        bool HoldingBuckCommand()
        {
            if (commandButton=='J') return FireButtonHeld;
            return commandButton=='K' && (keyboardEnabled
                ? Keyboard.current?.kKey.isPressed == true || Gamepad.current?.buttonNorth.isPressed == true
                : NetworkMeleeHeld);
        }
    }
}
