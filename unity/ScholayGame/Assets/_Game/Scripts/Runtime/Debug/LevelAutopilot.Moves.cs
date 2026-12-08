using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // The moves that are new or redone in 0.2.0 M3's third PR, through the heroes' own skills and presses:
    //   牛犀犀 犀流 (RhinoStrikes.Xiliu.cs): the skill enters the stance and every tap of K plays one round and spends a layer;
    //   巴克 撼地锤, 破城拳, 崩天拳 (BuckMelee.cs), 机械翅膀 on 空格+L (BuckMechWings.cs), and 竖笛 now on the summon route's A.
    public partial class LevelAutopilot
    {
        // 推山 paces in and lands its four blows on a grunt in front; 掀天's uppercut lifts it and Rhino jumps after it;
        // 万犀 plays its three segments in order, and the last one's stampede knocks down a grunt far down the lane.
        IEnumerator XiliuForms()
        {
            var strikes = p.rhinoStrikes;
            string[] ids = { "rhino.tajriba.combo.a", "rhino.tajriba.combo.b", "rhino.tajriba.combo.ult" };
            int[] layers = { RhinoStrikes.PushMountainLayers, RhinoStrikes.LiftSkyLayers, RhinoStrikes.TenThousandLayers };
            for (int form = 0; form < ids.Length; form++)
            {
                yield return Settle();
                p.Teleport(0f, 1.2f, 1f);
                yield return null;
                var skill = p.Kit.PracticeSkill(ids[form]);
                if (skill == null || !strikes) { Check(false, $"inputs: rhino has {ids[form]} and its strikes"); continue; }
                skill.ReadyAt = 0f;
                var dummy = d.SpawnEnemy(p.X + 1.1f, p.Depth, 4000);
                yield return null;
                bool cast = p.UseSkillForTest(skill);
                yield return Until(() => p.Supply is ComboStance s && s.SupplyActive, 1.5f);
                var stance = p.Supply as ComboStance;
                int capacity = stance ? stance.SupplyCapacity : 0;
                if (form < 2)
                {
                    // one tap of K: one round
                    int hp = dummy.hp;
                    float from = p.X, top = 0f;
                    bool lifted = false, knifeHand = false;
                    p.autoMeleePress = true; yield return null;
                    yield return Until(() => RhinoStrikes.Busy(p), .5f);
                    bool started = RhinoStrikes.Busy(p);
                    for (float end = Time.time + 2.5f; RhinoStrikes.Busy(p) && Time.time < end; )
                    {
                        top = Mathf.Max(top, p.Body.height);
                        lifted |= dummy && dummy.State == EnemyState.Air;
                        if (form == 0 && !knifeHand && p.View.clip && p.View.clip.id == RhinoStrikes.PushMountainClip && p.View.frame == 9)
                        {   // the second blow, 推山's knife hand: a picture for 主创
                            knifeHand = true;
                            Capture("inputs_xiliu_push_knife_hand");
                        }
                        yield return null;
                    }
                    int landed = strikes.XiliuLanded, dealt = hp - (dummy ? dummy.hp : 0), left = stance ? stance.SupplyRemaining : -1;
                    float moved = p.X - from;
                    string what = $"cast {cast}, {capacity} layers, started {started}, landed {landed}, dealt {dealt}, moved {moved:0.00}, top {top:0.00}, {left} left";
                    // the bar over his head: one lamp per round, the round just played out at the left
                    string shown = Lamps();
                    bool lamps = capacity > 1 && shown == LampRow((MeterLamp.Off, 1), (MeterLamp.Green, capacity - 1));
                    what += $", lamps {shown}";
                    if (form == 0)
                        Check(cast && lamps && capacity == layers[0] && started && landed == 4 && dealt > 0 && moved > .15f && knifeHand && left == capacity - 1,
                            $"inputs: rhino 犀流·推山 holds {layers[0]} rounds; one K is one round of four blows, pacing in ({what})");
                    else
                        Check(cast && lamps && capacity == layers[1] && started && landed >= 2 && lifted && top > RhinoStrikes.LiftSkyJump * .7f &&
                              p.Body.height <= 0f && left == capacity - 1,
                            $"inputs: rhino 犀流·掀天 holds {layers[1]} rounds; one K hooks, lifts the grunt with the uppercut and jumps after it (lifted {lifted}, {what})");
                }
                else
                {
                    // 万犀: three taps play the arc, the rush and the stampede in order, then the stance is spent
                    var far = d.SpawnEnemy(p.X + 30f, p.Depth, 4000);
                    yield return null;
                    // the bar: a lamp per segment, the last (the stampede) gold; two taps later only it is left
                    string fresh = Lamps(), afterRush = "";
                    Capture("inputs_meter_wanxi");
                    string order = "";
                    int rushLanded = -1, farHp = far.hp;
                    bool trampled = false, rushed = false;
                    for (int tap = 0; tap < layers[2]; tap++)
                    {
                        yield return Until(() => !RhinoStrikes.Busy(p) && p.State == PlayerState.Free, 2f);
                        if (dummy) dummy.Teleport(p.X + (tap == 1 ? 2.4f : 1.1f), p.Depth);
                        if (tap == 2 && far) far.Teleport(p.X + 4.5f, p.Depth);
                        yield return null;
                        float from = p.X;
                        p.autoMeleePress = true; yield return null;
                        yield return Until(() => RhinoStrikes.Busy(p), .5f);
                        order += strikes.LastXiliuSegment;
                        for (float end = Time.time + 3f; Time.time < end && (RhinoStrikes.Busy(p) || tap == 2 && !trampled); )
                        {
                            trampled |= tap == 2 && far && (far.State == EnemyState.Down || far.State == EnemyState.Air);
                            yield return null;
                        }
                        if (tap == 1) { rushLanded = strikes.XiliuLanded; rushed = p.X - from > 1f; afterRush = Lamps(); }
                        if (tap == 2) Capture("inputs_xiliu_stampede");
                    }
                    yield return Until(() => !RhinoStrikes.Busy(p), 2f);
                    // the stance closes on its next tick after the last round ends
                    yield return Until(() => !(p.Supply is ComboStance s2 && s2.SupplyActive), .5f);
                    bool spent = !(p.Supply is ComboStance s3 && s3.SupplyActive);
                    Check(fresh == LampRow((MeterLamp.Green, layers[2] - 1), (MeterLamp.Gold, 1)) &&
                          afterRush == LampRow((MeterLamp.Off, layers[2] - 1), (MeterLamp.Gold, 1)),
                        $"meter: 犀流·万犀 is {layers[2]} lamps with the stampede's gold, spent from the left ({fresh}, after the rush {afterRush})");
                    Check(cast && capacity == layers[2] && order == "012" && rushLanded == 8 && rushed && trampled && far && far.hp < farHp &&
                          spent && skill.CooldownLeft > 0f,
                        $"inputs: rhino 犀流·万犀 plays the arc, the rush and the stampede in order over its {layers[2]} layers (segments {order}, rush landed {rushLanded}, dashed {rushed}, far grunt trampled {trampled}, spent {spent}, cooldown {skill.CooldownLeft:0.0})");
                }
                d.ClearEnemies();
                yield return null;
            }
            yield return Settle();
        }

        // Buck's three punches, 机械翅膀 through a real 空格+L, and 竖笛 on the summon route's A.
        IEnumerator BuckMoves(PracticeSkillBook row)
        {
            var combat = p.Kit is BuckKit buck ? buck.Combat : null;
            if (!combat) { Check(false, "inputs: gorilla has its skill combat"); yield break; }
            Skill Skill(string id) { var s = p.Kit.PracticeSkill(id); if (s != null) s.ReadyAt = 0f; return s; }

            // ---- 撼地锤: up off the floor and down onto it; the ring knocks down the grunts in front and behind, the one
            // behind backwards
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var front = d.SpawnEnemy(p.X + 1.2f, p.Depth, 4000);
            var back = d.SpawnEnemy(p.X - 1.2f, p.Depth, 4000);
            yield return null;
            float backX = back.X, top = 0f;
            bool frontDown = false, backDown = false, pictured = false;
            bool cast = p.UseSkillForTest(Skill(RunSkillTuning.GroundHammer));
            for (float end = Time.time + 1.5f; Time.time < end && (combat.MeleeActive || !frontDown || !backDown); )
            {
                top = Mathf.Max(top, p.Body.height);
                frontDown |= front.State is EnemyState.Down or EnemyState.Air;
                backDown |= back.State is EnemyState.Down or EnemyState.Air;
                if (!pictured && combat.LastPunch == "ground-hammer") { pictured = true; Capture("inputs_buck_ground_hammer"); }
                yield return null;
            }
            Check(cast && combat.LastPunch == "ground-hammer" && combat.LastPunchHits == 2 && frontDown && backDown && back.X < backX - .3f &&
                  top > BuckSkillCombat.HammerJump * .7f && p.Body.height <= 0f,
                $"inputs: gorilla 撼地锤 leaps {top:0.00} and its ring knocks down both grunts, the one behind backwards (cast {cast}, {combat.LastPunch} hit {combat.LastPunchHits}, front down {frontDown}, back down {backDown}, pushed {back.X - backX:0.00})");
            d.ClearEnemies();
            yield return null;

            // ---- 破城拳: a step in, the grunt in front flies, the wind pushes the one farther down the line
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            front = d.SpawnEnemy(p.X + 1.3f, p.Depth, 4000);
            var line = d.SpawnEnemy(p.X + 3.6f, p.Depth, 4000);
            yield return null;
            float from = p.X, lineX = line.X;
            bool flew = false, lineFlew = false;
            cast = p.UseSkillForTest(Skill(RunSkillTuning.SiegePunch));
            for (float end = Time.time + 1.2f; Time.time < end && (combat.MeleeActive || !flew); )
            {
                flew |= front.State == EnemyState.Air;
                lineFlew |= line.State == EnemyState.Air;
                yield return null;
            }
            yield return GameTime(.3f);
            float stepped = p.X - from, pushed = line.X - lineX;
            Check(cast && combat.LastPunch == "siege-punch" && combat.LastPunchHits == 2 && flew && !lineFlew && pushed > .3f &&
                  Mathf.Abs(stepped - BuckSkillCombat.SiegeStep) < .15f,
                $"inputs: gorilla 破城拳 steps {stepped:0.00} in, sends the grunt in front flying and its wind pushes the next one {pushed:0.00} (cast {cast}, {combat.LastPunch} hit {combat.LastPunchHits}, flew {flew}, line flew {lineFlew})");
            d.ClearEnemies();
            yield return null;

            // ---- 崩天拳 on a boss: about a second of wind-up, then the punch empties its poise and knocks it down; a long
            // recovery after. A hit in the wind-up breaks it.
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var boss = d.SpawnBoss(p.X + 1.6f, p.Depth, "prince");
            boss.maxHp = boss.hp = 1000000;
            yield return GameTime(.3f);
            int breaks = boss.PoiseBreaks;
            var sky = Skill(RunSkillTuning.SkyBreaker);
            float start = Time.time, windup = -1f, struck = -1f;
            cast = p.UseSkillForTest(sky);
            bool windingAtStart = combat.SkyWindingUp, bossDown = false;
            for (float end = Time.time + 3.5f; Time.time < end && combat.MeleeActive; )
            {
                if (windup < 0f && !combat.SkyWindingUp) windup = Time.time - start;
                if (struck < 0f && combat.LastPunch == "sky-breaker") { struck = Time.time - start; Capture("inputs_buck_sky_breaker"); }
                bossDown |= boss.State == EnemyState.Down;
                yield return null;
            }
            float busy = Time.time - start;
            Check(cast && windingAtStart && windup > .85f && windup < 1.15f && combat.LastPunch == "sky-breaker" && combat.LastPunchHits == 1 &&
                  boss.PoiseBreaks == breaks + 1 && bossDown && busy > 2f,
                $"inputs: gorilla 崩天拳 winds up {windup:0.00} s, breaks the boss's guard and knocks it down, and stands stiff after (struck at {struck:0.00} s, busy {busy:0.00} s, breaks +{boss.PoiseBreaks - breaks}, down {bossDown})");
            yield return Until(() => boss.State != EnemyState.Down && boss.State != EnemyState.GetUp, 3f);
            yield return Settle();
            bool god = Dev.God;
            Dev.SetGod(false);
            p.Heal();
            breaks = boss.PoiseBreaks;
            sky = Skill(RunSkillTuning.SkyBreaker);
            cast = p.UseSkillForTest(sky);
            yield return GameTime(.35f);
            bool winding = combat.SkyWindingUp;
            bool hit = p.TakeHit(12, p.X + p.Facing * .8f, false);
            yield return null;
            bool broken = !combat.MeleeActive;
            Dev.SetGod(god);
            yield return GameTime(1.2f);
            Check(cast && winding && hit && broken && boss.PoiseBreaks == breaks,
                $"inputs: gorilla 崩天拳's wind-up is broken by a hit and the punch never goes out (winding {winding}, hit {hit}, broken {broken}, breaks +{boss.PoiseBreaks - breaks})");
            p.Heal();
            d.ClearEnemies();
            yield return null;

            // ---- 机械翅膀 (空格+L at the jump's peak): the wings hold him at that height about a second, J still fires,
            // then they fold and he lands
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            p.SetAmmo(p.Def.ammo);
            yield return null;
            var ride = Ready(row, PlayerController.RideSlot);
            int uses = ride?.Uses ?? 0, casts = combat.WingCasts;
            p.autoJumpPress = true; yield return null;
            yield return Until(() => p.AtJumpPeak, 1f);
            p.autoBackHopPress = true; yield return null;
            yield return Until(() => ride == null || ride.Uses > uses, 1f);
            bool wingsOut = combat.WingsOut;
            yield return Until(() => combat.WingsHeldSeconds > 0f, 1f);
            float h0 = p.Body.height, low = h0, high = h0;
            int shots = p.ShotsFired;
            bool fired = false;
            pictured = false;
            float litEarly = -1f, litLate = -1f;
            string wingLamps = "";
            while (combat.WingsOut && combat.WingsHeldSeconds < BuckSkillCombat.WingSeconds - .06f)
            {
                if (litEarly < 0f && combat.WingsHeldSeconds > .2f) { litEarly = p.Meter.lit; wingLamps = Lamps(); }
                low = Mathf.Min(low, p.Body.height);
                high = Mathf.Max(high, p.Body.height);
                if (!fired && combat.WingsHeldSeconds > .25f) { fired = true; p.autoFirePress = true; }
                if (!pictured && combat.WingsHeldSeconds > .5f)
                {
                    pictured = true;
                    litLate = p.Meter.lit;
                    wingLamps += " / " + Lamps();
                    Capture("inputs_buck_mech_wings");
                }
                yield return null;
            }
            int shotsInAir = p.ShotsFired - shots;
            yield return Until(() => !combat.WingsOut && p.State == PlayerState.Free && p.Body.height <= 0f, 3f);
            float held = combat.LastWingHold;
            Check(ride != null && ride.Uses == uses + 1 && wingsOut && combat.WingCasts == casts + 1 && h0 > 1.2f && high - low < .02f &&
                  shotsInAir >= 1 && held > .9f && held < 1.15f && !combat.WingsOut && combat.WingFrame == -1 && p.State == PlayerState.Free,
                $"inputs: gorilla 空格+L {ride?.name}: the wings hold him {held:0.00} s at {h0:0.00} (drift {high - low:0.000}), J fires {shotsInAir} meanwhile, then he lands (out {wingsOut}, casts +{combat.WingCasts - casts}, uses +{(ride?.Uses ?? 0) - uses}, now {p.State})");
            Check(wingLamps == "Green / Green" && litLate < litEarly - .2f,
                $"meter: the wings' time left is one green lamp that drains ({wingLamps}, lit {litEarly:0.00} then {litLate:0.00})");
            yield return Settle();

            // ---- 竖笛 moved to the summon route's A; the summon core is the passive 勃朗宁小猴
            var recorder = Skill("gorilla.fumbo.summon.a");
            var browning = p.Kit.PracticeSkill("gorilla.fumbo.summon.core");
            cast = recorder != null && p.UseSkillForTest(recorder);
            yield return Until(() => FindObjectsByType<BuckFumboCompanion>(FindObjectsSortMode.None).Any(x => x.Instrument == "recorder"), 2.5f);
            bool summoned = FindObjectsByType<BuckFumboCompanion>(FindObjectsSortMode.None).Any(x => x.Instrument == "recorder");
            Check(cast && summoned && browning != null && browning.passive,
                $"inputs: gorilla 竖笛 sits on the summon route's A and calls the recorder monkey; the core {browning?.name} is passive (cast {cast}, summoned {summoned})");
            combat.ClearActions();
            yield return Settle();
        }

    }
}
