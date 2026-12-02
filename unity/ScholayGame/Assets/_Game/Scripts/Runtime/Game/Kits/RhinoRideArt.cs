using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Rhino's four PixelLab rides (game-assets/rhino-vehicles-pixellab/v05-running-gear).
    // Each motion is a horizontal strip in Resources/RhinoVehicles; the pivot is the ground contact,
    // and the seat anchors are in strip-frame pixels (head centre x, head bottom y, head width).
    internal static class RhinoRideArt
    {
        internal const string Idle = "idle", Drive = "drive", Fire = "fire", Warning = "warning";

        sealed class Spec
        {
            internal string Name;
            internal int FrameW, FrameH;
            internal float PivotX, PivotY, Ppu;
            internal string[] Motions;
            internal Vector3 Driver, Passenger;
            internal bool Front;
        }

        // Visible widths come from display-sizes.json: roadster 2.8, liquid 3.6, chemical 5.5, bus 7.0 world units.
        static readonly Spec[] Specs = {
            new() { Name="roadster", FrameW=136, FrameH=88,  PivotX=67.5f, PivotY=78,  Ppu=115f/2.8f,
                    Motions=new[]{Idle,Drive}, Driver=new(64f,27f,30f) },
            new() { Name="liquid",   FrameW=236, FrameH=148, PivotX=118f,  PivotY=137, Ppu=216f/3.6f,
                    Motions=new[]{Idle,Drive,Fire}, Driver=new(140f,78f,41f) },
            new() { Name="chemical", FrameW=252, FrameH=180, PivotX=126f,  PivotY=169, Ppu=232f/5.5f,
                    Motions=new[]{Idle,Drive,Warning}, Driver=new(191.6f,64.6f,28f) },
            new() { Name="bus",      FrameW=252, FrameH=140, PivotX=126f,  PivotY=128, Ppu=232f/7f,
                    Motions=new[]{Idle,Drive,Fire,Warning}, Driver=new(174.5f,51.6f,21f),
                    Passenger=new(113.1f,53.2f,20f), Front=true },
        };

        static readonly Dictionary<string,Sprite[]> cache = new();

        internal static bool Has(int kind,string motion) => Array.IndexOf(Specs[kind].Motions,motion)>=0;
        internal static bool HasFront(int kind) => Specs[kind].Front;

        internal static Sprite[] Frames(int kind,string motion,bool front=false)
        {
            var spec=Specs[kind];
            if(!Has(kind,motion)) motion=Idle;
            string key=spec.Name+"-"+motion+(front?"-front":"");
            if(cache.TryGetValue(key,out var frames)) return frames;
            var texture=Resources.Load<Texture2D>("RhinoVehicles/"+key);
            if(!texture) return cache[key]=null;
            texture.filterMode=FilterMode.Point;
            int count=texture.width/spec.FrameW;
            frames=new Sprite[count];
            var pivot=new Vector2(spec.PivotX/spec.FrameW,1f-spec.PivotY/spec.FrameH);
            for(int i=0;i<count;i++)
            {
                frames[i]=Sprite.Create(texture,new Rect(i*spec.FrameW,0,spec.FrameW,spec.FrameH),pivot,spec.Ppu,0,SpriteMeshType.FullRect);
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

        // Seat centre along the car, in world units at scale 1, facing right.
        internal static float SeatX(int kind,bool passenger=false) => (Seat(kind,passenger).x-Specs[kind].PivotX)/Specs[kind].Ppu;
        // Height of the seat (head bottom) above the ground contact.
        internal static float SeatHeight(int kind,bool passenger=false) => (Specs[kind].PivotY-Seat(kind,passenger).y)/Specs[kind].Ppu;

        internal static Vector3 PlaceHead(SpriteRenderer head,SpriteRenderer car,int kind,float facing,bool passenger)
        {
            var seat=Seat(kind,passenger);
            var face=head.sprite.bounds;
            float scale=seat.z/Specs[kind].Ppu/face.size.x;
            head.transform.localScale=new Vector3(facing*scale,scale,1f);
            head.transform.rotation=car.transform.rotation;
            // The bus shows its riders through a cut-out window foreground; the open cars carry them in front.
            head.sortingOrder=car.sortingOrder+1;
            var at=car.transform.TransformPoint(new Vector3(SeatX(kind,passenger),SeatHeight(kind,passenger),0f));
            return at-new Vector3(face.center.x*scale*facing,face.min.y*scale,0f);
        }
    }
}
