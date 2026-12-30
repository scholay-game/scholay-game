using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Rhino's four PixelLab rides (game-assets/rhino-vehicles-pixellab/v05-running-gear).
    // Each motion is a horizontal strip in Resources/RhinoVehicles; the pivot is the ground contact, and the rider
    // anchors are in strip-frame pixels. The 老爷车's rider stands in its cockpit (Stand: the feet, hidden behind the door);
    // so does the rider of the 扑翼机 and the 酸液飞弹车. On the 公交车 they walk about.
    // Sizes are world units at the front edge of the floor; the car is drawn smaller toward the back like the heroes
    // (RhinoMachines sets DepthBody.Scale on it).
    internal static class RhinoRideArt
    {
        internal const string Idle = "idle", Drive = "drive", Fire = "fire", Warning = "warning", Break = "break",
            Explode = "explode";

        sealed class Spec
        {
            internal string Name;
            internal int FrameW, FrameH;
            internal float PivotX, PivotY, Visible, Width, Grow = 1f;
            internal string[] Motions;
            internal Vector2 Stand;
            /// The break-apart and the explosion are drawn on bigger canvases than the car, so the falling parts and the
            /// blast stay in frame: pixels added on each side and on top. The car and the ground line keep their place.
            internal Vector2Int BreakPad, ExplodePad;
            internal Vector2Int Pad(string motion) => motion == Break ? BreakPad : motion == Explode ? ExplodePad : Vector2Int.zero;
            /// Pixels per world unit: Visible pixels across Width x Grow units.
            internal float Ppu => Visible / (Width * Grow);
        }

        // Width: the visible width the v05 art was reviewed at (display-sizes.json): roadster 2.8, chemical 5.5,
        // bus 7.0 world units, Visible pixels across (the liquid and chemical trucks went on 12-23). Grow fits a ride to the hero who drives it at his own size: the seat
        // (Driver.z) was drawn for a head that wide, so Grow = his head / Driver.z at Width. The rhino's head, cap brim to
        // horn, is 100 px of his idle frame (1.00 unit); the roadster seat is 30 px = 0.73 unit, so it grows 1.37x
        // (2026-12-05).
        // Stand: the 老爷车's rider stands between the seat back and the wheel with the feet at y 38, so the door hides
        // a third of the rhino and the rest of him is out above it (lead, 2026-12-05).
        // Break: the 老爷车 falling apart at the end of its 5 s, a PixelLab clip on a 192 x 96 canvas
        // (v05-running-gear/motion/roadster/break). Explode: then it blows up, a PixelLab clip on a 256 x 192 canvas that
        // starts from the break's last frame (motion/roadster/explode); the user wanted PixelLab art there, not the
        // code-drawn blast (2026-12-06). RoadsterBlast plays it where the car stood.
        static readonly Spec[] Specs = {
            new() { Name="roadster", FrameW=136, FrameH=88,  PivotX=67.5f, PivotY=78,  Visible=115, Width=2.8f, Grow=1.37f,
                    Motions=new[]{Idle,Drive,Break,Explode}, Stand=new(62f,38f), BreakPad=new(28,8),
                    ExplodePad=new(60,104) },
            // 扑翼机: drawn from parts as well (RhinoRigArt, RhinoThopter)
            new() { Name="thopter",  FrameW=650, FrameH=226, PivotX=324f,  PivotY=277, Visible=640, Width=6.4f,
                    Motions=Array.Empty<string>(), Stand=new(470f,167f) },
            // 酸液飞弹车: drawn from parts (RhinoRigArt, AcidTruckRig), so no motions here, only its size and where he stands
            new() { Name="truck",    FrameW=612, FrameH=255, PivotX=306f,  PivotY=251, Visible=600, Width=6f,
                    Motions=Array.Empty<string>(), Stand=new(506f,106f) },
            // 公交车: drawn from parts too (RhinoRigArt, RhinoBus); nobody has a fixed place on its deck, so Stand is its middle
            new() { Name="bus",      FrameW=927, FrameH=261, PivotX=463f,  PivotY=319, Visible=920, Width=9.2f,
                    Motions=Array.Empty<string>(), Stand=new(463f,145f) },
        };

        /// Visible width in world units (also the ride's gameplay width).
        internal static float Width(int kind) => Specs[kind].Width * Specs[kind].Grow;
        /// How much the ride has grown from its v05 size: reaches tuned for that size (ram box, contact) grow with it.
        internal static float Grow(int kind) => Specs[kind].Grow;
        /// Art pixels per world unit at the front edge.
        internal static float PixelsPerUnit(int kind) => Specs[kind].Ppu;

        static readonly Dictionary<string,Sprite[]> cache = new();

        internal static bool Has(int kind,string motion) => Array.IndexOf(Specs[kind].Motions,motion)>=0;

        internal static Sprite[] Frames(int kind,string motion)
        {
            var spec=Specs[kind];
            if(!Has(kind,motion)) motion=Idle;
            string key=spec.Name+"-"+motion;
            // frames cut at runtime can be destroyed under the kept cache (leaving play mode in the editor): cut them again
            if(cache.TryGetValue(key,out var frames) && (frames==null || frames[0])) return frames;
            var texture=Resources.Load<Texture2D>("RhinoVehicles/"+key);
            if(!texture) return cache[key]=null;
            texture.filterMode=FilterMode.Point;
            var pad=spec.Pad(motion);
            int w=spec.FrameW+2*pad.x, h=spec.FrameH+pad.y;
            int count=texture.width/w;
            frames=new Sprite[count];
            var pivot=new Vector2((spec.PivotX+pad.x)/w,1f-(spec.PivotY+pad.y)/h);
            for(int i=0;i<count;i++)
            {
                frames[i]=Sprite.Create(texture,new Rect(i*w,0,w,h),pivot,spec.Ppu,0,SpriteMeshType.FullRect);
                frames[i].name=FrameName(kind,motion,i);
            }
            return cache[key]=frames;
        }

        static string FrameName(int kind,string motion,int i) =>
            "rhino-ride-"+Specs[kind].Name+"-"+motion+"-"+i.ToString("00");

        // LAN clients receive sprite names; rebuild the same runtime slice.
        internal static Sprite Resolve(string name)
        {
            const string prefix="rhino-ride-";
            if(!name.StartsWith(prefix,StringComparison.Ordinal)) return null;
            var parts=name.Substring(prefix.Length).Split('-');
            if(parts.Length<3 || !int.TryParse(parts[^1],out int index)) return null;
            int kind=Array.FindIndex(Specs,s=>s.Name==parts[0]);
            if(kind<0) return null;
            var frames=Frames(kind,parts[1]);
            return frames!=null && index>=0 && index<frames.Length ? frames[index] : null;
        }

        /// Where a standing rider's feet are along the car, in world units at scale 1, facing right.
        internal static float StandX(int kind) => (Specs[kind].Stand.x-Specs[kind].PivotX)/Specs[kind].Ppu;
        /// Height of the standing rider's feet above the ground contact (inside the car, behind its door).
        internal static float StandHeight(int kind) => (Specs[kind].PivotY-Specs[kind].Stand.y)/Specs[kind].Ppu;
        /// How far past the car's own ends its falling-apart parts may come down (the canvas added for them), world
        /// units at scale 1.
        internal static float BreakReach(int kind) => Has(kind,Break) ? Specs[kind].BreakPad.x/Specs[kind].Ppu : 0f;
    }
}
