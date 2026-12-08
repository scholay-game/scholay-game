#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario forms`: co-op guests see 雅美's card forms and 热烈's spirits as the host does. Seat 0 plays 雅美 and
    // seat 1 热烈. First, every machine checks that every name the host may send for a picture finds that same picture
    // there (LanVisualCheck: all frames of the eight forms, the deer's hoof fire, the strips of the doors, and the body
    // frames of every clip). Then, in the first room
    // with the enemies gone, the host casts the forms one after another: 射水鱼, 梅花鹿, 牦牛, 白色精灵长颈鹿, 水之灵
    // (anglerfish), 土之灵 (stone golem), 火之灵 (lava beast), 木之灵 (vine unicorn). The hero's own machine walks the form
    // about and, as a golem or a lava beast, punches, through the real input messages. While a form runs, every machine
    // notes what is on its own screen: the form's frames, the hoof fire, the arrow that carries 雅美 to her form, the
    // door, and whether the hero itself and its floor shadow are drawn. The host then tells what it showed, and each
    // guest must have shown the same: everything the host kept on screen for a moment without a break and nothing else
    // for that long, the form's pictures for about as many seconds, and the hero hidden for about as many seconds.
    // `--shots <dir>` runs the players in windows and saves each machine's screen once in every form.
    // The players start without -campaign-progression, so the host can cast every form.
    public sealed partial class LanPlaytest
    {
        // the skill, its name in the log, and what its frames' names begin with
        static readonly (string skill, string name, string art)[] FormCasts =
        {
            ("giraffe.fumbo.transform.core", "雅美 射水鱼 (archerfish)", "archerfish_"),
            ("giraffe.fumbo.transform.a", "雅美 梅花鹿 (deer)", "deer-hd_"),
            ("giraffe.fumbo.transform.b", "雅美 牦牛 (yak)", "yak-hd_"),
            ("giraffe.fumbo.transform.ult", "雅美 白色精灵长颈鹿 (white giraffe)", "giraffe-hd_"),
            ("zebra.fumbo.transform.core", "热烈 水之灵 (anglerfish)", "relie-water-spirit_"),
            ("zebra.fumbo.transform.a", "热烈 土之灵 (stone golem)", "relie-stone-golem-hd_"),
            ("zebra.fumbo.transform.b", "热烈 火之灵 (lava beast)", "relie-lava-beast-hd_"),
            ("zebra.fumbo.transform.ult", "热烈 木之灵 (vine unicorn)", "relie-vine-unicorn-hd_"),
        };
        // --shots: how long after the form's first picture each machine saves its screen (a dive, a stride, a punch,
        // the leap out of the door)
        static readonly float[] FormShotAfter = { .08f, 1.3f, 1.3f, 1.3f, .75f, 1.8f, 1.8f, .3f };
        const float FormLead = .4f, FormSlack = .4f;

        int formStep = -1, formPunches;      // the form every machine is watching
        float formAt, formBeganAt, formQuietAt, formEndAt = -1f, formArtAt;
        float formArt, formHidden, formHostArt, formHostHidden;   // seconds with the form's pictures on screen, and with the hero itself not drawn
        bool formCast, formRecast, formCompared, formShot, formNamesChecked;
        string formHostHeld, formNamesBroken;
        // each thing on this screen: the stretch it is in now, and its longest stretch without a break
        readonly Dictionary<string, float> formRun = new(), formHeld = new();
        readonly HashSet<string> formNow = new();
        readonly HashSet<int> formAgreed = new();

        static int FormSeat(int step) => step < 4 ? 0 : 1;
        static string Seconds(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);

        void HandleForms(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/form-same" && int.TryParse(payload, out int step) && step == formStep) formAgreed.Add(sender);
                if (kind == "qa/form-differs") Fail($"seat {sender} drew something else: {payload}");
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/form-go" && int.TryParse(payload, out int next) && next >= 0 && next < FormCasts.Length)
                BeginFormStep(next, Time.realtimeSinceStartup);
            if (kind == "qa/form-end" && payload.Split('|') is { Length: 4 } told && int.TryParse(told[0], out int ended) && ended == formStep &&
                float.TryParse(told[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float art) &&
                float.TryParse(told[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float hidden))
            { formHostHeld = told[1]; formHostArt = art; formHostHidden = hidden; formEndAt = Time.realtimeSinceStartup; }
        }

        void BeginFormStep(int step, float now)
        {
            formStep = step; formAt = now; formBeganAt = formQuietAt = formEndAt = formArtAt = -1f;
            formArt = formHidden = 0f; formPunches = 0;
            formCast = formRecast = formCompared = formShot = false;
            formRun.Clear(); formHeld.Clear();
        }

        // Every picture the host may send by its name finds that same picture on this machine (LanVisualCheck): the
        // body frames of every clip in the room, every frame of the eight forms, the deer's hoof fire and the strips of
        // the doors. The first that does not, or null. Also used by the visuals scenario.
        string PictureNamesBroken()
        {
            string broken = LanVisualCheck.Broken(LanWorld.Assets, out int clips, out int pictures);
            if (broken == null)
                Debug.Log($"[LanTest] {scenario}: all {pictures} pictures sent by name are found on this machine ({clips} clips, the forms, the doors)");
            return broken;
        }

        // What is on this machine's screen in this frame, and for how long.
        void WatchForm(float now)
        {
            float dt = Time.unscaledDeltaTime;
            string art = FormCasts[formStep].art;
            bool any = false;
            int strips = 0;
            formNow.Clear();
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (!LanWorld.Seen(sr)) continue;
                string name = sr.sprite.name;
                if (name.StartsWith(art, StringComparison.Ordinal)) { any = true; formNow.Add(name); }
                else if (name.StartsWith("embers_", StringComparison.Ordinal)) formNow.Add("hoof fire");
                else if (name == "shot-arrow") formNow.Add("card arrow");
                else if (name.StartsWith("relie-spirit-gate_", StringComparison.Ordinal)) strips++;
            }
            if (strips > 0) formNow.Add($"door of {strips} strips");
            if (LanWorld.TestSeatDrawn(FormSeat(formStep)) is { } drawn)
            {
                formNow.Add(drawn.hero ? "hero drawn" : "hero hidden");
                formNow.Add(drawn.shadow ? "shadow drawn" : "shadow hidden");
                if (!drawn.hero) formHidden += dt;
            }
            if (any)
            {
                formArt += dt;
                if (formArtAt < 0f) formArtAt = now;
            }
            foreach (string thing in formNow)
            {
                formRun.TryGetValue(thing, out float run);
                formRun[thing] = run += dt;
                if (!formHeld.TryGetValue(thing, out float best) || run > best) formHeld[thing] = run;
            }
            foreach (string thing in formRun.Keys.ToArray())
                if (!formNow.Contains(thing)) formRun[thing] = 0f;
            if (shots != null && !formShot && formArtAt >= 0f && now - formArtAt >= FormShotAfter[formStep])
            {
                formShot = true;
                SaveScreen($"form{formStep + 1}-{art.TrimEnd('_')}-seat{ordinal}.png");
            }
        }

        // The hero's own machine moves it: a walk to the right and back as a deer, a yak, a giraffe or a unicorn (then K
        // once as a deer or a giraffe: the antler toss, the neck swing), three punches as a golem or a lava beast. Timed
        // from the form's first picture on this machine, not from the cast: the cards take up to 1.5 s to cast, and
        // 雅美's aim lets go by itself only once the arrows have been left alone for a while, so a key pressed by the
        // clock would keep the white giraffe's aim open.
        void DriveForm(float now)
        {
            if (formStep < 0 || FormSeat(formStep) != LanSession.LocalSeat || formArtAt < 0f) { LanWorld.TestInput(Vector2.zero); return; }
            float t = now - formArtAt;
            var move = Vector2.zero;
            bool punch = false;
            switch (formStep)
            {
                case 1: case 2: case 3: case 7:
                    move = t > .6f && t < 1.8f ? Vector2.right : t >= 1.8f && t < 2.8f ? Vector2.left : Vector2.zero;
                    if ((formStep == 1 || formStep == 3) && formPunches < 1 && t >= 3.2f) { punch = true; formPunches++; }
                    break;
                case 5: case 6:
                    if (formPunches < 3 && t >= 1f + formPunches * 1.4f) { punch = true; formPunches++; }
                    break;
            }
            LanWorld.TestInput(move, melee: punch);
        }

        static bool CastForm(PlayerController hero, string id)
        {
            var skill = hero.Kit is YamiKit yami ? yami.TestSkill(id) : hero.Kit?.PracticeSkill(id);
            if (skill == null) return false;
            skill.ReadyAt = 0f;
            return hero.UseSkillForTest(skill);
        }

        // 雅美 and 热烈 near each other, so both are on both their screens; the others out of the way.
        static void PlaceFormHero(int seat) =>
            LanWorld.ForSeat(seat).Teleport(seat < 2 ? -4f : 4f + seat * 1.5f, seat == 0 ? 2.2f : seat == 1 ? 3.8f : 3f, 1f);

        // Seconds on screen here and on the host: about the same, and not none here when the host showed it for a moment.
        static string Apart(string what, float here, float host) =>
            host >= SkillMoment && here <= 0f ? $"the host showed {what} for {Seconds(host)} s, never here" :
            Mathf.Abs(here - host) > FormSlack ? $"{what}: {Seconds(here)} s here, {Seconds(host)} s on the host" : null;

        void FormsTick(float now)
        {
            if (!formNamesChecked)
            {   // a name that finds nothing fails the run with the first form, after every machine has compared that form
                formNamesChecked = true;
                if (PictureNamesBroken() is { } broken)
                {
                    formNamesBroken = "the host's name for a picture does not find it on this machine: " + broken;
                    Debug.Log("[LanTest] forms: " + formNamesBroken);
                }
            }
            if (ordinal == 0) { FormsHost(now); return; }
            if (formStep < 0 || formCompared) { LanWorld.TestInput(Vector2.zero); return; }
            WatchForm(now);
            DriveForm(now);
            // a little longer than the host: its last frames are still on the way
            if (formEndAt < 0f || now - formEndAt < .3f) return;
            formCompared = true;
            string form = FormCasts[formStep].name;
            string differs = Differs("picture", formHeld, formHostHeld) ?? Apart("the form's pictures", formArt, formHostArt) ??
                Apart("the hero hidden", formHidden, formHostHidden) ?? formNamesBroken;
            string here = $"{Shown(formHeld)}; the form's pictures {Seconds(formArt)} s (host {Seconds(formHostArt)}), " +
                $"the hero hidden {Seconds(formHidden)} s (host {Seconds(formHostHidden)})";
            if (differs != null)
            {
                LanSession.SendHost("qa/form-differs", $"{form}: {differs}");
                Fail($"{form} is not drawn here as on the host: {differs} (here: {here})");
                return;
            }
            Debug.Log($"[LanTest] forms: {form} drawn here as on the host: {here}");
            LanSession.SendHost("qa/form-same", formStep.ToString());
            if (formStep == FormCasts.Length - 1) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
            WriteShots();
        }

        void FormsHost(float now)
        {
            var level = FindAnyObjectByType<LevelDirector>();
            if (!level) return;
            if (stage == 0)
            {   // the room to themselves
                LanWorld.TestInput(Vector2.zero);
                if (now - roomAt < 1.5f) return;
                for (int seat = 0; seat < count; seat++)
                    if (LanWorld.ForSeat(seat) is not { IsAlive: true }) return;
                if (LanWorld.ForSeat(0).Def.id != "giraffe" || LanWorld.ForSeat(1).Def.id != "zebra")
                { Fail($"seat 0 plays {LanWorld.ForSeat(0).Def.id} and seat 1 {LanWorld.ForSeat(1).Def.id}, not 雅美 and 热烈"); return; }
                Enemy.AiPaused = true;
                level.ClearEnemies();
                for (int seat = 0; seat < count; seat++) PlaceFormHero(seat);
                nextAdvance = now + 1.2f;
                stage = 1;
            }
            else if (stage == 1)
            {
                LanWorld.TestInput(Vector2.zero);
                if (now < nextAdvance) return;
                int next = formStep + 1;
                PlaceFormHero(FormSeat(next));
                formAgreed.Clear();
                BeginFormStep(next, now);
                LanSession.Broadcast("qa/form-go", next.ToString());
                stage = 2;
            }
            else if (stage == 2)
            {
                var cast = FormCasts[formStep];
                var hero = LanWorld.ForSeat(FormSeat(formStep));
                if (!hero || !hero.IsAlive) { Fail($"{cast.name}: the hero is gone"); return; }
                WatchForm(now);
                DriveForm(now);
                float t = now - formAt;
                if (t < FormLead) return;
                if (!formCast)
                {
                    formCast = true;
                    if (!CastForm(hero, cast.skill)) { Fail($"{cast.name}: the host could not cast {cast.skill} (state {hero.State})"); return; }
                }
                bool concealed = hero.Kit.Concealed;
                if (concealed && formBeganAt < 0f) formBeganAt = now;
                if (formBeganAt < 0f)
                {   // the slowest: the white giraffe's card takes 1.5 s, then her aim waits 1.2 s for the arrows
                    if (t > 8f) Fail($"{cast.name}: the hero never changed on the host");
                    return;
                }
                // 雅美 turns back by casting the same card again, timed like DriveForm from the form's first picture: after
                // the K at 3.2 s has played out, since a cast's windup holds the form on its frame. The dives and 热烈's
                // spirits run out by themselves.
                if (!formRecast && formStep is >= 1 and <= 3 && formArtAt >= 0f && now - formArtAt >= 4f)
                {
                    formRecast = true;
                    if (!CastForm(hero, cast.skill)) Debug.Log($"[LanTest] forms: {cast.name} was not cast again to turn back; the form runs out");
                }
                if (concealed)
                {
                    formQuietAt = -1f;
                    if (t > 30f) Fail($"{cast.name}: still in the form after {Seconds(t)} s");
                    return;
                }
                if (formQuietAt < 0f) formQuietAt = now;
                if (now - formQuietAt < .8f) return;
                if (formArt < SkillMoment || formHidden < SkillMoment)
                {
                    Fail($"{cast.name}: the host itself showed the form's pictures for {Seconds(formArt)} s and hid the hero for {Seconds(formHidden)} s");
                    return;
                }
                formEndAt = now;
                Debug.Log($"[LanTest] forms: {cast.name}: the host drew {Shown(formHeld)}; the form's pictures {Seconds(formArt)} s, " +
                    $"the hero hidden {Seconds(formHidden)} s");
                LanSession.Broadcast("qa/form-end", $"{formStep}|{Told(formHeld)}|{Seconds(formArt)}|{Seconds(formHidden)}");
                stage = 3;
            }
            else if (stage == 3)
            {
                LanWorld.TestInput(Vector2.zero);
                if (formAgreed.Count == count - 1)
                {
                    if (formNamesBroken != null) { Fail(formNamesBroken); return; }
                    WriteShots();
                    nextAdvance = Time.realtimeSinceStartup + .8f; stage = formStep == FormCasts.Length - 1 ? 4 : 1;
                }
                else if (now - formEndAt > 8f) Fail($"only {formAgreed.Count} of {count - 1} guests answered for {FormCasts[formStep].name}");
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
