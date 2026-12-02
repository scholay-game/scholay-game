using System;
using UnityEngine;

namespace ScholayGame
{
    /// One painted room, imported from game-assets/scenes/<room>/scene.json by GameAssetImporter.
    /// Coordinates are world units (100 px per unit). LevelDirector builds the room from it.
    [CreateAssetMenu(menuName = "Scholay/Scene Art")]
    public class SceneArt : ScriptableObject
    {
        [Serializable]
        public class Piece
        {
            public Sprite sprite;
            public float x;          // backdrop: left edge; everything else: centre of the bottom edge
            public float y;          // backdrop / overlays: bottom edge in world y
            public float depth;      // props: floor depth (sorted against the actors)
            public float parallax = 1f;
        }

        [Serializable]
        public class Glow
        {
            public Vector2 pos;
            public float radius = 1f, intensity = 0.6f;
            public Color color = Color.cyan;
            public string mode = "steady";   // steady | pulse | flicker
        }

        [Serializable]
        public class Emitter
        {
            public string kind;              // dust | bubbles | steam | sparks
            public Vector2 pos, size;
            public int order;
        }

        public Piece[] backdrop = new Piece[0];     // opaque wall + floor, behind everything
        public Piece[] overlays = new Piece[0];     // flat decals on the backdrop (seam pillar ...)
        public Piece[] props = new Piece[0];        // stand on the floor, depth-sorted with the actors
        public Piece[] foreground = new Piece[0];   // in front of the actors, scroll faster than the camera
        public Vector2 doorLamp;                    // the exit's status lamp (red = locked, teal = open)
        /// Height in pixels of the floor's repeating tile rows just behind its front edge (SceneArtImporter measures it).
        /// PaintedRoom repeats that strip to make the floor deeper; 0 = not measured (PaintedRoom falls back to two rows).
        public int floorPeriod;
        public Glow[] lights = new Glow[0];         // 2D point lights over glowing paint (screens, liquids ...)
        public Emitter[] emitters = new Emitter[0]; // ambient particles

        public bool HasArt => backdrop.Length > 0;
    }
}
