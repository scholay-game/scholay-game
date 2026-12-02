using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    /// What this player has collected across every save: achievement cards (StoryScript.achievements). Kept in its own
    /// file so a new campaign does not take them away. Unlocked when the card is shown, on the host and on guests alike.
    public static class StoryCollection
    {
        [Serializable]
        sealed class Data { public List<string> achievements = new List<string>(); }

        static Data data;
        public static string SavePath => Path.Combine(LanProgress.DataPath, "collection.json");

        static Data Current
        {
            get
            {
                if (data != null) return data;
                try { if (File.Exists(SavePath)) data = JsonUtility.FromJson<Data>(File.ReadAllText(SavePath)); }
                catch (Exception e) { Debug.LogWarning($"[Collection] unreadable, starting empty: {e.Message}"); }
                return data ??= new Data();
            }
        }

        public static bool Has(string achievement) => Current.achievements.Contains(achievement);

        /// Playtests: start from an empty collection (the caller keeps and restores the player's file).
        internal static void Clear()
        {
            data = new Data();
            try { if (File.Exists(SavePath)) File.Delete(SavePath); } catch (Exception e) { Debug.LogWarning(e.Message); }
        }

        /// Read the file again next time (after a playtest put the player's file back).
        internal static void Forget() => data = null;

        public static void Unlock(string achievement)
        {
            if (string.IsNullOrEmpty(achievement) || Has(achievement)) return;
            Current.achievements.Add(achievement);
            try { Directory.CreateDirectory(LanProgress.DataPath); File.WriteAllText(SavePath, JsonUtility.ToJson(Current, true)); }
            catch (Exception e) { Debug.LogWarning($"[Collection] save failed: {e.Message}"); }
        }
    }
}
