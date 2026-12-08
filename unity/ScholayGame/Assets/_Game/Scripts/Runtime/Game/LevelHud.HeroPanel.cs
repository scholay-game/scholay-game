using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // The local hero, nine skills and up to three teammates share the upper HUD row.
    public partial class LevelHud
    {
        sealed class TeamRow
        {
            public RectTransform root;
            public Image portrait, fill;
            public Text name, state;
            public int character = -1;
        }

        const float RowLeft = 24, RowTop = 12, RowHeight = 82, PanelGap = 8;
        const float HeroPanelWidth = 258, HeroHpW = 164, TeamHpW = 116, TeamWidth = 180;
        RectTransform combatRow, teamPanel;
        Image heroPortrait;
        Text heroName, heroHp;
        CharacterDef heroShown;
        readonly List<TeamRow> teamRows = new List<TeamRow>();

        void BuildHeroPanel()
        {
            combatRow = new GameObject("战斗状态栏", typeof(RectTransform)).GetComponent<RectTransform>();
            combatRow.SetParent(transform, false);
            Place(combatRow, new Vector2(RowLeft, -RowTop), new Vector2(1920 - 2 * RowLeft, RowHeight));
            var panel = UiSkin.Apply(Box("英雄", combatRow, Vector2.zero, new Vector2(HeroPanelWidth, RowHeight), Panel), UiSkin.Look.Panel, .8f);
            UiSkin.Apply(Box("头像底", panel.transform, new Vector2(8, -8), new Vector2(66, 66), new Color32(118, 150, 124, 255)), UiSkin.Look.Slot, .7f);
            heroPortrait = Box("头像", panel.transform, new Vector2(10, -10), new Vector2(62, 62), Color.white);
            heroPortrait.preserveAspect = true;
            heroPortrait.enabled = false;
            heroName = Label("名字", panel.transform, new Vector2(82, -5), new Vector2(HeroHpW, 35), 25, TextAnchor.MiddleLeft);
            heroName.fontStyle = FontStyle.Bold;
            UiSkin.Apply(Box("生命底", panel.transform, new Vector2(80, -45), new Vector2(HeroHpW + 4, 24), UiSkin.TrackFill), UiSkin.Look.Track);
            hpFill = UiSkin.Apply(Box("生命", panel.transform, new Vector2(82, -47), new Vector2(HeroHpW, 20), Hp), UiSkin.Look.Meter);
            heroHp = Label("生命值", panel.transform, new Vector2(82, -44), new Vector2(HeroHpW, 25), 19, TextAnchor.MiddleCenter);
        }

        void BuildTeamPanel()
        {
            float start = HeroPanelWidth + PanelGap + PracticeWidth + PanelGap;
            teamPanel = Box("队友", combatRow, new Vector2(start, 0), new Vector2(3 * TeamWidth + 8, RowHeight), Color.clear).rectTransform;
            teamPanel.GetComponent<Image>().raycastTarget = false;
            for (int i = 0; i < 3; i++)
            {
                var row = UiSkin.Apply(Box("队友 " + (i + 1), teamPanel, new Vector2(i * (TeamWidth + 4), 0), new Vector2(TeamWidth, RowHeight), Panel), UiSkin.Look.Panel, .6f);
                var r = new TeamRow { root = row.rectTransform };
                UiSkin.Apply(Box("头像底", row.transform, new Vector2(6, -7), new Vector2(40, 40), new Color32(118, 150, 124, 255)), UiSkin.Look.Slot, .5f);
                r.portrait = Box("头像", row.transform, new Vector2(8, -9), new Vector2(36, 36), Color.white);
                r.portrait.preserveAspect = true;
                r.portrait.enabled = false;
                r.name = PracticeText("名字", row.transform, new Vector2(50, -5), new Vector2(TeamWidth - 56, 36), 20, TextAnchor.MiddleLeft);
                UiSkin.Apply(Box("生命底", row.transform, new Vector2(50, -48), new Vector2(TeamHpW + 4, 22), UiSkin.TrackFill), UiSkin.Look.Track, .5f);
                r.fill = UiSkin.Apply(Box("生命", row.transform, new Vector2(52, -50), new Vector2(TeamHpW, 18), Hp), UiSkin.Look.Meter, .5f);
                r.state = Label("状态", row.transform, new Vector2(52, -43), new Vector2(TeamHpW, 30), 17, TextAnchor.MiddleCenter);
                row.gameObject.SetActive(false);
                teamRows.Add(r);
            }
        }

        /// The hero panel's face, name and health (the colour of the bar is set by the caller).
        void ShowHero(CharacterDef def, int hp, int maxHp)
        {
            if (def != null && def != heroShown)
            {
                heroShown = def;
                heroPortrait.sprite = assets.Portrait(def.id);
                heroPortrait.enabled = heroPortrait.sprite;
                heroName.text = def.displayName;
            }
            float health = Mathf.Clamp01(hp / (float)Mathf.Max(1, maxHp));
            hpFill.rectTransform.sizeDelta = new Vector2(HeroHpW * health, 20);
            heroHp.text = maxHp > 0 ? $"{Mathf.Max(0, hp)} / {maxHp}" : "";
        }

        /// This machine's hero in co-op (the host's row for the seat carries health, the lobby slot carries the hero).
        static CharacterDef LocalHero()
        {
            var mine = System.Array.Find(LanSession.Slots, s => s != null && s.seat == LanSession.LocalSeat);
            return mine != null && LanSession.ValidCharacter(mine.character) ? CharacterDef.Roster[mine.character] : null;
        }

        void UpdateTeam()
        {
            if (!teamPanel) return;
            int row = 0;
            foreach (var s in LanSession.Slots)
            {
                if (s == null || s.seat < 0 || s.seat > 3 || s.seat == LanSession.LocalSeat || row >= teamRows.Count) continue;
                var r = teamRows[row++];
                r.root.gameObject.SetActive(true);
                bool seen = LanWorld.SeatStatus(s.seat, out int character, out int hp, out int maxHp, out float x);
                int hero = seen && LanSession.ValidCharacter(character) ? character : s.character;
                if (hero != r.character && LanSession.ValidCharacter(hero))
                {
                    r.character = hero;
                    r.portrait.sprite = assets.Portrait(CharacterDef.Roster[hero].id);
                    r.portrait.enabled = r.portrait.sprite;
                }
                float health = seen ? Mathf.Clamp01(hp / (float)Mathf.Max(1, maxHp)) : 0f;
                r.fill.rectTransform.sizeDelta = new Vector2(TeamHpW * health, 18);
                r.fill.color = health < .3f ? HpLow : Hp;
                string arrow = "";
                if (seen && Camera.main)
                {
                    float vx = Camera.main.WorldToViewportPoint(new Vector3(x, 0, 0)).x;
                    arrow = vx < 0f ? "◀ " : vx > 1f ? "▶ " : "";
                }
                r.name.text = $"{arrow}P{s.seat + 1} {s.name}";
                r.state.text = !s.online ? "离线" : !seen ? "加载中" : hp <= 0 ? "倒地" : $"{hp}/{maxHp}";
            }
            for (; row < teamRows.Count; row++) teamRows[row].root.gameObject.SetActive(false);
        }
    }
}
