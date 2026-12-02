using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// A weapon sprite whose pivot is its grip; offsets in local units relative to that grip.
    public class WeaponData : ScriptableObject
    {
        public string id;
        public string holdId;
        public string HoldId => string.IsNullOrEmpty(holdId) ? id : holdId;
        public Sprite sprite;
        [Tooltip("When both layers are supplied, the near weapon can tuck behind the character's arm.")]
        public Sprite behindBody, inFront;
        [Tooltip("A sleeve weapon covers the hand silhouette where its shell is opaque.")]
        public bool coversNearHand;
        public Vector2 muzzle;
        public bool hasFrontGrip;
        public Vector2 frontGrip;
        /// Alternate looks of the same weapon (e.g. the bow's "rest" = no arrow nocked), from the weapon JSON's "variants".
        public List<WeaponVariant> variants = new List<WeaponVariant>();

        public WeaponData Variant(string name)
        {
            if (string.IsNullOrEmpty(name)) return this;
            foreach (var v in variants) if (v.name == name && v.weapon) return v.weapon;
            return this;
        }
    }

    [Serializable]
    public class WeaponVariant
    {
        public string name;
        public WeaponData weapon;
    }
}
