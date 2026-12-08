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
    // J held to a full charge and let go, and key 1. While a cast runs, every machine notes what it draws for that
    // seat: the hero's animation clips and the lamps over its head. The host then tells what it drew, and each guest
    // must have drawn the same: every clip and every row of lamps the host showed for a moment, and nothing else for
    // longer than a moment (a snapshot of lag, and a guest's own fire pose shown before the host answers, are shorter).
    // The players start without -campaign-progression, so every hero has its whole skill row.
    public sealed partial class LanPlaytest
    {
        static readonly string[] SkillInputs = { "J+L", "K+L", "K held", "J held", "key 1" };
        const float SkillLead = .4f, SkillMoment = .2f;

        int skillStep = -1;                 // seat * SkillInputs.Length + input: the cast every machine is watching
        int skillFrame, skillBefore;
        float skillAt, skillQuietAt, skillEndAt = -1f, skillCharge;
        bool skillCompared;
        string skillHostClips, skillHostLamps;
        readonly Dictionary<string, float> skillClips = new(), skillLamps = new();   // what was drawn here, in seconds
        readonly HashSet<int> skillAgreed = new();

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
            skillClips.Clear(); skillLamps.Clear();
        }

        // What this machine draws for the seat, by how long: the hero's clip, and the row of lamps over its head.
        void WatchSkill(int seat)
        {
            float dt = Time.unscaledDeltaTime;
            if (LanWorld.TestSeatClip(seat) is { } clip) { skillClips.TryGetValue(clip, out float t); skillClips[clip] = t + dt; }
            if (DamageNumbers.LampsShown(seat) is { } lamps)
            {
                var lit = lamps.Where(l => l != MeterLamp.Off).ToArray();
                string row = $"{lamps.Length} lamps {lit.Length} lit {string.Join("+", lit.Distinct().OrderBy(l => (int)l))}".TrimEnd();
                skillLamps.TryGetValue(row, out float t); skillLamps[row] = t + dt;
            }
        }

        // The seat's own machine presses the keys.
        void DriveSkill(float now)
        {
            int seat = skillStep / SkillInputs.Length;
            float t = now - skillAt - SkillLead;
            if (skillStep < 0 || seat != LanSession.LocalSeat || t < 0f) { LanWorld.TestInput(Vector2.zero); return; }
            int frame = skillFrame++;
            switch (skillStep % SkillInputs.Length)
            {
                case 0: LanWorld.TestInput(Vector2.zero, fireTap: frame == 0, hop: frame == 1, chord: frame == 1 ? PlayerController.RapidSlot : -1); break;
                case 1: LanWorld.TestInput(Vector2.zero, melee: frame == 0, hop: frame == 1, chord: frame == 1 ? PlayerController.ComboSlot : -1); break;
                case 2: LanWorld.TestInput(Vector2.zero, melee: frame == 0, meleeHeld: t < .6f); break;
                case 3: LanWorld.TestInput(Vector2.zero, fire: t < 1.2f); break;
                default: LanWorld.TestInput(Vector2.zero, slot: frame == 0 ? SkillLoadout.Cores : -1); break;
            }
        }

        // The count that goes up when the input did what it is for.
        static int SkillCount(PlayerController hero, int input) => input switch
        {
            0 or 1 => hero.ChordCasts,
            2 => hero.HoldCasts,
            3 => hero.ShotsFired,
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
            int seat = skillStep / SkillInputs.Length;
            WatchSkill(seat);
            DriveSkill(now);
            // a little longer than the host: its last frames are still on the way
            if (skillEndAt < 0f || now - skillEndAt < .3f) return;
            skillCompared = true;
            string cast = $"seat {seat}'s {SkillInputs[skillStep % SkillInputs.Length]}";
            string differs = Differs("clip", skillClips, skillHostClips) ?? Differs("lamps", skillLamps, skillHostLamps);
            if (differs != null)
            {
                LanSession.SendHost("qa/skill-differs", $"{cast}: {differs}");
                Fail($"{cast} is not drawn here as on the host: {differs} (here: clips {Shown(skillClips)}; lamps {Shown(skillLamps)})");
                return;
            }
            Debug.Log($"[LanTest] skills: {cast} drawn here as on the host: clips {Shown(skillClips)}; lamps {Shown(skillLamps)}");
            LanSession.SendHost("qa/skill-same", skillStep.ToString());
            if (skillStep == count * SkillInputs.Length - 1) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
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
                if (next >= count * SkillInputs.Length) { stage = 3; return; }
                var hero = LanWorld.ForSeat(next / SkillInputs.Length);
                if (!hero || !hero.IsAlive) { Fail($"seat {next / SkillInputs.Length} has no hero standing"); return; }
                skillBefore = SkillCount(hero, next % SkillInputs.Length);
                skillAgreed.Clear();
                BeginSkillStep(next, now);
                LanSession.Broadcast("qa/skill-go", next.ToString());
                stage = 2;
            }
            else if (stage == 2)
            {
                int seat = skillStep / SkillInputs.Length, input = skillStep % SkillInputs.Length;
                var hero = LanWorld.ForSeat(seat);
                if (!hero) { Fail($"seat {seat}'s hero is gone"); return; }
                if (skillEndAt >= 0f)
                {
                    LanWorld.TestInput(Vector2.zero);
                    if (skillAgreed.Count == count - 1) { nextAdvance = now + .8f; stage = 1; }
                    else if (now - skillEndAt > 8f) Fail($"only {skillAgreed.Count} of {count - 1} guests answered for seat {seat}'s {SkillInputs[input]}");
                    return;
                }
                WatchSkill(seat);
                DriveSkill(now);
                skillCharge = Mathf.Max(skillCharge, hero.RangedChargeProgress);
                // over when the hero has stood free for a while (a form or a car that stays out is cut off at 7 s)
                bool quiet = hero.State == PlayerState.Free && hero.CastingSkill == null;
                if (!quiet) skillQuietAt = -1f; else if (skillQuietAt < 0f) skillQuietAt = now;
                float t = now - skillAt;
                if (t < SkillLead + 1.6f || (skillQuietAt < 0f || now - skillQuietAt < .7f) && t < 7f) return;
                int cast = SkillCount(hero, input) - skillBefore;
                if (cast <= 0 || input == 3 && skillCharge < 1f)
                {
                    Fail($"seat {seat} {hero.Def.id}: {SkillInputs[input]} did not cast (count +{cast}, charge {skillCharge:0.00}, " +
                        $"state {hero.State}, back hops {hero.BackHops}; clips {Shown(skillClips)})");
                    return;
                }
                skillEndAt = now;
                Debug.Log($"[LanTest] skills: seat {seat} {hero.Def.id} {SkillInputs[input]} cast; the host drew clips {Shown(skillClips)}; lamps {Shown(skillLamps)}");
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
