using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    // 出手动作 (主创 12-21): 纸人阵 scatters the paper men off her hand like a hand of cards, 符咒之门 pushes the gate out of an
    // open palm and 爆炸符 slaps the talisman on. Each plays its drawn gesture on the ground while the move goes off; the
    // timing of the moves themselves is unchanged (the gesture starts a frame before its release, so the release lands
    // on the drawn throw). In the air, in another clip's move or with no art, nothing is shown.
    internal sealed partial class WizardPractice
    {
        internal const string PaperThrowClip = "zebra-paper-throw", TalismanGateClip = "zebra-talisman-gate", SealSlapClip = "zebra-seal-slap";
        bool releasing;

        // 起手和出手 (12-25, scripts/pixellab_relie_motions.py): one clip a move. Up to its impact frame it is the wind-up, stretched
        // over the cast time (SkillCastPresentation); from there HeaveSettle plays the rest as the move goes off, a picture only.
        const string FireGateClip = "zebra-fire-gate-open", PillarClip = "zebra-pillar-call", RecallClip = "zebra-recall-gate",
            WoodClip = "zebra-wood-gate", TrigramClip = "zebra-bagua-gate", ElementGateClip = "zebra-element-gate-open",
            GroundFireClip = "zebra-ground-fire", SealGuardClip = "zebra-seal-guard",
            FormCallClip = "zebra-form-call", BeastCallClip = "zebra-beast-call", PaperFanClip = "zebra-paper-fan", TalismanRaiseClip = "zebra-talisman-raise";   // wind-ups only

        internal static LayeredClip Windup(GameAssets assets, string skillId) => skillId switch
        {
            "zebra.fumbo.transform.ult" => assets.Clip(WoodClip),
            "zebra.fumbo.summon.ult" => assets.Clip(RecallClip),
            "zebra.ustadi.rapid.ult" => assets.Clip(ElementGateClip),
            "zebra.ustadi.charge.ult" => assets.Clip(FireGateClip),
            "zebra.tajriba.technique.a" => assets.Clip(PillarClip),
            "zebra.tajriba.combo.ult" => assets.Clip(TrigramClip),
            "zebra.fumbo.transform.a" or "zebra.fumbo.transform.b" => assets.Clip(FormCallClip),
            "zebra.fumbo.summon.a" or "zebra.fumbo.summon.b" => assets.Clip(BeastCallClip),
            "zebra.tajriba.technique.b" => assets.Clip(PaperFanClip),
            "zebra.tajriba.technique.ult" => assets.Clip(TalismanRaiseClip),
            _ => null
        };

        void Settle(string clipId, System.Func<bool> over = null) => StartCoroutine(HeaveSettle(hero.assets.Clip(clipId), over));

        /// 木之灵: she flings the gate forward, then is gone into it.
        void ThrowWoodGate(float progress)
        {
            var clip = hero.assets.Clip(WoodClip);
            if (!clip) { hero.ShowWizardToss(progress); return; }
            hero.PracticeFrame(clip, Mathf.Min(clip.impactFrame + (int)(progress * 3f), clip.FrameCount - 1));
        }

        /// 爆炸符's guard while K is held: a talisman between two fingers in front of her, held on the last picture.
        internal LayeredClip SealGuard => hero.assets.Clip(SealGuardClip);

        void ReleaseMotion(string clipId)
        {
            if (releasing || flicking || palming || fisting || hero.State == PlayerState.Air || hero.Body.height > .05f) return;
            var clip = hero.assets.Clip(clipId);
            if (!clip) return;
            StartCoroutine(ReleaseMotionPlay(clip));
        }

        IEnumerator ReleaseMotionPlay(LayeredClip clip)
        {
            releasing = true;
            hero.CancelRangedInput();
            int release = clip.projectileReleaseFrame >= 0 ? clip.projectileReleaseFrame : Mathf.Max(0, clip.impactFrame);
            float from = clip.FrameStart(Mathf.Max(0, release - 1)), end = clip.FrameStart(clip.FrameCount);
            for (float t = from; t < end; t += Time.deltaTime)
            {
                if (!Active || hero.State is PlayerState.Hurt or PlayerState.Down) break;
                hero.PracticePose(clip, t / end);
                yield return null;
            }
            releasing = false;
        }
    }
}
