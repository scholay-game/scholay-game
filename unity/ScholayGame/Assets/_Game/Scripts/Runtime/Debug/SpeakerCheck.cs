#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 议长's own moves (Enemy.Speaker.cs).
    internal sealed class SpeakerCheck : BossCheck
    {
        protected override string Prefix => "speaker";
        Enemy.SpeakerKit Kit => boss.Kit<Enemy.SpeakerKit>();
        protected override void Ready() => Kit.Held(true, true);
        protected override string Now => $"{Kit?.Rule} {Kit?.RuleLeft:0.0}";

        void Awaken(float hold = 60f) { Enemy.AiPaused = false; boss.HoldAttacksOf(hold); }
        IEnumerator Rule(Enemy.SpeakerKit.House rule)
        {
            Kit.ForceRule = rule; Do("gavel");
            yield return Until(() => Kit.Rule == rule, 3f);
            if (rule != Enemy.SpeakerKit.House.Recess) { yield return Over(); boss.HoldAttacksOf(60f); }
        }
        /// The lane nothing is about to fall on where the hero stands, the nearest of them.
        int FreeLane()
        {
            int best = -1; float far = 99f;
            for (int lane = 0; lane < 3; lane++)
            {
                float d = Enemy.LaneCentre(lane);
                bool bad = Hazard.All.Any(h => h && h.Owner == boss && h.Warns(out var a, out _, out _) && Mathf.Abs(a.X - p.X) < a.HalfWidth + .5f && Mathf.Abs(a.Depth - d) < a.HalfDepth + .3f);
                if (!bad && Mathf.Abs(d - p.Depth) < far) { far = Mathf.Abs(d - p.Depth); best = lane; }
            }
            return best;
        }
        IEnumerator Impeach(bool follows)
        {
            while (Kit.Impeaching)
            {
                if (follows) { int lane = FreeLane(); if (lane >= 0) Walk(p.X, Enemy.LaneCentre(lane)); else p.autoMove = Vector2.zero; }
                yield return null;
            }
            p.autoMove = Vector2.zero;
        }

        protected override IEnumerator Checks()
        {
            // ---- 肃静
            yield return Fresh(-5f, Mid); Awaken();
            yield return Rule(Enemy.SpeakerKit.House.Silence);
            yield return Wait(.6f); int signs = Left("Speaker's sign"), was = p.HitsTaken;
            yield return Go(p.X - 2f, p.Depth, .8f); yield return Wait(.6f); int quiet = p.HitsTaken - was;
            p.autoJumpPress = true; yield return Wait(1.8f); int loud = p.HitsTaken - was - quiet;
            yield return Wait(1.2f); was = p.HitsTaken;
            p.autoJumpPress = true; yield return Wait(.45f); yield return Go(p.X + 6f, p.Depth, .7f); yield return Wait(.5f); int away = p.HitsTaken - was;
            float from = Time.time; yield return Until(() => Kit.Rule == Enemy.SpeakerKit.House.None, 9f); yield return Wait(1.4f);
            Check(signs >= 2 && quiet == 0 && loud == 1 && away == 0 && Left("Speaker's sign") == 0, $"肃静: {signs} signs; walking {quiet} hits, a jump {loud}, a jump and off {away}; signs left after it {Left("Speaker's sign")}");

            // ---- 表决
            foreach (bool stays in new[] { true, false })
            {
                yield return Fresh(-5f, Mid); Awaken();
                yield return Rule(Enemy.SpeakerKit.House.Vote);
                foreach (var m in Enemy.All) if (m && !m.isBoss) m.HoldAttacksOf(60f);
                yield return Wait(.3f); int members = Enemy.All.Count(o => o && !o.isBoss && o.Living);
                was = p.HitsTaken; int fired = Hazard.Fired;
                yield return Until(() => Kit.Votes == 1, 5f);
                float mid = Centre; int side = Kit.Condemned, places = Circles;
                p.Teleport(mid + (stays ? side : -side) * 3f, Mid, 1f);
                yield return Wait(1.7f);
                Check(members >= 2 && places >= 6 && (stays ? p.HitsTaken > was : p.HitsTaken == was), $"表决: {members} members, {places} places on the {(side < 0 ? "left" : "right")}; the hero {(stays ? "there" : "on the other side")}: {p.HitsTaken - was} hits");
            }

            // ---- 休会
            yield return Fresh(-5f, Mid); Awaken();
            yield return Rule(Enemy.SpeakerKit.House.Recess);
            yield return Until(() => Kit.Adjourned, 3f); yield return Wait(.2f);
            int lost = Blow(5000); from = Time.time;
            yield return Until(() => !Kit.Adjourned, 12f); float sat = Time.time - from; yield return Until(() => Idle, 3f);
            Check(lost == 0 && sat is > 1.5f and < 9f && Blow(5000) > 0, $"休会 {sat:0.0} s: a blow takes {lost}; {Enemy.All.Count(o => o && !o.isBoss && o.Living)} members came in");

            // ---- 死亡翻滚
            yield return Fresh(-3f, Mid); Awaken();
            was = p.HitsTaken; Do("roll"); yield return Until(() => Kit.Bitten, 3f); bool caught = Kit.Bitten == p; from = Time.time;
            yield return Until(() => !Kit.Bitten, 4f); float held = Time.time - from; yield return Wait(.2f);
            Check(caught && p.HitsTaken == was + 1 && held is > 1.2f and < 1.9f, $"死亡翻滚: bitten ({caught}), rolled {held:0.0} s, {p.HitsTaken - was} hit");
            yield return Over(); yield return Wait(1.5f);
            yield return Fresh(-3f, Mid); Awaken();
            was = p.HitsTaken; Do("roll"); yield return Until(() => Kit.Bitten, 3f); from = Time.time;
            for (int i = 0; i < 12 && Kit.Bitten; i++) { p.autoMeleePress = true; yield return null; yield return null; yield return Wait(.05f); }
            Check(!Kit.Bitten && p.HitsTaken == was && Time.time - from < 1.2f, $"struggles free in {Time.time - from:0.0} s, {p.HitsTaken - was} hits");
            yield return Over();
            yield return Fresh(-3f, Mid); Awaken();
            was = p.HitsTaken; Do("roll"); yield return Go(p.X, Enemy.LaneCentre(0), .6f); yield return Over();
            Check(p.HitsTaken == was, $"stepped aside: {p.HitsTaken - was} hits");

            // ---- 甩尾
            yield return Fresh(-2f, Mid); Awaken(); was = p.HitsTaken; Do("tail"); yield return Over(); int near = p.HitsTaken - was;
            yield return Wait(1.5f); p.Teleport(boss.X - 4.5f, Mid, 1f); was = p.HitsTaken; Do("tail"); yield return Over();
            Check(near == 1 && p.HitsTaken == was, $"甩尾: near {near}, away {p.HitsTaken - was}");
            // ---- 议事槌
            yield return Fresh(-5f, Mid); Awaken();
            was = p.HitsTaken; Do("gavels"); yield return null; int three = Circles; yield return Wait(.4f); yield return Go(p.X - 5f, p.Depth, .1f); yield return Over(); yield return Wait(.8f);
            Check(three == 3 && p.HitsTaken > was, $"议事槌: {three} places, one who stays {p.HitsTaken - was} hits");

            // ---- 弹劾 at half health
            foreach (bool follows in new[] { false, true })
            {
                yield return Fresh(-4f, Mid); Kit.Held(false, true); Awaken();
                boss.hp = (int)(boss.maxHp * .49f);
                yield return Until(() => Kit.Impeaching, 3f); yield return Until(() => boss.State == EnemyState.Strike, 3f);
                was = p.HitsTaken; int hp = boss.hp; Blow(5000); bool safe = boss.hp == hp; from = Time.time;
                yield return Impeach(follows);
                Check(safe && (follows ? p.HitsTaken == was : p.HitsTaken > was), $"弹劾 {Time.time - from:0.0} s, the hero {(follows ? "keeps to the open lane" : "stands still")}: {p.HitsTaken - was} hits; unhurt meanwhile ({safe})");
                yield return Over();
            }

            // ---- 假投降
            yield return Fresh(-3f, Mid); Kit.Held(true, false); Awaken();
            boss.hp = (int)(boss.maxHp * .19f);
            yield return Until(() => Kit.Pretending, 3f); from = Time.time; yield return Wait(1f);
            string clip = boss.GetComponent<LayeredCharacterView>().clip.id; float taken = boss.Stats.Get(Stat.DamageTaken);
            yield return Until(() => boss.LastBossMove == "roll" && boss.State == EnemyState.Windup, 7f); float down = Time.time - from;
            Check(clip == "speaker-sly" && taken > 1.2f && boss.LastBossMove == "roll" && down is > 3f and < 5f, $"假投降: {clip}, {down:0.0} s, takes ×{taken:0.00}, then {boss.LastBossMove}");
            yield return Until(() => Kit.Bitten || Idle, 4f); yield return Over();

            // ---- beaten with everything out
            yield return Rule(Enemy.SpeakerKit.House.Vote); yield return Until(() => Circles > 0, 6f);
            boss.hp = 1; Blow(9999); yield return Wait(2.5f);
            Check(Left("Speaker's sign") + Left("Room dims") == 0 && Hazard.All.Count == 0, $"beaten: {Left("Speaker's sign")} signs, {Left("Room dims")} shades, {Hazard.All.Count} places left");
        }

        protected override IEnumerator Moves()
        {
            Awaken(999f);
            IEnumerator Again() { yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f); }
            Say("敲槌，肃静：走路没事，一跳就砸");
            yield return Rule(Enemy.SpeakerKit.House.Silence); yield return Wait(.9f);
            yield return Go(p.X - 2f, p.Depth, .7f); p.autoJumpPress = true; yield return Wait(.45f); yield return Go(p.X + 5f, p.Depth, .7f);
            yield return Wait(.5f); p.autoJumpPress = true; yield return Wait(1.8f);
            yield return Until(() => Kit.Rule == Enemy.SpeakerKit.House.None, 8f); yield return Wait(.7f);
            Say("表决：议员多的那半场挨砸");
            p.Teleport(boss.X - 5f, Mid, 1f); yield return Rule(Enemy.SpeakerKit.House.Vote);
            foreach (var m in Enemy.All) if (m && !m.isBoss) m.HoldAttacksOf(99f);
            for (int v = 1; v <= 2; v++)
            {
                yield return Until(() => Kit.Votes >= v, 5f); yield return Wait(.15f);
                float to = Centre - Kit.Condemned * 2.6f; for (float t = 0f; t < 1.7f; t += Time.deltaTime) { Walk(to, p.Depth); yield return null; } p.autoMove = Vector2.zero;
            }
            yield return Until(() => Kit.Rule == Enemy.SpeakerKit.House.None, 8f);
            foreach (var m in Enemy.All.ToArray()) if (m && !m.isBoss) Strike(m);
            yield return Wait(.5f);
            Say("休会：打他不掉血，议员进场");
            p.Teleport(boss.X - 3f, Mid, 1f); yield return Rule(Enemy.SpeakerKit.House.Recess); yield return Until(() => Kit.Adjourned, 3f);
            yield return Beat(1.2f, 3000); yield return Until(() => !Kit.Adjourned, 10f); yield return Again();
            level.ClearEnemies(); yield return Fresh(-3.4f, Mid); Awaken(999f);
            Say("死亡翻滚：咬住打滚，再来一次挣脱，再来一次躲开");
            Do("roll"); yield return Again(); yield return Wait(.8f);
            p.Teleport(boss.X - 3f, Mid, 1f); Do("roll"); yield return Until(() => Kit.Bitten, 3f);
            for (int i = 0; i < 12 && Kit.Bitten; i++) { p.autoMeleePress = true; yield return Wait(.11f); }
            yield return Again();
            p.Teleport(boss.X - 3f, Mid, 1f); Do("roll"); yield return Wait(.2f); yield return Go(p.X, Enemy.LaneCentre(0), .6f); yield return Again();
            Say("甩尾，议事槌");
            boss.Teleport(Centre + 1f, Mid); p.Teleport(boss.X - 2f, Mid, 1f); level.SnapCamera(); Do("tail"); yield return Go(p.X - 2.2f, p.Depth, .7f); yield return Again();
            p.Teleport(boss.X - 5f, Mid, 1f); Do("gavels"); yield return Wait(.3f); yield return Go(p.X - 3f, Enemy.LaneCentre(0), 1f); yield return Again();
            Say("血过半：弹劾，跟着空出来的那条线走");
            boss.Teleport(Centre + 2f, Mid); p.Teleport(Centre - 2.5f, Mid, 1f); level.SnapCamera(); Do("impeach"); yield return Until(() => Kit.Impeaching, 2f); yield return Impeach(true); yield return Again();
            Say("假投降，贪刀就咬");
            p.Teleport(boss.X - 2.4f, Mid, 1f); level.SnapCamera(); Kit.Held(true, false); boss.hp = (int)(boss.maxHp * .19f);
            yield return Until(() => Kit.Pretending, 3f); yield return Wait(.5f); yield return Beat(3f, 3000);
            yield return Until(() => boss.LastBossMove == "roll", 4f); yield return Over(); yield return Wait(1f);
        }

        protected override void Play(CampaignBot bot)
        {
            if (Kit == null) return;
            if (Kit.Impeaching && FreeLane() is var lane and >= 0) Walk(p.X, Enemy.LaneCentre(lane));
            if (Kit.Bitten) p.autoMeleePress = Time.frameCount % 9 == 0;
        }
    }
}
#endif
