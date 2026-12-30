#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario skills` (0.2.0 acceptance, planning/0.2.0版本计划.md 第五节: 联机客机看到同样的招和计时条). In the first
    // room, with the enemies gone, every seat in turn casts from its own machine through the real input messages:
    // J then L and K then L (the chord is judged where the keys are and sent with the second key), K held and let go,
    // J held to a full charge and let go, key 1, and one K of a counted melee move, and the first heavy move of its
    // charge route, which the host sets off (热烈's 天外之力 has a body motion of its own, 12-25). While a cast runs, every machine notes what it draws for that
    // seat: the hero's animation clips and the lamps over its head. The host then tells what it drew, and each guest
    // must have drawn the same: every clip and every row of lamps the host showed for a moment, and nothing else for
    // longer than a moment (a snapshot of lag, and a guest's own fire pose shown before the host answers, are shorter).
    // Each guest also holds J while its input stops for half a second (12-30: 雅美's charge was lost on the T420s that way):
    // the shot must still go out on release. After three seconds without input the host must have let the charge go.
    // The players start without -campaign-progression, so every hero has its whole skill row.
    public sealed partial class LanPlaytest
    {
        static readonly string[] SkillInputs = { "J+L", "K+L", "K held", "J held", "key 1", "melee stages", "own heavy move", "own wind-up" };
        const int CutInput = 8, SilentInput = 9;   // after a guest's held J: the same through a gap in its input
        const int HeavyInput = 6;
        const int WindupInput = 7;   // 热烈's 符咒之门 and 巴克 putting on 猿骑重铠 wind up in a body motion of their own (12-25)
        const int StageInput = 5;   // 近战段数提示器: the host opens the counted melee move, the seat taps one K
        const float SkillLead = .4f, SkillMoment = .2f;
        const float FullCharge = 1.9f;   // 巴克 needs 1.7 s (12-27), the longest of the four

        int skillStep = -1;                 // the place in skillPlan: the cast every machine is watching
        List<(int seat, int input)> skillPlan;
        float skillSilentAt, skillGap;      // when the keys stopped going out; on the host, the longest wait for them
        readonly List<string> skillCuts = new();   // gaps that went wrong: told together at the end
        const float CutAt = .5f, CutFor = .5f, SilentFor = 3f;

        List<(int seat, int input)> SkillPlan()
        {
            if (skillPlan != null) return skillPlan;
            skillPlan = new();
            for (int seat = 0; seat < count; seat++)
                for (int i = 0; i < SkillInputs.Length; i++)
                {
                    skillPlan.Add((seat, i));
                    if (i != 3 || seat == 0) continue;   // the host's own keys cross no network
                    skillPlan.Add((seat, CutInput));      // before 巴克 puts on his armour, where a held J is no charge
                    if (seat < 3) skillPlan.Add((seat, SilentInput));
                }
            return skillPlan;
        }
        int SkillSeat => SkillPlan()[skillStep].seat;
        int SkillInput => SkillPlan()[skillStep].input;
        static string InputName(int input) => input == CutInput ? "J held, input cut" : input == SilentInput ? "J held, long silence" : SkillInputs[input];
        int skillFrame, skillBefore;
        float skillAt, skillQuietAt, skillEndAt = -1f, skillCharge;
        bool skillCompared, skillTapped, skillOpened;   // skillOpened: the counted melee move was on before its step
        string skillHostClips, skillHostLamps;
        readonly Dictionary<string, float> skillClips = new(), skillLamps = new();   // what was drawn here, in seconds
        readonly HashSet<int> skillAgreed = new();
        int skillRocks;   // 天外之力: the most meteors in the air at once here, in its own step

        void HandleSkills(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/skill-same" && int.TryParse(payload, out int step) && step == skillStep) skillAgreed.Add(sender);
                if (kind == "qa/skill-differs") Fail($"seat {sender} drew something else: {payload}");
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/skill-go" && int.TryParse(payload, out int next)) BeginSkillStep(next, Time.realtimeSinceStartup);
            if (kind == "qa/skill-end" && payload.Split('|') is { Length: 3 } told && int.TryParse(told[0], out int ended) && ended == skillStep)
            { skillHostClips = told[1]; skillHostLamps = told[2]; skillEndAt = Time.realtimeSinceStartup; }
        }

        void BeginSkillStep(int step, float now)
        {
            skillStep = step; skillAt = now; skillEndAt = skillQuietAt = -1f; skillFrame = 0; skillCharge = 0f; skillCompared = false;
            skillClips.Clear(); skillLamps.Clear(); skillTapped = false; skillRocks = 0; skillSilentAt = -1f; skillGap = 0f;
        }

        // What this machine draws for the seat, by how long: the hero's clip, and the row of lamps over its head.
        void WatchSkill(int seat)
        {
            float dt = Time.unscaledDeltaTime;
            if (SkillInput == HeavyInput)
                skillRocks = Mathf.Max(skillRocks, FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(sr => sr.enabled && sr.sprite && sr.sprite.name.StartsWith("fxlib-meteor-loop")));
            if (LanWorld.TestSeatClip(seat) is { } clip) { skillClips.TryGetValue(clip, out float t); skillClips[clip] = t + dt; }
            foreach (var cast in FindObjectsByType<SkillCastPresentation>(FindObjectsSortMode.None))
                if (cast.TestWindup is { } windup) { string own = "windup " + windup; skillClips.TryGetValue(own, out float t); skillClips[own] = t + dt; }
            if (DamageNumbers.LampsShown(seat) is { } lamps)
            {
                var lit = lamps.Where(l => l != MeterLamp.Off).ToArray();
                string row = $"{lamps.Length} {(DamageNumbers.StagesShown(seat) != null ? "stages" : "lamps")} {lit.Length} lit {string.Join("+", lit.Distinct().OrderBy(l => (int)l))}".TrimEnd();
                skillLamps.TryGetValue(row, out float t); skillLamps[row] = t + dt;
            }
        }

        // The seat's own machine presses the keys.
        void DriveSkill(float now)
        {
            int seat = skillStep < 0 ? -1 : SkillSeat;
            float t = now - skillAt - SkillLead;
            if (skillStep < 0 || seat != LanSession.LocalSeat || t < 0f) { LanWorld.TestInput(Vector2.zero); return; }
            int frame = skillFrame++;
            if (Time.unscaledDeltaTime > .25f) Debug.Log($"[LanTest] slow frame, seat {seat} {InputName(SkillInput)}: a frame of {Time.unscaledDeltaTime:0.00} s at {t:0.00} s");
            switch (SkillInput)
            {
                case 0: LanWorld.TestInput(Vector2.zero, fireTap: frame == 0, hop: frame == 1, chord: frame == 1 ? PlayerController.RapidSlot : -1); break;
                case 1: LanWorld.TestInput(Vector2.zero, melee: frame == 0, hop: frame == 1, chord: frame == 1 ? PlayerController.ComboSlot : -1); break;
                case 2: LanWorld.TestInput(Vector2.zero, melee: frame == 0, meleeHeld: t < .6f); break;
                case 3: LanWorld.TestInput(Vector2.zero, fire: t < FullCharge); break;
                case CutInput: case SilentInput:
                    float gap = SkillInput == CutInput ? CutFor : SilentFor;
                    if (skillSilentAt < 0f && t >= CutAt && frame >= 2) { skillSilentAt = t; LanWorld.TestSilence(gap); }
                    LanWorld.TestInput(Vector2.zero, fire: t < FullCharge || skillSilentAt >= 0f && t < skillSilentAt + gap + .9f);
                    break;
                case 4: LanWorld.TestInput(Vector2.zero, slot: frame == 0 ? SkillLoadout.Cores : -1); break;
                case HeavyInput: case WindupInput: LanWorld.TestInput(Vector2.zero); break;
                // the host has opened the move (SkillsHost); one K throws its first stage
                default: LanWorld.TestInput(Vector2.zero, melee: t >= 1.4f && !skillTapped); skillTapped |= t >= 1.4f; break;
            }
        }

        // The count that goes up when the input did what it is for.
        static int SkillCount(PlayerController hero, int input) => input switch
        {
            0 or 1 => hero.ChordCasts,
            2 => hero.HoldCasts,
            3 or CutInput or SilentInput => hero.ShotsFired,
            _ => hero.CastSerial,
        };

        static string Told(Dictionary<string, float> drawn) =>
            string.Join(",", drawn.OrderByDescending(d => d.Value).Select(d => d.Key + "=" + d.Value.ToString("0.00", CultureInfo.InvariantCulture)));

        static string Shown(Dictionary<string, float> drawn) => drawn.Count == 0 ? "none" :
            string.Join(", ", drawn.OrderByDescending(d => d.Value).Select(d => $"{d.Key} {d.Value.ToString("0.00", CultureInfo.InvariantCulture)} s"));

        // The first thing drawn for a moment on one machine and never on the other, or null.
        static string Differs(string what, Dictionary<string, float> here, string told)
        {
            var host = new Dictionary<string, float>();
            foreach (string item in (told ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int at = item.LastIndexOf('=');
                if (at > 0 && float.TryParse(item.Substring(at + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds))
                    host[item.Substring(0, at)] = seconds;
            }
            foreach (var shown in host)
                if (shown.Value >= SkillMoment && !here.ContainsKey(shown.Key))
                    return $"the host drew {what} {shown.Key} for {shown.Value:0.00} s, never drawn here";
            foreach (var shown in here)
                if (shown.Value >= SkillMoment && !host.ContainsKey(shown.Key))
                    return $"{what} {shown.Key} drawn here for {shown.Value:0.00} s, never on the host";
            return null;
        }

        void SkillsTick(float now)
        {
            if (ordinal == 0) { SkillsHost(now); return; }
            if (skillStep < 0 || skillCompared) { LanWorld.TestInput(Vector2.zero); return; }
            int seat = SkillSeat;
            WatchSkill(seat);
            DriveSkill(now);
            // a little longer than the host: its last frames are still on the way
            if (skillEndAt < 0f || now - skillEndAt < .3f) return;
            skillCompared = true;
            if (SkillInput >= CutInput)
            {   // the seat's own machine goes on drawing while the host hears nothing: no picture to compare
                LanSession.SendHost("qa/skill-same", skillStep.ToString());
                if (skillStep == SkillPlan().Count - 1) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
                return;
            }
            string cast = $"seat {seat}'s {SkillInputs[SkillInput]}";
            string differs = Differs("clip", skillClips, skillHostClips) ?? Differs("lamps", skillLamps, skillHostLamps);
            if (differs != null)
            {
                LanSession.SendHost("qa/skill-differs", $"{cast}: {differs}");
                Fail($"{cast} is not drawn here as on the host: {differs} (here: clips {Shown(skillClips)}; lamps {Shown(skillLamps)})");
                return;
            }
            Debug.Log($"[LanTest] skills: {cast} drawn here as on the host: clips {Shown(skillClips)}; lamps {Shown(skillLamps)}; {skillRocks} meteors at once");
            LanSession.SendHost("qa/skill-same", skillStep.ToString());
            if (skillStep == SkillPlan().Count - 1) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }

        void SkillsHost(float now)
        {
            var level = FindAnyObjectByType<LevelDirector>();
            if (!level) return;
            if (stage == 0)
            {   // the room to themselves, each hero on its own spot
                LanWorld.TestInput(Vector2.zero);
                if (now - roomAt < 1.5f) return;
                for (int seat = 0; seat < count; seat++)
                    if (LanWorld.ForSeat(seat) is not { IsAlive: true }) return;
                Enemy.AiPaused = true;
                level.ClearEnemies();
                for (int seat = 0; seat < count; seat++) LanWorld.ForSeat(seat).Teleport(-7f + seat * 2.6f, 1.2f, 1f);
                nextAdvance = now + 1.2f;
                stage = 1;
            }
            else if (stage == 1)
            {
                LanWorld.TestInput(Vector2.zero);
                if (now < nextAdvance) return;
                int next = skillStep + 1;
                if (next >= SkillPlan().Count)
                {
                    if (skillCuts.Count > 0) { Fail(string.Join("; ", skillCuts)); return; }
                    stage = 3; return;
                }
                var (nextSeat, nextInput) = SkillPlan()[next];
                var hero = LanWorld.ForSeat(nextSeat);
                if (!hero || !hero.IsAlive) { Fail($"seat {nextSeat} has no hero standing"); return; }
                skillBefore = SkillCount(hero, nextInput);
                if (nextInput >= CutInput && !hero.Def.Unlimited) hero.SetAmmo(hero.Def.ammo);   // 巴克's step before emptied both barrels: an empty gun does not charge
                skillAgreed.Clear();
                BeginSkillStep(next, now);
                LanSession.Broadcast("qa/skill-go", next.ToString());
                skillOpened = false;
                if (nextInput == StageInput && hero.Kit.PracticeSkill(hero.Def.id + ".tajriba.combo.a") is { } staged)
                {   // the step before may have opened it already: on key 1 when it is that move (牛犀犀's 犀流·一式), and the
                    // game takes no second cast of a move that is still on
                    skillOpened = hero.TryGetComponent<ComboStance>(out var stance) && stance.IsUsing(staged) && stance.SupplyActive;
                    if (!skillOpened) { staged.ReadyAt = 0f; hero.UseSkillForTest(staged); }
                }
                if (nextInput == HeavyInput && hero.Kit.PracticeSkill(hero.Def.id + ".ustadi.charge.a") is { } heavy)
                { heavy.ReadyAt = 0f; hero.UseSkillForTest(heavy); }
                if (nextInput == WindupInput && hero.Kit.PracticeSkill(hero.Def.id + (hero.Def.id switch { "gorilla" => ".fumbo.ride.a", "zebra" => ".tajriba.technique.ult", _ => ".tajriba.combo.ult" })) is { } own)
                { own.ReadyAt = 0f; hero.UseSkillForTest(own); }
                stage = 2;
            }
            else if (stage == 2)
            {
                int seat = SkillSeat, input = SkillInput;
                var hero = LanWorld.ForSeat(seat);
                if (!hero) { Fail($"seat {seat}'s hero is gone"); return; }
                if (skillEndAt >= 0f)
                {
                    LanWorld.TestInput(Vector2.zero);
                    if (skillAgreed.Count == count - 1) { nextAdvance = now + .8f; stage = 1; }
                    else if (now - skillEndAt > 8f) Fail($"only {skillAgreed.Count} of {count - 1} guests answered for seat {seat}'s {InputName(input)}");
                    return;
                }
                WatchSkill(seat);
                DriveSkill(now);
                skillCharge = Mathf.Max(skillCharge, hero.RangedChargeProgress);
                int cast = SkillCount(hero, input) - skillBefore + (skillOpened ? 1 : 0);
                if (input >= CutInput)
                {
                    float age = LanWorld.TestInputAge(seat);
                    skillGap = Mathf.Max(skillGap, age);
                    if (input == SilentInput ? now - skillAt < 6.5f : now - skillAt < (cast > 0 ? SkillLead + FullCharge + 1.2f : 7f)) return;
                    bool heard = skillGap > (input == CutInput ? CutFor : SilentFor) - .1f, full = skillCharge >= 1f, charged = skillCharge > .2f;
                    bool good = heard && (input == CutInput ? full && cast > 0 && hero.LastRangedPower > 1f : charged && cast == 0 && !hero.IsChargingRanged);
                    string told = $"seat {seat} {hero.Def.id} {InputName(input)}: no input for {skillGap:0.00} s, charge {skillCharge:0.00}, shots {cast}, power {hero.LastRangedPower:0.00}, still charging {hero.IsChargingRanged}";
                    Debug.Log($"[LanTest] cut: {(good ? "good" : "WRONG")}, {told}");
                    if (!good) skillCuts.Add(told);
                    skillEndAt = now;
                    LanSession.Broadcast("qa/skill-end", $"{skillStep}||");
                    return;
                }
                if (cast <= 0 && now - skillAt < 7f) { skillQuietAt = -1f; return; }   // a slow machine's keys are still on the way (the T420s, 12-30)
                // over when the hero has stood free for a while (a form or a car that stays out is cut off at 7 s)
                bool quiet = hero.State == PlayerState.Free && hero.CastingSkill == null;
                if (!quiet) skillQuietAt = -1f; else if (skillQuietAt < 0f) skillQuietAt = now;
                float t = now - skillAt;
                if (t < SkillLead + (input == StageInput ? 2.6f : input == 3 ? FullCharge + .7f : 1.6f) || (skillQuietAt < 0f || now - skillQuietAt < .7f) && t < 7f) return;
                if (cast <= 0 || input == 3 && skillCharge < 1f)
                {
                    Fail($"seat {seat} {hero.Def.id}: {SkillInputs[input]} did not cast (count +{cast}, charge {skillCharge:0.00}, " +
                        $"state {hero.State}, back hops {hero.BackHops}; clips {Shown(skillClips)})");
                    return;
                }
                // 近战段数提示器 (coop37): the stages full, then one out (雅美's 形意拳 is a counted stance since 12-21)
                int stageRows = skillLamps.Keys.Count(k => k.Contains(" stages "));
                if (input == StageInput && stageRows < 2)
                { Fail($"seat {seat} {hero.Def.id}: the melee stages are not over its head (lamps {Shown(skillLamps)})"); return; }
                skillEndAt = now;
                Debug.Log($"[LanTest] skills: seat {seat} {hero.Def.id} {SkillInputs[input]} cast; the host drew clips {Shown(skillClips)}; lamps {Shown(skillLamps)}; {skillRocks} meteors at once");
                LanSession.Broadcast("qa/skill-end", $"{skillStep}|{Told(skillClips)}|{Told(skillLamps)}");
            }
            else
            {
                LanWorld.TestInput(Vector2.zero);
                if (proofs.Count == count - 1 && now >= nextAdvance)
                {
                    nextAdvance = now + .3f;
                    LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                }
                if (finishAcks.Count == count - 1) Pass();
            }
        }
    }
}
#endif
