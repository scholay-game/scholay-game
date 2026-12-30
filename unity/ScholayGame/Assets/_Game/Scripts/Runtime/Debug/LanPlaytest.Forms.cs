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
    // there (LanVisualCheck: all frames of the eight forms, the doors, and the body
    // frames of every clip). Then, in the first room
    // with the enemies gone, the host casts the forms one after another: 射水鱼, 白鹤镖客, 螳螂忍者, 白色精灵长颈鹿, 水之灵
    // (anglerfish), 土之灵 (stone golem), 火之灵 (lava beast), 木之灵 (vine unicorn). The hero's own machine walks the form
    // about and, as a golem or a lava beast, punches, through the real input messages. A teammate gets up on the
    // white giraffe and on 木之灵 by its own F, throws, leaps off, gets up again and down by F: both riding pictures must be on
    // every screen, and only the giraffe's first ride heals. While a form runs, every machine
    // notes what is on its own screen: the form's frames, her darts, the arrow that carries 雅美 to her form, the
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
            ("giraffe.fumbo.transform.a", "雅美 白鹤镖客 (crane)", "yami-crane-"),
            ("giraffe.fumbo.transform.b", "雅美 螳螂忍者 (mantis)", "yami-mantis-"),
            ("giraffe.fumbo.transform.ult", "雅美 白色精灵长颈鹿 (white giraffe)", "giraffe-hd_"),
            ("zebra.fumbo.transform.core", "热烈 水之灵 (anglerfish)", "relie-water-spirit_"),
            ("zebra.fumbo.transform.a", "热烈 土之灵 (stone golem)", "relie-stone-golem-hd_"),
            ("zebra.fumbo.transform.b", "热烈 火之灵 (lava beast)", "relie-lava-beast-hd_"),
            ("zebra.fumbo.transform.ult", "热烈 木之灵 (vine unicorn)", "relie-vine-unicorn-hd_"),
        };
        // --shots: how long after the form's first picture each machine saves its screen (a dive, a stride, a punch,
        // a rider up on the giraffe and on 木之灵)
        static readonly float[] FormShotAfter = { .08f, 1.3f, 1.3f, 2.1f, .75f, 1.8f, 1.8f, 2.1f };
        const float FormLead = .4f, FormSlack = .4f;

        int formStep = -1, formPunches;      // the form every machine is watching
        float formRideAt;   // when the host's own rider last pressed one, seconds after the form's first picture: a stalled frame presses late
        int formRideKey, formRideSeen, formRideHp;   // the rider's keys pressed and answered, and its health before the first
        float formAt, formBeganAt, formQuietAt, formEndAt = -1f, formArtAt;
        float formArt, formHidden, formHostArt, formHostHidden;   // seconds with the form's pictures on screen, and with the hero itself not drawn
        bool formTapped, formFoe, formCast, formLeapt, formMounted, formRecast, formCompared, formShot, formNamesChecked;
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
            formArt = formHidden = 0f; formRideAt = 0f; formPunches = formRideKey = formRideSeen = 0;
            formTapped = formFoe = formCast = formLeapt = formMounted = formRecast = formCompared = formShot = false;
            formRun.Clear(); formHeld.Clear();
        }

        // Every picture the host may send by its name finds that same picture on this machine (LanVisualCheck): the
        // body frames of every clip in the room, every frame of the eight forms and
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
            string more = art.Replace("-hd_", "-more_"), last = art.Replace("-hd_", "-low_");   // the form's second sheet, the giraffe's third
            bool any = false;
            formNow.Clear();
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (!LanWorld.Seen(sr)) continue;
                string name = sr.sprite.name;
                if (name.StartsWith(art, StringComparison.Ordinal) || name.StartsWith(more, StringComparison.Ordinal) || name.StartsWith(last, StringComparison.Ordinal)) { any = true; formNow.Add(name); }
                else if (name.StartsWith("yami-darts_", StringComparison.Ordinal)) formNow.Add("dart");   // the crane's and the mantis's
                else if (name.StartsWith("fxlib-claw-", StringComparison.Ordinal)) formNow.Add(name[..name.LastIndexOf('-')]);   // the mantis's cuts
                else if (name == "relie-stone-throw_05") formNow.Add("half boulder");   // behind the first enemy
                else if (name.StartsWith("relie-stone-throw", StringComparison.Ordinal)) formNow.Add("stone");
                else if (name.StartsWith("relie-lava-spit", StringComparison.Ordinal)) formNow.Add("lava");
                else if (name.StartsWith("relie-knight-", StringComparison.Ordinal)) formNow.Add("phantom");   // 鹿骨骑士, behind 木之灵 and going out
                else if (FormRider(formStep) >= 0 && name.Contains("-ride") && !name.StartsWith("skill-", StringComparison.Ordinal)) formNow.Add(name);   // on the giraffe's back
                else if (name.StartsWith("giraffe-rein", StringComparison.Ordinal)) formNow.Add("reins of light");
                else if (name == "shot-arrow") formNow.Add("card arrow");
                else if (name.Contains("-light-gate_")) formNow.Add("door of light");
            }
            // the golem's stones and the lava: in the air, and what a full charge bursts into on an enemy; the air behind the shuriken and the feathered dart
            foreach (var burst in FindObjectsByType<FxBurstPlayer>(FindObjectsSortMode.None))
                if (burst.name.Contains(" charge-") && !burst.name.Contains("charge-hold") || burst.name.Contains(" star-wake") || burst.name.Contains(" plume-wake") ||
                    burst.name.Contains(" crane-") || burst.name.Contains(" mantis-")) formNow.Add(burst.name);   // and what their legs and feet stir up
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
            LanWorld.TestShades(visualShades);
            foreach (string shadow in visualShades) if (shadow.StartsWith("shadow of seat", StringComparison.Ordinal)) formNow.Add(shadow);   // her shape or the form's, on its own or in the mount's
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

        // The hero's own machine moves it: a walk to the right and back as a crane, a mantis, a giraffe or a unicorn (then K
        // once as a giraffe; as a crane or a mantis K, J tapped and J held), three punches as a golem or a lava beast. Timed
        // from the form's first picture on this machine, not from the cast: the cards take up to 1.5 s to cast, and then
        // her arrow flies ahead before she changes (no aim since 12-21).
        void DriveForm(float now)
        {
            if (formArtAt >= 0f && FormRider(formStep) == LanSession.LocalSeat) { DriveRider(now - formArtAt); return; }
            if (formStep < 0 || FormSeat(formStep) != LanSession.LocalSeat || formArtAt < 0f) { LanWorld.TestInput(Vector2.zero); return; }
            float t = now - formArtAt - (FormRider(formStep) >= 0 ? RideWait : 0f);   // a mount stands until its rider is up
            var move = Vector2.zero;
            bool punch = false, tap = false, hold = false;
            switch (formStep)
            {
                case 1: case 2: case 3: case 7:
                    move = t > .6f && t < 1.8f ? Vector2.right : t >= 1.8f && t < 2.8f ? Vector2.left : Vector2.zero;
                    if (formStep == 7)
                    {   // its rider is down for good by now; off to the right at the gallop, J held there and let go: the phantom goes out
                        if (t >= 5.9f && t < 8.1f) move = Vector2.right;
                        hold = t >= 6.8f && t < 7.6f;
                    }
                    if (formStep <= 3 && formPunches < 1 && t >= 3.2f) { punch = true; formPunches++; }
                    if (formStep <= 2) { tap = !formTapped && t >= 4.4f; formTapped |= tap; hold = t >= 5.2f && t < 6.4f; }
                    break;
                case 5: case 6:
                    if (formPunches < 3 && t >= 1f + formPunches * 1.4f) { punch = true; formPunches++; }
                    // J tapped, then held to a full charge and let go, at the enemy the host stands before it (FormsHost)
                    tap = !formTapped && t >= 5.4f; formTapped |= tap;
                    hold = t >= 6.6f && t < 8.4f;
                    break;
            }
            LanWorld.TestInput(move, melee: punch, fireTap: tap, fire: hold);
        }

        // Who gets up on the white giraffe and on 木之灵 by its own F: 热烈 on the one, on the other the last seat (with four players 巴克, who draws, fires and reloads there; with two 雅美).
        int FormRider(int step) => step == 3 ? 1 : step == 7 ? count > 3 ? 3 : count > 2 ? 2 : 0 : -1;
        // Seconds after the form's first picture: F up, K (the mount's: nothing), J, a jump off, F up again, F down.
        static readonly float[] RideKeys = { 1.6f, 2.4f, 3.1f, 3.8f, 5.2f, 6.4f };
        const float RideOver = 7.4f, RideBeside = 1.15f, RideWait = 1.3f, RideAnswer = .45f;   // RideAnswer: the longest a key may take to show on the host

        void DriveRider(float t)
        {
            bool Due(int key)
            {
                if (formRideKey != key || t < RideKeys[key]) return false;
                formRideKey++; formRideAt = t;
                return true;
            }
            bool up = Due(0), strike = Due(1), shoot = Due(2), leap = Due(3), again = Due(4), down = Due(5), ride = up || again || down;
            if (ride && string.IsNullOrWhiteSpace(LanWorld.LocalVehicleHint))
            { Fail($"{FormCasts[formStep].name}: no F shown to the rider {Seconds(t)} s in"); return; }
            LanWorld.TestInput(Vector2.zero, fireTap: shoot, melee: strike, jump: leap, ride: ride);
        }

        // On the host: every key of the rider did what it should, and only the first time up healed. False once it failed.
        bool RideAsAsked(PlayerController mount, float now)
        {
            string name = FormCasts[formStep].name;
            var rider = LanWorld.ForSeat(FormRider(formStep));
            float t = now - formArtAt;
            if (!formMounted)
            {   // beside it and hurt, so that healing shows; 木之灵 has come out of its door by now
                formMounted = true;
                rider.Teleport(mount.X - .8f, mount.Body.depth, 1f);
                rider.SetFormHealth(rider.maxHp / 5);
                formRideHp = rider.Hp;
                return true;
            }
            if (t >= RideKeys[3] && t < Mathf.Max(RideKeys[3], formRideAt) + RideAnswer && !rider.OnSaddle && rider.State == PlayerState.Air && rider.Body.seatLift == 0f) formLeapt = true;
            for (int key = 0; key < RideKeys.Length; key++)
            {
                if (key != formRideSeen || t < Mathf.Max(RideKeys[key], formRideAt) + RideAnswer) continue;
                formRideSeen++;
                bool sits = key is not 3 and not 5;
                if (rider.OnSaddle != sits || !sits && rider.Body.seatLift != 0f || rider.State == PlayerState.Melee)
                { Fail($"{name}: after key {key} the rider {(rider.OnSaddle ? "sits" : "is off")}, {rider.State}, seat {Seconds(rider.Body.seatLift)}"); return false; }
                if (key == 3 && !formLeapt) { Fail($"{name}: the rider got off without a leap"); return false; }
                int hp = formRideHp + (formStep == 3 ? Mathf.Max(1, rider.maxHp / 4) : 0);
                if (rider.Hp != hp) { Fail($"{name}: after key {key} the rider has {rider.Hp} HP, not {hp} (from {formRideHp})"); return false; }
                Debug.Log($"[LanTest] forms: {name}: rider's key {key} done, {(sits ? "up" : "down")}, {rider.Hp} HP");
                if (key < RideKeys.Length - 1) continue;
                foreach (var gone in new[] { rider, mount })
                {   // either of them walks off through a door alone: they part, and the rider is not left up in the air
                    bool up = YamiPracticeCombat.TryRide(rider) || WizardPractice.TryRide(rider);
                    gone.LeaveRoom();
                    if (!up || rider.Body.seatLift != 0f || YamiPracticeCombat.LetGo(rider) || WizardPractice.LetGo(rider))
                    { Fail($"{name}: up {up}, then {gone.Def.id} left the room and the rider stayed on (seat {Seconds(rider.Body.seatLift)})"); return false; }
                }
            }
            return true;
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
                level.ClearEnemies();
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
                {   // the slowest: the white giraffe's card takes 1.5 s, then the arrow flies a third of a second
                    if (t > 8f) Fail($"{cast.name}: the hero never changed on the host");
                    return;
                }
                if (FormRider(formStep) >= 0 && formArtAt >= 0f && now - formArtAt >= RideBeside && !RideAsAsked(hero, now)) return;
                // 雅美 turns back by casting the same card again, timed like DriveForm from the form's first picture: after
                // the K at 3.2 s has played out, since a cast's windup holds the form on its frame. The dives and 热烈's
                // spirits run out by themselves.
                if (!formRecast && formStep is >= 1 and <= 3 && formArtAt >= 0f && now - formArtAt >= (formStep == 3 ? RideOver : 7.4f))
                {
                    formRecast = true;
                    if (!CastForm(hero, cast.skill)) Debug.Log($"[LanTest] forms: {cast.name} was not cast again to turn back; the form runs out");
                }
                if (formStep is 5 or 6 or 7 && !formFoe && formArtAt >= 0f && now - formArtAt >= (formStep == 7 ? 5.6f + RideWait : 5f))
                {   // something for the stones, the lava and the vines to hit, gone with the next form
                    formFoe = true;
                    foreach (var d in Campaign.AllEnemies())
                        if (d.prefix == "shieldmech") { level.SpawnCampaignEnemy(d, hero.X + hero.Facing * 3.5f, hero.Body.depth); break; }
                }
                if (concealed)
                {
                    formQuietAt = -1f;
                    if (t > 30f) Fail($"{cast.name}: still in the form after {Seconds(t)} s");
                    return;
                }
                if (formQuietAt < 0f) formQuietAt = now;
                if (now - formQuietAt < .8f) return;
                if (formStep is 5 or 6 && !formHeld.Keys.Any(k => k.Contains(formStep == 5 ? " charge-stone" : " charge-lava")))
                { Fail($"{cast.name}: a full charge did not burst into its own thing on the host: {Shown(formHeld)}"); return; }
                if (formStep == 7 && !formHeld.ContainsKey("phantom")) { Fail($"{cast.name}: no phantom went out on the host: {Shown(formHeld)}"); return; }
                if (FormRider(formStep) >= 0 && (formRideSeen < RideKeys.Length || formHeld.Keys.Count(k => k.Contains("-ride")) < 2))
                { Fail($"{cast.name}: {formRideSeen} of {RideKeys.Length} rider's keys seen, or not both riding pictures on the host: {Shown(formHeld)}"); return; }
                if (formStep == 5 && !formHeld.ContainsKey("half boulder"))
                { Fail($"{cast.name}: the boulder did not fly on as a smaller piece on the host: {Shown(formHeld)}"); return; }
                if (formStep is 1 or 2 && !formHeld.ContainsKey("dart")) { Fail($"{cast.name}: no dart flew on the host: {Shown(formHeld)}"); return; }
                if (formStep is not 1 and not 2 && formHeld.Keys.Any(k => k.Contains(" charge-impact") || formStep != 7 && k.Contains(" charge-release")))
                { Fail($"{cast.name}: her magic still bursts: {Shown(formHeld)}"); return; }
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
