using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // 技能配置: before a run (the solo hero picker, the LAN room) it shows the main branch a run starts with; in the camp
    // trial it is the free route picker (P there, and the pause menu). In a run P and the pause menu open 研习 instead.
    public sealed partial class LanMenu
    {
        Page skillsOrigin;
        bool skillsFromPlay;   // opened with P during play (the camp trial): leaving goes straight back to the game
        int draftMain, viewedRoute, viewedStage;
        static Color[] skillColors => SkillIconArt.Colors;
        static readonly Color pageInk = new Color32(36,54,54,255);

        int studyHero;
        string StudyHeroId => CharacterDef.Roster[studyHero].id;
        string studyNotice;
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
        string SkillId(int route, int stage) => PracticeSkillBook.GuideId(StudyHeroId, route, stage);
        string SkillName(int route, int stage)
        {
            string name = PracticeSkillBook.Name(SkillId(route, stage));
            if (!string.IsNullOrEmpty(name)) return name;
            // 巴克 has no per-skill rows in the field guide yet: use the route table's slot names
            var slots = PracticeSkillBook.RouteEntry(StudyHeroId, route)?.slotNames;
            return slots != null && stage < slots.Length ? slots[stage] : "";
        }
        string RouteName(int route) => PracticeSkillBook.BranchName(StudyHeroId,route);
        string Instructions(int route, int stage) => StudyHeroId switch {
            "rhino" => RhinoSpecialization.Instructions(SkillId(route,stage)),
            "gorilla" => BuckSpecialization.Instructions(BuckSpecialization.Get(route,stage)),
            _ => PracticeSkillBook.Detail(SkillId(route,stage)) };
        int StudyRank(int route, int stage) => stage == 0 && route == OpenStudyRoute ? 1 : 0;   // a run starts with the main core

        void OpenSkillTree(int hero)
        {
            if (!LanSession.ValidCharacter(hero)) return;
            studyHero = hero;
            skillsOrigin = page;
            skillsFromPlay = false;
            draftMain = SkillLoadout.PracticeRoute(StudyHeroId);
            studyNotice = "";
            viewedRoute = Mathf.Max(0, StudyMain);
            viewedStage = 0;
            focused[Page.RhinoSkills] = RouteLabel(viewedRoute);
            Show(Page.RhinoSkills);
        }

        void ToggleSkillsHotkey()
        {
            if (page == Page.Playing) OpenSkillsFromPlay();
            else if (page == Page.RhinoSkills && skillsFromPlay) LeaveSkillTree();
            else if (page == Page.Study) { studyOrigin = Page.Playing; CloseGrowthPanel(); }   // the key itself: SyncGrowthPanel
        }

        // P during play: 研习 in a run (solo or LAN; with an enemy left it only says 清场后才能研习, as B does), 技能配置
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

        string RouteLabel(int route) => (route % 2 == 0 ? "I   " : "II   ") + RouteName(route);

        void ApplyRhinoSkills()
        {
            SkillLoadout.SetPracticeRoute(StudyHeroId, draftMain);
            if (CampPractice != null && LocalStudyHero() == studyHero)
                FindAnyObjectByType<LevelDirector>()?.Player?.Say("主修已换成 " + RouteName(draftMain) + "，1–3 键随之更新");
            LeaveSkillTree();
        }

        void DrawRhinoSkills(RectTransform root)
        {
            panel = Box(root,"技能配置",0,0,1140,630);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f,.5f);
            panel.anchoredPosition = Vector2.zero;
            UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            Portrait(panel,StudyHeroId,22,10,60,58);
            Label(panel,CharacterDef.Roster[studyHero].displayName + " · 技能配置",34,Cream,91,11,460,60,true);
            if (FreeStudy) Button("设为主修并返回",837,20,152,ApplyRhinoSkills,true);
            Button(FreeStudy ? "取消" : "返回",1002,20,110,LeaveSkillTree);
            Rule(panel,25,83,1090,1,Slate);

            int main = StudyMain;
            if (!FreeStudy)
            {
                var emblem = Box(panel,"流派徽记",31,119,62,62).gameObject.AddComponent<Image>();
                emblem.sprite = SkillIconArt.Branch(main/2); emblem.preserveAspect = true; emblem.raycastTarget = false;
                Label(panel, RhinoSpecialization.Branches[main/2], 25, Cream, 105,122,180,36,true);
                Label(panel, RouteName(main), 20, Gold, 106,158,183,31);
                Rule(panel,31,213,243,2,UiSkin.RimSoft);
                Label(panel, "开局配置", 22, Cream, 32,234,244,42,true);
                Label(panel, "局内清场后按 P 研习：用文献、数据、样本学新招或升级。", 20, Muted, 32,287,247,112);
            }
            else for (int group=0;group<3;group++)
            {
                float y = 101 + group*145;
                var emblem = Box(panel,"流派徽记",29,y+2,25,25).gameObject.AddComponent<Image>();
                emblem.sprite = SkillIconArt.Branch(group); emblem.preserveAspect = true; emblem.raycastTarget = false;
                Label(panel,RhinoSpecialization.Branches[group],19,skillColors[group],62,y,222,29,true);
                for (int branch=0;branch<2;branch++)
                {
                    int route = group*2 + branch;
                    var button = Button(RouteLabel(route),28,y+36+branch*50,265,()=>
                    {
                        draftMain = route;
                        studyNotice = "";
                        viewedRoute = route;
                        viewedStage = 0;
                        Draw();
                    }, route==viewedRoute);
                    if (route==main) Rule(button.transform,4,6,5,32,skillColors[group]);
                }
            }

            var pageRect = Rule(panel,315,100,797,441,new Color32(244,236,214,255));
            UiSkin.Apply(pageRect.GetComponent<Image>(), UiSkin.Look.Paper);
            int currentGroup = viewedRoute/2;
            string heading = RhinoSpecialization.Branches[currentGroup] + (viewedRoute%2==0 ? " I" : " II") +
                " · " + RouteName(viewedRoute) + (viewedRoute==main ? "（主修）" : "");
            Label(pageRect,heading,30,pageInk,23,12,747,50,true);
            string rules = FreeStudy ? "营地试炼 · 全部技能可用    ·    选中的路线设为主修，中级 A、B 与终极放在 1–3 键" :
                $"初始招用 {PlayerController.TriggerLabel(main)} 放，中级和终极在 1–3 键，可在技能栏上拖动换位。被动技能习得后自动生效。";
            Label(pageRect,rules,17,new Color32(78,95,88,255),24,65,745,30);
            for (int stage=0;stage<4;stage++) DrawRhinoCard(stage);
            string name = SkillName(viewedRoute,viewedStage);
            if (!string.IsNullOrEmpty(name))
            {
                Rule(pageRect,24,296,747,2,new Color32(185,172,134,255));
                Label(pageRect,name,24,pageInk,24,307,735,40,true);
                string id = SkillId(viewedRoute, viewedStage);
                string detail = id is RunSkillTuning.AncientIai or RunSkillTuning.TrackingArrow or RunSkillTuning.ArrowRain
                    ? GrowthSkillDetail(StudyHeroId, viewedRoute, viewedStage, id) : Instructions(viewedRoute, viewedStage);
                Label(pageRect, detail, 17, pageInk, 24,350,735,75);
            }
            string status;
            if (FreeStudy) status = "主修：" + RouteName(draftMain) + "    1–3 键：中级 A · 中级 B · 终极技能（技能栏上可拖动换位）";
            else
            {
                int rank = StudyRank(viewedRoute, viewedStage);
                status = rank > 0 ? $"Lv.{rank}　" + RunSkillTuning.Describe(SkillId(viewedRoute,viewedStage), rank) :
                    "待习得　" + RunSkillTuning.Describe(SkillId(viewedRoute,viewedStage), 1);

            }
            Label(panel,string.IsNullOrEmpty(studyNotice) ? status : studyNotice,18,Cream,28,553,810,32);
            Label(panel,FreeStudy ? "方向键 / Tab 选择路线    Enter 查看    选好后按「设为主修并返回」" : "方向键 / Tab 选择技能    Enter 查看详情",16,Muted,28,579,1080,24);
        }

        void DrawRhinoCard(int stage)
        {
            int x=338+stage*188, y=214;
            string id=SkillId(viewedRoute,stage);
            string name=SkillName(viewedRoute,stage);
            bool exists=!string.IsNullOrEmpty(name);
            string label=exists ? name : "待定";
            var card=Box(panel,"技能卡 " + RhinoSpecialization.Stages[stage],x,y,173,163);
            var bg=card.gameObject.AddComponent<Image>();
            bg.color=exists ? new Color32(59,74,72,255) : new Color32(169,173,158,255);
            if (exists)
            {
                var click=card.gameObject.AddComponent<Button>();
                click.targetGraphic=bg;
                click.onClick.AddListener(()=>
                {
                    GameAudio.Play(GameAudio.Cue.Click);
                    viewedStage=stage;
                    studyNotice = "";
                    Draw();
                });
                var art=Box(card,"技能图标",45,29,83,83).gameObject.AddComponent<Image>();
                art.sprite=SkillIconArt.Get(id) ?? GameSprites.Get(RhinoSpecialization.Icon(id)) ?? (StudyHeroId=="gorilla" ? GameSprites.Get("skill-buck-"+BuckSpecialization.Get(viewedRoute,stage).id) : null);
                art.preserveAspect=true; art.raycastTarget=false; art.enabled=art.sprite;
            }
            int rank = FreeStudy ? 0 : StudyRank(viewedRoute, stage);
            bool equipped=exists && (FreeStudy || rank > 0);
            if (equipped) Rule(card,0,0,173,4,skillColors[viewedRoute/2]);
            string caption=RhinoSpecialization.Stages[stage]+(FreeStudy ? " · 可用" : equipped ? $" · Lv.{rank}" : " · 未习得");
            Label(card,caption,14,exists?Cream:pageInk,8,5,157,23).alignment=TextAnchor.MiddleCenter;
            var title=Label(card,label,18,exists?Cream:pageInk,5,111,163,47,true);
            title.alignment=TextAnchor.MiddleCenter; title.resizeTextForBestFit=true;
            title.resizeTextMinSize=14; title.resizeTextMaxSize=18;
        }
    }
}
