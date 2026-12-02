using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Floating damage numbers and actor progress on the camera's HUD canvas.
    public class DamageNumbers : MonoBehaviour
    {
        static DamageNumbers inst;
        Font font;

        sealed class Meter
        {
            public RectTransform root, cast, shells;
            public UnityEngine.UI.Image castFill, firstFill, secondFill;
            public UnityEngine.UI.Text label, command;
            public CanvasGroup meterAlpha;
        }

        const float CastWidth = 84f, CellWidth = 32f, TrackHeight = 9f;
        static readonly Color32 Edge = new Color32(210, 222, 205, 150), Bed = new Color32(20, 34, 31, 120);
        static readonly Color Loading = new Color32(255, 181, 95, 238), Seated = new Color32(255, 221, 158, 250);
        readonly Meter[] meters = new Meter[5]; // Solo plus the four independent LAN seats.
        Canvas canvas;
        Sprite trackSkin;

        void Awake() { inst = this; canvas = GetComponentInParent<Canvas>(); font = (UiSkin.GameFont ? UiSkin.GameFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")); }

        void OnDestroy()
        {
            if (trackSkin) { Destroy(trackSkin.texture); Destroy(trackSkin); }
            if (inst == this) inst = null;
        }

        void LateUpdate()
        {
            if (LanMenu.BlocksInput || LanWorld.StoryVisible)
                for (int seat = -1; seat < 4; seat++) HideActionMeter(seat);
        }

        public static bool CastBarVisible
        {
            get
            {
                if (inst)
                    foreach (var m in inst.meters)
                        if (m != null && m.cast.gameObject.activeInHierarchy) return true;
                return false;
            }
        }

        internal static void HideActionMeter(int seat)
        {
            if (!inst || seat < -1 || seat > 3) return;
            var meter = inst.meters[seat + 1];
            if (meter != null && meter.root.gameObject.activeSelf) meter.root.gameObject.SetActive(false);
        }

        internal static void ActionMeter(int seat, Vector3 world, float cast, string label, bool loading, Vector2 slots, string command = null, bool warning = false)
        {
            if (!inst || !inst.canvas || seat < -1 || seat > 3) return;
            bool casting = cast >= 0f;
            bool showCommand = !string.IsNullOrEmpty(command);
            if ((!casting && !loading && !showCommand) || LanMenu.BlocksInput || LanWorld.StoryVisible)
            {
                HideActionMeter(seat);
                return;
            }
            var canvas = inst.canvas;
            var cam = canvas.worldCamera ? canvas.worldCamera : Camera.main;
            if (!cam) return;
            var screen = cam.WorldToScreenPoint(world);
            if (screen.z <= 0f) { HideActionMeter(seat); return; }
            var m = inst.meters[seat + 1] ??= inst.BuildMeter(seat);
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)inst.transform, screen,
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam, out var point);
            m.root.anchoredPosition = point;
            m.root.gameObject.SetActive(true);
            m.cast.gameObject.SetActive(casting);
            m.meterAlpha.alpha=warning && Mathf.Repeat(Time.time,.4f)>=.24f ? .36f : 1f;
            m.shells.gameObject.SetActive(!casting && loading);
            m.command.gameObject.SetActive(showCommand);
            if (showCommand)
            {
                m.command.text = command;
                m.command.rectTransform.anchoredPosition = new Vector2(0f, casting ? 39f : 17f);
            }
            if (casting)
            {
                m.label.text = label ?? "";
                Fill(m.castFill, CastWidth, cast, PlayerController.CastBarColor);
            }
            else if (loading)
            {
                Fill(m.firstFill, CellWidth, slots.x, slots.x >= 1f ? Seated : Loading);
                Fill(m.secondFill, CellWidth, slots.y, slots.y >= 1f ? Seated : Loading);
            }
        }

        static void Fill(UnityEngine.UI.Image fill, float width, float progress, Color color)
        {
            fill.rectTransform.sizeDelta = new Vector2((width - 4f) * Mathf.Clamp01(progress), TrackHeight - 4f);
            fill.color = color;
        }

        static RectTransform Rect(string name, Transform parent, float width, float height)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        static UnityEngine.UI.Image Ink(RectTransform rt, Color color)
        {
            var image = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        // One nine-sliced graphic: the bed is genuinely translucent, including over bright camp scenery.
        static Sprite MakeTrackSkin()
        {
            const int size = 9;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int dx = Mathf.Min(x, size - 1 - x), dy = Mathf.Min(y, size - 1 - y);
                if (dx + dy < 2) continue;
                pixels[x + y * size] = dx == 0 || dy == 0 || dx + dy == 2 ? Edge : Bed;
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "Action meter track", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f, 0,
                SpriteMeshType.FullRect, new Vector4(3, 3, 3, 3));
        }

        UnityEngine.UI.Image Track(string name, RectTransform parent, float width, float x)
        {
            var track = Rect(name, parent, width, TrackHeight);
            track.anchoredPosition = new Vector2(x, 0);
            if (!trackSkin) trackSkin = MakeTrackSkin();
            var skin = Ink(track, Color.white);
            skin.sprite = trackSkin;
            skin.type = UnityEngine.UI.Image.Type.Sliced;
            var fill = Rect("Fill", track, 0, TrackHeight - 4);
            fill.anchorMin = fill.anchorMax = fill.pivot = new Vector2(0, .5f);
            fill.anchoredPosition = new Vector2(2f, 0);
            return Ink(fill, Color.white);
        }

        Meter BuildMeter(int seat)
        {
            var m = new Meter();
            m.root = Rect(seat < 0 ? "ActionMeter-Solo" : $"ActionMeter-P{seat + 1}", transform, CastWidth, TrackHeight);
            m.cast = Rect("Cast", m.root, CastWidth, TrackHeight);
            m.meterAlpha=m.cast.gameObject.AddComponent<CanvasGroup>();
            m.castFill = Track("Track", m.cast, CastWidth, 0);
            var text = Rect("Label", m.cast, 154f, 22f);
            text.anchoredPosition = new Vector2(0, 16f);
            m.label = text.gameObject.AddComponent<UnityEngine.UI.Text>();
            m.label.font = UiSkin.UiFont;
            m.label.fontSize = 15;
            m.label.alignment = TextAnchor.MiddleCenter;
            m.label.color = new Color32(237, 244, 238, 247);
            m.label.raycastTarget = false;
            var outline = text.gameObject.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color32(24, 29, 27, 210);
            outline.effectDistance = new Vector2(1, -1);
            var command = Instantiate(text, m.root, false);
            command.name = "ComboCommand";
            command.sizeDelta = new Vector2(210f, 24f);
            m.command = command.GetComponent<UnityEngine.UI.Text>();
            m.command.fontSize = 18;
            m.command.fontStyle = FontStyle.Bold;
            m.command.color = new Color32(255, 215, 130, 255);
            command.gameObject.SetActive(false);
            m.shells = Rect("ShellSlots", m.root, 2f * CellWidth + 5f, TrackHeight);
            m.firstFill = Track("Shell1", m.shells, CellWidth, -(CellWidth + 5f) / 2f);
            m.secondFill = Track("Shell2", m.shells, CellWidth, (CellWidth + 5f) / 2f);
            return m;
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
