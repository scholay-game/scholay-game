#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// 雅美's two held moves as the white giraffe (YamiFormMoves.cs), among several enemies that walk, tapped and held where it stands, then held at the gallop: 35 J, 36 J with 牛犀犀 on its
    /// back shooting, 37 K, 38 K with him.
    internal sealed partial class FormFilm
    {
        IEnumerator Moves(int part)
        {
            bool waves = part >= 37, ridden = part is 36 or 38;
            yield return Target(Stand + 4.2f);
            var others = new List<Enemy>();
            foreach (var (x, d) in waves ? new[] { (2.3f, -.55f), (-2.4f, .35f), (3f, .7f) } : new[] { (5.6f, -.9f), (6.4f, 1f), (-4.6f, .3f) })
            {
                var e = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(q => q.prefix == "shieldmech"), Stand + x, Depth + d, moves: 1);
                e.maxHp = e.hp = 10000000; others.Add(e);
            }
            if (waves) markX = Stand + 1.9f;
            PlayerController friend = null;
            if (ridden) { SoloCompanion.StandStill = true; friend = level.AddSoloCompanion(0); if (!friend) { Say("nobody to ride"); yield break; } }
            yield return new WaitForSeconds(.4f);
            Use(PracticeSkillBook.GuideId("giraffe", 0, 3)); yield return new WaitForSeconds(2f); Lasts(40f); At(Stand, 1f);
            var forms = ((YamiKit)Hero.Kit).Practice;
            if (ridden)
            {
                friend.Teleport(Stand - 1f, Depth, 1f); yield return null;
                Say($"on: {YamiPracticeCombat.TryRide(Hero)}, seat {friend.Body.seatLift:0.00}"); yield return new WaitForSeconds(1f);
            }
            var shots = ridden ? StartCoroutine(Shoots(friend)) : null;
            long Left() => (long)mark.hp + others.Sum(e => (long)e.hp);
            int Slowed() => others.Append(mark).Count(e => e.Status.Has(StatusDef.Chill));
            Key hold = waves ? Key.K : Key.J; long had = Left();
            Say("tapped, standing"); for (int i = 0; i < 2; i++) { yield return Hold(.05f, hold); yield return new WaitForSeconds(.75f); }
            Say($"{(Left() < had ? "PASS" : "FAIL")} taps hit for {had - Left()}");
            Say("held, standing"); StartCoroutine(Note(.9f, () => $"{(forms.DartsHanging == 0 && !forms.Charged ? "PASS" : "FAIL")} nothing charges where it stands"));
            yield return Hold(1f, hold); yield return new WaitForSeconds(.5f);
            int iced = 0; var watch = StartCoroutine(Watch(others.Append(mark).ToArray(), n => iced = Mathf.Max(iced, n)));
            // out to the left and back through them, twice: held all the way, turning round included
            yield return KeepOn(1.1f, Key.A); had = Left();
            for (int lap = 0; lap < 2; lap++)
            {
                float x = Hero.X, from = Time.time;
                Say("held, running"); StartCoroutine(Note(1.4f, () => $"{(forms.Charged ? "PASS" : "FAIL")} charged, {forms.DartsHanging} hanging, pace {forms.Pace:0.0}"));
                yield return KeepOn(2.5f, hold, Key.D); Say($"ran {Hero.X - x:0.00} in {Time.time - from:0.00} s, hit for {had - Left()}, {Slowed()} slowed");
                yield return KeepOn(2.4f, hold, Key.A); Say($"back, hit for {had - Left()}, {Slowed()} slowed, most frozen at once {iced}");
            }
            Say($"{(Left() < had && (!waves || iced > 0) ? "PASS" : "FAIL")} hit for {had - Left()}, frozen {iced}");
            yield return Hold(0f); yield return new WaitForSeconds(.8f);
            Say("held, and stopped"); StartCoroutine(Both(1.6f, hold, .8f, Key.D)); yield return new WaitForSeconds(1.5f);
            Say($"{(forms.DartsHanging == 0 && !forms.Charged ? "PASS" : "FAIL")} broken off as it stops"); yield return new WaitForSeconds(.8f);
            StopCoroutine(watch);
            if (shots != null) { StopCoroutine(shots); friend.QueueRangedEdge(false); }
            SoloCompanion.StandStill = false;
        }
        /// The rider's own J, shot after shot.
        IEnumerator Shoots(PlayerController who)
        {
            while (true) { who.QueueRangedEdge(true); yield return new WaitForSeconds(.06f); who.QueueRangedEdge(false); yield return new WaitForSeconds(.3f); }
        }
        /// Keys held and not let go, so the next ones follow without a gap, as a hand turns round.
        IEnumerator KeepOn(float seconds, params Key[] keys) { InputSystem.QueueStateEvent(devices.kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(keys)); yield return new WaitForSeconds(seconds); }
        /// One key held a while, another only for the first part of it.
        IEnumerator Both(float seconds, Key key, float less, Key other) { yield return Hold(less, key, other); yield return Hold(seconds - less, key); }
        IEnumerator Note(float after, System.Func<string> what) { yield return new WaitForSeconds(after); Say(what()); }
        IEnumerator Watch(Enemy[] all, System.Action<int> seen) { while (true) { seen(all.Count(e => e && e.Frozen)); yield return null; } }
    }
}
#endif
