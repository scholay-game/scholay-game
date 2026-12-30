using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    public sealed partial class LanMenu
    {
        readonly Dictionary<Page,string> focused = new();
        Page lastDrawn, settingsOrigin;
        Selectable[] controls = System.Array.Empty<Selectable>();
        RectTransform focusFrame;

        bool IsPausePage(Page value) => value == Page.Pause || value == Page.RouteMap || value == Page.PracticeHeroes || value == Page.Study || value == Page.Merchant || value == Page.Gear || value == Page.Camp || (value is Page.Settings or Page.TouchKeys && settingsOrigin == Page.Pause)
            || (value == Page.FieldGuide && guideOrigin == Page.Pause)
            || (value == Page.RhinoSkills && skillsOrigin == Page.Pause);
        void OpenSettings() { settingsOrigin = page; settingsTab = 0; focused.Remove(Page.Settings); Show(Page.Settings); }

        Selectable CurrentControl()
        {
            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            return selected && panel && selected.transform.IsChildOf(panel) ? selected.GetComponent<Selectable>() : null;
        }

        /// For the checks: the control the keyboard focus is on, null unless the yellow frame is really drawn round it
        /// (on that control, shown, its four strips switched on).
        internal string FramedControl
        {
            get
            {
                var control = CurrentControl();
                if (!control) return null;
                if (control.TryGetComponent<LitBySelf>(out var own)) return own.Lit ? control.name : null;
                if (focusArt) return (focusArt.isActiveAndEnabled && focusArt.sprite || GearCorners.Lit(control.transform)) && focusArt.transform.IsChildOf(control.transform) ? control.name : null;
                if (!focusFrame || focusFrame.parent != control.transform || !focusFrame.gameObject.activeInHierarchy) return null;
                var strips = focusFrame.GetComponentsInChildren<UnityEngine.UI.Image>(true);
                return strips.Length == 4 && strips.All(strip => strip.isActiveAndEnabled) ? control.name : null;
            }
        }

        void RememberFocus()
        {
            if (asking) return;   // the box's own buttons are nobody's place to come back to
            var control = CurrentControl();
            if (!control) return;
            focused[page] = control.name;
            RememberGearPlace(control);
        }

        void RestoreFocus()
        {
            if (chatOpen) { controls = panel.GetComponentsInChildren<Selectable>().Where(c => c.IsInteractable()).ToArray(); return; }   // somebody is typing: the page gets it back afterwards
            controls = panel.GetComponentsInChildren<Selectable>().Where(c => c.IsInteractable()).ToArray();
            if (controls.Length == 0 || !EventSystem.current) return;
            focused.TryGetValue(page, out var name);
            var target = GearPadTarget();
            if (!target) target = controls.FirstOrDefault(c => c.name == name);
            // A trade or a study that greys out its own slot keeps the focus there (confirm does nothing on it), so
            // mashing the key cannot spill over onto the next slot and spend on something else. The same for 更新内容's
            // page buttons at either end: one press too many must not land on 返回 and leave the page.
            if (!target && name != null && (page == Page.Merchant || page == Page.Study || page == Page.Updates || (page == Page.Camp && campPage == CampPage.Chief)))
                target = panel.GetComponentsInChildren<Selectable>().FirstOrDefault(c => c.name == name);
            // Selecting an editable field immediately opens its editor. Start discovery on a button.
            if (!target) target = controls.FirstOrDefault(c => c is Button) ?? controls[0];
            if (page == Page.Settings && name == null) target = controls[0];
            target.Select();
        }

        void CycleFocus(int direction)
        {
            if (controls.Length == 0 || !EventSystem.current) return;
            var selected = CurrentControl();
            if (selected is InputField editing) editing.DeactivateInputField();
            int current = System.Array.IndexOf(controls, selected);
            controls[(current + direction + controls.Length) % controls.Length].Select();
            GameAudio.Play(GameAudio.Cue.UiFocus);
        }

        static bool KeyPressed(UnityEngine.InputSystem.Controls.ButtonControl key, KeyCode legacy)
        {
            if (ChatHasKeys) return false;
            if (key?.wasPressedThisFrame == true || legacy == KeyCode.Escape && TouchPad.Back) return true;
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(legacy);
#else
            return false;
#endif
        }

        /// The player's own key for `key` (KeyBinds), or its gamepad button when `pad` is given; `legacy` as KeyPressed, while the key is the built-in one.
        static bool Bound(GameKey key, KeyCode legacy, Gamepad pad)
        {
            if (pad != null && KeyBinds.Down(key, kb: false)) return true;
            if (ChatHasKeys) return false;
            if (KeyBinds.Down(key, pad: false)) return true;
            return KeyBinds.AtDefault(key) && KeyPressed(null, legacy);
        }

        bool confirmHeld;
        void Navigate(Keyboard kb, Gamepad pad)
        {
            if (page == Page.PracticeHeroes && Time.frameCount == practicePickerOpenedFrame) return;
            if (page == Page.PracticeHeroes && (KeyPressed(kb?.rKey, KeyCode.R) || pad?.buttonWest.wasPressedThisFrame == true))
            {
                var current = CurrentControl();
                if (current)
                {
                    int choice = CharacterDef.Roster.FindIndex(hero => current.name == hero.displayName || current.name == "队籍 " + hero.displayName);
                    if (choice >= 0) ChangeRecruit(choice);
                }
                return;
            }
            if (KeyPressed(kb?.tabKey, KeyCode.Tab))
            {
                bool reverse = kb?.shiftKey.isPressed == true;
#if ENABLE_LEGACY_INPUT_MANAGER
                reverse |= Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
                CycleFocus(reverse ? -1 : 1);
                return;
            }
            var selected = CurrentControl();
            bool enter = kb?.enterKey.isPressed == true || kb?.numpadEnterKey.isPressed == true;
            bool held = enter || kb?.spaceKey.isPressed == true || pad?.buttonSouth.isPressed == true;
            bool enterPressed = KeyPressed(kb?.enterKey, KeyCode.Return) || KeyPressed(kb?.numpadEnterKey, KeyCode.KeypadEnter);
            bool submitPressed = enterPressed || KeyPressed(kb?.spaceKey, KeyCode.Space) || pad?.buttonSouth.wasPressedThisFrame == true;
            bool confirm = !confirmHeld && (held || submitPressed);
            if (page == Page.PracticeHeroes) confirm |= KeyPressed(kb?.eKey, KeyCode.E);
            confirmHeld = held;
            if (selected is InputField field && field.isFocused)
            {
                if ((enter || enterPressed || pad?.buttonSouth.wasPressedThisFrame == true) && confirm) { field.DeactivateInputField(); CycleFocus(1); }
                return;
            }
            bool left = KeyPressed(kb?.leftArrowKey, KeyCode.LeftArrow) || KeyPressed(kb?.aKey, KeyCode.A) || pad?.dpad.left.wasPressedThisFrame == true || pad?.leftStick.left.wasPressedThisFrame == true;
            bool right = KeyPressed(kb?.rightArrowKey, KeyCode.RightArrow) || KeyPressed(kb?.dKey, KeyCode.D) || pad?.dpad.right.wasPressedThisFrame == true || pad?.leftStick.right.wasPressedThisFrame == true;
            bool up = KeyPressed(kb?.upArrowKey, KeyCode.UpArrow) || KeyPressed(kb?.wKey, KeyCode.W) || pad?.dpad.up.wasPressedThisFrame == true || pad?.leftStick.up.wasPressedThisFrame == true;
            bool down = KeyPressed(kb?.downArrowKey, KeyCode.DownArrow) || KeyPressed(kb?.sKey, KeyCode.S) || pad?.dpad.down.wasPressedThisFrame == true || pad?.leftStick.down.wasPressedThisFrame == true;
            if (!left && !right && !up && !down && !confirm) return;
            if (!selected) { RestoreFocus(); return; }
            if (confirm)
            {
                if (selected is Button button && button.IsInteractable()) button.onClick.Invoke();
                else if (selected is InputField input) input.ActivateInputField();
                return;
            }
            if (selected is Slider slider && (left || right))
            {
                slider.normalizedValue += left ? -.05f : .05f;
                return;
            }
            var next = up ? selected.FindSelectableOnUp() : down ? selected.FindSelectableOnDown() :
                left ? selected.FindSelectableOnLeft() : selected.FindSelectableOnRight();
            if (next && next.transform.IsChildOf(panel)) { next.Select(); GameAudio.Play(GameAudio.Cue.UiFocus); }
        }

        void LateUpdate()
        {
            if (boardRoot && canvas && canvas.enabled) AnimateBoard();
            if (page == Page.RhinoSkills) TrackStudyDetail();
            if (!canvas || !canvas.enabled || !panel || !EventSystem.current) return;
            var target = CurrentControl();
            if (!target)
            {
                if (focusFrame) focusFrame.gameObject.SetActive(false);
                if (focusArt) { focusArt.gameObject.SetActive(false); GearCorners.Off(focusArt.transform.parent); }
                var kb = Keyboard.current;
                if (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame ||
                    kb.leftArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame ||
                    kb.enterKey.wasPressedThisFrame)) RestoreFocus();
                return;
            }
            if (target.TryGetComponent<LitBySelf>(out _))
            {
                if (focusFrame) focusFrame.gameObject.SetActive(false);
                if (focusArt) { GearCorners.Off(focusArt.transform.parent); Destroy(focusArt.gameObject); focusArt = null; }
                return;
            }
            if (LightFocus(target))
            {
                focusArt.gameObject.SetActive(true);
                if (focusFrame) focusFrame.gameObject.SetActive(false);
                return;
            }
            if (focusArt) { GearCorners.Off(focusArt.transform.parent); Destroy(focusArt.gameObject); focusArt = null; }
            if (!focusFrame)
            {
                focusFrame = Box(panel, "键盘焦点", 0,0,1,1);
                Border(Vector2.zero,new Vector2(1,0),new Vector2(0,3));
                Border(new Vector2(0,1),Vector2.one,new Vector2(0,3));
                Border(Vector2.zero,new Vector2(0,1),new Vector2(3,0));
                Border(new Vector2(1,0),Vector2.one,new Vector2(3,0));
            }
            if (focusFrame.parent != target.transform) focusFrame.SetParent(target.transform, false);
            Stretch(focusFrame); focusFrame.offsetMin = new Vector2(-4,-4); focusFrame.offsetMax = new Vector2(4,4);
            focusFrame.gameObject.SetActive(true);
        }

        void Border(Vector2 min, Vector2 max, Vector2 size)
        {
            var strip = Rule(focusFrame, 0,0,1,1, runePage ? new Color32(226, 162, 72, 255) : new Color32(255, 226, 141, 255));
            strip.anchorMin=min; strip.anchorMax=max; strip.pivot=new Vector2(.5f,.5f);
            strip.anchoredPosition=Vector2.zero; strip.sizeDelta=size;
        }

        RectTransform Rule(Transform parent, float x,float y,float width,float height,Color color)
        {
            var rect = Box(parent, "Line", x,y,width,height);
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color=color; image.raycastTarget=false; return rect;
        }

        void Portrait(Transform parent, string id, float x,float y,float width,float height)
        {
            var image = Box(parent, "Portrait", x,y,width,height).gameObject.AddComponent<UnityEngine.UI.Image>();
            image.sprite = GameSprites.Get("menu-"+id);
            image.preserveAspect = true; image.raycastTarget = false; image.enabled = image.sprite;
        }
    }
}
