#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario ammo` (3b 子弹按属性装填，联机). Once chapter 1's entry room is clear the host loads every hero two
    // affixes by hand (as `do ammoaffix` does), a different pair a seat. Every guest must draw each hero's magazine hint
    // as the host has it; then a seat fires from its own machine (雅美's or 热烈's when one plays: a single-shot magazine moves on; with shotgun heroes only the host turns the firer's weaker affix the stronger), and every guest must have drawn shots in the colours
    // the host's shots carried, and the hint as it stands after the shots.
    public sealed partial class LanPlaytest
    {
        static readonly (AmmoAffix, AmmoAffix)[] AmPairs =
            { (AmmoAffix.Fire, AmmoAffix.Pierce), (AmmoAffix.Ice, AmmoAffix.Explode), (AmmoAffix.Shock, AmmoAffix.Homing), (AmmoAffix.Bounce, AmmoAffix.Split) };
        int amStage;
        float amAt;
        readonly HashSet<int> amAcks = new();
        readonly HashSet<string> amHostColours = new(), amSeen = new();
        string amWant, amColoursWant, amBefore;
        int amFirer = 1, amFireSeat = -1;   // the seat that fires: a single-shot hero's when one plays (its magazine moves on)
        bool amFiring, amWatching, amChecked;

        static string AmKey(Color c) => $"{Mathf.RoundToInt(c.r * 20)},{Mathf.RoundToInt(c.g * 20)},{Mathf.RoundToInt(c.b * 20)}";

        void HandleAmmo(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/am-ok") { amAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: {payload}"); }
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/am-hint") { amWant = payload; amChecked = amWatching = false; amAt = Time.unscaledTime; }
            else if (kind == "qa/am-fire") { amFiring = amWatching = true; amFireSeat = int.Parse(payload); amColoursWant = null; amSeen.Clear(); amAt = Time.unscaledTime; }
            else if (kind == "qa/am-colours") { amFiring = false; amColoursWant = payload; }
        }

        void AmmoTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) AmmoHost(now, level, LanProgress.Campaign);
            else AmmoGuest(now);
        }

        string AmCodes() => string.Join(";", LanSession.Slots.Where(x => x.online && LanWorld.ForSeat(x.seat))
            .Select(x => $"{x.seat}={MagazineHint.Code(LanWorld.ForSeat(x.seat))}/{HostBlocks(x.seat)}"));

        // the colour blocks the host draws over a seat's hero (火 冰 电, 灰 for a round without one)
        static string HostBlocks(int seat) { var hero = LanWorld.ForSeat(seat); var h = hero ? hero.GetComponent<MagazineHint>() : null; return h ? h.Blocks : ""; }

        void AmmoHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;
            if (!s.UsesMaze)
            {
                if (!level.Cleared || !LanProgress.CanAdvance) return;
                foreach (var slot in LanSession.Slots)
                {
                    var actor = LanWorld.ForSeat(slot.seat);
                    if (slot.online && actor && actor.IsAlive) LevelDirector.StandAtExit(actor);
                }
                return;
            }
            if (!level.Cleared)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                            min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                amAt = now;
                return;
            }
            switch (amStage)
            {
                case 0:   // load every hero its pair
                    if (now - amAt < 2f) return;
                    AmmoTuning.StepSingle = AmmoTuning.StepSpread = 10f;   // every shot triggers
                    MagazineHint.FlashSeconds = 60f;                       // and a spread hero's lamps stay to be compared
                    foreach (var slot in LanSession.Slots)
                    {
                        var hero = LanWorld.ForSeat(slot.seat);
                        if (!slot.online || !hero) continue;
                        var (a, b) = AmPairs[slot.seat % AmPairs.Length];
                        hero.Rounds.Dev.Clear(); hero.Rounds.Dev[a] = 2; hero.Rounds.Dev[b] = 1; hero.Rounds.Reset(); hero.Rounds.TriggerNow();
                    }
                    amAt = now; amStage = 1;
                    return;
                case 1:   // every guest draws the hints as the host has them
                    if (now - amAt < 1f) return;
                    string codes = AmCodes();
                    Debug.Log($"[LanTest] ammo: hints {codes}");
                    amAcks.Clear();
                    LanSession.Broadcast("qa/am-hint", codes);
                    amAt = now; amStage = 2;
                    return;
                case 2:
                    if (amAcks.Count < count - 1) { if (now - amAt > 10f) Fail("a guest did not draw the hints the host has"); return; }
                    amHostColours.Clear(); amAcks.Clear();
                    amFirer = 1;
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && slot.seat > 0 && LanWorld.ForSeat(slot.seat) && LanWorld.ForSeat(slot.seat).Rounds.SingleShot) { amFirer = slot.seat; break; }
                    amBefore = MagazineHint.Code(LanWorld.ForSeat(amFirer));
                    Debug.Log($"[LanTest] ammo: seat {amFirer} ({LanWorld.ForSeat(amFirer).Def.displayName}) fires");
                    LanSession.Broadcast("qa/am-fire", amFirer.ToString());
                    amAt = now; amStage = 3;
                    return;
                case 3:   // seat 1 fires on its own machine; the host notes the colours its loaded shots carry
                    foreach (var shot in FindObjectsByType<Shot>(FindObjectsSortMode.None))
                        if (shot && shot.Round != null && shot.TryGetComponent<SpriteRenderer>(out var sr) && sr.enabled)
                            amHostColours.Add(AmKey(sr.color));
                    if (now - amAt < 3f) return;
                    // a run's lamps go out shot by shot; a spread hero's shots all flash the same, so the host turns its other
                    // affix the stronger one: the next shot's lamps stand the other way round
                    var firer = LanWorld.ForSeat(amFirer);
                    if (!firer.Rounds.SingleShot && MagazineHint.Code(firer) == amBefore)
                    {
                        var (_, weak) = AmPairs[amFirer % AmPairs.Length];
                        firer.Rounds.Dev[weak] = 3; firer.Rounds.Reset();
                    }
                    string after = MagazineHint.Code(firer);
                    if (after == amBefore || after.Length == 0)
                    {
                        if (now - amAt > 15f) Fail($"seat {amFirer} fired for 15 s and its lamps stayed {amBefore}");
                        return;
                    }
                    if (amHostColours.Count == 0) { Fail($"seat {amFirer} fired, but no loaded shot flew on the host"); return; }
                    Debug.Log($"[LanTest] ammo: seat {amFirer}'s lamps went from {amBefore} to {after}");
                    Debug.Log($"[LanTest] ammo: the host's shots took {amHostColours.Count} colours; hints now {AmCodes()}");
                    LanSession.Broadcast("qa/am-colours", string.Join("|", amHostColours));
                    amAt = now; amStage = 4;
                    return;
                case 4:   // after the shots the hints moved on; the guests check them again
                    if (now - amAt < 1.5f) return;
                    LanSession.Broadcast("qa/am-hint", AmCodes());
                    amAt = now; amStage = 5;
                    return;
                case 5:
                    if (amAcks.Count < count - 1) { if (now - amAt > 10f) Fail("a guest missed the shots' colours or the hints after them"); return; }
                    amStage = 6;
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        void AmmoGuest(float now)
        {
            var world = LanWorld.Current;
            if (!world) return;
            if (amWatching)
            {   // on until the hints are asked again, 1.5 s after the host's last look: its newest shot is drawn here a little later
                if (amFiring && LanSession.LocalSeat == amFireSeat) LanWorld.TestInput(Vector2.zero, fireTap: Time.frameCount % 8 == 0);
                foreach (var c in world.ReplicaColours()) amSeen.Add(AmKey(c));
                return;
            }
            if (amWant == null || amChecked) return;
            if (amColoursWant != null)
            {
                // one step either way on a channel: a colour on the edge of a step can round the other way here
                static int[] Ch(string k) => k.Split(',').Select(int.Parse).ToArray();
                bool Near(string a, string b) { var x = Ch(a); var y = Ch(b); return Mathf.Abs(x[0] - y[0]) <= 1 && Mathf.Abs(x[1] - y[1]) <= 1 && Mathf.Abs(x[2] - y[2]) <= 1; }
                var missing = amColoursWant.Split('|').Where(k => k.Length > 0 && !amSeen.Any(seen => Near(k, seen))).ToList();
                if (missing.Count > 0)
                {
                    Fail($"the host's shots took colours this guest never drew: {string.Join(" ", missing)} (drew {string.Join(" ", amSeen)})");
                    amChecked = true; return;
                }
            }
            var mismatch = new List<string>();
            foreach (var part in amWant.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq < 0) continue;
                int seat = int.Parse(part.Substring(0, eq));
                string both = part.Substring(eq + 1);
                int slash = both.IndexOf('/');
                string want = slash < 0 ? both : both.Substring(0, slash), wantBlocks = slash < 0 ? null : both.Substring(slash + 1);
                string mine = world.ReplicaMagazine(seat), mineBlocks = world.ReplicaBlocks(seat);
                if (mine != want) mismatch.Add($"seat {seat} host {want} here {mine}");
                else if (wantBlocks != null && mineBlocks != wantBlocks) mismatch.Add($"seat {seat} blocks host 「{wantBlocks}」 here 「{mineBlocks}」");
            }
            if (mismatch.Count > 0)
            {
                if (now - amAt > 6f) { Fail("hints differ from the host's: " + string.Join(", ", mismatch)); amChecked = true; }
                return;
            }
            amChecked = true;
            LanSession.SendHost("qa/am-ok", amColoursWant != null ? $"drew the host's {amColoursWant.Split('|').Length} shot colours and the hints {amWant}" : $"hints {amWant}");
            if (amColoursWant != null && !sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
