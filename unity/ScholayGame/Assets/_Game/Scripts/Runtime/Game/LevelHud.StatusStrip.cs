using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // Under the hero's own panel: what is on the hero now (灼烧, 冰缓, 感电, 狂暴 ...) as small stone cells with the stacks or the
    // seconds left. The moves at work and cooling down are on the skill row alone (主创 12-20: they stood here a second time).
    // Solo reads the hero's StatusHost, co-op the seat's HUD row, the same for host and guests.
    public partial class LevelHud
    {
        const int StatusCells = 6;
        const float StatusCell = 39, StatusStep = (HeroPanelWidth - StatusCell) / (StatusCells - 1);
        RectTransform statusStrip;
        readonly Image[] statusBg = new Image[StatusCells], statusIcon = new Image[StatusCells];
        readonly Text[] statusText = new Text[StatusCells];

        void BuildStatusStrip()
        {
            statusStrip = new GameObject("状态栏", typeof(RectTransform)).GetComponent<RectTransform>();
            statusStrip.SetParent(combatRow, false);
            Place(statusStrip, new Vector2(0, -SecondRow - StudyRowHeight - 5), new Vector2(HeroPanelWidth, StatusCell));
            const float inset = 5;
            for (int i = 0; i < StatusCells; i++)
            {
                var bg = Box("状态 " + (i + 1), statusStrip, new Vector2(i * StatusStep, 0), new Vector2(StatusCell, StatusCell), UiSkin.SlotFill);
                RuneArt.Dress(bg, "selui-cell", StatusCell);
                bg.raycastTarget = false;
                var icon = Box("图标", bg.transform, new Vector2(inset, -inset), new Vector2(StatusCell - 2 * inset, StatusCell - 2 * inset), Color.white);
                icon.preserveAspect = true; icon.raycastTarget = false;
                statusBg[i] = bg; statusIcon[i] = icon;
                statusText[i] = Vital.Bold(this, "数字", bg.transform, new Vector2(0, -StatusCell + 18), new Vector2(StatusCell - 1, 18), 16, TextAnchor.LowerRight);
                bg.gameObject.SetActive(false);
            }
        }

        /// The number on a status' cell: its stacks, or the whole seconds left of one that does not stack.
        internal static string StatusNumber(StatusDef def, int stacks, float left) =>
            def.maxStacks > 1 ? stacks.ToString() : left >= 1f ? Mathf.CeilToInt(left).ToString() : "";

        static IEnumerable<(string id, string number)> StatusesOf(StatusHost host)
        {
            if (host != null) foreach (var (def, stacks, left) in host.Active) yield return (def.id, StatusNumber(def, stacks, left));
        }

        static IEnumerable<(string id, string number)> StatusesOf(LanWorld.SeatHud hud)
        {
            for (int i = 0; i < (hud?.statusIds?.Length ?? 0); i++) yield return (hud.statusIds[i], hud.statusNumbers[i]);
        }

        /// For the checks: the icons shown now.
        internal string TestStatuses()
        {
            var on = new List<string>();
            for (int i = 0; i < StatusCells; i++) if (statusBg[i] && statusBg[i].gameObject.activeSelf) on.Add(statusIcon[i].sprite.name + statusText[i].text);
            return string.Join(", ", on);
        }

        void UpdateStatusStrip(IEnumerable<(string id, string number)> statuses)
        {
            if (!statusStrip) return;
            int used = 0;
            foreach (var (id, number) in statuses)
            {
                var icon = GameSprites.Get("status-" + id);
                if (!icon || used >= StatusCells) continue;
                statusBg[used].gameObject.SetActive(true);
                statusIcon[used].sprite = icon;
                statusText[used++].text = number;
            }
            for (int i = used; i < StatusCells; i++)
                if (statusBg[i].gameObject.activeSelf) statusBg[i].gameObject.SetActive(false);
        }
    }
}
