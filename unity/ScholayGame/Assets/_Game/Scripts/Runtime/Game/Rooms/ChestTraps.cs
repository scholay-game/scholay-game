namespace ScholayGame
{
    /// 机关房的四种 (第 7 阶段 7e；房间线问题 2、3 的建议，主创定之前照默认做): 激光走廊、旋转台、电鳗池、散热风道，一章一种。
    public enum TrapKind { Lasers, Turntable, Eels, Wind }

    internal static class ChestTraps
    {
        /// Each chapter's 机关房 (问题 2): 1 激光走廊, 2 旋转台, 3 电鳗池, 4 散热风道, 5 激光（会堂安保）, 6 旋转台（祭坛）.
        internal static TrapKind For(int chapter) => chapter switch
        {
            2 or 6 => TrapKind.Turntable,
            3 => TrapKind.Eels,
            4 => TrapKind.Wind,
            _ => TrapKind.Lasers,
        };

        /// Checks and the developer panel: every 机关房 is this kind while set.
        internal static TrapKind? DevKind;
        internal static TrapKind Of(int chapter) => DevKind ?? For(chapter);

        internal static string Name(TrapKind k) => k switch
        {
            TrapKind.Lasers => "激光走廊",
            TrapKind.Turntable => "旋转台",
            TrapKind.Eels => "电鳗池",
            _ => "散热风道",
        };

        /// What a hit costs (share of the hero's health, never the last point), what a step on the hot grate costs, and how
        /// long a hero is spared after a hit (one hit per zap, per beam, per fence). Tuning.Build: rooms.trap.*.
        internal static float Hit = .10f, Burn = .05f, Grace = 1f, BurnEvery = .6f;
    }
}
