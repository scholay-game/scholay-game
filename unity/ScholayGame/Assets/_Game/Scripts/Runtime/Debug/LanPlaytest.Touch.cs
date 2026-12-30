#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario touch` (主创 12-29, the short slide): in the first room, with the enemies gone, each machine in turn plays its own hero with
    // fingers on the glass (TouchFilm.Play): the held and the timed moves by one tap, the short slides both ways, 搓招 off the stick, the
    // sliding key. They go the way a player's do, and the host counts what its heroes really cast.
    public sealed partial class LanPlaytest
    {
        int touchStep = -1; float touchAt; bool touchSent;
        (int chords, int holds, int peaks, int shots, int casts) touchBefore;
        string touchCast; float touchPower;

        void HandleTouch(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/touch-ready") proofs.Add(sender);
                if (kind == "qa/buzz-felt") buzzFelt[sender] = payload;
                return;
            }
            if (sender == 0 && kind == "qa/buzz-ask") LanSession.SendHost("qa/buzz-felt", TakeFelt());
            if (sender == 0 && kind == "qa/touch-go" && int.TryParse(payload, out int step) && step / TouchFilm.Plays.Length == LanSession.LocalSeat) TouchFilm.Play(step % TouchFilm.Plays.Length);
        }

        void TouchTick(float now)
        {
            LanWorld.TestDevicesOnly();
            if (!touchSent && now - roomAt > 2f) { touchSent = true; GameSettings.Vibration = 2; Haptics.Fired += (k, _) => felt.Add(k.ToString()); TouchFilm.Do("on"); if (!LanSession.IsHost) { sentProof = true; LanSession.SendHost("qa/touch-ready", ""); } }
            if (!LanSession.IsHost) return;
            var level = FindAnyObjectByType<LevelDirector>();
            if (stage >= 4 && stage < 10) { BuzzTick(now, level); return; }
            if (!level || !touchSent || stage != 3 && proofs.Count < count - 1) return;
            if (stage == 0)
            {
                for (int seat = 0; seat < count; seat++) if (LanWorld.ForSeat(seat) is not { IsAlive: true }) return;
                Enemy.AiPaused = true; level.ClearEnemies();
                for (int seat = 0; seat < count; seat++) LanWorld.ForSeat(seat).Teleport(-5f + seat * 4f, 1.2f, 1f);
                nextAdvance = now + 2f; stage = 1;
            }
            else if (stage == 1)
            {
                if (now < nextAdvance) return;
                if (touchStep + 1 >= count * TouchFilm.Plays.Length) { Debug.Log("[LanTest] touch: all cast"); stage = 4; nextAdvance = now + 1f; return; }
                var p = LanWorld.ForSeat((touchStep + 1) / TouchFilm.Plays.Length);
                foreach (var s in p.Skills) if (s != null) s.ReadyAt = 0f;
                p.ResetEvadeCooldown();
                bool ready = !RhinoMachines.OnVehicle(p) && p.State == PlayerState.Free && p.CastingSkill == null && p.TriggerReady(PlayerController.ComboSlot) && p.TriggerReady(PlayerController.TechniqueSlot);
                if (!ready) { touchAt = now; if (now - nextAdvance > 12f) Fail($"seat {(touchStep + 1) / TouchFilm.Plays.Length} never came free: {p.State}"); return; }
                if (now - touchAt < .6f) return;
                touchStep++; touchAt = now; touchCast = null; touchPower = 0f;
                touchBefore = (p.ChordCasts, p.HoldCasts, p.ApexCasts, p.ShotsFired, p.CastSerial);
                int seat = touchStep / TouchFilm.Plays.Length;
                if (seat == 0) TouchFilm.Play(touchStep % TouchFilm.Plays.Length); else LanSession.Broadcast("qa/touch-go", touchStep.ToString());
                stage = 2;
            }
            else if (stage == 2)
            {
                int seat = touchStep / TouchFilm.Plays.Length; var (what, kind) = TouchFilm.Plays[touchStep % TouchFilm.Plays.Length];
                var p = LanWorld.ForSeat(seat);
                touchCast ??= p.CastingSkill?.id;
                if (p.ShotsFired > touchBefore.shots) touchPower = Mathf.Max(touchPower, p.LastRangedPower);
                if (now - touchAt < 3.2f) return;
                var got = (chords: p.ChordCasts - touchBefore.chords, holds: p.HoldCasts - touchBefore.holds, peaks: p.ApexCasts - touchBefore.peaks, shots: p.ShotsFired - touchBefore.shots, casts: p.CastSerial - touchBefore.casts);
                string quick = p.CommandSkillOf("DF", 'J');
                bool good = kind switch { 'c' => got.chords == 1, 'h' => got.holds == 1, 'p' => got.peaks == 1, 'j' => got.shots > 0 && touchPower > 1.2f && got.casts == 0, _ => got.casts == 1 && got.chords + got.holds + got.peaks == 0 };
                string says = $"seat {seat} {p.Def.id}: {what}: {(good ? "cast" : "NOT CAST")} (chords {got.chords}, holds {got.holds}, peak {got.peaks}, shots {got.shots} at {touchPower:0.0}, casts {got.casts} {touchCast}; {p.State})";
                Debug.Log("[LanTest] touch: " + says);
                if (!good) touchFailed.Add(says);
                nextAdvance = touchAt = now; stage = 1;
            }
            else if (now >= nextAdvance)
            {
                if (touchFailed.Count > 0) { Fail(string.Join("; ", touchFailed)); return; }
                nextAdvance = now + .3f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                if (finishAcks.Count == count - 1) Pass();
            }
        }
        readonly List<string> touchFailed = new(), felt = new();
        readonly Dictionary<int, string> buzzFelt = new();
        int buzzStep = -1; Enemy buzzFoe;
        string TakeFelt() { string all = string.Join(" ", felt); felt.Clear(); return all; }

        // 手机震动: each player feels its own hero's hits and wounds and nobody else's; a boss's slam everyone feels. What the host should feel, what seat 1 should.
        static readonly (string what, string host, string guest)[] Buzzes = {
            ("nothing", "", ""), ("the guest's hero hits", "", "Hit"), ("the host's hero hits", "Hit", ""), ("the guest's hero is struck", "", "Hurt"), ("the host's hero is struck", "Hurt", ""),
            ("the guest's hero lets a charge go into it", "", "Heavy"), ("a boss's slam", "Quake", "Quake") };

        void BuzzTick(float now, LevelDirector level)
        {
            if (now < nextAdvance || !level) return;
            PlayerController host = LanWorld.ForSeat(0), guest = LanWorld.ForSeat(1);
            if (stage == 4)
            {
                if (!buzzFoe) buzzFoe = level.SpawnCampaignEnemy(System.Linq.Enumerable.First(Campaign.AllEnemies()), host.X + 3f, host.Depth);
                buzzStep++; stage = 5; nextAdvance = now + 1.5f; return;
            }
            if (stage == 5)
            {
                felt.Clear(); buzzFelt.Clear();
                switch (buzzStep)
                {
                    case 0: LanSession.Broadcast("qa/buzz-ask", ""); break;   // empties the guest's own list, too
                    case 1: Strike(guest, 1f); break;
                    case 2: Strike(host, 1f); break;
                    case 3: guest.TakeHit(1, guest.X + 1f, false, buzzFoe); break;
                    case 4: host.TakeHit(1, host.X + 1f, false, buzzFoe); break;
                    case 5: Strike(guest, 2f); break;
                    case 6: GameFeel.Quake(host.X, .4f, .3f); break;
                }
                stage = 6; nextAdvance = now + .8f; return;
            }
            if (stage == 6) { if (buzzStep > 0) LanSession.Broadcast("qa/buzz-ask", ""); stage = 7; nextAdvance = now + .8f; return; }
            if (!buzzFelt.TryGetValue(1, out string theirs)) { if (now - nextAdvance > 5f) Fail("the guest never said what it felt"); return; }
            string mine = TakeFelt(); var (what, wantMine, wantTheirs) = Buzzes[buzzStep];
            bool good = buzzStep == 0 || mine == wantMine && theirs == wantTheirs;
            string says = $"seat 0 and 1, {what}: host felt [{mine}], guest [{theirs}]: {(good ? "right" : "WRONG")}";
            Debug.Log("[LanTest] touch: " + says);
            if (!good) touchFailed.Add(says);
            stage = buzzStep + 1 < Buzzes.Length ? 4 : 3; nextAdvance = now;

            void Strike(PlayerController by, float charge) => DamageSystem.Deal(new DamagePacket { attacker = by, owner = by, source = DamageSource.Weapon, min = 1, max = 1, noCrit = true,
                reaction = new HitInfo { type = HitType.Light, shake = .04f, chargePower = charge } }, buzzFoe);
        }
    }
}
#endif
