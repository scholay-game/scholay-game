using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The animation the 技能板 (LanMenu.DrawStudy) loops for a move: Resources/SkillPreviewClips.json lists, per guide
    /// ID, the action clips the design desk's art scan links to that skill, best first; the first one the game can load
    /// (GameAssets.Clip) plays. A move with none loads shows its icon instead.
    internal static class SkillPreview
    {
        [Serializable] sealed class Entry { public string id; public string[] clips; }
        [Serializable] sealed class File { public Entry[] items; }

        static Dictionary<string, string[]> table;
        static readonly Dictionary<string, LayeredClip> found = new();

        internal static LayeredClip Clip(GameAssets assets, string guideId)
        {
            if (!assets || string.IsNullOrEmpty(guideId)) return null;
            if (found.TryGetValue(guideId, out var clip) && clip) return clip;
            if (table == null)
            {
                table = new Dictionary<string, string[]>();
                var text = Resources.Load<TextAsset>("SkillPreviewClips");
                var file = text ? JsonUtility.FromJson<File>(text.text) : null;
                if (file?.items != null)
                    foreach (var e in file.items) if (e != null && !string.IsNullOrEmpty(e.id) && e.clips != null) table[e.id] = e.clips;
            }
            clip = table.TryGetValue(guideId, out var ids) ? assets.Clip(ids) : null;
            if (clip) found[guideId] = clip;
            return clip;
        }
    }
}
