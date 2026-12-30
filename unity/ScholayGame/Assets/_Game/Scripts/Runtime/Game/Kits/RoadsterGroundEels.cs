using UnityEngine;

namespace ScholayGame
{
    // Ground positions and axle phase from v05-running-gear/ground-eel/placement.json, in roadster art pixels: they
    // follow the roadster's size (RhinoRideArt) and its depth scale. Distances below are car units (world units at the
    // front edge of the floor); the scale passed to Place turns them into world units where the car is drawn.
    internal sealed class RoadsterGroundEels
    {
        static readonly float Ppu = RhinoRideArt.PixelsPerUnit(0);
        internal static readonly float Period = 36.5f / Ppu;
        internal static readonly float Front = (105f - 67.5f) / Ppu, Rear = (32f - 67.5f) / Ppu;
        static readonly float Birth = 1.5f * Period, Crest = .5f * Period;
        static readonly float LaneRadius = .42f * Period;
        static readonly float ArchWidth = 96f * .448235294f / Ppu, ArchHeight = 48f * .275675676f / Ppu, Sink = 5f / Ppu;

        // Each wheel needs at most four samples. Spare renderers retain fixed anchors around a bend.
        readonly SpriteRenderer[] layers = new SpriteRenderer[12];
        readonly Vector2[] anchors = new Vector2[12];
        Vector2 previous, positiveDirection;
        float mileage, scale = 1f;

        internal RoadsterGroundEels(Transform parent, Vector2 parking, float facing)
        {
            previous = parking;
            positiveDirection = Vector2.right * facing;
            for (int i = 0; i < layers.Length; i++)
            {
                var layer = RhinoFieldFx.Layer(parent,"地鳗拱路",RhinoFieldFx.GroundRise);
                RhinoFieldFx.Fit(layer,ArchWidth,ArchHeight);
                layer.enabled = false;
                RoomStand.Dress(layer);   // the floor's light, like the car above them
                layers[i] = layer;
            }
        }

        internal int WheelFrame(int count) => Mathf.FloorToInt(Mathf.Repeat(mileage / Period,1f) * count) % count;

        /// depthScale: the car's drawn size at its depth (DepthBody.Scale).
        internal void Place(Vector2 position, float facing, float depthScale, int bodyOrder)
        {
            Vector2 delta = position - previous;
            float step = delta.magnitude;
            if (step <= .000001f) return;
            previous = position;
            scale = depthScale;

            Vector2 travel = delta / step;
            float sign = Vector2.Dot(travel,positiveDirection) < 0f ? -1f : 1f;
            positiveDirection = travel * sign;
            // the wheels turn with the distance as drawn: a car drawn smaller toward the back turns them faster
            mileage += step / scale * sign;
            Vector2 front = position + Vector2.right * (Front * scale * facing);
            Vector2 rear = position + Vector2.right * (Rear * scale * facing);

            // On a turn keep only anchors currently supporting a wheel's swept lane. Surviving anchors never slide.
            for (int i = 0; i < layers.Length; i++)
                if (layers[i].enabled) layers[i].enabled = Pose(i,front,rear,travel,bodyOrder);

            int nearest = Mathf.RoundToInt(mileage / Period);
            for (int k = nearest-2; k <= nearest+2; k++)
            {
                float offset = (k*Period - mileage)*sign;
                if (Mathf.Abs(offset) >= Birth) continue;
                Add(front + travel*(offset*scale),front,rear,travel,facing,bodyOrder);
                Add(rear + travel*(offset*scale),front,rear,travel,facing,bodyOrder);
            }
        }

        /// The car falling apart (RhinoRideArt.Break): the arches still up go back into the floor, through the dive
        /// clip as t runs 0 to 1, and are gone at 1.
        internal void GoUnder(float t)
        {
            var clip = RhinoFieldFx.GroundDive;
            for (int i = 0; i < layers.Length; i++)
            {
                if (!layers[i].enabled) continue;
                if (t >= 1f) { layers[i].enabled = false; continue; }
                layers[i].sprite = clip.At(Mathf.RoundToInt(Mathf.Clamp01(t)*(clip.Count-1)));
                RhinoFieldFx.Fit(layers[i],ArchWidth*scale,ArchHeight*scale);
            }
        }

        void Add(Vector2 anchor, Vector2 front, Vector2 rear, Vector2 travel, float facing, int order)
        {
            if (anchor.y < DepthBody.MinDepth || anchor.y > DepthBody.MaxDepth) return;
            int free = -1;
            float lane = LaneRadius * scale;
            for (int i = 0; i < layers.Length; i++)
            {
                if (!layers[i].enabled) free = i;
                // The two lanes coincide when driving along X.
                else if ((anchors[i]-anchor).sqrMagnitude <= lane*lane) return;
            }
            if (free < 0) return;
            anchors[free] = anchor;
            var layer = layers[free];
            layer.transform.position = Floor.Point(anchor.x,anchor.y,-Sink*scale);
            layer.flipX = facing < 0f;
            layer.enabled = Pose(free,front,rear,travel,order);
        }

        bool Pose(int i, Vector2 front, Vector2 rear, Vector2 travel, int order)
        {
            Vector2 fromFront = (anchors[i]-front) / scale, fromRear = (anchors[i]-rear) / scale;
            Vector2 normal = new Vector2(-travel.y,travel.x);
            bool frontLane = Mathf.Abs(Vector2.Dot(fromFront,normal)) <= LaneRadius;
            bool rearLane = Mathf.Abs(Vector2.Dot(fromRear,normal)) <= LaneRadius;
            if (!frontLane && !rearLane) return false;

            // For coincident tracks the first axle raises the arch and the last axle releases it.
            float a = Vector2.Dot(frontLane ? fromFront : fromRear,travel);
            float b = Vector2.Dot(rearLane ? fromRear : fromFront,travel);
            float lead = Mathf.Min(a,b), tail = Mathf.Max(a,b);
            if (lead >= Birth || tail <= -Birth) return false;
            bool rising = lead > Crest;
            var clip = rising ? RhinoFieldFx.GroundRise : RhinoFieldFx.GroundDive;
            float phase = rising ? Mathf.InverseLerp(Birth,Crest,lead) : Mathf.InverseLerp(-Crest,-Birth,tail);
            layers[i].sprite = clip.At(Mathf.RoundToInt(phase*(clip.Count-1))); // Dive frame 00 is the full bearing arch.
            RhinoFieldFx.Fit(layers[i],ArchWidth*scale,ArchHeight*scale);
            layers[i].sortingOrder = order-1;
            return true;
        }
    }
}
