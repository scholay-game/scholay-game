using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // 技能配置: before a run (the solo hero picker, the LAN room) it shows the main branch a run starts with; in the camp
    // trial it is the free route picker (P there, and the pause menu). In a run P and the pause menu open 研习 instead.
    public sealed partial class LanMenu
    {
        Page skillsOrigin;
        bool skillsFromPlay;   // opened with P during play (the camp trial): leaving goes straight back to the game
        int draftMain;
        static Color[] skillColors => SkillIconArt.Colors;

        int studyHero;
        string StudyHeroId => CharacterDef.Roster[studyHero].id;
        /// Camp trial (or a developer room with every skill): free choice of the main route, nothing to learn.
        static bool FreeStudy => CampPractice != null || DeveloperSkillAccess.LocalStudy;
        int OpenStudyRoute => SkillLoadout.OpenRoute(StudyHeroId);
        int StudyMain => FreeStudy ? draftMain : OpenStudyRoute;

        static int LocalStudyHero()
        {
            if (LanSession.Active)
                return LanSession.Slots.FirstOrDefault(s => s.seat == LanSession.LocalSeat)?.character ?? -1;
            return FindAnyObjectByType<LevelDirector>()?.Player?.CharIndex ?? -1;
        }
        string RouteName(int route) => PracticeSkillBook.BranchName(StudyHeroId, route);
        string Instructions(int route, int stage) => StudyHeroId switch {
            "rhino" => RhinoSpecialization.Instructions(PracticeSkillBook.GuideId(StudyHeroId, route, stage)),
            "gorilla" => BuckSpecialization.Instructions(BuckSpecialization.Get(route,stage)),
            _ => PracticeSkillBook.Detail(PracticeSkillBook.GuideId(StudyHeroId, route, stage)) };
        int StudyRank(int route, int stage) => stage == 0 && route == OpenStudyRoute ? 1 : 0;   // a run starts with the main core

        void OpenSkillTree(int hero)
        {
            if (!LanSession.ValidCharacter(hero)) return;
            studyHero = hero;
            skillsOrigin = page;
            skillsFromPlay = false;
            draftMain = SkillLoadout.PracticeRoute(StudyHeroId);
            studySelectedId = focused[Page.RhinoSkills] = PracticeSkillBook.GuideId(StudyHeroId, Mathf.Max(0, StudyMain), 0);
            Show(Page.RhinoSkills);
        }

        void ToggleSkillsHotkey()
        {
            if (page == Page.Playing) OpenSkillsFromPlay();
            else if (page == Page.RhinoSkills && skillsFromPlay) LeaveSkillTree();
            else if (page == Page.Study) { studyOrigin = Page.Playing; CloseGrowthPanel(); }   // the key itself: SyncGrowthPanel
        }

        // P during play: 研习 in a run (solo or LAN, in a fight too, as B does), 技能配置
        // where there is nothing to study (the camp trial's route picker, a developer room with every skill).
        void OpenSkillsFromPlay()
        {
            var level = FindAnyObjectByType<LevelDirector>();
            int hero = LocalStudyHero();
            if (!level || hero < 0 || (level.Story && level.Story.Showing) || LanWorld.StoryVisible) return;
            // not while the hero is down or the room is being left: the page would hold up that transition in solo
            bool alive = LanSession.Active ? (LanWorld.LocalSeatHud?.hp ?? 0) > 0 : level.Player && level.Player.IsAlive;
            if (!alive || level.Completed) return;
            if (LocalGrowth != null) { OpenStudy(); return; }
            GameAudio.Play(GameAudio.Cue.UiPause);
            Show(Page.Pause);   // 技能配置 opened from play behaves as opened from the pause menu (pauses solo)
            OpenSkillTree(hero);
            skillsFromPlay = true;
        }

        void LeaveSkillTree()
        {
            bool backToPlay = skillsFromPlay;
            skillsFromPlay = false;
            Show(backToPlay ? Page.Playing : skillsOrigin);
        }

        void ApplyRhinoSkills()
        {
            SkillLoadout.SetPracticeRoute(StudyHeroId, draftMain);
            LeaveSkillTree();
        }
    }
}
