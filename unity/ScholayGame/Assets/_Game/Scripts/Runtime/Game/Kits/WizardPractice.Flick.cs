using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 剑挑 (J+L 居合, zebra.ustadi.rapid.core, M3; the name is not final): the staff flicks up from below with almost no
    // wind-up while Relie hops back a small step (IaiHop). The flick launches whoever is right in front of her and
    // throws a crescent of force forward that launches everyone along its path. It took the J+L slot from 元素倾泻,
    // which was deleted 12-21 (its feel went into 元素狂涌).
    internal sealed partial class WizardPractice
    {
        const string StaffFlickClip = "zebra-sword-peach-staff-flick";
        // game-assets/zebra-sword-peach-staff-flick.json step_back: the step back over frames 2–6 and the hop over 2–5. The
        // art steps about 50 px; the code keeps IaiHop's distance, the short step of the staff (12-18 lead)
        static readonly Vector2Int StaffFlickStep = new(2, 6), StaffFlickHop = new(2, 5);
        internal const float FlickReach = 1.7f, CrescentReach = 6.5f, CrescentSpeed = 15f;
        const int FlickDamage = 26, CrescentDamage = 20;
        static readonly Color CrescentTint = new Color32(196, 172, 255, 255);
        bool flicking;

        /// Enemies the last 剑挑's crescent launched, for tests.
        internal int CrescentHits { get; private set; }

        bool StaffFlick(string id)
        {
            if (flicking || hero.State == PlayerState.Air || hero.Body.height > .05f) return false;
            var clip = hero.assets.Clip(StaffFlickClip);
            if (!clip) return false;
            StartCoroutine(StaffFlickMove(clip, RunSkillTuning.Power(hero.RunSkillLevel(id))));
            return true;
        }

        IEnumerator StaffFlickMove(LayeredClip clip, float power)
        {
            flicking = true;
            hero.CancelRangedInput();
            float face = hero.Facing, end = clip.FrameStart(clip.FrameCount);
            float release = clip.FrameStart(Mathf.Max(0, clip.projectileReleaseFrame));
            var hop = new IaiHop(hero, clip, StaffFlickStep, StaffFlickHop);
            bool released = false;
            for (float t = 0f; t < end; t += Time.deltaTime)
            {
                if (!Active || hero.State is PlayerState.Hurt or PlayerState.Down) { flicking = false; yield break; }
                hop.Tick(t);
                hero.PracticePose(clip, t / end);
                if (!released && t >= release)
                {
                    released = true;
                    var at = At;
                    FxClip.Play("trail-arc", Floor.Point(at.x + face * .6f, at.y, .95f + hero.Body.height), hero.Body.SortingOrder + 10,
                        width: 1.5f, angle: 75f * face, flip: face < 0f, tint: CrescentTint, seconds: .22f, share: true);
                    Area(at + Vector2.right * face * FlickReach * .5f, FlickReach * .5f, .55f, Mathf.RoundToInt(FlickDamage * power),
                        Element.None, HitType.Launch);
                    StartCoroutine(Crescent(at, face, Mathf.RoundToInt(CrescentDamage * power)));
                    GameAudio.Action(GameAudio.Cue.SwingHeavy, hero.X, 1.15f);
                }
                yield return null;
            }
            hop.Finish();
            flicking = false;
        }

        // The crescent starts past the flick's reach, so the one the staff launched is not hit twice. The clip's slash is
        // a flat arc bulging up; turned on end it bulges forward, and it plays once over the flight, swelling and
        // thinning out where its reach ends.
        IEnumerator Crescent(Vector2 from, float face, int damage)
        {
            var struck = new HashSet<Enemy>();
            CrescentHits = 0;
            FxClip.Play("slash-crescent", Floor.Point(from.x + face * FlickReach, from.y, .75f), Floor.Order(from.y) + 12, width: 1.35f,
                angle: -80f * face, flip: face < 0f, first: 1, seconds: (CrescentReach - FlickReach) / CrescentSpeed, fade: .06f,
                velocity: new Vector2(face * CrescentSpeed, 0f), tint: CrescentTint, share: true);
            float travelled = FlickReach;
            while (travelled < CrescentReach && Active)
            {
                yield return null;
                float before = travelled;
                travelled = Mathf.Min(CrescentReach, travelled + CrescentSpeed * Time.deltaTime);
                foreach (var e in Enemy.AttackTargets.ToArray())
                {
                    if (!e || !e.Alive || struck.Contains(e) || e.Height > 1.6f || Mathf.Abs(e.Depth - from.y) > .5f) continue;
                    float ahead = (e.X - from.x) * face;
                    if (ahead + e.halfWidth < before || ahead - e.halfWidth > travelled) continue;
                    struck.Add(e);
                    CrescentHits++;
                    Hit(e, damage, Element.None, HitType.Launch);
                }
            }
        }
    }
}
