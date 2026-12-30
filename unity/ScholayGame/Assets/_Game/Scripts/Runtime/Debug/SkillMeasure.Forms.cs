#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace ScholayGame
{
    public sealed partial class SkillMeasure
    {
        /// giraffe:forms (or forms1-forms3, one form): ten seconds in each of 雅美's forms against enemies that stand still, for every
        /// way of playing it. One [FormDamage] line a way: a second's damage, hits, and how long the nearest one stood frozen.
        /// The white giraffe's holds only work at the gallop.
        /// k: 0 none, 1 K pressed again and again, 2 K held (let go for a moment when the wave is spent), 3 J pressed again and again,
        /// 4 J held until the volley is full, 5 the two in turn. runs: back and forth through them, else on the spot.
        static readonly (int form, string name, int keys, bool runs, float far)[] FormWays =
        {
            (1, "站着连按 K", 1, false, 1.2f), (1, "长按 K", 2, false, 1.2f), (1, "站着点按 J", 3, false, 3f), (1, "长按 J", 4, false, 3f),
            (2, "站着连按 K", 1, false, 1.2f), (2, "长按 K", 2, false, 1.2f), (2, "站着点按 J", 3, false, 3f), (2, "长按 J", 4, false, 3f),
            (3, "站着连按 K", 1, false, 1.2f), (3, "站着点按 J", 3, false, 3f), (3, "跑着不按", 0, true, 1.2f), (3, "跑着长按 K", 2, true, 1.2f), (3, "跑着长按 J", 4, true, 1.2f), (3, "跑着 J K 轮着来", 5, true, 1.2f),
        };

        IEnumerator Forms(string mode)
        {
            int only = mode.Length > 5 ? mode[5] - '0' : 0;
            foreach (var way in FormWays)
            {
                if (only > 0 && way.form != only) continue;
                foreach (int n in new[] { 1, 3 })
                {
                    yield return Setup(way.far, n);
                    var forms = (Hero.Kit as YamiKit)?.Practice;
                    if (!forms) yield break;
                    typeof(YamiPracticeCombat).GetMethod("BeginForm", Any).Invoke(forms, new object[] { way.form });
                    forms.ExpireForm(12f); string name = forms.FormName; Time.timeScale = 4f;
                    yield return new WaitForSeconds(.4f);
                    long before = Hp(); hits = 0; CombatEvents.Hit += Count;
                    float from = Time.time, turn = 0f, side = 1f, frozen = 0f, held = 0f; bool j = false, k = false;
                    while (Time.time < from + 10f)
                    {
                        float t = Time.time - from;
                        if (way.keys == 1 && Time.time > turn) { Hero.autoMeleePress = true; turn = Time.time + .1f; }
                        if (way.keys == 3 && Time.time > turn) { j = !j; turn = Time.time + .1f; }
                        if (way.keys is 2 or 4 or 5)
                        {   // held as long as it does something, let go for a moment, and again
                            bool wave = way.keys == 2 || way.keys == 5 && (int)(t / 2.8f) % 2 == 0;
                            float most = way.form == 3 ? way.keys == 5 ? 2.65f : 99f : wave ? .6f : 1f;
                            held += Time.deltaTime; bool on = held < most; if (held > most + .15f) held = 0f;
                            if (wave && on && !k) Hero.autoMeleePress = true;
                            k = wave && on; j = !wave && on;
                        }
                        Hero.autoFire = j; Hero.autoMeleeHeld = k;
                        if (way.runs)
                        {
                            if ((Hero.X - (stand + way.far)) * side > 3f) { side = -side; turn = Time.time; }
                            Hero.autoMove = Time.time < turn ? Vector2.zero : new Vector2(side, 0f);
                        }
                        else if (Mathf.Abs(Hero.Body.x - stand) > .3f) Hero.Body.x = stand;
                        if (foes[0].foe && foes[0].foe.Frozen) frozen += Time.deltaTime;
                        yield return null;
                    }
                    Hero.autoFire = Hero.autoMeleeHeld = false; Hero.autoMove = Vector2.zero;
                    yield return new WaitForSeconds(.7f);   // what is still in the air
                    CombatEvents.Hit -= Count; Time.timeScale = 2f;
                    Debug.Log($"[FormDamage]\t{name}\t{way.name}\t{n} 只\t离 {way.far}\t每秒 {(before - Hp()) / 10f:0.0}\t{hits} 下\t冻住 {frozen:0.0} 秒");
                    forms.ExpireForm(); yield return new WaitForSeconds(.3f);
                }
            }
        }
    }
}
#endif
