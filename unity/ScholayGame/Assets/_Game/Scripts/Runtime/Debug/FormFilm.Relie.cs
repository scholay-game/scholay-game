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
        /// 121: the three changes of timing (12-25). 元素陨落 and 元素狂涌, four taps of J each, the first drawn whole; 剑挑 from the key to its
        /// first picture and its hit; 爆炸符 caught, how far she goes back and in how many frames. Each facing right, then left.
        IEnumerator RelieTiming()
        {
            foreach (var guide in new[] { "zebra.ustadi.rapid.a", "zebra.ustadi.rapid.b" })
                foreach (float face in new[] { 1f, -1f })
                {
                    At(Stand + (face > 0f ? 0f : 6f), face); yield return Target(Stand + (face > 0f ? 3.6f : 2.4f)); yield return new WaitForSeconds(.4f);
                    FireSupply.Withdraw(Hero); Use(guide);
                    for (float t = 0f; t < 2.4f && !(Hero.TryGetComponent<FireSupply>(out var loaded) && loaded.IsUsing(Hero.Kit.PracticeSkill(guide))); t += Time.deltaTime) yield return null;
                    yield return new WaitForSeconds(.9f);
                    string was = null; float from = Time.time; var drawn = new List<string>();
                    IEnumerator Tap() { for (int i = 0; i < 4; i++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(i == 0 ? .75f : .4f); } }
                    var tapping = StartCoroutine(Tap());
                    for (; Time.time - from < 2.6f;)
                    {
                        yield return new WaitForEndOfFrame();
                        string now = Hero.View.clip ? $"{Hero.View.clip.id} {Hero.View.frame}" : null;
                        if (now != was) drawn.Add($"{Time.time - from:0.00} {was = now}");
                    }
                    yield return tapping; FireSupply.Withdraw(Hero);
                    Say($"shots {string.Join(", ", drawn)}"); yield return new WaitForSeconds(.8f);
                }
            foreach (float face in new[] { 1f, -1f })
            {
                At(Stand + (face > 0f ? 0f : 6f), face); yield return Target(Stand + (face > 0f ? 1.5f : 4.5f)); yield return new WaitForSeconds(.4f);
                long had = (long)mark.hp; float from = Time.time; Use("zebra.ustadi.rapid.core");
                while ((long)mark.hp == had && Time.time - from < 1.5f) yield return null;
                Say($"剑挑 hits {Time.time - from:0.00} s after the key"); yield return new WaitForSeconds(1.4f);
            }
            foreach (float face in new[] { 1f, -1f })
            {
                At(Stand + (face > 0f ? 0f : 6f), face); yield return Target(Stand + (face > 0f ? 1.2f : 4.8f)); yield return new WaitForSeconds(.4f);
                float x = Hero.X, last = x, most = 0f, first = -1f, end = 0f, from = Time.time; Use("zebra.tajriba.technique.core");
                while (Time.time - from < 1.3f)
                {
                    yield return new WaitForEndOfFrame();
                    float step = Mathf.Abs(Hero.X - last); last = Hero.X; most = Mathf.Max(most, step);
                    if (step > .001f) { end = Time.time - from; if (first < 0f) first = end; }
                }
                Say($"爆炸符 back {(x - Hero.X) * face:0.00} from {first:0.00} to {end:0.00} s, at most {most:0.00} in a frame"); yield return new WaitForSeconds(.6f);
            }
        }

        /// 122: 爆炸符, struck as she starts to step back: she must stay where the blow found her.
        IEnumerator RelieStruck()
        {
            At(Stand, 1f); yield return Target(Stand + 1.2f); yield return new WaitForSeconds(1f);
            float stood = Hero.X; Dev.SetGod(false); Use("zebra.tajriba.technique.core");
            for (float t = 0f; t < 1f && stood - Hero.X < .02f; t += Time.deltaTime) yield return null;
            float gone = stood - Hero.X; Hero.TakeHit(1, Hero.X, false); float hit = Hero.X; var state = Hero.State;
            yield return new WaitForSeconds(.9f); Dev.SetGod(true);
            Say($"爆炸符 struck {gone:0.00} on the way back ({state}): {hit - Hero.X:0.00} further afterwards"); yield return new WaitForSeconds(.4f);
        }

        /// 124: 天外之力 as a rain of meteors, at a crowd spread over its whole range and beyond: right, left, then walking off while it falls.
        /// Each enemy's share is logged: how far ahead it stood, its lane, how many blows and how much it took.
        IEnumerator RelieRain()
        {
            var practice = (Hero.Kit as WizardKit)?.Practice;
            var def = Campaign.AllEnemies().First(d => d.prefix == "shieldmech");
            float[] far = { 1.4f, 3f, 4.6f, 6.2f, 7.4f, 8.8f, 12.5f }, lane = { 0f, 1f, -1f, 0f, 1f, -1f, 0f };
            for (int go = -1; go < 3; go++)   // the first only loads everything, cut from the film
            {
                float face = go == 1 ? -1f : 1f, x = go == 1 ? 18f : 3.5f;
                foreach (var e in Enemy.All.ToArray()) if (e) e.gameObject.SetActive(false);
                mark = null; At(x, face);
                var crowd = new List<Enemy>();
                for (int i = 0; i < far.Length; i++)
                {
                    var e = level.SpawnCampaignEnemy(def, x + face * far[i], Depth + lane[i], moves: 1); e.maxHp = e.hp = 10000000; crowd.Add(e);
                }
                yield return new WaitForSeconds(1.2f);
                Use("zebra.ustadi.charge.a");
                if (go == 2) { yield return new WaitForSeconds(.7f); yield return Hold(1.2f, Key.D); yield return new WaitForSeconds(2.3f); }
                else yield return new WaitForSeconds(4.2f);
                Say($"rain {go}: {practice.MeteorRocks} rocks, {practice.MeteorHits} struck, {practice.MeteorBlows} blows; " +
                    string.Join(", ", crowd.Select((e, i) => $"{far[i]:0.0}/{lane[i]:0} -{10000000 - e.hp} moved {(e.X - x) * face - far[i]:0.0}")));
            }
        }

        /// 热烈's skills with their own body motion (12-25): 120 天外之力. Standing facing right and left, walking off right after it lands, and
        /// struck in the middle of it; off the floor the game refuses it. Logs the pictures she was drawn with.
        IEnumerator RelieMove(int part)
        {
            if (part == 121) { yield return RelieTiming(); yield break; }
            if (part == 122) { yield return RelieStruck(); yield break; }
            if (part == 124) { yield return RelieRain(); yield break; }
            var (guide, clip) = part switch { _ => ("zebra.ustadi.charge.a", "zebra-meteor-call") };
            var seen = new List<(string clip, int frame, float at)>(); bool watching = true;
            IEnumerator Watch()
            {
                while (watching)
                {
                    yield return new WaitForEndOfFrame();
                    var c = Hero.View.clip; if (!c) continue;
                    if (seen.Count == 0 || seen[^1].clip != c.id || seen[^1].frame != Hero.View.frame) seen.Add((c.id, Hero.View.frame, Time.time));
                }
            }
            StartCoroutine(Watch());
            int[] Drawn(string id) => seen.Where(s => s.clip == id).Select(s => s.frame).Distinct().OrderBy(f => f).ToArray();
            void Report(string what, bool good, float from) => Say($"{(good ? "PASS" : "FAIL")} {what}: " + string.Join(", ", seen.Select(s => $"{s.at - from:0.00} {s.clip} {s.frame}")));
            int whole = Hero.assets.Clip(clip) ? Hero.assets.Clip(clip).FrameCount : 0;
            foreach (float face in new[] { 1f, -1f })
            {
                At(Stand + (face > 0f ? 0f : 6f), face); yield return Target(Stand + (face > 0f ? 4.5f : 1.5f)); yield return new WaitForSeconds(.4f);
                long had = (long)mark.hp; seen.Clear(); float from = Time.time; Use(guide); yield return new WaitForSeconds(1.4f);
                Report("standing", Drawn(clip).Length == whole && mark.hp < had, from); yield return new WaitForSeconds(1.6f);
            }
            At(Stand, 1f); yield return Target(Stand + 5f); yield return new WaitForSeconds(.4f);
            seen.Clear(); float t0 = Time.time; float x = Hero.X; Use(guide); yield return new WaitForSeconds(.55f); yield return Hold(.7f, Key.D);
            Report($"walked off {Hero.X - x:0.00}", Hero.X - x > .8f && !Drawn(clip).Contains(whole - 1), t0); yield return new WaitForSeconds(2.2f);
            At(Stand, 1f); yield return new WaitForSeconds(.5f);
            seen.Clear(); t0 = Time.time; yield return Hold(.05f, Key.Space); yield return new WaitForSeconds(.12f); Use(guide); yield return new WaitForSeconds(1.2f);
            Report("refused off the floor", Drawn(clip).Length == 0, t0);
            At(Stand, 1f); yield return new WaitForSeconds(.5f);
            seen.Clear(); t0 = Time.time; Dev.SetGod(false); Use(guide); yield return new WaitForSeconds(.2f);
            Hero.TakeHit(3, Hero.X + 2f, true); yield return new WaitForSeconds(.9f); Dev.SetGod(true);
            Report("struck in the middle", Drawn(clip).Length > 0 && !Drawn(clip).Contains(whole - 1), t0); yield return new WaitForSeconds(.8f);
            watching = false;
        }
    }
}
#endif
