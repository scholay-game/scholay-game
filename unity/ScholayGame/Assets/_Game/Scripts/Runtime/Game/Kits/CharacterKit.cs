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
        /// What a single-shot hero's bullet (雅美, 热烈) carries while the attribute is triggered (3b); null: a plain one.
        public AmmoRound round;
        /// A spread hero's triggered shot: its affixes over the pellets by the ratio; null: a plain one.
        public AmmoSpread mix;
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
        /// 长按 K 接招: the stance's pose `held` seconds after it formed; null keeps the swing's wind-up pose.
        internal virtual (LayeredClip clip, int frame)? CatchPose(float held) => null;
        /// 被动「多一个随从」(PlayerController.AddFollower): one more of the summon core's creatures where `victim` fell.
        internal virtual bool AddFollower(Enemy victim) => false;
        /// The passive's followers still on the field.
        internal virtual int Followers => 0;
        /// The follower AddFollower just made (its GameObject), for the shared fuse (FollowerFuse): 6 s, blink, blast.
        internal virtual GameObject LastFollower => null;
        /// Take one follower away (its fuse ran out): the kit's own list and bookkeeping; the fuse destroys the object.
        internal virtual void DropFollower(GameObject follower) { }
        internal virtual void ClearFollowers() { }
        /// The hero walks into another room alone (co-op, LanWorld.WalkAlone): everything it has called goes with it at once, the
        /// guests' copies too, and the summon moves can be cast again, as in a new room.
        internal virtual void LeaveRoom() { }
        /// A form stands in for the hero: her own sprites are hidden, her floor shadow stays. Co-op guests hide their
        /// copy of her the same way (LanWorld's ActorFrame.concealed).
        internal virtual bool Concealed => false;
        /// What stands there instead of the hero then, or beside her (its shape is the shadow's, FloorShadow).
        internal virtual SpriteRenderer FormBody => null;
        /// The kit has the hero for a move of its own (an aim, a form, a hop): the arrows do not walk it and J does not
        /// shoot. A co-op guest does not run its own copy of the hero ahead of the host then (ActorFrame.skillBusy).
        internal virtual bool OccupiesControls => false;
        /// The hero stands where it is while the arrows steer something else (雅美's drawn bow and its landing mark).
        /// A co-op guest does not walk its own copy of the hero ahead of the host then (ActorFrame.rooted).
        internal virtual bool Rooted => false;

        int equippedChoice = -1;
        internal int GuideChoice => P.UsesRunSkills ? RhinoSpecialization.Modern : equippedChoice;
        readonly Skill[] runSlots = new Skill[SkillLoadout.Count];
        // a learned move keeps its live Skill (and so its cooldown) when the number keys are dragged around
        readonly System.Collections.Generic.Dictionary<string, Skill> runLearned = new();
        protected System.Collections.Generic.IReadOnlyList<Skill> RunSkills => P.UsesRunSkills ? runSlots : null;
        internal bool UsesRunSkills => P.UsesRunSkills;
        internal RunSkillGrowth RunGrowth => P.RunGrowth;

        /// The row in play: every learned move of the tree on its slot (SkillLoadout.Locate), nothing on the rest.
        internal void RefreshRunSkills()
        {
            var growth = P.RunGrowth;
            string hero = P.Def.id;
            int main = SkillLoadout.OpenRoute(hero);
            var learned = new System.Collections.Generic.HashSet<string>();
            for (int slot = 0; slot < runSlots.Length; slot++)
            {
                runSlots[slot] = null;
                if (growth == null || !SkillLoadout.Locate(hero, slot, main, growth, out int route, out int stage) ||
                    growth.Level(route, stage) <= 0) continue;
                string id = PracticeSkillBook.GuideId(hero, route, stage);
                if (!runLearned.TryGetValue(id, out var skill)) runLearned[id] = skill = PracticeSkill(id);
                runSlots[slot] = skill;
                learned.Add(id);
            }
            // 第九十二段: a learned move off the row (the 9th and later) keeps its skill too, so its 搓招 casts it (OffRowSkill)
            if (growth != null)
                for (int node = 0; node < RunSkillGrowth.Nodes; node++)
                {
                    int route = node / RunSkillGrowth.Stages, stage = node % RunSkillGrowth.Stages;
                    if (stage == 0 || growth.Level(route, stage) <= 0 || growth.KeyOf(node) >= 0) continue;
                    string id = PracticeSkillBook.GuideId(hero, route, stage);
                    if (!runLearned.ContainsKey(id)) runLearned[id] = PracticeSkill(id);
                    learned.Add(id);
                }
            // a move no longer learned (a new playthrough) starts fresh when it is learned again
            foreach (var id in new System.Collections.Generic.List<string>(runLearned.Keys))
                if (!learned.Contains(id)) runLearned.Remove(id);
        }
        /// A learned move that is not on the row (第 9 招起): no key and no slot on the strip, but its 搓招 casts it.
        internal Skill OffRowSkill(string id)
        {
            if (id == null || !P.UsesRunSkills || !runLearned.TryGetValue(id, out var skill) || skill == null) return null;
            foreach (var s in runSlots) if (s == skill) return null;   // on the row: the row's own path finds it
            return skill;
        }
        protected System.Collections.Generic.IReadOnlyList<Skill> GuideSkills { get; private set; }
        internal bool KnowsGuide(string id) => id != null && P.Def != null &&
            PracticeSkillBook.TryFind(P.Def.id, id, out int route, out int stage) &&
            (P.UsesRunSkills ? P.RunGrowth.Level(route, stage) > 0 :
                P.AllGuideSkills || RhinoSpecialization.Includes(GuideChoice, P.Def.id, route, stage));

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
            if (P.UsesRunSkills || choice < 0 || choice > RhinoSpecialization.MaxChoice || choice == GuideChoice) return false;
            equippedChoice = choice;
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

        /// Little "not now" puff when something is refused: a puff and the denied sound, no words in play (the lead,
        /// 12-18); `why` is kept for the callers but not shown.
        protected void Fizz(string why = null)
        {
            FxClip.Play("hop-dust", P.Center, P.Body.SortingOrder + 9, width: .8f, seconds: .35f, share: true);
            GameAudio.Action(GameAudio.Cue.Denied, P.X);
        }
    }
}
