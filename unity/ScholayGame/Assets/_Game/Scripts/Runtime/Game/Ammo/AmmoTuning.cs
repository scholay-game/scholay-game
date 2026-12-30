namespace ScholayGame
{
    /// The first-pass numbers of the bullet affixes (3b), in the tuning file so they can be changed without code
    /// (主创 12-18: 数字都进调参，试玩再改). Registered in Tuning.Build under "ammo"; gear values (gear.json fx) may
    /// override them per hero once gear is wired in.
    public static class AmmoTuning
    {
        // 爆炸 (on a bullet, and on a K finisher that spent an 爆炸 round)
        public static float BlastRadius = 0.8f;
        public static float BlastRadiusPerLevel = 0.25f;
        public static float BlastDamage = 0.3f;          // of the bullet's damage
        public static float BlastDamagePerLevel = 0.1f;
        public static float MeleeBlastRadius = 0.9f;
        public static float MeleeBlastDamage = 0.35f;    // of the swing's damage
        // 分裂
        public static float SplitDamage = 0.35f;         // each of the two, of the bullet's damage
        public static float SplitDamagePerLevel = 0.1f;
        public static float SplitRange = 0.45f;          // of the bullet's range
        public static float SplitSpread = 1.4f;          // how fast they fan out across the depth lines
        // 追踪
        public static float HomingRange = 7f;
        public static float HomingTurn = 12f;            // depth-rate change per second
        public static float HomingTurnPerLevel = 6f;
        // 反弹
        public static float BounceRange = 5f;
        // 穿透 on a K finisher: the sword wave
        public static float WaveReach = 6f;
        public static float WaveSpeed = 14f;
        public static float WaveDamage = 0.6f;           // of the swing's damage
        // the trigger (主创 12-20): the k-th shot since the last time has the chance k × step × the levels added up
        public static float StepSingle = 0.02f;          // 雅美, 热烈
        public static float StepSpread = 0.04f;          // 牛犀犀, 巴克
        public static int RunShots = 6;                  // 雅美, 热烈: shots a trigger lasts, the one that triggered included
        // ...and × its own hit damage, each hero his own (主创 12-20: about +25% in all at a total level of 3). The levels
        // alone cannot do it: a burn stops at 5 stacks, and 牛犀犀's plain sparks already keep it there.
        public static float SpreadHitRhino = 1.8f;
        public static float SpreadHitGorilla = 1.4f;
        public static float SpreadHit(CharacterDef def) => def.ThrowsBall ? SpreadHitRhino : SpreadHitGorilla;
        public static int ChargeRolls = 3;               // a charged shot rolls this often
        public static float MergePerShot = 0.5f;         // charged in a run: each shot left after the first adds this × the level
        // charged single shot, cap
        public static float HeavyScale = 1.25f;
        public static int AliveCap = 160;
    }
}
