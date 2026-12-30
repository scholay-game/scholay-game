#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    internal sealed partial class FormFilm
    {
        /// Her own arrows (48) with their particles: J once, again and again, walking, to the left, from the air, held; every blow tells what it took.
        IEnumerator Arrows()
        {
            Learn("giraffe.ustadi.charge.core", 1); Hero.Kit.RefreshRunSkills();
            yield return Target(Stand + 5f);
            IEnumerator Take(string what, IEnumerator keys, int least)
            {
                Say(what); int had = mark.hp, shots = Hero.ShotsFired; yield return keys; yield return new WaitForSeconds(.9f);
                Say($"{(Hero.ShotsFired - shots >= least && mark.hp < had ? "PASS" : "FAIL")} {what}: {Hero.ShotsFired - shots} arrows, took {had - mark.hp}");
            }
            IEnumerator Often() { for (int i = 0; i < 5; i++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.3f); } }
            IEnumerator Jumped() { yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.28f); yield return Hold(.06f, Key.J); }
            yield return Face(4.5f); yield return Take("J", Hold(.05f, Key.J), 1);
            yield return Take("J J J J J", Often(), 4);
            yield return Face(4.5f); yield return Take("J held", Hold(1.5f, Key.J), 1);
            yield return Face(3.6f); yield return Take("jump J", Jumped(), 1);
            At(Stand + 9.5f, -1f); yield return new WaitForSeconds(.4f); yield return Take("J to the left", Often(), 4);
            yield return Take("J held, to the left", Hold(1.5f, Key.J), 1);
        }

        /// 雅美 as 白鹤镖客 (46) and as 螳螂忍者 (47), through every key of her own: walking, K once, the chain, J once, again and
        /// again, walking and held, a jump, its K and J, K held and let go, the dodges, a blow, a knockdown, 空格+L and out of it in the
        /// form she had, a friend beside her pressing F (nothing), her time running out.
        IEnumerator TwoLegs(int form)
        {
            void Check(bool good, string what) => Say($"{(good ? "PASS" : "FAIL")} {what}");
            var kit = (YamiKit)Hero.Kit; string who = form == 1 ? "yami-crane-" : "yami-mantis-";
            SpriteRenderer Body() => FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).FirstOrDefault(s => s.enabled && s.sprite && s.sprite.name.StartsWith(who));
            string Shown() => Body() ? Body().sprite.name : "nothing";
            string Herself() => string.Join(" ", Hero.View.GetComponentsInChildren<SpriteRenderer>(true).Where(LanWorld.Seen).Select(s => $"{s.name}:{s.sprite.name}"));
            bool HeroSeen() => Herself().Length > 0;
            foreach (string core in new[] { "ustadi.charge", "tajriba.technique" }) Learn($"giraffe.{core}.core", 1);
            Learn(PracticeSkillBook.GuideId("giraffe", 0, 0), 1); Hero.Kit.RefreshRunSkills();
            yield return Target(Stand + 5f);
            Use(PracticeSkillBook.GuideId("giraffe", 0, form)); yield return new WaitForSeconds(2f); Lasts(90f);
            Check(Hero.Kit.Concealed && Body() && !HeroSeen(), $"changed: {Shown()}, herself drawn: {Herself()}");
            At(Stand - 1f, 1f); yield return new WaitForSeconds(1.2f);
            Say("walk"); yield return Hold(1.3f, Key.D); yield return new WaitForSeconds(.2f); yield return Hold(1.3f, Key.A); yield return new WaitForSeconds(.3f);
            Say("K"); yield return Face(1.4f); int had = mark.hp;
            yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.9f); Check(mark.hp < had, $"K took {had - mark.hp}");
            Say("K K K K"); yield return Face(1.4f); had = mark.hp; int swings = Hero.MeleeCount;
            for (int i = 0; i < 9; i++) { yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.16f); }
            yield return new WaitForSeconds(.9f); Check(Hero.MeleeCount >= swings + 4, $"the chain: {Hero.MeleeCount - swings} blows, took {had - mark.hp}");
            Say("J"); yield return Face(4.5f); had = mark.hp; int shots = Hero.ShotsFired;
            yield return Hold(.05f, Key.J); yield return new WaitForSeconds(1f); Check(Hero.ShotsFired == shots + 1 && mark.hp < had, $"J: {Hero.ShotsFired - shots} dart, took {had - mark.hp}");
            Say("J J J J"); for (int i = 0; i < 4; i++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.35f); }
            Say("J walking"); yield return Keep(.4f, Key.A); yield return Keep(.06f, Key.A, Key.J); yield return Keep(.6f, Key.A); yield return Keep(.4f, Key.D); yield return Keep(.06f, Key.D, Key.J); yield return Hold(.6f, Key.D);
            Say("J held"); yield return Face(5f); had = mark.hp; yield return Hold(1.5f, Key.J); yield return new WaitForSeconds(1f); Check(mark.hp < had, $"J held took {had - mark.hp}");
            Say("jump"); yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(1.1f);
            Say("jump, along"); yield return Keep(.3f, Key.A); yield return Keep(.06f, Key.A, Key.Space); yield return Hold(.8f, Key.A); yield return new WaitForSeconds(.4f);
            Say("jump K"); yield return Face(1.4f); had = mark.hp; yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.4f); yield return Hold(.06f, Key.K); yield return new WaitForSeconds(1f);
            Check(mark.hp < had, $"jump K took {had - mark.hp}");
            Say("jump J"); yield return Face(3.6f); shots = Hero.ShotsFired; yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.28f); yield return Hold(.06f, Key.J); yield return new WaitForSeconds(1f);
            Check(Hero.ShotsFired > shots, $"jump J: {Hero.ShotsFired - shots} darts");
            Say("K held"); yield return Face(1.4f); had = mark.hp; yield return Hold(1.1f, Key.K); yield return new WaitForSeconds(1.4f); Check(mark.hp < had, $"K held and let go took {had - mark.hp}");
            Say("K held, struck"); yield return Face(1.4f); StartCoroutine(Later(.6f, () => Blow(false))); yield return Hold(1.1f, Key.K); yield return new WaitForSeconds(1.4f); Say($"catch {Hero.LastCatch}");
            Say("L"); yield return Face(2.6f); yield return Hold(.06f, Key.L); yield return new WaitForSeconds(.9f);
            Say("D+L"); At(Stand - 3f, 1f); yield return new WaitForSeconds(.3f); yield return Hold(.06f, Key.D, Key.L); yield return new WaitForSeconds(.9f);
            Say("hit"); yield return Face(1.8f); Blow(false); yield return new WaitForSeconds(1.2f);
            Say("down"); Blow(true); yield return new WaitForSeconds(2.4f); Check(Hero.State == PlayerState.Free && Hero.Kit.Concealed, $"up again: {Hero.State}, {Shown()}");
            Say("J+L, K+L"); int chords = Hero.ChordCasts; yield return Hold(.06f, Key.J, Key.L); yield return new WaitForSeconds(.9f); yield return Hold(.06f, Key.K, Key.L); yield return new WaitForSeconds(1.2f);
            Check(Hero.ChordCasts == chords && Hero.Kit.Concealed, $"no other skill in the form: {Hero.ChordCasts - chords} cast");
            Say("space, L"); At(Stand - 2f, 1f); yield return new WaitForSeconds(.4f); int evades = Hero.Evades; Ready();
            yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.22f); yield return Hold(.06f, Key.L); yield return new WaitForSeconds(1.7f);
            Check(Hero.Evades > evades && Hero.Kit.Concealed && Body(), $"dived {Hero.Evades - evades}, up again as {Shown()}");
            var friend = level.AddSoloCompanion(1); yield return new WaitForSeconds(.4f); friend.Teleport(Hero.X - .8f, Depth, 1f); yield return null;
            Check(YamiPracticeCombat.RideHint(friend) == null && YamiPracticeCombat.RideHint(Hero) == null && !YamiPracticeCombat.TryRide(friend), "nobody gets on, no F");
            friend.gameObject.SetActive(false);
            Say("out of time"); Lasts(0f); yield return new WaitForSeconds(1.2f); Check(!Hero.Kit.Concealed && HeroSeen(), "herself again");
            yield return Face(1.4f); had = mark.hp; yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.4f); yield return Hold(.06f, Key.K); yield return new WaitForSeconds(1f);
            Say($"her own jump K, the same way: took {had - mark.hp}");
        }
    }
}
#endif
