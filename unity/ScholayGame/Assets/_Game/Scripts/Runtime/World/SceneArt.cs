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
            public float y;          // backdrop / overlays: bottom edge in world y; foreground: lift (see SceneArtImporter)
            public float depth;      // props: floor depth (sorted against the actors)
            public float parallax = 1f;
            /// Foreground only: "" stands on the room's front edge; "top" hangs from the top of the screen.
            public string anchor = "";
        }

        [Serializable]
        public class Glow
        {
            public Vector2 pos;
            public float radius = 1f, intensity = 0.6f;
            public Color color = Color.cyan;
            // A surface projection is optional; older rooms retain their round point lights.
            public Vector2 spillEnd;                 // world position where the projected light fades to zero
            public Vector2 spillWidths;              // half-width at the fixture and at the far end
            public float spillGain;
            public Vector3 blocker;                  // left x, right x and y of a horizontal opaque edge
            public string mode = "steady";   // steady | pulse | flicker
            /// A lamp painted on a foreground piece: that piece's index + 1 (0 = fixed to the room). `pos` is then where the
            /// bulb is while the camera looks straight at the piece, and the light goes along as the piece slides by.
            public int follow;
            /// `follow` of a lamp on the wall that a door's patch paints again: it stays lit when that door is there.
            public const int StaysWithDoor = -1;
        }

        [Serializable]
        public class Emitter
        {
            public string kind;              // dust | bubbles | steam | sparks
            public Vector2 pos, size;
            public int order;
        }

        /// A place that is one whole painting larger than a room (the camp, scripts/camp_scene.py). width 0: a standard room.
        [Serializable]
        public class Space
        {
            public float width, height;      // the painting's size; its top left corner is at (-9.6, 5.4)
            public float front, back;        // world y of depth 0 and of the deepest row
            public float ambient = 1f;       // global light: 1 shows the painting as it is (its lamps' glow is painted)
        }

        /// Something standing in a painted place, at its own spot and size, in front of whoever is behind its foot line:
        /// cut out of the painting itself, or a loose thing.
        [Serializable]
        public class Standing
        {
            public string name;
            public Rect rect;                // in the atlas, in screen pixels from its bottom left corner (RuntimeSprites.Grain); frames side by side
            public float x, y, foot;         // left and bottom edge, and the row it is sorted by (world y)
            public int frames, over;
            public float fps;
            public string when = "";         // "" always; "closed" / "open" the gate; "lan" the co-op camp only
            public bool see;                 // turns see-through while a hero is behind it
        }

        public Space space = new Space();
        public Sprite pieces;                       // the standing things' atlas
        public Standing[] standing = new Standing[0];
        public Texture2D water;                     // where the painted water glints and which way it runs (WaterGlint)
        public Vector2 waterAt;                     // its bottom left corner
        public int walkWidth, walkHeight;           // walkable ground, one bit per cell, top row first
        public byte[] walk = new byte[0];

        /// The sky is above it: the plane that drops a crate is seen. Indoors only its shadow, its motor and some dust (PlanePass).
        public bool outdoor;
        public Piece[] backdrop = new Piece[0];     // opaque wall + floor, behind everything
        public Sprite perspectiveFloor;             // optional floor painting covering the whole walkable area
        public Sprite floorTile;                    // optional tileable top-down floor texture: PerspectiveFloor draws it in perspective
        /// Texture offset (in repeats) that puts the tile's calmest row at the wall base, so no joint or lane line runs
        /// right along the seam. SceneArtImporter measures it.
        public float floorTilePhase;
        public Piece[] overlays = new Piece[0];     // flat decals on the backdrop (seam pillar ...)
        public Piece[] props = new Piece[0];        // stand on the floor, depth-sorted with the actors
        public Piece[] foreground = new Piece[0];   // in front of the actors, scroll faster than the camera
        /// Older rooms paint four foreground pieces and PaintedRoom fills the gaps with mirrored repeats of them;
        /// rooms laid out piece by piece (the 12-17 foreground kits) turn that off.
        public bool foregroundFill = true;
        /// Average colour of the painted ground (sRGB), measured by SceneArtImporter: ActorLighting tints whoever stands on it
        /// with it. Alpha 0 = not measured.
        public Color floorColor;
        public Vector2 doorLamp;                    // the exit's status lamp (red = locked, teal = open)
        /// Height in pixels of the floor's repeating tile rows just behind its front edge (SceneArtImporter measures it).
        /// PaintedRoom repeats that strip to make the floor deeper; 0 = not measured (PaintedRoom falls back to two rows).
        public int floorPeriod;
        public Glow[] lights = new Glow[0];         // 2D point lights over glowing paint (screens, liquids ...)
        public Emitter[] emitters = new Emitter[0]; // ambient particles

        [Serializable]
        public class Critter
        {
            public string name;
            public string kind;              // crawl | swarm (huddles of crawlers) | fly
            public Sprite[] frames = new Sprite[0];
        }

        /// Loose floor clutter, shared by a chapter (game-assets/dressing/<set>/set.json): anchor "flat" lies on the floor,
        /// "stand" stands like a prop, "carcass" is the one flies circle. FloorDressing scatters them by the room's seed.
        public Piece[] dressing = new Piece[0];
        public Critter[] critters = new Critter[0];

        public bool HasArt => backdrop.Length > 0;
    }
}
