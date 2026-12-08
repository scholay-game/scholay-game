using UnityEngine;

namespace ScholayGame
{
    /// Co-op difficulty by party size (主创 2026-12-06): with two, three or four players online when a room begins, each
    /// wave of a normal or elite room fields more mobs and every enemy has more health, so a party does not find the
    /// campaign easier than one player does. A boss's poise meter grows with its health. Enemy attack does not change.
    /// One player (solo, or a co-op room with a single seat online) plays the unscaled game.
    ///
    ///   players   mobs added per wave   mob health   elite and boss health   boss poise
    ///      2               2               × 1.5             × 2                × 2
    ///      3               3               × 2.0             × 3                × 3
    ///      4               4               × 2.4             × 4                × 4
    ///
    /// Rewards do not grow with the crowd: a wave's mobs share what the solo wave pays (Share; since 2026-12-08 the solo
    /// wave itself pays for fewer mobs than it fields, LevelDirector.PaidWave1), so each player's 经费 and drops per room
    /// stay the solo amounts. Elites and bosses are as many as before and pay what they paid.
    /// The numbers are starting values, to be tuned from co-op playtests. Each is a tuning key (Tuning.cs coop2.* /
    /// coop3.* / coop4.*: developer panel 调参 › 小怪, 设计台 › 敌人) and is read when a room's enemies spawn.
    /// One static field per number, declared with its default, because the design desk reads the defaults from this file.
    public static class CoopScaling
    {
        public static int Mobs2 = 2, Mobs3 = 3, Mobs4 = 4;
        public static float MobHp2 = 1.5f, MobHp3 = 2f, MobHp4 = 2.4f;
        public static float EliteBossHp2 = 2f, EliteBossHp3 = 3f, EliteBossHp4 = 4f;
        public static float BossPoise2 = 2f, BossPoise3 = 3f, BossPoise4 = 4f;

        /// No wave fields more enemies than this, elites included (tuning key coop.waveCap). 12 since 主创 2026-12-08: with
        /// the one-player waves at 7 and 8 mobs, four players get all four mobs they add, so a party still meets at least
        /// the one-player wave's health per player without raising mob health further.
        public static int WaveCap = 12;
        /// The most WaveCap can be: LevelDirector lays out this many spawn spots per wave.
        public const int MaxWaveCap = 12;

        /// Mobs added to each wave of a normal or elite room.
        public static int MobsAdded(int players) => players switch { 2 => Mobs2, 3 => Mobs3, >= 4 => Mobs4, _ => 0 };

        /// Health multiplier of an enemy of this tier.
        public static float Health(EnemyTier tier, int players) => tier == EnemyTier.Mob
            ? players switch { 2 => MobHp2, 3 => MobHp3, >= 4 => MobHp4, _ => 1f }
            : players switch { 2 => EliteBossHp2, 3 => EliteBossHp3, >= 4 => EliteBossHp4, _ => 1f };

        /// Multiplier of a boss's poise meter. More players wear it down faster; this keeps the breaks as far apart.
        public static float BossPoise(int players) => players switch { 2 => BossPoise2, 3 => BossPoise3, >= 4 => BossPoise4, _ => 1f };

        /// Mobs in a wave that fields `solo` of them for one player, next to `others` enemies that are not mobs
        /// (an elite room's elites). Never fewer than the solo wave.
        public static int WaveMobs(int solo, int players, int others = 0) =>
            Mathf.Max(solo, Mathf.Min(solo + Mathf.Max(0, MobsAdded(players)), Mathf.Min(WaveCap, MaxWaveCap) - others));

        /// Mob `index` of a wave of `count` mobs takes its share of what the `solo` mobs of the one-player wave pay.
        /// The 经费 shares are whole numbers that add up to exactly the solo wave's; the drop worth is split evenly.
        public static void Share(Enemy mob, int solo, int count, int index)
        {
            if (!mob || count <= solo) return;
            long total = (long)mob.bounty * solo;
            mob.bounty = (int)(total * (index + 1) / count - total * index / count);
            mob.studyWorth *= solo / (float)count;
        }
    }
}
