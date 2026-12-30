#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// feelfilm v = 10 + hero (主创 12-23 on the heroes' stiff jump and sliding steps): taps of a direction, a short walk, a run, a
    /// jump, a shot that starts standing and goes on walking, a cast in the air, and the rapid skills fired standing, walking and
    /// jumping. Every drawing the hero shows is logged with where it stands ([Steps] lines): a body that moves on one drawing slides.
    internal sealed partial class FeelFilm
    {
        IEnumerator Trace(string file)
        {
            using var where = new System.IO.StreamWriter(file) { AutoFlush = true };   // film frame, hero on screen (0–1), drawing
            LayeredClip clip = null; int frame = -1; float x = 0f, since = 0f;
            var end = new WaitForEndOfFrame();
            while (true)
            {
                yield return end;
                foreach (var e in Enemy.All.ToArray()) if (e && e != mark) e.gameObject.SetActive(false);   // the room's own waves
                foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))   // the companions the air drop brings
                    if (other != Hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
                var at = Camera.main.WorldToViewportPoint(Hero.transform.position);
                where.WriteLine($"{film.Frames},{at.x:0.000},{at.y:0.000},{(Hero.View.clip ? Hero.View.clip.id : "")},{Hero.View.frame}");
                var view = Hero.View;
                if (view.clip == clip && view.frame == frame) continue;
                if (clip) Debug.Log($"[Steps] {clip.id} {frame} for {Time.time - since:0.000}s moved {Hero.X - x:0.00}");
                clip = view.clip; frame = view.frame; x = Hero.X; since = Time.time;
            }
        }

        IEnumerator Steps(TestDevices devices, string dir)
        {
            var trace = StartCoroutine(Trace(System.IO.Path.Combine(dir, "at.csv")));
            foreach (var e in Enemy.All.ToArray()) if (e) e.gameObject.SetActive(false);
            Say("taps");
            yield return Again();
            foreach (var key in new[] { Key.D, Key.D, Key.D, Key.A, Key.A, Key.W, Key.S })
            { yield return Hold(devices, .05f, key); yield return new WaitForSeconds(.45f); }
            Say("short walks");
            for (int i = 0; i < 2; i++) { yield return Hold(devices, .28f, Key.D); yield return new WaitForSeconds(.5f); }
            Say("run");
            yield return Again();
            yield return Hold(devices, 1.2f, Key.D); yield return new WaitForSeconds(.6f);
            Say("jump");
            yield return Again();
            for (int i = 0; i < 2; i++) { yield return Hold(devices, .06f, Key.Space); yield return new WaitForSeconds(1.1f); }
            Say("jump with the weapon out");
            for (int i = 0; i < 2; i++)
            {
                yield return Hold(devices, .04f, Key.J); yield return new WaitForSeconds(.45f);
                yield return Hold(devices, .06f, Key.Space); yield return new WaitForSeconds(1.2f);
            }
            Say("shoot then walk");
            for (int i = 0; i < 3; i++)
            {
                yield return Again();
                yield return Hold(devices, .04f, Key.J);
                yield return Hold(devices, .6f, Key.D);
                yield return new WaitForSeconds(.8f);
            }
            string id = Hero.Def.id;
            foreach (string stage in new[] { "a", "b", "ult" })
            {
                string guide = id + ".ustadi.rapid." + stage;
                Learn(guide, 1);
                Say("standing " + guide);
                yield return Again();
                if (!Hero.UseSkillForTest(Hero.Kit.PracticeSkill(guide))) { Say("refused"); continue; }
                yield return new WaitForSeconds(1f);
                yield return Taps(devices, 4);
                Say("walking " + guide);
                yield return Taps(devices, 4, Key.D);
                Say("jumping " + guide);
                yield return Hold(devices, .05f, Key.Space);
                yield return Taps(devices, 3);
                yield return new WaitForSeconds(1f);
                FireSupply.Withdraw(Hero);
                RhinoRapidBuff.Withdraw(Hero);
                if (Hero.Kit is BuckKit) yield return new WaitForSeconds(12f);   // his guns run out by the clock
            }
            // the moves with a wind-up that the kits let go off the floor (allowAir), then 空格+L at the top of the jump
            foreach (string stage in id switch { "rhino" => new[] { "tajriba.combo.a", "tajriba.combo.ult", "tajriba.technique.ult" },
                "gorilla" => new[] { "ustadi.rapid.a", "ustadi.rapid.ult" }, _ => new string[0] })
            {
                string guide = id + "." + stage;
                Say("in the air " + guide);
                Learn(guide, 1);
                yield return Again();
                yield return Hold(devices, .06f, Key.Space);
                yield return new WaitForSeconds(.12f);
                if (!Hero.UseSkillForTest(Hero.Kit.PracticeSkill(guide))) Say("refused");
                yield return new WaitForSeconds(3f);
                ComboStance.Withdraw(Hero);
                if (Hero.Kit is BuckKit) yield return new WaitForSeconds(12f);
            }
            Learn(id + ".fumbo.transform.core", 1);
            Say("space + L");
            yield return Again();
            yield return Hold(devices, .06f, Key.Space);
            for (float t = 0f; t < .6f && !Hero.AtJumpPeak; t += Time.deltaTime) yield return null;
            yield return Hold(devices, id == "gorilla" ? 1.6f : .3f, Key.L);   // 机械翅膀 hold him while L is held
            yield return new WaitForSeconds(2.5f);
            Say("on the floor " + id + ".tajriba.combo.core");
            yield return Again();
            Hero.UseSkillForTest(Hero.Kit.PracticeSkill(id + ".tajriba.combo.core"));
            yield return new WaitForSeconds(1f);
            // the wind-ups on the floor, one of each kind, then 雅美's three close moves on one that stands in front
            foreach (string stage in id switch { "gorilla" => new[] { "fumbo.summon.b", "ustadi.rapid.ult", "tajriba.combo.ult" },
                "giraffe" => new[] { "fumbo.summon.a", "tajriba.combo.a" }, _ => new string[0] })
            {
                string guide = id + "." + stage;
                Say("wind-up " + guide);
                Learn(guide, 1); Hero.Kit.PracticeSkill(guide).ReadyAt = 0f;
                yield return Again();
                if (!Hero.UseSkillForTest(Hero.Kit.PracticeSkill(guide))) Say("refused");
                yield return new WaitForSeconds(2.5f);
                ComboStance.Withdraw(Hero); Hero.ClearFollowers();
                if (stage == "ustadi.rapid.ult") yield return new WaitForSeconds(16f);
            }
            if (id == "giraffe")
                foreach (string stage in new[] { "a", "b", "ult" })
                {
                    string guide = "giraffe.tajriba.technique." + stage;
                    Learn(guide, 1);
                    for (int i = 0; i < 2; i++)
                    {
                        yield return Put(Stand + 2.1f);
                        yield return Again();
                        Say("close " + guide);
                        if (!Hero.UseSkillForTest(Hero.Kit.PracticeSkill(guide))) Say("refused");
                        yield return new WaitForSeconds(2.2f);
                        Hero.Kit.PracticeSkill(guide).ReadyAt = 0f;
                    }
                }
            StopCoroutine(trace);
        }

        /// J tapped `count` times with `held` kept down throughout.
        static IEnumerator Taps(TestDevices devices, int count, params Key[] held)
        {
            var both = new Key[held.Length + 1];
            held.CopyTo(both, 0); both[^1] = Key.J;
            for (int i = 0; i < count; i++)
                foreach (var (keys, seconds) in new[] { (both, .06f), (held, .1f) })
                {
                    InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
                    yield return new WaitForSeconds(seconds);
                }
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return null;
        }
    }
}
#endif
