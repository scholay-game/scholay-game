using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // 技能配置. Every route's core is always on keys 1-6; keys 7-9 hold the main route's middle A, B and ultimate
    // (SkillLoadout). In play the main route is the hero's open route and its three later skills cost study points;
    // the other routes show their core only. In the camp trial every skill is usable and any route can be the main one.
    public sealed partial class LanMenu
    {
        Page skillsOrigin;
        bool skillsFromPlay;   // opened with P during play: leaving goes straight back to the game
        int draft, draftMain, viewedRoute, viewedStage;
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
        /// Stages shown for a route: all four in the camp trial or on the open route, otherwise the core alone.
        bool ShowsStage(int route, int stage) => FreeStudy || SkillLoadout.Playable(StudyHeroId, route, stage);
        bool KnowsStage(int route, int stage) => FreeStudy || RhinoSpecialization.Learned(draft, route, stage);

        void OpenSkillTree(int hero)
        {
            if (!LanSession.ValidCharacter(hero)) return;
            studyHero = hero;
            skillsOrigin = page;
            skillsFromPlay = false;
            draft = DeveloperSkillAccess.LocalStudy ? RhinoSpecialization.Modern : LanProgress.StudyChoice(hero);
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
        }

        void OpenSkillsFromPlay()
        {
            var level = FindAnyObjectByType<LevelDirector>();
            int hero = LocalStudyHero();
            if (!level || hero < 0 || (level.Story && level.Story.Showing) || LanWorld.StoryVisible) return;
            // not while the hero is down or the room is being left: the page would hold up that transition in solo
            bool alive = LanSession.Active ? (LanWorld.LocalSeatHud?.hp ?? 0) > 0 : level.Player && level.Player.IsAlive;
            if (!alive || level.Completed) return;
            GameAudio.Play(GameAudio.Cue.UiPause);
            Show(Page.Pause);   // 技能配置 opened from play behaves as opened from the pause menu (pauses solo, equips on learn)
            OpenSkillTree(hero);
            skillsFromPlay = true;
        }

        void LeaveSkillTree()
        {
            bool backToPlay = skillsFromPlay;
            skillsFromPlay = false;
            Show(backToPlay ? Page.Playing : skillsOrigin);
        }

        void StudyChainRoll()
        {
            bool sent = LanProgress.TryUnlockSkill(LanProgress.ChainRoll, LanProgress.ChainRollCost);
            // a guest only asks: the host checks the credit and answers with the next inventory update
            studyNotice = !sent ? LanProgress.LastError ?? "当前无法学习" :
                LanSession.InGame && !LanSession.IsHost ? "已向房主申请二段翻滚，确认后即可使用" :
                "已习得二段翻滚：翻滚中再按方向＋L（手柄方向＋B）接第二次";
            Draw();
        }

        string RouteLabel(int route) => (route % 2 == 0 ? "I   " : "II   ") + RouteName(route);

        void ApplyRhinoSkills()
        {
            if (FreeStudy)
            {
                SkillLoadout.SetPracticeRoute(StudyHeroId, draftMain);
                if (CampPractice != null && LocalStudyHero() == studyHero)
                    FindAnyObjectByType<LevelDirector>()?.Player?.Say("主修已换成 " + RouteName(draftMain) + "，7–9 键随之更新");
            }
            else
            {
                LanProgress.SetStudyRoutes(studyHero, draft);
                EquipStudyChoice();
            }
            LeaveSkillTree();
        }

        void EquipStudyChoice()
        {
            if (skillsOrigin != Page.Pause) return;
            if (LanSession.InGame) LanWorld.SetLocalStudySkills(draft);
            else
            {
                var player = FindAnyObjectByType<LevelDirector>()?.Player;
                if (player && player.CharIndex == studyHero) player.Kit?.Equip(draft);
            }
        }

        void StudyViewedSkill()
        {
            string id = SkillId(viewedRoute, viewedStage);
            if (LanProgress.BuyGuideSkill(studyHero, draft, id))
            {
                LanProgress.SetStudyRoutes(studyHero, draft);
                draft = LanProgress.StudyChoice(studyHero);
                EquipStudyChoice();
                studyNotice = "已习得 " + SkillName(viewedRoute, viewedStage);
            }
            else studyNotice = LanProgress.LastError ?? "当前无法学习";
            Draw();
        }

        void DrawRhinoSkills(RectTransform root)
        {
            panel = Box(root,"技能配置",0,0,1140,630);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f,.5f);
            panel.anchoredPosition = Vector2.zero;
            UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            Portrait(panel,StudyHeroId,22,10,60,58);
            Label(panel,CharacterDef.Roster[studyHero].displayName + " · 技能配置",34,Cream,91,11,460,60,true);
            Button(FreeStudy ? "设为主修并返回" : "应用并返回",837,20,152,ApplyRhinoSkills,true);
            Button("取消",1002,20,110,LeaveSkillTree);
            // 二段翻滚 is a hero-independent move bought with the same points (elite +1, boss +2)
            if (!FreeStudy && skillsOrigin == Page.Pause && studyHero == LocalStudyHero())
            {
                bool rolled = LanProgress.KnowsChainRoll(studyHero);
                Button(rolled ? "已习得二段翻滚" : "二段翻滚 · " + LanProgress.ChainRollCost + " 技能点", 572, 20, 250,
                    StudyChainRoll, false, !rolled && LanProgress.StudyPoints(studyHero) >= LanProgress.ChainRollCost);
            }
            Rule(panel,25,83,1090,1,Slate);

            int main = StudyMain;
            for (int group=0;group<3;group++)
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
                        if (FreeStudy) draftMain = route;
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
            string rules = FreeStudy ? "营地试炼 · 全部技能可用    ·    选中的路线设为主修，中级 A、B 与终极放在 7–9 键" :
                "初始技能 1–6 键全部可用    ·    主修的中级 A、B 与终极用技能点学习    ·    技能点 " + LanProgress.StudyPoints(studyHero);
            Label(pageRect,rules,17,new Color32(78,95,88,255),24,65,745,30);
            for (int stage=0;stage<4;stage++) if (ShowsStage(viewedRoute,stage)) DrawRhinoCard(stage);
            string name = SkillName(viewedRoute,viewedStage);
            if (!string.IsNullOrEmpty(name))
            {
                Rule(pageRect,24,296,747,2,new Color32(185,172,134,255));
                Label(pageRect,name,24,pageInk,24,307,735,40,true);
                Label(pageRect,Instructions(viewedRoute,viewedStage),
                    17,pageInk,24,350,735,75);
            }
            string status;
            if (FreeStudy) status = "主修：" + RouteName(draftMain) + "    7–9 键：中级 A · 中级 B · 终极技能";
            else
            {
                bool known = KnowsStage(viewedRoute, viewedStage);
                int cost = SkillStudyRules.Cost(viewedStage);
                bool ready = SkillStudyRules.CanStudyStage(viewedStage, true,
                    RhinoSpecialization.Learned(draft, viewedRoute, 1), RhinoSpecialization.Learned(draft, viewedRoute, 2));
                if (!known && ready && LanProgress.StudyPoints(studyHero) >= cost)
                    Button("学习 · " + cost + " 技能点",876,552,235,StudyViewedSkill,true);
                status = known ? "已习得" : !ready ? "尚未满足学习条件" :
                    LanProgress.StudyPoints(studyHero) < cost ? "学习需要 " + cost + " 技能点" : "可学习";
            }
            Label(panel,string.IsNullOrEmpty(studyNotice) ? status : studyNotice,18,Cream,28,553,810,32);
            Label(panel,FreeStudy ? "方向键 / Tab 选择路线    Enter 查看    选好后按「设为主修并返回」" : "方向键 / Tab 选择    Enter 查看或学习    学会后立即保存并放进技能栏",16,Muted,28,592,1080,28);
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
            bool equipped=exists && KnowsStage(viewedRoute,stage);
            if (equipped) Rule(card,0,0,173,4,skillColors[viewedRoute/2]);
            string caption=RhinoSpecialization.Stages[stage]+(FreeStudy ? " · 可用" : equipped ? " · 已学" : " · 未学");
            Label(card,caption,14,exists?Cream:pageInk,8,5,157,23).alignment=TextAnchor.MiddleCenter;
            var title=Label(card,label,18,exists?Cream:pageInk,5,111,163,47,true);
            title.alignment=TextAnchor.MiddleCenter; title.resizeTextForBestFit=true;
            title.resizeTextMinSize=14; title.resizeTextMaxSize=18;
        }
    }
}
