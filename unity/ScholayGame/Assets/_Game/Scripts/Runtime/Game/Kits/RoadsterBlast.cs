using UnityEngine;

namespace ScholayGame
{
    // The 老爷车 blowing up (RhinoRideArt.Explode): a PixelLab clip that starts where the break-apart ends, played once
    // where the car stood (and the 酸液飞弹车, twice, one after the other), at the 老爷车's own pixel size and depth scale, then gone. Each LAN peer plays its own from the
    // blast event (RhinoMachines.DrawExplosion); the damage is the host's (RhinoMachines.Explode).
    internal sealed class RoadsterBlast : MonoBehaviour
    {
        const float Fps = 12f;
        Sprite[] frames;
        SpriteRenderer sr;
        float birth;
        int first;

        /// False without the art: the caller draws the old blast instead.
        internal static bool Play(Vector2 point, float facing, float delay = 0f, int first = 0)
        {
            if (!RhinoRideArt.Has(0, RhinoRideArt.Explode)) return false;
            var clip = RhinoRideArt.Frames(0, RhinoRideArt.Explode);
            if (clip == null || clip.Length == 0) return false;
            var go = new GameObject("老爷车爆炸");
            var blast = go.AddComponent<RoadsterBlast>();
            blast.frames = clip;
            blast.birth = Time.time + delay - first / Fps;
            blast.first = first;
            blast.sr = go.AddComponent<SpriteRenderer>();
            blast.sr.sprite = clip[first];
            blast.sr.enabled = delay <= 0f;
            blast.sr.sortingOrder = Floor.Order(point.y) + 13;
            float scale = DepthBody.Scale(point.y);
            go.transform.position = Floor.Point(point.x, point.y, 0f);
            go.transform.localScale = new Vector3(facing < 0f ? -scale : scale, scale, 1f);
            return true;
        }

        void LateUpdate()
        {
            int frame = Mathf.FloorToInt((Time.time - birth) * Fps);
            if (frame < first) return;   // not begun yet (delay)
            sr.enabled = true;
            if (frame >= frames.Length) { Destroy(gameObject); return; }
            sr.sprite = frames[frame];
        }
    }
}
