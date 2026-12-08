using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Frames the 1920x1080 reference view (19.2 x 10.8 world units) to fill the window at any size and shape.
    /// The view never shows more than the reference frame: the rooms, the camera follow (LevelDirector.CameraTarget) and
    /// the painted backdrops are all laid out for exactly that frame, so anything outside it is blank. A window wider than
    /// 16:9 crops a little top and bottom, a narrower one a little at the sides.
    /// The Pixel Perfect Camera stays off: its integer zoom shows more than the frame at sizes between the multiples of
    /// 1080p (2560x1440 showed 25.6 x 14.4 units, blank all around the room; seen 2026-12-04).
    [RequireComponent(typeof(Camera))]
    public class CameraFit : MonoBehaviour
    {
        const float RefW = 1920f, RefH = 1080f, Ppu = 100f;
        Camera cam;
        PixelPerfectCamera ppc;
        int lastW, lastH;

        void Awake()
        {
            cam = GetComponent<Camera>();
            ppc = GetComponent<PixelPerfectCamera>();
            // batch-mode playtests render screenshots at 1920x1080 off screen; the (tiny) batch "screen" must not reframe them
            if (Application.isBatchMode) enabled = false;
        }

        void LateUpdate()
        {
            if (ppc && ppc.enabled) ppc.enabled = false;
            if (Screen.width == lastW && Screen.height == lastH) return;
            lastW = Screen.width; lastH = Screen.height;
            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            // fill the window from inside the reference frame (cover, never contain)
            cam.orthographicSize = Mathf.Min(RefH / 2f / Ppu, RefW / 2f / Ppu / aspect);
            cam.rect = new Rect(0, 0, 1, 1);
        }
    }
}
