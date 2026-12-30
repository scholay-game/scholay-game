using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    // 手柄在装备页的光标（总台 12-25）：卸下、穿上、卖掉、丢掉、换套、翻页签之后留在原来那一格，那格空了也留着。
    // The page is drawn again after every one of those and the focus is found by the control's name; a cell that has emptied
    // has no such control, and the focus fell to the page's first button, ×, where the next press closed the page.
    // Only for the pad: after the keyboard or the mouse the name decides, as before.
    public sealed partial class LanMenu
    {
        bool gearByPad;          // the last thing pressed on the page was the pad
        Vector2? gearPlace;      // where the focused control stood when the page was last left or drawn again
        bool gearPlaceCell;      // it was a cell (a piece's, or an empty one the cursor was kept on)
        int gearPlaceTab;        // the backpack tab shown then
        int gearDrawnTab;        // the backpack tab on the page now

        void ForgetGearPlace() { gearByPad = false; gearPlace = null; }

        /// Every frame on the gear page: whose press comes next.
        void WatchGearDevice(Keyboard kb, Gamepad pad)
        {
            if (kb?.anyKey.wasPressedThisFrame == true || Mouse.current?.leftButton.isPressed == true) gearByPad = false;
            else if (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame ||
                pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame ||
                pad.dpad.left.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame || pad.dpad.up.wasPressedThisFrame || pad.dpad.down.wasPressedThisFrame ||
                pad.leftStick.left.wasPressedThisFrame || pad.leftStick.right.wasPressedThisFrame || pad.leftStick.up.wasPressedThisFrame || pad.leftStick.down.wasPressedThisFrame))
                gearByPad = true;
        }

        void RememberGearPlace(Selectable control)
        {
            if (page != Page.Gear || control.transform.parent != panel) return;
            gearPlace = ((RectTransform)control.transform).anchoredPosition;
            gearPlaceCell = control.GetComponent<GearHover>();
            gearPlaceTab = gearDrawnTab;
        }

        /// The control the pad's cursor goes back to on a gear page just drawn: whatever stands in the same place now, a cell
        /// with nothing to press included. Null: the name decides.
        Selectable GearPadTarget()
        {
            if (page != Page.Gear || !gearByPad || gearPlace is not { } at) return null;
            bool Here(Component c) => (((RectTransform)c.transform).anchoredPosition - at).sqrMagnitude < 1;
            var same = controls.FirstOrDefault(c => c.transform.parent == panel && Here(c));
            if (same) return same;
            if (!gearPlaceCell) return null;
            foreach (Transform child in panel)
                if (Here(child) && ((RectTransform)child).sizeDelta == new Vector2(GearCell, GearCell) && child.GetComponent<Image>()) return KeepCell((RectTransform)child);
            if (gearPlaceTab != gearDrawnTab)   // another tab with fewer pieces: its last one, or the tab itself when it has none
                return controls.LastOrDefault(c => c.GetComponent<GearHover>() && c.name.StartsWith("背包")) ?? controls.FirstOrDefault(c => c.name == "页签" + gearTab);
            // a tab draws no free cells: the last piece of it just went, so the cursor's cell is drawn bare
            var cell = Box(panel, "空格", at.x, -at.y, GearCell, GearCell);
            StoneCell(cell, Color.clear);
            return KeepCell(cell);
        }

        /// The cursor may rest on this cell: nothing happens on confirm, and no piece's details show.
        Selectable KeepCell(RectTransform cell)
        {
            var kept = cell.GetComponent<Selectable>();
            if (kept) return kept;
            var stone = cell.GetComponent<Image>();
            stone.raycastTarget = false;   // the pointer passes over it as before
            kept = cell.gameObject.AddComponent<Selectable>();
            kept.transition = Selectable.Transition.None;
            kept.targetGraphic = stone;
            if (!cell.Find("角选")) Box(cell, "角选", 0, 0, 0, 0);   // the same four corners as on a piece
            cell.gameObject.AddComponent<GearHover>().onFocus = () => FocusGear(-1);
            return kept;
        }
    }
}
