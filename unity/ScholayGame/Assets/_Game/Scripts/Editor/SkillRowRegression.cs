// The one-row skill layout and the open route of each hero (职业与流派「局内」), without a scene:
// Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.SkillRowRegression.Run -quit
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class SkillRowRegression
    {
        public static void Run()
        {
            int failures = SkillRowCheck.Run(line => Debug.Log("[Skill row test] " + line));
            Debug.Log(failures == 0 ? "[Skill row test] STATUS OK" : "[Skill row test] STATUS FAIL " + failures);
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }
}
