using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Rises with ease-out and fades; positioned from world space every frame.
    public class FloatingNumber : MonoBehaviour
    {
        Vector3 world;
        float age, vy = 2.4f;
        const float Life = 0.75f;
        Text text;
        CanvasGroup group;   // an icon with its number fades whole (DamageNumbers.Icon)
        RectTransform rt, canvasRt;
        Canvas canvas;

        public void Init(Vector3 worldPos)
        {
            world = worldPos;
            text = GetComponent<Text>();
            group = GetComponent<CanvasGroup>();
            rt = (RectTransform)transform;
            canvas = GetComponentInParent<Canvas>();
            canvasRt = (RectTransform)canvas.transform;
            Place();
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= Life) { Destroy(gameObject); return; }
            world.y += vy * Time.deltaTime;
            vy *= Mathf.Pow(0.03f, Time.deltaTime);
            float a = Mathf.Clamp01((Life - age) * 4f);
            if (group) group.alpha = a;
            else { var c = text.color; c.a = a; text.color = c; }
            float pop = age < 0.08f ? 1.4f - age * 5f : 1f;
            transform.localScale = Vector3.one * pop;
            Place();
        }

        void Place()
        {
            var cam = canvas.worldCamera ? canvas.worldCamera : Camera.main;
            if (!cam) return;
            var sp = cam.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, sp, canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam, out var lp);
            rt.anchoredPosition = lp;
        }
    }
}
