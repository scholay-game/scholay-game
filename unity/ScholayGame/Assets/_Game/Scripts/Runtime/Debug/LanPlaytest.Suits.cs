#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario suits` (2 players): 巴克's three armours in co-op, worn by seat 1, a guest. For each of the three, in a cleared
    // maze room: seat 1 puts it on with its number key and the host hits it; every guest must have the armour's own health and his as the host
    // has them. Seat 1 then fights in it from its own machine (K K K, a jump's K, J, J+L, the back-hop, a run), and every
    // guest must have drawn the same pictures of him as the host. The party walks through a door: it is still on, with the
    // health it had. A blow empties it: it is gone, his own health is whole, and seat 1's own skill row counts its long
    // cooldown. After the last one a door more: all three are still cooling down, none of them mended by the doors.
    // The host lends seat 1's bag the attributes and learns the whole branch for it, so all three sit on its number keys.
    public sealed partial class LanPlaytest
    {
        static readonly (string skill, string name, float cooldown)[] SuitCasts =
        {
            ("gorilla.fumbo.ride.a", "猿骑重铠", 60f), ("gorilla.fumbo.ride.b", "大圣重铠", 60f), ("gorilla.fumbo.ride.ult", "猿之重械", 90f),
        };
        const int SuitSeat = 1;
        const float SuitMoves = 9f;

        int suitPress = -1, suitLearnedRoom = -1;   // the row slot seat 1 presses next
        int suitOn, suitStage, suitSerial, suitRoom, suitHeroHp, suitKeys;
        float suitAt, suitBrokenAt, suitMovesAt = -1f, suitEndAt = -1f;
        string suitWant, suitHostDrew;
        bool suitTold, suitWatching;
        readonly HashSet<int> suitAcks = new();
        readonly Dictionary<string, float> suitDrew = new();

        void HandleSuits(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/suit-ok" && payload.Split('|') is { Length: 2 } said && said[0] == suitSerial.ToString())
                { suitAcks.Add(sender); Debug.Log($"[LanTest] suits: seat {sender}: {said[1]}"); }
                if (kind == "qa/suit-bad") Fail($"seat {sender}: {payload}");
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/suit-is") { int i = payload.IndexOf('|'); suitSerial = int.Parse(payload.Substring(0, i)); suitWant = payload.Substring(i + 1); suitTold = false; suitAt = Time.realtimeSinceStartup; }
            if (kind == "qa/suit-key") suitPress = int.Parse(payload);
            if (kind == "qa/suit-go") SuitBegin(Time.realtimeSinceStartup);
            if (kind == "qa/suit-end") { int i = payload.IndexOf('|'); suitSerial = int.Parse(payload.Substring(0, i)); suitHostDrew = payload.Substring(i + 1); suitEndAt = Time.realtimeSinceStartup; }
        }

        void SuitBegin(float now) { suitMovesAt = now; suitEndAt = -1f; suitKeys = 0; suitWatching = true; suitDrew.Clear(); }

        /// The picture of him on this machine, without its frame number, for how long.
        void SuitWatch()
        {
            if (LanWorld.TestSeatPicture(SuitSeat) is not { } name) return;
            name = name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').TrimEnd('_', '-');
            suitDrew.TryGetValue(name, out float t);
            suitDrew[name] = t + Time.unscaledDeltaTime;
        }

        /// Seat 1's own keys, by the time since the go.
        void SuitDrive(float now)
        {
            float t = now - suitMovesAt;
            if (LanSession.LocalSeat != SuitSeat || suitMovesAt < 0f || t > SuitMoves)
            {
                LanWorld.TestInput(Vector2.zero, slot: LanSession.LocalSeat == SuitSeat ? suitPress : -1);
                suitPress = -1;
                return;
            }
            bool At(int n, float when) { if (suitKeys != n || t < when) return false; suitKeys++; return true; }
            bool melee = At(0, .4f) || At(1, .85f) || At(2, 1.3f), jump = At(3, 2.6f);
            melee |= At(4, 2.8f);
            bool fire = At(5, 4f), draw = At(6, 5.2f), chord = !draw && suitKeys == 7;
            if (chord) suitKeys++;
            bool hop = At(8, 6.8f);
            LanWorld.TestInput(t > 7.8f && t < 8.6f ? Vector2.right : Vector2.zero, fireTap: fire || draw, jump: jump, melee: melee,
                hop: chord || hop, chord: chord ? PlayerController.RapidSlot : -1);
        }

        void SuitsTick(float now)
        {
            if (suitWatching) SuitWatch();
            SuitDrive(now);
            if (ordinal == 0) SuitsHost(now); else SuitsGuest(now);
        }

        void SuitsGuest(float now)
        {
            if (suitWatching && suitEndAt >= 0f && now - suitEndAt > .3f)
            {
                suitWatching = false;
                string differs = Differs("picture", suitDrew, suitHostDrew);
                if (differs != null) { LanSession.SendHost("qa/suit-bad", differs); Fail($"{differs} (here: {Shown(suitDrew)})"); return; }
                LanSession.SendHost("qa/suit-ok", $"{suitSerial}|drew him as the host did: {Shown(suitDrew).Replace('|', '/')}");
            }
            if (suitWant == null || suitTold) return;
            if (suitWant == "end")
            {
                suitTold = true;
                if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
                return;
            }
            // kind|health|full|his|cooldowns of the three, "-" where nothing waits
            var want = suitWant.Split('|');
            string why = null, here = "";
            if (!LanWorld.SeatStatus(SuitSeat, out var is_)) why = "no status of him here";
            else
            {
                here = $"armour {is_.suit.kind} {is_.suit.hp}/{is_.suit.max}, he {is_.hp}";
                if (is_.suit.kind.ToString() != want[0] || is_.suit.hp.ToString() != want[1] || is_.suit.max.ToString() != want[2] || is_.hp.ToString() != want[3])
                    why = $"{here}; the host has armour {want[0]} {want[1]}/{want[2]}, he {want[3]}";
            }
            if (why == null && LanSession.LocalSeat == SuitSeat)
            {   // his own skill row
                var hud = LanWorld.LocalSeatHud;
                for (int i = 0; i < SuitCasts.Length && why == null; i++)
                {
                    float left = float.Parse(want[4 + i], CultureInfo.InvariantCulture);
                    int n = hud?.guideIds == null ? -1 : Array.IndexOf(hud.guideIds, SuitCasts[i].skill);
                    if (n < 0) { if (left > 0f) why = $"{SuitCasts[i].name} is not on his row ({string.Join(" ", hud?.guideIds ?? Array.Empty<string>())})"; continue; }
                    float mine = Mathf.Max(0f, hud.cooldowns[n] - LanWorld.LocalHudAge);
                    here += $", {SuitCasts[i].name} {mine:0}";
                    // the host's number was written when it asked
                    if (Mathf.Abs(mine + (now - suitAt) - left) > 1.5f && !(left <= 0f && mine <= 0f)) why = $"{SuitCasts[i].name} cools {mine:0.0} s here, {left:0.0} s on the host";
                }
            }
            if (why == null) { suitTold = true; LanSession.SendHost("qa/suit-ok", $"{suitSerial}|{here}"); }
            else if (now - suitAt > 6f) { suitTold = true; LanSession.SendHost("qa/suit-bad", why); Fail(why); }
        }

        /// Every guest compares him with the host's numbers of this moment.
        void SuitAsk(PlayerController hero, int next, float now)
        {
            var (kind, hp, max) = hero.SuitHealth;
            string cooling = string.Join("|", SuitCasts.Select(c => hero.Kit.PracticeSkill(c.skill).CooldownLeft.ToString("0.0", CultureInfo.InvariantCulture)));
            suitAcks.Clear();
            LanSession.Broadcast("qa/suit-is", $"{++suitSerial}|{kind}|{hp}|{max}|{hero.Hp}|{cooling}");
            suitStage = next; suitAt = now;
        }

        bool SuitAgreed(float now, string what)
        {
            if (suitAcks.Count >= count - 1) return true;
            if (now - suitAt > 12f) Fail($"{what}: {suitAcks.Count} of {count - 1} guests agreed");
            return false;
        }

        void SuitHit(PlayerController hero, int damage) =>
            ((ICombatant)hero).ApplyDamage(damage, new HitInfo { type = HitType.Light, dirX = 1f }, null);

        void SuitsHost(float now)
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
            if (suitLearnedRoom != rooms)
            {   // every room: what the bag lends goes, and what it paid for with it
                var growth = LanProgress.GrowthForSeat(SuitSeat);
                if (growth?.bag == null) return;
                GearAttrs plenty = default;
                for (int k = 0; k < 3; k++) plenty[k] = 900;
                LanProgress.GearForSeat(SuitSeat).RoomBoost = plenty;
                RunSkillGrowth.CoreGateOffForTests = true;
                foreach (int node in new[] { 0, 1, 2, 3 })
                    if (growth.Level(0, node) <= 0 && !growth.Study("gorilla", 0, node)) { Fail($"could not learn stage {node}: {growth.StudyBlock("gorilla", 0, node)}"); return; }
                LanProgress.GearChanged();
                hero.BindRunSkills(growth);
                suitLearnedRoom = rooms; suitAt = now;
                return;
            }
            if (hero.Kit is not BuckKit { Combat: { } suit }) { Fail($"seat {SuitSeat} plays {hero.Def.id}, not 巴克"); return; }
            var cast = SuitCasts[Mathf.Min(suitOn, SuitCasts.Length - 1)];
            switch (suitStage)
            {
                case 0:   // on
                {
                    if (hero.State != PlayerState.Free || hero.CastingSkill != null) return;
                    if (now - suitAt < 1.5f) return;   // the row he learned has reached him
                    var skill = hero.Kit.PracticeSkill(cast.skill);
                    int slot = hero.Skills.ToList().IndexOf(skill);
                    if (slot < 0) { Fail($"{cast.name} is not on his row"); return; }
                    if (skill.CooldownLeft > 0f) { Fail($"{cast.name} already cools {skill.CooldownLeft:0} s before it was worn"); return; }
                    hero.Teleport(LevelDirector.MidX - 2f, 1.6f, 1f);
                    LanSession.Broadcast("qa/suit-key", slot.ToString());
                    suitStage = 1; suitAt = now;
                    return;
                }
                case 1:   // hit once: the armour takes it
                {
                    if (hero.SuitHealth.kind != suitOn + 1) { if (now - suitAt > 6f) Fail($"{cast.name} never came on"); return; }
                    if (hero.State != PlayerState.Free || hero.CastingSkill != null || hero.Invulnerable || now - suitAt < 2f) return;
                    int before = hero.SuitHealth.hp; suitHeroHp = hero.Hp;
                    if (before != hero.SuitHealth.max) { Fail($"{cast.name} came on with {before}/{hero.SuitHealth.max}"); return; }
                    SuitHit(hero, 17);
                    if (hero.SuitHealth.hp >= before || hero.Hp != suitHeroHp) { Fail($"{cast.name}: a blow took {before - hero.SuitHealth.hp} of it and {suitHeroHp - hero.Hp} of him"); return; }
                    SuitAsk(hero, 2, now);
                    return;
                }
                case 2:   // seat 1 fights in it
                    if (!SuitAgreed(now, $"{cast.name} struck") || hero.State != PlayerState.Free) return;
                    suitAcks.Clear();
                    LanSession.Broadcast("qa/suit-go", "");
                    SuitBegin(now);
                    suitStage = 3;
                    return;
                case 3:
                {
                    if (now - suitMovesAt < SuitMoves + .6f) return;
                    suitWatching = false;
                    LanSession.Broadcast("qa/suit-end", $"{++suitSerial}|{Told(suitDrew)}");
                    Debug.Log($"[LanTest] suits: {cast.name} on the host: {Shown(suitDrew)}; thrusts {suit.Thrusts}, draws {suit.Draws}, back hops {hero.BackHops}");
                    if (suitOn < 2 && (suit.Thrusts < 1 || suit.Draws < 1)) { Fail($"{cast.name}: J or J+L from seat 1's machine did not come (thrusts {suit.Thrusts}, draws {suit.Draws})"); return; }
                    suitStage = 4; suitAt = now;
                    return;
                }
                case 4:   // through a door with it on
                    if (!SuitAgreed(now, $"{cast.name}'s pictures") || !LanProgress.CanAdvance) return;
                    suitHeroHp = hero.Hp; suitKeptHp = hero.SuitHealth.hp; suitRoom = rooms;
                    mazeDoorEpoch = -1;
                    suitStage = 5;
                    return;
                case 5:
                case 8:
                    if (rooms == suitRoom)
                    {
                        for (int i = 0; i < SuitCasts.Length; i++) suitWaits[i] = hero.Kit.PracticeSkill(SuitCasts[i].skill).CooldownLeft;
                        DriveMazeDoor();
                        return;
                    }
                    if (suitStage == 8)
                    {
                        for (int i = 0; i < SuitCasts.Length; i++)
                            if (suitWaits[i] > 15f && hero.Kit.PracticeSkill(SuitCasts[i].skill).CooldownLeft < suitWaits[i] - 15f)
                            { Fail($"the door mended {SuitCasts[i].name}: {suitWaits[i]:0} s before it, {hero.Kit.PracticeSkill(SuitCasts[i].skill).CooldownLeft:0} behind it"); return; }
                        SuitAsk(hero, 9, now);
                        return;
                    }
                    if (hero.SuitHealth.kind != suitOn + 1 || hero.SuitHealth.hp != suitKeptHp)
                    { Fail($"{cast.name} went through the door with {suitKeptHp}, came out as armour {hero.SuitHealth.kind} with {hero.SuitHealth.hp}"); return; }
                    if (!suitHung)
                    {   // the first look at him behind the door: on the ladder already when the door led up or down, else he is sent down one
                        Debug.Log($"[LanTest] suits: {cast.name} went through the door with its {suitKeptHp}{(SkyLift.Holding(hero) ? ", on the ladder" : "")}");
                        if (!SkyLift.Holding(hero)) SkyLift.Ladder(hero.transform.parent, new[] { hero });
                        suitHung = true;
                        return;
                    }
                    if (SkyLift.Holding(hero))
                    {
                        if (shots != null && hero.Body.height < 2.2f && suitShot != suitOn) { suitShot = suitOn; SaveScreen($"suit-ladder-{suitOn + 1}.png"); WriteShots(); }
                        return;
                    }
                    suitHung = false;
                    SuitAsk(hero, 6, now);
                    return;
                case 6:   // emptied
                {
                    if (!SuitAgreed(now, $"{cast.name} behind the door") || hero.Invulnerable || hero.State != PlayerState.Free) return;
                    suitHeroHp = hero.Hp;
                    SuitHit(hero, 999);
                    var worn = hero.Kit.PracticeSkill(cast.skill);
                    float left = worn.CooldownLeft, full = worn.EffectiveCooldown;   // the attributes lent above shorten it
                    if (hero.SuitHealth.kind != 0 || hero.Hp != suitHeroHp || worn.cooldown != cast.cooldown || Mathf.Abs(left - full) > .5f)
                    { Fail($"{cast.name} emptied: armour {hero.SuitHealth.kind}, he {suitHeroHp} → {hero.Hp}, cooling {left:0.0} s of {full:0.0} ({worn.cooldown:0} before his attributes)"); return; }
                    Debug.Log($"[LanTest] suits: {cast.name} broken by one blow, he keeps {hero.Hp}, it cools {left:0} s ({worn.cooldown:0} before his attributes)");
                    SuitAsk(hero, 7, now);
                    return;
                }
                case 7:
                    if (!SuitAgreed(now, $"{cast.name} broken") || now - suitAt < 2.5f || hero.State != PlayerState.Free) return;
                    if (++suitOn < SuitCasts.Length) { suitStage = 0; return; }
                    if (!LanProgress.CanAdvance) return;
                    suitRoom = rooms; mazeDoorEpoch = -1; suitStage = 8;
                    return;
                case 9:
                    if (!SuitAgreed(now, "the cooldowns behind the last door")) return;
                    LanSession.Broadcast("qa/suit-is", $"{++suitSerial}|end");
                    suitStage = 10;
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }
        int suitKeptHp, suitShot = -1;
        bool suitHung;
        readonly float[] suitWaits = new float[3];
    }
}
#endif
