#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    // v = 20 + hero (主创 12-24): that hero's K, first without attack speed, then with +30%, for the two pictures one over
    // the other; for 雅美 and 热烈 (v = 30 + hero) each 速射 plain, then with 火, 冰 and 电 at level 3.
    internal sealed partial class FeelFilm
    {
        readonly object filmPace = new();
        const float PaceChains = 6f;

        IEnumerator Paces()
        {
            yield return Put(Stand + 1.3f);
            foreach (float more in new[] { 0f, .3f })
            {
                Hero.Stats.RemoveSource(filmPace);
                if (more > 0f) Hero.Stats.Add(StatMod.Pct(Stat.AttackSpeed, more), filmPace);
                yield return Again();
                yield return new WaitForSeconds(1f);
                Say($"K +{more * 100f:0}%");
                for (float t = 0f; t < PaceChains; t += Time.deltaTime)
                {
                    Hero.autoMeleePress = true;
                    if (Mathf.Abs(Hero.Body.x - Stand) > .6f && Hero.State == PlayerState.Free) Hero.Body.x = Stand;
                    yield return null;
                }
                yield return new WaitForSeconds(1f);
            }
            Hero.Stats.RemoveSource(filmPace);
        }

        IEnumerator Attributes()
        {
            yield return Put(Stand + 3.6f);
            for (int stage = 1; stage < 4; stage++)
            {
                string id = PracticeSkillBook.GuideId(Hero.Def.id, 2, stage);
                foreach (var affix in new AmmoAffix?[] { null, AmmoAffix.Fire, AmmoAffix.Ice, AmmoAffix.Shock })
                {
                    Hero.Rounds.Dev.Clear(); if (affix is { } a) Hero.Rounds.Dev[a] = 3;
                    Hero.Rounds.Reset();
                    yield return Again();
                    if (mark) mark.Status.ClearAll();
                    Learn(id, 1);
                    var skill = Hero.Kit is YamiKit yami ? yami.TestSkill(id) : Hero.Kit.PracticeSkill(id);
                    skill.ReadyAt = 0f;
                    bool cast = false;
                    for (float t = 0f; t < 4f && !(cast = Hero.UseSkillForTest(skill)); t += Time.deltaTime) yield return null;
                    Say($"{id} {(affix is { } n ? AmmoAffixes.NameOf(n) : "不带")} {cast}");
                    for (float t = 0f; t < 3f && Hero.Supply == null; t += Time.deltaTime) yield return null;
                    Hero.autoTapAssist = true; Hero.autoFire = true;
                    for (float t = 0f; t < 9f && Hero.Supply != null; t += Time.deltaTime) yield return null;
                    Hero.autoFire = false; Hero.autoTapAssist = false;
                    yield return new WaitForSeconds(1.2f);
                }
            }
            Hero.Rounds.Dev.Clear(); Hero.Rounds.Reset();
        }
    }
}
#endif
