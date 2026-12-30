#if DEVELOPMENT_BUILD || UNITY_EDITOR
using UnityEngine;

namespace ScholayGame
{
    // `--scenario cheats` (two players; QuickCheats, 主创 12-21 「F2锁血 F3加经费」): the guest fires F2's lock and F3's
    // 经费 from its own machine (QuickCheats.Fire, what the fifth press does; batch players have no keyboard). The host
    // must take the lock for that seat only and pay the seat 500; blows and a tick of the guest's whole health then land
    // none, the host's own hero still takes them, and the guest's HUD row says locked and shows the 500. Then the guest
    // unlocks and one blow lands again.
    public sealed partial class LanPlaytest
    {
        float cheatStep;
        int cheatFunds, cheatHp, cheatLanded, cheatGuestFunds;
        string cheatGuestSaw;

        void HandleCheats(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/cheat") { cheatGuestSaw = payload; Debug.Log($"[LanTest] cheats: seat {sender} sees {payload}"); }
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/cheat-fire")
            {
                cheatGuestFunds = LevelHud.LocalCurrency;
                QuickCheats.Fire(0);
                QuickCheats.Fire(1);
            }
            else if (kind == "qa/cheat-look")
            {
                bool locked = LanWorld.LocalSeatHud?.locked ?? false;
                LanSession.SendHost("qa/cheat", $"locked {locked}, 经费 +{LevelHud.LocalCurrency - cheatGuestFunds}");
            }
            else if (kind == "qa/cheat-unlock") QuickCheats.Fire(0);
            else if (kind == "qa/cheat-done")
            {
                LanSession.SendHost("qa/cheat", "unlocked " + !(LanWorld.LocalSeatHud?.locked ?? false));
                sentProof = true;
                LanSession.SendHost("qa/proof", "");
            }
        }

        void CheatsTick(float now)
        {
            if (ordinal != 0) return;
            var level = FindAnyObjectByType<LevelDirector>();
            var guest = LanWorld.ForSeat(1);
            var host = level ? level.Player : null;
            if (stage == 0)
            {
                if (!level || !host || !guest || !LanWorld.Ready || now - roomAt < 1.5f) return;
                Enemy.AiPaused = true;
                level.ClearEnemies();
                Dev.SetGod(false);
                cheatFunds = RunState.For(guest)?.Currency ?? -1;
                LanSession.Broadcast("qa/cheat-fire", "");
                stage = 1; cheatStep = now + 5f;
            }
            else if (stage == 1)
            {
                int funds = RunState.For(guest)?.Currency ?? -1;
                if (QuickCheats.SeatLock[1] && funds == cheatFunds + QuickCheats.Funds)
                {
                    if (QuickCheats.SeatLock[0]) { Fail("the guest's F2 locked the host's hero too"); return; }
                    cheatHp = guest.Hp;
                    for (int i = 0; i < 4; i++) if (guest.TakeHit(20, guest.X + .6f, i == 3)) cheatLanded++;
                    if (guest.ApplyDamage(guest.Hp, new HitInfo { damage = guest.Hp, tick = true }, null)) cheatLanded++;
                    int hostHp = host.Hp;
                    bool hostHit = host.TakeHit(5, host.X + .6f, false);
                    Debug.Log($"[LanTest] cheats: host took the lock for seat 1 and paid it {cheatFunds}→{funds}; 5 blows on the " +
                              $"locked guest landed {cheatLanded}, hp {cheatHp}→{guest.Hp} {guest.State}; the host's own hero was hit {hostHit} ({hostHp}→{host.Hp})");
                    if (cheatLanded > 0 || guest.Hp != cheatHp || !guest.IsAlive || !hostHit) { Fail("the lock did not hold on the host"); return; }
                    LanSession.Broadcast("qa/cheat-look", "");
                    stage = 2; cheatStep = now + 3f;
                }
                else if (now >= cheatStep) Fail($"the host never took the guest's F2 / F3: lock {QuickCheats.SeatLock[1]}, 经费 {cheatFunds}→{funds}");
            }
            else if (stage == 2)
            {
                if (cheatGuestSaw == null) { if (now >= cheatStep) Fail("the guest never answered what it sees"); return; }
                if (cheatGuestSaw != $"locked True, 经费 +{QuickCheats.Funds}")
                {   // the HUD row and the 经费 reach the guest a moment after the host has them: ask again for 3 s
                    if (now >= cheatStep) { Fail("the guest's HUD does not show the lock or the 500: " + cheatGuestSaw); return; }
                    if (now >= nextAdvance) { cheatGuestSaw = null; nextAdvance = now + .3f; LanSession.Broadcast("qa/cheat-look", ""); }
                    return;
                }
                cheatGuestSaw = null;
                LanSession.Broadcast("qa/cheat-unlock", "");
                stage = 3; cheatStep = now + 5f;
            }
            else if (stage == 3)
            {
                if (QuickCheats.SeatLock[1]) { if (now >= cheatStep) Fail("the guest's second F2 never unlocked it"); return; }
                int hp = guest.Hp;
                bool hit = guest.TakeHit(10, guest.X + .6f, false);
                Debug.Log($"[LanTest] cheats: unlocked, one blow landed {hit} ({hp}→{guest.Hp})");
                if (!hit || guest.Hp >= hp) { Fail("unlocked, the guest still took no damage"); return; }
                stage = 4; cheatStep = now + .6f;   // the HUD row catches up
            }
            else if (stage == 4 && now >= cheatStep)
            {
                LanSession.Broadcast("qa/cheat-done", ""); stage = 5;
            }
            else if (stage == 5 && proofs.Count == count - 1 && now >= nextAdvance)
            {
                if (cheatGuestSaw != "unlocked True") { Fail("the guest's HUD still shows the lock: " + cheatGuestSaw); return; }
                nextAdvance = now + .3f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (stage == 5 && finishAcks.Count == count - 1) Pass();
        }
    }
}
#endif
