using UnityEngine;

namespace ScholayGame
{
    /// 起手 (待定清单 5 第 15、16、22–26 条, the lead 12-19). The floor warnings of every grunt's and elite's move, and of a
    /// boss's Bite and Charge, are no longer drawn: the marked area is still there (it is what the move hits, LAN ends it
    /// and the statistics bot steps out of it), only unseen (forceRenderingOff, which LAN does not send either). Instead
    /// each wind-up plays its own sound as it begins and flashes the body just before the strike, white for an ordinary
    /// move and red for a heavy one. A boss that has turned 狂暴 glows red.
    public partial class Enemy
    {
        /// How long before the strike the flash comes.
        internal const float WindupFlashLead = .15f;
        /// How much of the body's own colours the flash covers as it comes and as the blow falls (主创 12-20: half of what it
        /// was, so that the pose is read through it).
        internal const float WindupFlashPeak = .42f, WindupFlashEnd = .15f;
        /// A boss is big and dark: in linear light .42 of white left nothing of it but a white shape (12-24).
        /// And .18 still turned a black one into one flat colour for a few frames.
        internal const float BossFlashPeak = .08f, BossFlashEnd = .03f;
        static readonly Color WindupRed = new Color(1f, .14f, .1f, 1f);

        float windupFlashAt = -1f, windupFlashAge = -1f, windupFlashLength;
        bool windupRed;

        /// For checks: the wind-ups' flashes so far, whether the last was red, when it came (seconds before the strike)
        /// and the last wind-up's sound.
        internal int WindupFlashes { get; private set; }
        internal bool WindupFlashRed => windupRed;
        internal float WindupFlashCameAt { get; private set; }
        internal GameAudio.Cue? WindupCue { get; private set; }

        /// The warning on the floor is not drawn: every move but a boss's, and a boss's Bite and Charge.
        bool WarningUnseen => !isBoss || (bossMove != null && (bossMove.kind == BossMoveKind.Bite || bossMove.kind == BossMoveKind.Charge || bossMove.kind == BossMoveKind.Gaze || bossMove.kind == BossMoveKind.Roll || (bossMove.kind == BossMoveKind.Own && kit.Unseen(bossMove)) || PrinceKind(bossMove.kind)));

        /// A wind-up begins (the timer is already set): its sound now, its flash `WindupFlashLead` before the strike.
        void BeginWindup(GameAudio.Cue? cue, bool heavy, float pitch = 1f)
        {
            windupRed = heavy;
            windupFlashAge = -1f;
            windupFlashAt = isBoss && kit != null && bossMove != null && !kit.Flashes(bossMove) ? -1f : Mathf.Min(timer, WindupFlashLead);
            if (cue == null) return;   // a move with a sound of its own (绕后偷袭's bell, 闪现's rift)
            WindupCue = cue;
            GameAudio.Action(cue.Value, body.x, pitch);
        }

        /// A wind-up sound on its own (闪现's rift comes partway through its wind-up; each ring of 王子's 罚站), as loud as BeginWindup's.
        void BeginWindupSound(GameAudio.Cue cue, float pitch = 1f)
        {
            WindupCue = cue;
            GameAudio.Action(cue, body.x, pitch);
        }

        /// Every frame: the flash starts when the wind-up's timer comes down to its moment and lasts until the strike.
        void WindupFlashTick(float dt)
        {
            if (windupFlashAt < 0f) return;
            if (windupFlashAge < 0f)
            {
                if (State != EnemyState.Windup) { windupFlashAt = -1f; return; }
                if (timer > windupFlashAt) return;
                windupFlashAge = 0f; windupFlashLength = Mathf.Max(.12f, timer);
                WindupFlashes++; WindupFlashCameAt = timer;
                return;
            }
            if ((windupFlashAge += dt) >= windupFlashLength) windupFlashAt = windupFlashAge = -1f;
        }

        /// The same flash inside a strike, for a blow that starts later than its wind-up ends (猿骑士 at the wall).
        internal void FlashNow(float length)
        {
            windupRed = true; windupFlashAt = windupFlashAge = 0f; windupFlashLength = length;
            WindupFlashes++; WindupFlashCameAt = length;
        }

        void EndWindupFlash() => windupFlashAt = windupFlashAge = -1f;

        /// The body's flash this frame: a wind-up's first, then the small start as it notices a hero, then an enraged boss's
        /// red glow. Being hit does not colour the body (主创 12-20): only signals do.
        void FlashView()
        {
            if (windupFlashAge >= 0f)
            {
                view.flash = Mathf.Lerp(isBoss ? BossFlashPeak : WindupFlashPeak, isBoss ? BossFlashEnd : WindupFlashEnd, windupFlashAge / windupFlashLength);
                view.flashColor = windupRed ? WindupRed : Color.white;
                return;
            }
            if (PrinceGlow(out float glow)) { view.flash = glow; view.flashColor = GoldFlash.Mane; return; }
            if (PupaGlow(out glow)) { view.flash = glow; view.flashColor = Amber; return; }
            if (kit != null && kit.Glow(out glow, out var lit)) { view.flash = glow; view.flashColor = lit; return; }
            if (noticeFlash > 0f) { view.flash = .275f; view.flashColor = Color.white; return; }
            if (Hasted && State != EnemyState.Dead)
            {
                // for as long as it presses: low enough that its outline and clothes keep their own colours, and always below BossFlashPeak,
                // so that a wind-up still brightens it
                view.flash = .03f + .015f * Mathf.Sin(Time.time * 5f);
                view.flashColor = WindupRed;
                return;
            }
            view.flash = 0f; view.flashColor = Color.white;
        }
    }
}
