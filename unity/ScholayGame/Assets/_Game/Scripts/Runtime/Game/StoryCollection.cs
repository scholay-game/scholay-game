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
        sealed class Data { public List<string> achievements = new List<string>(), scenes = new List<string>(); }

        static Data data;
        public static string SavePath => Path.Combine(LanProgress.DataPath, "collection.json");

        static Data Current
        {
            get
            {
                if (data != null) return data;
                try { if (File.Exists(SavePath)) data = JsonUtility.FromJson<Data>(File.ReadAllText(SavePath)); }
                catch (Exception e) { Debug.LogWarning($"[Collection] unreadable, starting empty: {e.Message}"); }
                data ??= new Data();
                data.scenes ??= new List<string>();
                return data;
            }
        }

        public static bool Has(string achievement) => Current.achievements.Contains(achievement);

        // Old saves could advance to the hidden fight without ever displaying the mandrill's card.
        // This collection belongs to one player. A host's campaign is not proof that a guest earned it.
        internal static void RestoreSoloFinaleReward()
        {
            if (LanSession.Active || LanMenu.CampPractice != null) return;
            var s = CampaignState.Current;
            bool pastMandrill = s.playthrough > Campaign.Playthroughs || (s.playthrough == 3 && s.chapter == 8);
            if (pastMandrill && (s.Seen("3-F/finish") || s.Seen("3-F-2") || s.hiddenCleared)) Unlock("axiao");
        }

        /// Playtests: start from an empty collection (the caller keeps and restores the player's file).
        internal static void Clear()
        {
            data = new Data();
            try { if (File.Exists(SavePath)) File.Delete(SavePath); } catch (Exception e) { Debug.LogWarning(e.Message); }
        }

        /// Read the file again next time (after a playtest put the player's file back).
        internal static void Forget() => data = null;

        /// `scene` was acted on this player's screen, host and guests alike.
        internal static bool SeenScene(string scene) => Current.scenes.Contains(scene) || CampaignState.Current.Seen(scene);

        internal static void SeeScene(string scene)
        {
            if (string.IsNullOrEmpty(scene) || Current.scenes.Contains(scene)) return;
            Current.scenes.Add(scene);
            try { LanProgress.SaveAtomic(SavePath, Current); }
            catch (Exception e) { Debug.LogWarning($"[Collection] save failed: {e.Message}"); }
        }

        public static void Unlock(string achievement)
        {
            if (string.IsNullOrEmpty(achievement) || Has(achievement)) return;
            var updated = new Data { achievements = new List<string>(Current.achievements) { achievement }, scenes = Current.scenes };
            try { LanProgress.SaveAtomic(SavePath, updated); data = updated; }
            catch (Exception e) { Debug.LogWarning($"[Collection] save failed: {e.Message}"); }
        }
    }
}
