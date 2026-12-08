using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Rhino's four PixelLab rides (game-assets/rhino-vehicles-pixellab/v05-running-gear).
    // Each motion is a horizontal strip in Resources/RhinoVehicles; the pivot is the ground contact, and the rider
    // anchors are in strip-frame pixels. The 老爷车's rider stands in its cockpit (Stand: the feet, hidden behind the door);
    // the other three still seat a head (head centre x, head bottom y, head width) until they are redrawn.
    // Sizes are world units at the front edge of the floor; the car is drawn smaller toward the back like the heroes
    // (RhinoMachines sets DepthBody.Scale on it).
    internal static class RhinoRideArt
    {
        internal const string Idle = "idle", Drive = "drive", Fire = "fire", Warning = "warning", Break = "break",
            Explode = "explode", Move = "move", Attack = "attack";
        /// Not a ride: the summon core's 电子牛 (RhinoMachines.Machine) is cut and named from the same kind of strips.
        internal const int Cow = 4;

        sealed class Spec
        {
            internal string Name;
            internal int FrameW, FrameH;
            internal float PivotX, PivotY, Visible, Width, Grow = 1f;
            internal string[] Motions;
            internal Vector3 Driver, Passenger;
            internal Vector2 Stand;
            /// The break-apart and the explosion are drawn on bigger canvases than the car, so the falling parts and the
            /// blast stay in frame: pixels added on each side and on top. The car and the ground line keep their place.
            internal Vector2Int BreakPad, ExplodePad;
            internal Vector2Int Pad(string motion) => motion == Break ? BreakPad : motion == Explode ? ExplodePad : Vector2Int.zero;
            internal bool Front;
            /// Pixels per world unit: Visible pixels across Width x Grow units.
            internal float Ppu => Visible / (Width * Grow);
        }

        // Width: the visible width the v05 art was reviewed at (display-sizes.json): roadster 2.8, liquid 3.6, chemical 5.5,
        // bus 7.0 world units, Visible pixels across. Grow fits a ride to the hero who drives it at his own size: the seat
        // (Driver.z) was drawn for a head that wide, so Grow = his head / Driver.z at Width. The rhino's head, cap brim to
        // horn, is 100 px of his idle frame (1.00 unit); the roadster seat is 30 px = 0.73 unit, so it grows 1.37x
        // (2026-12-05). The other three keep Grow 1 until the lead decides (they may be redrawn).
        // Stand: the 老爷车's rider stands between the seat back and the wheel with the feet at y 38, so the door hides
        // a third of the rhino and the rest of him is out above it (lead, 2026-12-05).
        // Break: the 老爷车 falling apart at the end of its 5 s, a PixelLab clip on a 192 x 96 canvas
        // (v05-running-gear/motion/roadster/break). Explode: then it blows up, a PixelLab clip on a 256 x 192 canvas that
        // starts from the break's last frame (motion/roadster/explode); the user wanted PixelLab art there, not the
        // code-drawn blast (2026-12-06). RoadsterBlast plays it where the car stood.
        static readonly Spec[] Specs = {
            new() { Name="roadster", FrameW=136, FrameH=88,  PivotX=67.5f, PivotY=78,  Visible=115, Width=2.8f, Grow=1.37f,
                    Motions=new[]{Idle,Drive,Break,Explode}, Driver=new(64f,27f,30f), Stand=new(62f,38f), BreakPad=new(28,8),
                    ExplodePad=new(60,104) },
            new() { Name="liquid",   FrameW=236, FrameH=148, PivotX=118f,  PivotY=137, Visible=216, Width=3.6f,
                    Motions=new[]{Idle,Drive,Fire}, Driver=new(140f,78f,41f) },
            new() { Name="chemical", FrameW=252, FrameH=180, PivotX=126f,  PivotY=169, Visible=232, Width=5.5f,
                    Motions=new[]{Idle,Drive,Warning}, Driver=new(191.6f,64.6f,28f) },
            new() { Name="bus",      FrameW=252, FrameH=140, PivotX=126f,  PivotY=128, Visible=232, Width=7f,
                    Motions=new[]{Idle,Drive,Fire,Warning}, Driver=new(174.5f,51.6f,21f),
                    Passenger=new(113.1f,53.2f,20f), Front=true },
            // Cow: the 电子牛 of rhino.fumbo.summon.core and of the 多一个随从 followers, a PixelLab clip set (2026-12-08;
            // sources in game-assets/raise-b-rhino-buck-pixellab/cow, notes in game-assets/raise-b-rhino-buck-pixellab/README.md)
            // at hero density: 100 px a world unit, facing right. Its gameplay width stays RhinoMachines.PetWidths[0].
            new() { Name="cow",      FrameW=215, FrameH=144, PivotX=97.5f,  PivotY=142, Visible=173, Width=1.73f,
                    Motions=new[]{Idle,Move,Attack} },
        };

        /// Visible width in world units (also the ride's gameplay width).
        internal static float Width(int kind) => Specs[kind].Width * Specs[kind].Grow;
        /// How much the ride has grown from its v05 size: reaches tuned for that size (ram box, contact) grow with it.
        internal static float Grow(int kind) => Specs[kind].Grow;
        /// Art pixels per world unit at the front edge.
        internal static float PixelsPerUnit(int kind) => Specs[kind].Ppu;

        static readonly Dictionary<string,Sprite[]> cache = new();

        internal static bool Has(int kind,string motion) => Array.IndexOf(Specs[kind].Motions,motion)>=0;
        internal static bool HasFront(int kind) => Specs[kind].Front;

        internal static Sprite[] Frames(int kind,string motion,bool front=false)
        {
            var spec=Specs[kind];
            if(!Has(kind,motion)) motion=Idle;
            string key=spec.Name+"-"+motion+(front?"-front":"");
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
                frames[i].name=FrameName(kind,motion,front,i);
            }
            return cache[key]=frames;
        }

        static string FrameName(int kind,string motion,bool front,int i) =>
            "rhino-ride-"+Specs[kind].Name+"-"+motion+(front?"-front":"")+"-"+i.ToString("00");

        // LAN clients receive sprite names; rebuild the same runtime slice.
        internal static Sprite Resolve(string name)
        {
            const string prefix="rhino-ride-";
            if(!name.StartsWith(prefix,StringComparison.Ordinal)) return null;
            var parts=name.Substring(prefix.Length).Split('-');
            if(parts.Length<3 || !int.TryParse(parts[^1],out int index)) return null;
            int kind=Array.FindIndex(Specs,s=>s.Name==parts[0]);
            if(kind<0) return null;
            var frames=Frames(kind,parts[1],parts.Length==4 && parts[2]=="front");
            return frames!=null && index>=0 && index<frames.Length ? frames[index] : null;
        }

        static Vector3 Seat(int kind,bool passenger) => passenger ? Specs[kind].Passenger : Specs[kind].Driver;

        /// The rider stands in this car (the 老爷车) instead of showing a seated head.
        internal static bool Stands(int kind) => Specs[kind].Stand != default;
        /// Where a standing rider's feet are along the car, in world units at scale 1, facing right.
        internal static float StandX(int kind) => (Specs[kind].Stand.x-Specs[kind].PivotX)/Specs[kind].Ppu;
        /// Height of the standing rider's feet above the ground contact (inside the car, behind its door).
        internal static float StandHeight(int kind) => (Specs[kind].PivotY-Specs[kind].Stand.y)/Specs[kind].Ppu;
        /// Where the rider is along the car: the standing spot, or the seat.
        internal static float RiderX(int kind,bool passenger=false) => Stands(kind) ? StandX(kind) : SeatX(kind,passenger);
        /// How far past the car's own ends its falling-apart parts may come down (the canvas added for them), world
        /// units at scale 1.
        internal static float BreakReach(int kind) => Has(kind,Break) ? Specs[kind].BreakPad.x/Specs[kind].Ppu : 0f;

        // Seat centre along the car, in world units at scale 1, facing right.
        internal static float SeatX(int kind,bool passenger=false) => (Seat(kind,passenger).x-Specs[kind].PivotX)/Specs[kind].Ppu;
        // Height of the seat (head bottom) above the ground contact.
        internal static float SeatHeight(int kind,bool passenger=false) => (Specs[kind].PivotY-Seat(kind,passenger).y)/Specs[kind].Ppu;

        internal static Vector3 PlaceHead(SpriteRenderer head,SpriteRenderer car,int kind,float facing,bool passenger)
        {
            var seat=Seat(kind,passenger);
            var face=head.sprite.bounds;
            // the car's own scale is its depth scale: the head shrinks toward the back with it
            float scale=seat.z/Specs[kind].Ppu/face.size.x*Mathf.Abs(car.transform.lossyScale.y);
            head.transform.localScale=new Vector3(facing*scale,scale,1f);
            head.transform.rotation=car.transform.rotation;
            // The bus shows its riders through a cut-out window foreground; the open cars carry them in front.
            head.sortingOrder=car.sortingOrder+1;
            var at=car.transform.TransformPoint(new Vector3(SeatX(kind,passenger),SeatHeight(kind,passenger),0f));
            return at-new Vector3(face.center.x*scale*facing,face.min.y*scale,0f);
        }
    }
}
