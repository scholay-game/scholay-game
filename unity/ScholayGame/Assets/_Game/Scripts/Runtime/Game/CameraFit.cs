using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Keeps the whole 1920x1080 reference view on screen at any window size.
    /// At or above the reference resolution the Pixel Perfect Camera stays in charge (crisp 1:1 or integer zoom).
    /// Below it (a small editor Game view, a laptop window, a phone) the Pixel Perfect Camera can't zoom out,
    /// so it would crop the room; then we switch it off and fit the reference view into the window instead.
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
            if (Screen.width == lastW && Screen.height == lastH) return;
            lastW = Screen.width; lastH = Screen.height;
            bool small = Screen.width < RefW || Screen.height < RefH;
            if (ppc) ppc.enabled = !small;
            if (!small) return;
            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            // show at least the full reference width and height
            cam.orthographicSize = Mathf.Max(RefH / 2f / Ppu, RefW / 2f / Ppu / aspect);
            cam.rect = new Rect(0, 0, 1, 1);
        }
    }
}
