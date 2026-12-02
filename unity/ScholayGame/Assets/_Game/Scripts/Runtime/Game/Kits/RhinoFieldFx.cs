using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal sealed class RhinoFieldFx : MonoBehaviour
    {
        internal sealed class Clip
        {
            readonly string key;
            internal readonly float Fps;
            Sprite[] frames;
            internal Clip(string key, float fps) { this.key = key; Fps = fps; }
            Sprite[] Frames
            {
                get
                {
                    if (frames == null)
                    {
                        frames = Resources.LoadAll<Sprite>("RhinoFieldFx/" + key);
                        Array.Sort(frames, (a, b) => string.CompareOrdinal(a.name, b.name));
                    }
                    return frames;
                }
            }
            internal int Count => Frames.Length;
            internal Sprite At(int index) => Frames.Length > 0 ? Frames[index % Frames.Length] : null;
        }

        internal static readonly Clip MagnetRing = new("magnet-ring", 18), LavaRing = new("magma-ring", 18);
        internal static readonly Clip StormEye = new("storm-eye", 18), StormWall = new("storm-wall", 23), StormDust = new("storm-dust", 18);
        internal static readonly Clip Burst = new("magnet-burst", 33), Crack = new("magma-crack", 24), Column = new("magma-column", 25);
        static readonly Clip Link = new("magnet-link", 30), Bind = new("magnet-bind", 29);
        const float RideFps = 1f / .12f;
        internal static readonly Clip LiquidShot = new("ride-liquid-shot", RideFps), LiquidHit = new("ride-liquid-hit", RideFps);
        internal static readonly Clip BusShot = new("ride-bus-shot", RideFps), AmberImpact = new("ride-amber-impact", RideFps);
        internal static readonly Clip ChemicalBurst = new("ride-chemical-burst", RideFps), BusOverload = new("ride-bus-overload", RideFps);
        internal static readonly Clip GroundRise = new("ride-ground-rise", RideFps), GroundDive = new("ride-ground-dive", RideFps);
        static readonly Dictionary<string,Clip> clips = new() {
            {"magnet-ring",MagnetRing},{"magma-ring",LavaRing},{"storm-eye",StormEye},
            {"magnet-burst",Burst},{"magnet-link",Link},{"magnet-bind",Bind},{"magma-crack",Crack},
            {"magma-column",Column},{"storm-wall",StormWall},{"storm-dust",StormDust},
            {"ride-liquid-shot",LiquidShot},{"ride-liquid-hit",LiquidHit},{"ride-bus-shot",BusShot},{"ride-amber-impact",AmberImpact},
            {"ride-chemical-burst",ChemicalBurst},{"ride-bus-overload",BusOverload},{"ride-ground-rise",GroundRise},{"ride-ground-dive",GroundDive}
        };
        internal static Sprite Resolve(string name)
        {
            const string prefix="rhino-field-";
            if (!name.StartsWith(prefix,StringComparison.Ordinal)) return null;
            int end=name.LastIndexOf('-');
            if (end<=prefix.Length || !int.TryParse(name.Substring(end+1), out int i)) return null;
            return clips.TryGetValue(name.Substring(prefix.Length,end-prefix.Length),out var clip) && i>=0 && i<clip.Count ? clip.At(i) : null;
        }

        internal static SpriteRenderer Layer(Transform parent, string name, Clip clip)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent,false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = clip.At(0);
            return sr;
        }
        internal static void Fit(SpriteRenderer sr, float width, float height)
        {
            if (!sr.sprite) return;
            var size = sr.sprite.rect.size / sr.sprite.pixelsPerUnit;
            sr.transform.localScale = new Vector3(width/size.x,height/size.y,1f);
        }
        internal static void Ground(SpriteRenderer sr, Clip art, Vector2 centre, Vector2 radii, float time, float alpha)
        {
            sr.sprite = art.At(Mathf.FloorToInt(time*art.Fps));
            sr.transform.position = Floor.Point(centre.x,centre.y,.008f);
            sr.sortingOrder = Floor.Order(centre.y)+1;
            sr.color = new Color(1f,1f,1f,alpha);
            // These three sheets are cropped at their outermost painted pixels. Both dimensions are diameters.
            Fit(sr,2f*radii.x,2f*radii.y*DepthBody.DepthToScreen);
        }

        Clip art;
        SpriteRenderer sr;
        float birth;
        Enemy follow;
        Vector3 from;

        internal static RhinoFieldFx Play(Clip art, Vector3 pos, float width, float height, int order, bool left = false, bool replicate = true)
        {
            var sr = Layer(null, "Rhino field effect", art);
            var effect = sr.gameObject.AddComponent<RhinoFieldFx>();
            effect.art=art; effect.sr=sr; effect.birth=Time.time;
            sr.transform.position=pos; sr.sortingOrder=order; sr.flipX=left;
            Fit(sr,width,height);
            if (replicate) LanVisual.Track(effect);
            return effect;
        }

        internal static void Electrify(Vector3 source, Enemy target)
        {
            var bind = Play(Bind,target.Center,1.18f,Mathf.Clamp(target.bodyHeight*1.28f,1.15f,2.8f),target.Body.SortingOrder+13);
            bind.follow=target;
            var arc=Play(Link,source,1f,.72f,target.Body.SortingOrder+10);
            arc.follow=target; arc.from=source;
            arc.AlignWithTarget();
        }
        void AlignWithTarget()
        {
            if (!follow) return;
            if (art==Bind) { transform.position=follow.Center; sr.sortingOrder=follow.Body.SortingOrder+13; }
            else
            {
                var delta=follow.Center-from;
                transform.rotation=Quaternion.Euler(0f,0f,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
                // The artist's two electrodes lie at x=8 and x=75 on an 84-pixel canvas.
                Fit(sr,delta.magnitude*84f/67f,.72f);
                sr.sortingOrder=follow.Body.SortingOrder+10;
            }
        }
        void LateUpdate()
        {
            int frame=Mathf.FloorToInt((Time.time-birth)*art.Fps);
            if (frame>=art.Count) {Destroy(gameObject);return;}
            sr.sprite=art.At(frame);
            AlignWithTarget();
        }
    }

    internal sealed class RhinoFieldFootprint : MonoBehaviour
    {
        SpriteRenderer[] rings;
        RhinoFieldFx.Clip art;
        bool lava;
        internal static RhinoFieldFootprint Create(Transform parent,bool lava)
        {
            var go=new GameObject("投掷落点");go.transform.SetParent(parent,false);
            var footprint=go.AddComponent<RhinoFieldFootprint>();
            footprint.lava=lava;
            footprint.art=lava?RhinoFieldFx.LavaRing:RhinoFieldFx.MagnetRing;
            footprint.rings=new SpriteRenderer[lava?RhinoField.Segments:1];
            for(int i=0;i<footprint.rings.Length;i++)
                footprint.rings[i]=RhinoFieldFx.Layer(go.transform,"作用边界",footprint.art);
            LanVisual.Track(footprint);
            return footprint;
        }

        internal void Place(Vector2 at,float facing,float minX,float maxX,int active,float alpha)
        {
            var radius=lava?RhinoField.LavaArea:RhinoField.MagnetArea;
            float previousX=float.NegativeInfinity;
            for(int i=0;i<rings.Length;i++)
            {
                float x=lava?RhinoField.SegmentX(at.x,facing,i,minX,maxX):at.x;
                // Several clamped segments may coincide at a wall. Draw that ellipse once.
                bool duplicate=x==previousX;
                rings[i].enabled=!duplicate && (active<0 || i>=active);
                if(active>=0 && i==active) rings[i].enabled=true;
                previousX=x;
                if(!rings[i].enabled)continue;
                RhinoFieldFx.Ground(rings[i],art,new Vector2(x,at.y),radius,Time.time+i*.05f,
                    (i==Mathf.Max(0,active) ? alpha : alpha*.43f));
            }
        }
    }
}
