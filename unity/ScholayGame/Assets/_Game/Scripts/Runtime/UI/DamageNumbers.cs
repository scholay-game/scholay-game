using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Floating damage numbers and actor progress on the camera's HUD canvas.
    public partial class DamageNumbers : MonoBehaviour
    {
        static DamageNumbers inst;
        Font font;

        Canvas canvas;

        void Awake() { inst = this; canvas = GetComponentInParent<Canvas>(); font = (UiSkin.GameFont ? UiSkin.GameFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")); }

        void OnDestroy()
        {
            if (inst == this) inst = null;
        }

        void LateUpdate()
        {
            TickNumbers();
            if (LanMenu.BlocksInput || LanWorld.StoryVisible)
                for (int seat = -1; seat < 4; seat++) HideActionMeter(seat);
        }

        /// A short word that floats up like a number (a worn piece at work: 「Zz」 over a sleeper, a move's name, 「认输」).
        public static void Word(Vector3 world, string word, Color color)
        {
            if (!inst || string.IsNullOrEmpty(word)) return;
            var go = new GameObject("word", typeof(RectTransform));
            go.transform.SetParent(inst.transform, false);
            var t = go.AddComponent<Text>();
            t.font = inst.font;
            t.text = word;
            t.fontSize = 36;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var o = go.AddComponent<Outline>();
            o.effectColor = new Color32(33, 57, 44, 255);
            o.effectDistance = new Vector2(3, -3);
            go.AddComponent<FloatingNumber>().Init(world);
        }
    }
}
