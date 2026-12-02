using System;
using UnityEngine;

namespace ScholayGame
{
    [Serializable]
    public sealed class FieldGuideEntry
    {
        public string id, title, category, section, kind, body, artPath;
        public string[] slotNames = Array.Empty<string>();
        /// Route entries: 职业与流派「局内」= 全部解锁, so middle A, B and the ultimate can be learned in play.
        public bool campaignOpen;
        public Sprite art;
    }

    public sealed class FieldGuideCatalog : ScriptableObject
    {
        public FieldGuideEntry[] entries = Array.Empty<FieldGuideEntry>();
    }
}
