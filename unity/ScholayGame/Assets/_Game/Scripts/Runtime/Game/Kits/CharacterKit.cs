using UnityEngine;

namespace ScholayGame
{
    /// Attribute of one shot, decided just before it is fired (form element / status, special rounds ...).
    public struct BulletMod
    {
        public Element element;
        public StatusDef status;
        public int stacks;
        public int extraPierce;
        public Color? color;
    }

    /// A character's signature mechanics (SYSTEMS.md 三). One instance per character, created on first use and kept
    /// across character switches, so e.g. the rhino's chamber choice is remembered.
    /// Each kit gives its character three starting skills (skills page: U, then 1-0) and may change every shot (OnFire).
    public abstract class CharacterKit
    {
        protected readonly PlayerController P;
        protected CharacterKit(PlayerController p) { P = p; }

        /// One-line status for the HUD (null = nothing to show).
        public virtual string Title => null;
        /// 0..1 for the HUD bar, or -1 for no bar.
        public virtual float GaugeFraction => -1f;
        public virtual Color GaugeColor => Color.white;

        public virtual void Enter() { }
        public virtual void Exit() { }
        public virtual void Tick(float dt) { }
        public virtual void OnFire(ref BulletMod b) { }
        /// The character's skills, in slot order.
        public virtual System.Collections.Generic.IReadOnlyList<Skill> Skills => null;
        internal virtual Skill PracticeSkill(string id) => null;

        internal int GuideChoice { get; private set; } = -1;
        protected System.Collections.Generic.IReadOnlyList<Skill> GuideSkills { get; private set; }
        internal bool KnowsGuide(string id) => id != null && P.Def != null &&
            PracticeSkillBook.TryFind(P.Def.id, id, out int route, out int stage) &&
            (P.AllGuideSkills || RhinoSpecialization.Includes(GuideChoice, P.Def.id, route, stage));

        /// In play the skills are exactly the nine-slot row (SkillLoadout); the kit's older starter skills are left out.
        internal virtual void Equip(int choice)
        {
            if (!ChangeChoice(choice)) return;
            var equipped = new Skill[RhinoSpecialization.SlotCount];
            RhinoSpecialization.Fill(equipped, choice, P.Def.id, (route, stage) =>
                PracticeSkill(PracticeSkillBook.GuideId(P.Def.id, route, stage)));
            GuideSkills = equipped;
        }

        protected virtual System.Collections.Generic.IReadOnlyList<Skill> StarterSkills => null;
        protected bool ChangeChoice(int choice)
        {
            if (choice < 0 || choice > RhinoSpecialization.MaxChoice || choice == GuideChoice) return false;
            GuideChoice = choice;
            return true;
        }

        public static CharacterKit Create(string id, PlayerController p) => id switch
        {
            "gorilla" => new BuckKit(p),
            "rhino" => new RhinoKit(p),
            "giraffe" => new YamiKit(p),
            "zebra" => new WizardKit(p),
            _ => null,
        };

        /// Little "not now" puff when something is refused.
        protected void Fizz(string why = null)
        {
            if (why != null) P.Say(why);
            FxClip.Play("hop-dust", P.Center, P.Body.SortingOrder + 9, width: .8f, seconds: .35f, share: true);
            GameAudio.Action(GameAudio.Cue.Denied, P.X);
        }
    }
}
