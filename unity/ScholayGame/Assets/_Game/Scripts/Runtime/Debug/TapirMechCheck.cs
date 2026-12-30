#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    /// 食梦貘's own moves (Enemy.TapirMech.cs).
    internal sealed class TapirMechCheck : BossCheck
    {
        protected override string Prefix => "tapirmech";
        Enemy.TapirKit Kit => boss.Kit<Enemy.TapirKit>();
        protected override void Ready() { Kit.Dreamt(); Kit.Slept(); Kit.ForceFeint = false; Kit.ForceGap = .6f; }
        protected override string Now => $"kept {Kit?.Kept}, ghosts {Kit?.Ghosts}, bolts {Kit?.Bolts}";
        void Awaken(float hold = 60f) { Enemy.AiPaused = false; boss.HoldAttacksOf(hold); }
        bool Mirrored => Camera.main.projectionMatrix.m00 < 0f;
        int Leftovers => Left("Dream ribbon") + Left("Dream bubble") + Left("The hero in the dream") + Left("The dreamer's outline") + Left("Bad dream") + Left("Dream at its nose") + Left("Nightmare") + Left("Room dims");
        /// Nothing else from it: the end of a move would let the next one come.
        IEnumerator Quiet() { yield return Until(() => Idle, 3f); boss.HoldAttacksOf(60f); }
        /// The hero spends the recording: a blow now and then, a step in between; or only walks.
        IEnumerator Spend(bool blows)
        {
            for (float t = 0f, next = .5f; t < 9f && Kit.Recording; t += Time.deltaTime)
            {
                if (blows && t >= next) { next += .8f; p.autoFirePress = true; }
                yield return null;
            }
        }

        protected override IEnumerator Checks()
        {
            // ---- 录梦 and 回放: one stretch (before the nightmare)
            int[] hurt = new int[3], deeds = new int[3];
            for (int i = 0; i < 3; i++)
            {   // blows, and stays there; blows, and goes away; no blow at all
                level.ClearEnemies(); yield return null;
                p.Teleport(Centre - 5f, Mid, 1f); p.Heal(); boss = level.SpawnBoss(Centre, Mid, Prefix); boss.maxHp = boss.hp = 1000000; Kit.ForceFeint = false; Kit.ForceGap = .5f; yield return null; yield return null; Awaken();
                Do("record"); yield return Until(() => Kit.Recording, 3f); yield return Quiet(); yield return Spend(i < 2);
                deeds[i] = Kit.Deeds; int kept = Kit.Kept;
                if (i == 0) { p.Teleport(p.X + 1.6f, p.Depth, -1f); } else if (i == 1) p.Teleport(Centre + 6f, Enemy.LaneCentre(0), -1f);
                int was = p.HitsTaken; yield return Until(() => Kit.Ghosts > 0, 5f); int out_ = Kit.Ghosts; yield return Quiet(); yield return Until(() => Kit.Ghosts == 0, 7f); yield return Wait(.4f); hurt[i] = p.HitsTaken - was;
                if (i == 0) Check(kept == 1 && out_ == 1 && deeds[0] >= 2 && hurt[0] > 0, $"录梦: {kept} kept with {deeds[0]} blows; 回放: {out_} of them, {hurt[0]} hits on one who stays where they struck");
            }
            Check(deeds[1] >= 2 && hurt[1] == 0 && deeds[2] == 0 && hurt[2] == 0, $"gone elsewhere: {hurt[1]} hits ({deeds[1]} blows); struck no blow: {hurt[2]} hits ({deeds[2]} blows)");
            Kit.ForceFeint = true; Do("record"); yield return Until(() => Kit.Recording, 3f); yield return Quiet(); yield return Spend(true); yield return Wait(.2f); int had = Kit.Kept; yield return Wait(2.4f);
            Check(had == 1 && Kit.Kept == 0 && Kit.Ghosts == 0 && boss.LastBossMove != "play", $"a recording that comes to nothing: {had} kept, then {Kit.Kept}, last move {boss.LastBossMove}");

            // ---- 催眠波, 机械爪
            int[] wave = new int[3];
            for (int i = 0; i < 3; i++)
            {   // on a line it takes; on the clear one; a jump
                yield return Fresh(-6f, Mid); level.ClearEnemies(); yield return null; boss = level.SpawnBoss(Centre, Mid, Prefix); boss.maxHp = boss.hp = 1000000; yield return null; yield return null; Awaken();
                Do("wave"); yield return null; int lane = i == 1 ? Kit.DarkLane : (Kit.DarkLane + 1) % 3; p.Teleport(Centre - 6f, Enemy.LaneCentre(lane), 1f);
                int was = p.HitsTaken; yield return Until(() => boss.State == EnemyState.Strike, 3f);
                if (i == 2) { yield return Until(() => Kit.Coming(p.X, p.Depth, out float t, out _) && t < .3f, 2f); p.autoJumpPress = true; }
                yield return Over(); yield return Wait(1f); wave[i] = p.HitsTaken - was;
            }
            Check(wave[0] == 1 && wave[1] == 0, $"催眠波: on its line {wave[0]}, on the clear one {wave[1]}, a jump {wave[2]}");
            yield return Fresh(-8f, Mid); Awaken(); int h0 = p.HitsTaken; Do("claw"); yield return Over(); int stood = p.HitsTaken - h0;
            yield return Fresh(-4f, Mid); Awaken(); h0 = p.HitsTaken; Do("claw"); yield return Wait(.75f); p.Teleport(p.X, p.Depth > 3f ? .4f : 5.4f, 1f); yield return Over();
            Check(stood == 1 && p.HitsTaken == h0, $"机械爪: one who stands 8 away {stood}, stepped aside {p.HitsTaken - h0}");

            // ---- 噩梦 at half health: turned over and back, the panels not
            level.ClearEnemies(); yield return null; p.Teleport(Centre - 4f, Mid, 1f); p.Heal(); boss = level.SpawnBoss(Centre, Mid, Prefix); boss.maxHp = boss.hp = 1000000; yield return null; yield return null; Awaken();
            var panels = FindFirstObjectByType<HudFit>().transform; boss.hp = (int)(boss.maxHp * .49f); yield return Until(() => Kit.Dreaming, 4f);
            yield return Until(() => Mirrored, 1f); yield return null; bool over_ = Mirrored, read = panels.localScale.x < 0f; float slow = GameAudio.Drawl; int hp = boss.hp; Blow(5000); bool safe = boss.hp == hp; h0 = p.HitsTaken; int most = 0;
            float from = Time.time; while (Kit.Dreaming && Time.time - from < 8f) { most = Mathf.Max(most, Kit.Bolts); yield return null; }
            float dreamt = Time.time - from; yield return Wait(.3f);
            Check(over_ && read && slow < .8f && safe && !Mirrored && panels.localScale.x > 0f && GameAudio.Drawl == 1f && most >= 6 && p.HitsTaken > h0, $"噩梦 {dreamt:0.0} s: turned over ({over_}), the panels readable ({read}), sounds ×{slow:0.00}, unhurt ({safe}), up to {most} at once, {p.HitsTaken - h0} hits on one who stands; back ({!Mirrored})");
            yield return Over();
            // two stretches from now on
            Kit.ForceFeint = false; Kit.ForceGap = .4f; Do("record"); yield return Until(() => Kit.Recording, 3f); yield return Quiet(); yield return Spend(true); int two = Kit.Kept; yield return Until(() => Kit.Ghosts > 0, 5f); int both = Kit.Ghosts; yield return Until(() => Kit.Ghosts == 0, 7f);
            Check(two == 2 && both == 2, $"after it: {two} stretches kept, {both} play at once"); yield return Over();

            // ---- 真睡
            int[] rung = new int[2]; bool lay = false; float taken = 0f, slept = 0f;
            for (int i = 0; i < 2; i++)
            {
                level.ClearEnemies(); yield return null; p.Teleport(Centre - 2.6f, Mid, 1f); p.Heal(); boss = level.SpawnBoss(Centre, Mid, Prefix); boss.maxHp = boss.hp = 1000000; yield return null; yield return null; Kit.Dreamt(); Awaken();
                boss.hp = (int)(boss.maxHp * .29f); yield return Until(() => Kit.Fallen, 3f); from = Time.time; yield return Wait(1f);
                if (i == 0) { lay = boss.GetComponent<LayeredCharacterView>().clip.id == "tapirmech-doze"; taken = boss.Stats.Get(Stat.DamageTaken); }
                else for (int n = 0; n < 12; n++) { Blow(8000); yield return Wait(.1f); }
                yield return Until(() => !Kit.Fallen, 5f); if (i == 0) slept = Time.time - from; yield return Over(); rung[i] = Kit.Rung;
            }
            Check(lay && taken > 1.4f && slept is > 3f and < 4.2f && rung[0] == Enemy.TapirKit.RingLeast && rung[1] > rung[0] + 4, $"真睡 {slept:0.0} s (×{taken:0.00}); left alone {rung[0]} dreams come back, beaten {rung[1]}");

            // ---- beaten with everything out
            Do("record"); yield return Until(() => Kit.Recording, 3f); Do("wave"); yield return Until(() => boss.State == EnemyState.Strike, 3f); yield return Wait(.2f);
            boss.hp = 1; Blow(9999); yield return Wait(2.5f);
            Check(Leftovers == 0 && Hazard.All.Count == 0 && !Mirrored && GameAudio.Drawl == 1f, $"beaten: {Leftovers} pictures, {Hazard.All.Count} places left");
        }

        protected override void Play(CampaignBot bot)
        {   // it steps off the line of whatever comes at it
            if (!Kit.Coming(p.X, p.Depth, out float t, out float side) || t > .75f) return;
            float to = p.Depth + side; if (to < DepthBody.MinDepth + .2f || to > DepthBody.MaxDepth - .2f) side = -side;
            p.autoMove = new Vector2(p.autoMove.x, side);
        }

        protected override IEnumerator Moves()
        {
            Awaken(999f);
            IEnumerator Again() { yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f); }
            IEnumerator Fight() { for (float t = 0f, next = .3f; t < 9f && Kit.Recording; t += Time.deltaTime) { if (t >= next) { next += .75f; p.autoFirePress = true; } p.autoMove = t % 1.5f > .8f ? new Vector2(t % 3f > 1.5f ? 1f : -1f, 0f) : Vector2.zero; yield return null; } p.autoMove = Vector2.zero; }
            void New(float share) { level.ClearEnemies(); boss = level.SpawnBoss(Centre + 2f, Mid, Prefix); boss.maxHp = 1000000; boss.hp = (int)(boss.maxHp * share); p.Teleport(Centre - 4f, Mid, 1f); level.SnapCamera(); }
            New(1f); yield return null; Awaken(999f); Kit.ForceFeint = false; Kit.ForceGap = .8f; yield return Wait(.5f);
            Say("录梦：身上套着紫带子，这三秒打的都记下来；回放：梦中的你照着打回来");
            Do("record"); yield return Until(() => Kit.Recording, 4f); yield return Quiet(); yield return Fight(); yield return Until(() => Kit.Ghosts > 0, 5f); boss.HoldAttacksOf(60f); yield return Go(p.X + 1f, Enemy.LaneCentre(0), 1f); yield return Until(() => Kit.Ghosts == 0, 7f); yield return Again();
            Say("录了不放：泡泡自己飘走");
            Kit.ForceFeint = true; p.Teleport(Centre - 4f, Mid, 1f); Do("record"); yield return Until(() => Kit.Recording, 4f); yield return Quiet(); yield return Fight(); yield return Wait(2f); yield return Again();
            Say("催眠波：前面三条线中两条，换到空的那条");
            p.Teleport(Centre - 5f, Mid, 1f); boss.Teleport(Centre + 3f, Mid); level.SnapCamera(); Do("wave"); yield return Wait(.45f); yield return Go(p.X, Enemy.LaneCentre(Kit.DarkLane), .8f); yield return Again();
            Say("站着不动：它过来一爪");
            p.Teleport(Centre - 4f, Mid, 1f); yield return Wait(1.2f); Do("claw"); yield return Wait(.72f); yield return Go(p.X - 3f, p.Depth, .7f); yield return Again();
            Say("血过半：噩梦，画面翻过来，声音变慢，噩梦从两边来");
            New(.49f); yield return null; Awaken(999f); yield return Until(() => Kit.Dreaming, 4f);
            while (Kit.Dreaming) { bool come = Kit.Coming(p.X, p.Depth, out float t, out float side) && t < .8f; if (come && (p.Depth + side < .3f || p.Depth + side > 5.7f)) side = -side; p.autoMove = new Vector2(0f, come ? side : 0f); yield return null; }
            p.autoMove = Vector2.zero; yield return Again();
            Say("之后一次录两段，两个一起放");
            Kit.ForceFeint = false; Kit.ForceGap = .8f; Do("record"); yield return Until(() => Kit.Recording, 4f); yield return Quiet(); yield return Fight(); yield return Until(() => Kit.Ghosts > 0, 5f); boss.HoldAttacksOf(60f); yield return Go(p.X, Enemy.LaneCentre(2), .9f); yield return Until(() => Kit.Ghosts == 0, 7f); yield return Again();
            Say("真睡：打得越多，泡泡越大，醒来还回来的也越多");
            New(1f); yield return null; yield return null; Kit.Dreamt(); boss.hp = 290000; Awaken(999f); yield return Until(() => Kit.Fallen, 3f); yield return Go(boss.X - 2.4f, Mid, .8f); p.Teleport(p.X, p.Depth, 1f); yield return Beat(2.4f, 9000, () => !Kit.Fallen);
            yield return Go(p.X - 4f, p.Depth, 1.1f); while (Kit.Bolts > 0) { bool come = Kit.Coming(p.X, p.Depth, out float t, out float side) && t < .7f; p.autoMove = new Vector2(0f, come ? side : 0f); yield return null; }
            p.autoMove = Vector2.zero; yield return Again(); yield return Wait(.8f);
        }
    }
}
#endif
