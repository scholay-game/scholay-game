using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // The one-row HUD's people (solo campaign, camp trial, co-op): the local hero at the top left, under the skill row
    // and its notice line (portrait, name, health), and in co-op a row for each teammate under it (portrait, seat and
    // name, health, down / offline / loading, an arrow when they are off screen).
    public partial class LevelHud
    {
        sealed class TeamRow
        {
            public RectTransform root;
            public Image portrait, fill;
            public Text name, state;
            public int character = -1;
        }

        const float HeroPanelY = -186, TeamPanelY = -298, HeroHpW = 236, TeamHpW = 190, TeamRowH = 54;
        RectTransform heroPanel, teamPanel;
        Image heroPortrait;
        Text heroName, heroHp;
        CharacterDef heroShown;
        readonly List<TeamRow> teamRows = new List<TeamRow>();

        void BuildHeroPanel()
        {
            var panel = UiSkin.Apply(Box("英雄", transform, new Vector2(25, HeroPanelY), new Vector2(380, 104), Panel), UiSkin.Look.Panel, .8f);
            heroPanel = panel.rectTransform;
            UiSkin.Apply(Box("头像底", panel.transform, new Vector2(10, -10), new Vector2(84, 84), new Color32(118, 150, 124, 255)), UiSkin.Look.Slot, .7f);
            heroPortrait = Box("头像", panel.transform, new Vector2(12, -12), new Vector2(80, 80), Color.white);
            heroPortrait.preserveAspect = true;
            heroPortrait.enabled = false;
            heroName = Label("名字", panel.transform, new Vector2(108, -8), new Vector2(262, 36), 26, TextAnchor.MiddleLeft);
            heroName.fontStyle = FontStyle.Bold;
            UiSkin.Apply(Box("生命底", panel.transform, new Vector2(106, -54), new Vector2(HeroHpW + 4, 26), UiSkin.TrackFill), UiSkin.Look.Track);
            hpFill = UiSkin.Apply(Box("生命", panel.transform, new Vector2(108, -56), new Vector2(HeroHpW, 22), Hp), UiSkin.Look.Meter);
            heroHp = Label("生命值", panel.transform, new Vector2(108, -55), new Vector2(HeroHpW, 24), 18, TextAnchor.MiddleCenter);
        }

        void BuildTeamPanel()
        {
            teamPanel = Box("队友", transform, new Vector2(25, TeamPanelY), new Vector2(330, 3 * TeamRowH), new Color(0, 0, 0, 0)).rectTransform;
            for (int i = 0; i < 3; i++)
            {
                var row = UiSkin.Apply(Box("队友 " + (i + 1), teamPanel, new Vector2(0, -i * TeamRowH), new Vector2(330, 48), Panel), UiSkin.Look.Panel, .6f);
                var r = new TeamRow { root = row.rectTransform };
                UiSkin.Apply(Box("头像底", row.transform, new Vector2(6, -5), new Vector2(38, 38), new Color32(118, 150, 124, 255)), UiSkin.Look.Slot, .5f);
                r.portrait = Box("头像", row.transform, new Vector2(7, -6), new Vector2(36, 36), Color.white);
                r.portrait.preserveAspect = true;
                r.portrait.enabled = false;
                r.name = Label("名字", row.transform, new Vector2(52, -3), new Vector2(270, 22), 18, TextAnchor.MiddleLeft);
                UiSkin.Apply(Box("生命底", row.transform, new Vector2(52, -27), new Vector2(TeamHpW + 4, 16), UiSkin.TrackFill), UiSkin.Look.Track, .5f);
                r.fill = UiSkin.Apply(Box("生命", row.transform, new Vector2(54, -29), new Vector2(TeamHpW, 12), Hp), UiSkin.Look.Meter, .5f);
                r.state = Label("状态", row.transform, new Vector2(TeamHpW + 60, -23), new Vector2(76, 22), 16, TextAnchor.MiddleLeft);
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
            hpFill.rectTransform.sizeDelta = new Vector2(HeroHpW * health, 22);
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
                r.fill.rectTransform.sizeDelta = new Vector2(TeamHpW * health, 12);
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
