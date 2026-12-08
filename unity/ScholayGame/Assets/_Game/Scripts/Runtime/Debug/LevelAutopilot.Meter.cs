using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // The bar over the head (0.2.0 M3 step 4, 主创 12-06): no words, only shapes. The lamps count what the bar is about
    // (two shells, six rounds, a charge in two halves), a special lamp has its own colour, and the 搓招 just made shows as
    // arrows and the gamepad button (A for J, B for K). Checked on what is drawn (DamageNumbers.LampsShown, GlyphsShown,
    // GlyphCells), through real presses.
    public partial class LevelAutopilot
    {
        // "Cyan Gold": the lamps over the hero's head from left to right as drawn; "hidden" when no bar shows.
        string Lamps() => DamageNumbers.LampsShown(p.MeterSeat) is { } lamps ? string.Join(" ", lamps) : "hidden";

        static string LampRow(params (MeterLamp lamp, int count)[] runs) =>
            string.Join(" ", runs.SelectMany(r => Enumerable.Repeat(r.lamp.ToString(), r.count)));

        IEnumerator MeterChecks(PracticeSkillBook row)
        {
            string hero = p.Def.id;
            if (hero == "rhino")
            {
                // the arrows go the way the keys were pressed on screen (numpad notation: 6 right, 4 left, 8 up, 2 down):
                // 前 and 后 against the way he faced at the first press; the button is the gamepad's, B for K
                string right = PlayerController.CommandMotion("后 上 前 + K", 1f), left = PlayerController.CommandMotion("后 上 前 + J", -1f),
                       sprint = PlayerController.CommandMotion("冲刺 + K", -1f), none = PlayerController.CommandMotion(null, 1f);
                Check(right == "486B" && left == "684A" && sprint == "<B" && none == null,
                    $"meter: a 搓招 becomes arrows by screen direction and the gamepad button (后 上 前 + K facing right {right}, 后 上 前 + J facing left {left}, 冲刺 + K facing left {sprint})");

                // every glyph keeps one size (主创: the arrows turn four ways now, maybe eight later): the eight directions,
                // both sprints and the four buttons sit in equal square cells at one pitch, each arrow pointing its way
                var probe = new MeterReading { command = "69874123<>ABCD" };
                DamageNumbers.ActionMeter(p.MeterSeat, p.transform.position, probe);
                var cells = DamageNumbers.GlyphCells(p.MeterSeat);
                float pitch = cells.Length > 1 ? cells[1].x - cells[0].x : 0f;
                bool even = cells.Length == 14 && pitch > 0f;
                for (int i = 0; i < cells.Length; i++)
                    even &= cells[i].size == cells[0].size && Mathf.Approximately(cells[i].size.x, cells[i].size.y)
                            && (i == 0 || Mathf.Abs(cells[i].x - cells[i - 1].x - pitch) < .01f);
                string ways = string.Join(" ", cells.Take(8).Select(c => Mathf.RoundToInt(c.points)));
                DamageNumbers.HideActionMeter(p.MeterSeat);
                Check(even && ways == "0 45 90 135 180 225 270 315",
                    $"meter: all 8 arrow directions, both sprints and the A B C D buttons take one square cell at one pitch (glyphs {cells.Length}, cell {(cells.Length > 0 ? cells[0].size : Vector2.zero)}, pitch {pitch:0.#}, arrows point {ways})");

                // 主创 12-06, second look: the lamps are not as tall as the 搓招 (half the old 20 px row), and the whole
                // bar, lamps and 搓招 alike, is see-through at 75% (half was too faint); the glyphs keep their size
                DamageNumbers.ActionMeter(p.MeterSeat, p.transform.position, new MeterReading { command = "6B" }.Bar(.5f, MeterLamp.Green));
                var look = DamageNumbers.MeterLook(p.MeterSeat);
                DamageNumbers.HideActionMeter(p.MeterSeat);
                Check(look.lamp > 0f && look.lamp <= 10.01f && 2f * look.lamp <= look.glyph &&
                      Mathf.Abs(look.lampAlpha - .75f) < .01f && Mathf.Abs(look.glyphAlpha - .75f) < .01f,
                    $"meter: the lamps are at most 10 px, under half a 搓招 cell, and lamps and 搓招 both show at 75% (lamp {look.lamp:0.#} px, glyph cell {look.glyph:0.#} px, alpha: lamps {look.lampAlpha:0.##}, 搓招 {look.glyphAlpha:0.##})");
            }

            // ---- 搓招 前 下 + K (the combo core): an arrow right, an arrow down and the B button over the head, no text
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            bool combos = GameSettings.ComboCommands;
            GameSettings.ComboCommands = true;
            var combo = Ready(row, PlayerController.ComboSlot);
            int uses = combo?.Uses ?? 0;
            p.Face(1f);
            p.ResetCombatCommands();
            p.SampleCombatDirections(Vector2.right);
            p.SampleCombatDirections(Vector2.zero);
            p.SampleCombatDirections(Vector2.down);
            bool fired = p.TryCombatCommand('K');
            GameSettings.ComboCommands = combos;
            yield return null;
            string glyphs = DamageNumbers.GlyphsShown(p.MeterSeat, out bool text);
            Capture($"inputs_meter_command_{hero}");
            yield return Until(() => combo == null || combo.Uses > uses, 1.5f);
            yield return Until(() => !Busy(p), 2.5f);
            Check(fired && combo != null && combo.Uses == uses + 1 && glyphs == "62B" && !text,
                $"meter: {hero} 前 下 + K casts {combo?.name} and the bar shows an arrow right, an arrow down and the B button, no text component (fired {fired}, uses +{(combo?.Uses ?? 0) - uses}, glyphs {glyphs ?? "none"}, text {text})");
            yield return Settle();
            d.ClearEnemies();

            // ---- 长按 J: a charge is two lamps filling one after the other, orange while filling and gold once full;
            // 打铁花's bat pulls out one ball per lamp, three. Buck's J belongs to his guns (the shells: LevelAutopilot.cs).
            if (hero == "gorilla") yield break;
            p.Teleport(0f, 1.2f, 1f);
            p.SetAmmo(p.Def.ammo);
            yield return null;
            int lamps = p.ChargeLamps;
            p.autoFire = true;
            yield return GameTime(PlayerController.RangedHoldThreshold + .12f);
            string filling = Lamps();
            yield return GameTime(PlayerController.RangedFullChargeTime);
            string full = Lamps();
            Capture($"inputs_meter_charge_{hero}");
            p.autoFire = false;
            yield return null;
            yield return Until(() => p.State == PlayerState.Free && !Busy(p), 2.5f);
            string want = lamps == 3 ? LampRow((MeterLamp.Gold, 1), (MeterLamp.Orange, 1), (MeterLamp.Off, 1))
                                     : LampRow((MeterLamp.Orange, 1), (MeterLamp.Off, 1));
            Check(filling == want && full == LampRow((MeterLamp.Gold, lamps)),
                $"meter: {hero} holding J fills {lamps} lamps one after the other, orange then gold (just past the threshold {filling}, want {want}; full {full})");
            yield return Settle();
        }

        // ---- the rhino's machines in their last seconds (0.2.0 M3 step 4). 主创 12-06: no bar over a car or the partner,
        // they flash by themselves as they already did (RhinoMachines.Lifetime: orange, a ring and a beep each second):
        // the 老爷车 in its last 2 s, a parked car and the partner in their last 3, never before. And standing in the
        // 老爷车 his own bar (a charge) is as high over his feet as on the floor: the cockpit lifts both.
        IEnumerator ExpiryChecks(PracticeSkillBook bar)
        {
            if (p.Def.id != "rhino") yield break;
            static bool Flashing(SpriteRenderer body) => body && body.color.b < .6f;   // WarningColor, against white
            static SpriteRenderer BodyOf(GameObject root) =>
                root && root.transform.Find("Body") is { } t ? t.GetComponent<SpriteRenderer>() : null;

            d.ClearEnemies();
            p.Teleport(-6f, 1.2f, 1f);
            d.SnapCamera();
            yield return Settle();

            // on the floor: how high over his feet a charge's bar stands
            p.autoFire = true;
            yield return GameTime(PlayerController.RangedHoldThreshold + .15f);
            float floorRise = DamageNumbers.MeterAnchorShown(p.MeterSeat) is { } a0 ? a0.y - p.Body.GroundPoint.y : -1f;
            p.autoFire = false;
            yield return null;
            yield return Until(() => p.State == PlayerState.Free && !Busy(p), 2.5f);
            yield return Settle();
            p.Teleport(-6f, 1.2f, 1f);
            yield return null;

            // real 空格+L into the 老爷车, and the same charge in the cockpit
            var ride = Ready(bar, PlayerController.RideSlot);
            int uses = ride?.Uses ?? 0;
            p.autoJumpPress = true; yield return null;
            yield return Until(() => p.AtJumpPeak, 1f);
            p.autoBackHopPress = true; yield return null;
            yield return Until(() => ride == null || ride.Uses > uses, 2f);
            yield return GameTime(.35f);   // the hop into the cockpit
            var machines = p.GetComponent<RhinoMachines>();
            bool aboard = machines && machines.Driving && RhinoMachines.StandsOnVehicle(p);
            var car = BodyOf(machines ? machines.VehicleRoot : null);
            p.autoFire = true;
            yield return GameTime(PlayerController.RangedHoldThreshold + .15f);
            float lift = p.Body.seatLift;
            float carRise = DamageNumbers.MeterAnchorShown(p.MeterSeat) is { } a1 ? a1.y - (p.Body.GroundPoint.y + lift) : -1f;
            Capture("inputs_expiry_roadster_charge");
            p.autoFire = false;
            yield return null;
            Check(aboard && lift > 1f && floorRise > 0f && Mathf.Abs(carRise - floorRise) < .1f,
                $"expiry: standing in the 老爷车 his charge bar stands as high over his feet as on the floor (aboard {aboard}, feet lifted {lift:0.00}, the bar {carRise:0.00} over them, on the floor {floorRise:0.00})");

            // the 老爷车: orange only in its last 2 s
            int early = 0, flashes = 0, plain = 0;
            float firstFlash = -1f;
            bool shot = false;
            while (machines && machines.VehicleRoot && machines.VehicleSecondsLeft > .05f)
            {
                float left = machines.VehicleSecondsLeft;
                bool on = Flashing(car);
                if (left > 2.05f) { if (on) early++; }
                else if (on)
                {
                    flashes++;
                    if (firstFlash < 0f) firstFlash = left;
                    if (!shot) { shot = true; Capture("inputs_expiry_roadster_flash"); }
                }
                else plain++;
                yield return null;
            }
            Check(car && early == 0 && flashes > 0 && plain > 0 && firstFlash <= 2.05f,
                $"expiry: the 老爷车 flashes orange only in its last 2 s (frames flashing before {early}; in the last 2 s {flashes} flashing and {plain} plain; first flash {firstFlash:0.00} s before the end)");
            yield return Until(() => !machines || !machines.VehicleRoot, 4f);
            yield return Until(() => p.State == PlayerState.Free && !Busy(p), 2.5f);
            yield return Settle();

            // a parked car and the partner (30 s each): orange only in their last 3 s. Their first 26 s run 8x fast.
            p.Teleport(-4f, 1.2f, 1f);
            yield return null;
            bool cast = RhinoMachines.Cast(p, "rhino.fumbo.ride.a") && RhinoMachines.Cast(p, "rhino.fumbo.summon.core");
            float ends = Time.time + RhinoMachines.MachineLifetime;
            machines = p.GetComponent<RhinoMachines>();
            yield return null;
            var parked = BodyOf(machines ? machines.VehicleRoot : null);
            var partner = BodyOf(GameObject.Find("rhino-machine-summon-core"));
            int earlyCar = 0, earlyPartner = 0, carOn = 0, carOff = 0, partnerOn = 0, partnerOff = 0;
            float scale = Time.timeScale;
            Time.timeScale = 8f;
            while (ends - Time.time > 4f && parked && partner)
            {
                if (Flashing(parked)) earlyCar++;
                if (Flashing(partner)) earlyPartner++;
                yield return null;
            }
            Time.timeScale = scale;
            shot = false;
            while (ends - Time.time > .05f && parked && partner)
            {
                bool c = Flashing(parked), q = Flashing(partner);
                if (ends - Time.time > 3.05f) { if (c) earlyCar++; if (q) earlyPartner++; }
                else
                {
                    if (c) carOn++; else carOff++;
                    if (q) partnerOn++; else partnerOff++;
                    if (c && q && !shot) { shot = true; Capture("inputs_expiry_parked_flash"); }
                }
                yield return null;
            }
            Check(cast && parked && partner && earlyCar == 0 && earlyPartner == 0 && carOn > 0 && carOff > 0 && partnerOn > 0 && partnerOff > 0,
                $"expiry: a parked car and the partner flash orange only in their last 3 s (cast {cast}; flashing before: car {earlyCar}, partner {earlyPartner}; in the last 3 s: car {carOn} flashing, {carOff} plain; partner {partnerOn} flashing, {partnerOff} plain)");
            yield return Until(() => !machines || (!machines.VehicleRoot && machines.PartnerId == null), 4f);
            Check(!machines || (!machines.VehicleRoot && machines.PartnerId == null),
                $"expiry: the car and the partner are gone at 30 s (car {(machines && machines.VehicleRoot ? "still there" : "gone")}, partner {(machines ? machines.PartnerId ?? "gone" : "gone")})");
            yield return Until(() => p.State == PlayerState.Free && !Busy(p), 2.5f);
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            d.SnapCamera();
            yield return null;
        }
    }
}
