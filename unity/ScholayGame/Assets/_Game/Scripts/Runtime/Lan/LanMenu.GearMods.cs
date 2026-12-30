using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    // 改装区（主创 12-23「按方案做」）：三行两列，一行一类。弹药绿（智力）、弹头金（技艺）、机件红（体能），行首嵌一条同色的石条。
    // 没开的格子只画暗。开格的那一刻响一声，局内左上角同色的符石出一圈光；之后第一次打开装备页，新开的格子亮一下。
    public sealed partial class LanMenu
    {
        /// The type's colour as a mineral set in stone: its attribute's stone, duller than the light on the HUD.
        static Color ModStone(GearModType t, float light = 1f)
        {
            Color.RGBToHSV(AttrColor(GearAttrs.Index(t.attr)), out float h, out float s, out float v);
            return Color.HSVToRGB(h, s * .9f, v * .56f * light);
        }

        static GearModType ModType(string id)
        {
            foreach (var t in DesignData.Current.gear.modTypes) if (t.id == id) return t;
            return null;
        }

        readonly Dictionary<string, Image> modRails = new();

        /// The mod area: a coloured stone strip before each row, then the type's two cells.
        void DrawMods(GearBag bag, float x, float y)
        {
            modRails.Clear();
            var types = DesignData.Current.gear.modTypes;
            for (int t = 0; t < types.Length; t++)
            {
                var type = types[t];
                float ry = y + t * GearStep;
                var rail = Box(panel, "改装行" + type.id, x - 10, ry + 8, 5, GearCell - 16).gameObject.AddComponent<Image>();
                rail.raycastTarget = false;
                modRails[type.id] = rail;
                for (int n = 0; n < 2; n++)
                {
                    WornCell(bag, "mod", n, x + n * GearStep, ry, bag.ModCap(type.id), type.id);
                    if (n == 1 && modOpened.Remove(type.id)) ModFlash.On((RectTransform)panel.GetChild(panel.childCount - 1), AttrColor(GearAttrs.Index(type.attr)));
                }
            }
            LightModRow(null);
        }

        /// The row the piece looked at goes to: its strip bright, the others quiet.
        void LightModRow(string mod)
        {
            foreach (var kv in modRails)
                if (kv.Value && ModType(kv.Key) is { } t) kv.Value.color = kv.Key == mod ? AttrColor(GearAttrs.Index(t.attr)) : ModStone(t);
        }

        /// The type's stone (its attribute's) in the middle of a cell: faint in an empty one, bright for a piece whose icon is
        /// still to be drawn.
        void TypeStone(RectTransform cell, GearModType t, float size, float light) =>
            Picture(cell, GameSprites.Get(PromptArt.AttrIcons[GearAttrs.Index(t.attr)]), (GearCell - size) / 2, (GearCell - size) / 2, size, size, new Color(1, 1, 1, light));

        /// A mod's type on its cell: the attribute's stone in the lower right corner (the backpack mixes the three).
        void ModMark(RectTransform cell, GearItem it)
        {
            if (it.slot != "mod" || ModType(it.mod) is not { } t) return;
            Picture(cell, GameSprites.Get(PromptArt.AttrIcons[GearAttrs.Index(t.attr)]), GearCell - 27, GearCell - 27, 17, 17, Color.white);
        }

        // ---- a slot opens (第 3 / 4 / 5 章打完)
        readonly HashSet<string> modOpened = new();   // opened since the page was last looked at
        readonly List<GearModType> modRing = new();   // the types whose sound and ring are still to come
        int[] modCaps;                                // null: not in a run, or the first look at this one

        /// Every frame: the sound and the HUD stone's ring when a type gets a slot.
        void WatchModSlots()
        {
            var bag = LocalGear;
            var types = bag != null ? DesignData.Current?.gear?.modTypes : null;
            if (types == null) { modCaps = null; modOpened.Clear(); modRing.Clear(); return; }
            var now = new int[types.Length];
            int more = 0;
            for (int k = 0; k < now.Length; k++) { now[k] = bag.ModCap(types[k].id); if (modCaps != null && now[k] > modCaps[k]) more++; }
            // one at a time is a chapter finished; several at once is another run read from its save
            if (more == 1)
                for (int k = 0; k < now.Length; k++) if (now[k] > modCaps[k])
                {
                    modOpened.Add(types[k].id);
                    modRing.Add(types[k]);
                    if (page == Page.Gear) Draw();
                }
            if (modCaps != null) for (int k = 0; k < now.Length; k++) if (now[k] < modCaps[k]) modOpened.Remove(types[k].id);
            modCaps = now;
            // a chapter ends behind the loading card and the story pages: said once the hero stands in the open
            if (modRing.Count == 0 || page != Page.Playing || LoadingScreen.Showing || Time.timeScale <= 0 || LanWorld.StoryVisible) return;
            var story = GearLevel;
            if (story && story.Story && story.Story.Showing) return;
            foreach (var t in modRing)
            {
                RuneGlow.Ring("hud", GearAttrs.Index(t.attr));
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                Debug.Log("[ModSlot] opened " + t.id);   // lan_playtest.py campaign: every machine hears 弹头, 机件, 弹药 once each
#endif
            }
            modRing.Clear();
            GameAudio.Play(GameAudio.Cue.ChargeImpact);
        }
    }

    /// A newly opened cell: its floor fills with the type's colour and settles back into the stone.
    sealed class ModFlash : MonoBehaviour
    {
        const float Time0 = 1.1f;
        Image light;
        Color hue;
        float since;

        internal static void On(RectTransform cell, Color hue)
        {
            var go = new GameObject("开格光", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(cell, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.one * -14; rt.offsetMax = Vector2.one * 14;
            var f = go.AddComponent<ModFlash>();
            f.hue = hue;
            f.light = go.AddComponent<Image>();
            f.light.sprite = RuneGlow.Soft; f.light.raycastTarget = false; f.light.color = Color.clear;
        }

        void Update()
        {
            since += Time.unscaledDeltaTime;
            float p = since / Time0;
            if (p >= 1) { Destroy(gameObject); return; }
            float a = p < .15f ? p / .15f : 1 - (p - .15f) / .85f;
            light.color = new Color(hue.r, hue.g, hue.b, a * a * .95f);
        }
    }
}
