using UnityEngine;

namespace ScholayGame
{
    internal sealed class VehicleDetonationPreview : MonoBehaviour
    {
        static readonly VehicleDetonationPreview[] Views = new VehicleDetonationPreview[5];
        static readonly Color Gold = new Color32(255, 192, 80, 250);
        static readonly Color Acid = new Color32(193, 229, 103, 250);
        LineRenderer path, arrow;
        SpriteRenderer cursor, blast;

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
            path = Line("行驶方向", 2, .025f, false);
            arrow = Line("前进箭头", 3, .045f, false);
        }

        LineRenderer Line(string label, int count, float width, bool loop)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(transform, false);
            var line = obj.AddComponent<LineRenderer>();
            line.sharedMaterial = cursor.sharedMaterial;
            line.useWorldSpace = true;
            line.loop = loop;
            line.widthMultiplier = width;
            line.numCornerVertices = 2;
            line.positionCount = count;
            return line;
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
            path.startColor = new Color(color.r, color.g, color.b, .22f);
            path.endColor = new Color(color.r, color.g, color.b, .70f);
            path.SetPosition(0, from);
            path.SetPosition(1, to);
            Vector3 direction = delta / distance;
            Vector3 side = new Vector3(-direction.y, direction.x, 0f);
            float markerSize = Mathf.Min(.18f, distance * .22f);
            Vector3 tip = from + delta * Mathf.Lerp(.35f, .82f, Mathf.Repeat(Time.time * .9f, 1f));
            Vector3 basePoint = tip - direction * markerSize;
            arrow.startColor = arrow.endColor = color;
            arrow.SetPosition(0, basePoint + side * (markerSize * .6f));
            arrow.SetPosition(1, tip);
            arrow.SetPosition(2, basePoint - side * (markerSize * .6f));
        }
    }
}
