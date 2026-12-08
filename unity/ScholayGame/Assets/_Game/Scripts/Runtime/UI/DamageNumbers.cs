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
            if (LanMenu.BlocksInput || LanWorld.StoryVisible)
                for (int seat = -1; seat < 4; seat++) HideActionMeter(seat);
        }

        /// Damage numbers stay hidden in fights: a critical hit shows itself with a flash of light instead (Fx.Impact).
        /// The switch is kept for a settings option later.
        public static bool ShowDamage = false;

        /// A hit's damage, shown only while ShowDamage is on.
        public static void Show(Vector3 world, int value, bool big, bool critical = false)
        {
            if (ShowDamage) Number(world, value, big, critical);
        }

        /// A number that is always shown: the camp training dummy's damage readout, a boss's dice roll.
        public static void Number(Vector3 world, int value, bool big, bool critical = false)
        {
            if (!inst) return;
            var go = new GameObject("dmg", typeof(RectTransform));
            go.transform.SetParent(inst.transform, false);
            var t = go.AddComponent<Text>();
            t.font = inst.font;
            t.text = critical ? value + "!" : value.ToString();
            t.fontSize = big ? 56 : 40;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = critical ? new Color32(255, 224, 74, 255) : big ? new Color32(255, 191, 114, 255) : new Color32(255, 244, 215, 255);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var o = go.AddComponent<Outline>();
            o.effectColor = new Color32(33, 57, 44, 255);
            o.effectDistance = new Vector2(3, -3);
            go.AddComponent<FloatingNumber>().Init(world + (Vector3)(Random.insideUnitCircle * 0.2f));
        }
    }
}
