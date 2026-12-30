using System.Collections.Generic;

namespace ScholayGame
{
    /// Phase 3 of the dungeon plan (属性和装备, planning/地牢关卡与装备-2026-12-17.md §九): the run's gear lives in the save
    /// with the run. 装备一局一清: it empties when a run starts at chapter 1 and when the party falls. What survives a fall is
    /// which bosses' pieces have entered the drop pool (§三 「倒下后保留」).
    public partial class CampaignState
    {
        public GearBag gear = new GearBag();
        /// Ids of boss pieces in the drop pool: a boss beaten once puts its piece here for good (领主装备击败后进掉落池).
        public List<string> gearUnlocked = new List<string>();

        /// The run's gear is worn here: the six chapters, and the final (7) and the hidden fight (8) after them, which are
        /// the same run without a maze (until 12-23 everything asked UsesMaze, and the party stood in the final with 100
        /// health and no attributes). Not in the camp before a run, where the gear is about to be emptied.
        internal bool CarriesGear => UsesMaze || (this != LanMenu.CampPractice && chapter is 7 or 8);

        /// The run's gear for the solo hero; null when this save has no run going (the camp before one, camp practice).
        internal GearBag RunGear
        {
            get
            {
                if (!CarriesGear) return null;
                gear ??= new GearBag();
                MoveHookahIntoGear();
                gear.RenameOld();
                return gear;
            }
        }

        /// The solo hero's HP between maze rooms (-1 = full). Reset to full only by a new run, a fall, the camp, or a heal
        /// (food, the hookah, a skill's heal). Co-op keeps each seat's HP on its own roster member (phase 2).
        public int runHp = -1;
        /// The hookah's bill in saves from before 12-18; it lives on the run's GearBag now (MoveHookahIntoGear).
        public float hookahDebt, hookahRate;

        internal void ResetRunHealth()
        {
            runHp = -1; hookahDebt = 0; hookahRate = 0;
            if (gear != null) { gear.hookahDebt = 0; gear.hookahRate = 0; }
        }

        /// An older save kept the hookah's bill here: hand it to the bag once.
        internal void MoveHookahIntoGear()
        {
            if (hookahDebt <= 0f || gear == null) return;
            gear.hookahDebt += hookahDebt; gear.hookahRate = hookahRate;
            hookahDebt = 0; hookahRate = 0;
        }

        /// Counts the runs whose gear was emptied (a chapter-1 start, a fall): co-op's seat bags (LanProgress) empty
        /// themselves when theirs is behind.
        public int gearRun;

        internal string SoloHeroId => soloCharacter >= 0 && soloCharacter < CharacterDef.Roster.Count ? CharacterDef.Roster[soloCharacter].id : "";

        /// A new run (chapter 1 from the camp) or a fall: the gear is gone.
        internal void ClearRunGear()
        {
            gear ??= new GearBag();
            gear.Clear();
            gear.trinketCap = CampLevels.Trinkets(CampLevels.Level);
            ResetRunHealth();
            gearRun++;
            gearUnlocked ??= new List<string>();
        }
    }
}
