using System;
using UnityEngine;

namespace ScholayGame
{
    // The cell, exposure and contact travel together when a punch is retimed in the Inspector.
    public sealed class RhinoPunchClip : LayeredClip
    {
        [Serializable]
        public struct Contact
        {
            public int frame;
            [Tooltip("Knuckle on the full sprite cell, in pixels from its top left.")]
            public Vector2 fistPixel;
            [Tooltip("Direction of the stroke in degrees, right = 0, up = 90.")]
            public float angle;
        }

        [Tooltip("Forward floor travel during each cel, in world units.")]
        public float[] step;
        public Contact[] contacts;
    }
}
