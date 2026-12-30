#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario guns` (2 to 4 players): 巴克's three 速射 guns in co-op, in the hands of seat 1, a guest (12-25). For each of the three,
    // in a cleared maze room: seat 1 takes it out with its number key and shoots from its own machine: standing, walking, in a jump,
    // and on to the last round. His crocodile, his twin rails and his four-tube launcher come last, standing (12-25). Every guest must have drawn the same pictures of him as the host (drawn, kicking, kicking on the
    // walk, aimed down, empty, put away), the same rounds in the air, and as many muzzle and floor bursts of each kind. The slowest
    // frames of each machine meanwhile are in the log. Between them, without a gun of the three: he hops back, takes a light blow with the shotgun out,
    // is thrown down and gets up, and swings K to the end of its chain.
    public sealed partial class LanPlaytest
    {
        static readonly (string skill, string name)[] GunCasts = { ("gorilla.ustadi.rapid.a", "Origin-12"), ("gorilla.ustadi.rapid.b", "TS-12"), ("gorilla.ustadi.rapid.ult", "双乌兹"), (null, "bodies"), ("gorilla.ustadi.charge.ult", "喷火器"), ("gorilla.ustadi.charge.b", "电磁炮"), ("gorilla.ustadi.charge.a", "四联火箭筒") };
        static bool GunHeavy(string skill) => skill != null && skill.Contains(".charge.");   // out, fired and away by itself: nothing pressed meanwhile
        const float GunMoves = 9.5f, GunDraws = 1.5f;   // the draw's wind-up comes first

        int gunPress = -1, gunLearnedRoom = -1, gunOn, gunStage, gunSerial;
        float gunAt, gunMovesAt = -1f, gunEndAt = -1f;
        string gunHostDrew;
        bool gunWatching, gunJumped, gunDone, gunBodies, gunAlone; int gunBlows, gunSwings;
        readonly HashSet<int> gunAcks = new();
        readonly Dictionary<string, float> gunDrew = new();
        readonly Dictionary<string, int> gunBefore = new();
        readonly List<float> gunFrames = new();

        void HandleGuns(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/gun-ok" && payload.Split('|') is { Length: 2 } said && said[0] == gunSerial.ToString())
                { gunAcks.Add(sender); Debug.Log($"[LanTest] guns: seat {sender}: {said[1]}"); }
                if (kind == "qa/gun-bad") Fail($"seat {sender}: {payload}");
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/gun-key") { gunPress = int.Parse(payload); gunBodies = gunPress < 0; gunAlone = gunPress >= 100; if (gunAlone) gunPress -= 100; }
            if (kind == "qa/gun-go") GunBegin(Time.realtimeSinceStartup);
            if (kind == "qa/gun-end") { int i = payload.IndexOf('|'); gunSerial = int.Parse(payload.Substring(0, i)); gunHostDrew = payload.Substring(i + 1); gunEndAt = Time.realtimeSinceStartup; }
            if (kind == "qa/gun-done") gunDone = true;
        }

        void GunBegin(float now)
        {
            gunMovesAt = now; gunEndAt = -1f; gunJumped = false; gunSwings = 0; gunWatching = true; gunDrew.Clear(); gunFrames.Clear(); gunBefore.Clear();
            foreach (var played in FxBurst.Played) gunBefore[played.Key] = played.Value;
        }

        static bool GunBurst(string name) => name.EndsWith("-fire", StringComparison.Ordinal) || name.EndsWith("-dry", StringComparison.Ordinal) || name.EndsWith("-floor", StringComparison.Ordinal)
            || name.StartsWith("croc-", StringComparison.Ordinal) || name.StartsWith("rail-", StringComparison.Ordinal) || name.StartsWith("quad-", StringComparison.Ordinal);

        /// His picture and the rounds in the air on this machine, without the frame numbers, for how long.
        void GunWatch()
        {
            void Saw(string name)
            {
                name = name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').TrimEnd('_', '-');
                gunDrew.TryGetValue(name, out float t);
                gunDrew[name] = t + Time.unscaledDeltaTime;
            }
            gunFrames.Add(Time.unscaledDeltaTime);
            if (LanWorld.TestSeatPicture(SuitSeat) is { } his) Saw(his);
            foreach (string round in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.sprite && r.sprite.name is "shot-slug" or "shot-hush" or "shot-smg" or BuckRocket.Picture)
                         .Select(r => r.sprite.name).Distinct()) Saw(round);
        }

        Dictionary<string, int> GunBursts() => FxBurst.Played.Where(p => GunBurst(p.Key))
            .Select(p => (p.Key, n: p.Value - (gunBefore.TryGetValue(p.Key, out int was) ? was : 0))).Where(p => p.n > 0).ToDictionary(p => p.Key, p => p.n);
        static string GunCounts(Dictionary<string, int> bursts) => string.Join(",", bursts.OrderBy(b => b.Key, StringComparer.Ordinal).Select(b => $"{b.Key}={b.Value}"));
        string GunSlowest() { var slow = gunFrames.OrderByDescending(f => f).ToList(); return slow.Count == 0 ? "no frames" : $"{slow.Count} frames, slowest {slow[0] * 1000f:0} ms, one in a hundred over {slow[slow.Count / 100] * 1000f:0} ms"; }

        /// Seat 1's own keys, by the time since the go: a few rounds standing, walking and in a jump, then J held to the end.
        void GunDrive(float now)
        {
            float t = now - gunMovesAt;
            if (LanSession.LocalSeat != SuitSeat || gunMovesAt < 0f || t > GunMoves)
            {
                LanWorld.TestInput(Vector2.zero);
                return;
            }
            if (gunBodies)
            {
                bool hop = !gunJumped && t > 1.2f, swing = gunSwings < 3 && t > 6.8f + .24f * gunSwings;
                if (hop) gunJumped = true;
                if (swing) gunSwings++;
                LanWorld.TestInput(Vector2.zero, fire: t is > .3f and < .4f, hop: hop, melee: swing);
                return;
            }
            if (t < GunDraws) { LanWorld.TestInput(Vector2.zero, slot: gunPress); gunPress = -1; return; }
            if (gunAlone) { LanWorld.TestInput(Vector2.zero); return; }
            t -= GunDraws;
            bool jump = !gunJumped && t > 2.05f;
            if (jump) gunJumped = true;
            LanWorld.TestInput(t is > .9f and < 1.9f ? Vector2.right : Vector2.zero, fire: t is > .2f and < .6f or > 1.1f and < 1.7f or > 2.2f and < 2.7f or > 3.3f and < 6.4f, jump: jump);
        }

        void GunsTick(float now)
        {
            if (gunWatching) GunWatch();
            GunDrive(now);
            if (ordinal == 0) GunsHost(now); else GunsGuest(now);
        }

        void GunsGuest(float now)
        {
            if (gunDone && !sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
            if (!gunWatching || gunEndAt < 0f || now - gunEndAt < .3f) return;
            gunWatching = false;
            int cut = gunHostDrew.IndexOf('#');
            string differs = Differs("picture", gunDrew, gunHostDrew.Substring(0, cut)), here = GunCounts(GunBursts()), there = gunHostDrew.Substring(cut + 1);
            if (differs == null && here != there) differs = $"the host played {there}, here {here}";
            if (differs != null) { LanSession.SendHost("qa/gun-bad", differs); Fail($"{differs} (here: {Shown(gunDrew)})"); return; }
            LanSession.SendHost("qa/gun-ok", $"{gunSerial}|as on the host: {Shown(gunDrew)}; {here}; {GunSlowest()}");
        }

        void GunsHost(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level || now - roomAt < 2.5f) return;
            var s = LanProgress.Campaign;
            Enemy.AiPaused = true;
            if (!level.Cleared)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                            min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                return;
            }
            if (!s.UsesMaze || s.restingAtCamp)
            {
                if (LanProgress.CanAdvance) foreach (int seat in OnlineSeats()) { var a = LanWorld.ForSeat(seat); if (a.IsAlive) LevelDirector.StandAtExit(a); }
                return;
            }
            var hero = LanWorld.ForSeat(SuitSeat);
            if (!hero) return;
            if (gunLearnedRoom != rooms)
            {
                var growth = LanProgress.GrowthForSeat(SuitSeat);
                if (growth?.bag == null) return;
                GearAttrs plenty = default;
                for (int k = 0; k < 3; k++) plenty[k] = 900;
                LanProgress.GearForSeat(SuitSeat).RoomBoost = plenty;
                RunSkillGrowth.CoreGateOffForTests = true;
                foreach (int node in new[] { 0, 1, 2, 3 })
                    if (growth.Level(2, node) <= 0 && !growth.Study("gorilla", 2, node)) { Fail($"could not learn stage {node}: {growth.StudyBlock("gorilla", 2, node)}"); return; }
                LanProgress.GearChanged();
                hero.BindRunSkills(growth);
                gunLearnedRoom = rooms; gunAt = now;
                return;
            }
            if (hero.Kit is not BuckKit { Combat: { } combat }) { Fail($"seat {SuitSeat} plays {hero.Def.id}, not 巴克"); return; }
            var gun = GunCasts[Mathf.Min(gunOn, GunCasts.Length - 1)];
            switch (gunStage)
            {
                case 0:   // out with it
                {
                    if (hero.State != PlayerState.Free || hero.CastingSkill != null || now - gunAt < 1.5f) return;
                    if (GunHeavy(gun.skill) && LanProgress.GrowthForSeat(SuitSeat) is { } heavy && heavy.Level(3, 3) <= 0)
                    {   // only now: with its core a held J is a charge, which the guns above do not want
                        foreach (int node in new[] { 0, 1, 2, 3 })
                            if (heavy.Level(3, node) <= 0 && !heavy.Study("gorilla", 3, node)) { Fail($"could not learn heavy stage {node}: {heavy.StudyBlock("gorilla", 3, node)}"); return; }
                        LanProgress.GearChanged(); hero.BindRunSkills(heavy); gunAt = now;
                        return;
                    }
                    int slot = gun.skill == null ? -1 : hero.Skills.ToList().IndexOf(hero.Kit.PracticeSkill(gun.skill));
                    if (gun.skill == null) { combat.CancelRangedSkill(); gunBlows = 0; }
                    else if (slot < 0) { Fail($"{gun.name} is not on his row"); return; }
                    hero.Teleport(LevelDirector.MidX - 3f, 1.6f, 1f);
                    GunBegin(now); gunMovesAt = -1f;   // the draw is watched too
                    LanSession.Broadcast("qa/gun-go", "");
                    LanSession.Broadcast("qa/gun-key", (GunHeavy(gun.skill) ? slot + 100 : slot).ToString());
                    gunMovesAt = now; gunStage = 1; gunAt = now;
                    return;
                }
                case 1:
                    if (gun.skill == null && gunBlows < 2 && now - gunMovesAt > (gunBlows == 0 ? 2.1f : 4.4f))
                        { bool god = Dev.God; Dev.SetGod(false); hero.TakeHit(1, hero.X + hero.Facing, gunBlows++ == 1); Dev.SetGod(god); }
                    if (now - gunMovesAt < GunMoves + .6f) return;
                    gunWatching = false; gunAcks.Clear();
                    LanSession.Broadcast("qa/gun-end", $"{++gunSerial}|{Told(gunDrew)}#{GunCounts(GunBursts())}");
                    Debug.Log($"[LanTest] guns: {gun.name} on the host: {Shown(gunDrew)}; {GunCounts(GunBursts())}; {GunSlowest()}");
                    if (gun.skill != null && GunBursts().Count == 0) { Fail($"{gun.name}: no shot came from seat 1's machine (supply {combat.RangedSkillId})"); return; }
                    gunStage = 2; gunAt = now;
                    return;
                case 2:
                    if (gun.skill == null && new[] { "gorilla-shotgun-basic-armed-dodge", "gorilla-shotgun-basic-armed-hurt", "gorilla-knockdown", "gorilla-getup", "gorilla-shotgun-basic-melee-3" }
                            .FirstOrDefault(n => !gunDrew.ContainsKey(n)) is { } unseen) { Fail($"the host never drew {unseen}: {Shown(gunDrew)}"); return; }
                    if (gunAcks.Count < count - 1) { if (now - gunAt > 12f) Fail($"{gun.name}: {gunAcks.Count} of {count - 1} guests agreed"); return; }
                    gunAt = now;
                    if (++gunOn < GunCasts.Length) { gunStage = 0; return; }
                    LanSession.Broadcast("qa/gun-done", "");
                    gunStage = 3;
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }
    }
}
#endif
