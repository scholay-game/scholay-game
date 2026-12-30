using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    // -campaign-forms (with -campaign-hero 1, 2 or 3): on the walk through the whole campaign the hero changes in every room
    // before it is cleared, so every form is put on, left on when the scene goes, and met again behind the door.
    // 巴克 goes on in the armour he came with (it must have the health it had), is struck once a room, and has it broken
    // in every third room; then he puts on the next one that is ready. 雅美 and 热烈 take their four forms in turn.
    public sealed partial class CampaignAutopilot
    {
        static bool FormsWalk => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-campaign-forms") >= 0;
        static readonly string[] FormStages = { "core", "a", "b", "ult" };
        (int kind, int hp, int max) formKept;
        int formsWorn;

        IEnumerator WearForm(LevelDirector d, string tag, int room)
        {
            var p = d ? d.Player : null;
            if (!p || !p.IsAlive || d.Completed) yield break;
            var buck = p.Kit is BuckKit { Combat: var suit } && suit ? suit : null;
            if (!buck && p.Def.id is not ("giraffe" or "zebra")) yield break;
            if (buck)
            {
                bool fight = d.Node.kind != NodeKind.Hub;
                yield return null; yield return null;   // on him from the start, on the ladder too
                if (!p) yield break;
                if (fight && formKept.kind > 0 && p.SuitHealth != formKept) Fail($"{tag}: armour {formKept} came through the door as {p.SuitHealth}");
                bool god = Dev.God; Dev.SetGod(false);
                for (int i = 0; i < 3 && p.SuitHealth.kind == 0; i++)
                {
                    var skill = p.Kit.PracticeSkill("gorilla.fumbo.ride." + FormStages[(formsWorn + i) % 3 + 1]);
                    if (skill.CooldownLeft > 0f || !p.UseSkillForTest(skill)) continue;
                    for (float t = 0f; t < 4f && p && p.SuitHealth.kind == 0; t += Time.unscaledDeltaTime) yield return null;
                    if (!p) yield break;
                    if (p.SuitHealth.kind == 0) Fail($"{tag}: {skill.name} never came on"); else formsWorn++;
                }
                yield return new WaitForSecondsRealtime(.4f);
                if (!p) yield break;
                p.Melee();
                yield return new WaitForSecondsRealtime(.4f);
                if (!p) yield break;
                var (kind, hp, _) = p.SuitHealth;
                int own = p.Hp;
                if (kind > 0)
                {
                    ((ICombatant)p).ApplyDamage(room % 3 == 2 ? 999 : 5, new HitInfo { tick = true }, null);
                    if (p.Hp != own) Fail($"{tag}: the armour let {own - p.Hp} through to him");
                    if (room % 3 == 2 && p.SuitHealth.kind != 0) Fail($"{tag}: the armour outlived 999");
                    if (room % 3 != 2 && p.SuitHealth.hp >= hp) Fail($"{tag}: a blow took nothing off the armour");
                }
                formKept = fight ? p.SuitHealth : default;
                Dev.SetGod(god);
                log.AppendLine($"{tag} armour {kind} {hp} → {p.SuitHealth.kind} {p.SuitHealth.hp}, worn {formsWorn}");
                yield break;
            }
            string id = p.Def.id + ".fumbo.transform." + FormStages[room % 4];
            var form = p.Kit is YamiKit yami ? yami.TestSkill(id) : p.Kit.PracticeSkill(id);
            if (form == null) { Fail($"{tag}: no {id}"); yield break; }
            form.ReadyAt = 0f;
            if (!p.UseSkillForTest(form)) { log.AppendLine($"{tag} could not cast {id} (state {p.State})"); yield break; }
            for (float t = 0f; t < 5f && p && !p.Kit.Concealed; t += Time.unscaledDeltaTime) yield return null;
            if (!p) yield break;
            if (!p.Kit.Concealed) { Fail($"{tag}: {id} never changed the hero"); yield break; }
            formsWorn++;
            yield return new WaitForSecondsRealtime(.5f);
            if (p) p.Melee();
            yield return new WaitForSecondsRealtime(.4f);
            log.AppendLine($"{tag} {id}, worn {formsWorn}");
        }
    }
}
