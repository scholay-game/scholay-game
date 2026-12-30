// 巴克's 披挂腿 and 铁山靠 (主创 12-28: the ice-blue ring and the ice-blue arrow go): what a very heavy body does to a floor and to the air,
// in the same air-gust wisps, dust and stones as 牛犀犀's fists. Nothing glows, nothing is round.
// CLI: tools/unity exec ScholayGame.EditorTools.FxCastPrefabs.BuildBuck
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static partial class FxCastPrefabs
    {
        public static void BuildBuck() { Buck(); AssetDatabase.SaveAssets(); Debug.Log("[FxCast] buck prefabs built"); }

        /// Air with the floor's dust in it.
        static readonly Color Gust = new Color32(214, 184, 146, 255);

        static void Buck()
        {
            var dusty = Fade(DustPale, Dust, DustDark, .15f);
            const float floor = -.67f;   // the shoulder's is played .67 up
            // 披挂腿: played on the floor where the heel comes down. Most of it goes on ahead with the leg, a little comes back under him
            Blown("buck-heel", Gust, new[] { new Wisp(2, .75f, .26f, 6f, .3f, 1f, .95f, .02f), new Wisp(17, .7f, .04f, 5.6f, -.1f, 1f, .75f, .04f), new Wisp(13, -.8f, .16f, -3f, .2f, .9f, .6f, .05f) },
                At(Low("dust", 9, 13, .62f, 44, 18, dusty), .2f, 0f), At(Low("back", 3, 5, .46f, 46, 160, dusty), -.4f, 0f), At(Haze("haze", 3, 5, .6f, dusty), .3f, .2f),
                At(Grit(9, 15, 120, 70), .1f, 0f), At(Chunks("stones", 5, 9, 70, 50, 6.2f, 1.15f), .15f, 0f), At(Chunks("stones back", 1, 3, 50, 124, 4f, .9f, .02f), -.3f, 0f));
            // 铁山靠: played at the shoulder. A blunt lump of air shoved ahead, the dust the planted foot drives up, his wake along the floor
            Blown("buck-shoulder", Gust, new[] { new Wisp(7, .3f, .16f, 5f, 0f, 1f, 1f), new Wisp(2, .45f, -.18f, 6f, .1f, 1f, .85f, .02f), new Wisp(5, .3f, .46f, 4.4f, .7f, .85f, .65f, .04f), new Wisp(17, .5f, -.55f, 5f, -.1f, .9f, .6f, .04f) },
                At(Low("dust", 5, 8, .5f, 40, 12, dusty), -.2f, floor), At(Low("wake", 4, 6, .46f, 56, 166, dusty), -1.2f, floor), At(Haze("haze", 1, 3, .45f, dusty), -.6f, floor + .15f),
                At(Grit(6, 10, 70, 36), -.2f, floor), At(Chunks("stones", 2, 5, 50, 36, 5f, 1f), -.1f, floor), At(Chunks("heel", 1, 2, 50, 140, 3.2f, .8f, .02f), -1.1f, floor));
        }
    }
}
