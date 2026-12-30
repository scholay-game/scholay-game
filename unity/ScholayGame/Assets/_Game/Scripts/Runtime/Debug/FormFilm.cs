#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 变身、载具和门的录像 (do formfilm k=<dir>&v=<part>, in the maze, one hero alone): 1 召唤之门 facing right, then left; 2 people crossing the doors of light; 3 木之灵's door, 4 火焰之门;
    /// 11 猿之重械 through everything it does, 12 its time running out while he walks;
    /// 13 猿骑重铠, 14 大圣重铠 through everything they do and running out twice, standing and walking;
    /// 16 down the ladder in each of the three; 20–22 热烈's spirits, 25 雅美's giraffe, 26 her archerfish, 27, 29 and 30 a friend riding her giraffe (巴克, 牛犀犀, 热烈), 31 her unicorn and the knight behind it, ridden too, 28 热烈's anglerfish; 39–45, FormFilm.Riding.cs; 80 and 81 牛犀犀's fists, FormFilm.Fists.cs; 46 and 47 雅美 on two legs, FormFilm.TwoLegged.cs (23 and 24 are not used any more). Keys are pressed on a pretend keyboard; WindupFilm records picture and sound.
    internal sealed partial class FormFilm : MonoBehaviour
    {
        static FormFilm running;
        const float Stand = 10f, Depth = 2.4f;
        LevelDirector level;
        WindupFilm film;
        TestDevices devices;
        Enemy mark;
        float markX, music;
        bool castWas, godWas, pausedWas, ammoWas;
        PlayerController Hero => level.Player;

        internal static bool Start(LevelDirector level, string dir, int part)
        {
            if (running || !level || !level.Player || level.Player.Gear == null || string.IsNullOrEmpty(dir)) return false;
            running = new GameObject("form film").AddComponent<FormFilm>();
            running.level = level;
            running.StartCoroutine(running.Run(dir, part));
            return true;
        }

        void Say(string what) => Debug.Log($"[FormFilm] {(film ? film.Frames : 0)} {what}");
        void LateUpdate() { if (mark) { mark.Body.x = markX; mark.Body.depth = Depth; } }

        void Learn(string guide, int to)
        {
            if (Hero.RunGrowth is { levels: not null } growth && PracticeSkillBook.TryFind(Hero.Def.id, guide, out int route, out int stage))
                growth.levels[RunSkillGrowth.Node(route, stage)] = to;
        }

        void Use(string guide)
        {
            Learn(guide, 1);
            var skill = Hero.Kit.PracticeSkill(guide);
            skill.ReadyAt = 0f;   // filmed twice in one go: no cooldown
            Hero.UseSkillForTest(skill);
            Say(guide);
        }

        IEnumerator Be(int hero)
        {
            for (float t = 0; t < 5f && Hero.CharIndex != hero; t += .25f)
            {
                Hero.ApplyDeveloperCharacter(hero);
                yield return new WaitForSeconds(.25f);
            }
            Hero.Gear.Clear(); Hero.TickGearNow(); Hero.ClearFollowers();
            At(Stand, 1f);
            yield return new WaitForSeconds(.6f);
        }

        void At(float x, float face) { Hero.Teleport(x, Depth, face); level.SnapCamera(); }

        IEnumerator Target(float x, string who = "shieldmech")
        {
            foreach (var e in Enemy.All.ToArray()) if (e) e.gameObject.SetActive(false);
            mark = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == who), x, Depth, moves: 1);
            mark.maxHp = mark.hp = 10000000;
            markX = x;
            yield return new WaitForSeconds(.6f);
        }

        /// Hold without letting go: the next one takes over from it.
        IEnumerator Keep(float seconds, params Key[] keys)
        {
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
            float until = Time.time + seconds;
            do yield return null; while (Time.time < until);
        }

        IEnumerator Hold(float seconds, params Key[] keys)
        {
            yield return Keep(seconds, keys);
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return null; yield return null;
        }

        IEnumerator Run(string dir, int part)
        {
            ammoWas = Dev.InfiniteAmmo; Dev.InfiniteAmmo = true; castWas = DeveloperSkillAccess.DevCast; godWas = Dev.God; pausedWas = Enemy.AiPaused; music = GameAudio.MusicGain;
            Dev.SetGod(true); Enemy.AiPaused = true; DeveloperSkillAccess.DevCast = true; GameAudio.SetGain(true, 0f);
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != Hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
            devices = new TestDevices("form film");
            yield return Be(part >= 220 ? part == 227 ? 1 : 3 : part >= 100 ? Casts[part - 100].hero : part >= 80 ? 0 : part >= 74 ? 1 : part >= 70 ? part - 70 : part >= 60 ? part - 60 : part is 32 or 34 ? 0 : part == 33 || part >= 50 ? 1 : part is < 10 or 20 or 21 or 22 or 28 or 31 ? 3 : part > 22 ? 2 : 1);
            film = WindupFilm.Begin(dir, steady: part is >= 100 and < 220);
            yield return part >= 220 ? Relie(part - 100) : part >= 100 ? Cast(part) : part >= 80 ? Fists(part) : part >= 70 ? Numbers(part) : part >= 60 ? Bodies(part - 60) : part >= 50 ? Rapid(part) : part == 48 ? Arrows() : part >= 46 ? TwoLegs(part - 45) : part >= 39 ? OnBack(part) : part >= 35 ? Moves(part) : part is 33 or 34 ? Passenger(part == 33) : part == 32 ? Cars() : part == 31 ? Unicorn() : part is 27 or 29 or 30 ? Ride(part == 27 ? 1 : part == 29 ? 0 : 3) : part is 26 or 28 ? Fish(part == 26 ? "giraffe" : "zebra") : part >= 20 ? Beast(part - 20) : part == 16 ? Ladders() : part == 1 ? Recall() : part == 2 ? Crossing() : part is 3 or 4 ? OneDoor(part == 3 ? "zebra.fumbo.transform.ult" : "zebra.ustadi.charge.ult") : part is 5 or 6 ? ElementDoor(part == 5) : part == 7 ? Trigrams() : part == 12 ? RigWalksOut() : part == 15 ? Gap() :
                part is 13 or 14 ? Armor(part == 13 ? "gorilla.fumbo.ride.a" : "gorilla.fumbo.ride.b") : Rig();
            Say("end");
            film.End();
            Debug.Log("[FormFilm] done");
            Destroy(gameObject);
        }

        /// 220–230 on the command line: 热烈's own motions 120–130 (227: 巴克's), 100 up because 100–199 are the other heroes' casts.
        IEnumerator Relie(int part) => part == 130 ? SurgeInAir() : part == 129 ? RelieRestBroken() : part == 128 ? RelieRest() : part == 127 ? BuckMotions() : part == 126 ? RelieBroken() : part == 125 ? RelieGestures() : RelieMove(part);

        void OnDestroy()
        {
            devices?.Dispose(); Dev.InfiniteAmmo = ammoWas;
            DeveloperSkillAccess.DevCast = castWas; Dev.SetGod(godWas); Enemy.AiPaused = pausedWas; GameAudio.SetGain(true, music);
        }

        IEnumerator Recall()
        {
            foreach (float face in new[] { 1f, -1f })
            {
                (Hero.Kit as WizardKit)?.Practice?.ResetPractice();   // the last gate's dogs away, or the move still counts as in use
                yield return new WaitForSeconds(.3f);
                At(face > 0f ? 7f : 13f, face);
                yield return Target(face > 0f ? 13.5f : 6.5f);
                Use(RunSkillTuning.Dogs);
                yield return new WaitForSeconds(1.8f);
                Use(RunSkillTuning.Recall);
                yield return new WaitForSeconds(5f);
                yield return new WaitForSeconds(.4f);
            }
        }

        /// One door from its rise to its last leaf or ash, facing right, then its rise to the left.
        IEnumerator OneDoor(string guide)
        {
            foreach (float face in new[] { 1f, -1f })
            {
                (Hero.Kit as WizardKit)?.Practice?.ResetPractice();
                yield return new WaitForSeconds(.3f);
                At(face > 0f ? 5.5f : 14.5f, face);
                yield return Target(face > 0f ? 16f : 4f);
                Use(guide);
                if (face < 0f) { yield return new WaitForSeconds(3f); continue; }
                yield return new WaitForSeconds(5.2f);
                yield return Hold(1.1f, Key.D);   // after it, so that its end is in the picture
                yield return new WaitForSeconds(4.5f);
            }
        }

        /// 元素之门: all thirty shots, so that it is torn apart; or five of them and then left alone until its time is up.
        IEnumerator ElementDoor(bool all)
        {
            (Hero.Kit as WizardKit)?.Practice?.ResetPractice();
            yield return new WaitForSeconds(.3f);
            At(5.5f, 1f);
            yield return Target(16f);
            Use("zebra.ustadi.rapid.ult");
            yield return new WaitForSeconds(2.2f);
            for (int i = 0; i < (all ? 30 : 5); i++)
            {
                yield return Hold(.05f, Key.J);
                yield return new WaitForSeconds(.17f);
                if (i % 10 == 4) yield return Hold(.5f, Key.D);   // keeps up with the door
            }
            Say("last shot");
            if (!all) { yield return new WaitForSeconds(5f); yield return Hold(.8f, Key.D); }
            yield return new WaitForSeconds(all ? 3f : 9f);
        }

        /// 八卦阵: its eight signs one by one, then the door's end in smoke.
        IEnumerator Trigrams()
        {
            (Hero.Kit as WizardKit)?.Practice?.ResetPractice();
            yield return new WaitForSeconds(.3f);
            At(5.5f, 1f);
            yield return Target(12f);
            Use("zebra.tajriba.combo.ult");
            yield return new WaitForSeconds(2.2f);
            for (int i = 0; i < 9; i++) { yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.45f); }
            Say("last sign");
            yield return new WaitForSeconds(3.5f);
        }

        /// An enemy standing inside each door of light and the hero walking through it: nobody may be cut in two.
        IEnumerator Crossing()
        {
            foreach (string guide in new[] { RunSkillTuning.Recall, "zebra.tajriba.technique.ult" })
            {
                (Hero.Kit as WizardKit)?.Practice?.ResetPractice();
                yield return new WaitForSeconds(.3f);
                At(7f, 1f);
                yield return Target(9.2f);
                if (guide == RunSkillTuning.Recall) { Use(RunSkillTuning.Dogs); yield return new WaitForSeconds(1.8f); }
                Use(guide);
                yield return new WaitForSeconds(.5f);
                yield return Hold(1.6f, Key.D);
                yield return new WaitForSeconds(1f);
            }
        }

        /// The rig is broken while he walks: its arms stay behind and sink.
        IEnumerator RigWalksOut()
        {
            yield return Target(Stand + 6f);
            Use("gorilla.fumbo.ride.ult");
            yield return new WaitForSeconds(1.5f);
            StartCoroutine(Later(1.2f, () => Wear(1000)));
            yield return Hold(2.8f, Key.A);
            yield return new WaitForSeconds(.4f);
        }

        /// 猿骑重铠 / 大圣重铠: everything he can do in it, by the real keys, one after another; the log says what each came to.
        IEnumerator Armor(string guide)
        {
            yield return Target(Stand + 3.4f);
            Use(guide);
            yield return new WaitForSeconds(1.5f);
            var fight = (Hero.Kit as BuckKit).Combat;
            Say("walk"); yield return Hold(.28f, Key.A); yield return new WaitForSeconds(.3f);
            Say("run"); yield return Hold(1.1f, Key.A); yield return new WaitForSeconds(.25f); yield return Hold(1.25f, Key.D);
            yield return Face(1.6f);
            Say("chain"); int swings = Hero.MeleeCount;
            for (int i = 0; i < 4; i++) { yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.2f); }
            yield return new WaitForSeconds(.6f); Say($"chain of {Hero.MeleeCount - swings}");
            yield return Face(3.4f);
            Say("J"); for (int i = 0; i < 2; i++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.9f); } Say($"thrusts {fight.Thrusts}");
            yield return Face(1.8f);
            Say("K K J"); yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.15f); yield return Hold(.05f, Key.K);
            yield return new WaitForSeconds(.2f); yield return Hold(.05f, Key.J); yield return new WaitForSeconds(1f); Say($"thrusts {fight.Thrusts}");
            yield return Face(2f);
            Say("J+L"); yield return Hold(.06f, Key.J, Key.L); yield return new WaitForSeconds(1.2f); Say($"draws {fight.Draws}");
            yield return Face(2f);
            Say("hold K"); int held = Hero.HoldCasts; yield return Hold(1f, Key.K); yield return new WaitForSeconds(1.2f); Say($"held casts {Hero.HoldCasts - held}");
            yield return Face(1.8f);
            Say("K+L"); int chords = Hero.ChordCasts; yield return Hold(.06f, Key.K, Key.L); yield return new WaitForSeconds(1.5f); Say($"chords {Hero.ChordCasts - chords}");
            yield return Face(1.6f);
            Say("jump"); yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(1.1f);
            Say("jump K"); swings = Hero.MeleeCount; yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.3f); yield return Hold(.06f, Key.K);
            yield return new WaitForSeconds(1f);
            Say("jump J"); yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.3f); yield return Hold(.06f, Key.J);
            yield return new WaitForSeconds(1f); Say($"air blows {Hero.MeleeCount - swings}");
            yield return Face(1.6f);
            Say("back-hop"); int hops = Hero.BackHops; yield return Hold(.06f, Key.L); yield return new WaitForSeconds(.9f);
            Say("K, back-hop out of it"); yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.16f); yield return Hold(.06f, Key.L);
            yield return new WaitForSeconds(.9f); Say($"hops {Hero.BackHops - hops}");
            yield return Face(2.4f);
            Say("J, jump out of it"); yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.1f); yield return Hold(.06f, Key.Space);
            Say($"in the air: {Hero.State}"); yield return new WaitForSeconds(1.1f);
            yield return Face(3.4f);
            Say("roll, K"); yield return Hold(.06f, Key.D, Key.L); yield return new WaitForSeconds(.22f); yield return Hold(.06f, Key.K); yield return new WaitForSeconds(1f);
            yield return Face(1.6f);
            Say("hit"); Blow(false); yield return new WaitForSeconds(1.3f);
            Say("down"); Blow(true); yield return new WaitForSeconds(2.2f);
            Say($"armour {fight.ArmorHp}/{fight.ArmorMax}, he {Hero.Hp}");
            Wear(fight.ArmorHp - 1); yield return new WaitForSeconds(1.6f);
            Say("the last blow"); Wear(30);
            Say($"broken {fight.ArmorsBroken}, armour {fight.FumboArmor}, he {Hero.Hp}"); yield return new WaitForSeconds(1.6f);
        }

        /// 热烈's spirits (0 earth, 1 fire, 2 wood) and 雅美's giraffe (5): changing, every key, falling, changing back.
        IEnumerator Beast(int which)
        {
            bool spirit = which < 3; string guide = PracticeSkillBook.GuideId(spirit ? "zebra" : "giraffe", 0, which % 3 + 1);
            yield return Target(Stand + 3.4f);
            Use(guide); yield return new WaitForSeconds(spirit ? 1.6f : 2f); Lasts(30f);   // longer than it lasts in play, to get through it all
            Say("walk"); At(Stand, 1f); yield return Hold(1.1f, Key.A); yield return new WaitForSeconds(.25f); yield return Hold(1.1f, Key.D);
            yield return Face(1.7f);
            Say("K"); for (int i = 0; i < 4; i++) { yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.24f); }
            yield return new WaitForSeconds(.6f);
            Say("jump"); yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(1.1f);
            Say("jump K"); yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.28f); yield return Hold(.06f, Key.K); yield return new WaitForSeconds(1f);
            yield return Face(3.4f);
            Say("J"); yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.7f); yield return Hold(1.1f, Key.J); yield return new WaitForSeconds(.6f);
            Say("L"); yield return Hold(.06f, Key.L); yield return new WaitForSeconds(.9f); yield return Hold(.06f, Key.D, Key.L); yield return new WaitForSeconds(.9f);
            if (which == 5 && Hero.Kit is YamiKit archer)
            {
                Say("kneel"); archer.Practice.ShowGiraffe(true); yield return new WaitForSeconds(1f);
                Say("rescue"); archer.Practice.ShowGiraffe(false); yield return new WaitForSeconds(1.1f);
            }
            Say("hit"); Blow(false); yield return new WaitForSeconds(1.2f);
            Say($"down, {Hero.State}"); Blow(true); yield return new WaitForSeconds(2.4f);
            Say($"up again: {Hero.State}, untouchable {Hero.Invulnerable}, still changed {Hero.Kit.Concealed}");
            Lasts(0f);
            Say("back"); yield return new WaitForSeconds(1.2f);
            Say($"changed {Hero.Kit.Concealed}");
        }

        /// 空格+L again without waiting for its cooldowns.
        void Ready() { Hero.ResetEvadeCooldown(); Hero.Kit.PracticeSkill(PracticeSkillBook.GuideId(Hero.Def.id, 0, 0)).ReadyAt = 0f; }

        /// 雅美's archerfish, 热烈's anglerfish: from the floor, from the top of a jump (Space, then L), and held under the floor and steered.
        IEnumerator Fish(string animal)
        {
            yield return Target(Stand + 3.3f);
            for (int i = 0; i < 2; i++) { At(Stand, 1f); Use(PracticeSkillBook.GuideId(animal, 0, 0)); yield return new WaitForSeconds(1.6f); }
            Say("jump, L"); At(Stand, 1f); yield return new WaitForSeconds(.4f); Ready();
            yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.22f); yield return Hold(.06f, Key.L); yield return new WaitForSeconds(1.6f);
            Say("jump, L held"); At(Stand - 2f, 1f); yield return new WaitForSeconds(.4f); Ready();
            yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.22f); yield return Hold(1f, Key.L, Key.D); yield return new WaitForSeconds(1.6f);
        }

        /// Somebody on the giraffe's back through all it does: they must stay on the saddle.
        IEnumerator Ride(int who)
        {
            yield return Target(Stand + 3.4f);
            var friend = level.AddSoloCompanion(who);
            if (!friend) { Say("nobody to ride"); yield break; }
            yield return new WaitForSeconds(.5f);
            Use(PracticeSkillBook.GuideId("giraffe", 0, 3)); yield return new WaitForSeconds(2f); Lasts(30f); At(Stand, 1f);
            friend.Teleport(Stand - 1f, Depth, 1f); yield return null;
            Say($"on: {YamiPracticeCombat.TryRide(Hero)}, seat {friend.Body.seatLift:0.00}"); yield return new WaitForSeconds(1.2f);
            Say("walk"); yield return Hold(1.1f, Key.A); yield return new WaitForSeconds(.25f); yield return Hold(1.1f, Key.D);
            while (Hero.X < markX - 1.7f) yield return Hold(.05f, Key.D);   // on its feet, not moved there: the rider must keep to the saddle
            Say("K"); for (int i = 0; i < 4; i++) { yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.24f); }
            yield return new WaitForSeconds(.6f);
            Say("jump"); yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(1.1f);
            Say("hit"); Blow(false); yield return new WaitForSeconds(1.2f);
            Say("rescue"); ((YamiKit)Hero.Kit).Practice.ShowGiraffe(false); yield return new WaitForSeconds(1.1f);
            Say($"off: {YamiPracticeCombat.TryRide(Hero)}, seat {friend.Body.seatLift:0.00}"); yield return new WaitForSeconds(1.2f);
        }

        /// The keys of somebody on a friend's back (主创 12-24): walking, K and L do nothing, J shoots, a jump leaps off into a move of their own.
        /// On the companion's white giraffe, or its 木之灵.
        IEnumerator Passenger(bool giraffe)
        {
            yield return Target(Stand + 4f);
            var friend = level.AddSoloCompanion(giraffe ? 2 : 3);
            yield return new WaitForSeconds(.5f);
            for (int go = 0; go < 2; go++)
            {
                friend.Teleport(Stand, Depth, 1f); At(Stand - .8f, 1f);
                if (go == 0)
                {
                    string id = PracticeSkillBook.GuideId(giraffe ? "giraffe" : "zebra", 0, 3);
                    if (!giraffe && PracticeSkillBook.TryFind("zebra", id, out int route, out int stage))
                    {   // a companion 热烈 casts only what the run has learned
                        var growth = CampaignState.Current.GrowthFor("zebra"); growth.levels[RunSkillGrowth.Node(route, stage)] = 1; friend.BindRunSkills(growth);
                    }
                    var skill = friend.Kit is YamiKit yami ? yami.TestSkill(id) : friend.Kit.PracticeSkill(id); skill.ReadyAt = 0f;
                    Say($"form: {friend.UseSkillForTest(skill)}"); yield return new WaitForSeconds(3.4f);
                    if (friend.Kit is WizardKit wood) wood.Practice.ExpireForm(40f); else ((YamiKit)friend.Kit).Practice.ExpireForm(40f);
                }
                Hero.SetFormHealth(Hero.maxHp / 5); int hurt = Hero.Hp;
                bool on = false;
                for (float t = 0f; t < 8f && !on; t += .25f)   // 木之灵 takes nobody before its door is gone
                {
                    At(friend.X - .5f, 1f); yield return null;
                    if (!(on = giraffe ? YamiPracticeCombat.TryRide(Hero) : WizardPractice.TryRide(Hero))) yield return new WaitForSeconds(.25f);
                }
                Say($"on: {on}");
                Say($"{(Hero.Hp - hurt == (giraffe && go == 0 ? Hero.maxHp / 4 : 0) ? "PASS" : "FAIL")} healed {Hero.Hp - hurt} getting on, time {go + 1}"); yield return new WaitForSeconds(.9f);
                bool On() => Hero.OnSaddle && Hero.Body.seatLift > .5f;
                if (go == 0)
                {
                    Say("A, K, L, K+L"); yield return Hold(.4f, Key.A); yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.3f);
                    yield return Hold(.05f, Key.L); yield return new WaitForSeconds(.3f); yield return Hold(.05f, Key.K, Key.L); yield return new WaitForSeconds(.3f);
                    Say($"{(On() && Hero.State == PlayerState.Free && Hero.CastingSkill == null ? "PASS" : "FAIL")} still sitting, {Hero.State}");
                    Say("J"); for (int i = 0; i < 2; i++) { yield return Hold(.05f, Key.J); yield return new WaitForSeconds(.5f); }
                    Say($"{(On() ? "PASS" : "FAIL")} still sitting after J");
                }
                float from = Hero.Body.seatLift, x = Hero.X, top = 0f;
                yield return Hold(.05f, Key.Space);
                Say($"{(!Hero.OnSaddle && Hero.State == PlayerState.Air && Hero.Body.seatLift == 0f ? "PASS" : "FAIL")} leapt off, {Hero.State}, sat {from:0.00}, height {Hero.Body.height:0.00}");
                if (go == 1) { yield return new WaitForSeconds(.12f); yield return Hold(.05f, Key.K); }
                for (float t = 0f; t < 2f && Hero.State == PlayerState.Air; t += Time.deltaTime) { top = Mathf.Max(top, Hero.Body.height); yield return null; }
                Say($"{(Hero.State != PlayerState.Air && Hero.Body.height <= 0f ? "PASS" : "FAIL")} down, highest {top:0.00}, {Hero.X - x:0.00} along"); yield return new WaitForSeconds(1f);
            }
        }

        /// 巴克 in 牛犀犀's 老爷车, then up on the 公交车's deck.
        IEnumerator Cars()
        {
            var friend = level.AddSoloCompanion(1);
            foreach (string id in new[] { "rhino.fumbo.ride.core", "rhino.fumbo.ride.ult" })
            {
                At(Stand, 1f);
                Say($"{id}: {RhinoMachines.Cast(Hero, id)}"); yield return new WaitForSeconds(3f);
                var car = Hero.GetComponent<RhinoMachines>();
                friend.Teleport(car.BoardingPosition.x, car.BoardingPosition.y, 1f); yield return null;
                Say($"on: {RhinoMachines.TryInteract(friend)}"); yield return new WaitForSeconds(.8f);
                Say($"seat {friend.Body.seatLift:0.00}"); yield return new WaitForSeconds(3f);
                Say($"seat {friend.Body.seatLift:0.00}"); RhinoMachines.LeaveSeat(friend); yield return new WaitForSeconds(.5f);
            }
        }

        /// 木之灵: out of its door, at a trot, J and K standing (nothing), let go too soon, the lance and the blade let out at the gallop through
        /// three enemies, the same to the left, then the lance and the blade with a friend on its back, loose vines.
        IEnumerator Unicorn()
        {
            yield return Target(Stand + 13f);
            foreach (float x in new[] { 14.4f, 16f }) { var more = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "shieldmech"), Stand + x, Depth, moves: 1); more.maxHp = more.hp = 10000000; }
            mark = null; At(Stand - 6f, 1f);
            Use(PracticeSkillBook.GuideId("zebra", 0, 3)); yield return new WaitForSeconds(1.8f); Lasts(90f);
            yield return new WaitForSeconds(1f);   // its door is gone by now
            Say("trot"); yield return Hold(.25f, Key.D); yield return new WaitForSeconds(.4f);
            Say("standing: J, K"); yield return Hold(.8f, Key.J); yield return Hold(.8f, Key.K); yield return new WaitForSeconds(.3f);
            At(Stand - 14f, 1f); yield return new WaitForSeconds(.4f);
            Say("let go too soon"); yield return Keep(1f, Key.D); yield return Keep(.25f, Key.D, Key.J); yield return Hold(.4f, Key.D); yield return new WaitForSeconds(.6f);
            yield return Moves(1f);
            At(Stand + 26f, -1f); yield return new WaitForSeconds(.4f);
            Say("to the left"); yield return Go(Key.A, Key.J);
            var friend = level.AddSoloCompanion(1);
            yield return new WaitForSeconds(.5f); At(Stand - 10f, 1f);
            friend.Teleport(Stand - 11f, Depth, 1f); yield return null;
            Say($"on: {WizardPractice.TryRide(Hero)}, seat {friend.Body.seatLift:0.00}"); yield return new WaitForSeconds(1.2f);
            yield return Moves(1f);
            Say($"jump, seat {friend.Body.seatLift:0.00}"); yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(1.1f);
            Lasts(0f); Say("scatter"); yield return new WaitForSeconds(1.6f);
        }

        IEnumerator Moves(float face)
        {
            foreach (var key in new[] { Key.J, Key.K })
            {
                At(Stand - (key == Key.J ? 10f : 6f), face); yield return new WaitForSeconds(.4f);
                yield return Go(Key.D, key);
            }
        }

        /// Off from standing, the move held once it gallops, let go when it is full, and on.
        IEnumerator Go(Key way, Key move)
        {
            float x = Hero.X; int[] hp = Enemy.AttackTargets.Select(e => e.hp).ToArray();
            Say($"{move}"); yield return Keep(.95f, way); yield return Keep(.75f, way, move); yield return Hold(1.1f, way); yield return new WaitForSeconds(.7f);
            Say($"{move}: ran {Hero.X - x:0.0}, lost {string.Join(" ", Enemy.AttackTargets.Select((e, i) => i < hp.Length ? hp[i] - e.hp : 0))}");
        }

        /// 巴克 comes down the ladder into a room in each armour.
        IEnumerator Ladders()
        {
            yield return Target(Stand + 6f);
            foreach (string guide in new[] { "gorilla.fumbo.ride.a", "gorilla.fumbo.ride.b", "gorilla.fumbo.ride.ult" })
            {
                At(Stand, 1f); Use(guide); yield return new WaitForSeconds(1.6f);
                SkyLift.Ladder(Hero.transform.parent, new[] { Hero });
                yield return new WaitForSeconds(.2f); while (SkyLift.Holding(Hero)) yield return null;
                yield return new WaitForSeconds(1f);
                Say($"{guide}: down in {((BuckKit)Hero.Kit).Combat.FumboArmor}"); Wear(100000); yield return new WaitForSeconds(1.4f);
            }
        }

        void Lasts(float seconds)
        {
            if (Hero.Kit is WizardKit wizard) wizard.Practice.ExpireForm(seconds); else if (Hero.Kit is YamiKit yami) yami.Practice.ExpireForm(seconds);
        }

        /// Stand him this far before the enemy again.
        IEnumerator Face(float before) { At(markX - before, 1f); yield return new WaitForSeconds(.35f); }

        IEnumerator Later(float seconds, System.Action act) { yield return new WaitForSeconds(seconds); act(); }

        /// All three armours broken one after another by blows of 25, then the gap: nothing left to put on, his own health goes.
        IEnumerator Gap()
        {
            yield return Target(Stand + 5f);
            var kit = (BuckKit)Hero.Kit;
            foreach (string guide in new[] { "gorilla.fumbo.ride.a", "gorilla.fumbo.ride.b", "gorilla.fumbo.ride.ult" })
            {
                Use(guide); for (float t = 0f; t < 5f && kit.Combat.FumboArmor == null; t += Time.deltaTime) yield return null;
                yield return new WaitForSeconds(1.2f);
                for (int i = 0; i < 12 && kit.Combat.FumboArmor != null; i++)
                {
                    Say($"{kit.Combat.FumboArmor} {kit.Combat.ArmorHp}/{kit.Combat.ArmorMax}, he {Hero.Hp}");
                    Wear(25); yield return new WaitForSeconds(.7f);
                }
                Say($"{guide} broken, he {Hero.Hp}, cooldown {kit.PracticeSkill(guide).CooldownLeft:0.0}"); yield return new WaitForSeconds(1f);
            }
            foreach (string guide in new[] { "gorilla.fumbo.ride.a", "gorilla.fumbo.ride.b", "gorilla.fumbo.ride.ult" })
                Say($"{guide} again: {Hero.UseSkillForTest(kit.PracticeSkill(guide))}, on {kit.Combat.FumboArmor ?? "nothing"}");
            Wear(25); Say($"the gap: he {Hero.Hp}"); yield return new WaitForSeconds(.8f);
        }

        /// A blow of exactly this much on the armour he has on.
        void Wear(int damage)
        {
            Dev.SetGod(false);
            Hero.ApplyDamage(damage, new HitInfo { tick = true }, null);
            Dev.SetGod(true);
        }

        void Blow(bool down)
        {
            Dev.SetGod(false);
            Hero.TakeHit(1, Hero.X + Hero.Facing, down);
            Dev.SetGod(true);
        }

        IEnumerator Rig()
        {
            yield return Target(Stand + 3.4f);
            Use("gorilla.fumbo.ride.ult");
            yield return new WaitForSeconds(2.4f);
            Say("walk"); yield return Hold(1.5f, Key.A); yield return Hold(1.5f, Key.D);
            Say("fire"); for (int i = 0; i < 2; i++) { yield return Hold(.06f, Key.J); yield return new WaitForSeconds(.7f); }
            Say("walk and fire"); yield return Hold(1.4f, Key.A, Key.J);
            yield return new WaitForSeconds(.3f);
            Say("punches"); yield return Hold(.8f, Key.D);
            for (int i = 0; i < 6; i++) { yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.10f); }
            yield return new WaitForSeconds(.5f);
            Say("jump"); yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(1.2f);
            Say("dive"); yield return Hold(.06f, Key.Space); yield return new WaitForSeconds(.2f); yield return Hold(.06f, Key.K);
            yield return new WaitForSeconds(.9f);
            Say("hit");
            for (int i = 0; i < 2; i++)
            {   // two blows from the front: he does not stagger, the rig shakes
                Dev.SetGod(false);
                Hero.TakeHit(1, Hero.X + Hero.Facing, false);
                Dev.SetGod(true);
                yield return new WaitForSeconds(.8f);
            }
            Say("off"); Wear(1000);
            yield return new WaitForSeconds(1.3f);
        }
    }
}
#endif
