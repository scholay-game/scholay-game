#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    internal sealed partial class FormFilm
    {
        /// 巴克's 速射 (主创 12-25): 50 Origin-12, 51 TS-12, 52 双乌兹, 53 美式居合. Taken out, shot standing, walking, jumping, emptied; then another
        /// gun in its place, a blow in the middle of it, a back hop. Each take logs the pictures he was drawn with.
        IEnumerator Rapid(int part)
        {
            void Check(bool good, string what) => Say($"{(good ? "PASS" : "FAIL")} {what}");
            string[] guides = { "gorilla.ustadi.rapid.a", "gorilla.ustadi.rapid.b", "gorilla.ustadi.rapid.ult", "gorilla.ustadi.rapid.core" };
            int which = part - 50; string guide = guides[which];
            var fight = ((BuckKit)Hero.Kit).Combat;
            foreach (string g in guides) Learn(g, 1); Hero.Kit.RefreshRunSkills();
            var seen = new List<string>(); string last = null; bool watching = true;
            IEnumerator Watch()
            {
                while (watching)
                {
                    yield return new WaitForEndOfFrame();
                    var body = Hero.View.GetComponentsInChildren<SpriteRenderer>().Where(s => s.enabled && s.sprite).OrderByDescending(s => s.sprite.rect.width).FirstOrDefault();
                    string now = body ? body.sprite.name.Replace("gorilla-", "").Replace("-body", "") : "nothing";
                    if (now != last) seen.Add(last = now);
                }
            }
            StartCoroutine(Watch());
            IEnumerator Take(string what, IEnumerator keys, int least, float after = .6f)
            {
                Say(what); seen.Clear(); last = null; int had = mark.hp, shots = Shot.Spawned;
                yield return keys; yield return new WaitForSeconds(after);
                if (least >= 0) Check(Shot.Spawned - shots >= least && (least == 0 || mark.hp < had), $"{what}: {Shot.Spawned - shots} rounds and pellets, took {had - mark.hp}");
                Say("drawn " + string.Join(" ", seen));
            }
            IEnumerator Out(float x, float wait = .45f) { fight.CancelRangedSkill(); At(x, 1f); yield return new WaitForSeconds(1.2f); Use(guide); yield return new WaitForSeconds(wait); }
            yield return Target(Stand + 4.6f);
            if (which == 3)
            {
                foreach (float gap in new[] { 0f, 1.5f })
                { fight.CancelRangedSkill(); At(Stand + gap, 1f); yield return new WaitForSeconds(.8f); IEnumerator Draw() { Use(guide); yield return new WaitForSeconds(.9f); } yield return Take("居合", Draw(), 4); }
                watching = false; yield break;
            }
            float all = which == 1 ? 3.8f : 2.4f;
            yield return Out(Stand);
            yield return Take("standing: J, J", Taps(2), 2);
            yield return Take("standing: J held to the last", Hold(all, Key.J), which == 2 ? 30 : 7, which == 0 ? 3.4f : 1.4f);
            Check(!fight.RangedBusy, "put away");
            yield return Out(Stand - 1f);
            yield return Take("walking: J held", Hold(which == 1 ? 1.6f : .8f, Key.D, Key.J), 3, .5f);
            yield return Take("walking back: J held", Hold(which == 1 ? 1.2f : .45f, Key.A, Key.J), 2, .5f);
            yield return Out(Stand + .6f);
            IEnumerator Jump() { yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.16f); yield return Hold(.55f, Key.J); }
            yield return Take("jumping: J held", Jump(), 1, .8f);
            yield return Out(Stand);
            Say("another gun in its place"); yield return Hold(.35f, Key.J);
            string was = guide; guide = guides[(which + 1) % 3];
            IEnumerator Swap() { Use(guide); yield return new WaitForSeconds(1f); yield return Hold(.8f, Key.J); }   // its wind-up first
            yield return Take("the other gun", Swap(), 1);
            Check(fight.RangedSkillId is { } id && id != (which == 0 ? "origin-12" : which == 1 ? "ts-12" : "twin-uzi"), $"now {fight.RangedSkillId}");
            guide = was;
            yield return Out(Stand);
            IEnumerator Struck() { yield return Keep(.3f, Key.J); Blow(false); yield return Hold(.7f, Key.J); }
            yield return Take("a blow while shooting", Struck(), 1);
            yield return Out(Stand + .5f);
            IEnumerator Hop() { yield return Hold(which == 0 ? all : .3f, Key.J); yield return Hold(.06f, Key.L); yield return new WaitForSeconds(.4f); }
            int hops = Hero.BackHops;
            yield return Take("back hop", Hop(), 1); Check(Hero.BackHops > hops, "hopped");
            watching = false;
        }

        IEnumerator Taps(int n) { for (int i = 0; i < n; i++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.5f); } }
    }
}
#endif
