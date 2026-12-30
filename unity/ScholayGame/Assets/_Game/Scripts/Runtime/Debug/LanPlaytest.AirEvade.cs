#if DEVELOPMENT_BUILD || UNITY_EDITOR
using UnityEngine;

namespace ScholayGame
{
    // `--scenario air-evade` (two players; planning 第一百四十段, PlayerController.AirEvade): the guest (巴克) jumps; at
    // the peak the host tells it to press L and keep it held, and it does so from its own machine. The guest's held L
    // reaches the host in world.move (coop25): the host keeps the wings out and the guest invulnerable while it is held
    // (blows land none, no HP lost) past the second the wings used to last, then the guest lets go and the host ends the
    // evade at once. A missed peak (the press reaching the host late) jumps again, up to three times.
    public sealed partial class LanPlaytest
    {
        const float EvadeHold = 1.6f;
        float evadeStep = -1f, evadeAt = -1f, evadeReleasedAt = -1f;
        int evadeTries, evadeBlows, evadeLanded, evadeHp, evadesBefore;
        bool evadeKept = true;

        void HandleAirEvade(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/evade") Debug.Log($"[LanTest] seat {sender} {payload}");
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/evade-jump") LanWorld.TestInput(Vector2.zero, jump: true);
            else if (kind == "qa/evade-l") LanWorld.TestInput(Vector2.zero, hop: true, hopHeld: true);   // held until let go
            else if (kind == "qa/evade-release")
            {
                LanWorld.TestInput(Vector2.zero, hopHeld: false);
                LanSession.SendHost("qa/evade", "let go of L");
                sentProof = true;
                LanSession.SendHost("qa/proof", "");
            }
        }

        void AirEvadeTick(float now)
        {
            if (ordinal != 0) return;
            var level = FindAnyObjectByType<LevelDirector>();
            var guest = LanWorld.ForSeat(1);
            if (stage == 0)
            {
                if (!level || !level.Player || !guest || !LanWorld.Ready || now - roomAt < 1.5f) return;
                Enemy.AiPaused = true;
                level.ClearEnemies();
                level.Player.Teleport(4f, 1.0f, 1f);
                guest.Teleport(0f, 1.6f, 1f);
                stage = 1;
                evadeStep = now + .5f;
            }
            else if (stage == 1 && now >= evadeStep)
            {   // jump: the guest presses Space on its machine
                if (guest.State != PlayerState.Free) { evadeStep = now + .2f; return; }
                if (++evadeTries > 3) { Fail($"the guest's L never reached the host at the jump's peak in {evadeTries - 1} jumps"); return; }
                var ride = guest.CampSkillBar?.At(guest.TriggerSlot(PlayerController.RideSlot))?.skill;
                if (ride != null) ride.ReadyAt = 0f;
                guest.ResetEvadeCooldown();
                evadesBefore = guest.Evades;
                LanSession.Broadcast("qa/evade-jump", "");
                Debug.Log($"[LanTest] air-evade: the guest ({guest.Def.id}) jumps, try {evadeTries}");
                stage = 2;
                evadeStep = now + 2f;
            }
            else if (stage == 2)
            {   // at the peak: the guest presses L and keeps it held
                if (guest.AtJumpPeak) { LanSession.Broadcast("qa/evade-l", ""); stage = 3; evadeStep = now + 1f; }
                else if (now >= evadeStep) { stage = 1; evadeStep = now + .5f; }
            }
            else if (stage == 3)
            {
                if (guest.Evades > evadesBefore)
                {
                    evadeAt = now; evadeHp = guest.Hp; stage = 4;
                    Debug.Log("[LanTest] air-evade: the evade began on the host");
                }
                else if (now >= evadeStep) { stage = 1; evadeStep = now + .5f; }   // missed the peak: once more
            }
            else if (stage == 4)
            {   // held: invulnerable, blows land none
                evadeKept &= guest.Evading && guest.Invulnerable;
                if (now - evadeAt > .2f + evadeBlows * .3f && evadeBlows < 4)
                {
                    evadeBlows++;
                    bool god = Dev.God;
                    Dev.SetGod(false);
                    if (guest.TakeHit(15, guest.X + guest.Facing * .6f, evadeBlows % 2 == 0)) evadeLanded++;
                    Dev.SetGod(god);
                }
                if (now - evadeAt >= EvadeHold)
                {
                    LanSession.Broadcast("qa/evade-release", "");
                    evadeReleasedAt = now; stage = 5; evadeStep = now + 1.5f;
                }
            }
            else if (stage == 5)
            {
                if (guest.Evading && now < evadeStep) return;
                float heldFor = guest.LastEvadeSeconds, after = now - evadeReleasedAt;
                bool wingsGone = !(guest.Kit is BuckKit buck && buck.Combat && buck.Combat.WingsOut);
                string result = $"held {heldFor:0.00} s (invulnerable throughout {evadeKept}, blows {evadeBlows} landed {evadeLanded}, " +
                    $"hp {evadeHp}→{guest.Hp}), ended {after:0.00} s after the guest let go (wings gone {wingsGone}), {evadeTries} jump(s)";
                Debug.Log("[LanTest] air-evade " + result);
                if (!evadeKept || evadeLanded > 0 || guest.Hp != evadeHp || guest.Evading || after > .6f || heldFor < EvadeHold - .1f)
                { Fail("the guest's held L did not keep or end the evade on the host: " + result); return; }
                stage = 6;
            }
            else if (stage == 6 && proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .3f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (stage == 6 && finishAcks.Count == count - 1) Pass();
        }
    }
}
#endif
