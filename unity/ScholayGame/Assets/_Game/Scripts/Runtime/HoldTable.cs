using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// All weapon holds, built from game-assets/holds.json by the importer.
    public class HoldTable : ScriptableObject
    {
        public List<HoldEntry> entries = new List<HoldEntry>();

        public HoldEntry Find(string clip, string weapon)
        {
            foreach (var e in entries)
                if (e.clip == clip && e.weapon == weapon) return e;
            return null;
        }
    }
}
