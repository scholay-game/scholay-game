#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    /// 猿骑士's own moves (Enemy.ApeKnight.cs).
    internal sealed class ApeKnightCheck : BossCheck
    {
        protected override string Prefix => "apeknight";
        Enemy.ApeKnightKit Kit => boss.Kit<Enemy.ApeKnightKit>();
        protected override void Ready() { Kit.Horned(); Kit.ForceRuns = 1; }
        protected override string Now => $"horse {Kit?.Second:0.00}";
        void Awaken(float hold = 60f) { Enemy.AiPaused = false; boss.HoldAttacksOf(hold); }
        string Shows => boss.GetComponent<LayeredCharacterView>().clip.id;
        bool Riding => boss.State == EnemyState.Strike && !Kit.Away && (Shows.Contains("gallop") || Shows.Contains("crouch"));
        /// How much of him from the rim inwards is in the picture of a hero who stands there; nobody's picture shows him: Gone.
        float InPictureOf(PlayerController h)
        {
            var cam = Camera.main; float half = Mathf.Min(9.6f, cam.orthographicSize * cam.aspect), mid = h == p ? cam.transform.position.x : Mathf.Clamp(h.X, LevelDirector.RoomMinX + half, LevelDirector.RoomMaxX - half);
            float lo = boss.X - (boss.Facing > 0f ? 3.1f : 4.4f), hi = boss.X + (boss.Facing > 0f ? 4.4f : 3.1f);   // tail and point of the lance
            return Mathf.Min(hi, mid + half) - Mathf.Max(lo, mid - half);
        }
        float InPicture => mate ? Mathf.Max(InPictureOf(p), InPictureOf(mate)) : InPictureOf(p);
        bool Gone => Kit.Away || InPicture <= 0f;
        PlayerController mate;
        /// Watches a charge from start to the end of its rest: how long he is out of sight, at once and in all, how often, what reaches him out there.
        sealed class Watch { public float longest, all, now; public int times, hurt, wrong; public float left, pops; public bool away; }
        void Look(Watch w)
        {
            if (Gone) { if (w.now == 0f) { w.times++; w.left = Mathf.Sign(boss.X - p.X); } w.now += Time.deltaTime; w.all += Time.deltaTime; w.longest = Mathf.Max(w.longest, w.now); }
            else { if (w.now > 0f && Mathf.Sign(boss.X - p.X) != w.left) w.wrong++; w.now = 0f; }
            if (Kit.Away != w.away) { w.away = Kit.Away; w.pops = Mathf.Max(w.pops, InPicture); }   // he comes and goes beyond the rim, not in the picture
            if (Kit.Away) { float had = Kit.Second; w.hurt += Blow(50); if (Kit.Second < had || boss.Alive) w.hurt++; }
        }
        /// The picture shows the sabre while he has the lance, or the lance while he has the sabre.
        bool Wrong => Kit.LanceInHand != (Shows.StartsWith("apeknight-gallop") || Shows is "apeknight-aim" or "apeknight-crouch" or "apeknight-brake");
        /// After a charge he rides out once more for the sabre: until he is back with it.
        IEnumerator Back() { yield return Over(); if (Kit.LanceInHand) { yield return Until(() => boss.LastBossMove == "swap", 2f); yield return Over(); } boss.HoldAttacksOf(999f); }
        int Horse(float share) => Mathf.CeilToInt(boss.maxHp * Enemy.ApeKnightKit.MountShare * share);

        protected override IEnumerator Checks()
        {
            // ---- the horse takes the blows
            yield return Fresh(-5f, Mid); Awaken();
            int lost = Blow(Horse(.2f)); float left = Kit.Second;
            Check(lost == 0 && Mathf.Abs(left - .8f) < .01f && Shows.StartsWith("apeknight-") && !Shows.Contains("foot"), $"on the horse: he lost {lost}, the horse has {left:0.00} left ({Shows})");

            int full = boss.hp; float before = Kit.Second; boss.ApplyDamage(Horse(.05f), new HitInfo { damage = Horse(.05f), tick = true }, p);
            Check(boss.hp == full && Mathf.Abs(before - Kit.Second - .05f) < .01f, $"a burn on the horse: he lost {full - boss.hp}, the horse {before - Kit.Second:0.00}");

            // ---- 骑枪冲锋: so many runs, a hit on its line, none beside it
            int was = p.HitsTaken; float x0, reach = 0f, from = Time.time; bool early = false; var w = new Watch(); int flashes = boss.WindupFlashes; Do("charge");
            while (boss.State != EnemyState.Strike && Time.time - from < 3f) { early |= Kit.LanceInHand; yield return null; }
            float wound = Time.time - from;
            while (boss.State == EnemyState.Strike) { early |= Kit.LanceInHand && w.times == 0; if (reach == 0f && p.HitsTaken > was) reach = (p.X - boss.X) * boss.Facing; Look(w); yield return null; }
            float ends = Mathf.Abs(boss.X - p.X), ran = Time.time - from; int rides = Kit.RunsDone; from = Time.time; bool holds = true, mixed = false; while (boss.State == EnemyState.Recover) { holds &= Kit.LanceInHand; mixed |= Wrong; yield return null; }
            float rest = Time.time - from; from = Time.time; var w2 = new Watch(); while (boss.LastBossMove != "swap" && Time.time - from < 1f) { mixed |= Wrong; yield return null; }
            while (boss.LastBossMove == "swap" && boss.State != EnemyState.Chase && Time.time - from < 6f) { Look(w2); mixed |= Wrong; yield return null; }
            float home = Time.time - from; string after = Shows;
            Check(w.times == 1 && w.wrong == 0 && p.HitsTaken == was + 1 && rides == 1 && reach is > 2.6f and < 6f && ends < 7f, $"骑枪冲锋: out {w.times} time, in from the same side ({w.wrong} wrong), {rides} run, {p.HitsTaken - was} hit on its line, by the lance's head {reach:0.0} ahead of him, ends {ends:0.0} from the hero, {ran:0.0} s");
            Check(!early && holds && wound is > .35f and < .6f && rest is > .9f and < 1.15f && home is > 1.5f and < 4.5f && !Kit.LanceInHand && w2.times == 1, $"出去换枪: no lance before he is out ({!early}), in hand all the rest ({holds}, {rest:0.00} s); out again and back with the sabre in {home:0.0} s ({after})");
            Check(w.longest <= .85f && w2.longest <= .85f && w.hurt + w2.hurt == 0 && w.pops <= .15f && w2.pops <= .15f, $"out of sight {w.longest:0.00} s, for the sabre {w2.longest:0.00} s; reached out there {w.hurt + w2.hurt} times; {Mathf.Max(w.pops, w2.pops):0.0} of him in the picture as he comes or goes");

            Check(!mixed, $"what he holds is what is drawn in his hand, in every frame until he is back ({!mixed})");
            Check(boss.WindupFlashes == flashes, $"no red flash as he turns to ride out, for the lance or the sabre ({boss.WindupFlashes - flashes})");

            // ---- 马上侧砍: in front on the near side, not behind, not three steps off, not on the horse's far side
            string cuts = "";
            foreach (var (dx, dd) in new[] { (2.2f, 0f), (1.2f, -.6f), (-1.5f, 0f), (3.9f, 0f), (2f, 1.1f) })
            {
                yield return Wait(.4f); p.Teleport(Centre, Mid, 1f); boss.Teleport(Centre + 2.6f, Mid + .45f); boss.HoldAttacksOf(999f); yield return Wait(.9f); was = p.HitsTaken;
                Do("cut"); yield return Until(() => boss.State == EnemyState.Strike, 2f); p.Teleport(boss.X + boss.Facing * dx, boss.Depth - .45f + dd, -boss.Facing); yield return Over(); cuts += p.HitsTaken - was;
            }
            Check(cuts == "11000", $"马上侧砍: {cuts} (before him, close by; behind, a step back, the far side)");

            // ---- which one when: left to himself, never two charges in a row; near a hero the sabre
            p.Teleport(Centre - 5f, Mid, 1f); boss.Teleport(Centre + 4f, Mid); boss.HoldAttacksOf(.1f); string moves = "", last = ""; from = Time.time; int made = boss.BossMoves; bool twice = false; float gapMax = 0f, since = Time.time;
            while (Time.time - from < 26f)
            {
                if (boss.BossMoves != made)
                {
                    made = boss.BossMoves; string m = boss.LastBossMove; if (m == "swap") { yield return Over(); since = Time.time; continue; } twice |= m == "charge" && last == "charge"; last = m; moves += m + " "; gapMax = Mathf.Max(gapMax, Time.time - since); since = Time.time;
                    if (m == "charge") yield return Over();
                }
                yield return null;
            }
            yield return Back();
            Check(!twice && moves.Contains("charge") && moves.Contains("cut"), $"left to himself: {moves}(longest between two {gapMax:0.0} s)");
            yield return Fresh(-6f, Mid); Awaken(); Kit.ForceRuns = 3; was = p.HitsTaken; yield return Wait(.2f); boss.HoldAttacksOf(999f); Do("charge"); yield return null;
            from = Time.time; int lines = 0; float line = -1f; w = new Watch();
            while (boss.State != EnemyState.Chase && Time.time - from < 18f)
            {   // off its line once that is settled
                if (Kit.Set && Mathf.Abs(boss.Depth - p.Depth) < 1.4f) Walk(p.X, boss.Depth > Mid ? .4f : 5.6f); else p.autoMove = Vector2.zero;
                if (Riding && Mathf.Abs(boss.Depth - line) > .5f) { lines++; line = boss.Depth; }
                if (boss.State == EnemyState.Strike) Look(w);
                yield return null;
            }
            p.autoMove = Vector2.zero;
            Check(Kit.RunsDone == 3 && lines >= 2 && p.HitsTaken - was <= 1, $"three runs ({Kit.RunsDone}) on {lines} lines in {Time.time - from:0.0} s, {p.HitsTaken - was} hits on one who steps aside");
            Check(w.longest <= .85f && w.all <= 3f && w.wrong == 0 && w.hurt == 0, $"three runs: out of sight {w.times} times, {w.longest:0.00} s at most, {w.all:0.0} s in all, {w.wrong} times in from the other side, reached {w.hurt} times");

            // ---- a hero in a corner: out by the wide side, whichever side he is on; at the wall that is in the picture he reins in and comes round
            foreach (var (hx, bx) in new[] { (2.5f, 7f), (7f, 2.5f) })
            {
                float wall = LevelDirector.PlayerMinX; yield return Fresh(5f, Mid, wall + 14f); Awaken(999f); p.Teleport(wall + hx, Mid, 1f); boss.Teleport(wall + bx, Mid); level.SnapCamera(); yield return Wait(.3f);
                Kit.ForceRuns = 3; w = new Watch(); from = Time.time; float side = 0f, turn = 99f; flashes = boss.WindupFlashes; int blind = 0, lit = flashes; Do("charge"); yield return null;
                while (boss.State is EnemyState.Windup or EnemyState.Strike && Time.time - from < 20f)
                {
                    if (boss.State == EnemyState.Strike) Look(w); if (Kit.Away && side == 0f) side = Mathf.Sign(boss.X - p.X);
                    if (w.times > 0 && !Kit.Away) turn = Mathf.Min(turn, boss.X - wall); if (boss.WindupFlashes > lit) { lit = boss.WindupFlashes; if (Gone) blind++; } yield return null;
                }
                bool rest1 = boss.State == EnemyState.Recover && Kit.LanceInHand; ends = Mathf.Abs(boss.X - p.X); ran = Time.time - from; int rode3 = Kit.RunsDone; yield return Back();
                Check(side > 0f && rode3 == 3 && rest1 && turn is >= -.01f and < 4f && ends < 9f && w.longest <= .85f && w.all <= 3f && w.hurt == 0 && w.pops <= .15f && !Kit.LanceInHand && lit > flashes && blind == 0,
                    $"hero {hx:0.0} from the wall, he at {bx:0.0}: out by the {(side > 0f ? "wide" : "narrow")} side, {rode3} runs in {ran:0.0} s, turns {turn:0.0} from the wall, ends {ends:0.0} from the hero ({rest1}); out of sight {w.longest:0.00} s at most, {w.all:0.0} s in all; {w.pops:0.0} in the picture as he comes or goes; flashes {lit - flashes} time(s) before a run from the wall, {blind} of them unseen");
            }

            // ---- two heroes at the two ends: neither sees him come or go
            {
                float wall = LevelDirector.PlayerMinX, end = LevelDirector.PlayerMaxX; yield return Fresh(5f, Mid, wall + 14f); Awaken(999f); SoloCompanion.StandStill = true;
                mate = level.Heroes.Find(h => h && h != p); if (!mate) mate = level.AddSoloCompanion(p.CharIndex == 1 ? 2 : 1); if (mate) mate.gameObject.SetActive(true); yield return null;
                if (!mate) Check(false, "no second hero to stand at the other end");
                else
                {
                    int life = mate.maxHp; mate.maxHp = 1000000; mate.Heal(); mate.Teleport(end - 5f, Mid, -1f); p.Teleport(wall + 5f, Mid, 1f); boss.Teleport(wall + 10f, Mid); level.SnapCamera(); yield return Wait(.3f);
                    Kit.ForceRuns = 3; w = new Watch(); from = Time.time; Do("charge"); yield return null;
                    while (boss.State is EnemyState.Windup or EnemyState.Strike && Time.time - from < 30f) { mate.Teleport(end - 5f, mate.Depth, -1f); if (boss.State == EnemyState.Strike) Look(w); yield return null; }
                    bool rest1 = boss.State == EnemyState.Recover; ran = Time.time - from; int rode3 = Kit.RunsDone; ends = Mathf.Min(Mathf.Abs(boss.X - p.X), Mathf.Abs(boss.X - mate.X)); yield return Back();
                    Check(rode3 == 3 && rest1 && ends < 9f && w.pops <= .15f && w.hurt == 0 && boss.X >= wall && boss.X <= end && !Kit.LanceInHand,
                        $"heroes at both ends: {rode3} runs in {ran:0.0} s, ends {ends:0.0} from the nearer one; {w.pops:0.0} of him in anybody's picture as he comes or goes; back with the sabre at {boss.X - wall:0.0}");
                    mate.maxHp = life; mate.Heal(); mate.gameObject.SetActive(false);
                }
                mate = null; SoloCompanion.StandStill = false;
            }

            // ---- 马踩地
            yield return Fresh(-2.4f, Mid); Awaken(); was = p.HitsTaken; Do("stomp"); yield return Over(); int near = p.HitsTaken - was;
            yield return Wait(1.5f); p.Teleport(boss.X - boss.Facing * 2.4f, Mid, 1f); boss.Teleport(boss.X, Mid); was = p.HitsTaken; Do("stomp"); yield return null; p.Teleport(boss.X - boss.Facing * 2.6f, Mid, 1f); yield return Over();
            Check(near == 1 && p.HitsTaken == was, $"马踩地: under it {near}, behind it {p.HitsTaken - was}");

            // ---- 冲锋号 at half of the horse
            level.ClearEnemies(); yield return null; yield return Fresh(-6f, Mid); level.ClearEnemies(); yield return null;
            boss = level.SpawnBoss(Centre, Mid, Prefix); boss.maxHp = boss.hp = 1000000; yield return null; yield return null; Awaken();
            Blow(Horse(.52f)); yield return Until(() => Kit.Horning && boss.State == EnemyState.Strike, 5f);
            left = Kit.Second; Blow(Horse(.3f)); bool safe = Mathf.Approximately(left, Kit.Second); from = Time.time; was = p.HitsTaken;
            yield return Until(() => !Kit.Horning, 18f); float rode = Time.time - from; int runs = Kit.RunsDone, parts = Kit.PartsDown;
            Check(safe && runs == Enemy.ApeKnightKit.HornRuns && rode is > 6f and < 12f && parts >= 6 && p.HitsTaken > was, $"冲锋号: {runs} runs in {rode:0.0} s, {parts} parts down, unhurt ({safe}), {p.HitsTaken - was} hits on one who stands");
            yield return Back();

            // ---- the horse comes apart: with the sabre no lance lies there, with the lance it does
            p.Teleport(boss.X + 4f, Mid, -1f); yield return Wait(.3f); x0 = boss.X; float way = boss.Facing;
            Blow(Horse(.6f)); from = Time.time; yield return Until(() => Kit.Thrown, 2f); yield return Wait(.7f);
            float behind = (Kit.HorseX - boss.X) * way, taken = boss.Stats.Get(Stat.DamageTaken); int hp = boss.hp; Blow(5000); bool hurt = boss.hp < hp; int heap = Left("Ape knight's horse"); string lies = Shows; int lance = Left("Ape knight's broken lance");
            yield return Wait(1.2f); string kneels = Shows;
            yield return Until(() => !Kit.Thrown, 6f); float open = Time.time - from; yield return null;
            Check(behind > 5f && heap == 1 && hurt && taken > 1.4f && lance == 0 && lies == "apeknight-fall" && kneels == "apeknight-kneel" && open is > 3f and < 5f && Shows == "apeknight-spin" && Kit.Second == 0f,
                $"落马: {behind:0.0} behind the heap ({heap}), open {open:0.0} s ×{taken:0.00}, {lies} → {kneels} → {Shows}, hurt {hurt}");

            // ---- 罚贪刀: he gets up with a sweep all round
            p.Teleport(boss.X + 1.6f, boss.Depth, -1f); was = p.HitsTaken; yield return Until(() => boss.State == EnemyState.Strike, 3f); string sweep = boss.LastBossMove; yield return Over();
            Check(sweep == "spin" && p.HitsTaken == was + 1, $"up from his knees: {sweep}, {p.HitsTaken - was} hits on one who stands near");

            // ---- on foot: 架势 rings off, is answered; from behind and heavy it goes in; a feint does neither
            IEnumerator Foot(float x, float away) { p.Teleport(x, Mid, 1f); boss.Teleport(x + away, Mid); boss.HoldAttacksOf(999f); yield return Wait(.15f); }
            yield return Foot(Centre, 2.6f); Kit.ForceFeint = false; was = p.HitsTaken; int rang = Kit.Rang; Do("guard"); yield return Until(() => Kit.Guarding, 2f); yield return Wait(.15f);
            lost = Blow(500); yield return null; yield return Until(() => boss.LastBossMove == "counter", 1f); bool answers = boss.LastBossMove == "counter"; yield return Over();
            Check(lost == 0 && Kit.Rang == rang + 1 && answers && p.HitsTaken == was + 1, $"架势 from the front: lost {lost}, rang {Kit.Rang - rang}, answered {answers}, {p.HitsTaken - was} hit");
            yield return Wait(1.6f); yield return Foot(Centre, 2.6f); Do("guard"); yield return Until(() => Kit.Guarding, 2f); hp = boss.hp;
            boss.TakeHit(new HitInfo { damage = 500, type = HitType.Light, dirX = boss.Facing, point = boss.Center }); int back = hp - boss.hp; bool down1 = !Kit.Guarding; yield return Over();
            yield return Foot(Centre, 2.6f); Do("guard"); yield return Until(() => Kit.Guarding, 2f); hp = boss.hp;
            boss.TakeHit(new HitInfo { damage = 500, type = HitType.Heavy, dirX = -boss.Facing, point = boss.Center }); int heavy = hp - boss.hp; bool down2 = !Kit.Guarding; yield return Over();
            yield return Foot(Centre, 2.6f); Kit.ForceFeint = true; Do("guard"); yield return Until(() => boss.State == EnemyState.Strike, 2f); lost = Blow(500); bool stands = Kit.Guarding; yield return Over(); Kit.ForceFeint = null;
            Check(back > 0 && down1 && heavy > 0 && down2 && lost > 0 && !stands, $"from behind {back} ({down1}), heavy {heavy} ({down2}), at a feint {lost}");

            // ---- 跃斩 and 回旋斩: on the mark, not off it; 跃斩 at once at a hero in the air
            yield return Foot(Centre - 3f, 6f); was = p.HitsTaken; Do("leap"); yield return Over(); near = p.HitsTaken - was; yield return Wait(1.6f);
            yield return Foot(Centre - 3f, 6f); was = p.HitsTaken; Do("leap"); yield return Until(() => boss.State == EnemyState.Strike, 2f); p.Teleport(p.X - 4f, Mid, 1f); yield return Over(); int far = p.HitsTaken - was;
            yield return Foot(Centre, 1.6f); was = p.HitsTaken; Do("spin"); yield return Over(); int by = p.HitsTaken - was; yield return Wait(1.6f);
            yield return Foot(Centre, 4.4f); was = p.HitsTaken; Do("spin"); yield return Over(); int off = p.HitsTaken - was;
            Check(near == 1 && far == 0 && by == 1 && off == 0, $"跃斩 {near} on it, {far} off it; 回旋斩 {by} near, {off} away");
            yield return Wait(4.6f); yield return Foot(Centre - 2f, 5f); boss.HoldAttacksOf(3f); p.Body.height = 1.4f; string leaps = "";
            for (from = Time.time; Time.time - from < .5f && leaps == ""; ) { p.Body.height = 1.4f; if (boss.State == EnemyState.Windup) leaps = boss.LastBossMove; yield return null; }
            Check(leaps == "leap", $"a hero in the air: {leaps}"); yield return Over();

            // ---- walks round to his back
            yield return Foot(Centre, 4f); p.Teleport(Centre, Mid, 1f); boss.HoldAttacksOf(999f); from = Time.time; yield return Until(() => boss.X < p.X - 2f, 6f);
            Check(boss.X < p.X - 2f, $"round to the hero's back in {Time.time - from:0.0} s");

            // ---- thrown with a wall behind him
            level.ClearEnemies(); yield return null; yield return Fresh(5f, Mid, LevelDirector.PlayerMinX + 3f); Awaken(); boss.Teleport(LevelDirector.PlayerMinX + 3f, Mid); p.Teleport(LevelDirector.PlayerMinX + 8f, Mid, -1f); yield return Wait(.2f);
            Blow(Horse(1f)); yield return Until(() => Kit.Thrown, 2f); yield return Wait(1.1f);
            behind = (Kit.HorseX - boss.X) * boss.Facing;
            Check(boss.X >= LevelDirector.PlayerMinX && behind > 5f, $"at the wall: he lies at {boss.X - LevelDirector.PlayerMinX:0.0}, {behind:0.0} behind the heap");

            yield return Fresh(-5f, Mid); Awaken(); Do("charge"); yield return Until(() => boss.State == EnemyState.Recover, 9f); bool held = Kit.LanceInHand;
            Blow(Horse(1.1f)); yield return Until(() => Kit.Thrown, 2f); yield return Wait(.7f); lance = Left("Ape knight's broken lance");
            Check(held && lance == 2 && !Kit.LanceInHand, $"the horse breaks while he has the lance ({held}): {lance} pieces of it on the ground");

            // ---- beaten with everything out; and the developer's clear while he rides
            yield return Until(() => !Kit.Thrown, 6f); boss.hp = 1; Blow(9999); yield return Wait(2.5f);
            int things = Left("Ape knight's horse") + Left("Ape knight's part") + Left("Ape knight's alarm") + Left("Room dims");
            yield return Fresh(-5f, Mid); Awaken(); Do("horn"); yield return Wait(.3f); Kit.Close(); boss.Teleport(boss.X, Mid); yield return null; boss.TakeHit(new HitInfo { damage = boss.maxHp * 3, type = HitType.Heavy, dirX = 1f, point = boss.Center }); bool dead = !boss.Alive; yield return Wait(2.5f);
            Check(things == 0 && dead && Hazard.All.Count == 0 && Left("Ape knight's horse") + Left("Ape knight's alarm") == 0, $"beaten: {things} things left; cleared while riding: {dead}, {Hazard.All.Count} places left");
        }

        protected override IEnumerator Moves()
        {
            Awaken(999f);
            IEnumerator Again() { yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f); }
            IEnumerator Dodge(System.Func<bool> on)
            {   // steps off its line as it comes, back towards the middle after
                while (on())
                {
                    bool comes = Kit.Set && (p.X - boss.X) * boss.Facing > -.5f && Mathf.Abs(p.X - boss.X) < 9f;
                    if (comes && Mathf.Abs(boss.Depth - p.Depth) < 1.5f) Walk(p.X, boss.Depth > Mid ? .5f : 5.5f);
                    else p.autoMove = Vector2.zero;
                    yield return null;
                }
                p.autoMove = Vector2.zero;
            }
            Say("骑马踱步");
            boss.HoldAttacksOf(999f); p.Teleport(Centre - 7f, Mid, 1f); boss.Teleport(Centre + 4.5f, Mid); level.SnapCamera(); yield return Go(Centre - 9.5f, Mid, 1.2f); yield return Wait(.5f);
            Say("马上侧砍：走上来，举刀，往近侧砍");
            p.Teleport(Centre - 1.6f, Mid, 1f); boss.Teleport(Centre + 3f, Mid); level.SnapCamera(); yield return Wait(.4f); Do("cut"); yield return Again();
            Do("cut"); yield return Wait(.3f); yield return Go(p.X - 3.4f, Mid, .6f); yield return Again();
            Say("骑枪冲锋：掉头骑出画面；汽声越来越急，端着枪冲回来，冲三趟；最后一趟在画面里勒马泄汽；再出去一次，拿着刀跑回来");
            p.Teleport(Centre - 2f, Mid, 1f); boss.Teleport(Centre + 4f, Mid); level.SnapCamera(); yield return Wait(.4f);
            Kit.ForceRuns = 3; Do("charge"); yield return null; yield return Dodge(() => boss.State is EnemyState.Windup or EnemyState.Strike);
            while (boss.State == EnemyState.Recover) { if (Mathf.Abs(boss.X - p.X) > 3.2f) Walk(boss.X, Mid); else p.autoMove = Vector2.zero; yield return null; }
            p.autoMove = Vector2.zero; yield return Back(); yield return Wait(.5f);
            Say("马踩地：前腿抬起，砸下来");
            p.Teleport(Centre - 2.4f, Mid, 1f); boss.Teleport(Centre + 1.4f, Mid); level.SnapCamera(); yield return Wait(.3f);
            Do("stomp"); yield return Wait(.3f); yield return Go(p.X - 5f, Enemy.LaneCentre(0), .8f); yield return Again();
            Say("马血过半：冲锋号，警灯转，来回冲五趟，天车往下掉零件");
            p.Teleport(Centre - 2f, Mid, 1f); boss.Teleport(Centre + 5f, Mid); level.SnapCamera(); yield return Beat(.7f, Horse(.12f));
            Do("horn"); yield return null; yield return Dodge(() => Kit.Horning); yield return Back(); yield return Wait(.5f);
            Say("马散架，人往后甩出去，趴着挨打");
            p.Teleport(Centre + 2.6f, Mid, -1f); boss.Teleport(Centre - 1f, Mid); level.SnapCamera(); yield return Wait(.3f);
            yield return Beat(3f, Horse(.2f), () => Kit.Thrown); yield return Wait(.55f);
            for (float t = 0f; t < 2f && Mathf.Abs(boss.X - p.X) > 3f; t += Time.deltaTime) { Walk(boss.X, boss.Depth - .3f); yield return null; }
            p.autoMove = Vector2.zero; yield return Beat(1.7f, 9000, () => !Kit.Thrown);
            Say("起身：刀上先亮，再一记回旋斩");
            yield return Go(p.X + 4.5f, Mid, .9f); yield return Again();
            yield return OnFoot();
        }

        /// He is off his horse from here on.
        IEnumerator OnFoot()
        {
            IEnumerator Again() { yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.5f); }
            IEnumerator Set(float px, float bx) { p.Teleport(Centre + px, Mid, Mathf.Sign(bx - px)); boss.Teleport(Centre + bx, Mid); boss.HoldAttacksOf(999f); level.SnapCamera(); Enemy.AiPaused = true; yield return Wait(.35f); Enemy.AiPaused = false; }
            level.ClearEnemies(); yield return null; boss = level.SpawnBoss(Centre + 4f, Mid, Prefix); boss.maxHp = boss.hp = 1000000; yield return null; yield return null; Ready(); Kit.Dismount(); Awaken(999f);
            Say("步战：绕到背后");
            yield return Set(0f, 4f); p.Teleport(Centre, Mid, 1f); yield return Wait(2.4f);
            Say("架势：刀举到眼前，亮一下；从正面打被弹开，挨一记反击斩");
            yield return Set(-1.9f, 1.9f); Kit.ForceFeint = false; Do("guard"); yield return Until(() => Kit.Guarding, 2f); yield return Wait(.5f); yield return Beat(.5f, 9000); yield return Again();
            Say("假架势：不亮，一举就收");
            yield return Set(-1.9f, 1.9f); Kit.ForceFeint = true; Do("guard"); yield return Again();
            Say("从背后打：架势破了");
            yield return Set(-1.2f, 1.6f); Kit.ForceFeint = false; Do("guard"); yield return Until(() => Kit.Guarding, 2f); p.Teleport(boss.X - boss.Facing * 1.8f, Mid, boss.Facing); yield return Wait(.2f); yield return Beat(.8f, 9000); yield return Again();
            Say("跃斩：下蹲，扑到人身上");
            yield return Set(-3f, 3.6f); Do("leap"); yield return Until(() => boss.State == EnemyState.Strike, 2f); yield return Go(p.X - 3.4f, Enemy.LaneCentre(0), .7f); yield return Again();
            Say("回旋斩");
            yield return Set(-1.2f, .8f); Do("spin"); yield return Wait(.25f); yield return Go(p.X - 4f, Mid, .7f); yield return Again();
            Say("低血：不再架势，一招接一招");
            yield return Set(-3f, 3f); boss.hp = 340000; boss.HoldAttacksOf(.2f); Kit.ForceFeint = null; yield return Wait(6.5f); boss.HoldAttacksOf(999f); yield return Over();
        }
    }
}
#endif
