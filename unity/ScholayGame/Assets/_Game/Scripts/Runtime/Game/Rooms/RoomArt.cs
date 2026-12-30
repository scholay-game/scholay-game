using UnityEngine;

namespace ScholayGame
{
    /// The rooms' drawn things (第 7 阶段房间线): one scale for all of them, the stall's (GearField.PropScale, so they sit
    /// in one layer with it), smaller toward the wall like the heroes and sorted by depth like them. Each picture stands
    /// on its bottom edge.
    internal static class RoomArt
    {
        /// World width of picture `id` at `depth`.
        internal static float Width(string id, float depth)
        {
            var sp = GameSprites.Get(id);
            return (sp ? sp.rect.width : 60f) * GearField.PropScale * DepthBody.Scale(depth);
        }

        /// World height of picture `id` at `depth`.
        internal static float Height(string id, float depth)
        {
            var sp = GameSprites.Get(id);
            return (sp ? sp.rect.height : 60f) * GearField.PropScale * DepthBody.Scale(depth);
        }

        /// The chest's lock box in this chapter's colours, its eye lit or dark (the school's where a chapter has none yet).
        internal static string Lock(bool lit)
        {
            string on = lit ? "-on" : "", own = $"room-c{CampaignState.Current.chapter}-lock{on}";
            return GameSprites.Get(own) ? own : "room-c1-receiver" + on;
        }

        /// The heroes' sort order at `depth` (nearer the camera draws over).
        internal static int Order(float depth) => DepthBody.Order(depth);

        /// Picture `id` standing at (x, depth), sorted with the heroes there (plus `orderBonus`).
        internal static SpriteRenderer Stand(Transform parent, string name, string id, float x, float depth, int orderBonus = 0)
        {
            float w = Width(id, depth);
            var sr = WorldUtil.Rect(parent, name, Vector3.zero, new Vector2(w, w), Color.white, Order(depth) + orderBonus);
            sr.transform.position = new Vector3(x, DepthBody.ScreenY(depth), 0f);
            if (!GameSprites.Use(sr, id, w)) sr.color = new Color(1f, 1f, 1f, .5f);   // a missing picture shows as a pale box
            return sr;
        }

        /// The same thing in another of its pictures (lever up or down, lamp off or on …), at the same scale.
        internal static void Show(SpriteRenderer sr, string id, float depth)
        {
            if (sr) GameSprites.Use(sr, id, Width(id, depth));
        }
    }
}
