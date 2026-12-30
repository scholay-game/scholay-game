#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    internal sealed partial class FormFilm
    {
        /// The moves whose bodies were drawn anew (主创 12-25 「先做动作」), one part each from 100 on: which hero, which move, how long it takes with
        /// its end, when to break it off, how far the mark stands, and the pictures that must have been seen.
        /// Keys: J3 = J held three seconds, T3 = J tapped for three, K6 = K tapped six times, F = F pressed twice (into the car and out), V = into the truck and J held, C = J held and let go (no move learnt first).
        static readonly (int hero, string guide, string keys, float all, float cut, float mark, string clip, int most)[] Casts = {
            (1, "gorilla.ustadi.charge.ult", "", 5f, 1.7f, 3.2f, "gorilla-croc-spray ", 8),
            // pictures that were there and not shown (12-25)
            (2, "giraffe.ustadi.charge.core", "C", 1f, .5f, 4f, "giraffe-bow-leaf-shoot ", 7),
            (2, "giraffe.ustadi.charge.a", "", 1.4f, .3f, 4f, "giraffe-demon-shot ", 6),
            (2, "giraffe.tajriba.technique.b", "", 1.5f, .3f, 1.6f, "giraffe-ranger-", 16),
            (2, "giraffe.tajriba.technique.ult", "", 2f, .5f, 1.2f, "giraffe-assassin-finish ", 5),
            (2, "giraffe.fumbo.summon.a", "J2", 4f, 2f, 3f, "giraffe-", 4),
            (0, "rhino.ustadi.rapid.a", "J3", .8f, .8f, 2.2f, "rhino-meteor-spin-", 14),
            (0, "rhino.tajriba.combo.a", "K6", .8f, .8f, 1.4f, "rhino-xiliu-push-", 30),
            (0, "rhino.tajriba.combo.b", "K3", .8f, .8f, 1.4f, "rhino-xiliu-lift-", 25),
            (1, "gorilla.tajriba.technique.core", "G", 0f, 0f, 2.1f, "gorilla-shoulder-", 12),   // 铁山靠, the guard under a held K
            // drawn anew 12-25: 牛犀犀's chain, gun, turn; 雅美's shots (恶魔之剑 is 102, 游侠斗技 103)
            (0, "rhino.ustadi.rapid.a", "J3", 1.6f, .8f, 2.2f, "rhino-meteor-", 24),
            (0, "rhino.ustadi.rapid.ult", "J4", 1.6f, .8f, 3f, "rhino-gatling-", 14),
            (0, "rhino.fumbo.ride.core", "F", .5f, 1.6f, 4f, "rhino-car-hop ", 5),
            (0, "rhino.ustadi.charge.ult", "", 3f, .3f, 2.2f, "rhino-storm-turn ", 6),
            (2, "giraffe.ustadi.rapid.ult", "T3", 1.6f, .8f, 4f, "giraffe-sword-send-", 8),
            (2, "giraffe.ustadi.rapid.b", "T3", 1.6f, .8f, 4f, "giraffe-rain-shot-", 6),
            (2, "giraffe.ustadi.rapid.a", "T2", 1.6f, .8f, 4f, "giraffe-homing-rise ", 4),
            (2, "giraffe.ustadi.charge.b", "", 2.2f, .3f, 4f, "giraffe-mortar-shot ", 6),
            (2, "giraffe.ustadi.charge.ult", "", 3f, .3f, 2.5f, "giraffe-judgment-shot ", 7),
            (2, "giraffe.tajriba.combo.ult", "K9", .8f, .8f, 1.6f, "giraffe-blackhand-crush ", 6),
            // the small gaps (12-25): 双管齐下 charged on the floor and let go in the air, 寸拳's last wind-up, the acid truck's lever, 后撩踢, 弓弦绊's second shot
            (1, "gorilla.ustadi.charge.core", "C", 1f, .5f, 4f, "gorilla-double-charge ", 6),
            (1, "gorilla.tajriba.combo.ult", "K4", .8f, .8f, 1.4f, "gorilla-inch-coil ", 6),
            (0, "rhino.fumbo.ride.b", "V", .5f, 1.6f, 4f, "rhino-lever ", 5),
            (2, "giraffe.tajriba.combo.core", "", 1.2f, .15f, 1.2f, "giraffe-back-kick ", 6),
            (2, "giraffe.tajriba.technique.a", "", 1.6f, .3f, 1.8f, "giraffe-trip-shot ", 5),
            (1, "gorilla.ustadi.charge.b", "", 2.2f, .3f, 4f, "gorilla-twin-fire ", 6),   // 电磁炮, the twin rails (喷火器 is 100)
            (1, "gorilla.ustadi.charge.a", "", 2.4f, .3f, 4.5f, "gorilla-quad-fire ", 6),   // 科学重炮, the four-tube launcher
        };

        /// A guard under a held K: let go untouched, after a blow (硬扛), a blow caught at once (精准), left by a jump and by a back hop.
        IEnumerator Guard(string guide, float off, string clip, int most)
        {
            Learn(guide, 1);
            IEnumerator Go(string what, float hold, float blow, params Key[] leave)
            {
                yield return Target(Stand + off);
                Hero.Kit.RefreshRunSkills(); At(Stand, 1f); yield return new WaitForSeconds(1.2f);
                Say(what); int had = mark.hp; var seen = new List<string>(); bool struck = false;
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState(Key.K));
                float from = -1f, press = Time.time;
                while (from < 0f ? Time.time - press < 1f : Time.time - from < hold)
                {
                    yield return null;
                    if (from < 0f && Hero.InCatchStance) from = Time.time;
                    if (from >= 0f && !struck && blow >= 0f && Time.time - from >= blow) { struck = true; Blow(false); }
                    string now = Hero.View.clip ? Hero.View.clip.id + " " + Hero.View.frame : "nothing";
                    if (from >= 0f && (seen.Count == 0 || seen[^1] != now)) seen.Add(now);
                }
                if (leave.Length > 0) yield return Hold(.06f, leave.Append(Key.K).ToArray());
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
                for (float end = Time.time + 1.5f; Time.time < end; )
                {
                    yield return null;
                    string now = Hero.View.clip ? Hero.View.clip.id + " " + Hero.View.frame : "nothing";
                    if (seen.Count == 0 || seen[^1] != now) seen.Add(now);
                }
                int got = seen.Where(s => s.StartsWith(clip)).Distinct().Count();
                Say($"{(from >= 0f && (hold < 1f || got >= most) ? "PASS" : "FAIL")} {what}: {got} pictures of {clip}, took {had - mark.hp}, {Hero.LastCatch}");
                Say("drawn " + string.Join(", ", seen));
            }
            yield return Go("let go", 1.7f, -1f);
            yield return Go("a blow taken", 1.9f, .8f);
            yield return Go("a blow caught", .5f, .08f);
            yield return Go("left by a jump", .9f, -1f, Key.Space);
            yield return Go("left by a back hop", .9f, -1f, Key.L);
        }

        /// J tapped five times a second, with other keys held.
        IEnumerator TapFor(float seconds, params Key[] with)
        {
            for (float end = Time.time + seconds; Time.time < end; ) { yield return Keep(.06f, with.Append(Key.J).ToArray()); yield return Keep(.14f, with); }
            yield return Hold(.02f, with);
            Say($"tapped {seconds:0.0}s");
        }

        IEnumerator CastKeys(string keys)
        {
            if (keys == "") yield break;
            int n = keys.Length > 1 ? keys[1] - '0' : 0;
            if (keys[0] == 'C') yield return Hold(1f, Key.J);
            else if (keys[0] == 'F') for (int i = 0; i < 2; i++)
            {
                yield return new WaitForSeconds(i == 0 ? 0f : 1.4f);
                yield return Hold(.08f, Key.F);
            }
            else if (keys[0] == 'V') { yield return new WaitForSeconds(.5f); yield return Hold(.08f, Key.F); yield return new WaitForSeconds(.5f); yield return Hold(2f, Key.J); }
            else if (keys[0] == 'J') yield return Hold(n, Key.J);
            else if (keys[0] == 'T') yield return TapFor(n);
            else for (int i = 0; i < n; i++) { yield return Hold(.06f, Key.K); yield return new WaitForSeconds(.84f); }
        }

        /// To the end; broken off by a back hop; by a light blow; the direction key held from the middle on.
        IEnumerator Cast(int part)
        {
            var take = Casts[part - 100];
            if (take.keys == "G") { yield return Guard(take.guide, take.mark, take.clip, take.most); yield break; }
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
            var hits = new List<string>(); float began = 0f;
            void Struck1(HitEvent e) { if (ReferenceEquals(e.target, mark)) hits.Add($"{Time.time - began:0.00}s {e.damage}{(e.crit ? "!" : "")}"); }
            CombatEvents.Hit += Struck1;
            yield return Target(Stand + take.mark);
            IEnumerator Go(string what, float until, IEnumerator then, float after)
            {
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState());   // a take broken off leaves its key down
                Hero.Kit.RefreshRunSkills(); At(Stand, 1f); yield return new WaitForSeconds(1.1f);
                Say(what); seen.Clear(); hits.Clear(); int had = mark.hp; began = Time.time;
                DamageSystem.Rng = new System.Random(7);   // the same rolls each time, so that two versions can be held against each other blow by blow
                if (take.keys == "C") Learn(take.guide, 1); else Use(take.guide);
                Coroutine keys = null;
                if (take.keys != "")
                {
                    if (take.keys != "C") yield return new WaitForSeconds(take.keys == "F" ? .45f : .7f);   // its wind-up; the car is there after .4 s and rolls off
                    if (then == null) yield return CastKeys(take.keys); else keys = StartCoroutine(CastKeys(take.keys));
                }
                yield return new WaitForSeconds(until);
                if (then != null) { if (keys != null) StopCoroutine(keys); yield return then; }
                yield return new WaitForSeconds(after);
                int got = seen.Where(s => s.StartsWith(take.clip)).Distinct().Count();
                if (then == null) Say($"{(got >= take.most && mark.hp < had ? "PASS" : "FAIL")} {what}: {got} pictures of {take.clip}, took {had - mark.hp}");
                Say("drawn " + string.Join(", ", seen));
                Say($"blows of {what}: {hits.Count}: " + string.Join(", ", hits));
            }
            IEnumerator Struck() { Blow(false); yield return null; }
            yield return Go("to the end", take.all, null, 0f);
            yield return Go("back hop", take.cut, Hold(.06f, Key.L), 1.9f);
            yield return Go("a light blow", take.cut, Struck(), 1.2f);
            yield return Go("walking", take.keys == "" ? take.all - 1.2f : take.cut, take.keys == "" || take.keys[0] is 'K' or 'F' ? Hold(.5f, Key.D) : take.keys[0] == 'T' ? TapFor(.8f, Key.D) : Hold(.8f, Key.D, Key.J), .8f);
            if (take.keys != "") yield return Go("jumping", take.cut, Up(take.keys[0] == 'K' ? Key.K : Key.J), .8f);
            IEnumerator Up(Key key)
            {
                if (take.keys == "C") { yield return Keep(.8f, Key.J); yield return Keep(.06f, Key.J, Key.Space); yield return Hold(.2f, Key.J); yield break; }   // charged on the floor, let go in the air
                yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.2f);
                if (take.keys[0] == 'T') yield return TapFor(.6f); else yield return Hold(.5f, key);
            }
            watching = false;
            CombatEvents.Hit -= Struck1;
        }
    }
}
#endif
