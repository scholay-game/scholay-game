using UnityEngine.UI;

namespace ScholayGame
{
    public sealed partial class LanMenu
    {
        /// 设置 → 辅助, the third row (GameSettings.PlayRecords): one switch and one sentence.
        Selectable RecordsRow()
        {
            Label(panel, "游玩记录", 26, Cream, 330, 508, 180, 56);
            var row = Switch("Play records", 780, 511, GameSettings.PlayRecords, () => { GameSettings.PlayRecords = !GameSettings.PlayRecords; Draw(); });
            Label(panel, "记下每局的房间、招式、掉帧，包括聊天，在办公室时自动交给我们改游戏", 18, Muted, 330, 554, 720, 34).alignment = UnityEngine.TextAnchor.MiddleLeft;
            return row;
        }
    }
}
