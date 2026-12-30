#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 电鳗电池's own moves (Enemy.EelBattery.cs).
    internal sealed class EelCheck : BossCheck
    {
        protected override string Prefix => "eelbattery";
        Enemy.EelKit Kit => boss ? boss.Kit<Enemy.EelKit>() : null;
        protected override string Now => Kit == null ? "" : $"posts {Kit.PostLeft(0):0.00} {Kit.PostLeft(1):0.00}, wet {Kit.Wet}";
        string Clip => boss.GetComponent<LayeredCharacterView>().clip.id;

        /// Blows from the hero's side until the post there gives.
        IEnumerator BreakPost(int blow = 40000)
        {
            int left = Kit.PostsLeft;
            for (int i = 0; i < 40 && Kit.PostsLeft == left; i++) { Blow(blow); yield return null; }
        }

        protected override IEnumerator Checks()
        {
            // ---- the water
            yield return Fresh(-5f, Mid);
            int still = p.HitsTaken; var wet = Kit.PuddleNear(p.X); p.Teleport(wet.x, wet.y, 1f);
            yield return Wait(1f);
            Check(Kit.Wet is >= 6 and <= 7 && Left("Eel's water") == Kit.Wet && p.HitsTaken == still, $"{Kit.Wet} puddles; standing in still water costs {p.HitsTaken - still}");

            // ---- 放电, short and long; standing in it, on dry floor, in the air
            foreach (bool lng in new[] { false, true })
            {
                yield return Fresh(-4f, Mid);
                wet = Kit.PuddleNear(boss.X - .6f); p.Teleport(wet.x, wet.y, 1f); int was = p.HitsTaken;
                Kit.ForceLong = lng; Do("discharge"); yield return null; int live = Kit.Charging; float t0 = Time.time;
                yield return Until(() => boss.State == EnemyState.Strike, 4f); float took = Time.time - t0; yield return Over();
                int hit = p.HitsTaken - was;
                yield return Wait(.3f); was = p.HitsTaken;
                Kit.ForceLong = lng; Do("discharge"); yield return null; var dry = Kit.DryNear(p.X, p.Depth); p.Teleport(dry.x, dry.y, 1f);
                yield return Over();
                Check(hit == 1 && p.HitsTaken == was && (lng ? live == Kit.Wet && took > 1.3f : live >= 1 && live < Kit.Wet && took < 1f), $"放电 {(lng ? "long" : "short")}: {live} of {Kit.Wet} puddles after {took:0.00} s, {hit} hit in the water, {p.HitsTaken - was} beside it");
            }
            // ---- 漏电弹
            yield return Fresh(-5f, Mid);
            Kit.ForceBalls = 4; int before = p.HitsTaken; Do("balls"); int most = 0;
            for (float t = 0f; t < 6f && !(Idle && Kit.BallsOut == 0 && t > 1f); t += Time.deltaTime) { most = Mathf.Max(most, Kit.BallsOut); yield return null; }
            yield return Wait(.3f);
            Check(most == 4 && Kit.BallsOut == 0 && Left("Eel's ball") == 0 && Circles == 0 && p.HitsTaken > before, $"漏电弹: {most} out at once, none left, {p.HitsTaken - before} hits on one who stands still");
            // ---- 鳗鱼探头
            yield return Fresh(-3f, Mid);
            before = p.HitsTaken; Do("peek"); yield return Over(); int bitten = p.HitsTaken - before;
            yield return Fresh(-3f, Mid);
            before = p.HitsTaken; Do("peek"); yield return Wait(.62f); p.Teleport(p.X, p.Depth > 3f ? p.Depth - 1.7f : p.Depth + 1.7f, 1f); yield return Over();
            Check(bitten == 1 && p.HitsTaken == before && Left("Attack warning") <= 1, $"鳗鱼探头: {bitten} on its line, {p.HitsTaken - before} off it");
            // ---- 电极砸地
            yield return Fresh(-2f, Mid);
            before = p.HitsTaken; boss.BeginBossMove(System.Array.Find(boss.bossDef.moves, m => m.kind == BossMoveKind.Slam)); yield return Over();
            Check(p.HitsTaken == before + 1, $"电极砸地: {p.HitsTaken - before} hit");

            // ---- the posts: a blow is shared, a jumping one counts twice, the side it comes from
            yield return Fresh(-2.5f, Mid);
            float r = Kit.PostLeft(0), f = Kit.PostLeft(1); int lost = Blow(1000);
            int side = Kit.PostLeft(0) < r ? 0 : 1; float one = side == 0 ? r - Kit.PostLeft(0) : f - Kit.PostLeft(1);
            p.Teleport(boss.X + (boss.X - p.X), Mid, -1f); yield return null; Blow(1000);
            bool other = Kit.PostLeft(1 - side) < 1f;
            p.Body.height = 2f; float now = Kit.PostLeft(1 - side); Blow(1000); float twice = now - Kit.PostLeft(1 - side); p.Body.height = 0f;
            Check(lost == 500 && one > 0f && other && Mathf.Abs(twice / one - 2f) < .05f, $"a blow of 1000: {lost} to the body, {one:0.0000} to the {(side == 0 ? "rear" : "front")} post; the other side takes the other ({other}); out of a jump ×{twice / one:0.0}");

            // ---- 过载 after the first: on the board that is not live one is safe, standing still one is not
            foreach (bool walks in new[] { false, true })
            {
                yield return Fresh(-4f, Mid);
                yield return BreakPost();
                Enemy.AiPaused = false; boss.HoldAttacksOf(60f);
                yield return Until(() => Kit.Overloading, 5f);
                bool came = Kit.Overloading; int all = Kit.Wet, was = p.HitsTaken; float t0 = Time.time; int sides = 0, colour = -1;
                if (!walks) { wet = Kit.PuddleNear(boss.X - 4.3f); p.Teleport(wet.x, wet.y, 1f); }
                while (Kit.Overloading && Time.time - t0 < 9f)
                {
                    if (Kit.LiveColour != colour) { colour = Kit.LiveColour; sides++; }
                    if (walks) { var dry = Kit.DryNear(p.X, p.Depth); Walk(dry.x, dry.y); }
                    yield return null;
                }
                float ran = Time.time - t0; p.autoMove = Vector2.zero;
                Check(came && all >= 8 && sides >= 5 && ran is > 4.5f and < 6.5f && (walks ? p.HitsTaken - was <= 1 : p.HitsTaken - was >= 2), $"过载 {ran:0.0} s on {all} puddles, {sides} changes, the hero {(walks ? "walks to dry floor" : "stands still")}: {p.HitsTaken - was} hits");
                yield return Over();
            }
            // ---- half the reach with one post
            yield return Until(() => Idle, 3f); boss.HoldAttacksOf(60f);
            Kit.ForceLong = true; Do("discharge"); yield return null;
            Check(Kit.Charging < Kit.Wet || Kit.Wet <= 4, $"one post: the long one takes {Kit.Charging} of {Kit.Wet}");
            yield return Over(); boss.HoldAttacksOf(60f);
            // ---- both gone: it shorts out
            p.Teleport(boss.X + (boss.X - p.X), Mid, -Mathf.Sign(boss.X - p.X)); yield return null;
            yield return BreakPost();
            yield return Until(() => Kit.Shorted, 4f); float from = Time.time; bool down = Kit.Shorted;
            yield return Wait(1f); string lying = Clip; float taken = boss.Stats.Get(Stat.DamageTaken); int whole = Blow(1000), hits = p.HitsTaken;
            yield return Until(() => !Kit.Shorted, 8f); float lay = Time.time - from;
            Check(down && lying == "eelbattery-shortout" && whole >= 1000 && Mathf.Abs(taken - Enemy.OpeningTaken) < .01f && lay is > 4f and < 5.2f && Kit.Awake && p.HitsTaken - hits <= 1, $"both posts gone: {lying} for {lay:0.0} s, takes ×{taken:0.00}, the ring as it wakes hits {p.HitsTaken - hits}");
            Check(Mathf.Abs(boss.Stats.Get(Stat.DamageTaken) - 1f) < .01f, "then as before");
            // ---- beaten with everything out
            boss.HoldAttacksOf(60f); Kit.ForceBalls = 5; Do("balls"); yield return Wait(1.8f);
            boss.hp = 1; Blow(9999); yield return Wait(2.5f);
            Check(Left("Eel's water") + Left("Eel's ball") + Left("Eel's post") + Left("Room dims") == 0 && Hazard.All.Count == 0, $"beaten: {Left("Eel's water")} puddles, {Left("Eel's ball")} balls, {Left("Eel's post")} posts, {Left("Room dims")} shades, {Hazard.All.Count} circles left");
        }

        protected override IEnumerator Moves()
        {
            Enemy.AiPaused = false; boss.HoldAttacksOf(999f);
            IEnumerator Aside() { yield return null; var dry = Kit.DryNear(p.X, p.Depth); yield return Go(dry.x, dry.y, .8f); }
            Say("放电，短嗡：近处的水"); p.Teleport(boss.X - 4.2f, Mid, 1f);
            Kit.ForceLong = false; Do("discharge"); yield return Aside(); yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.6f);
            Say("放电，长嗡：全部的水"); Kit.ForceLong = true; Do("discharge"); yield return Aside(); yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.6f);
            Say("电极砸地"); p.Teleport(boss.X - 2.4f, Mid, 1f); boss.BeginBossMove(System.Array.Find(boss.bossDef.moves, m => m.kind == BossMoveKind.Slam));
            yield return Wait(.35f); yield return Go(p.X - 5f, p.Depth, .9f); yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.6f);
            Say("漏电弹"); p.Teleport(boss.X - 6f, Mid, 1f); Kit.ForceBalls = 4; Do("balls"); yield return Wait(1.1f); yield return Go(p.X, 4.9f, .8f);
            yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(1.8f);
            Say("鳗鱼探头，换线躲开"); p.Teleport(boss.X - 3.2f, Mid, 1f); Do("peek"); yield return Wait(.45f); yield return Go(p.X, 4.8f, .8f); yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.6f);
            Say("鳗鱼探头，被咬到"); p.Teleport(boss.X - 3.2f, Mid, 1f); Do("peek"); yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.6f);
            Say("打掉一根接线柱，过载"); p.Teleport(boss.X - 2.8f, Mid, 1f);
            yield return Beat(2.4f, 60000, () => Kit.PostsLeft < 2);
            yield return Until(() => Kit.Overloading, 4f);
            while (Kit.Overloading) { var dry = Kit.DryNear(p.X, p.Depth); Walk(dry.x, dry.y); yield return null; }
            yield return Over(); boss.HoldAttacksOf(999f); yield return Wait(.6f);
            Say("打掉另一根，短路，再起来"); p.Teleport(boss.X + 2.8f, Mid, -1f); yield return null;
            yield return Beat(2.4f, 60000, () => Kit.PostsLeft < 1);
            yield return Until(() => Kit.Shorted, 4f); yield return Beat(2.6f, 20);
            yield return Go(p.X + 7f, p.Depth, 1.6f); yield return Until(() => !Kit.Shorted, 4f); boss.HoldAttacksOf(999f);
            yield return Wait(1f);
        }

        /// Off the puddles that are about to go live; it hits the posts whenever it is near.
        protected override void Play(CampaignBot bot)
        {
            if (Kit == null || Kit.Shorted) return;
            if (Kit.Charging == 0 && !Kit.Overloading)
            {   // round to the post that is left
                float side = Kit.PostSide(p.X);
                if (boss.State != EnemyState.Strike && side != Mathf.Sign(p.X - boss.X)) Walk(boss.X + side * 2.8f, p.Depth);
                return;
            }
            var dry = Kit.DryNear(p.X, p.Depth);
            Walk(dry.x, dry.y);
        }
    }
}
#endif
