using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// The party has fallen (the lead, 12-18: no words in play): instead of a banner the screen darkens, with the hurt
    /// sound, while the claw takes them home. Its own overlay canvas under the HUD; gone with the scene.
    internal sealed class FallVeil : MonoBehaviour
    {
        Image veil;
        float age;

        internal static void Show(Transform parent)
        {
            if (parent.GetComponentInChildren<FallVeil>()) return;
            var go = new GameObject("Fall veil", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -10;   // under the HUD's own canvas
            var v = go.AddComponent<FallVeil>();
            var img = new GameObject("dark", typeof(RectTransform)).AddComponent<Image>();
            img.transform.SetParent(go.transform, false);
            var rt = img.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            img.color = new Color(0f, 0f, 0f, 0f);
            img.raycastTarget = false;
            v.veil = img;
            GameAudio.Play(GameAudio.Cue.Hurt);
        }

        void Update()
        {
            age += Time.unscaledDeltaTime;
            veil.color = new Color(0f, 0f, 0f, .6f * Mathf.SmoothStep(0f, 1f, age / 1.2f));
        }
    }
}
