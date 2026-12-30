using UnityEngine;

namespace ScholayGame
{
    /// One swing of the K melee (the 手刀, and each hero's own take on it): how far and how high it reaches, what it deals,
    /// when it lands and how it is drawn, worked out in one place (PlayerController.MeleeStrikeFor). The swing's motion
    /// (MeleeTick), its hits (StrikeMelee), its marks (MeleeFx) and the developer hit box (DevMode) all read it, so range
    /// growth changes `reach` once and the hit box, the lunge and the drawn arc follow; a light effect for the swing hangs
    /// on MeleeFx.Swung, which every machine raises with the swing's element and growth.
    internal struct MeleeStrike
    {
        public int stage;           // 0, 1, 2 (3 for 巴克's sweep); 0 in the air
        public bool airborne, finisher;

        // ---- where it hits, from the hero's centre along its facing
        public float reach;         // far edge in front, to an enemy's near face
        public float behind;        // still hit this far behind the centre (a foe pressed against the back)
        public float depth;         // half the depth band
        public float height;        // how far above or below the hero's own height
        public float growth;        // reach over the ungrown reach for this stage (1 = none); marks scale with it

        // ---- what it deals
        public int damage;          // centre of a ±4 roll
        public HitType hit;
        public float knock, shake;

        // ---- when (seconds since the swing began, at attack speed 1: PlayerController.SwingPace): wind-up ends and the hit lands at `strike`, the lunge runs to
        // `impact`, the impact pose holds to `recover`, free again at `end`
        public float strike, impact, recover, end;
        public float lunge;         // ground covered between strike and impact
        public bool leanIn;         // 巴克: the weight shifts onto the leading limb from early in the wind-up instead

        // ---- how it looks
        public MeleeStyle style;
        public Element element;
        /// The swing light's colour: the round a finisher spends (3b); clear (alpha 0) for the plain light.
        public Color tint;

        /// Whether this swing reaches `e`; `ahead` is how far in front of the hero it stands.
        public bool Covers(PlayerController hero, Enemy e, out float ahead)
        {
            ahead = (e.X - hero.Body.x) * hero.Facing;
            // a scaled-up enemy is hit at its near face, not at its centre
            return ahead >= -behind && ahead - e.Girth <= reach && Mathf.Abs(e.Depth - hero.Body.depth) <= depth &&
                   Mathf.Abs(e.Height - hero.Body.height) <= height;
        }
    }

    public partial class PlayerController
    {
        /// Reach added to every K swing, for trying out range growth from the tuning panel. Growth from attributes or
        /// rewards belongs in MeleeReachGrowth.
        public static float MeleeReachBonus = 0f;

        /// Reach this hero has grown beyond its own: 雅美's practice so far; attribute growth goes here (12-17 lead: the
        /// melee's range is meant to grow, and its light effects with it).
        float MeleeReachGrowth => MeleeReachBonus + (Kit is YamiKit yami && yami.Practice ? yami.Practice.ReachBonus : 0f);

        internal MeleeStrike MeleeStrikeFor(int stage, bool airborne)
        {
            var clip = airborne ? (c.airMelee ? c.airMelee : c.melee) : MeleeClip(stage);
            bool finisher = !airborne && stage == LastMeleeStage;
            float ungrown = Def.meleeRange * (Brawler ? 1.3f : 1f) + Mathf.Min(stage, 2) * .22f;
            float reach = ungrown + MeleeReachGrowth;
            var s = new MeleeStrike
            {
                stage = stage, airborne = airborne, finisher = finisher,
                reach = reach, behind = .3f, depth = .5f, height = 1.4f + Mathf.Min(stage, 2) * .25f,
                growth = ungrown > 0f ? Mathf.Max(.5f, reach / ungrown) : 1f,
                damage = Mathf.RoundToInt(Def.meleeDamage * (1f + stage * 0.2f)),
                hit = MeleeHitType(stage, airborne),
                knock = finisher ? (Def.ThrowsBall ? 2.6f : 8f) : 2.5f, shake = finisher ? 0.2f : 0.12f,
                style = MeleeFx.Style(this), element = BulletElement,
            };
            // Clips with 4 key poses (wind-up, strike, impact, recover) get a readable rhythm: a visible wind-up, the hit on
            // the strike frame with a short lunge, the impact pose held a moment. Older 3-pose clips keep the quick timing.
            bool four = clip && clip.FrameCount >= 4;
            s.strike = four ? MeleeWindup : 0.10f;
            s.impact = four ? MeleeWindup + 0.08f : 0.24f;
            s.recover = four ? s.impact + MeleeImpactHold : 0.42f;
            s.end = four ? s.recover + 0.16f : 0.42f;
            s.lunge = (four ? 4.5f : 2.2f) * (s.impact - s.strike);
            if (Kit is BuckKit { Combat: var armour })
            {
                s.strike = finisher ? .18f : stage == 0 ? .075f : .11f;
                s.impact = s.strike + (finisher ? .14f : .11f);
                s.end = s.impact + (finisher ? .21f : .13f);
                s.lunge = finisher && buckSweep ? .86f : finisher ? .20f : .16f;
                s.leanIn = true;
                if (armour) armour.ArmorStrike(ref s);
            }
            if (Kit is YamiKit { Practice: var card } && card) s.damage = Mathf.RoundToInt(s.damage * card.FormStrike);
            return s;
        }

        /// 攻速 on the moves that are not J (主创 12-24): how much faster the K swings and the 速射 beats go. Attack speed, but
        /// no faster than PaceMax (牛犀犀's 狂热 alone more than doubles it, and a swing could not be read) nor slower than PaceMin.
        internal const float PaceMin = .85f, PaceMax = 1.5f;
        internal float ActionPace => Mathf.Clamp(Stats.Get(Stat.AttackSpeed), PaceMin, PaceMax);
        /// The K swing's: his or her own K, and 巴克's in the two heavy armours. 猿之重械's fists and 热烈's spirits keep their own time.
        internal float SwingPace => Kit is BuckKit { Combat: { InRig: true } } || Kit is WizardKit && TimedForm != null ? 1f : ActionPace;
        float meleePace = 1f;   // the running swing's, taken as it starts: a swing keeps its speed to its end

        internal float MeleeReach(int stage) => MeleeStrikeFor(stage, false).reach;
    }
}
