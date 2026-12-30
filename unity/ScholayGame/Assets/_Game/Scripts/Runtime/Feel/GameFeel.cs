using UnityEngine;

namespace ScholayGame
{
    /// Global hit-feel services: edge blur and camera shake. Hits never freeze the game; ordinary hits are carried by the
    /// flash, sparks, shake and damage numbers, and only a few big moments soften the edges of the picture (see Blur).
    public class GameFeel : MonoBehaviour
    {
        static GameFeel inst;
        float shakeAmount, shakeUntil, shakeDuration;
        Transform cam;
        Vector3 camBase;

        static GameFeel I
        {
            get
            {
                if (inst) return inst;
                inst = new GameObject("GameFeel").AddComponent<GameFeel>();
                return inst;
            }
        }

        /// Strength of the hit blur (0 = off, 1 = default), and how long it takes to clear.
        public static float BlurStrength = 1f, BlurSeconds = 0.16f;
        public static int Blurs { get; private set; }
        public static float BlurWeight => inst ? inst.blurWeight : 0f;
        float blurWeight;
        float blurUntil, blurDur, blurPeak;

        /// Edge blur for the few big moments only (a transformation, a ground slam, an explosion, a boss breaking or
        /// dying, the player going down). `seconds` is the weight of the moment, about 0.06 to 0.3.
        public static void Blur(float seconds)
        {
            if (seconds <= 0 || BlurStrength <= 0) return;
            var g = I;
            float peak = Mathf.Clamp01(0.45f + seconds * 4.5f);
            float left = g.blurUntil - Time.unscaledTime;
            if (left > 0 && g.blurPeak * (left / g.blurDur) > peak) return;   // a stronger blur is still clearing
            g.EnsureBlur();
            g.blurPeak = peak; g.blurDur = BlurSeconds + seconds * 0.6f; g.blurUntil = Time.unscaledTime + g.blurDur;
            Blurs++;
        }

        Camera blurCam; RenderTexture blurRt; UnityEngine.UI.RawImage blurImage; Material blurMat;

        /// Edge blur: a second camera renders the frame small (which already softens it), a full-screen image shows that
        /// copy through a shader that blurs it a little more and fades it out toward the middle of the screen.
        void EnsureBlur()
        {
            if (blurImage)
            {   // the window has changed shape since (设置 · 画面): the small copy must have the same one
                int w = Mathf.Max(64, Screen.width / 5), h = Mathf.Max(36, Screen.height / 5);
                if (blurRt.width == w && blurRt.height == h) return;
                blurCam.targetTexture = null; blurRt.Release(); Destroy(blurRt);
                blurCam.targetTexture = blurRt = new RenderTexture(w, h, 24) { filterMode = FilterMode.Bilinear };
                blurImage.texture = blurRt;
                if (Camera.main) blurCam.orthographicSize = Camera.main.orthographicSize;
                return;
            }
            var main = Camera.main;
            var shader = Resources.Load<Shader>("EdgeBlur");
            if (!main || !shader) return;
            blurRt = new RenderTexture(Mathf.Max(64, Screen.width / 5), Mathf.Max(36, Screen.height / 5), 24) { filterMode = FilterMode.Bilinear };
            var cg = new GameObject("HitBlurCam");
            cg.transform.SetParent(main.transform, false);
            blurCam = cg.AddComponent<Camera>();
            blurCam.CopyFrom(main);
            blurCam.targetTexture = blurRt;
            blurCam.depth = main.depth - 1;
            blurCam.enabled = false;
            var canvasGo = new GameObject("HitBlurCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -50;   // over the world, under the HUD
            var ig = new GameObject("Blur", typeof(RectTransform));
            ig.transform.SetParent(canvasGo.transform, false);
            blurImage = ig.AddComponent<UnityEngine.UI.RawImage>();
            var rt = blurImage.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            blurImage.texture = blurRt;
            blurImage.material = blurMat = new Material(shader);
            blurImage.raycastTarget = false;
            blurImage.enabled = false;
        }

        /// A shake that comes from somewhere in the room (a boss's slam, a wall giving way): in the hands too, on every machine, fainter from afar.
        /// The motor has its own switch, apart from 震屏.
        public static void Quake(float x, float amount, float seconds)
        {
            Haptics.Quake(x, amount);
            Shake(amount, seconds);
        }

        public static void Shake(float amount, float seconds)
        {
            amount *= GraphicsSettings.ShakeScale;   // 设置 · 画面 · 震屏
            if (amount <= 0f) return;
            var g = I;
            if (Time.unscaledTime < g.shakeUntil && amount < g.shakeAmount) return;
            g.shakeAmount = amount;
            g.shakeDuration = seconds;
            g.shakeUntil = Time.unscaledTime + seconds;
        }

        void LateUpdate()
        {
            float bl = blurUntil - Time.unscaledTime;
            blurWeight = bl > 0 ? Mathf.Clamp01(blurPeak * (bl / blurDur) * BlurStrength) : 0f;
            if (blurImage)
            {
                bool on = blurWeight > 0.01f;
                if (blurCam.enabled != on) { blurCam.enabled = on; blurImage.enabled = on; }
                if (on) blurMat.SetFloat("_Strength", blurWeight);
            }

            if (!cam && Camera.main) { cam = Camera.main.transform; camBase = cam.localPosition; }
            if (!cam) return;
            float left = shakeUntil - Time.unscaledTime;
            if (left > 0)
            {
                float a = shakeAmount * (left / Mathf.Max(0.001f, shakeDuration));
                cam.localPosition = camBase + (Vector3)(Random.insideUnitCircle * a);
            }
            else cam.localPosition = camBase;
        }

        void OnDestroy()
        {
            if (blurRt) { if (blurCam) blurCam.targetTexture = null; blurRt.Release(); }
            if (inst == this) inst = null;
        }
    }
}
