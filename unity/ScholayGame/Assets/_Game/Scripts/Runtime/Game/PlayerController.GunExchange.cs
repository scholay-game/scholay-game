using UnityEngine;

namespace ScholayGame
{
    // 巴克's side of changing guns with 装弹手 (BuckGunExchange): what his hands and his jump allow, and the picture laid over his
    // own move. He walks, turns, jumps and rolls through it as he likes.
    public sealed partial class PlayerController
    {
        /// Below this, on the way down, he lands before he changes guns.
        const float TossHeight = .55f;
        bool exchangeHangSpent;   // one wait in the air a jump

        internal bool HandsFreeInAir => State == PlayerState.Air && !backHopping && !airPunching && airSlashTime <= 0f && CastingSkill == null;
        internal bool HandsFreeOnGround => State is PlayerState.Free or PlayerState.Attack && !InCatchStance && CastingSkill == null;
        internal bool CanTossGuns => HandsFreeInAir && (vz > 0f || hover > 0f && pausedVz > 0f || body.height >= TossHeight);

        /// The wait for the gun in this jump, if it has not been taken yet; the wings hold him up without one.
        internal bool TakeExchangeHang()
        {
            if (exchangeHangSpent || Kit is BuckKit { Combat: { WingsHolding: true } }) return false;
            return exchangeHangSpent = true;
        }

        /// The last shot is over: its recoil and its stop in the air give way to the change of guns.
        internal void LowerForExchange()
        {
            if (State == PlayerState.Attack) { State = PlayerState.Free; seqIndex = -1; groundReleaseClip = null; }
            if (State == PlayerState.Air && hover > 0f) { hover = 0f; vz = pausedVz; airReleaseClip = null; }
            Armed = true;
            stowAfterCast = false;
            sheathe = SheatheSeconds;
        }

        void ShowExchange()
        {
            if (State != PlayerState.Air) exchangeHangSpent = false;
            if (Kit is not BuckKit { Combat: var combat } || !combat) return;
            bool onFoot = State == PlayerState.Free && Moving && anim.Clip;
            if (!combat.ExchangePose(State == PlayerState.Air, onFoot, onFoot && anim.Clip == c.walk ? view.frame : 0, out var clip, out int frame)) return;
            Armed = showWeapon = true;
            sheathe = SheatheSeconds;
            if (onFoot)
            {   // laid over his walk, which goes on underneath: the same step before, during and after. He does not break into a run
                moveTime = 0f;
                view.clip = clip;
                view.frame = frame;
            }
            else Frame(clip, frame);
        }
    }
}
