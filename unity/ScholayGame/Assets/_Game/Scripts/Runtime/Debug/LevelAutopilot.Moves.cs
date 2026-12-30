using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // The moves that are new or redone in 0.2.0 M3's third PR, through the heroes' own skills and presses:
    //   牛犀犀 犀流 (RhinoStrikes.Xiliu.cs): the skill enters the stance and every tap of K plays one round and spends a layer;
    //   巴克 撼地锤, 破城拳, 崩天拳 (BuckMelee.cs), 机械翅膀 on 空格+L (BuckMechWings.cs), and 竖笛 now on the summon route's A;
    //   巴克 Tb (12-21): 托马斯, 大回环 and 咏春寸拳 open a stance and each tap of K plays one segment.
    public partial class LevelAutopilot
    {
        // 推山 paces in and lands its four blows on a grunt in front; 掀天's uppercut lifts it and Rhino jumps after it;
        // 万犀 plays its three segments in order, and the last one's stampede knocks down a grunt far down the lane.
        /// 推山's knife hand, the picture for 主创: frame 9 of the designed clip, or the impact frame of the art's segment clip
        /// (SegmentMotions row rhino.tajriba.combo.a) when the art is in.
        static bool KnifeHand(LayeredClip clip, int frame) => clip &&
            (clip.id == RhinoStrikes.PushMountainClip ? frame == 9 : clip.id.StartsWith("rhino-xiliu-push") && frame == Mathf.Max(0, clip.impactFrame));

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
                        if (form == 0 && !knifeHand && KnifeHand(p.View.clip, p.View.frame))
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
                    // the bar: a lamp per segment, the last (the stampede) white; two taps later only it is left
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
                    Check(fresh == LampRow((MeterLamp.Green, layers[2] - 1), (MeterLamp.White, 1)) &&
                          afterRush == LampRow((MeterLamp.Off, layers[2] - 1), (MeterLamp.White, 1)),
                        $"meter: 犀流·万犀 is {layers[2]} lamps with the stampede's white, spent from the left ({fresh}, after the rush {afterRush})");
                    Check(cast && capacity == layers[2] && order == "012" && rushLanded == 8 && rushed && trampled && far && far.hp < farHp &&
                          spent && skill.CooldownLeft > 0f,
                        $"inputs: rhino 犀流·万犀 plays the arc, the rush and the stampede in order over its {layers[2]} layers (segments {order}, rush landed {rushLanded}, dashed {rushed}, far grunt trampled {trampled}, spent {spent}, cooldown {skill.CooldownLeft:0.0})");
                }
                d.ClearEnemies();
                yield return null;
            }
            yield return Settle();
            yield return RhinoTaMoves();   // Ta's middle moves and ultimate (LevelAutopilot.RhinoTa.cs)
        }

        // Buck's three punches, 机械翅膀 through a real 空格+L, and 竖笛 on the summon route's A.
        IEnumerator BuckMoves(PracticeSkillBook row)
        {
            var combat = p.Kit is BuckKit buck ? buck.Combat : null;
            if (!combat) { Check(false, "inputs: gorilla has its skill combat"); yield break; }
            Skill Skill(string id) { var s = p.Kit.PracticeSkill(id); if (s != null) s.ReadyAt = 0f; return s; }
            // what a blow should deal at the move's level (12-21: middles ≈ 930, ultimates ≈ 1860 at level 1); gear and crits
            // may move it, so the checks take half to twice that
            int Expect(string guide, float power) => Mathf.RoundToInt(p.Def.meleeDamage * power * RunSkillTuning.Power(p, guide));
            bool About(int dealt, int expected) => dealt >= expected / 2 && dealt <= expected * 2;

            // ---- 撼地锤: up off the floor and down onto it; the ring knocks down the grunts in front and behind, the one
            // behind backwards
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var front = d.SpawnEnemy(p.X + 1.2f, p.Depth, 4000);
            var back = d.SpawnEnemy(p.X - 1.2f, p.Depth, 4000);
            yield return null;
            float backX = back.X, top = 0f;
            int frontHp = front.hp;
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
            int hammerDealt = frontHp - (front ? front.hp : 0), hammerWant = Expect(RunSkillTuning.GroundHammer, BuckSkillCombat.HammerPower);
            Check(cast && combat.LastPunch == "ground-hammer" && combat.LastPunchHits == 2 && frontDown && backDown && back.X < backX - .3f &&
                  top > BuckSkillCombat.HammerJump * .7f && p.Body.height <= 0f && About(hammerDealt, hammerWant),
                $"inputs: gorilla 撼地锤 leaps {top:0.00} and its ring knocks down both grunts, the one behind backwards (cast {cast}, {combat.LastPunch} hit {combat.LastPunchHits}, front down {frontDown}, back down {backDown}, pushed {back.X - backX:0.00}, dealt {hammerDealt} of about {hammerWant})");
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
            frontHp = front.hp;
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
            int siegeDealt = frontHp - (front ? front.hp : 0), siegeWant = Expect(RunSkillTuning.SiegePunch, BuckSkillCombat.SiegePower);
            Check(cast && combat.LastPunch == "siege-punch" && combat.LastPunchHits == 2 && flew && !lineFlew && pushed > .3f &&
                  Mathf.Abs(stepped - BuckSkillCombat.SiegeStep) < .15f && About(siegeDealt, siegeWant),
                $"inputs: gorilla 破城拳 steps {stepped:0.00} in, sends the grunt in front flying and its wind pushes the next one {pushed:0.00} (cast {cast}, {combat.LastPunch} hit {combat.LastPunchHits}, flew {flew}, line flew {lineFlew}, dealt {siegeDealt} of about {siegeWant})");
            d.ClearEnemies();
            yield return null;

            // ---- 崩天拳 on a boss: about a second of wind-up, then the punch lands for Enemy.BreakerBonus times its damage (主创
            // 12-21: no poise breaks; it does not knock a boss down any more); a long recovery after. A hit in the wind-up
            // breaks it.
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var boss = d.SpawnBoss(p.X + 1.6f, p.Depth, "prince");
            boss.maxHp = boss.hp = 1000000;
            yield return GameTime(.3f);
            int breaks = boss.PoiseBreaks, bossHp = boss.hp;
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
            int skyDealt = bossHp - boss.hp, skyWant = Mathf.RoundToInt(Expect(RunSkillTuning.SkyBreaker, BuckSkillCombat.SkyPower) * Enemy.BreakerBonus);
            Check(cast && windingAtStart && windup > .85f && windup < 1.15f && combat.LastPunch == "sky-breaker" && combat.LastPunchHits == 1 &&
                  boss.PoiseBreaks == breaks && !bossDown && busy > 2f && About(skyDealt, skyWant),
                $"inputs: gorilla 崩天拳 winds up {windup:0.00} s, lands on the boss for ×{Enemy.BreakerBonus:0.#} without knocking it down, and stands stiff after (struck at {struck:0.00} s, busy {busy:0.00} s, breaks +{boss.PoiseBreaks - breaks}, down {bossDown}, dealt {skyDealt} of about {skyWant})");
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

            // ---- Tb (12-21): each stance holds its segments; one tap of K plays one.
            // 托马斯: one segment spins in place and hits the grunts in front and behind, without knocking them down yet
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            front = d.SpawnEnemy(p.X + 1f, p.Depth, 4000);
            back = d.SpawnEnemy(p.X - 1f, p.Depth, 4000);
            yield return null;
            var flare = Skill("gorilla.tajriba.combo.a");
            cast = p.UseSkillForTest(flare);
            yield return Until(() => p.Supply is ComboStance s && s.SupplyActive, 1f);
            int flareCapacity = p.Supply?.SupplyCapacity ?? 0;
            frontHp = front.hp; int backHp = back.hp;
            from = p.X;
            p.autoMeleePress = true; yield return null;
            yield return Until(() => combat.MeleeActive, .5f);
            yield return Until(() => !combat.MeleeActive, 2f);
            int flareFront = frontHp - front.hp, flareBack = backHp - back.hp, flareWant = Expect("gorilla.tajriba.combo.a", BuckSkillCombat.FlarePower) * 3;
            bool standing = front.State is not (EnemyState.Down or EnemyState.Air) && back.State is not (EnemyState.Down or EnemyState.Air);
            Check(cast && flareCapacity == BuckSkillCombat.FlareSegments && combat.LastPunch == "thomas-flare" && combat.LastSegment == 0 &&
                  combat.LastPunchHits == 2 && About(flareFront, flareWant) && About(flareBack, flareWant) && standing &&
                  Mathf.Abs(p.X - from) < .2f && p.Supply?.SupplyRemaining == flareCapacity - 1,
                $"inputs: gorilla 托马斯 holds {flareCapacity} segments; one K spins in place and hits both sides (front {flareFront}, back {flareBack} of about {flareWant} each, standing {standing}, moved {p.X - from:0.00}, {p.Supply?.SupplyRemaining} left)");
            ComboStance.Withdraw(p);
            d.ClearEnemies();
            yield return null;

            // 大回环: one segment spins him about 1.2 forward and the grunt in front slides along with him
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            front = d.SpawnEnemy(p.X + .9f, p.Depth, 4000);
            yield return null;
            var circle = Skill("gorilla.tajriba.combo.b");
            cast = p.UseSkillForTest(circle);
            yield return Until(() => p.Supply is ComboStance s && s.SupplyActive, 1f);
            int circleCapacity = p.Supply?.SupplyCapacity ?? 0;
            from = p.X; float frontX = front.X; frontHp = front.hp;
            p.autoMeleePress = true; yield return null;
            yield return Until(() => combat.MeleeActive, .5f);
            yield return Until(() => !combat.MeleeActive, 2f);
            yield return GameTime(.3f);
            float spun = p.X - from, dragged = front.X - frontX;
            int circleDealt = frontHp - front.hp, circleWant = Expect("gorilla.tajriba.combo.b", BuckSkillCombat.CirclePower) * 2;
            Check(cast && circleCapacity == BuckSkillCombat.CircleSegments && combat.LastPunch == "giant-circle" && combat.LastSegment == 0 &&
                  Mathf.Abs(spun - BuckSkillCombat.CircleTravel) < .2f && dragged > .7f && front.X > p.X && About(circleDealt, circleWant),
                $"inputs: gorilla 大回环 holds {circleCapacity} segments; one K spins him {spun:0.00} forward and drags the grunt {dragged:0.00} along (dealt {circleDealt} of about {circleWant})");
            ComboStance.Withdraw(p);
            d.ClearEnemies();
            yield return null;

            // 咏春寸拳: three taps; two short blows keep the grunt close, the third holds its 寸劲, breaks guard and sends it far
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            front = d.SpawnEnemy(p.X + .9f, p.Depth, 8000);
            yield return null;
            var inch = Skill("gorilla.tajriba.combo.ult");
            cast = p.UseSkillForTest(inch);
            yield return Until(() => p.Supply is ComboStance s && s.SupplyActive, 1f);
            int inchCapacity = p.Supply?.SupplyCapacity ?? 0;
            string segments = "";
            bool charged = false, closeAfterJabs = false, launched = false;
            frontHp = front.hp;
            int jabs = 0;
            for (int tap = 0; tap < BuckSkillCombat.InchSegments; tap++)
            {
                yield return Until(() => !combat.MeleeActive && p.State == PlayerState.Free, 2f);
                if (tap == 2) { jabs = frontHp - front.hp; closeAfterJabs = front.X - p.X < BuckSkillCombat.InchReach + front.halfWidth; frontX = front.X; }
                p.autoMeleePress = true; yield return null;
                yield return Until(() => combat.MeleeActive, .5f);
                while (combat.MeleeActive)
                {
                    charged |= tap == 2 && combat.InchCharging;
                    launched |= tap == 2 && front.State == EnemyState.Air;
                    yield return null;
                }
                segments += combat.LastPunch == "inch-punch" ? combat.LastSegment.ToString() : "-";
            }
            yield return GameTime(.8f);
            int jabWant = Expect("gorilla.tajriba.combo.ult", BuckSkillCombat.InchJabPower) * 2,
                finishDealt = frontHp - front.hp - jabs, finishWant = Expect("gorilla.tajriba.combo.ult", BuckSkillCombat.InchFinishPower);
            yield return Until(() => !(p.Supply is ComboStance s && s.SupplyActive), .5f);
            bool closed = !(p.Supply is ComboStance s2 && s2.SupplyActive);
            Check(cast && inchCapacity == BuckSkillCombat.InchSegments && segments == "012" && closeAfterJabs && charged && launched &&
                  front.X - frontX > 2f && About(jabs, jabWant) && About(finishDealt, finishWant) && closed && inch.CooldownLeft > 0f,
                $"inputs: gorilla 咏春寸拳 holds {inchCapacity} segments: two close blows ({jabs} of about {jabWant}, still close {closeAfterJabs}), then a held 寸劲 (charged {charged}) that launches the grunt {front.X - frontX:0.00} ({finishDealt} of about {finishWant}); segments {segments}, closed {closed}, cooldown {inch.CooldownLeft:0.0}");
            d.ClearEnemies();
            yield return null;

            // ---- 机械翅膀 (空格+L at the jump's peak): the wings hold him at that height while L is held (here about a
            // second), J still fires, then L is let go, they fold and he lands
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            p.SetAmmo(p.Def.ammo);
            yield return null;
            var ride = Ready(row, p.TriggerSlot(PlayerController.RideSlot));
            int uses = ride?.Uses ?? 0, casts = combat.WingCasts;
            p.autoJumpPress = true; yield return null;
            yield return Until(() => p.AtJumpPeak, 1f);
            p.autoBackHopPress = true; p.autoHopHeld = true; yield return null;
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
            p.autoHopHeld = false;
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
            // 装弹手 (12-24): he hands a full gun when Buck runs dry, then loads the next (RelayLoadSeconds); run dry in that time, Buck
            // reloads by himself and does not stand waiting
            yield return GameTime(1.2f);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            int handed = combat.RelaySwaps;
            p.ExchangeBuckMagazine(0);
            yield return Until(() => combat.RelaySwaps > handed, 3f);
            bool given = combat.RelaySwaps == handed + 1 && p.Ammo == p.Def.ammo, filling = !combat.RelayReady;
            p.ExchangeBuckMagazine(0);
            bool waits = combat.WaitingForRelay, own = p.StartReload();
            yield return Until(() => p.Ammo > 0, 2.5f);
            bool reloaded = p.Ammo > 0 && combat.RelaySwaps == handed + 1;
            yield return Until(() => combat.RelayReady, 3.5f);
            yield return Until(() => p.State == PlayerState.Free, 2.5f);
            p.ExchangeBuckMagazine(0);
            yield return Until(() => combat.RelaySwaps > handed + 1, 3f);
            Check(given && filling && !waits && own && reloaded && combat.RelaySwaps == handed + 2,
                $"inputs: gorilla 竖笛's loader hands a full gun, loads the next while Buck reloads himself, then hands again (given {given}, loading {filling}, waits {waits}, own reload {own}/{reloaded}, handed {combat.RelaySwaps - handed})");
            yield return ChangingGuns(combat);
            combat.ClearActions();
            yield return Settle();
            yield return BuckUbMoves(combat, Skill, About);
        }

        // 巴克 and 装弹手 change guns (12-24): hand to hand standing and walking, thrown in the air, under the wings and from far off; a
        // blow stops the picture, not the gun
        IEnumerator ChangingGuns(BuckSkillCombat combat)
        {
            string poses = "", hands = "";
            int flying = 0;
            float took = 0f, low = 0f, high = 0f;
            BuckFumboCompanion loader = null;
            void Watch()
            {
                string pose = p.View.clip ? p.View.clip.id.Replace("gorilla-shotgun-basic-", "") : "-";
                if (pose.StartsWith("swap-walk")) pose = "swap-walk";   // one strip for each picture of the change
                if (pose.StartsWith("swap") && !poses.Contains(pose + ";")) poses += pose + ";";
                foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                {
                    if (!sr.sprite) continue;
                    if (sr.sprite.name.StartsWith("buck-gun-flying")) flying |= int.Parse(sr.sprite.name.Split('_')[1]) < 8 ? 1 : 2;
                    foreach (string part in new[] { "attack", "run-give", "toss", "run-load", "load" })
                        if (sr.sprite.name.StartsWith("summon-buck-loader-" + part) && !hands.Contains(part + ";")) hands += part + ";";
                }
            }
            // empties the gun and follows what is on screen until the next one is in his hand and the picture is over
            IEnumerator Change(System.Action during = null)
            {
                poses = hands = ""; flying = 0;
                int before = combat.RelaySwaps;
                p.ExchangeBuckMagazine(0);
                float from = Time.time;
                took = -1f; low = high = p.Body.height;
                bool did = false;
                while (Time.time < from + 2.5f && (took < 0f || combat.Exchanging))
                {
                    yield return null;
                    Watch();
                    if (combat.ExchangeHangs) { low = Mathf.Min(low, p.Body.height); high = Mathf.Max(high, p.Body.height); }
                    else if (took < 0f) low = high = p.Body.height;
                    if (during != null && !did && combat.Exchanging) { did = true; during(); }
                    if (took < 0f && combat.RelaySwaps > before) took = Time.time - from;
                }
            }
            IEnumerator Loaded()
            {
                p.autoMove = Vector2.zero;
                yield return Until(() => combat.RelayReady && !combat.Exchanging && p.State == PlayerState.Free && p.Body.height <= 0f, 4f);
                loader = FindObjectsByType<BuckFumboCompanion>(FindObjectsSortMode.None).FirstOrDefault(x => x.Instrument == "recorder");
                yield return Until(() => loader && loader.AtHand && loader.HandsFree, 2f);
                if (loader && !loader.AtHand) { p.Teleport(loader.X + 1.86f * p.Facing, loader.Depth + .12f, p.Facing); yield return GameTime(.3f); }   // he stays where he is while 巴克 is about
                yield return GameTime(.2f);
            }

            p.Teleport(0f, 1.2f, 1f);
            yield return Loaded();
            yield return Change();
            Check(took > 0f && took < .45f && poses == "swap;" && hands.Contains("attack") && flying == 0 && p.Ammo == p.Def.ammo,
                $"inputs: gorilla changes guns from hand to hand, standing (in his hand after {took:0.00} s, 巴克 {poses} 装弹手 {hands} in the air {flying})");

            yield return Loaded();
            p.autoMove = Vector2.right;
            p.autoFirePress = true;   // a shot keeps him at a walk
            yield return GameTime(.6f);
            float x = p.X;
            yield return Change();
            Check(took > 0f && took < .5f && poses.Contains("swap-walk;") && hands.Contains("run-give") && flying == 0 && p.X - x > .5f,
                $"inputs: gorilla changes guns walking, and goes on walking (after {took:0.00} s, {p.X - x:0.00} on, 巴克 {poses} 装弹手 {hands} in the air {flying})");

            yield return Loaded();
            int thrown = combat.GunsThrown;
            p.autoJumpPress = true;
            yield return Until(() => p.State == PlayerState.Air && p.Body.height > .9f, 1f);
            yield return Change();
            float hang = combat.LastExchangeHang;
            int shots = p.ShotsFired;
            bool still = p.State == PlayerState.Air && p.Body.height > .4f;
            p.autoFirePress = true;
            yield return Until(() => p.State != PlayerState.Air, 2f);
            Check(took > 0f && took < .5f && poses == "swap-air;" && hands.Contains("toss") && flying == 3 && combat.GunsThrown == thrown + 1 &&
                  hang > .1f && hang < .24f && high - low < .02f && still && p.ShotsFired > shots,
                $"inputs: gorilla changes guns in the air: both fly, he waits {hang:0.00} s (drift {high - low:0.000}) and fires on in the same jump (after {took:0.00} s, 巴克 {poses} 装弹手 {hands} in the air {flying}, still up {still}, shots +{p.ShotsFired - shots})");

            yield return Loaded();
            combat.Cast(1, "mech-wings");
            yield return Until(() => combat.WingsHolding, 2f);
            bool winged = combat.WingsHolding;
            yield return Change();
            Check(winged && took > 0f && took < .5f && poses.Contains("swap-air;") && flying == 3 && combat.LastExchangeHang == 0f,
                $"inputs: gorilla changes guns under the wings (held {winged}, after {took:0.00} s, 巴克 {poses} 装弹手 {hands} in the air {flying})");

            yield return Loaded();
            thrown = combat.GunsThrown;
            p.Teleport(LevelDirector.PlayerMinX + 3f, 1.2f, 1f);
            yield return Loaded();
            thrown = combat.GunsThrown;
            p.Teleport(Mathf.Min(LevelDirector.PlayerMaxX - 1f, p.X + 16f), 1.2f, 1f);
            yield return Change();
            Check(took > 0f && took < .8f && combat.GunsThrown == thrown + 1 && poses == "swap;" && hands.Contains("toss") && flying == 3,
                $"inputs: gorilla's loader too far off throws the gun over (after {took:0.00} s, thrown {combat.GunsThrown - thrown}, 巴克 {poses} 装弹手 {hands} in the air {flying})");

            p.Teleport(LevelDirector.PlayerMinX + .6f, 1.2f, 1f);
            yield return Loaded();
            p.Teleport(LevelDirector.PlayerMinX + .6f, 1.2f, 1f);
            yield return GameTime(1f);
            thrown = combat.GunsThrown;
            yield return Change();
            Check(took > 0f && took < .8f && combat.GunsThrown == thrown + 1 && loader.X > p.X && hands.Contains("toss") && flying == 3,
                $"inputs: gorilla with his back to the end of the room: the loader stands in front and throws (after {took:0.00} s, {loader.X - p.X:0.00} ahead, thrown {combat.GunsThrown - thrown}, 装弹手 {hands} in the air {flying})");
            p.Teleport(0f, 1.2f, 1f);

            yield return Loaded();
            yield return Change(() => p.autoMeleePress = true);
            Check(took > 0f && p.Ammo == p.Def.ammo && !combat.Exchanging,
                $"inputs: gorilla K in the middle of it: the picture ends, the gun is his (after {took:0.00} s, {p.State}, ammo {p.Ammo})");
            yield return Loaded();
        }

        // Ub (12-21): one big hit each after a short set-up, nothing held or aimed; middles ≈ 1400 to each enemy, the
        // ultimate ≈ 2800 to whoever stays in it, at level 1 (BuckSkillCombat.CannonPellets …, 巴克's pellet ≈ 17).
        IEnumerator BuckUbMoves(BuckSkillCombat combat, System.Func<string, Skill> skillOf, System.Func<int, int, bool> About)
        {
            int Expect(string guide, int pellets) =>
                Mathf.RoundToInt((p.Def.dmgMin + p.Def.dmgMax) * .5f * pellets * RunSkillTuning.Power(p, guide));

            // ---- 科学重炮: the shell flies straight to the grunt 5 ahead and its blast also takes the one beside it, off its lane
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var shelled = d.SpawnEnemy(p.X + 5f, p.Depth, 99999);
            var beside = d.SpawnEnemy(p.X + 6.3f, p.Depth + .6f, 99999);
            yield return null;
            int shelledHp = shelled.hp, besideHp = beside.hp;
            bool cast = p.UseSkillForTest(skillOf(BuckSkillCombat.CannonGuide));
            yield return Until(() => shelled.hp < shelledHp, 2.5f);
            yield return null;
            int shellDealt = shelledHp - shelled.hp, besideDealt = besideHp - beside.hp;
            int shellWant = Expect(BuckSkillCombat.CannonGuide, BuckSkillCombat.CannonPellets);
            Check(cast && About(shellDealt, shellWant) && About(besideDealt, shellWant),
                $"inputs: gorilla 科学重炮's shell flies straight and its blast hits both grunts (cast {cast}, dealt {shellDealt} and {besideDealt} of about {shellWant})");
            yield return Until(() => !combat.RangedBusy, 2f);
            d.ClearEnemies();
            yield return null;

            // ---- 电磁火炮: no charge, about 0.5 s of set-up, then the line takes both grunts on it, far apart, and shocks them
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var near = d.SpawnEnemy(p.X + 3f, p.Depth, 99999);
            var far = d.SpawnEnemy(p.X + 10f, p.Depth, 99999);
            yield return null;
            int nearHp = near.hp, farHp = far.hp;
            float start = Time.time;
            cast = p.UseSkillForTest(skillOf(BuckSkillCombat.RailGuide));
            yield return Until(() => near.hp < nearHp, 2f);
            float fired = Time.time - start;
            bool shocked = near.Status && near.Status.Has(StatusDef.Shock) && far.Status && far.Status.Has(StatusDef.Shock);
            int nearDealt = nearHp - near.hp, farDealt = farHp - far.hp;
            int railWant = Expect(BuckSkillCombat.RailGuide, BuckSkillCombat.RailPellets);
            Check(cast && fired > .35f && fired < .9f && shocked && About(nearDealt, railWant) && About(farDealt, railWant),
                $"inputs: gorilla 电磁火炮 fires {fired:0.00} s after the cast along the whole line and shocks (cast {cast}, shocked {shocked}, dealt {nearDealt} and {farDealt} of about {railWant})");
            yield return Until(() => !combat.RangedBusy, 2f);
            d.ClearEnemies();
            yield return null;

            // ---- 喷火器: 3 s of fire with nothing held, the fan widening ahead; it burns and its cooldown waits for the end
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var burnt = d.SpawnEnemy(p.X + 2.2f, p.Depth + .5f, 99999);
            yield return null;
            int burntHp = burnt.hp;
            var flame = skillOf(BuckSkillCombat.FlameGuide);
            start = Time.time;
            cast = p.UseSkillForTest(flame);
            yield return GameTime(1.5f);
            bool flaming = combat.RangedSkillId == "flamethrower", waiting = flame.WaitingForEnd,
                burning = burnt.Status && burnt.Status.Has(StatusDef.Burn);
            yield return Until(() => !combat.RangedBusy, 4f);
            float lasted = Time.time - start;
            yield return null; yield return null;   // the cooldown starts on the frame after the burst ends (Skill.TickEnds)
            int flameDealt = burntHp - burnt.hp, flameWant = Expect(BuckSkillCombat.FlameGuide, BuckSkillCombat.FlamePellets * BuckSkillCombat.FlameTicks);
            Check(cast && flaming && waiting && burning && !flame.WaitingForEnd && lasted > 3.2f && lasted < 4.2f && About(flameDealt, flameWant),
                $"inputs: gorilla 喷火器 sprays {lasted:0.00} s unheld, burns and starts its cooldown at the end (cast {cast}, mid-burst {flaming}, waiting {waiting}, burning {burning}, dealt {flameDealt} of about {flameWant})");
            combat.ClearActions();
            d.ClearEnemies();
            yield return Settle();
        }

    }
}
