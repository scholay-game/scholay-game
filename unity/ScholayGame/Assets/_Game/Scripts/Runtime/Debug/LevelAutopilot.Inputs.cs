using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    public partial class LevelAutopilot
    {
        // 技能栏通用输入 (PlayerController.UniversalInput): each core of the row answers to its universal input through the
        // real controller, with the presses an automated player makes. The window lengths themselves and the slot labels
        // are pure checks in SkillRowCheck.
        IEnumerator UniversalInputChecks()
        {
            d.ClearEnemies();
            Enemy.AiPaused = true;
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(0);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.Heal();
            p.SetAmmo(p.Def.ammo);
            p.Teleport(0f, 1.2f, 1f);
            d.SnapCamera();
            yield return Wait(.3f);
            var bar = p.CampSkillBar;
            Check(bar != null, "inputs: the hero has the nine-slot row");
            if (bar == null) yield break;
            // batch-mode frames can be slower than the real window; the window is checked in SkillRowCheck
            float chordWindow = PlayerController.ChordWindow, chance = PlayerController.PassiveChance;
            PlayerController.ChordWindow = .25f;

            // ---- J+L: L starts the back-hop, J right after takes it back and casts the rapid core instead
            var rapid = Ready(bar, p.TriggerSlot(PlayerController.RapidSlot));
            int uses = rapid?.Uses ?? 0, chords = p.ChordCasts;
            float x0 = p.Body.x;
            p.autoBackHopPress = true; yield return null;
            bool hopped = p.State == PlayerState.Air;
            p.autoFirePress = true; yield return null;
            bool grounded = p.Body.height <= .01f && Mathf.Abs(p.Body.x - x0) < .05f;
            yield return Until(() => rapid == null || rapid.Uses > uses, 1.5f);
            Check(rapid != null && hopped && grounded && p.ChordCasts == chords + 1 && rapid.Uses == uses + 1,
                $"inputs: L then J casts slot 3 {rapid?.name} (J+L), taking back the back-hop (hopped {hopped}, back on the spot {grounded})");
            yield return Settle();
            yield return IaiMove(bar);

            // ---- K+L: K starts the swing, L right after cuts it and casts the combo core; no back-hop
            var combo = Ready(bar, p.TriggerSlot(PlayerController.ComboSlot));
            uses = combo?.Uses ?? 0; chords = p.ChordCasts;
            p.autoMeleePress = true; yield return null;
            bool swung = p.State == PlayerState.Melee;
            p.autoBackHopPress = true; yield return null;
            bool noHop = p.State != PlayerState.Air;
            yield return Until(() => combo == null || combo.Uses > uses, 1.5f);
            Check(combo != null && swung && noHop && p.ChordCasts == chords + 1 && combo.Uses == uses + 1,
                $"inputs: K then L casts slot 6 {combo?.name} (K+L) instead of the back-hop (swung {swung}, no hop {noHop}, chords +{p.ChordCasts - chords}, uses +{(combo?.Uses ?? 0) - uses})");
            yield return Settle();

            // ---- a guest's chord (LAN host): its L already started the back-hop here; its K+L, judged on its own
            // machine, takes the hop back the same way
            combo = Ready(bar, p.TriggerSlot(PlayerController.ComboSlot));
            uses = combo?.Uses ?? 0;
            p.autoBackHopPress = true; yield return null;
            bool queued = p.QueueLanChord(PlayerController.ComboSlot);
            yield return null;
            grounded = p.Body.height <= .01f;
            yield return Until(() => combo == null || combo.Uses > uses, 1.5f);
            Check(combo != null && queued && grounded && combo.Uses == uses + 1,
                $"inputs: a guest's K+L takes back its back-hop on the host too (queued {queued}, grounded {grounded}, uses +{(combo?.Uses ?? 0) - uses})");
            yield return Settle();

            // ---- 空格+L: L on the way up does nothing; L at the jump's peak casts the ride / transform core (a car
            // still parked from an earlier check is brought over, see below)
            var ride = Ready(bar, p.TriggerSlot(PlayerController.RideSlot));
            uses = ride?.Uses ?? 0;
            int apex = p.ApexCasts, interrupted = p.CastsInterrupted;
            string said = null; System.Action<string> listen = m => said = m;
            p.Notice += listen;
            p.autoJumpPress = true; yield return null;
            p.autoBackHopPress = true; yield return null;
            bool early = p.State == PlayerState.Air && p.ApexCasts == apex && !p.AtJumpPeak;
            yield return Until(() => p.AtJumpPeak, 1f);
            bool peak = p.AtJumpPeak;
            p.autoBackHopPress = true; yield return null;
            yield return Until(() => ride == null || ride.Uses > uses, 2f);
            p.Notice -= listen;
            string why = $"interrupted +{p.CastsInterrupted - interrupted}, said {said}, form {p.Forms.Current?.name}";
            Check(ride != null && early && peak && p.ApexCasts == apex + 1 && ride.Uses == uses + 1,
                $"inputs: L at the jump's peak casts slot 1 {ride?.name} (空格+L); L on the way up does nothing (early {early}, peak {peak}, apex +{p.ApexCasts - apex}, uses +{(ride?.Uses ?? 0) - uses}, {why})");
            yield return Settle();

            // ---- 空格+L for the rhino: the car lands under him and he drops into the seat; out of it again, the next
            // 空格+L brings the same parked car over instead of refusing (0.2.0 M2, third PR)
            var machines = p.Def.id == "rhino" ? p.GetComponent<RhinoMachines>() : null;
            if (p.Def.id == "rhino" && !machines) Check(false, $"inputs: 空格+L left the rhino a car ({ride?.name})");
            else if (machines)
            {
                yield return GameTime(.3f);   // the hop into the seat
                bool seated = machines.Driving && machines.VehicleId == ride?.id && RhinoMachines.OnVehicle(p);   // standing in the 老爷车
                Capture("inputs_apex_seat");
                RhinoMachines.LeaveSeat(p);
                yield return Settle();
                var parked = machines.VehicleRoot;
                bool left = !machines.Driving && parked;
                ride = Ready(bar, p.TriggerSlot(PlayerController.RideSlot));
                uses = ride?.Uses ?? 0;
                said = null;
                p.Notice += listen;
                p.autoJumpPress = true; yield return null;
                yield return Until(() => p.AtJumpPeak, 1f);
                p.autoBackHopPress = true; yield return null;
                yield return Until(() => ride == null || ride.Uses > uses, 2f);
                yield return GameTime(.3f);
                p.Notice -= listen;
                bool again = machines.Driving && machines.VehicleRoot == parked && parked;
                Check(ride != null && seated && left && again && ride.Uses == uses + 1,
                    $"inputs: 空格+L drops the rhino into the car's seat, and with the car parked the next 空格+L brings that car under him (seated {seated}, got out {left}, back in the same car {again}, uses +{(ride?.Uses ?? 0) - uses}, said {said})");
                RhinoMachines.LeaveSeat(p);
                Destroy(machines);
                yield return null;
                yield return Settle();
                yield return RoadsterBat(bar);
                yield return ExpiryChecks(bar);
            }

            // ---- 长按 K (接招): a tap is a swing; held past the threshold the hero takes the stance, and let go untouched
            // casts the plain technique core
            var tech = Ready(bar, p.TriggerSlot(PlayerController.TechniqueSlot));
            uses = tech?.Uses ?? 0;
            int holds = p.HoldCasts, bonuses = p.CatchBonusesTaken;
            p.autoMeleePress = true; p.autoMeleeHeld = true; yield return null;
            p.autoMeleeHeld = false;
            yield return GameTime(PlayerController.HoldMeleeSeconds + .1f);
            bool tapOnly = p.HoldCasts == holds && (tech == null || tech.Uses == uses) && !p.InCatchStance;
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);   // room ahead for 犀角顶's charge
            yield return null;
            p.autoMeleePress = true; p.autoMeleeHeld = true; yield return null;
            yield return GameTime(PlayerController.HoldMeleeSeconds + .05f);
            string meter = Lamps();   // [guard][攒劲]: the guard lamp lit purple, 攒劲 still out
            float released = p.X, facing = p.Facing;
            bool stance = p.InCatchStance;
            Capture("inputs_catch_stance");
            p.autoMeleeHeld = false; yield return null;
            yield return Until(() => tech == null || tech.Uses > uses, 1.5f);
            Check(tech != null && tapOnly && stance && meter == "Purple Off" && p.HoldCasts == holds + 1 && tech.Uses == uses + 1 &&
                  p.LastCatch == CatchResult.Plain && p.CatchBonusesTaken == bonuses,
                $"inputs: K held takes the 接招 stance and let go untouched casts slot 5 {tech?.name} plain, the bar over the head lights its guard lamp ({meter}); a tap only swings ({tapOnly}, stance {stance}, holds +{p.HoldCasts - holds}, uses +{(tech?.Uses ?? 0) - uses}, last {p.LastCatch}, bonus +{p.CatchBonusesTaken - bonuses})");
            yield return Settle();
            float charged0 = (p.X - released) * facing;
            Check(MoveCatch(p) == CatchResult.Plain && charged0 > RhinoStrikes.HornDash - .4f && charged0 < RhinoStrikes.HornDash + .4f,
                $"inputs: {tech?.name} let go untouched plays its plain version, a charge of about {RhinoStrikes.HornDash} (record {MoveCatch(p)}, charged {charged0:0.00})");

            // ---- 接招 精准: a blow as the stance forms does nothing, and the technique core goes off at once, stronger
            bool god = Dev.God;
            Dev.SetGod(false);
            p.Heal();
            tech = Ready(bar, p.TriggerSlot(PlayerController.TechniqueSlot));
            uses = tech?.Uses ?? 0;
            int precise = p.PreciseCatches, hp = p.Hp;
            bonuses = p.CatchBonusesTaken;
            p.autoMeleePress = true; p.autoMeleeHeld = true; yield return null;
            float until = Time.unscaledTime + 1f;
            while (!p.InCatchStance && Time.unscaledTime < until) yield return null;   // the frame it forms, not one later
            stance = p.InCatchStance;
            bool caught = stance && !p.TakeHit(12, p.X + p.Facing * .8f, false);
            yield return Until(() => tech == null || tech.Uses > uses, 1.5f);
            p.autoMeleeHeld = false;
            Check(tech != null && caught && p.Hp == hp && p.PreciseCatches == precise + 1 && tech.Uses == uses + 1 &&
                  p.LastCatch == CatchResult.Precise && p.CatchBonusesTaken == bonuses + 1,
                $"inputs: a blow as the 接招 stance forms is caught (精准): no damage, {tech?.name} goes off at once with the bonus (stance {stance}, caught {caught}, hp {hp}->{p.Hp}, uses +{(tech?.Uses ?? 0) - uses}, last {p.LastCatch}, bonus +{p.CatchBonusesTaken - bonuses})");
            Check(MoveCatch(p) == CatchResult.Precise, $"inputs: {tech?.name} plays its 精准 version (record {MoveCatch(p)})");
            yield return Settle();

            // ---- 接招 硬扛: a later blow lands at half without staggering and builds 攒劲; let go casts the stronger core
            p.Heal();
            tech = Ready(bar, p.TriggerSlot(PlayerController.TechniqueSlot));
            uses = tech?.Uses ?? 0;
            int tanked = p.TankedBlows;
            hp = p.Hp;
            bonuses = p.CatchBonusesTaken;
            p.autoMeleePress = true; p.autoMeleeHeld = true; yield return null;
            yield return Until(() => p.InCatchStance, 1f);
            yield return GameTime(PlayerController.CatchWindow + .05f);
            bool landed = p.InCatchStance && p.TakeHit(12, p.X + p.Facing * .8f, false);
            yield return null;
            bool braced = p.State == PlayerState.Free && p.InCatchStance && p.CatchCharge == 1;
            string charged = Lamps();   // 攒劲 lit white beside the guard
            Capture("inputs_catch_tanked");
            int lost = hp - p.Hp, cut = Mathf.Max(1, Mathf.RoundToInt(12 * (1f - PlayerController.CatchCut)));
            p.autoMeleeHeld = false; yield return null;
            yield return Until(() => tech == null || tech.Uses > uses, 1.5f);
            Dev.SetGod(god);
            Check(tech != null && landed && braced && lost == cut && charged == "Purple White" && p.TankedBlows == tanked + 1 &&
                  tech.Uses == uses + 1 && p.LastCatch == CatchResult.Tanked && p.CatchBonusesTaken == bonuses + 1,
                $"inputs: a blow later in the stance is taken (硬扛): {lost} of 12 (want {cut}), no stagger, 攒劲, and let go casts {tech?.name} with the bonus (braced {braced}, bar {charged}, uses +{(tech?.Uses ?? 0) - uses}, last {p.LastCatch}, bonus +{p.CatchBonusesTaken - bonuses})");
            Check(MoveCatch(p) == CatchResult.Tanked, $"inputs: {tech?.name} plays its 硬扛 version (record {MoveCatch(p)})");
            p.Heal();
            yield return Settle();

            // ---- 被动: a kill of a normal enemy adds one follower of the summon core, no key and no cooldown; at most
            // MaxFollowers each
            var summon = Ready(bar, p.TriggerSlot(PlayerController.SummonSlot));
            uses = summon?.Uses ?? 0;
            p.ClearFollowers();
            int added = p.FollowersAdded;
            PlayerController.PassiveChance = 1f;
            PlayerController.PassiveInAutopilot = true;
            var grunt = d.SpawnEnemy(p.X + 2f, p.Depth, 1);
            yield return null;
            yield return FireUntil(() => !grunt || !grunt.Alive, 3f);
            yield return Until(() => p.Followers > 0, 1f);
            bool joined = p.Followers == 1 && p.FollowersAdded == added + 1;
            PlayerController.PassiveInAutopilot = false;
            bool second = p.AddFollower(null), third = p.AddFollower(null), fourth = p.AddFollower(null);
            int count = p.Followers;
            yield return GameTime(.3f);
            Capture($"inputs_followers_{p.Def.id}");
            Check(summon != null && grunt && !grunt.Alive && joined && second && third && !fourth && count == PlayerController.MaxFollowers &&
                  p.Followers == count && summon.Uses == uses,
                $"inputs: killing a grunt adds a follower of slot 2 {summon?.name} (被动) without a key; the {PlayerController.MaxFollowers}rd is the last (killed {grunt && !grunt.Alive}, joined {joined}, then {second}/{third}/{fourth}, on the field {p.Followers}, uses +{(summon?.Uses ?? 0) - uses})");
            p.ClearFollowers();
            yield return null;
            Check(p.Followers == 0, $"inputs: the followers can be sent away (left {p.Followers})");
            PlayerController.PassiveChance = chance;
            yield return Settle();
            d.ClearEnemies();
            yield return XiliuForms();
            yield return MeterChecks(bar);

            // ---- the other three heroes: their own technique core takes the 硬扛 bonus, and their summon core gives
            // followers up to the cap
            for (int hero = 1; hero < CharacterDef.Roster.Count; hero++)
            {
                yield return Until(() => p.State == PlayerState.Free, 2f);
                bool switched = p.SwitchTo(hero);
                yield return Until(() => p.State == PlayerState.Free, 2f);
                yield return Wait(.2f);
                var row = p.CampSkillBar;
                var move = row != null ? Ready(row, p.TriggerSlot(PlayerController.TechniqueSlot)) : null;
                uses = move?.Uses ?? 0;
                bonuses = p.CatchBonusesTaken;
                Dev.SetGod(false);
                p.Heal();
                hp = p.Hp;
                p.autoMeleePress = true; p.autoMeleeHeld = true; yield return null;
                yield return Until(() => p.InCatchStance, 1f);
                yield return GameTime(PlayerController.CatchWindow + .05f);
                landed = p.InCatchStance && p.TakeHit(12, p.X + p.Facing * .8f, false);
                yield return null;
                braced = p.State == PlayerState.Free && p.InCatchStance;
                lost = hp - p.Hp;
                p.autoMeleeHeld = false; yield return null;
                yield return Until(() => move == null || move.Uses > uses, 1.5f);
                Dev.SetGod(god);
                p.Heal();
                Check(switched && move != null && landed && braced && lost == cut && move.Uses == uses + 1 &&
                      p.LastCatch == CatchResult.Tanked && p.CatchBonusesTaken == bonuses + 1,
                    $"inputs: {p.Def.id} 硬扛 in 接招 ({lost} of 12) and let go casts {move?.name} with the bonus (switched {switched}, landed {landed}, braced {braced}, uses +{(move?.Uses ?? 0) - uses}, last {p.LastCatch}, bonus +{p.CatchBonusesTaken - bonuses})");
                Check(MoveCatch(p) == CatchResult.Tanked, $"inputs: {p.Def.id} {move?.name} plays its 硬扛 version (record {MoveCatch(p)})");
                yield return Until(() => !Busy(p), 2f);   // K held during Buck's shoulder is his, not a stance
                yield return Settle();
                if (row != null)
                {
                    yield return PreciseCatchMove(row);
                    yield return IaiMove(row);
                }
                // a live grunt stands in for the one that fell: the followers appear on it (Relie's is drawn from it)
                p.ClearFollowers();
                var foe = d.SpawnEnemy(p.X + 2f, p.Depth, 1);
                yield return null;
                bool first = p.AddFollower(foe);
                second = p.AddFollower(foe); third = p.AddFollower(foe);
                fourth = p.AddFollower(foe);
                count = p.Followers;
                yield return GameTime(.4f);
                Capture($"inputs_followers_{p.Def.id}");
                p.ClearFollowers();
                d.ClearEnemies();
                yield return null;
                Check(first && second && third && !fourth && count == PlayerController.MaxFollowers && p.Followers == 0,
                    $"inputs: {p.Def.id} gets followers of {row?.At(p.TriggerSlot(PlayerController.SummonSlot))?.skill?.name} up to {PlayerController.MaxFollowers} ({first}/{second}/{third}/{fourth}, {count} on the field, {p.Followers} after clearing)");
                if (row == null) continue;
                yield return ComboCoreMoves(row);
                yield return MeterChecks(row);
                if (p.Def.id == "gorilla") yield return BuckMoves(row);
                if (p.Def.id is "giraffe" or "zebra")
                {
                    yield return ApexDive(row);
                    yield return AimBrokenByKnockdown();
                }
            }
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(0);
            PlayerController.ChordWindow = chordWindow;
            yield return Settle();
        }

        // J+L 居合 (0.2.0 M3): the rapid core strikes the dummy in front while the hero hops back a small step, shorter
        // and lower than the L back-hop (IaiHop: about 1.9 back and .29 high, against 3.2 and .48), and lands free.
        // Relie's 剑挑 launches the dummy in front with the staff and a second one farther on with the crescent.
        IEnumerator IaiMove(PracticeSkillBook row)
        {
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var iai = Ready(row, p.TriggerSlot(PlayerController.RapidSlot));
            int uses = iai?.Uses ?? 0;
            var dummy = d.SpawnEnemy(p.X + 1.2f, p.Depth, 500);
            var far = p.Def.id == "zebra" ? d.SpawnEnemy(p.X + 4f, p.Depth, 500) : null;
            yield return null;
            int hp = dummy ? dummy.hp : 0, farHp = far ? far.hp : 0;
            float from = p.X, highest = 0f, back = 0f;
            p.autoBackHopPress = true; yield return null;
            p.autoFirePress = true; yield return null;
            yield return Until(() => iai == null || iai.Uses > uses, 1.5f);
            float cast = Time.time;
            bool early = false, late = false;
            for (float end = Time.time + .9f; Time.time < end; )   // the clips run .40-.55 s
            {
                highest = Mathf.Max(highest, p.Body.height);
                back = Mathf.Max(back, from - p.X);
                // just after the release (.09-.22 s into the clips) and a little later: the sparks, shots, arrow, crescent
                if (!early && Time.time - cast >= .24f) { early = true; Capture($"inputs_iai_{p.Def.id}_a"); }
                if (!late && Time.time - cast >= .36f) { late = true; Capture($"inputs_iai_{p.Def.id}_b"); }
                yield return null;
            }
            yield return Until(() => !Busy(p), 2f);
            yield return Settle();
            int dealt = dummy ? hp - dummy.hp : 0, farDealt = far ? farHp - far.hp : 0;
            int crescent = p.Kit is WizardKit wizard && wizard.Practice ? wizard.Practice.CrescentHits : 0;
            bool ok = iai != null && iai.Uses == uses + 1 && p.Body.height <= 0f && p.State == PlayerState.Free;
            Check(ok && back > IaiHop.Retreat - .3f && back < IaiHop.Retreat + .2f && highest > .18f && highest < .4f && dealt > 0 &&
                  (!far || crescent > 0 && farDealt > 0),
                $"inputs: {p.Def.id} J+L {iai?.name} strikes the dummy and hops about {IaiHop.Retreat} back, {IaiHop.Lift} high (back {back:0.00}, top {highest:0.00}, dealt {dealt}, crescent {crescent}/{farDealt}, uses +{(iai?.Uses ?? 0) - uses}, ends {p.State} at {p.Body.height:0.00})");
            d.ClearEnemies();
            yield return null;
        }

        // 接招 精准 against a real attacker: the technique core plays its own 精准 version (M3), and Relie's 爆炸符 goes
        // onto the one who struck.
        IEnumerator PreciseCatchMove(PracticeSkillBook row)
        {
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var move = Ready(row, p.TriggerSlot(PlayerController.TechniqueSlot));
            int uses = move?.Uses ?? 0, precise = p.PreciseCatches;
            var foe = d.SpawnEnemy(p.X + .9f, p.Depth, 500);
            yield return null;
            bool god = Dev.God;
            Dev.SetGod(false);
            p.Heal();
            int hp = p.Hp;
            p.autoMeleePress = true; p.autoMeleeHeld = true; yield return null;
            float until = Time.unscaledTime + 1f;
            while (!p.InCatchStance && Time.unscaledTime < until) yield return null;   // the frame it forms
            bool caught = p.InCatchStance && foe && !p.TakeHit(12, foe.X, false, foe);
            yield return Until(() => move == null || move.Uses > uses, 1.5f);
            p.autoMeleeHeld = false;
            Dev.SetGod(god);
            var record = MoveCatch(p);
            bool onStriker = p.Def.id != "zebra" || p.Kit is WizardKit wizard && wizard.Practice && wizard.Practice.LastSealTarget == foe;
            yield return Until(() => !Busy(p), 2f);
            yield return Settle();
            Check(move != null && caught && p.Hp == hp && move.Uses == uses + 1 && p.PreciseCatches == precise + 1 &&
                  record == CatchResult.Precise && onStriker,
                $"inputs: {p.Def.id} 精准 接招 against a real blow plays {move?.name}'s 精准 version (caught {caught}, hp {hp}->{p.Hp}, uses +{(move?.Uses ?? 0) - uses}, record {record}, talisman on the striker {onStriker})");
            p.Heal();
            d.ClearEnemies();
            yield return null;
        }

        // How the technique core's own move took the last 长按 K (犀角顶, 铁山靠, 侧身挑弓, 爆炸符).
        static CatchResult? MoveCatch(PlayerController hero) => hero.Def.id switch
        {
            "rhino" => hero.rhinoStrikes ? hero.rhinoStrikes.LastHorn : null,
            "gorilla" => hero.Kit is BuckKit buck && buck.Combat ? buck.Combat.LastShoulder : null,
            "giraffe" => hero.Kit is YamiKit yami && yami.Practice ? yami.Practice.LastBowFlick : null,
            "zebra" => hero.Kit is WizardKit wizard && wizard.Practice ? wizard.Practice.LastSeal : null,
            _ => null
        };

        // K+L goes off at once (0.2.0 M3, 只换触发). Buck's one-hand flip carries him a short way forward and knocks the
        // dummy down; Yami's 后撩踢 (主创 12-21) takes a half step in, no hop, and kicks the dummy away. Relie's
        // 两仪掌法 has its own check (YinYangPalms).
        IEnumerator ComboCoreMoves(PracticeSkillBook row)
        {
            if (p.Def.id == "zebra")
            {
                yield return YinYangPalms(row);
                yield break;
            }
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var combo = Ready(row, p.TriggerSlot(PlayerController.ComboSlot));
            int uses = combo?.Uses ?? 0;
            var dummy = d.SpawnEnemy(p.X + 1.2f, p.Depth, 500);
            yield return null;
            int hp = dummy ? dummy.hp : 0;
            float from = p.X, highest = 0f;
            bool downed = false, launched = false;
            p.autoMeleePress = true; yield return null;
            p.autoBackHopPress = true; yield return null;
            yield return Until(() => combo == null || combo.Uses > uses, 1.5f);
            for (float end = Time.time + .7f; Time.time < end; )   // the flip runs .59 s, the kick .34 s
            {
                highest = Mathf.Max(highest, p.Body.height);
                downed |= dummy && dummy.State is EnemyState.Down or EnemyState.Air;
                launched |= dummy && dummy.State == EnemyState.Air;
                yield return null;
            }
            yield return Until(() => !Occupied(p), 2f);
            yield return Settle();
            float moved = p.X - from;
            int dealt = dummy ? hp - dummy.hp : 0;
            bool ok = combo != null && combo.Uses == uses + 1 && p.Body.height <= 0f && p.State == PlayerState.Free;
            string what = $"{p.Def.id} K+L {combo?.name}: moved {moved:0.00}, top {highest:0.00}, dealt {dealt}, downed {downed}, launched {launched}, uses +{(combo?.Uses ?? 0) - uses}";
            if (p.Def.id == "gorilla")
                Check(ok && moved > .95f && moved < 1.4f && dealt > 0 && downed, $"inputs: {what}; the flip carries him about 1.2 forward and knocks the dummy down");
            else if (p.Def.id == "giraffe")
                Check(ok && moved > .2f && moved < .75f && highest < .05f && dealt > 0 && launched,
                    $"inputs: {what}; a half step in (about {YamiPracticeCombat.BackKickStep:0.0}, no hop) and the kick sends the dummy away");
            else
                Check(ok, $"inputs: {what}");
            d.ClearEnemies();
            yield return null;
        }

        // 两仪掌法 (Relie's K+L, 0.2.0 M3; WizardPractice.Palms.cs), through real K and K+L presses on a grunt held a
        // step in front:
        //   阴: each K lays one 阴 first and keeps 1/8 less of itself per 阴 there, so the 8th and later deal nothing;
        //   阳: K+L slides her about YangSlide forward and the palm deals 40 + 24 per 阴 (x the skill's power), then clears them;
        //   an enemy that takes no K for 3 seconds drops its 阴, and the next K starts over at 7/8.
        IEnumerator YinYangPalms(PracticeSkillBook row)
        {
            var palms = p.Kit is WizardKit relie ? relie.Practice : null;
            var combo = Ready(row, p.TriggerSlot(PlayerController.ComboSlot));
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var foe = d.SpawnEnemy(p.X + .9f, p.Depth, 4000);
            yield return null;
            var hits = new System.Collections.Generic.List<HitEvent>();
            void Record(HitEvent e) { if (ReferenceEquals(e.owner, p) && ReferenceEquals(e.target, foe)) hits.Add(e); }
            CombatEvents.Hit += Record;
            try
            {
                // ---- 阴: nine single K taps, each a fresh first swing
                int full = p.Def.meleeDamage;
                bool scaled = palms, dealtOk = true, eachLanded = true;
                string log = "";
                for (int k = 1; k <= WizardPractice.YinLayers + 1; k++)
                {
                    yield return Until(() => p.State == PlayerState.Free, 1.5f);
                    p.Teleport(0f, 1.2f, 1f);
                    foe.Teleport(.9f, 1.2f);
                    yield return null;
                    int before = hits.Count;
                    p.autoMeleePress = true; yield return null;
                    yield return Until(() => hits.Count > before, 1f);
                    if (hits.Count <= before) { eachLanded = false; log += $" {k}:miss"; continue; }
                    var hit = hits[hits.Count - 1];
                    float want = 1f - Mathf.Min(k, WizardPractice.YinLayers) / (float)WizardPractice.YinLayers;
                    float scale = palms ? palms.LastYinScale : -1f;
                    scaled &= Mathf.Abs(scale - want) < .001f;
                    // the swing's roll, then the hero's damage, the grunt's damage taken and a crit, as DamageSystem.Deal does
                    float m = p.Stats.Get(Stat.Damage) * foe.Stats.Get(Stat.DamageTaken) * (hit.crit ? p.Stats.Get(Stat.CritDamage) : 1f);
                    int lo = Mathf.RoundToInt(Mathf.Max(1, full - 4) * want), hi = Mathf.RoundToInt((full + 4) * want);
                    dealtOk &= want <= 0f ? hit.damage == 0 :
                        hit.damage >= Mathf.Max(1, Mathf.RoundToInt(lo * m)) - 1 && hit.damage <= Mathf.RoundToInt(hi * m) + 1;
                    log += $" {k}:{hit.damage}{(hit.crit ? "!" : "")}";
                }
                int stacked = WizardPractice.YinOn(foe);
                Check(palms && eachLanded && scaled && dealtOk && stacked == WizardPractice.YinLayers,
                    $"inputs: zebra 两仪掌法 阴: each K lays a 阴 and keeps 1/8 less of itself per 阴, nothing from the 8th on (damage{log}; {stacked} 阴 on the grunt, scales {(scaled ? "ok" : "wrong")})");

                // ---- 阳: K+L with the grunt two steps off, so the palm slides her the whole step before it lands
                yield return Until(() => p.State == PlayerState.Free, 1.5f);
                p.Teleport(0f, 1.2f, 1f);
                foe.Teleport(2.1f, 1.2f);
                yield return null;
                int uses = combo?.Uses ?? 0, beforePalm = hits.Count;
                float from = p.X, power = RunSkillTuning.Power(p.RunSkillLevel(WizardPractice.PalmsId));
                bool shown = false, captured = false;
                p.autoMeleePress = true; yield return null;
                p.autoBackHopPress = true; yield return null;
                yield return Until(() => combo == null || combo.Uses > uses, 1.5f);
                float until = Time.time + 1.5f, castAt = Time.time, landedIn = -1f;
                do
                {
                    bool pose = p.View.clip && p.View.clip.id == WizardPractice.YangPalmClip;
                    shown |= pose;
                    if (landedIn < 0f && hits.Count > beforePalm) landedIn = Time.time - castAt;
                    if (pose && !captured && p.View.frame >= 4) { captured = true; Capture("inputs_yang_palm"); }
                    yield return null;
                } while (Occupied(p) && Time.time < until);
                yield return Until(() => !Occupied(p), 2f);
                float moved = p.X - from;
                var palm = hits.Count > beforePalm ? hits[hits.Count - 1] : default;
                float pm = p.Stats.Get(Stat.Damage) * foe.Stats.Get(Stat.DamageTaken) * (palm.crit ? p.Stats.Get(Stat.CritDamage) : 1f);
                int expect = Mathf.Max(1, Mathf.RoundToInt(Mathf.RoundToInt(
                    (WizardPractice.YangBase + WizardPractice.YangPerLayer * WizardPractice.YinLayers) * power) * pm));
                int setOff = palms ? palms.YangPalmLayers : -1, left = WizardPractice.YinOn(foe);
                Check(combo != null && combo.Uses == uses + 1 && shown && moved > WizardPractice.YangSlide - .15f &&
                      moved < WizardPractice.YangSlide + .1f && hits.Count > beforePalm && Mathf.Abs(palm.damage - expect) <= 1 &&
                      setOff == WizardPractice.YinLayers && left == 0 && landedIn >= 0f && landedIn <= WizardPractice.YangWindup + .1f,
                    $"inputs: zebra K+L 阳掌 lands {landedIn:0.00} s after the press (about {WizardPractice.YangWindup}), slides {moved:0.00} (about {WizardPractice.YangSlide}) and sets off {setOff} 阴 for {palm.damage}{(palm.crit ? "!" : "")} (expect {expect}), {left} left (clip shown {shown}, uses +{(combo?.Uses ?? 0) - uses})");

                // ---- an enemy that takes no K for 3 seconds drops its 阴; the next K starts over at 7/8
                yield return Settle();
                for (int k = 0; k < 2; k++)
                {
                    yield return Until(() => p.State == PlayerState.Free, 1.5f);
                    p.Teleport(0f, 1.2f, 1f);
                    foe.Teleport(.9f, 1.2f);
                    yield return null;
                    int before = hits.Count;
                    p.autoMeleePress = true; yield return null;
                    yield return Until(() => hits.Count > before, 1f);
                }
                int laid = WizardPractice.YinOn(foe);
                yield return GameTime(2.6f);
                int kept = WizardPractice.YinOn(foe);
                yield return GameTime(.6f);
                int gone = WizardPractice.YinOn(foe);
                yield return Until(() => p.State == PlayerState.Free, 1.5f);
                p.Teleport(0f, 1.2f, 1f);
                foe.Teleport(.9f, 1.2f);
                yield return null;
                int last = hits.Count;
                p.autoMeleePress = true; yield return null;
                yield return Until(() => hits.Count > last, 1f);
                float again = palms ? palms.LastYinScale : -1f;
                int anew = WizardPractice.YinOn(foe);
                Check(laid == 2 && kept == 2 && gone == 0 && hits.Count > last && Mathf.Abs(again - 7f / 8f) < .001f && anew == 1,
                    $"inputs: zebra 阴 lasts 3 s after the last K ({laid} laid, {kept} at 2.6 s, {gone} at 3.2 s) and the next K starts over at 7/8 ({again:0.###}, {anew} 阴)");

                // ---- 少阳拳 (no words in play, the lead 12-18; a ComboStance since 12-21): its four segments show as the
                // stance's lamps over her head, three green (black fists) and a white finisher, the first going out as it
                // lands; the black fist lays one 阴
                yield return Until(() => p.State == PlayerState.Free && !Occupied(p), 2f);
                var yang = p.Kit.PracticeSkill("zebra.tajriba.combo.a");
                if (yang != null) yang.ReadyAt = 0f;
                bool castFists = yang != null && p.UseSkillForTest(yang);
                yield return Until(() => p.CastingSkill == null && p.Meter.lamps == 4, 2.5f);
                string LampRow()
                {
                    var m = p.Meter; string row = "";
                    for (int i = 0; i < m.lamps; i++) row += m.LampAt(i, out _).ToString()[0];
                    return row;
                }
                string atCast = LampRow();
                p.Teleport(0f, 1.2f, 1f);
                foe.Teleport(.9f, 1.2f);
                yield return null;
                int beforeFist = hits.Count, yinBefore = WizardPractice.YinOn(foe);
                p.autoMeleePress = true; yield return null;
                yield return Until(() => hits.Count > beforeFist, 1f);
                yield return null;
                string afterFirst = LampRow();
                int yinLaid = WizardPractice.YinOn(foe) - yinBefore;
                string palmsDrawn = DamageNumbers.StagesShown(p.MeterSeat) is { } units ? string.Join(" ", units.Select(u => u.sprite)) : "none";
                yield return Until(() => p.State == PlayerState.Free, 1.5f);
                Capture("inputs_meter_fists");
                Check(castFists && atCast == "GGGW" && afterFirst == "OGGW" && yinLaid == 1 &&
                      palmsDrawn == "melee-relie-out melee-relie-lit melee-relie-lit melee-relie-finish",
                    $"inputs: zebra 少阳拳 shows its four segments as stance lamps, the white fist the finisher, and a black fist lays one 阴 (at the cast {atCast}, after the first fist {afterFirst}; want GGGW then OGGW; 阴 +{yinLaid}; drawn {palmsDrawn})");
                ComboStance.Withdraw(p);
            }
            finally { CombatEvents.Hit -= Record; }
            yield return Settle();
            d.ClearEnemies();
            yield return null;
        }

        // 空格+L for the transform cores: from the jump's peak Yami's archerfish and Relie's water spirit dive forward
        // and down into the floor instead of snapping to it (or, for Relie, staying up there).
        IEnumerator ApexDive(PracticeSkillBook row)
        {
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var dive = Ready(row, p.TriggerSlot(PlayerController.RideSlot));
            int uses = dive?.Uses ?? 0;
            p.autoJumpPress = true; yield return null;
            yield return Until(() => p.AtJumpPeak, 1f);
            p.autoBackHopPress = true; yield return null;
            yield return Until(() => dive == null || dive.Uses > uses, 1f);
            float from = p.X, high = p.Body.height, lowest = high;
            bool cast = dive != null && dive.Uses == uses + 1;
            for (float end = Time.time + .45f; Time.time < end; )
            {
                lowest = Mathf.Min(lowest, p.Body.height);
                yield return null;
            }
            Capture($"inputs_apex_dive_{p.Def.id}");
            yield return Until(() => !Occupied(p), 2.5f);   // under the floor she counts as grounded: wait out the form
            yield return Settle();
            float travel = p.X - from;
            Check(cast && high > .8f && lowest <= .01f && travel > 1.5f && p.Body.height <= 0f && p.State == PlayerState.Free,
                $"inputs: {p.Def.id} 空格+L {dive?.name} dives from the jump's peak into the floor (cast {cast}, starts at {high:0.00}, lowest {lowest:0.00} within .45 s, travel {travel:0.00}, ends {p.State} at {p.Body.height:0.00})");
        }

        // A heavy blow while aiming (Relie's 天外之力) breaks the aim at once, so the knockdown runs its
        // course instead of leaving the hero down and invulnerable until the aim lets go. (神圣箭雨 is a J supply since
        // 12-21 and aims at nothing; Yami's Ub moves no longer aim either: DrawBrokenByKnockdown; nor Relie's: WindUpBrokenByKnockdown.)
        IEnumerator AimBrokenByKnockdown()
        {
            if (p.Def.id == "giraffe") { yield return DrawBrokenByKnockdown(); yield break; }
            if (p.Def.id == "zebra") { yield return WindUpBrokenByKnockdown(); yield break; }
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            string id = p.Def.id == "giraffe" ? "giraffe.ustadi.charge.a" : "zebra.ustadi.charge.a";
            var aimed = p.Kit?.PracticeSkill(id);
            if (aimed != null) aimed.ReadyAt = 0f;
            bool cast = aimed != null && p.UseSkillForTest(aimed);
            yield return Until(() => p.CastingSkill == null, 2f);
            yield return null;
            bool aiming = Aiming(p);
            yield return Until(() => !p.Invulnerable, 1.5f);
            bool god = Dev.God;
            Dev.SetGod(false);
            bool hit = p.TakeHit(12, p.X + p.Facing * .8f, true);
            Dev.SetGod(god);
            yield return null; yield return null;
            bool broken = !Aiming(p), down = p.State == PlayerState.Down;
            yield return Until(() => p.State == PlayerState.Free, 2.5f);
            Check(cast && aiming && hit && broken && down && p.State == PlayerState.Free,
                $"inputs: {p.Def.id} knocked down while aiming {aimed?.name}: the aim breaks at once and the hero gets up (cast {cast}, aiming {aiming}, hit {hit}, broken {broken}, down {down}, now {p.State})");
            p.Heal();
            yield return Settle();
        }

        // Yami's Ub (主创 12-21): no aim, half a second of bow draw, then one big blow. A knockdown in the draw loses the
        // move at once (nothing leaves the bow) and she gets up as usual instead of staying rooted in the draw.
        IEnumerator DrawBrokenByKnockdown()
        {
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var yami = p.Kit as YamiKit;
            var sword = p.Kit?.PracticeSkill("giraffe.ustadi.charge.a");
            if (sword != null) sword.ReadyAt = 0f;
            int loosed = yami != null && yami.Practice ? yami.Practice.UbLoosed : -1;
            bool cast = sword != null && p.UseSkillForTest(sword);
            yield return Until(() => p.CastingSkill == null, 2f);
            yield return null;
            bool drawing = Occupied(p);
            yield return Until(() => !p.Invulnerable, .25f);
            bool god = Dev.God;
            Dev.SetGod(false);
            bool hit = p.TakeHit(12, p.X + p.Facing * .8f, true);
            Dev.SetGod(god);
            yield return null; yield return null;
            bool broken = !Occupied(p), down = p.State == PlayerState.Down;
            yield return Until(() => p.State == PlayerState.Free, 2.5f);
            yield return GameTime(.6f);   // past the draw's half second: nothing may leave the bow late
            bool lost = yami != null && yami.Practice && yami.Practice.UbLoosed == loosed;
            Check(cast && drawing && hit && broken && down && lost && p.State == PlayerState.Free,
                $"inputs: giraffe knocked down while drawing {sword?.name}: the draw breaks at once, nothing is loosed and she gets up (cast {cast}, drawing {drawing}, hit {hit}, broken {broken}, down {down}, lost {lost}, now {p.State})");
            p.Heal();
            yield return Settle();
        }

        // Relie's Ub (主创 12-21): 天外之力 aims at nothing. Cast, and the wind-up holds the controls for half a second; a knockdown
        // in it loses the move at once (no meteor lands on the dummy on the line) and she gets up as usual. Then a clean cast:
        // the meteors rain down along her facing and the dummy 4 ahead takes several of them.
        IEnumerator WindUpBrokenByKnockdown()
        {
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var wizard = p.Kit as WizardKit;
            var meteor = p.Kit?.PracticeSkill("zebra.ustadi.charge.a");
            var dummy = d.SpawnEnemy(p.X + p.Facing * 4f, p.Depth, 5000);
            yield return null;
            int hp = dummy ? dummy.hp : 0;
            if (meteor != null) meteor.ReadyAt = 0f;
            yield return Until(() => !p.Invulnerable, 1.5f);
            bool cast = meteor != null && p.UseSkillForTest(meteor);
            yield return Until(() => p.CastingSkill == null, 2f);
            bool winding = Occupied(p);
            bool god = Dev.God;
            Dev.SetGod(false);
            bool hit = p.TakeHit(12, p.X + p.Facing * .8f, true);
            Dev.SetGod(god);
            yield return null; yield return null;
            bool broken = !Occupied(p), down = p.State == PlayerState.Down;
            yield return Until(() => p.State == PlayerState.Free, 2.5f);
            yield return GameTime(.8f);   // past the wind-up and the roll: nothing may land late
            bool lost = dummy && dummy.hp == hp;
            Check(cast && winding && hit && broken && down && lost && p.State == PlayerState.Free,
                $"inputs: zebra knocked down in the wind-up of {meteor?.name}: the move is lost at once, nothing lands and she gets up (cast {cast}, winding up {winding}, hit {hit}, broken {broken}, down {down}, lost {lost}, now {p.State})");
            p.Heal();
            yield return Until(() => !p.Invulnerable, 2f);

            // the clean cast: the half-second wind-up, then the rain from just ahead of her out to MeteorLength
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            if (dummy && dummy.Alive) dummy.Teleport(p.X + p.Facing * 4f, p.Depth);
            hp = dummy ? dummy.hp : 0;
            if (meteor != null) meteor.ReadyAt = 0f;
            bool again = meteor != null && p.UseSkillForTest(meteor);
            yield return Until(() => p.CastingSkill == null, 2f);
            bool held = Occupied(p);
            yield return GameTime(.3f);
            bool stillHeld = Occupied(p), untouched = dummy && dummy.hp == hp;
            yield return Until(() => !Occupied(p), 1f);
            yield return GameTime(.8f);
            int dealt = dummy ? hp - dummy.hp : 0, struck = wizard != null && wizard.Practice ? wizard.Practice.MeteorHits : 0;
            Check(again && held && stillHeld && untouched && !Occupied(p) && struck == 1 && dealt > 0,
                $"inputs: zebra {meteor?.name} winds up half a second (held {held}/{stillHeld}, dummy untouched {untouched}), then the rain comes down: {struck} struck, {dealt} dealt to the dummy 4 ahead");
            d.ClearEnemies();
            yield return Settle();
        }

        // a Yami or Relie move that holds the controls (an aim, a form, a scripted move)
        static bool Occupied(PlayerController hero) =>
            hero.Kit is YamiKit yami && yami.Practice ? yami.Practice.OccupiesControls :
            hero.Kit is WizardKit wizard && wizard.Practice && wizard.Practice.OccupiesControls;

        // ... or Buck's: a melee move (which keeps K to itself) or a gun skill still running
        static bool Busy(PlayerController hero) =>
            Occupied(hero) || hero.Kit is BuckKit buck && buck.Combat && (buck.Combat.MeleeActive || buck.Combat.RangedBusy);

        static bool Aiming(PlayerController hero) =>
            hero.Kit is YamiKit yami && yami.Practice ? yami.Practice.Progress >= 0f :
            hero.Kit is WizardKit wizard && wizard.Practice && wizard.Practice.OccupiesControls;

        Skill Ready(PracticeSkillBook bar, int slot)
        {
            var skill = bar.At(slot)?.skill;
            if (skill != null) skill.ReadyAt = 0f;
            p.ResetEvadeCooldown();   // 空中 L's own wait after an evade (PlayerController.AirEvade)
            return skill;
        }

        // back on the ground and free, with no strike (莲华 plays four beats), stance or 速射 left over to take the next
        // key or refuse the next skill (a withdrawn 速射 cannot be thrown again until it would have run out)
        IEnumerator Settle()
        {
            yield return Until(() => p.State == PlayerState.Free && p.Body.height <= 0f && !RhinoStrikes.Busy(p), 3f);
            ComboStance.Withdraw(p);
            RhinoRapidBuff.Withdraw(p);
            yield return GameTime(.3f);
        }

        static IEnumerator GameTime(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        // 打铁花 from the 老爷车 (0.2.0 M3, with the standing car of #41): in the cockpit J still bats. The sparks leave
        // from the bat up there, not from the floor under the car, and each of the three swings in turn reaches the row
        // of grunts ahead as it does from the floor. A charged release swings its three balls out too. She stays in the
        // car throughout. Each part gets a fresh car: it only lasts 5 s.
        IEnumerator RoadsterBat(PracticeSkillBook bar)
        {
            for (int part = 0; part < 2; part++)
            {
                d.ClearEnemies();
                p.Teleport(-6f, 1.2f, 1f);
                d.SnapCamera();
                yield return Settle();
                p.ResetBatSwings();
                var ride = Ready(bar, p.TriggerSlot(PlayerController.RideSlot));
                int uses = ride?.Uses ?? 0;
                p.autoJumpPress = true; yield return null;
                yield return Until(() => p.AtJumpPeak, 1f);
                p.autoBackHopPress = true; yield return null;
                yield return Until(() => ride == null || ride.Uses > uses, 2f);
                yield return GameTime(.3f);   // the hop into the cockpit
                var machines = p.GetComponent<RhinoMachines>();
                bool aboard = machines && machines.Driving && RhinoMachines.StandsOnVehicle(p);
                float lift = p.Body.seatLift;
                // a row far enough to stand under a charged lob; the car bumps the nearest ones as it creeps
                var row = new System.Collections.Generic.List<Enemy>();
                for (int i = 2; i <= 8; i++) row.Add(d.SpawnEnemy(p.X + i * 1.5f, p.Depth, 9000));
                yield return null;
                int landed = 0;
                void Count(HitEvent e)
                {   // her own sparks: the car's bumps are skill hits, burn ticks have no attacker
                    if (e.damage > 0 && e.source == DamageSource.Weapon && ReferenceEquals(e.attacker, p) && row.Contains(e.target as Enemy)) landed++;
                }
                CombatEvents.Hit += Count;
                try
                {
                    if (part == 0)
                    {
                        string swings = "";
                        bool each = true, stayed = true;
                        float lowest = float.MaxValue;
                        for (int swing = 0; swing < 3; swing++)
                        {
                            int fans = RhinoBatSpark.Fans, before = landed;
                            p.autoFirePress = true;
                            yield return Until(() => RhinoBatSpark.Fans > fans, 1.2f);
                            foreach (var spark in FindObjectsByType<RhinoBatSpark>(FindObjectsSortMode.None))
                                lowest = Mathf.Min(lowest, spark.transform.position.y - DepthBody.ScreenY(p.Depth));
                            string clip = p.BatSwingClip ? p.BatSwingClip.id.Replace("rhino-schoolbag-bat-", "") : "none";
                            if (swing == 0) { yield return GameTime(.1f); Capture("inputs_roadster_bat"); }
                            yield return Until(() => RhinoBatSpark.Alive == 0, 2.5f);
                            each &= RhinoBatSpark.Fans == fans + 1 && landed > before;
                            stayed &= RhinoMachines.StandsOnVehicle(p);
                            swings += $"{clip} {landed - before}, ";
                            yield return Until(() => p.State == PlayerState.Free, 1f);
                        }
                        Check(aboard && each && stayed && lift > .5f && lowest > lift + .5f,
                            $"inputs: standing in the 老爷车, J bats: each swing's sparks leave from the bat up in the cockpit and land on the grunts ahead (aboard {aboard}, sparks landed: {swings}launched {lowest:0.00} over the floor with her feet at {lift:0.00}, still aboard {stayed}, car has {(machines ? machines.VehicleSecondsLeft : 0f):0.0} s left)");
                    }
                    else
                    {
                        int fans = RhinoBatSpark.Fans;
                        p.autoFire = true;
                        yield return GameTime(p.Def.chargeSeconds + .15f);
                        bool charging = p.IsChargingRanged;
                        p.autoFire = false;
                        yield return Until(() => RhinoBatSpark.Fans > fans, 1.2f);
                        yield return Until(() => p.State == PlayerState.Free, 2.5f);
                        bool stayed = RhinoMachines.StandsOnVehicle(p);
                        float left = machines ? machines.VehicleSecondsLeft : 0f;
                        yield return Until(() => RhinoBatSpark.Alive == 0, 2.5f);
                        Check(aboard && charging && RhinoBatSpark.Fans == fans + 3 && landed > 0 && stayed,
                            $"inputs: standing in the 老爷车, 长按 J pulls three balls and the charged swings lob them onto the grunts ahead (aboard {aboard}, charging {charging}, swings +{RhinoBatSpark.Fans - fans}, sparks landed {landed}, still aboard {stayed}, car had {left:0.0} s left)");
                    }
                }
                finally { CombatEvents.Hit -= Count; }
                if (machines) { RhinoMachines.LeaveSeat(p); Destroy(machines); yield return null; }
                d.ClearEnemies();
                yield return Settle();
            }
            p.Teleport(0f, 1.2f, 1f);
            d.SnapCamera();
            yield return null;
        }
    }
}
