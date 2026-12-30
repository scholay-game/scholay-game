using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    /// What camp keeps across runs, on this machine (camp.json beside campaign.json): 肖莱币 and what the old meerkat chief
    /// upgraded (第三张清单第 8 条; the scope's level, 示波器升级). Falling and going back to chapter 1 keeps it all; in co-op
    /// every machine keeps its own.
    [Serializable]
    internal sealed class CampSave
    {
        public int version = 1;
        /// 营地等级 bought (CampLevels; 0 in a file from before the levels: level 1).
        public int campLevel;
        /// Gear this player has had in hand or seen on a stall, by gear.json id (the merchant's counter shows it).
        public List<string> gearSeen = new List<string>();
        /// 示波器升级 bought (0-3).
        public int scopeLevel;
        /// 肖莱币 to spend at the chief.
        public int coins;
        /// The run being paid for (ScholayCoins): its seed and playthrough, the highest chapter paid for reaching, the
        /// highest chapter whose lord was paid for, and the lord each chapter drew.
        public uint runSeed;
        public int runPlaythrough, runChapter, runLords;
        public List<string> runLordIds = new List<string>();
        /// Lords this machine has ever beaten (the first kill pays more).
        public List<string> firstKills = new List<string>();

        static CampSave current;
        internal static string Path => System.IO.Path.Combine(LanProgress.DataPath, "camp.json");

        internal static CampSave Current
        {
            get
            {
                if (current != null) return current;
                try { if (File.Exists(Path)) current = JsonUtility.FromJson<CampSave>(File.ReadAllText(Path)); }
                catch (Exception e) { Debug.LogWarning("camp.json: " + e.Message); }
                current ??= new CampSave();
                current.runLordIds ??= new List<string>();
                current.firstKills ??= new List<string>();
                current.gearSeen ??= new List<string>();
                return current;
            }
        }

        internal static void Save()
        {
            try { LanProgress.SaveAtomic(Path, Current); }
            catch (Exception e) { Debug.LogWarning("camp.json: " + e.Message); }
        }

        [NonSerialized] int gearVersion = -1;

        /// Note the gear this machine's player wears and carries now (LevelDirector.Update, every machine) and, with `stall`,
        /// what is on the merchant's shelves.
        internal static void SeeGear(GearBag bag)
        {
            if (bag == null || Current.gearVersion == GearBag.Version) return;
            Current.gearVersion = GearBag.Version;
            bool dirty = false;
            void See(string id) { if (!string.IsNullOrEmpty(id) && !current.gearSeen.Contains(id)) { current.gearSeen.Add(id); dirty = true; } }
            foreach (var p in bag.worn) See(p.id);
            foreach (var p in bag.pack) See(p.id);
            if (bag.stall != null) foreach (var s in bag.stall) See(s.id);
            if (dirty) Save();
        }

        internal static void Forget() => current = null;
    }
}
