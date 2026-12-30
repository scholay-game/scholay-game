using UnityEngine;

namespace ScholayGame
{
    // 肖莱罗盘 in the 装备 page (第 4 阶段): the right half switches between the backpack and the compass, so taking a piece
    // off on the left shows at once how far each corner reaches and what of it the learned moves hold. The corners carry
    // the route codes; the main route has the dot. Below: each attribute as its icon and number.
    public sealed partial class LanMenu
    {
        bool gearCompass;   // the 装备 page's right half shows the compass instead of the backpack

        void DrawCompass(float x, float y, float width, float height)
        {
            var level = GearLevel;
            var player = level ? level.Player : null;
            var bag = LocalGear;
            if (!player || bag == null || player.Def == null) return;
            string hero = player.Def.id;
            var growth = player.RunGrowth;
            int main = SkillLoadout.OpenRoute(hero);
            var attrs = bag.Attrs();
            float size = Mathf.Min(width, height - 56);
            var rect = Box(panel, "肖莱罗盘", x + (width - size) / 2, y, size, size);
            rect.pivot = new Vector2(.5f, .5f);   // the compass draws around its centre
            rect.anchoredPosition += new Vector2(size / 2, -size / 2);
            var compass = ScholayCompass.Build(rect);
            compass.Set(attrs, growth?.order, main);
            CompassNames(rect, compass, hero, main, size, 15);
            float col = width / 3;
            // 主创 12-21: each attribute as its icon and its number; what the moves hold shows on the compass itself
            for (int a = 0; a < 3; a++)
            {
                float cx = x + a * col + col / 2;
                var stone = Picture(panel, GameSprites.Get(PromptArt.AttrIcons[a]), cx - 40, y + height - 44, 30, 30, Color.white);
                RuneGlow.On(stone, "compass", a, moves: false)?.Show(Mathf.Floor((float)attrs[a] + 1e-4f));   // 符石光效: the steady light only
                Label(panel, $"{attrs[a]:0}", 24, SkillOccupancy.Colors[a], cx - 4, y + height - 48, 70, 38, true);
            }
        }

        /// The six routes' names at their corners, the main route's in its colour.
        void CompassNames(RectTransform rect, ScholayCompass compass, string hero, int main, float size, int font)
        {
            for (int route = 0; route < RunSkillGrowth.Routes; route++)
            {
                string name = PracticeSkillBook.BranchName(hero, route);
                if (string.IsNullOrEmpty(name)) name = "—";
                const float w = 130, h = 24;
                var at = compass.NameAt(route, name.Length * font);
                // the code in its trunk's colour (Fa Fb green, Ua Ub gold, Ta Tb red); the main route has the dot (ScholayCompass)
                Label(rect, name, font, SkillOccupancy.Colors[route / 2],
                    size / 2 + at.x - w / 2, size / 2 - at.y - h / 2, w, h, route == main).alignment = TextAnchor.MiddleCenter;
            }
        }
    }
}
