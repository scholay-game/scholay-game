using UnityEngine;

namespace ScholayGame
{
    /// The fishing line: one thin thread from the rod's tip to the float or the fish, hanging by `slack` (0 = taut).
    internal sealed class FishLine : MonoBehaviour
    {
        const int Points = 14;
        static readonly Color Thread = new(.86f, .9f, .88f, .8f);
        LineRenderer line;

        internal static FishLine Make(Transform parent)
        {
            var go = new GameObject("Fishing line");
            go.transform.SetParent(parent);
            var made = go.AddComponent<FishLine>();
            made.line = go.AddComponent<LineRenderer>();
            made.line.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
            made.line.useWorldSpace = true;
            made.line.positionCount = Points;
            made.line.widthMultiplier = .018f;
            made.line.startColor = made.line.endColor = Thread;
            made.line.enabled = false;
            return made;
        }

        internal void Show(Vector3 tip, Vector3 end, float slack, int order)
        {
            line.enabled = true;
            line.sortingOrder = order;
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                var at = Vector3.Lerp(tip, end, t);
                at.y -= slack * 4f * t * (1f - t);
                at.z = 0f;
                line.SetPosition(i, at);
            }
        }

        internal void Hide() { if (line) line.enabled = false; }

        void OnDestroy() { if (line) Destroy(line.sharedMaterial); }
    }
}
