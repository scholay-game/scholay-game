using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    public partial class LevelAutopilot
    {
        // 空中 L is an evade (planning 第一百四十段, PlayerController.AirEvade): for each hero, 空格+L with L held keeps the
        // move going past where it used to end, blows meanwhile take no HP, and letting go ends it early (牛犀犀 jumps out of
        // the 老爷车 and the car blows up after its fuse, 主创 12-21; the wings fold, the fish come up).
        IEnumerator EvadeChecks()
        {
            bool paused = Enemy.AiPaused, god = Dev.God;
            RhinoMachines.FuseOffForTests = false;
            Enemy.AiPaused = true;
            d.ClearEnemies();
            string[] names = { "牛犀犀", "巴克", "雅美", "热烈" };
            for (int hero = 0; hero < 4; hero++)
            {
                yield return Until(() => p.State == PlayerState.Free, 2f);
                p.SwitchTo(hero);
                Check(p.CharIndex == hero, $"evade: {names[hero]}");
                yield return Settle();
                p.Teleport(-2f, 1.2f, 1f);
                p.Heal();
                yield return null;
                var ride = Ready(p.CampSkillBar, p.TriggerSlot(PlayerController.RideSlot));
                int uses = ride?.Uses ?? 0, evades = p.Evades;
                p.autoJumpPress = true; yield return null;
                yield return Until(() => p.AtJumpPeak, 1f);
                p.autoBackHopPress = true; p.autoHopHeld = true; yield return null;
                yield return Until(() => ride == null || ride.Uses > uses, 1f);

                // held 1.4 s: longer than any of the four moves lasted before
                int hp = p.Hp, blows = 0, landed = 0;
                bool kept = true;
                Dev.SetGod(false);
                for (float end = Time.time + 1.4f; Time.time < end; )
                {
                    kept &= p.Evading && p.Invulnerable;
                    if (Time.time > end - 1.2f + blows * .3f && blows < 4)
                    {
                        blows++;
                        if (p.TakeHit(15, p.X + p.Facing * .6f, blows % 2 == 0)) landed++;
                    }
                    yield return null;
                }
                Dev.SetGod(god);
                bool moveOn = MoveOn(p);
                Capture($"evade_hold_{p.Def.id}");
                float heldFor = p.EvadeSeconds;

                // let go: the evade ends early, well before the longest hold
                p.autoHopHeld = false;
                yield return Until(() => !p.Evading, 1.5f);
                bool ended = !p.Evading && p.LastEvadeSeconds < PlayerController.EvadeMaxSeconds - .5f;
                bool rhino = p.Def.id == "rhino";
                var machines = rhino ? p.GetComponent<RhinoMachines>() : null;
                int blasts = machines ? machines.Explosions : 0;
                yield return Until(() => !MoveOn(p), 1.5f);
                bool after = !MoveOn(p), fused = !rhino || machines && machines.RoadsterFuseLit;
                if (rhino)
                {   // the car left behind flashes for its fuse, then blows up
                    yield return Until(() => !machines || machines.Explosions > blasts, RhinoMachines.RoadsterFuse + 1f);
                    fused &= machines && machines.Explosions == blasts + 1 && machines.VehicleId == null;
                }
                Check(ride != null && ride.Uses == uses + 1 && p.Evades == evades + 1 && kept && moveOn && landed == 0 && p.Hp == hp && ended && after && fused,
                    $"evade: {names[hero]} 空格+L {ride?.name} held: invulnerable {kept} for {heldFor:0.00} s, move still on {moveOn}, " +
                    $"blows {blows} landed {landed}, hp {hp}→{p.Hp}; let go: ended {ended} after {p.LastEvadeSeconds:0.00} s, then move over {after}{(rhino ? $", the car's fuse burnt and it blew up {fused}" : "")}");

                // the next 空格+L waits EvadeCooldown
                if (p.Def.id == "rhino") { RhinoMachines.LeaveSeat(p); if (p.TryGetComponent<RhinoMachines>(out var m)) Destroy(m); yield return null; }
                yield return Settle();
                if (ride != null) ride.ReadyAt = 0f;
                int again = p.Evades;
                p.autoJumpPress = true; yield return null;
                yield return Until(() => p.AtJumpPeak, 1f);
                p.autoBackHopPress = true; yield return null;
                yield return GameTime(.2f);
                bool waited = PlayerController.EvadeCooldown <= .5f || p.Evades == again;
                Check(waited, $"evade: {names[hero]} the next 空格+L waits {PlayerController.EvadeCooldown:0.0} s after the evade (cast again {p.Evades - again})");
                yield return Settle();
                p.ResetEvadeCooldown();
            }
            Enemy.AiPaused = paused;
            RhinoMachines.FuseOffForTests = true;
            p.SwitchTo(0);
            yield return Settle();
        }

        // the move 空中 L rides on is still under way
        static bool MoveOn(PlayerController hero) => hero.Kit switch
        {
            RhinoKit => RhinoMachines.OnVehicle(hero),
            BuckKit buck => buck.Combat && buck.Combat.WingsOut,
            YamiKit yami => yami.Practice && yami.Practice.Diving,
            WizardKit wizard => wizard.Practice && wizard.Practice.Burrowing,
            _ => false,
        };
    }
}
