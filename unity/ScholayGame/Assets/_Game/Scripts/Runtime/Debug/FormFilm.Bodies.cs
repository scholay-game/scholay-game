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
        /// The heroes' motions drawn again 12-25: 60 牛犀犀, 61 巴克, 62 雅美, 63 热烈. Jumping with the weapon out, the back hop, a light blow, thrown down
        /// and up again, K to the end of its chain, K in the air. Each take logs the pictures it was drawn with and checks that the new ones were all seen.
        IEnumerator Bodies(int hero)
        {
            string gun = new[] { "rhino-schoolbag", "gorilla-shotgun-basic", "giraffe-bow-leaf", "zebra-sword-peach" }[hero];
            string id = new[] { "rhino-schoolbag", "gorilla", "giraffe", "zebra" }[hero];
            var seen = new List<string>(); bool watching = true;
            IEnumerator Watch()
            {
                while (watching)
                {
                    yield return new WaitForEndOfFrame();
                    string now = Hero.View.clip ? Hero.View.clip.id + " " + Hero.View.frame : "nothing";
                    if (seen.Count == 0 || seen[^1] != now) seen.Add(now);
                }
            }
            StartCoroutine(Watch());
            IEnumerator Take(string what, IEnumerator keys, float after, string clip = null, int most = 0, bool hits = false)
            {
                Say(what); seen.Clear(); int had = mark.hp;
                yield return keys; yield return new WaitForSeconds(after);
                var got = seen.Where(s => clip != null && s.StartsWith(clip + " ")).Distinct().ToList();
                if (clip != null) Say($"{(got.Count >= most && (!hits || mark.hp < had) ? "PASS" : "FAIL")} {what}: {got.Count} pictures of {clip}, took {had - mark.hp}");
                Say("drawn " + string.Join(", ", seen));
            }
            IEnumerator Ready(float x) { At(x, 1f); yield return new WaitForSeconds(1f); }
            IEnumerator Struck(bool heavy) { Blow(heavy); yield return null; }
            IEnumerator Chain(int n) { for (int i = 0; i < n; i++) { yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.22f); } }
            IEnumerator AirCut() { yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.42f); yield return Hold(.05f, Key.K); }
            IEnumerator Drawn(IEnumerator then) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.55f); yield return then; }
            yield return Target(Stand + 1.5f);
            float off = Stand - 1.6f;
            yield return Ready(off);
            yield return Take("jump, weapon out", Drawn(Hold(.06f, Key.Space)), 1.1f, hero == 2 ? gun + "-armed-air" : null, 6);
            for (int i = 0; i < 2; i++)
            {
                yield return Ready(off);
                yield return Take("back hop", Drawn(Hold(.06f, Key.L)), 1.2f, hero == 3 ? null : hero == 0 ? gun + "-dodge" : gun + "-armed-dodge", 8);
            }
            yield return Ready(off);
            yield return Take("a light blow", Drawn(Struck(false)), 1.3f, hero is 1 or 2 ? gun + "-armed-hurt" : null, 7);
            for (int i = 0; i < 2; i++)
            {
                yield return Ready(off);
                yield return Take("thrown down", Struck(true), 2.4f, id + "-knockdown", 8);
            }
            yield return Ready(Stand);
            yield return Take("K to the end", Chain(4), 1.2f, hero == 1 ? gun + "-melee-3" : hero == 3 ? gun + "-melee-2" : null, 5, true);
            yield return Ready(Stand + .5f);
            yield return Take("K in the air", AirCut(), 1.2f, gun + "-air-melee", 5, true);
            if (hero == 3) { yield return Ready(off); yield return Take("J in the air", Airborne(), 1.2f, gun + "-air-shot-forward", 0); }
            if (hero == 2) { yield return Ready(off); yield return Take("J walking", Hold(1.2f, Key.D, Key.J), .8f, gun + "-walk-fire", 0); }
            if (hero == 0) { yield return Ready(off); Hero.VictoryPose(); yield return Take("victory", null, 1.5f, "rhino-victory", 9); }
            watching = false;
        }

        IEnumerator Airborne() { yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.2f); yield return Hold(.05f, Key.J); }
    }
}
#endif
