using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // The local hero, the moves and up to three teammates share the upper HUD row. A hero is a face in a stone cell and its
    // health in a stone slab of the same height beside it (主创 12-20). How it fares is shown without words: the face and the
    // stone say it (Vital.Show).
    public partial class LevelHud
    {
        /// What a hero's face and slab show. Guests know it from the host's snapshots (LanWorld.SeatStatus).
        internal enum Presence
        {
            Here,
            Loading,   // not in the room yet: a grey face that breathes
            Dropped,   // the connection broke, it may be back any moment (LanWorld.DropGrace): grey and breathing, health as it was
            Away,      // gone longer than that: dark grey, no health
            Left,      // it left the run: broken stone
        }

        const float RowLeft = 24, RowTop = 12, PanelGap = 8, SecondRow = 61;   // under the skill cells
        const float HeroPanelWidth = 258, HeroSide = PracticeSlotH, TeamWidth = 190, TeamSide = 46, StudyRowHeight = 40;
        /// The block at the top left, health slab to attribute strip: the 示波器 at the top right is as high and as far from its edge (主创 12-20).
        internal const float BlockTop = RowTop, BlockHeight = SecondRow + StudyRowHeight, BlockEdge = RowLeft;
        /// How far the top row stands above the 16:9 picture's top, on a taller display.
        internal float BlockLift { get; private set; }
        RectTransform combatRow, teamPanel;
        Vital heroVital;
        CharacterDef heroShown;
        sealed class TeamRow { public RectTransform root; public Vital vital; public int character = -1, seat = -1; public float offlineAt = Online; }
        const float Online = float.PositiveInfinity;
        readonly List<TeamRow> teamRows = new List<TeamRow>();

        /// One hero's face and health.
        internal sealed class Vital
        {
            static readonly Color LostPale = new Color32(222, 190, 140, 255), ShieldBone = new Color32(236, 232, 220, 255);
            static readonly Color FallenBright = new Color32(232, 46, 34, 255), FallenDim = new Color32(112, 22, 18, 255);
            static Material grey;
            const float LagHold = .35f, LagSpeed = .9f;   // the health just lost stays this long, then runs out (bars a second)
            // Buck's three armours: steel, gold, rust
            static readonly Color[] SuitColors = { new Color32(140, 154, 176, 255), new Color32(214, 158, 56, 255), new Color32(184, 104, 62, 255) };
            internal Image cell, groove, frame, field, lost, fallen, fill, suitBed, suitFill, shield, face, unplugged;
            internal Text number, tag;
            float width, shown = -1, lag, lagAt;
            bool broken;
            internal string Shows { get; private set; } = "";   // for the checks

            internal Vital(LevelHud hud, Transform panel, float panelWidth, float side, int numberSize)
            {
                cell = hud.Box("头像底", panel, Vector2.zero, new Vector2(side, side), UiSkin.SlotFill);
                RuneArt.Dress(cell, "selui-cell", side);
                RuneArt.Over(cell.transform, "底色", "selui-cell-shape", side * .74f, RuneArt.Backdrop, -side * .13f);
                groove = RuneArt.Over(cell.transform, "玩家色嵌槽", "selui-cell-groove", side, Color.clear);
                float inset = side * .115f;
                face = hud.Box("头像", cell.transform, new Vector2(inset, -inset), new Vector2(side - 2 * inset, side - 2 * inset), Color.white);
                face.preserveAspect = true; face.enabled = false;
                unplugged = hud.Box("断线标记", cell.transform, new Vector2(side * .06f, -side * .05f), new Vector2(side * .88f, side * .88f), Color.white);
                unplugged.sprite = GameSprites.Get("hud-unplugged"); unplugged.preserveAspect = true; unplugged.raycastTarget = false; unplugged.enabled = false;

                // the slab starts under the cell's rim, so the two read as one piece
                float x = side - 5, w = panelWidth - x, rim = side * .165f, high = side - 2 * rim;
                field = hud.Box("生命底", panel, new Vector2(x, 0), new Vector2(w, side), UiSkin.TrackFill);
                if (RuneArt.Dress(field, "selui-slab-field", side)) field.gameObject.AddComponent<Mask>();   // the cut corners trim what runs in it
                width = w - 2 * rim;
                Image Run(string name, Color color, float height)
                {
                    var run = hud.Box(name, field.transform, new Vector2(rim, -rim), new Vector2(0, height), color);
                    run.raycastTarget = false;
                    if (GameSprites.Get("selui-bar-mineral") is { } mineral)
                    {
                        run.sprite = mineral; run.type = Image.Type.Tiled;
                        run.pixelsPerUnitMultiplier = mineral.rect.height / high;
                    }
                    return run;
                }
                lost = Run("刚掉的血", LostPale, high);
                fallen = Run("倒地", FallenBright, high);
                fill = Run("生命", Hp, high);
                suitBed = Run("甲底", new Color32(26, 24, 23, 255), Mathf.Round(high * .62f));
                suitFill = Run("甲", Color.white, Mathf.Round(high * .62f) - 3);
                shield = Run("护盾", ShieldBone, Mathf.Round(high * .26f));
                frame = hud.Box("生命框", panel, new Vector2(x, 0), new Vector2(w, side), Color.clear);
                RuneArt.Dress(frame, "selui-slab", side);
                cell.transform.SetAsLastSibling();   // over the slab's end

                number = Bold(hud, "生命值", panel, new Vector2(x + rim, 1), new Vector2(width, side), numberSize, TextAnchor.MiddleCenter);
            }

            internal static Text Bold(LevelHud hud, string name, Transform parent, Vector2 at, Vector2 size, int fontSize, TextAnchor align)
            {
                var text = hud.PracticeText(name, parent, at, size, fontSize, align);
                text.fontStyle = FontStyle.Bold; text.color = CapInk;
                text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
                var line = text.gameObject.AddComponent<Outline>();
                line.effectColor = new Color32(14, 13, 12, 255); line.effectDistance = new Vector2(1.6f, -1.6f);
                return text;
            }

            /// The player's own colour (LanMenu.SeatColor) in the face's groove.
            internal void Wear(Color seat) { if (groove) { seat.a = groove.color.a; groove.color = seat; } }

            internal void Face(Sprite portrait)
            {
                face.sprite = portrait;
                face.enabled = portrait;
            }

            void Break(bool on)
            {
                if (broken == on) return;
                broken = on;
                RuneArt.Dress(cell, on ? "selui-cell-broken" : "selui-cell", cell.rectTransform.sizeDelta.y);
                RuneArt.Dress(frame, on ? "selui-slab-broken" : "selui-slab", frame.rectTransform.sizeDelta.y);
            }

            /// `suit`: Buck's armour has its own bar over his, and the number is its. `shieldHp` runs along the bar's top; a fallen hero needs a teammate, so it stands out
            /// most: the face keeps its colours and the whole channel is bright red, slowly breathing. `rescue` (0-1) is how far one has
            /// helped it up: amber fills the bar. Only whoever dropped or left goes grey.
            internal void Show(int hp, int maxHp, float shieldHp, float rescue, Presence presence, bool coop, bool locked = false, float flash = 0f,
                (int kind, int hp, int max) suit = default)
            {
                float now = Time.unscaledTime, breath = .5f + .5f * Mathf.Sin(now * 3.4f);
                bool here = presence == Presence.Here, down = here && hp <= 0 && maxHp > 0;
                float health = presence == Presence.Here || presence == Presence.Dropped ? Mathf.Clamp01(hp / (float)Mathf.Max(1, maxHp)) : 0f;
                if (shown < 0 || health >= lag || !here) lag = health;
                else if (health < shown) lagAt = now + LagHold;
                else if (now > lagAt) lag = Mathf.Max(health, lag - LagSpeed * Time.unscaledDeltaTime);
                shown = health;

                Break(presence == Presence.Left);
                Long(fill, down ? rescue : health);
                Long(lost, lag);
                Long(shield, down || !here ? 0 : Mathf.Clamp01(shieldHp / Mathf.Max(1, maxHp)));
                bool suited = here && !down && suit.kind > 0 && suit.max > 0;   // the armour's own bar lies over his, which waits below it
                float left = suited ? Mathf.Clamp01(suit.hp / (float)suit.max) : 0f;
                Long(suitBed, suited ? 1f : 0f);
                Long(suitFill, left);
                if (suited) suitFill.color = left < .3f ? Color.Lerp(SuitColors[suit.kind - 1], Color.white, .55f * breath) : SuitColors[suit.kind - 1];
                bool low = health < .3f;
                fill.color = !here ? new Color(.42f, .42f, .42f) : down ? RuneArt.Amber
                    : locked ? HpLocked : low ? Color.Lerp(HpLow, new Color32(226, 112, 78, 255), breath) : Hp;
                if (flash > 0f) fill.color = Color.Lerp(fill.color, Color.white, flash);   // QuickCheats: the lock went on or off
                Long(fallen, down ? 1f : 0f);
                fallen.color = rescue > 0f ? FallenDim : Color.Lerp(FallenDim, FallenBright, breath);   // steady and dark under the amber
                frame.color = cell.color = presence == Presence.Dropped || presence == Presence.Away ? new Color(.62f, .62f, .62f) : Color.white;
                unplugged.enabled = unplugged.sprite && presence is Presence.Dropped or Presence.Away;   // a pulled plug over the greyed face
                if (groove)
                {
                    var c = groove.color;
                    c.a = !coop || presence == Presence.Left ? 0f : presence == Presence.Dropped ? .25f + .5f * breath : presence == Presence.Away ? .25f : 1f;
                    groove.color = c;
                }

                if (!here && !grey && Resources.Load<Shader>("UiGrey") is { } shader) grey = new Material(shader);
                face.material = !here && grey ? grey : null;
                face.color = presence switch
                {
                    Presence.Loading => new Color(.7f, .7f, .7f, .35f + .45f * breath),
                    Presence.Dropped => new Color(.62f, .62f, .62f, .45f + .45f * breath),
                    Presence.Away => new Color(.4f, .4f, .4f, .8f),
                    Presence.Left => new Color(.3f, .3f, .3f, .7f),
                    _ => Color.white,
                };
                number.text = suited ? $"{suit.hp} / {suit.max}" : here && hp > 0 ? $"{hp} / {maxHp}" : "";
                if (tag) tag.color = new Color(tag.color.r, tag.color.g, tag.color.b, here ? 1f : presence == Presence.Left ? .35f : .6f);
                Shows = presence + (down ? " down" + (rescue > 0f ? " helped" : "") : here ? (low ? " low" : health >= 1f ? " full" : "") + (shield.enabled ? " shield" : "") + (suited ? " suit" : "") : "");
            }

            void Long(Image run, float share)
            {
                run.rectTransform.sizeDelta = new Vector2(width * share, run.rectTransform.sizeDelta.y);
                run.enabled = share > 0f;
            }
        }

        void BuildHeroPanel()
        {
            combatRow = new GameObject("战斗状态栏", typeof(RectTransform)).GetComponent<RectTransform>();
            combatRow.SetParent(transform, false);
            Place(combatRow, new Vector2(RowLeft, -RowTop), new Vector2(1920 - 2 * RowLeft, SecondRow));
            var panel = Box("英雄", combatRow, Vector2.zero, new Vector2(HeroPanelWidth, HeroSide), Color.clear);
            heroVital = new Vital(this, panel.transform, HeroPanelWidth, HeroSide, 24);
            hpFill = heroVital.fill;
            if (LanSession.Active) heroVital.Wear(LanMenu.SeatColor(LanSession.LocalSeat));
        }

        void BuildTeamPanel()
        {
            teamPanel = Box("队友", combatRow, new Vector2(HeroPanelWidth + PanelGap, -UnderSkillRow), new Vector2(3 * (TeamWidth + PanelGap), TeamSide), Color.clear).rectTransform;
            teamPanel.GetComponent<Image>().raycastTarget = false;
            for (int i = 0; i < 3; i++)
            {
                var row = Box("队友 " + (i + 1), teamPanel, new Vector2(i * (TeamWidth + PanelGap), 0), new Vector2(TeamWidth, TeamSide), Color.clear);
                var r = new TeamRow { root = row.rectTransform, vital = new Vital(this, row.transform, TeamWidth, TeamSide, 19) };
                r.vital.tag = Vital.Bold(this, "玩家号", r.vital.cell.transform, new Vector2(1, -TeamSide + 20), new Vector2(34, 20), 17, TextAnchor.LowerLeft);
                row.gameObject.SetActive(false);
                teamRows.Add(r);
            }
        }

        /// The hero panel's face and health.
        void ShowHero(CharacterDef def, int hp, int maxHp, float shield, float rescue = 0f, bool locked = false, (int kind, int hp, int max) suit = default)
        {
            if (def != null && def != heroShown)
            {
                heroShown = def;
                heroVital.Face(assets.Portrait(def.id));
            }
            heroVital.Show(hp, maxHp, shield, rescue, Presence.Here, LanSession.Active, locked, HealthFlash, suit);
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
                if (r.seat != s.seat)
                {
                    r.seat = s.seat;
                    r.offlineAt = s.online ? Online : float.NegativeInfinity;   // gone since an earlier room: this one is already for the smaller party
                    r.vital.tag.text = $"{s.seat + 1}P";   // as on the board where the heroes are chosen
                }
                var own = LanMenu.SeatColor(s.seat);   // by hero, so it follows a change of hero
                r.vital.Wear(own);
                r.vital.tag.color = own;
                bool seen = LanWorld.SeatStatus(s.seat, out var now);
                int hero = seen && LanSession.ValidCharacter(now.character) ? now.character : s.character;
                if (hero != r.character && LanSession.ValidCharacter(hero))
                {
                    r.character = hero;
                    r.vital.Face(assets.Portrait(CharacterDef.Roster[hero].id));
                }
                if (s.online) r.offlineAt = Online;
                else if (r.offlineAt == Online) r.offlineAt = Time.unscaledTime;
                var presence = LanProgress.HasLeft(s.seat) ? Presence.Left
                    : !s.online ? Time.unscaledTime - r.offlineAt < LanWorld.DropGrace ? Presence.Dropped : Presence.Away
                    : seen ? Presence.Here : Presence.Loading;
                // the host also sees which guests have their health locked (QuickCheats)
                r.vital.Show(now.hp, now.maxHp, now.shield, now.rescue, presence, true, LanSession.IsHost && QuickCheats.SeatLock[s.seat], 0f, now.suit);
            }
            for (; row < teamRows.Count; row++) teamRows[row].root.gameObject.SetActive(false);
        }

        /// For the checks: what this HUD shows of the hero on `seat` (its own panel or a teammate's row); null without one.
        internal string TestVital(int seat) => (seat == LanSession.LocalSeat ? heroVital : teamRows.Find(r => r.seat == seat && r.root.gameObject.activeSelf)?.vital)?.Shows;
    }
}
