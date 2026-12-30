using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 键位自定义 on a phone (主创 12-29): 游戏设置 → 键位. The buttons on the glass are dragged where they stand (TouchPad.Edit); this is the panel in
    /// the middle: which scheme, how big and how clear the chosen button is, which parts there are, and 保存.
    public sealed partial class LanMenu
    {
        int touchKeysDrawn = -1;
        bool touchPanelSmall;
        Vector2 touchPanelAt;
        RectTransform touchPanel;

        /// A finger on the panel is the panel's, not a button's under it.
        internal static bool OverTouchPanel(Vector2 pixels) => !instance || instance.page != Page.TouchKeys || instance.question != null ||
            instance.touchPanel && RectTransformUtility.RectangleContainsScreenPoint(instance.touchPanel, pixels, null);

        void OpenTouchKeys()
        {
            touchPanelSmall = false; touchPanelAt = Vector2.zero;
            TouchPad.BeginEdit();
            Show(Page.TouchKeys);
        }
        void CloseTouchKeys(bool keep) { TouchPad.EndEdit(keep); settingsTab = 0; Show(Page.Settings); }
        /// 不存, and the phone's own back gesture.
        void LeaveTouchKeys()
        {
            if (TouchPad.Changed) Ask("不保存就离开？", null, "离开", () => CloseTouchKeys(false), "再改改");
            else CloseTouchKeys(false);
        }

        void WatchTouchKeys()
        {
            if (page != Page.TouchKeys) return;
            if (!TouchPad.Editing) { Show(Page.Settings); return; }
            if (touchKeysDrawn != TouchPad.EditVersion && question == null) Draw();
        }

        void DrawTouchKeys(RectTransform root)
        {
            touchKeysDrawn = TouchPad.EditVersion;
            const float w = 600; float h = touchPanelSmall ? 66 : 424;
            panel = touchPanel = Box(root, "键位自定义", 0, 0, w, h);
            panel.anchorMin = panel.anchorMax = new Vector2(.5f, .5f); panel.pivot = new Vector2(.5f, 1f);
            panel.anchoredPosition = touchPanelAt + new Vector2(-54, 196);
            RuneBack(panel, 14, 14, .5f); runeSkin = runePage = RuneKit;
            var bar = Box(panel, "拖动", 0, 0, w, 62);
            bar.gameObject.AddComponent<Image>().color = Color.clear;
            bar.gameObject.AddComponent<DragPanel>().Set(panel, canvas, d => touchPanelAt += d);
            Label(bar, "键位自定义", 25, Cream, 28, 11, 240, 42, true);
            Button(touchPanelSmall ? "展开" : "收起", w - 116, 13, 92, () => { touchPanelSmall = !touchPanelSmall; Draw(); }, height: 40, fontSize: 18);
            if (touchPanelSmall) return;

            var layout = TouchPad.Edited; var part = TouchPad.Chosen;
            for (int i = 0; i < TouchLayout.Schemes; i++)
            {
                int n = i;
                TabButton(layout == null ? "" : "方案" + "一二三四"[i], 24 + i * 139, 66, 133, () => TouchPad.PickScheme(n), i == TouchPad.Scheme, 42, 19);
            }
            Label(panel, "正在调　" + TouchPad.NameOf(part.id), 19, Gold, 30, 116, 330, 40);
            if (TouchLayout.MayHide(part.id)) Tick("显示", w - 122, 116, part.shown, () => TouchPad.ShowChosen(!TouchPad.Chosen.shown));
            Slide("大小", 158, Mathf.InverseLerp(TouchLayout.Smallest, TouchLayout.Largest, part.size), part.size,
                v => Mathf.Lerp(TouchLayout.Smallest, TouchLayout.Largest, v), TouchPad.SizeChosen);
            Slide("透明度", 202, Mathf.InverseLerp(TouchLayout.Clearest, 1f, part.clear), part.clear, v => Mathf.Lerp(TouchLayout.Clearest, 1f, v), TouchPad.ClearChosen);
            Label(panel, "要哪些", 19, Cream, 30, 252, 80, 40);
            for (int i = 0; i < TouchPad.Groups.Length; i++)
            {
                int n = i; bool on = TouchPad.GroupOn(i);
                Tick(TouchPad.Groups[i].says, new[] { 104f, 212f, 340f, 468f }[i], 252, on, () => TouchPad.ShowGroup(n, !on));
            }
            Label(panel, "摇杆", 19, Cream, 30, 302, 80, 40);
            TabButton("手指落哪在哪", 104, 300, 190, () => TouchPad.StickStays(false), !layout.stickStays, 42, 17);
            TabButton("固定位置", 302, 300, 160, () => TouchPad.StickStays(true), layout.stickStays, 42, 17);
            Button("恢复默认", 24, 360, 133, TouchPad.ResetScheme, height: 44, fontSize: 18);
            Button("撤销一步", 163, 360, 133, TouchPad.Undo, false, TouchPad.CanUndo, 44, 18);
            Button("不存", 302, 360, 133, LeaveTouchKeys, height: 44, fontSize: 18);
            Button("保存", 441, 360, 133, () => CloseTouchKeys(true), true, true, 44, 18);

            void Slide(string says, float y, float value, float shows, System.Func<float, float> to, System.Action<float> set)
            {
                Label(panel, says, 19, Cream, 30, y, 80, 44);
                var number = Label(panel, Mathf.RoundToInt(shows * 100) + "%", 18, Cream, w - 92, y, 64, 44); number.alignment = TextAnchor.MiddleRight;
                SliderBar(says, 100, y - 6, 404, value, v => { set(to(v)); number.text = Mathf.RoundToInt(to(v) * 100) + "%"; });
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// For the checks: any page closed, back to the fight.
        internal static void DevPlay() { if (instance) instance.Show(Page.Playing); }
        internal static void DevSound() { if (instance) { instance.Show(Page.Pause); instance.OpenSettings(); instance.settingsTab = 0; instance.Draw(); } }
        /// For the checks: from the fight to the page, or 保存 and back to the fight.
        internal static void DevTouchKeys(bool save = false)
        {
            if (!instance) return;
            if (!save) { instance.Show(Page.Pause); instance.OpenSettings(); instance.OpenTouchKeys(); }
            else { instance.CloseTouchKeys(true); instance.Show(Page.Pause); instance.Show(Page.Playing); }
        }
#endif

        /// A small box to tick, its words beside it; the words answer too.
        void Tick(string says, float x, float y, bool on, System.Action flip)
        {
            var row = Box(panel, says, x, y, 34 + says.Length * 19, 40);
            var hit = row.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            var box = Box(row, "框", 2, 8, 24, 24).gameObject.AddComponent<Image>(); box.raycastTarget = false;
            box.color = on ? new Color32(122, 82, 38, 255) : new Color32(26, 23, 21, 255);
            var edge = box.gameObject.AddComponent<Outline>(); edge.effectColor = on ? new Color32(214, 150, 62, 255) : new Color32(112, 102, 88, 255); edge.effectDistance = new Vector2(1.5f, -1.5f);
            if (on) Label(box.transform, "√", 20, BoardWhite, 0, -1, 24, 24, true).alignment = TextAnchor.MiddleCenter;
            Label(row, says, 18, on ? Cream : Muted, 33, 0, says.Length * 19 + 6, 40);
            var button = row.gameObject.AddComponent<Button>(); button.transition = Selectable.Transition.None; button.targetGraphic = hit;
            button.onClick.AddListener(() => { GameAudio.Play(GameAudio.Cue.Click); flip(); });
        }

        /// The panel's head: it goes where it is dragged.
        sealed class DragPanel : MonoBehaviour, IDragHandler
        {
            RectTransform panel; Canvas on; System.Action<Vector2> moved;
            internal void Set(RectTransform p, Canvas c, System.Action<Vector2> m) { panel = p; on = c; moved = m; }
            public void OnDrag(PointerEventData e)
            {
                var was = panel.anchoredPosition; var room = ((RectTransform)on.transform).rect.size / 2f;
                var to = was + e.delta / on.scaleFactor;
                to = new Vector2(Mathf.Clamp(to.x, -room.x + 200, room.x - 200), Mathf.Clamp(to.y, -room.y + 70, room.y - 4));
                panel.anchoredPosition = to; moved(to - was);
            }
        }
    }
}
