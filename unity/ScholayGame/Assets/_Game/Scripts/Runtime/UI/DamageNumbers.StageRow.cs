using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // The melee stages over a hero's head (主创 12-19): a counted melee move (推山, 托马斯, 少阳拳...) draws one small
    // picture per stage instead of the hero's ranged meter (DamageNumbers.MeterShape.cs): 巴克 a fist, 牛犀犀 a horn
    // and 雅美 a dagger (both on the slant), 热烈 a palm. One unit is the grain: a move of n stages is n units side by side round the middle,
    // whatever n is, never squeezed. A stage thrown goes out, from the left. image2 art, one sprite a unit:
    // melee-<art>-out (grey, never tinted), -lit (tinted by the lamp colour) and -finish (a finisher: a white rim and
    // three short rays), all three on one canvas so a swap does not move. 雅美 has no counted melee move yet.
    public partial class DamageNumbers
    {
        // art, and the distance from one unit to the next in art pixels; `finishPitch` when finishers stand side by
        // side (少阴拳), so that their rims stay clear of each other; `nudge` moves the row right where the finisher's
        // rays make the canvas lean, so that the pictures themselves stand round the middle
        static readonly Dictionary<string, (string art, float pitch, float finishPitch, float nudge)> StageArt = new()
        {
            ["gorilla"] = ("buck", 13f, 15f, 0f),
            ["rhino"] = ("rhino", 14f, 16f, 2f),
            ["giraffe"] = ("yami", 11f, 14f, 2f),
            ["zebra"] = ("relie", 13f, 15f, 0f),
        };
        const float StageBlink = .45f;   // a lit unit in the dark half of a time limit's blink

        sealed class StageView
        {
            public RectTransform root;
            public readonly List<Image> units = new();
            public int shown;
            public string art;
            public float height;
        }

        static float StagePitch(in (string art, float pitch, float finishPitch, float nudge) art, in MeterReading r) =>
            (r.gold & (r.gold >> 1)) != 0 ? art.finishPitch : art.pitch;

        // Draws the seat's stages for a melee reading; false when this reading has none.
        static bool DrawStages(Meter m, int seat, bool acting, in MeterReading reading, bool dim)
        {
            if (!acting || !reading.melee || reading.lamps <= 0 || meterHeroes[seat + 1] is not { } hero ||
                !StageArt.TryGetValue(hero, out var art) || Art($"melee-{art.art}-out", Vector4.zero) is not { } unlit)
            {
                if (m.stages != null) m.stages.root.gameObject.SetActive(false);
                return false;
            }
            var v = m.stages ??= new StageView { root = Rect("Stages", m.root, 1f, 1f) };
            v.root.gameObject.SetActive(true);
            v.art = art.art;
            v.shown = reading.lamps;
            var size = unlit.rect.size * ShapeScale;
            v.height = size.y;
            v.root.sizeDelta = size;
            v.root.anchoredPosition = new Vector2(art.nudge * ShapeScale, size.y / 2f - LampHeight / 2f);   // on the lamp row's old bottom edge
            float pitch = StagePitch(art, reading) * ShapeScale;
            while (v.units.Count < reading.lamps)
            {
                var unit = Rect($"Stage{v.units.Count + 1}", v.root, 1f, 1f).gameObject.AddComponent<Image>();
                unit.raycastTarget = false;
                v.units.Add(unit);
            }
            for (int i = 0; i < v.units.Count; i++)
            {
                var unit = v.units[i];
                unit.gameObject.SetActive(i < reading.lamps);
                if (i >= reading.lamps) continue;
                var lamp = reading.LampAt(i, out _);
                unit.sprite = lamp == MeterLamp.Off ? unlit
                    : Art($"melee-{art.art}-{((reading.gold & (1 << i)) != 0 ? "finish" : "lit")}", Vector4.zero);
                var colour = lamp == MeterLamp.Off ? Color.white : LampGlow[(int)lamp] * (dim ? StageBlink : 1f);
                colour.a = 1f;
                unit.color = colour;
                unit.rectTransform.sizeDelta = size;
                unit.rectTransform.anchoredPosition = new Vector2((i - (reading.lamps - 1) / 2f) * pitch, 0f);
            }
            return true;
        }

        static bool StagesUp(Meter m) => m.stages != null && m.stages.root.gameObject.activeSelf;

        /// For tests: the melee stages over the seat's head, as drawn (null when they do not show): each unit's
        /// sprite and its middle's x.
        internal static (string sprite, float x)[] StagesShown(int seat)
        {
            if (!inst || seat < -1 || seat > 3 || inst.meters[seat + 1] is not { } m || !m.root.gameObject.activeSelf || !StagesUp(m))
                return null;
            var shown = new (string, float)[m.stages.shown];
            for (int i = 0; i < shown.Length; i++)
                shown[i] = (m.stages.units[i].sprite ? m.stages.units[i].sprite.name : "none", m.stages.units[i].rectTransform.anchoredPosition.x);
            return shown;
        }
    }
}
