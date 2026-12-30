#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario visuals` (four players: 牛犀犀 hosts; 巴克, 雅美 and 热烈 are guests). Two things about what a guest sees:
    //
    // 1. The pictures the host shares apart from the actors (LanVisual): arrows, landing marks, the 宝贝球, followers
    //    and their missiles, summoned cats and dogs, the summon gate, 爆炸符's talisman, the monkey's muzzle flash. First
    //    every machine checks that every name the host may send finds its picture there (LanVisualCheck). Then, in the
    //    first room with one sturdy enemy to aim at, the host goes through the moves one after another. While a move
    //    runs, every machine notes the shared pictures on its own screen. The host then tells what it showed, and each
    //    guest must have shown the same: everything the host kept on screen for a moment and nothing else for that
    //    long, every picture the move is about (even a flash shorter than a moment), each lit by the room or glowing
    //    as on the host, and none drawn as the plain circle that stands for a name this machine cannot find.
    // 2. A guest walks its own hero a little ahead of the host's answer. While the host holds the hero where it stands
    //    (雅美 drawing her bow or aiming a landing mark, 热烈 in 阳掌, a hero braced in 接招 or standing in the 老爷车) it
    //    must not: the hero's own machine presses a direction through the real input messages and measures how far
    //    from the host's position it draws the hero. The first step is the measure's own control: walking freely, the
    //    hero is drawn ahead.
    //
    // A difference does not stop the run: every step is gone through, and the run fails at the end with all of them.
    // The host also lists what came on its screen during a step without a shared picture (not an actor, not there
    // before the step). That list is for reading and fails nothing: hit sparks and bursts, swing marks, charge flashes
    // and cast shadows are in it, which every machine draws for itself from the hit and swing messages and the actors.
    // Anything else in it is a picture the guests do not get.
    // `--shots <dir>` saves each machine's picture of the room once in every step, all framed on the hero whose turn
    // it is and taken when the step's picture is on that machine (VisualShots), to look at host and guests side by
    // side (the comparison itself goes by the pictures' names, not by where or how they are drawn).
    // The players start without -campaign-progression, so the host can cast every move.
    public sealed partial class LanPlaytest
    {
        enum Act { Walk, Bow, Rain, Iai, Sword, Tracking, WoodHand, Ball, Caught, Cats, Dogs, Gate, FireGate, ElementGate, Trigrams, Talisman, Palm, Monkey, Brace, Car }

        // The move, its name in the log, the seat whose hero does it, how long the step runs, and for how many seconds
        // the hero's own machine must find it held while it presses a direction (0: not measured; -1: the control,
        // where it must be drawn ahead). A step is as long as the move's cast time (SkillCastTimings) plus the move:
        // 神剑御雷 casts for 1.8 s, 召唤之门 for 1.6 s and then stands for 7 s.
        static readonly (Act act, string name, int seat, float seconds, float held)[] VisualSteps =
        {
            (Act.Walk, "雅美 walks freely (the measure's control)", 2, 1.8f, -1f),
            (Act.Bow, "雅美 长按 J: the bow's landing mark", 2, 3f, .5f),
            (Act.Rain, "雅美 神圣箭雨: ten taps of J, each an arrow up and five down around her", 2, 6.4f, 0f),
            (Act.Iai, "雅美 古式居合: the heavy arrow", 2, 2.2f, 0f),
            (Act.Sword, "雅美 神剑御雷: twelve light swords, sent by J, and the thunder", 2, 7.4f, 0f),
            (Act.Tracking, "雅美 浮空追踪箭: the tracking arrows", 2, 3.4f, 0f),
            (Act.WoodHand, "雅美's follower 枯木之手", 2, 2.6f, 0f),
            (Act.Ball, "热烈 宝贝球", 3, 2.4f, 0f),
            (Act.Caught, "热烈's caught follower and its missiles", 3, 3.6f, 0f),
            (Act.Cats, "热烈 脏辫狮子", 3, 3.6f, 0f),
            (Act.Dogs, "热烈 召唤犬群", 3, 3.6f, 0f),
            (Act.Gate, "热烈 召唤之门", 3, 9.6f, 0f),
            (Act.FireGate, "热烈 火焰之门", 3, 10.4f, 0f),
            (Act.ElementGate, "热烈 元素之门: its thirty shots, and it bursts", 3, 15f, 0f),
            (Act.Trigrams, "热烈 八卦阵: eight taps of K, and it goes up in smoke", 3, 9f, 0f),
            (Act.Talisman, "热烈 长按 K 接招, then 爆炸符's talisman", 3, 3.2f, .5f),
            (Act.Palm, "热烈 阳掌", 3, 2.4f, .15f),
            (Act.Monkey, "巴克's follower 拆件猴 and its muzzle flash", 1, 3.8f, 0f),
            (Act.Brace, "巴克 长按 K 接招", 1, 2.8f, .5f),
            (Act.Car, "巴克 stands in 牛犀犀's 老爷车", 1, 3.6f, .5f),
        };
        // --shots: when each machine takes its picture of a step. Not before `after` seconds into it, and then as soon
        // as a shared picture whose name begins with `picture` is on that machine (an arrow is in the air for a fifth
        // of a second, and a guest shows it a moment after the host); null: at `after`. `ahead`: how far in front of
        // the hero whose turn it is the picture is centred. Taking a picture stops the machine for a moment (up to a
        // third of a second), and every machine takes it at about the same time: a step that holds a key takes its
        // picture after the key is let go (DriveVisual), unless what it shows is there only while the key is held.
        static readonly (float after, string picture, float ahead)[] VisualShots =
        {
            (1f, null, 2.25f),                     // Walk
            (.65f, "shape-FloorTarget", 2.25f),    // Bow: the mark is there only while J is held (.4 to 2 s)
            (1.8f, "shot-arrow", .5f),             // Rain: the arrows fall around her
            (.4f, "shot-arrow", 2.25f),            // Iai
            (2.3f, "shot-arrow", 2.25f),           // Sword: the swords over her head and the first ones sent
            (.9f, "shot-arrow", 2.25f),            // Tracking
            (1.5f, null, 2.25f),                   // WoodHand
            (1f, null, -2f),                       // Ball: thrown away from the enemy
            (1f, "shot-homing", 2.25f),            // Caught
            (2.4f, null, 2.25f),                   // Cats
            (2.6f, null, 2.25f),                   // Dogs
            (4f, null, 2.25f),                     // Gate
            (4.5f, null, 2.25f),                   // FireGate
            (4f, null, 2.25f),                     // ElementGate
            (3.4f, null, 2.25f),                   // Trigrams
            (1.9f, "shape-Square", 2.25f),         // Talisman: after the held K (.4 to 1.9 s)
            (.7f, null, 2.25f),                    // Palm
            (1f, "fxlib-fx-muzzle", 2.25f),        // Monkey
            (2f, null, 2.25f),                     // Brace: after the held K (.4 to 1.9 s); taken at .7 s it stopped
                                                   // every machine for .34 s while K was held (12-07)
            (2.6f, null, 2.25f),                   // Car: after he lets go of the direction (2.4 s)
        };
        static readonly string[] VisualHeroes = { "rhino", "gorilla", "giraffe", "zebra" };
        static readonly (float x, float depth)[] VisualSpots = { (-7f, 1.2f), (-4.6f, 2f), (-2.2f, 2.8f), (.2f, 3.6f) };
        // in the painted camp the four stand in the training yard: the same spots there are outside the pups' fence
        static (float x, float depth) VisualSpot(int seat) =>
            Camp.Here ? (VisualSpots[seat].x + 43.5f, VisualSpots[seat].depth + 12f) : VisualSpots[seat];
        static readonly string[] VisualDoing = { "-idle", "-move", "-attack", "-death" };
        const float VisualLead = .4f, VisualDrift = .05f;
        // a machine that stood still this long in a step says so: after .35 s without a guest's news the host lets go
        // of its held keys (LanWorld.DrivePlayers), which ends an aim or a held K, and the step then fails for the
        // Mac's load and not for the game
        const float VisualStallNote = .3f;

        int visualStep = -1, visualTaps, visualFrame;
        float visualAt, visualEndAt = -1f, visualFailAt = -1f, visualMoveFor, visualHeldFor, visualLedHeld, visualLedFree;
        float visualStall;   // the longest this machine stood still in the step (one frame)
        bool visualBegun, visualCompared, visualNamesChecked, visualShot;
        string visualHostHeld;
        string[] visualNeeds = Array.Empty<string>();
        Enemy visualDummy;
        // each shared picture on this screen: the stretch it is in now, and its longest stretch without a break
        readonly Dictionary<string, float> visualRun = new(), visualHeld = new();
        readonly HashSet<string> visualNow = new(), visualLost = new();
        readonly List<(SpriteRenderer sr, string name)> visualShared = new();
        readonly HashSet<int> visualAnswered = new();
        readonly List<string> visualFailures = new();
        // the host's list of what it drew without a shared picture: the renderers on screen when the step began, the
        // shared ones in this frame, and for how long each of the others has shown (all of a kind added up)
        readonly HashSet<int> visualStanding = new(), visualSharedNow = new();
        readonly Dictionary<string, float> visualUnshared = new();
        bool visualStood;

        void HandleVisuals(int sender, string kind, string payload)
        {
            if (LanSession.IsHost)
            {
                if (kind == "qa/visual-same" && int.TryParse(payload, out int step) && step == visualStep) visualAnswered.Add(sender);
                if (kind == "qa/visual-differs" && payload.Split(new[] { '|' }, 2) is { Length: 2 } said &&
                    int.TryParse(said[0], out int at) && at == visualStep)
                {
                    visualAnswered.Add(sender);
                    visualFailures.Add($"seat {sender}: {said[1]}");
                    Debug.Log($"[LanTest] visuals: NOT AS ON THE HOST at seat {sender}: {said[1]}");
                }
                return;
            }
            if (sender != 0) return;
            if (kind == "qa/visual-go" && payload.Split(new[] { '|' }, 2) is { Length: 2 } go && int.TryParse(go[0], out int next) &&
                next >= 0 && next < VisualSteps.Length)
            {
                BeginVisualStep(next, Time.realtimeSinceStartup);
                visualNeeds = go[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            }
            if (kind == "qa/visual-end" && payload.Split(new[] { '|' }, 2) is { Length: 2 } end && int.TryParse(end[0], out int ended) &&
                ended == visualStep)
            { visualHostHeld = end[1]; visualEndAt = Time.realtimeSinceStartup; }
        }

        void BeginVisualStep(int step, float now)
        {
            visualStep = step; visualAt = now; visualEndAt = -1f;
            visualTaps = visualFrame = 0;
            visualMoveFor = visualHeldFor = visualLedHeld = visualLedFree = visualStall = 0f;
            visualBegun = visualCompared = visualShot = visualStood = false;
            visualRun.Clear(); visualHeld.Clear(); visualLost.Clear();
            visualStanding.Clear(); visualUnshared.Clear();
        }

        // A shared picture's name without what changes from frame to frame: the frame number, and for a creature drawn
        // from a clip the "-body" before the number and what the creature is doing.
        static string VisualName(string sprite)
        {
            if (sprite.StartsWith(FxClip.Prefix, StringComparison.Ordinal))
            {
                int dash = sprite.LastIndexOf('-');
                return dash > FxClip.Prefix.Length ? sprite.Substring(0, dash) : sprite;
            }
            int cut = sprite.LastIndexOf('_');
            if (cut > 0 && cut < sprite.Length - 1 && sprite.Skip(cut + 1).All(char.IsDigit)) sprite = sprite.Substring(0, cut);
            if (sprite.EndsWith("-body", StringComparison.Ordinal)) sprite = sprite.Substring(0, sprite.Length - 5);
            if (sprite.StartsWith("summon-", StringComparison.Ordinal))
                foreach (string doing in VisualDoing)
                    if (sprite.EndsWith(doing, StringComparison.Ordinal)) return sprite.Substring(0, sprite.Length - doing.Length);
            return sprite;
        }

        // The shared pictures on this machine's screen in this frame, and for how long each has been there.
        readonly List<string> visualShades = new();
        void WatchVisuals()
        {
            float dt = Time.unscaledDeltaTime;
            if (Time.realtimeSinceStartup - visualAt > dt) visualStall = Mathf.Max(visualStall, dt);   // not the frame the step began in
            LanWorld.TestSharedSprites(visualShared);
            var circle = SpriteFactory.Get(SpriteFactory.Kind.Circle);
            visualNow.Clear();
            foreach (var (sr, name) in visualShared)
            {
                if (string.IsNullOrEmpty(name)) continue;
                // a name this machine could not find is drawn as the plain circle (LanVisual.Resolve)
                if (ordinal != 0 && sr.sprite == circle && name != circle.name) { visualLost.Add(VisualName(name)); continue; }
                string shader = sr.sharedMaterial ? sr.sharedMaterial.shader.name : null;
                visualNow.Add(VisualName(name) + (shader == "Scholay/SpriteFlash" ? " lit" : shader == "Scholay/SkillFxAdditive" ? " glow" : ""));
            }
            LanWorld.TestShades(visualShades);   // and the shadows under them, which every machine lays by itself
            foreach (string shadow in visualShades) visualNow.Add(VisualName(shadow));
            foreach (string thing in visualNow)
            {
                visualRun.TryGetValue(thing, out float run);
                visualRun[thing] = run += dt;
                if (!visualHeld.TryGetValue(thing, out float best) || run > best) visualHeld[thing] = run;
            }
            foreach (string thing in visualRun.Keys.ToArray())
                if (!visualNow.Contains(thing)) visualRun[thing] = 0f;
            if (ordinal == 0) NoteUnshared(dt);
            if (shots != null && !visualShot)
            {
                var (after, picture, ahead) = VisualShots[visualStep];
                var step = VisualSteps[visualStep];
                float t = Time.realtimeSinceStartup - visualAt;
                // the step is all but over here and its picture has not shown: what is on screen now
                bool last = ordinal == 0 ? t >= step.seconds - .1f : visualEndAt >= 0f;
                if (t >= after && (picture == null || last || visualNow.Any(name => name.StartsWith(picture, StringComparison.Ordinal))))
                {
                    visualShot = true;
                    SaveScreen($"step{visualStep + 1:00}-{step.act}-seat{ordinal}.png", VisualSpot(step.seat).x + ahead);
                }
            }
        }

        // On the host: every picture on screen that is neither shared nor an actor's (heroes and enemies travel as
        // actors and every machine draws them itself), and was not there when the step began. Guests draw some of
        // these themselves (LanWorld.ShowHit, the swing and seat frames); the rest they do not get.
        void NoteUnshared(float dt)
        {
            visualSharedNow.Clear();
            foreach (var (sr, _) in visualShared) visualSharedNow.Add(sr.GetInstanceID());
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (!LanWorld.Seen(sr)) continue;
                int id = sr.GetInstanceID();
                if (!visualStood) { visualStanding.Add(id); continue; }
                if (visualStanding.Contains(id) || visualSharedNow.Contains(id)) continue;
                if (sr.GetComponentInParent<LayeredCharacterView>() || sr.GetComponent<ContactShadow>() || sr.GetComponent<FloorShade>() || sr.GetComponentInParent<Silhouette>()) continue;
                // a shared picture that was ended in this frame: its marker is already off, and it is gone by the next
                // (a long frame made one look like half a second of a picture the guests do not get)
                if (sr.GetComponentInParent<LanVisual>(true) is { isActiveAndEnabled: false }) continue;
                var at = sr.transform;
                string where = at.parent ? (at.parent.parent ? at.parent.parent.name + "/" : "") + at.parent.name + "/" + at.name : at.name;
                string what = $"{VisualName(sr.sprite.name)} on {where}";
                visualUnshared.TryGetValue(what, out float shown);
                visualUnshared[what] = shown + dt;
            }
            visualStood = true;
        }

        static Vector2 RightBetween(float t, float from, float to) => t >= from && t < to ? Vector2.right : Vector2.zero;

        // The hero's own machine presses the keys, and measures how far from the host's position it draws its hero while
        // a direction is pressed (after the first moment of it, so the host has the key too).
        void DriveVisual(float now)
        {
            if (visualStep < 0 || VisualSteps[visualStep].seat != LanSession.LocalSeat) { LanWorld.TestInput(Vector2.zero); return; }
            float t = now - visualAt, dt = Time.unscaledDeltaTime;
            var move = Vector2.zero;
            bool fire = false, tap = false, press = false, held = false;
            switch (VisualSteps[visualStep].act)
            {
                case Act.Walk: move = RightBetween(t, .4f, 1.4f); break;
                case Act.Bow: fire = t >= .4f && t < 2f; move = RightBetween(t, .9f, 1.8f); break;
                // 神圣箭雨 casts for .85 s, then ten taps; she walks while shooting (主创 12-21)
                case Act.Rain:
                    if (visualTaps < 10 && t >= 1.1f + visualTaps * .35f) { tap = true; visualTaps++; }
                    move = RightBetween(t, 1.6f, 2.6f);
                    break;
                // 神剑御雷 casts for 1.8 s, then twelve taps; the twelfth calls the thunder
                case Act.Sword:
                    if (visualTaps < 12 && t >= 2.1f + visualTaps * .35f) { tap = true; visualTaps++; }
                    break;
                case Act.ElementGate:
                    if (visualTaps < 45 && t >= 1.8f + visualTaps * .26f) { tap = true; visualTaps++; }
                    break;
                case Act.Trigrams:
                    if (visualTaps < 12 && t >= 1.6f + visualTaps * .55f) { press = true; visualTaps++; }
                    break;
                case Act.Tracking:
                    if (visualTaps < 5 && t >= .9f + visualTaps * .35f) { tap = true; visualTaps++; }
                    break;
                case Act.Talisman: case Act.Brace:
                    if (t >= .4f) { press = visualFrame++ == 0; held = t < 1.9f; }
                    move = RightBetween(t, .9f, 1.7f);
                    break;
                case Act.Palm: move = RightBetween(t, .2f, 1.6f); break;
                case Act.Car: move = RightBetween(t, 1f, 2.4f); break;
            }
            LanWorld.TestInput(move, fire: fire, fireTap: tap, melee: press, meleeHeld: held);
            visualMoveFor = move != Vector2.zero ? visualMoveFor + dt : 0f;
            if (visualMoveFor < .15f || LanWorld.TestOwnLead() is not { } own) return;
            if (own.held) { visualHeldFor += dt; visualLedHeld = Mathf.Max(visualLedHeld, own.lead); }
            else visualLedFree = Mathf.Max(visualLedFree, own.lead);
        }

        // Everyone on their own spot facing right (热烈 throws her ball away from the enemy), and the enemy in front of
        // the hero whose turn it is: within the talisman's reach, else a few steps off.
        void PlaceVisualStep(int step, LevelDirector level)
        {
            var (act, _, seat, _, _) = VisualSteps[step];
            for (int s = 0; s < count; s++)
                LanWorld.ForSeat(s).Teleport(VisualSpot(s).x, VisualSpot(s).depth, s == seat && act == Act.Ball ? -1f : 1f);
            float x = VisualSpot(seat).x + (act is Act.Talisman or Act.Palm ? 1.2f : 4.5f), depth = VisualSpot(seat).depth;
            if (!visualDummy || !visualDummy.Alive) visualDummy = level.SpawnEnemy(x, depth, 900000);
            visualDummy.Teleport(x, depth);
        }

        // The pictures the step is about, by the beginning of their names.
        string[] VisualNeeds(Act act)
        {
            switch (act)
            {
                case Act.Bow: return new[] { "shape-FloorTarget" };
                case Act.Rain: return new[] { "shot-arrow" };
                case Act.Iai: case Act.Sword: case Act.Tracking: return new[] { "shot-arrow" };
                case Act.WoodHand: return new[] { "summon-yami-withered-hand" };
                case Act.Ball: return new[] { "shot-schoolbag-ball" };
                case Act.Caught: return new[] { "shieldmech-" };   // a caught enemy fights on in its own body
                case Act.Cats: return new[] { "summon-relie-lion" };
                case Act.Dogs: return new[] { "summon-relie-shepherd", "summon-relie-doberman", "summon-relie-retriever" };
                case Act.Gate: return new[] { "relie-recall-light-gate" };
                case Act.FireGate: return new[] { "relie-fire-light-gate", "relie-fire-light-gate-floor", "fxlib-ground-fire" };
                case Act.ElementGate: return new[] { "relie-element-light-gate", "relie-element-light-gate-floor" };
                case Act.Trigrams: return new[] { "relie-trigram-light-gate", "relie-trigram-light-gate-dark", "relie-trigram-light-gate-floor", "relie-trigram-sign" };
                case Act.Talisman: return new[] { "shape-Square" };
                case Act.Monkey: return new[] { "summon-buck-stripper-monkey", "fxlib-fx-muzzle" };   // the flash is a library clip (Fx.Spawn)
                default: return Array.Empty<string>();
            }
        }

        // The step's pictures that never showed on this machine, or null.
        string MissingVisual()
        {
            var missing = visualNeeds.Where(need => !visualHeld.Keys.Any(shown => shown.StartsWith(need, StringComparison.Ordinal))).ToArray();
            return missing.Length > 0 ? string.Join(", ", missing) : null;
        }

        static string CastVisual(PlayerController hero, string id) =>
            CastForm(hero, id) ? null : $"could not cast {id} for {hero.Def.id} (state {hero.State})";

        string FollowVisual(PlayerController hero) =>
            hero.AddFollower(visualDummy) ? null : $"could not give {hero.Def.id} a follower (it has {hero.Followers})";

        // What the host does for the step; null, or why it could not.
        string HostVisual(Act act)
        {
            PlayerController rhino = LanWorld.ForSeat(0), buck = LanWorld.ForSeat(1), yami = LanWorld.ForSeat(2), relie = LanWorld.ForSeat(3);
            switch (act)
            {
                case Act.Rain: return CastVisual(yami, RunSkillTuning.ArrowRain);
                case Act.Iai: return CastVisual(yami, RunSkillTuning.AncientIai);
                case Act.Sword: return CastVisual(yami, RunSkillTuning.SwordStorm);
                case Act.Tracking: return CastVisual(yami, RunSkillTuning.TrackingArrow);
                case Act.WoodHand: return FollowVisual(yami);
                case Act.Ball: return CastVisual(relie, RunSkillTuning.Capture);
                case Act.Caught:
                    string caught = FollowVisual(relie);
                    // it stands where the enemy stood: the enemy a few steps on, so its missiles have a way to fly
                    visualDummy.Teleport(visualDummy.X + 3f, visualDummy.Depth);
                    return caught;
                case Act.Cats: return CastVisual(relie, RunSkillTuning.Cats);
                case Act.Dogs: return CastVisual(relie, RunSkillTuning.Dogs);
                case Act.Gate: return CastVisual(relie, RunSkillTuning.Recall);
                case Act.FireGate: return CastVisual(relie, "zebra.ustadi.charge.ult");
                case Act.ElementGate: return CastVisual(relie, "zebra.ustadi.rapid.ult");
                case Act.Trigrams: return CastVisual(relie, "zebra.tajriba.combo.ult");
                case Act.Palm: return CastVisual(relie, WizardPractice.PalmsId);
                case Act.Monkey: return FollowVisual(buck);
                case Act.Car:
                    if (!RhinoMachines.Cast(rhino, "rhino.fumbo.ride.core")) return "could not bring out the 老爷车";
                    var at = rhino.GetComponent<RhinoMachines>().VehiclePosition;
                    buck.Teleport(at.x, at.y, 1f);
                    return RhinoMachines.TryInteract(buck) ? null : "could not put 巴克 in the 老爷车";
                default: return null;
            }
        }

        // The followers leave with their step, so the next one starts from the same field.
        void EndHostVisual(Act act)
        {
            switch (act)
            {
                case Act.Tracking: case Act.Rain: case Act.Sword:   // Ua's supplies (FireSupply)
                    if (LanWorld.ForSeat(2).TryGetComponent<FireSupply>(out var supply)) supply.End();
                    break;
                case Act.WoodHand: LanWorld.ForSeat(2).ClearFollowers(); break;
                case Act.Caught: LanWorld.ForSeat(3).ClearFollowers(); break;
                case Act.Monkey: LanWorld.ForSeat(1).ClearFollowers(); break;
            }
        }

        void NoteVisualStall(string step)
        {
            if (visualStall >= VisualStallNote)
                Debug.Log($"[LanTest] visuals: {step}: this machine stood still for {Seconds(visualStall)} s at one point");
        }

        void VisualFailed(string what)
        {
            visualFailures.Add(what);
            Debug.Log("[LanTest] visuals: NOT AS ON THE HOST: " + what);
        }

        void VisualsTick(float now)
        {
            if (!visualNamesChecked)
            {
                visualNamesChecked = true;
                if (PictureNamesBroken() is { } broken) VisualFailed("the host's name for a picture does not find it on this machine: " + broken);
            }
            if (ordinal == 0) { VisualsHost(now); return; }
            if (visualFailAt >= 0f)
            {   // the last answer is on its way to the host first
                LanWorld.TestInput(Vector2.zero);
                if (now >= visualFailAt) Fail($"{visualFailures.Count} differences from the host on this machine");
                return;
            }
            if (visualStep < 0 || visualCompared) { LanWorld.TestInput(Vector2.zero); return; }
            WatchVisuals();
            DriveVisual(now);
            // a little longer than the host: its last frames are still on the way
            if (visualEndAt < 0f || now - visualEndAt < .3f) return;
            visualCompared = true;
            var step = VisualSteps[visualStep];
            // every way the step differs, not only the first: a regression usually shows in more than one
            var reasons = new List<string>();
            if (visualLost.Count > 0) reasons.Add("drawn as a plain circle here: " + string.Join(", ", visualLost.OrderBy(name => name)));
            if (MissingVisual() is { } missing) reasons.Add($"never drawn here: {missing}");
            if (Differs("picture", visualHeld, visualHostHeld) is { } other) reasons.Add(other);
            string own = null;
            if (step.seat == LanSession.LocalSeat && step.held != 0f)
            {
                bool control = step.held < 0f;
                own = control ? $"walking freely, its own hero was drawn up to {Seconds(visualLedFree)} ahead of the host's position"
                    : $"its own hero was held for {Seconds(visualHeldFor)} s with a direction pressed, and drawn at most {Seconds(visualLedHeld)} from the host's position" +
                        (visualLedFree >= VisualDrift ? $" (up to {Seconds(visualLedFree)} ahead while the host had not said it was held)" : "");
                if (control ? visualLedFree < VisualDrift : visualHeldFor < step.held || visualLedHeld >= VisualDrift)
                    reasons.Add(control ? own + ": the measure sees no lead" : own + $": it should be held for {Seconds(step.held)} s or more and stay within {Seconds(VisualDrift)}");
            }
            string differs = reasons.Count > 0 ? string.Join("; ", reasons) : null;
            string here = Shown(visualHeld) + (own != null ? "; " + own : "");
            if (differs != null)
            {
                VisualFailed($"{step.name}: {differs} (here: {here})");
                LanSession.SendHost("qa/visual-differs", $"{visualStep}|{step.name}: {differs}");
            }
            else
            {
                Debug.Log($"[LanTest] visuals: {step.name} drawn here as on the host: {here}");
                LanSession.SendHost("qa/visual-same", visualStep.ToString());
            }
            NoteVisualStall(step.name);
            WriteShots();
            if (visualStep < VisualSteps.Length - 1) return;
            if (visualFailures.Count > 0) visualFailAt = now + 1f;
            else { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }

        void VisualsHost(float now)
        {
            var level = FindAnyObjectByType<LevelDirector>();
            if (!level) return;
            LanWorld.TestInput(Vector2.zero);
            if (stage == 0)
            {   // the room to themselves, with one enemy that stands still and does not fall
                if (now - roomAt < 1.5f) return;
                if (count != VisualHeroes.Length) { Fail($"visuals is for four players, not {count}"); return; }
                for (int seat = 0; seat < count; seat++)
                    if (LanWorld.ForSeat(seat) is not { IsAlive: true }) return;
                for (int seat = 0; seat < count; seat++)
                    if (LanWorld.ForSeat(seat).Def.id != VisualHeroes[seat])
                    { Fail($"seat {seat} plays {LanWorld.ForSeat(seat).Def.id}, not {VisualHeroes[seat]}"); return; }
                Enemy.AiPaused = true;
                level.ClearEnemies();
                nextAdvance = now + 1.2f;
                stage = 1;
            }
            else if (stage == 1)
            {
                if (now < nextAdvance) return;
                int next = visualStep + 1;
                PlaceVisualStep(next, level);
                visualAnswered.Clear();
                BeginVisualStep(next, now);
                visualNeeds = VisualNeeds(VisualSteps[next].act);
                LanSession.Broadcast("qa/visual-go", $"{next}|{string.Join(",", visualNeeds)}");
                stage = 2;
            }
            else if (stage == 2)
            {
                var step = VisualSteps[visualStep];
                WatchVisuals();
                float t = now - visualAt;
                if (t < VisualLead) return;
                if (!visualBegun)
                {
                    visualBegun = true;
                    if (HostVisual(step.act) is { } why) VisualFailed($"{step.name}: the host {why}");
                }
                if (t < step.seconds) return;
                EndHostVisual(step.act);
                if (MissingVisual() is { } missing) VisualFailed($"{step.name}: the host itself does not share {missing}");
                visualEndAt = now;
                Debug.Log($"[LanTest] visuals: {step.name}: the host drew {Shown(visualHeld)}");
                if (visualUnshared.Count > 0)
                    Debug.Log($"[LanTest] visuals: {step.name}: drawn on the host without a shared picture: " + string.Join(", ",
                        visualUnshared.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key} {Seconds(pair.Value)} s")));
                NoteVisualStall(step.name);
                LanSession.Broadcast("qa/visual-end", $"{visualStep}|{Told(visualHeld)}");
                stage = 3;
            }
            else if (stage == 3)
            {
                if (visualAnswered.Count < count - 1)
                {
                    if (now - visualEndAt > 8f) Fail($"only {visualAnswered.Count} of {count - 1} guests answered for {VisualSteps[visualStep].name}");
                    return;
                }
                WriteShots();
                nextAdvance = Time.realtimeSinceStartup + .8f;
                if (visualStep < VisualSteps.Length - 1) stage = 1;
                else if (visualFailures.Count > 0)
                    Fail($"{visualFailures.Count} differences in {VisualSteps.Length} steps: {string.Join("; ", visualFailures)}");
                else stage = 4;
            }
            else
            {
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
