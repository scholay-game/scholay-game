using UnityEngine;

namespace ScholayGame
{
    /// 示波器升级 (策划稿第一百三十六、一百三十九段): three levels, each one more thing the scope can do. 1 加长天线: it sees two
    /// rooms out from the cleared ones (outlines only). 2 换显像管: the rooms within two steps show their type, and the boss
    /// room shows from the chapter's start. 3 加预警灯: the rooms where the chapter's trigger
    /// waits (第 1 章: the fire alarms) are marked from the chapter's start (主创 12-22 「按这版做」; before that it warned of a
    /// change that waited for the next fight, and nothing waits any more). Bought from the old meerkat chief at camp with 肖莱币 and kept for good (camp.json, this
    /// machine's); nothing in a run adds to it (主创 12-22). In co-op every machine draws by its own level;
    /// nothing the host decides changes.
    public static class ScopeUpgrade
    {
        public const int Max = 3;

        /// What camp bought, on this machine (camp.json, CampSave).
        public static int Bought
        {
            get => CampSave.Current.scopeLevel;
            set { CampSave.Current.scopeLevel = Mathf.Clamp(value, 0, Max); CampSave.Save(); }
        }

        /// The level the scope works at now: what camp bought.
        public static int Level => Bought;

        /// What the chief asks for the next level, in 肖莱币 (tuning scope.price1-3; first version, priced against the camp
        /// levels' 100-500 and 6 / 15 / 30 a chapter / lord / first kill, 肖莱币推演).
        public static int Price1 = 80, Price2 = 160, Price3 = 240;
        public static int PriceOf(int level) => level switch { 1 => Price1, 2 => Price2, 3 => Price3, _ => 0 };

        /// How far out from a cleared room the map shows (1: the rooms its doors lead to; 2 from level 1).
        public static int Reach => Level >= 1 ? 2 : 1;
        /// The rooms the map shows also show their type (level 2), and the boss room from the chapter's start.
        public static bool TypesAhead => Level >= 2;
        /// The rooms where the chapter's trigger waits are marked from the chapter's start (level 3).
        public static bool MarksTriggers => Level >= 3;
    }
}
