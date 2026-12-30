#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    internal sealed partial class FormFilm
    {
        /// 伤害数字和暴击 (主创 12-25): 70–73 a hero's shots, blows, critical hits, quick fire and a burn, by the real keys, with the
        /// numbers on; 74 critical hits alone, 75 the same with the numbers off; 76 on a boss, 77 on the camp's training dummy with the numbers off, which tells all the same. Checked: the numbers add up to what the enemy lost.
        IEnumerator Numbers(int part)
        {
            void Check(bool good, string what) => Say($"{(good ? "PASS" : "FAIL")} {what}");
            float crit = Hero.Stats.Base(Stat.CritChance); bool shown = GameSettings.DamageNumbers;
            void Crits(float chance) { Hero.Stats.SetBase(Stat.CritChance, 0f); Hero.Stats.SetBase(Stat.CritChance, chance - Hero.Stats.Get(Stat.CritChance)); }   // whatever its gear gives
            bool on = part is not (75 or 77); GameSettings.ShowNumbersOnce(on);
            long told = 0; int had = 0, most = 0;
            void Mark(string what) { Say(what); told = DamageNumbers.Told; had = mark.hp; most = 0; }
            void Sum(string what)
            {
                long said = DamageNumbers.Told - told; int lost = had - mark.hp;
                Check(on ? lost > 0 && said == lost : said == 0 && lost > 0, $"{what}: lost {lost}, numbers say {said}, at most {most} up");
            }
            StartCoroutine(Watch());
            IEnumerator Watch() { while (this) { yield return null; most = Mathf.Max(most, DamageNumbers.Up); } }
            IEnumerator Shots(int n, float gap) { for (int i = 0; i < n; i++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(gap); } }
            IEnumerator Chain() { for (int i = 0; i < 4; i++) { yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.2f); } yield return new WaitForSeconds(.7f); }

            if (part == 77)
            {
                At(Stand, 1f); foreach (var e in Enemy.All.ToArray()) if (e) e.gameObject.SetActive(false);
                var post = CampTrainingDummy.Spawn(level.transform, "qa", Stand + 3f, Depth); yield return new WaitForSeconds(.6f);
                Say("the training dummy"); told = DamageNumbers.Told;
                yield return Shots(3, .5f); Crits(1f); yield return Shots(3, .8f);
                Check(DamageNumbers.Told > told, $"the dummy tells {DamageNumbers.Told - told} with the numbers off");
                Hero.Stats.SetBase(Stat.CritChance, crit); GameSettings.ShowNumbersOnce(shown); Destroy(post.gameObject);
                yield break;
            }
            if (part >= 74)
            {
                At(Stand, 1f);
                if (part == 76)
                {
                    foreach (var e in Enemy.All.ToArray()) if (e) e.gameObject.SetActive(false);
                    mark = level.SpawnBoss(Stand + 4f, Depth, "prince"); mark.maxHp = mark.hp = 10000000; markX = Stand + 4f;
                    yield return new WaitForSeconds(1.2f);
                }
                else yield return Target(Stand + 3.6f);
                Crits(1f);
                Mark("critical shots"); yield return Shots(4, .75f); Sum("critical shots");
                At(mark.X - 1.5f, 1f); yield return new WaitForSeconds(.4f);
                Mark("critical blows"); yield return Chain(); Sum("critical blows");
                Hero.Stats.SetBase(Stat.CritChance, crit); GameSettings.ShowNumbersOnce(shown);
                yield break;
            }

            string[] quick = { "rhino.ustadi.rapid.core", "gorilla.ustadi.rapid.ult", "giraffe.ustadi.rapid.core", "zebra.ustadi.rapid.core" };
            int hero = part - 70;
            yield return Target(Stand + 4f);
            Crits(0f);
            Mark("shots"); yield return Shots(3, .6f); yield return new WaitForSeconds(.5f); Sum("shots");
            Mark("charged shot"); yield return Hold(1.5f, Key.J); yield return new WaitForSeconds(1.1f); Sum("charged shot");
            if (hero == 1)
            {   // several pellets a shot
                Use("gorilla.ustadi.rapid.a"); yield return new WaitForSeconds(.8f);
                Mark("shotgun"); yield return Shots(4, .55f); yield return new WaitForSeconds(.6f); Sum("shotgun");
                ((BuckKit)Hero.Kit).Combat.CancelRangedSkill(); yield return new WaitForSeconds(.5f);
            }
            At(mark.X - 1.5f, 1f); yield return new WaitForSeconds(.4f);
            Mark("blows"); yield return Chain(); Sum("blows");
            Crits(1f);
            Mark("critical blows"); yield return Chain(); Sum("critical blows");
            At(Stand, 1f); yield return new WaitForSeconds(.4f);
            Mark("critical shots"); yield return Shots(3, .8f); Sum("critical shots");
            Crits(.25f);
            Use(quick[hero]); yield return new WaitForSeconds(1f);
            Mark("quick fire"); if (hero >= 2) yield return Shots(14, .1f); else yield return Hold(2.6f, Key.J); yield return new WaitForSeconds(1.4f); Sum("quick fire");
            if (hero == 1) ((BuckKit)Hero.Kit).Combat.CancelRangedSkill();
            Crits(0f);
            Mark("burning"); mark.Status.Apply(StatusDef.Burn, 3, Hero); yield return new WaitForSeconds(3.8f); Sum("burning");
            Mark("burning and shot at"); mark.Status.Apply(StatusDef.Burn, 5, Hero); yield return new WaitForSeconds(.3f); yield return Shots(3, .5f); yield return new WaitForSeconds(1.6f); Sum("burning and shot at");
            Hero.Stats.SetBase(Stat.CritChance, crit); GameSettings.ShowNumbersOnce(shown);
        }
    }
}
#endif
