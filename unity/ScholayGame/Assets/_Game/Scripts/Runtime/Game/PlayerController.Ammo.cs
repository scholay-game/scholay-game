using UnityEngine;

namespace ScholayGame
{
    // 3b: bullets carry an attribute when it triggers (主创 12-20, AmmoLoadout). Every J shot asks here once, however many
    // bullets leave with it (a double barrel): all of them carry the same. The K combo's finisher asks too.
    public partial class PlayerController
    {
        AmmoLoadout rounds;
        public AmmoLoadout Rounds
        {
            get
            {
                if (rounds == null) { rounds = new AmmoLoadout(this); MagazineHint.For(this); }
                return rounds;
            }
        }

        /// The last spread shot's pellets, for the checks (null: it was a plain one).
        internal AmmoRound[] LastPellets { get; private set; }
        /// What the last shot or finisher carried, for the checks (null: nothing).
        internal AmmoRound LastRound { get; private set; }

        bool volleyOpen, volleyAsked;
        AmmoRound volleyRound;
        AmmoSpread volleySpread;

        void OpenVolley() { volleyOpen = true; volleyAsked = false; }
        void CloseVolley() { volleyOpen = false; }

        void LoadAmmo(ref BulletMod b)
        {
            if (!volleyOpen || !volleyAsked)
            {
                volleyAsked = true;
                int triggers = Rounds.Triggers;
                Rounds.Next(LastRangedPower > 1f, out volleyRound, out volleySpread);
                LastRound = volleyRound ?? volleySpread?.Whole();
                LastPellets = null;
            }
            b.round = volleyRound;
            b.mix = volleySpread;
        }

        /// What one shot of 雅美's or 热烈's 速射 carries (null: a plain one), by J's rules (主创 12-24): asked once a shot, however
        /// many arrows or bolts leave with it, and once a blow for the swords and the falling bolts.
        internal AmmoRound NextSkillRound()
        {
            Rounds.Next(false, out var round, out var spread);
            LastPellets = null;
            return LastRound = round ?? spread?.Whole();
        }

        /// What a K finisher carries (null: nothing, or another hit of the combo). It can trigger, and it uses up a shot of a run.
        AmmoRound MeleeRound(in MeleeStrike s)
        {
            if (!s.finisher) return null;
            int triggers = Rounds.Triggers;
            Rounds.Next(false, out var round, out var spread);
            LastRound = round ?? spread?.Whole();
            return LastRound;
        }
    }
}
