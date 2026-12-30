using System;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 可复用的确认框：任何菜单页上调 Ask(...)，盖一层，焦点先停在「不做」那一边，Esc / 手柄 B 等于不做。
    public sealed partial class LanMenu
    {
        sealed class Question { internal string ask, detail, yes, no; internal Action act, deny; }
        Text askLine;
        Question question;      // up over the page; a page change takes it away
        bool asking;            // it is drawn: the focus and the keys are its own

        /// Ask before doing something that cannot be taken back. `detail` may be null; `act` runs on yes, after the box is gone.
        void Ask(string ask, string detail, string yes, Action act, string no = "取消")
        {
            question = new Question { ask = ask, detail = detail, yes = yes, no = no, act = act };
            Draw();
        }

        void Answer(bool yes)
        {
            var act = yes ? question?.act : question?.deny;
            question = null;
            Draw();          // the page again, the focus back on the button that asked
            act?.Invoke();
        }

        void DrawQuestion(RectTransform root)
        {
            asking = true;
            var veil = Box(root, "确认框底", 0, 0, 1, 1);
            Stretch(veil);
            veil.gameObject.AddComponent<Image>().color = new Color(.03f, .025f, .02f, .6f);   // also keeps the mouse off the page
            bool words = !string.IsNullOrEmpty(question.detail);
            float height = words ? 262 : 190;
            panel = Box(root, "确认框", 0, 0, 560, height);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.anchoredPosition = Vector2.zero;
            focusFrame = null; focusArt = null;   // those were the page's
            if (RuneKit) RunePanelArt(18, 18, .5f);
            else UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            var ask = askLine = Label(panel, question.ask, 26, Cream, 40, 34, 480, 42, true);
            ask.alignment = TextAnchor.MiddleCenter;
            if (words)
            {
                var detail = Label(panel, question.detail, 18, Muted, 48, 84, 464, 74);
                detail.alignment = TextAnchor.UpperCenter;
                detail.horizontalOverflow = HorizontalWrapMode.Wrap;
                detail.lineSpacing = 1.15f;
            }
            var no = Button(question.no, 48, height - 88, 224, () => Answer(false), false, true, 54, 20);
            Button(question.yes, 288, height - 88, 224, () => Answer(true), false, true, 54, 20);
            controls = panel.GetComponentsInChildren<Selectable>();
            no.Select();
        }
    }
}
