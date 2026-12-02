using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    internal sealed class CampaignRoute
    {
        internal readonly string Title;
        internal readonly int Playthrough, Current, Next;
        internal readonly IReadOnlyList<NodeKind> Rooms;
        readonly IReadOnlyList<string> names;

        internal CampaignRoute(string title, int playthrough, List<NodeKind> rooms, List<string> names, int current, int next)
        {
            Title = title;
            Playthrough = playthrough;
            Rooms = rooms;
            this.names = names;
            Current = current;
            Next = next;
        }

        internal string Status(int index)
        {
            if (index == Current) return "当前位置";
            if (index == Next) return "下一站";
            return index < Next ? "已通过" : "未到达";
        }

        /// The stop's name (CampaignState.Route names each one: the camp or the room before, the chapter's rooms,
        /// then where the stretch leads: the next chapter, the final or the camp).
        internal string RoomName(int index)
        {
            string name = index < names.Count ? names[index] : "";
            return Rooms[index] == NodeKind.Boss && name == "首领" ? "关底首领" : name;
        }
    }

    // The pause menu's route page. It uses the campaign snapshot for the room that was actually loaded, including the
    // host's snapshot on LAN guests. Rebuilt with the room, never every frame.
    internal static class CampaignRouteView
    {
        static readonly Color Current = new Color32(246, 204, 88, 255);
        static readonly Color Passed = new Color32(99, 185, 142, 255);
        static readonly Color Ahead = new Color32(164, 155, 132, 255);
        static readonly Color Paper = new Color32(236, 225, 199, 255);

        internal static RectTransform Draw(RectTransform parent, CampaignRoute route)
        {
            const float width = 916, height = 310;
            var panel = Rect(parent, "战役路线", 0, 0, width, height);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.anchoredPosition = Vector2.zero;
            var background = UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel);
            background.color = UiSkin.PanelFill;
            background.raycastTarget = false;
            Caption(panel, route.Title, 32, 34, 25, 680, 48, Paper, TextAnchor.MiddleLeft);
            Caption(panel, $"第 {route.Playthrough} 周目", 18, 37, 75, 678, 32, Ahead, TextAnchor.MiddleLeft);

            const float left = 40, y = 155;
            float cell = (width - left * 2) / route.Rooms.Count;
            for (int i = 0; i < route.Rooms.Count; i++)
            {
                float x = left + (i + .5f) * cell;
                if (i + 1 < route.Rooms.Count)
                    Fill(panel, "连线", x, y - 1, cell, 2, new Color32(102, 100, 84, 255));
            }
            for (int i = 0; i < route.Rooms.Count; i++)
            {
                float x = left + (i + .5f) * cell;
                Color tone = i == route.Current ? Current : i < route.Next ? Passed : Ahead;
                const float side = 18;
                var node = Fill(panel, route.RoomName(i), x, y, side, side, tone);
                node.pivot = new Vector2(.5f, .5f);
                node.localRotation = Quaternion.Euler(0, 0, 45);
                if (i >= route.Next && i != route.Current)
                    Fill(node, "内圈", 2, 2, side - 4, side - 4, UiSkin.PanelFill);

                Caption(panel, route.RoomName(i), 23, x - cell / 2, y + 21, cell, 39, tone, TextAnchor.MiddleCenter);
                Caption(panel, route.Status(i), 16, x - cell / 2, y + 66, cell, 29, tone, TextAnchor.MiddleCenter);
            }
            return panel;
        }

        static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -y);
            return rt;
        }

        static RectTransform Fill(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var rt = Rect(parent, name, x, y, w, h);
            var graphic = rt.gameObject.AddComponent<Image>();
            graphic.raycastTarget = false;
            graphic.color = color;
            return rt;
        }

        static void Caption(Transform parent, string value, int size, float x, float y, float w, float h,
            Color color, TextAnchor alignment)
        {
            var label = Rect(parent, value, x, y, w, h).gameObject.AddComponent<Text>();
            label.font = UiSkin.Font;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.text = value;
        }
    }
}
