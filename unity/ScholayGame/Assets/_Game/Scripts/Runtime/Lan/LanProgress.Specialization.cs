using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    public static partial class LanProgress
    {
        static string ChoiceKey(string hero) => "hero.specialization.v2." + hero + "." + Hash128.Compute(DataPath);

        static PersonalSkills StudyProfile(int character)
        {
            if (skillProfiles.TryGetValue(character, out var cached)) return cached;
            return ImportReceipts(character, NoReceipts);
        }

        internal static int StudyPoints(int character) => StudyProfile(character).points;
        static int SavedRoutes(int character)
        {
            string hero = CharacterDef.Roster[character].id;
            int choice;
            string key = ChoiceKey(hero);
            if (PlayerPrefs.HasKey(key)) choice = PlayerPrefs.GetInt(key);
            else if (hero == "rhino" && RhinoSpecialization.HasChoice) choice = RhinoSpecialization.FromLegacy(RhinoSpecialization.Preferred);
            else if (hero == "gorilla" && (BuckSpecialization.HasChoice ||
                (File.Exists(CampaignState.SavePath) && CampaignState.Current.soloCharacter == character)))
                choice = RhinoSpecialization.FromLegacy(BuckSpecialization.Preferred);
            else if (hero == "giraffe" && StudyProfile(character).unlocks.Contains(YamiKit.ChargeId))
                choice = RhinoSpecialization.ChooseRoute(RhinoSpecialization.Modern, 3);
            else choice = RhinoSpecialization.Modern;
            return choice;
        }

        internal static int StudyChoice(int character)
        {
            string hero = CharacterDef.Roster[character].id;
            int choice = SavedRoutes(character);
            var profile = StudyProfile(character);
            foreach (var stored in profile.unlocks)
            {
                if (string.IsNullOrEmpty(stored)) continue;
                string id = stored;
                // 热烈's old 元素倾泻 ("re-ustadi-rapid-core", deleted 12-21) maps to nothing: TryFind skips it below
                if (stored.StartsWith("buck.", StringComparison.Ordinal))
                    id = SkillCastTimings.GuideId(hero, new Skill { id = stored });
                if (!PracticeSkillBook.TryFind(hero, id, out int route, out int stage)) continue;
                if ((stage == 1 || stage == 2) && !RhinoSpecialization.Learned(choice, route, 1) &&
                    !RhinoSpecialization.Learned(choice, route, 2))
                    choice = RhinoSpecialization.ChooseMiddle(choice, route, stage);
                choice = RhinoSpecialization.Learn(choice, route, stage);
            }
            return choice;
        }

        internal static void SetStudyRoutes(int character, int choice)
        {
            if (DeveloperSkillAccess.LocalStudy) return;
            // Preserve legacy entitlements and paid receipts when changing only the three route picks.
            int saved = (SavedRoutes(character) & ~7) | (choice & 7);
            PlayerPrefs.SetInt(ChoiceKey(CharacterDef.Roster[character].id), saved);
            PlayerPrefs.Save();
        }

        internal static bool BuyGuideSkill(int character, int choice, string id)
        {
            if (DeveloperSkillAccess.LocalStudy || !LanSession.ValidCharacter(character) || string.IsNullOrEmpty(id)) return false;
            string hero = CharacterDef.Roster[character].id;
            if (!PracticeSkillBook.TryFind(hero, id, out int route, out int stage) || stage == 0) return false;
            if (LanSession.Active)
            {
                var slot = Array.Find(LanSession.Slots, s => s.seat == LanSession.LocalSeat);
                if (slot == null || slot.character != character) return false;
            }
            // Only the hero's open route (职业与流派「局内」= 全部解锁) teaches middle A, B and the ultimate in play.
            int current = (StudyChoice(character) & ~7) | (choice & 7);
            if (!SkillLoadout.Playable(hero, route, stage) ||
                RhinoSpecialization.Learned(current, route, stage) ||
                !SkillStudyRules.CanStudyStage(stage, true, RhinoSpecialization.Learned(current,route,1),
                    RhinoSpecialization.Learned(current,route,2))) return false;
            int price = SkillStudyRules.Cost(stage);
            var original = StudyProfile(character);
            if (price <= 0 || original.points < price) return false;
            var updated = Clone(original);
            updated.points -= price;
            updated.unlocks.Add(id);
            try
            {
                SaveAtomic(SkillsPath(character), updated);
                skillProfiles[character] = updated;
                if (skillCharacter == character) skills = updated;
                LastError = null;
                return true;
            }
            catch (Exception e) { LastError = "个人技能尚未保存：" + e.Message; return false; }
        }
    }
}
