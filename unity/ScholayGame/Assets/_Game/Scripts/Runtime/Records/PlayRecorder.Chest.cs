namespace ScholayGame
{
    /// 游玩记录: how a chapter went and what it earned (首领宝箱), for tuning the thresholds (economy.json perf.*).
    public sealed partial class PlayRecorder
    {
        /// `hero`'s 首领宝箱 comes down: the party's time and the hero's own count, each with what would have been enough.
        internal static void Chest(string hero, ChapterRun r, int seat, float blowsAllowed, float fastSeconds) => Safe(() =>
        {
            if (!On || !self.host) return;
            RecordFile.Write(self.path, self.Event("chest", hero).Add("ch", r.chapter).Add("colour", r.colour[seat] >= 3 ? "orange" : "purple")
                .Add("time", r.seconds).Add("par", fastSeconds).Add("way", r.rooms).Add("blows", r.blows[seat]).Add("blowsPar", blowsAllowed)
                .Add("downs", r.downs[seat]).Add("helps", r.helps[seat]).Add("dealt", (long)r.dealt[seat]).End());
        });

        /// The crates of rooms nobody fought that came along for `hero`.
        internal static void Brought(string hero, int crates) => Safe(() =>
        {
            if (On && self.host) RecordFile.Write(self.path, self.Event("brought", hero).Add("n", crates).End());
        });
    }
}
