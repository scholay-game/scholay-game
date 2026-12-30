#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// The body motions of 12-25 night. 125: 热烈's wind-ups and releases, 八卦阵's third sign, 爆炸符's guard. 126: the same moves walked off,
    /// struck in the wind-up and cast off the floor, logged PASS or FAIL. 127: 巴克 putting on his two armours, 猿之重械 loading and shooting in the air.
    internal sealed partial class FormFilm
    {
        static readonly (string guide, string clip, float seconds)[] Gestures =
        {
            ("zebra.ustadi.charge.b", "zebra-ground-fire", .5f), ("zebra.ustadi.charge.ult", "zebra-fire-gate-open", .5f),
            ("zebra.tajriba.technique.a", "zebra-pillar-call", .7f), ("zebra.fumbo.summon.ult", "zebra-recall-gate", 1.6f),
            ("zebra.fumbo.transform.ult", "zebra-wood-gate", 1.55f), ("zebra.tajriba.combo.ult", "zebra-bagua-gate", 2f),
            ("zebra.ustadi.rapid.ult", "zebra-element-gate-open", 1.75f),
        };

        readonly List<(string clip, int frame, float at)> drawn = new();
        IEnumerator WatchDrawn()
        {
            while (true)
            {
                yield return new WaitForEndOfFrame();
                var body = Hero.View.GetComponentsInChildren<SpriteRenderer>().FirstOrDefault(r => r.sprite && r.enabled && r.sprite.name.Contains('-'));
                string now = body ? body.sprite.name : "";   // what is really on screen: a wind-up is drawn over the clip the view keeps
                int cut = now.LastIndexOf('_'); int.TryParse(cut > 0 ? now.Substring(cut + 1) : "0", out int frame);
                string id = cut > 0 ? now.Substring(0, cut) : now;
                if (drawn.Count == 0 || drawn[^1].clip != id || drawn[^1].frame != frame) drawn.Add((id, frame, Time.time));
            }
        }
        int[] Pictures(string clip) => drawn.Where(d => d.clip == clip).Select(d => d.frame).Distinct().OrderBy(f => f).ToArray();
        string Told(float from) => string.Join(", ", drawn.Select(d => $"{d.at - from:0.00} {d.clip} {d.frame}"));

        void Clear() { (Hero.Kit as WizardKit)?.Practice?.ResetPractice(); FireSupply.Withdraw(Hero); ComboStance.Withdraw(Hero); drawn.Clear(); }

        IEnumerator RelieGestures()
        {
            StartCoroutine(WatchDrawn());
            foreach (var (guide, clip, seconds) in Gestures)
                foreach (float face in guide is "zebra.ustadi.charge.b" or "zebra.tajriba.technique.a" ? new[] { 1f, -1f } : new[] { 1f })
                {
                    Clear(); yield return new WaitForSeconds(.3f);
                    At(Stand + (face > 0f ? 0f : 6f), face);
                    yield return Target(Stand + (face > 0f ? 1.6f : 4.4f) + (guide.EndsWith("ult") ? 6f : 0f));
                    if (guide == RunSkillTuning.Recall) { Use(RunSkillTuning.Dogs); yield return new WaitForSeconds(1.8f); drawn.Clear(); }
                    float from = Time.time; Use(guide); yield return new WaitForSeconds(seconds + 1.1f);
                    int whole = Hero.assets.Clip(clip) ? Hero.assets.Clip(clip).FrameCount : 0, seen = Pictures(clip).Length;
                    Say($"{(seen >= (clip == "zebra-wood-gate" ? 8 : whole) && whole > 0 ? "PASS" : "FAIL")} {clip} {seen} of {whole}: {Told(from)}");
                    if (guide == "zebra.tajriba.combo.ult")
                        for (int i = 0; i < 8; i++) { yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.5f); }
                    else if (guide == "zebra.ustadi.rapid.ult")
                    {
                        drawn.Clear(); from = Time.time;
                        for (int i = 0; i < 5; i++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.42f); }
                        for (int i = 0; i < 6; i++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.17f); }
                        yield return Keep(.1f, Key.D); for (int i = 0; i < 4; i++) { yield return Keep(.05f, Key.D, Key.J); yield return Keep(.2f, Key.D); } yield return Hold(.05f, Key.D);
                        Say($"{(Pictures("zebra-gate-push-1").Length > 3 && Pictures("zebra-gate-push-2").Length > 3 && Pictures("zebra-fall-cast-walk").Length > 1 ? "PASS" : "FAIL")} shots {Told(from)}");
                    }
                    yield return new WaitForSeconds(guide == "zebra.fumbo.transform.ult" ? 1.5f : .8f);
                }
            foreach (float face in new[] { 1f, -1f })
            {
                Clear(); yield return new WaitForSeconds(.3f);
                At(Stand + (face > 0f ? 0f : 6f), face); yield return Target(Stand + (face > 0f ? 2.1f : 3.9f));
                Learn("zebra.tajriba.technique.core", 1); Hero.Kit.PracticeSkill("zebra.tajriba.technique.core").ReadyAt = 0f;
                float from = Time.time; Say("爆炸符 held"); drawn.Clear();
                yield return Hold(1.3f, Key.K); yield return new WaitForSeconds(.9f);
                Say($"{(Pictures("zebra-seal-guard").Length == 6 ? "PASS" : "FAIL")} guard {Told(from)}");
            }
        }

        IEnumerator RelieBroken()
        {
            StartCoroutine(WatchDrawn());
            foreach (var (guide, clip, seconds) in Gestures)
            {
                int impact = Hero.assets.Clip(clip).impactFrame, whole = Hero.assets.Clip(clip).FrameCount; bool wood = clip == "zebra-wood-gate";
                Clear(); yield return new WaitForSeconds(.2f); At(Stand, 1f); yield return Target(Stand + 8f);
                if (!wood)
                {
                    drawn.Clear(); float t0 = Time.time, x = Hero.X; Use(guide); yield return new WaitForSeconds(seconds + .08f); yield return Hold(.5f, Key.D);
                    Say($"{(Hero.X - x > .4f && !Pictures(clip).Contains(whole - 1) ? "PASS" : "FAIL")} {clip} walked off {Hero.X - x:0.00}: {Told(t0)}");
                    Clear(); yield return new WaitForSeconds(.2f); At(Stand, 1f); yield return new WaitForSeconds(.3f);
                }
                drawn.Clear(); float from = Time.time; Dev.SetGod(false); Use(guide); yield return new WaitForSeconds(seconds * .5f);
                Hero.TakeHit(3, Hero.X + 2f, true); yield return new WaitForSeconds(.5f); Dev.SetGod(true);
                Say($"{(Pictures(clip).Length > 0 && !Pictures(clip).Any(f => f >= impact) ? "PASS" : "FAIL")} {clip} struck: {Told(from)}");
                yield return new WaitForSeconds(1.4f);
                Clear(); yield return new WaitForSeconds(.2f); At(Stand, 1f); yield return new WaitForSeconds(.3f);
                drawn.Clear(); from = Time.time; yield return Hold(.05f, Key.Space); yield return new WaitForSeconds(.1f); Use(guide); yield return new WaitForSeconds(seconds + .7f);
                Say($"{clip} off the floor ({Hero.State}): {Told(from)}");
            }
            Clear();
        }

        IEnumerator BuckMotions()
        {
            StartCoroutine(WatchDrawn());
            foreach (var (guide, clip, seconds) in new[] { ("gorilla.fumbo.ride.a", "knight-on", .65f), ("gorilla.fumbo.ride.b", "king-on", .8f) })
                foreach (float face in new[] { 1f, -1f })
                {
                    if (WornFight.FumboArmor != null) { Wear(100000); yield return new WaitForSeconds(1.4f); }
                    At(Stand + (face > 0f ? 0f : 6f), face); yield return Target(Stand + (face > 0f ? 3.4f : 2.6f)); drawn.Clear();
                    float from = Time.time; Use(guide); yield return new WaitForSeconds(seconds + 1.4f);
                    Say($"{(Pictures(clip).Length >= 6 ? "PASS" : "FAIL")} {clip}: {Told(from)}");
                }
            if (WornFight.FumboArmor != null) { Wear(100000); yield return new WaitForSeconds(1.4f); }
            At(Stand, 1f); Dev.SetGod(false); drawn.Clear(); Use("gorilla.fumbo.ride.a"); yield return new WaitForSeconds(.3f); Hero.TakeHit(3, Hero.X + 2f, true);
            yield return new WaitForSeconds(1.6f); Dev.SetGod(true);
            Say($"{(WornFight.FumboArmor == null && Pictures("knight-on").Length < 8 ? "PASS" : "FAIL")} struck half dressed, armour {WornFight.FumboArmor}");
            At(Stand, 1f); yield return Target(Stand + 6f); Use("gorilla.fumbo.ride.ult"); yield return new WaitForSeconds(2.4f);
            Dev.InfiniteAmmo = false; Hero.SetAmmo(1); drawn.Clear(); float t = Time.time;
            yield return Hold(.06f, Key.J); yield return new WaitForSeconds(.6f); Say("loads"); yield return Hold(.06f, Key.J); yield return new WaitForSeconds(3f);
            Say($"{(Pictures("rig-reload").Length == 6 ? "PASS" : "FAIL")} rig-reload: {Told(t)}");
            Hero.SetAmmo(0); drawn.Clear(); t = Time.time; Say("loads, walking"); yield return Keep(.1f, Key.A); yield return Keep(.06f, Key.A, Key.J); yield return Hold(1.2f, Key.A);
            yield return new WaitForSeconds(1.5f); Say($"loading on the walk: {Told(t)}"); Dev.InfiniteAmmo = true; yield return new WaitForSeconds(.5f);
            for (int go = 0; go < 3; go++)
            {
                At(go == 2 ? Stand + 8f : Stand, go == 2 ? -1f : 1f); yield return new WaitForSeconds(.5f); drawn.Clear(); t = Time.time; int shots = WornFight.RigShots;
                yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.2f); yield return Hold(.06f, Key.J); yield return new WaitForSeconds(1.1f);
                Say($"{(Pictures("rig-airshot").Length >= 3 && WornFight.RigShots > shots ? "PASS" : "FAIL")} rig-airshot: {Told(t)}");
            }
            yield return Hold(.06f, Key.J); yield return new WaitForSeconds(.9f);
        }
        // 128: the rest of 热烈's list: 元素狂涌 on the move, a charge held and let go, the shorter wind-ups, 八卦阵's other signs. 129: the same broken off.
        static readonly (string guide, string clip, float seconds)[] Calls =
        {
            ("zebra.fumbo.transform.a", "zebra-form-call", .55f), ("zebra.fumbo.transform.b", "zebra-form-call", .75f),
            ("zebra.fumbo.summon.a", "zebra-beast-call", .6f), ("zebra.fumbo.summon.b", "zebra-beast-call", .7f),
            ("zebra.tajriba.technique.b", "zebra-paper-fan", .65f), ("zebra.tajriba.technique.ult", "zebra-talisman-raise", 1.6f),
        };

        IEnumerator RelieRest()
        {
            StartCoroutine(WatchDrawn()); float from;
            for (int go = 0; go < 3; go++)
            {   // 元素狂涌: walking right, walking left, jumping
                Clear(); yield return new WaitForSeconds(.3f); At(Stand + (go == 1 ? 6f : 0f), go == 1 ? -1f : 1f); yield return Target(Stand + (go == 1 ? -2f : 8f));
                Use("zebra.ustadi.rapid.b"); yield return new WaitForSeconds(.9f); drawn.Clear(); from = Time.time; var way = go == 1 ? Key.A : Key.D;
                if (go < 2) { yield return Keep(.1f, way); for (int i = 0; i < 5; i++) { yield return Keep(.05f, way, Key.J); yield return Keep(.25f, way); } yield return Hold(.05f, way); }
                else for (int i = 0; i < 2; i++) { yield return Hold(.05f, Key.Space); yield return new WaitForSeconds(.12f); for (int k = 0; k < 2; k++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.15f); } yield return new WaitForSeconds(.6f); }
                string loop = go < 2 ? "zebra-surge-walk" : "zebra-surge-air";
                Say($"{(Pictures(loop).Length >= (go < 2 ? 5 : 2) && !drawn.Any(d => d.clip.StartsWith("zebra-fall-cast")) ? "PASS" : "FAIL")} {loop} {Told(from)}"); yield return new WaitForSeconds(.5f);
            }
            foreach (float face in new[] { 1f, -1f })
            {
                Clear(); yield return new WaitForSeconds(.3f); At(Stand + (face > 0f ? 0f : 6f), face); yield return Target(Stand + (face > 0f ? 4f : 2f)); drawn.Clear(); from = Time.time; Say("J held");
                yield return Hold(1.9f, Key.J); yield return new WaitForSeconds(.9f);
                Say($"{(Pictures("zebra-charge-hold").Length >= 5 && Pictures("zebra-charge-throw").Length >= 4 ? "PASS" : "FAIL")} charge {Told(from)}");
            }
            foreach (var (guide, clip, seconds) in Calls)
            {
                Clear(); yield return new WaitForSeconds(.4f); At(Stand, 1f); yield return Target(Stand + 5f); drawn.Clear(); from = Time.time; Use(guide); yield return new WaitForSeconds(seconds + 1.3f);
                int whole = Hero.assets.Clip(clip) is { } art && art ? art.FrameCount : 99, seen = Pictures(clip).Length; Say($"{(seen >= whole ? "PASS" : "FAIL")} {clip} {seen} of {whole}: {Told(from)}"); yield return new WaitForSeconds(.4f);
            }
            Clear(); yield return new WaitForSeconds(.4f); At(Stand, 1f); yield return Target(Stand + 6f); Use("zebra.tajriba.combo.ult"); yield return new WaitForSeconds(2.4f); drawn.Clear(); from = Time.time; Say("signs");
            for (int i = 0; i < 8; i++) { yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.55f); }
            Say($"{(Pictures("zebra-bagua-4").Length > 3 && Pictures("zebra-bagua-5").Length > 3 ? "PASS" : "FAIL")} signs {Told(from)}"); yield return new WaitForSeconds(.8f);
        }

        /// 元素狂涌 in the air: at nobody near, at one some way off, at one close by, and to the left.
        IEnumerator SurgeInAir()
        {
            foreach (var (way, off) in new[] { (1f, 8f), (1f, 4.5f), (1f, 2f), (-1f, 4.5f) })
            {
                Clear(); yield return new WaitForSeconds(.3f); At(Stand + (way > 0f ? 0f : 6f), way); yield return Target(Stand + (way > 0f ? off : 6f - off));
                Use("zebra.ustadi.rapid.b"); yield return new WaitForSeconds(.9f); float hp = mark.hp; int shots = Shot.Spawned, hits = Shot.Struck; Say($"way {way} off {off}");
                for (int i = 0; i < 2; i++) { yield return Hold(.05f, Key.Space); yield return new WaitForSeconds(.12f); for (int k = 0; k < 2; k++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.15f); } yield return new WaitForSeconds(.6f); }
                yield return new WaitForSeconds(.5f); Say($"{(Shot.Struck > hits ? "PASS" : "FAIL")} way {way} off {off}: {Shot.Spawned - shots} bolts, {Shot.Struck - hits} hits, lost {hp - mark.hp}");
            }
        }

        IEnumerator RelieRestBroken()
        {
            StartCoroutine(WatchDrawn()); float from;
            foreach (var (guide, clip, seconds) in Calls)
            {
                Clear(); yield return new WaitForSeconds(.3f); At(Stand, 1f); yield return Target(Stand + 8f);
                drawn.Clear(); from = Time.time; Dev.SetGod(false); Use(guide); yield return new WaitForSeconds(seconds * .5f); Hero.TakeHit(3, Hero.X + 2f, true); yield return new WaitForSeconds(.5f); Dev.SetGod(true);
                int last = drawn.FindLastIndex(d => d.clip == clip);
                Say($"{(last >= 0 && drawn[^1].clip != clip ? "PASS" : "FAIL")} {guide} struck: {Told(from)}"); yield return new WaitForSeconds(1.4f);
            }
            for (int go = 0; go < 4; go++)
            {   // a held charge: struck, walked, hopped back, jumped
                Clear(); yield return new WaitForSeconds(.3f); At(Stand, 1f); yield return Target(Stand + 8f); drawn.Clear(); from = Time.time;
                yield return Keep(.7f, Key.J);
                if (go == 0) { Dev.SetGod(false); Hero.TakeHit(3, Hero.X + 2f, true); yield return Keep(.4f, Key.J); Dev.SetGod(true); }
                else yield return Keep(.4f, Key.J, go == 1 ? Key.D : go == 2 ? Key.L : Key.Space);
                bool left = drawn.Count > 0 && drawn.Any(d => d.clip == "zebra-charge-hold") && drawn.Any(d => d.at - from > .7f && d.clip != "zebra-charge-hold");
                yield return Hold(.05f, Key.J); yield return new WaitForSeconds(1.2f);
                Say($"{(left ? "PASS" : "FAIL")} charge {(go == 0 ? "struck" : go == 1 ? "walked" : go == 2 ? "hopped back" : "jumped")}: {Told(from)}");
            }
            Clear();
        }

        BuckSkillCombat WornFight => (Hero.Kit as BuckKit).Combat;
    }
}
#endif
