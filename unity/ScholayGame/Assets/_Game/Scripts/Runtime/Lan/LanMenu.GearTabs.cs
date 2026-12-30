using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    // 背包的页签、套装、选中和品质（主创 12-21）：总览之外每个穿戴部位一个页签（Q / E，手柄的肩键）；看一件套装件时看得到这套
    // 凑齐了几件、凑齐加什么，这套的每一件在哪（身上、背包里、还没有）；选中是格子外的四个角，颜色不撞任何品质；品质铺满格子底。
    public sealed partial class LanMenu
    {
        int gearTab;   // 0 总览, then GearTabSlots[gearTab - 1]
        static readonly string[] GearTabSlots = { "head", "body", "belt", "legs", "feet", "trinket", "mod" };
        RectTransform gearSetRow;

        /// The selection's colour: a bright pine leaning to the sky, not white, green, purple, orange, gold or red (the qualities).
        static readonly Color GearChosen = new Color32(136, 214, 208, 255);

        string GearTabSlot => gearTab > 0 && gearTab <= GearTabSlots.Length ? GearTabSlots[gearTab - 1] : null;

        /// Q / E or the shoulders: the next page of the backpack. True when it moved.
        bool StepGearTab(Keyboard kb, Gamepad pad)
        {
            if (gearCompass) return false;
            int step = KeyPressed(kb?.qKey, KeyCode.Q) || pad?.leftShoulder.wasPressedThisFrame == true ? -1
                : KeyPressed(kb?.eKey, KeyCode.E) || pad?.rightShoulder.wasPressedThisFrame == true ? 1 : 0;
            if (step == 0) return false;
            ShowGearTab((gearTab + step + GearTabSlots.Length + 1) % (GearTabSlots.Length + 1));
            return true;
        }

        void ShowGearTab(int tab)
        {
            if (tab == gearTab) return;
            gearTab = tab;
            GameAudio.Play(GameAudio.Cue.UiFocus);
            Draw();
        }

        /// The tab row over the backpack: 总览, then one per slot by its icon. Returns where the cells start.
        float GearTabRow(GearBag bag, float x, float y)
        {
            const float w = 48, h = 34;
            for (int k = 0; k <= GearTabSlots.Length; k++)
            {
                int tab = k;
                var button = TabButton("", x + k * (w + 4), y, w, () => ShowGearTab(tab), gearTab == k, h, 17);
                button.name = "页签" + k;   // a fixed name keeps the focus on it after the redraw
                if (k == 0)
                {   // 总览: a grid of nine, an icon like the other tabs (主创 12-21)
                    var grid = Box(button.transform, "总览", (w - 22) / 2, (h - 22) / 2, 22, 22).gameObject.AddComponent<RawImage>();
                    grid.texture = PixelIcon(GridIcon); grid.color = gearTab == 0 ? BoardWhite : Muted; grid.raycastTarget = false;
                    continue;
                }
                if (!SlotSign(button.transform, GearTabSlots[k - 1], (w - 22) / 2, (h - 22) / 2, 22, gearTab == k ? BoardWhite : Muted))
                    button.GetComponentInChildren<Text>().text = GearSlotName(GearTabSlots[k - 1]);
            }
            var count = Label(panel, $"{bag.pack.Count}/{GearBag.PackCap}", 15, Muted, x + 8 * (w + 4), y, 56, h);
            count.alignment = TextAnchor.MiddleRight;
            return y + h + 8;
        }

        /// A slot's icon (the tabs, the worn side and the faint one in an empty cell: one set, one way of drawing). False: none.
        bool SlotSign(Transform parent, string slot, float x, float y, float size, Color color)
        {
            var tex = MazeMapView.IconTexture(slot);
            if (!tex) return false;
            var icon = Box(parent, "部位", x, y, size, size).gameObject.AddComponent<RawImage>();
            icon.texture = tex; icon.raycastTarget = false; icon.color = color;
            return true;
        }

        static int SlotOrder(string slot) { int k = System.Array.IndexOf(GearTabSlots, slot); return k < 0 ? 99 : k; }

        static string GearSlotName(string slot)
        {
            foreach (var s in DesignData.Current.gear.slots) if (s.id == slot) return s.name;
            return slot;
        }

        /// The backpack pieces this tab shows, by their index in the pack.
        List<int> GearTabPieces(GearBag bag)
        {
            var shown = new List<int>();
            string slot = GearTabSlot;
            for (int k = 0; k < bag.pack.Count && k < PackShown; k++)
            {
                var it = DesignData.Current.Item(bag.pack[k].id);
                if (it != null && (slot == null || it.slot == slot)) shown.Add(k);
            }
            return shown;
        }

        /// The quality over the whole floor of the cell, darkened so the icon stays in front (not a ring in the groove).
        void QualityFloor(RectTransform cell, string q)
        {
            float side = cell.sizeDelta.y, inset = side * .15f;
            var floor = Box(cell, "品质底", inset, inset, side - 2 * inset, side - 2 * inset).gameObject.AddComponent<Image>();
            Color.RGBToHSV(QualityColor(q), out float h, out float s, out float v);
            var c = Color.HSVToRGB(h, s * .62f, v * .36f);
            c.a = .94f;
            floor.color = c; floor.raycastTarget = false;
        }

        /// The set block beside the piece's details: the rule's name and how many of its outfit's five pieces are worn, every
        /// piece (worn: bright; in the backpack: faint; not had: a shadow), and its three tiers at 1 / 3 / 5 pieces, each lit
        /// once that many are on (主创 12-22).
        void DrawGearSet(GearOwned o, GearBag bag)
        {
            if (!gearSetRow) return;
            for (int k = gearSetRow.childCount - 1; k >= 0; k--) Destroy(gearSetRow.GetChild(k).gameObject);
            if (o == null || o.item.type != "set" || bag == null) return;
            var g = DesignData.Current.gear;
            SetRule rule = null;
            foreach (var r in g.rules) if (r.chapter == o.item.chapter) rule = r;
            if (rule == null) return;
            var worn = bag.Loadout().Worn();
            var pack = bag.Pack();
            int on = 0, all = 0;
            foreach (var w in worn) if (w.item.type == "set" && w.item.chapter == rule.chapter) on++;
            foreach (var it in g.items) if (it.type == "set" && it.chapter == rule.chapter && !it.Withheld) all++;
            // worn / the outfit's five pieces; then its three tiers, one line each, lit once worn (主创 12-22: 「惯性 3/5」)
            var name = Label(gearSetRow, $"{rule.name}  {on}/{GearCard.SetFull}", 17, on >= GearMath.Tiers(g)[0] ? Gold : Cream, 34, 0, 90, 30, true);
            Picture(gearSetRow, GearCard.SetMark(rule.chapter), 0, 1, 28, 28, Color.white);
            name.alignment = TextAnchor.MiddleLeft;
            float x = 124;
            var outfit = new List<GearItem>();
            foreach (var it in g.items) if (it.type == "set" && it.chapter == rule.chapter && !it.Withheld) outfit.Add(it);
            outfit.Sort((p, q) => SlotOrder(p.slot).CompareTo(SlotOrder(q.slot)));   // 帽衣带裤鞋, top to bottom as worn
            foreach (var it in outfit)
            {
                bool isOn = worn.Exists(w => w.item.id == it.id), carried = pack.Exists(w => w.item.id == it.id);
                var sprite = string.IsNullOrEmpty(it.icon) ? null : GameSprites.Get(it.icon);
                var cell = Box(gearSetRow, it.name, x, 0, 30, 30);
                if (sprite)
                {
                    var icon = Box(cell, "图标", 1, 1, 28, 28).gameObject.AddComponent<Image>();
                    icon.sprite = sprite; icon.preserveAspect = true; icon.raycastTarget = false;
                    icon.color = isOn ? Color.white : carried ? new Color(1, 1, 1, .5f) : new Color(.16f, .14f, .12f, .9f);
                }
                else SlotSign(cell, it.slot, 4, 4, 22, isOn ? Cream : new Color(Muted.r, Muted.g, Muted.b, carried ? .6f : .25f));
                x += 34;
            }
            if (GearCard.ArmourMark(o.item.armour) is { } kind) Picture(gearSetRow, kind, x + 10, 2, 26, 26, Color.white);   // 布甲 / 轻甲 / 重甲
            var tiers = GearMath.Tiers(g);
            string[] lines = { rule.t1?.text, rule.text, rule.t5?.text };
            for (int t = 0; t < 3; t++)
            {
                if (string.IsNullOrEmpty(lines[t])) continue;
                bool lit = on >= tiers[t];
                var row = Label(gearSetRow, $"{tiers[t]}  {lines[t]}", 14, lit ? Gold : new Color(Muted.r, Muted.g, Muted.b, .55f), 0, 32 + t * 22, gearSetRow.sizeDelta.x, 22);
                row.horizontalOverflow = HorizontalWrapMode.Overflow;
                row.alignment = TextAnchor.MiddleLeft;
            }
        }
    }

    public sealed partial class LanMenu
    {
        // 丢弃 (主创 12-21: 装备可以丢，首次拾取归自己，丢了就共享、别人也能捡): hold X (the pad's X, west) on a backpack piece;
        // the cell fills from the bottom while it is held and the piece goes when it is full. Let go early: nothing happens.
        const float DropHold = .8f;
        float dropHeld;
        Image dropFill;
        RectTransform gearDropHint;

        /// Every frame on the gear page. True while the key is held (the focus stays where it is).
        bool HoldGearDrop(Keyboard kb, Gamepad pad)
        {
            bool held = kb?.xKey.isPressed == true || pad?.buttonWest.isPressed == true;
#if ENABLE_LEGACY_INPUT_MANAGER
            held |= !Typing && Input.GetKey(KeyCode.X);
#endif
            var bag = LocalGear;
            var cell = CurrentControl();
            int index = gearFocus - 1000;
            bool can = held && !gearCompass && bag != null && cell && gearFocus >= 1000 && index < bag.pack.Count && !gearSelling;
            if (can && !CanDiscardHere)
            {   // camp and lobby: nothing to drop it on; the key is greyed and only says no
                if (kb?.xKey.wasPressedThisFrame == true || pad?.buttonWest.wasPressedThisFrame == true) GameAudio.Play(GameAudio.Cue.Denied);
                can = false;
            }
            if (!can)
            {
                dropHeld = 0f;
                if (dropFill) dropFill.gameObject.SetActive(false);
                return false;
            }
            if (!dropFill || dropFill.transform.parent != cell.transform)
            {
                if (dropFill) Destroy(dropFill.gameObject);
                float side = ((RectTransform)cell.transform).sizeDelta.y, inset = side * .15f;
                var t = Box(cell.transform, "丢弃", inset, inset, side - 2 * inset, side - 2 * inset);
                dropFill = t.gameObject.AddComponent<Image>();
                dropFill.raycastTarget = false;
                dropFill.color = new Color(Ochre.r, Ochre.g, Ochre.b, .55f);   // the piece shows through
                dropFill.type = Image.Type.Filled; dropFill.fillMethod = Image.FillMethod.Vertical; dropFill.fillOrigin = 0;
                dropHeld = 0f;
            }
            if (dropHeld == 0f) GameAudio.Play(GameAudio.Cue.UiFocus);
            dropFill.gameObject.SetActive(true);
            dropHeld += Time.unscaledDeltaTime;
            dropFill.fillAmount = Mathf.Clamp01(dropHeld / DropHold);
            if (dropHeld < DropHold) return true;
            dropHeld = 0f;
            Destroy(dropFill.gameObject); dropFill = null;
            bool ok = DropGear(index);
            GearSound(ok, GameAudio.Cue.UiBack);
            gearFocus = -1; gearSelected = -1;
            Draw();
            return true;
        }

        /// The way out of the backpack. Today it is the old 丢弃 (gone for good); the drop on the floor that others can pick
        /// up (and its co-op sharing) is the gameplay side's to give: put its call here.
        bool DropGear(int packIndex) => GearDo(LanProgress.GearAction.Discard, packIndex);

        /// A piece can be dropped here: in a room of the maze, not in the camp, the lobby or a final (no room keeps it there) (玩法数值 12-21: it lands a step in front
        /// of the hero, anyone can pick it up).
        internal static bool CanDiscardHere => !Camp.Here && FindAnyObjectByType<LevelDirector>() is { } level && level.CampaignMode &&
            CampaignState.Current.UsesMaze && level.Node.cell != null;

        /// The key and the sign under the details, while the focus is on a backpack piece.
        void GearDropHint()
        {
            gearDropHint = null;
            if (PadInHand.Touch) return;   // its button: GearTouchRow
            gearDropHint = Box(panel, "丢弃键", 34, GearHeight - 40, 120, 34);
            int before = panel.childCount;
            KeyRow(34, GearHeight - 40, 40, 34, -1, "X");
            for (int k = panel.childCount - 1; k >= before; k--) panel.GetChild(k).SetParent(gearDropHint, true);
            var icon = Box(gearDropHint, "丢", 42, 6, 22, 22).gameObject.AddComponent<RawImage>();
            icon.texture = PixelIcon(DropIcon); icon.color = Muted; icon.raycastTarget = false;
            if (!CanDiscardHere)   // greyed: the cap and the bin faint
                foreach (var g in gearDropHint.GetComponentsInChildren<Graphic>()) g.color = new Color(g.color.r, g.color.g, g.color.b, g.color.a * .35f);
            gearDropHint.gameObject.SetActive(gearFocus >= 1000);
        }

        static readonly string[] DropIcon = { "...###...", ".#######.", ".........", ".#######.", ".#.#.#.#.", ".#.#.#.#.", ".#.#.#.#.", ".#.#.#.#.", "..#####.." };   // a bin
        static readonly string[] GridIcon = { ".........", ".##.##.##", ".##.##.##", ".........", ".##.##.##", ".##.##.##", ".........", ".##.##.##", ".##.##.##" };   // nine squares
        static readonly System.Collections.Generic.Dictionary<string[], Texture2D> pixelIcons = new();

        static Texture2D PixelIcon(string[] rows)
        {
            if (pixelIcons.TryGetValue(rows, out var known) && known) return known;
            var dropTexture = new Texture2D(9, 9, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            pixelIcons[rows] = dropTexture;
            var px = new Color32[81];
            for (int r = 0; r < 9; r++)
                for (int c = 0; c < 9; c++)
                    px[(8 - r) * 9 + c] = new Color32(255, 255, 255, (byte)(rows[r][c] == '#' ? 255 : 0));
            dropTexture.SetPixels32(px);
            dropTexture.Apply(false, true);
            return dropTexture;
        }
    }

    /// The selection on a gear cell: four corners just outside it. `breathe`: the focus (the light comes and goes); steady:
    /// the backpack piece waiting for the worn piece it replaces.
    internal sealed class GearCorners : MonoBehaviour
    {
        readonly List<Image> parts = new List<Image>();
        bool breathe;
        Color color;

        /// The focus's corners are 焦点角, the waiting piece's 待换角: moving the focus away leaves the waiting ones lit.
        internal static GearCorners On(RectTransform cell, Color color, bool breathe)
        {
            string name = breathe ? Focus : Waiting;
            var host = cell.Find(name);
            GearCorners corners;
            if (host) corners = host.GetComponent<GearCorners>();
            else
            {
                var go = new GameObject(name, typeof(RectTransform));
                var t = (RectTransform)go.transform;
                t.SetParent(cell, false);
                t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one;
                t.offsetMin = t.offsetMax = Vector2.zero;
                go.AddComponent<CanvasGroup>().ignoreParentGroups = true;   // as bright on a dimmed cell of the outfit that is off
                corners = go.AddComponent<GearCorners>();
                corners.Build(cell.rect.height > 0 ? cell.rect.height : cell.sizeDelta.y, breathe);
            }
            corners.transform.SetAsLastSibling();
            corners.gameObject.SetActive(true);
            corners.breathe = breathe; corners.color = color;
            corners.Paint(1f);
            return corners;
        }

        internal const string Focus = "焦点角", Waiting = "待换角";

        internal static bool Lit(Transform cell) => cell && cell.Find(Focus) is { } f && f.gameObject.activeSelf;

        /// Takes the focus's corners off a cell (the waiting ones stay).
        internal static void Off(Transform cell)
        {
            var host = cell ? cell.Find(Focus) : null;
            if (host) host.gameObject.SetActive(false);
        }

        /// The focus: long thick arms; the waiting piece (and the worn ones it may replace): short thin ones.
        void Build(float side, bool focus)
        {
            float arm = Mathf.Round(side * (focus ? .28f : .16f)), thick = focus ? 4f : 2f, out_ = focus ? 5f : 3f;
            // each corner: one bar across, one bar down, meeting at the cell's corner pushed out by out_
            for (int c = 0; c < 4; c++)
            {
                bool right = c % 2 == 1, bottom = c >= 2;
                var anchor = new Vector2(right ? 1 : 0, bottom ? 0 : 1);
                var dir = new Vector2(right ? -1 : 1, bottom ? 1 : -1);
                var corner = anchor * 1f;
                Bar(corner, new Vector2(arm + out_, thick), dir, out_);
                Bar(corner, new Vector2(thick, arm + out_), dir, out_);
            }
        }

        void Bar(Vector2 anchor, Vector2 size, Vector2 dir, float out_)
        {
            var go = new GameObject("角", typeof(RectTransform));
            var t = (RectTransform)go.transform;
            t.SetParent(transform, false);
            t.anchorMin = t.anchorMax = anchor;
            t.pivot = new Vector2(dir.x > 0 ? 0 : 1, dir.y > 0 ? 0 : 1);
            t.anchoredPosition = new Vector2(-dir.x * out_, -dir.y * out_);
            t.sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.raycastTarget = false;
            parts.Add(image);
        }

        void Paint(float a)
        {
            foreach (var p in parts) p.color = new Color(color.r, color.g, color.b, a);
        }

        void Update()
        {
            if (breathe) Paint(.55f + .45f * (.5f + .5f * Mathf.Sin(Time.unscaledTime * 4.2f)));
        }
    }
}
