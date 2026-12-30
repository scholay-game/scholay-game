using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    // 两仪掌法 (zebra.tajriba.combo.core, 0.2.0 M3; planning/四角色主流派局内成长.md, Tb · K+L): 阴 and 阳 in one technique.
    //   阴 is her normal K (PlayerController.StrikeMelee asks YinStrike). Each K that reaches an enemy lays one 阴 on it
    //      (every enemy counts its own) and, 阴 laid, loses 1/8 of its damage for each 阴 there: 7/8 with the first,
    //      nothing from the 8th on.
    //   阳 is K+L: she slides a short step forward and strikes with the palm. Everyone it reaches takes 40, plus 24 for
    //      each 阴 it sets off (8 at most), and loses its 阴, so her K hits them in full again.
    //   An enemy that takes no K for 3 seconds drops its 阴 the same way (YinMark's duration; every K restarts it).
    // The black fists of 少阳拳 and 少阴拳 lay the same 阴 and their white fists set it off (WizardPractice.OnStrike).
    internal sealed partial class WizardPractice
    {
        internal const string PalmsId = "zebra.tajriba.combo.core";
        internal const string YangPalmClip = "zebra-sword-peach-yang-palm";
        internal const int YinLayers = 8, YangBase = 40, YangPerLayer = 24;
        // the step forward, how far in front the palm reaches, and the gap she keeps to whoever stands in the way
        internal const float YangSlide = .9f, YangReach = 1.5f, YangGap = .45f;
        /// 主创 12-22「两仪掌法不需要单独起手……施法动作做到很快」: the palm lands this soon after the press (the clip's
        /// frames up to its impact play squeezed into it); the follow-through after the hit plays at its own pace.
        internal const float YangWindup = .08f;
        bool palming;

        /// For tests: the share of the last normal K that its 阴 left, and the enemies the last 阳掌 struck with the 阴 it
        /// set off on them.
        internal float LastYinScale { get; private set; } = 1f;
        internal int YangPalmHits { get; private set; }
        internal int YangPalmLayers { get; private set; }
        internal static int YinOn(Enemy e) => e && e.Status ? e.Status.Stacks(YinMark) : 0;

        /// A normal K reaching `e`, before its damage is dealt: with 两仪掌法 learned it lays one 阴 there and returns the
        /// share of the blow left; otherwise 1.
        internal float YinStrike(Enemy e)
        {
            if (!Active || !e || !e.Alive || !e.Status || !Knows(PalmsId)) return 1f;
            e.Status.Apply(YinMark, 1, hero);
            return LastYinScale = 1f - Mathf.Min(YinLayers, YinOn(e)) / (float)YinLayers;
        }

        bool YangPalm(string id)
        {
            if (palming || flicking || hero.State == PlayerState.Air || hero.Body.height > .05f) return false;
            var clip = hero.assets.Clip(YangPalmClip);
            if (!clip) return false;
            StartCoroutine(YangPalmMove(clip, RunSkillTuning.Power(hero.RunSkillLevel(id))));
            return true;
        }

        IEnumerator YangPalmMove(LayeredClip clip, float power)
        {
            palming = true;
            hero.CancelRangedInput();
            float face = hero.Facing, end = clip.FrameStart(clip.FrameCount);
            // game-assets/zebra-sword-peach-yang-palm.json: the palm lands on its impact_frame; she slides from pose 1 up to it
            float strike = clip.FrameStart(Mathf.Clamp(clip.impactFrame > 0 ? clip.impactFrame : 4, 1, clip.FrameCount - 1));
            float slideFrom = clip.FrameStart(1), slid = 0f;
            bool struck = false;
            // the clip's time t runs fast up to the strike (YangWindup in game time), then at its own pace
            float fast = strike > YangWindup ? strike / YangWindup : 1f;
            for (float t = 0f; t < end; t += Time.deltaTime * (t < strike ? fast : 1f))
            {
                if (!Active || hero.State is PlayerState.Hurt or PlayerState.Down) { palming = false; yield break; }
                float want = YangSlide * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(slideFrom, strike, t)) - slid;
                if (want > 0f) { slid += want; Slide(face, want); }
                hero.PracticePose(clip, t / end);
                if (!struck && t >= strike) { struck = true; YangStrike(face, power); }
                yield return null;
            }
            palming = false;
        }

        /// Slides up to `distance` along `face`, stopping YangGap short of whoever stands in front on her depth line.
        void Slide(float face, float distance)
        {
            foreach (var e in Enemy.AttackTargets)
            {
                if (!e || !e.Alive || e.LetsPast || e.Height > 1.6f || Mathf.Abs(e.Depth - hero.Depth) > .45f) continue;
                float ahead = (e.X - hero.X) * face;
                if (ahead >= 0f) distance = Mathf.Min(distance, Mathf.Max(0f, ahead - e.halfWidth - YangGap));
            }
            if (distance <= 0f) return;
            hero.Body.x = Clamp(At + Vector2.right * face * distance).x;
            hero.Body.Sync();
        }

        /// The palm lands on everyone in front of her on her depth line and sets off their 阴.
        void YangStrike(float face, float power)
        {
            var at = At;
            FxClip.Play("blast-wind", Floor.Point(at.x + face * .9f, at.y, .95f + hero.Body.height), hero.Body.SortingOrder + 10,
                width: 1.7f, flip: face < 0f, tint: Bone, share: true);
            GameAudio.Action(GameAudio.Cue.SwingHeavy, hero.X, 1.1f);
            YangPalmHits = YangPalmLayers = 0;
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e || !e.Alive || e.Height > 1.6f || Mathf.Abs(e.Depth - at.y) > .55f) continue;
                float ahead = (e.X - at.x) * face;
                if (ahead + e.halfWidth < -.2f || ahead - e.halfWidth > YangReach) continue;
                int layers = Mathf.Min(YinLayers, YinOn(e));
                if (e.Status) e.Status.Clear(YinMark);
                Hit(e, Mathf.RoundToInt((YangBase + YangPerLayer * layers) * power), Element.None, HitType.Heavy);
                if (layers > 0) Flash(AtEnemy(e), Bone, .6f + .1f * layers, .8f);   // the 阴 going off, bigger the more there were
                YangPalmHits++;
                YangPalmLayers += layers;
            }
            if (YangPalmLayers > 0)
            {
                GameAudio.Action(GameAudio.Cue.StatusBurst, hero.X, 1.2f);
                GameFeel.Shake(.06f + .01f * Mathf.Min(YangPalmLayers, 12), .12f);
            }
        }
    }
}
