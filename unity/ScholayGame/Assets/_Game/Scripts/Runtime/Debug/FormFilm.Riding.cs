#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// Somebody's own J from a friend's back (PlayerController.Riding.cs), standing, walking, galloping, and with nobody ahead:
    /// on 雅美's white giraffe 39 巴克, 40 牛犀犀, 41 热烈; on 热烈's unicorn 42 巴克, 43 牛犀犀, 44 雅美; 45 巴克 on the
    /// giraffe with 装弹手 beside them, who throws him a full gun each time. The mount has the keys.
    internal sealed partial class FormFilm
    {
        IEnumerator Stroll() { yield return new WaitForSeconds(3f); Say("walking"); yield return KeepOn(1.4f, Key.A); yield return KeepOn(1.4f, Key.D); yield return Hold(0f); }
        IEnumerator OnBack(int part)
        {
            bool relay = part == 45, giraffe = part < 42 || relay; int who = relay ? 1 : (part - 39) % 3 is var n && n == 0 ? 1 : n == 1 ? 0 : giraffe ? 3 : 2;
            Dev.InfiniteAmmo = false; SoloCompanion.StandStill = true;
            if (!giraffe) yield return Be(3);
            yield return Target(Stand + 5f);
            var near = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(q => q.prefix == "shieldmech"), Stand + 3.2f, Depth - .3f, moves: 1);
            near.maxHp = near.hp = 10000000;
            var friend = level.AddSoloCompanion(who); if (!friend) { Say("nobody to ride"); yield break; }
            yield return new WaitForSeconds(.4f);
            var combat = friend.GetComponent<BuckSkillCombat>();
            if (relay)
            {
                var call = friend.Kit.PracticeSkill(PracticeSkillBook.GuideId("gorilla", PlayerController.SummonSlot, 1)); if (call != null) call.ReadyAt = 0f;
                Say($"called: {call != null && friend.UseSkillForTest(call)}"); yield return new WaitForSeconds(1.5f);
            }
            Use(PracticeSkillBook.GuideId(giraffe ? "giraffe" : "zebra", 0, 3)); yield return new WaitForSeconds(giraffe ? 2f : 3.4f); Lasts(60f); At(Stand, 1f);
            bool on = false;
            for (float t = 0f; t < 6f && !on; t += .25f)
            {
                friend.Teleport(Hero.X - 1f, Depth, 1f); yield return null;
                if (!(on = giraffe ? YamiPracticeCombat.TryRide(Hero) : WizardPractice.TryRide(Hero))) yield return new WaitForSeconds(.25f);
            }
            Say($"on: {on}"); yield return new WaitForSeconds(1f);
            long Left() => (long)mark.hp + near.hp;
            IEnumerator Shot(float held = .06f) { friend.QueueRangedEdge(true); yield return new WaitForSeconds(held); friend.QueueRangedEdge(false); }
            if (relay)
            {
                int thrown = combat.GunsThrown, had0 = friend.ShotsFired; bool empty = false; StartCoroutine(Stroll());
                for (float t = 0f, next = 0f; t < 6f; t += Time.deltaTime)
                {
                    if (t >= next) { next = t + .3f; StartCoroutine(Shot()); }
                    empty |= friend.View.clip && friend.View.clip.id == "gorilla-ride-catch"; yield return null;
                }
                Say($"{(combat.GunsThrown > thrown + 1 && empty ? "PASS" : "FAIL")} {combat.GunsThrown - thrown} guns caught, hand up for them {empty}, {friend.ShotsFired - had0} shots");
                yield return Hold(0f); yield return new WaitForSeconds(1.5f); SoloCompanion.StandStill = false; yield break;
            }
            long had = Left(); int fired = friend.ShotsFired;
            Say("J, J"); yield return Shot(); yield return new WaitForSeconds(.5f); yield return Shot(); yield return new WaitForSeconds(.5f);
            Say($"{(friend.ShotsFired == fired + 2 && Left() < had ? "PASS" : "FAIL")} two shots, hit for {had - Left()}, {friend.Riding}, {friend.Ammo} left");
            if (who == 1)
            {
                yield return Shot(); yield return new WaitForSeconds(.3f);
                Say($"{(friend.Riding == RideState.Reload ? "PASS" : "FAIL")} empty: {friend.Riding}"); yield return new WaitForSeconds(1.4f);
            }
            yield return new WaitForSeconds(1.6f);   // a second armed, then StowTime
            Say($"{(friend.Riding == RideState.Sit ? "PASS" : "FAIL")} put away: {friend.Riding}");
            Say("J held"); yield return Shot(1f); yield return new WaitForSeconds(.9f);
            Say("walking, shooting"); var shots = StartCoroutine(Shoots(friend));
            yield return Hold(1.2f, Key.A); yield return Hold(1.4f, Key.D);
            Say("jumping"); yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(1.1f);
            StopCoroutine(shots); friend.QueueRangedEdge(false); yield return new WaitForSeconds(1.6f);
            RideState seen = RideState.Sit;
            Say("galloping"); StartCoroutine(Note(1.1f, () => { seen = friend.Riding; return $"{(seen == RideState.Lean ? "PASS" : "FAIL")} at the gallop: {seen}"; }));
            yield return KeepOn(1.6f, Key.A); shots = StartCoroutine(Shoots(friend)); yield return KeepOn(2.4f, Key.D); yield return KeepOn(1.4f, Key.A); yield return Hold(0f);
            StopCoroutine(shots); friend.QueueRangedEdge(false); yield return new WaitForSeconds(.4f);
            Say("nobody ahead"); At(Stand - 1f, -1f); yield return Hold(.05f, Key.A); yield return new WaitForSeconds(1.5f);
            for (int i = 0; i < 2; i++) { yield return Shot(); yield return new WaitForSeconds(.5f); }
            yield return new WaitForSeconds(1.8f);
            SoloCompanion.StandStill = false;
        }
    }
}
#endif
