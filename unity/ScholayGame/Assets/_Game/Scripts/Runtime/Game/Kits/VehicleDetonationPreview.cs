using UnityEngine;

namespace ScholayGame
{
    internal sealed class VehicleDetonationPreview : MonoBehaviour
    {
        static readonly VehicleDetonationPreview[] Views = new VehicleDetonationPreview[5];
        static readonly Color Gold = new Color32(255, 192, 80, 250);
        static readonly Color Acid = new Color32(193, 229, 103, 250);
        SpriteRenderer cursor, blast, path, arrow;

        internal static void Show(int seat, Vector2 vehicleXZ, Vector2 targetXZ, Vector2 blastRadii, bool bus)
        {
            int i = seat + 1;
            if ((uint)i >= Views.Length || blastRadii.x <= 0f || blastRadii.y <= 0f) return;
            var view = Views[i];
            if (!view)
                Views[i] = view = new GameObject("车辆落点 · " + seat).AddComponent<VehicleDetonationPreview>();
            view.gameObject.SetActive(true);
            view.Draw(vehicleXZ, targetXZ, blastRadii, bus);
        }

        internal static void Hide(int seat)
        {
            int i = seat + 1;
            if ((uint)i < Views.Length && Views[i]) Views[i].gameObject.SetActive(false);
        }

        void Awake()
        {
            var mark = new GameObject("鳗电准星");
            mark.transform.SetParent(transform, false);
            cursor = mark.AddComponent<SpriteRenderer>();
            cursor.sprite = SkillIconArt.Get("rhino-detonation-cursor");
            if (cursor.sprite)
                mark.transform.localScale = Vector3.one * (.43f / Mathf.Max(.001f, cursor.sprite.bounds.size.x));
            var area = new GameObject("爆炸范围");
            area.transform.SetParent(transform, false);
            blast = area.AddComponent<SpriteRenderer>();
            // the route and its moving arrowhead are painted (FloorDecals/path-strip, path-arrow); code lays and tints them
            path = Mark("行驶方向");
            arrow = Mark("前进箭头");
            arrow.sprite = FloorDecal.Strip("path-arrow");
        }

        SpriteRenderer Mark(string label)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(transform, false);
            return obj.AddComponent<SpriteRenderer>();
        }

        void Draw(Vector2 start, Vector2 target, Vector2 radii, bool bus)
        {
            Color color = bus ? Gold : Acid;
            // Render below actors throughout the blast footprint, above the floor artwork.
            int order = Floor.Order(target.y + radii.y) - 2;
            FloorDecal.Target(blast, target.x, target.y, radii.x, color, radii.y);
            blast.sortingOrder = order;

            Vector3 from = Floor.Point(start.x, start.y), to = Floor.Point(target.x, target.y);
            cursor.transform.position = to;
            cursor.sortingOrder = order + 3;
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            path.enabled = arrow.enabled = distance > .25f;
            if (!path.enabled) return;
            path.sortingOrder = arrow.sortingOrder = order + 2;
            path.color = new Color(color.r, color.g, color.b, .6f);
            FloorDecal.Lay(path, "path-strip", from, to, .14f);
            float markerSize = Mathf.Min(.36f, distance * .4f);
            float t = Mathf.Repeat(Time.time * .9f, 1f);
            arrow.color = new Color(color.r, color.g, color.b, Mathf.Min(1f, 4f * Mathf.Min(t, 1f - t) + .25f));   // fades at both ends of its run
            arrow.transform.position = from + delta * Mathf.Lerp(.35f, .82f, t);
            arrow.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            arrow.transform.localScale = Vector3.one * markerSize;
        }
    }
}
