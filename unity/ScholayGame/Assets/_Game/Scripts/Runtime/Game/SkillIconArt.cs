using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal static class SkillIconArt
    {
        internal static readonly Color[] Colors = {
            new Color32(7, 137, 48, 255), new Color32(252, 209, 22, 255), new Color32(206, 17, 38, 255)
        };
        static readonly string[] Branches = { "fumbo", "ustadi", "tajriba" };
        static readonly Dictionary<string, Sprite> Icons = new();

        internal static Sprite Branch(int index) => Get(Branches[index]);

        internal static Sprite Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (!Icons.TryGetValue(id, out var icon))
                Icons[id] = icon = Resources.Load<Sprite>("SkillIcons/" + id);
            return icon;
        }
    }
}
