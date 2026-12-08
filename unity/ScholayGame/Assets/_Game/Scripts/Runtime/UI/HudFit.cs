using UnityEngine;

namespace ScholayGame
{
    /// Keeps the world-space HUD (LevelDirector.BuildHud) inside the camera view. CameraFit crops the 1920x1080 frame to
    /// fill windows that are not 16:9, so a HUD of exactly that frame would lose its top and bottom (wide windows) or its
    /// sides (tall windows). The HUD is laid out in fixed 1920x1080 coordinates from its top-left corner (LevelHud), so it
    /// is shrunk uniformly until the whole frame fits the view, centred on the camera.
    [RequireComponent(typeof(RectTransform))]
    public class HudFit : MonoBehaviour
    {
        const float RefW = 1920f, RefH = 1080f;
        float lastSize, lastAspect;

        void LateUpdate()
        {
            var cam = Camera.main;
            if (!cam) return;
            if (Mathf.Approximately(cam.orthographicSize, lastSize) && Mathf.Approximately(cam.aspect, lastAspect)) return;
            lastSize = cam.orthographicSize; lastAspect = cam.aspect;
            float viewH = 2f * cam.orthographicSize, viewW = viewH * cam.aspect;   // world units
            float unitsPerPixel = Mathf.Min(viewW / RefW, viewH / RefH);
            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(RefW, RefH);
            rt.localScale = Vector3.one * unitsPerPixel;
        }
    }
}
