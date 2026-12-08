using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    /// Co-op guests draw summons, pets, captured enemies, forms and doors from the names the host sends them
    /// (LanVisualCheck). This looks every such name up against the clips the level is built with, without a scene.
    /// It runs with the batch LAN regression (LanProgressRegression.Run, the `lan` playtest of the PR checks); in an
    /// open editor: tools/unity exec ScholayGame.EditorTools.LanVisualRegression.Run
    public static class LanVisualRegression
    {
        public static void Run() => Debug.Log("[LAN pictures] PASS " + Check());

        /// Throws at the first name that does not find its picture; else says what was checked.
        public static string Check()
        {
            var holder = new GameObject("LAN picture check");
            try
            {
                var assets = holder.AddComponent<GameAssets>();
                var clips = new List<LayeredClip>();
                // the same clips LevelBuilder gives the level's GameAssets
                foreach (string guid in AssetDatabase.FindAssets("t:LayeredClip", new[] { ProjectBootstrap.Root + "/Data/Actions" }))
                    if (AssetDatabase.LoadAssetAtPath<LayeredClip>(AssetDatabase.GUIDToAssetPath(guid)) is { } clip) clips.Add(clip);
                assets.clips = clips.ToArray();
                string broken = LanVisualCheck.Broken(assets, out int count, out int pictures);
                if (broken != null) throw new Exception("a co-op guest would not find this picture by the name the host sends: " + broken);
                if (count < 400) throw new Exception($"only {count} clips found under Data/Actions");
                return $"co-op guests find all {pictures} pictures sent by name ({count} clips, the forms, the doors)";
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }
    }
}
