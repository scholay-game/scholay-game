using System;
using UnityEngine;

namespace ScholayGame
{
    /// Every skill outside the camp trial. Play, developers included, shows the real skill row (SkillLoadout);
    /// unfinished skills are tried in the camp trial (营地试炼). Automated playtests (batch mode) keep every skill
    /// unless they pass -campaign-progression (so do the same autopilots started by tools/unity check), and a
    /// development build can ask for it with -all-skills.
    internal static class DeveloperSkillAccess
    {
        static bool Arg(string name) => Array.Exists(Environment.GetCommandLineArgs(),
            arg => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase));
        static readonly bool progression = Arg("-campaign-progression"), allSkills = Arg("-all-skills");
        internal static bool Enabled => !progression && (Application.isEditor || Debug.isDebugBuild) &&
            (Application.isBatchMode || allSkills || EditorAutopilot);
        // tools/unity check runs these autopilots in the open editor (not batch mode); give them the same skills
        // as their batch runs, or skills gated on KnowsGuide (热烈's 元素陨落 / 元素之门) never cast there
        internal static bool EditorAutopilot => Application.isEditor &&
            (LevelAutopilot.Requested || BossAutopilot.Requested || SupplyAutopilot.Requested || LabAutopilot.Requested);
        internal static bool LocalStudy => LanSession.Active ? LanWorld.DeveloperStudyRoom : Enabled;
    }
}
