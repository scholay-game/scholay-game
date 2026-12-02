using System;
using UnityEngine;

namespace ScholayGame
{
    /// All hit-feel numbers for one weapon in one place, so they can be tuned in the Inspector.
    [Serializable]
    public class WeaponFeel
    {
        [Header("Ammo")]
        public int ammo = 6;
        public float reloadSeconds = 0.9f;
        public float fireInterval = 0.22f;

        [Header("Shot")]
        public float bulletSpeed = 22f;          // units / second
        public float depthTolerance = 0.35f;     // hits targets whose depth differs by at most this
        public int damageMin = 30, damageMax = 42;
        public float recoilKickDegrees = 10f;    // weapon tilts up on fire
        public float bodyPushback = 0.06f;       // shooter slides back (units)

        [Header("Impact")]
        public float hitStop = 0.07f;            // whole game freezes (seconds, real time)
        public float knockback = 4.5f;           // target speed (units / second)
        public float shakeOnFire = 0.05f, shakeOnHit = 0.09f, shakeTime = 0.1f;

        [Header("Fire animation (frames of the shoot clip, milliseconds each)")]
        public int[] fireFrames = { 1, 2, 3 };
        public float[] fireFrameMs = { 70, 90, 140 };
    }
}
