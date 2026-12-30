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
        // "Purple White": the lamps over the hero's head from left to right as drawn; "hidden" when no bar shows.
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

                // 主创 12-06, second look: the bar is played down, drawn see-through at 75% (half was too faint), lamps
                // and 搓招 alike; since 12-19 the lamps are the hero's own meter, no taller than a 搓招 cell
                DamageNumbers.ActionMeter(p.MeterSeat, p.transform.position, new MeterReading { command = "6B" }.Bar(.5f, MeterLamp.Green));
                var look = DamageNumbers.MeterLook(p.MeterSeat);
                DamageNumbers.HideActionMeter(p.MeterSeat);
                Check(look.lamp > 0f && look.lamp <= look.glyph + .01f &&
                      Mathf.Abs(look.lampAlpha - .75f) < .01f && Mathf.Abs(look.glyphAlpha - .75f) < .01f,
                    $"meter: the hero's meter is no taller than a 搓招 cell, and meter and 搓招 both show at 75% (meter {look.lamp:0.#} px, glyph cell {look.glyph:0.#} px, alpha: meter {look.lampAlpha:0.##}, 搓招 {look.glyphAlpha:0.##})");
            }

            // ---- 第五张清单第 12 条 (主创 12-19): the hero's own meter instead of the lamp row (巴克 sunglasses, 牛犀犀 a
            // flask, 雅美 a chevron badge, 热烈 a fan of cards). A reading of as many lamps as it has cells lights them one
            // for one (a charge: white when full, orange filling from the bottom); any other count is shared out over the
            // cells by how much is lit (a cast bar half done)
            {
                var (wantArt, n) = hero switch { "gorilla" => ("buck", 2), "rhino" => ("rhino", 1), "giraffe" => ("yami", 3), _ => ("relie", 3) };
                static string Cells((MeterLamp lamp, float part)[] cells) =>
                    cells == null ? "none" : string.Join(" ", cells.Select(c => c.part <= 0f ? "Off" : $"{c.lamp}{c.part:0.##}"));
                DamageNumbers.ActionMeter(p.MeterSeat, p.transform.position, new MeterReading().Filling(n, n - .5f), hero);
                var (art, shapeFill) = DamageNumbers.ShapeShown(p.MeterSeat);
                string lampsUnder = Lamps();
                Capture($"inputs_meter_shape_{hero}");
                DamageNumbers.ActionMeter(p.MeterSeat, p.transform.position, new MeterReading().Bar(.5f, MeterLamp.Purple), hero);
                var (_, cast) = DamageNumbers.ShapeShown(p.MeterSeat);
                DamageNumbers.HideActionMeter(p.MeterSeat);
                string wantFill = string.Join(" ", Enumerable.Repeat("White1", n - 1).Append("Orange0.5"));
                string wantCast = string.Join(" ", Enumerable.Range(0, n).Select(i => Mathf.Clamp01(n * .5f - i) is var f && f > 0f ? $"Purple{f:0.##}" : "Off"));
                Check(art == wantArt && Cells(shapeFill) == wantFill && Cells(cast) == wantCast && lampsUnder == LampRow((MeterLamp.White, n - 1), (MeterLamp.Orange, 1)),
                    $"meter: {hero} has its own meter ({art ?? "none"}, want {wantArt}); {n} lamps fill its {n} cells one for one ({Cells(shapeFill)}, want {wantFill}; lamps {lampsUnder}), a cast bar half done is shared out over them ({Cells(cast)}, want {wantCast})");
            }

            // ---- 近战段数提示器 (主创 12-19): a counted melee move is one unit a stage in the hero's own picture (巴克 a fist,
            // 牛犀犀 a horn, 雅美 a dagger, 热烈 a palm) at one pitch round the middle, for any number of stages; thrown ones
            // out from the left, a finisher its own picture.
            {
                var (unit, pitch, apart) = hero switch { "gorilla" => ("buck", 13f, 15f), "rhino" => ("rhino", 14f, 16f), "giraffe" => ("yami", 11f, 14f), _ => ("relie", 13f, 15f) };
                string wrong = "";
                foreach (int n in new[] { 3, 4, 6, 10 })
                {
                    DamageNumbers.ActionMeter(p.MeterSeat, p.MeterAnchor, new MeterReading().Stages(n, n - 1, MeterLamp.Green, 1 << (n - 1)), hero);
                    var row6 = DamageNumbers.StagesShown(p.MeterSeat);
                    string wantUnits = string.Join(" ", Enumerable.Range(0, n).Select(i => $"melee-{unit}-{(i == 0 ? "out" : i == n - 1 ? "finish" : "lit")}"));
                    string drawn = row6 == null ? "none" : string.Join(" ", row6.Select(u => u.sprite));
                    bool placed = row6 != null && row6.Length == n && Mathf.Abs(row6[0].x + row6[n - 1].x) < .01f
                                  && Enumerable.Range(1, n - 1).All(i => Mathf.Abs(row6[i].x - row6[i - 1].x - pitch) < .01f);
                    if (drawn != wantUnits || !placed || DamageNumbers.ShapeShown(p.MeterSeat).art != null || DamageNumbers.MeterLook(p.MeterSeat).lamp > 28f)
                        wrong += $" [{n}: {drawn}, placed {placed}]";
                    if (n == 6) Capture($"inputs_meter_stages_{hero}");
                }
                // finishers side by side (少阴拳) stand further apart, so their rims stay clear
                DamageNumbers.ActionMeter(p.MeterSeat, p.MeterAnchor, new MeterReading().Stages(4, 4, MeterLamp.Purple, 0b1110), hero);
                var rims = DamageNumbers.StagesShown(p.MeterSeat);
                bool clear = rims != null && Mathf.Abs(rims[1].x - rims[0].x - apart) < .01f;
                // a ranged reading after it goes back to the hero's own ranged shape
                DamageNumbers.ActionMeter(p.MeterSeat, p.transform.position, new MeterReading().Bar(.5f, MeterLamp.Green), hero);
                bool back = DamageNumbers.StagesShown(p.MeterSeat) == null && DamageNumbers.ShapeShown(p.MeterSeat).art == unit;
                DamageNumbers.HideActionMeter(p.MeterSeat);
                Check(wrong == "" && clear && back,
                    $"meter: {hero}'s melee stages are one {unit} unit each, {pitch:0} px apart round the middle, 3, 4, 6 or 10 of them, finishers side by side {apart:0} px, and a ranged reading brings the ranged meter back ({(wrong == "" ? "all right" : "wrong:" + wrong)}, finishers {clear}, back {back})");
            }

            // a counted melee move and a ranged supply open together (牛犀犀 推山 + 火流星): one row, the last used shows
            if (hero == "rhino")
            {
                yield return Settle();
                p.Teleport(0f, 1.2f, 1f);
                var stance = p.Kit.PracticeSkill("rhino.tajriba.combo.a"); var balls = p.Kit.PracticeSkill("rhino.ustadi.rapid.a");
                string Shows() => DamageNumbers.StagesShown(p.MeterSeat) is { } s ? "stages" + s.Length : DamageNumbers.ShapeShown(p.MeterSeat).art ?? "none";
                stance.ReadyAt = balls.ReadyAt = 0f;
                p.UseSkillForTest(stance);
                yield return Until(() => p.Meter.melee, 2f);
                yield return null;
                string opened = Shows();
                yield return Until(() => !Busy(p), 2f);
                p.UseSkillForTest(balls);
                yield return Until(() => RhinoRapidBuff.Spending(p) && p.CastingSkill == null, 2.5f);
                yield return null; yield return null;
                string loaded = Shows();
                yield return Until(() => p.State == PlayerState.Free && !Busy(p), 2f);
                p.autoMeleePress = true; yield return null;
                yield return Until(() => RhinoStrikes.Busy(p), .5f);
                yield return null;
                string punched = Shows();
                bool both = RhinoRapidBuff.Spending(p);
                Check(opened == "stages6" && loaded == "rhino" && punched == "stages6" && both,
                    $"meter: 推山 and 火流星 open together share one row and the last used shows (推山 opened {opened}, 火流星 loaded {loaded}, a round of 推山 {punched}; both still open {both})");
                yield return Until(() => !RhinoStrikes.Busy(p), 2f);
                ComboStance.Withdraw(p);
                yield return Until(() => !RhinoRapidBuff.Spending(p), 18f);
            }

            // ---- 搓招 前 下 + K (the combo core): an arrow right, an arrow down and the B button over the head, no text
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            bool combos = GameSettings.ComboCommands;
            GameSettings.ComboCommands = true;
            var combo = Ready(row, p.TriggerSlot(PlayerController.ComboSlot));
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

            // ---- 长按 J: a charge is two lamps filling one after the other, orange while filling and white once full;
            // 打铁花's is one tube. Buck's J belongs to his guns (the shells: LevelAutopilot.cs).
            if (hero == "gorilla") yield break;
            p.Teleport(0f, 1.2f, 1f);
            p.SetAmmo(p.Def.ammo);
            yield return null;
            int lamps = p.ChargeLamps;
            p.autoFire = true;
            yield return GameTime(PlayerController.RangedHoldThreshold + .12f);
            string filling = Lamps();
            yield return GameTime(p.Def.chargeSeconds);
            string full = Lamps();
            Capture($"inputs_meter_charge_{hero}");
            p.autoFire = false;
            yield return null;
            yield return Until(() => p.State == PlayerState.Free && !Busy(p), 2.5f);
            // 打铁花 is one tube that fills with the hold (压炮, the lead 2026-12-11)
            string want = lamps == 1 ? LampRow((MeterLamp.Orange, 1)) : LampRow((MeterLamp.Orange, 1), (MeterLamp.Off, 1));
            Check(filling == want && full == LampRow((MeterLamp.White, lamps)),
                $"meter: {hero} holding J fills {lamps} lamps one after the other, orange then white (just past the threshold {filling}, want {want}; full {full})");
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
                root ? System.Array.Find(root.GetComponentsInChildren<SpriteRenderer>(), r => r.name == "Body") : null;   // the cars put together from parts have it further in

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
            var ride = Ready(bar, p.TriggerSlot(PlayerController.RideSlot));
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

            // a parked car (30 s): orange only in its last 3 s. The partner (15 s, 主创 12-21) comes out 15 s after the car, so
            // both run out together; it does not blow up any more, so it never flashes and jumps away when its time is up.
            // Everything until their last 4 s runs 8x fast.
            p.Teleport(-4f, 1.2f, 1f);
            yield return null;
            bool cast = RhinoMachines.Cast(p, "rhino.fumbo.ride.a");
            float ends = Time.time + RhinoMachines.MachineLifetime;
            machines = p.GetComponent<RhinoMachines>();
            float scale = Time.timeScale;
            Time.timeScale = 8f;
            while (ends - Time.time > RhinoMachines.SummonLifetime) yield return null;
            cast &= RhinoMachines.Cast(p, "rhino.fumbo.summon.core");
            yield return null;
            var parked = BodyOf(machines ? machines.VehicleRoot : null);
            var partner = BodyOf(GameObject.Find("rhino-machine-summon-core"));
            int earlyCar = 0, carOn = 0, carOff = 0, partnerOn = 0, partnerOff = 0;
            while (ends - Time.time > 4f && parked && partner)
            {
                if (Flashing(parked)) earlyCar++;
                if (Flashing(partner)) partnerOn++; else partnerOff++;
                yield return null;
            }
            Time.timeScale = scale;
            shot = false;
            while (ends - Time.time > .05f && parked && partner)
            {
                bool c = Flashing(parked), q = Flashing(partner);
                if (q) partnerOn++; else partnerOff++;
                if (ends - Time.time > 3.05f) { if (c) earlyCar++; }
                else
                {
                    if (c) carOn++; else carOff++;
                    if (c && !shot) { shot = true; Capture("inputs_expiry_parked_flash"); }
                }
                yield return null;
            }
            Check(cast && parked && partner && earlyCar == 0 && carOn > 0 && carOff > 0 && partnerOn == 0 && partnerOff > 0,
                $"expiry: a parked car flashes orange only in its last 3 s, the partner never (cast {cast}; car flashing before {earlyCar}, in the last 3 s {carOn} flashing, {carOff} plain; partner {partnerOn} flashing, {partnerOff} plain)");
            bool leaving = false;
            for (float t = 0f; t < 2f && !leaving; t += Time.deltaTime) { leaving = GameObject.Find("summon-leave rhino-hermit-crab"); yield return null; }
            Check(leaving, "expiry: when its time is up the partner jumps out of the picture");
            yield return Until(() => !machines || (!machines.VehicleRoot && machines.PartnerId == null), 4f);
            Check(!machines || (!machines.VehicleRoot && machines.PartnerId == null),
                $"expiry: the car (30 s) and the partner (15 s) are gone (car {(machines && machines.VehicleRoot ? "still there" : "gone")}, partner {(machines ? machines.PartnerId ?? "gone" : "gone")})");
            yield return Until(() => p.State == PlayerState.Free && !Busy(p), 2.5f);
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            d.SnapCamera();
            yield return null;
        }
    }
}
