using UnityEngine;

namespace ScholayGame
{
    /// 自录搓招 (主创 12-26): the eight quick slots' 搓招 as this player recorded them, per hero, kept on this machine between runs.
    /// A run's growth holds a copy, which is what the hero answers to and what a co-op host needs; Follow keeps the two alike.
    internal static class SlotCommands
    {
        static string Key(string hero) => "game.slot-commands.v1." + hero + "." + Hash128.Compute(LanProgress.DataPath);   // a test's data folder keeps its own

        /// The player's eight, or null while they never recorded one for this hero.
        internal static string[] Saved(string hero)
        {
            if (read.TryGetValue(hero, out var known)) return known;
            return read[hero] = Read(hero);
        }

        static readonly System.Collections.Generic.Dictionary<string, string[]> read = new();
        static string[] Read(string hero)
        {
            var parts = PlayerPrefs.GetString(Key(hero), "").Split(',');
            if (parts.Length != RunSkillGrowth.Keys) return null;
            for (int i = 0; i < parts.Length; i++)
                if (!SkillCommandCatalog.Legal(parts[i]) || System.Array.IndexOf(parts, parts[i]) != i) return null;
            return parts;
        }

        internal static void Save(string hero, string[] eight)
        {
            read[hero] = (string[])eight.Clone();
            if (KeyBinds.Trying) return;
            PlayerPrefs.SetString(Key(hero), string.Join(",", eight));
            PlayerPrefs.Save();
        }

        /// For the checks: what is on disk counts again.
        internal static void Reread() => read.Clear();

        internal static string[] All(string hero) => (string[])(Saved(hero) ?? SkillCommandCatalog.SlotDefaults).Clone();
        internal static string Of(string hero, int slot) => (Saved(hero) ?? SkillCommandCatalog.SlotDefaults)[slot];

        /// What a move off the row answers to with no run growth.
        internal static string OffRow(string hero, string own) => SkillCommandCatalog.OffRow(own, Saved(hero) ?? SkillCommandCatalog.SlotDefaults);

        /// Slot `slot` takes `motion`; a slot that had it takes this one's old. Returns that other slot, or -1.
        internal static int Put(string[] eight, int slot, string motion)
        {
            int other = System.Array.IndexOf(eight, motion);
            if (other == slot) return -1;
            if (other >= 0) eight[other] = eight[slot];
            eight[slot] = motion;
            return other;
        }

        /// The other slot whose 搓招 on the same button ends the way `motion` does (or the other way round), so that one of the two
        /// would swallow the other; -1 for none. The same 搓招 is no clash: the two slots trade.
        internal static int Clash(string[] eight, int slot, string motion)
        {
            for (int i = 0; i < eight.Length; i++)
                if (i != slot && eight[i] != motion && (eight[i].EndsWith(motion, System.StringComparison.Ordinal) || motion.EndsWith(eight[i], System.StringComparison.Ordinal))) return i;
            return -1;
        }

        static float nextFollow;
        /// A few times a second in a run: this player's own hero's growth takes the recorded ones. An older run's own choice, with
        /// nothing recorded yet, becomes the record.
        internal static void Follow(string hero, RunSkillGrowth growth, System.Func<int, string, bool> ask)
        {
            if (growth == null || growth.heroId != hero || Time.unscaledTime < nextFollow) return;
            nextFollow = Time.unscaledTime + .25f;
            var saved = Saved(hero);
            if (saved == null)
            {
                bool own = false;
                var eight = new string[RunSkillGrowth.Keys];
                for (int i = 0; i < eight.Length; i++) { eight[i] = growth.SlotCommand(i); own |= eight[i] != SkillCommandCatalog.SlotDefaults[i]; }
                if (own) Save(hero, eight);
                return;
            }
            // in order: a slot set right stays right, as no later one wants the same. A guest waits for the host between two.
            for (int i = 0; i < saved.Length; i++)
                if (growth.SlotCommand(i) != saved[i]) { ask(i, saved[i]); if (growth.SlotCommand(i) != saved[i]) return; }
        }
        internal static void FollowNow() => nextFollow = 0f;
    }
}
