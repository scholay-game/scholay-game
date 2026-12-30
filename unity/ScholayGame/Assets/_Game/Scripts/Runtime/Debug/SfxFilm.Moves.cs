#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Cue = ScholayGame.GameAudio.Cue;

namespace ScholayGame
{
    /// 新招声音录像 (do sfxmoves k=<dir>&v=<hero>, in the solo maze; 12-24): one hero goes through every move that has a sound of
    /// its own since 12-24 — 0 牛犀犀's summons, 1 巴克's troop and armours, 2 雅美's pets and cards, 3 热烈's pets, spirits and doors —
    /// all by the game's own code and the real keys. Each cue is logged with its frame ([SfxFilm] lines); at the end, those of the
    /// hero's list that were never heard.
    internal sealed class SfxMovesFilm : MonoBehaviour
    {
        static SfxMovesFilm running;
        const float Depth = 2.4f, Stand = 8f;
        static readonly Cue[][] Wanted = {
            new[] { Cue.CrabClaw, Cue.MashShot, Cue.MashSplat, Cue.FrogCharge, Cue.FrogLeap, Cue.FrogBurst, Cue.WoollyRam },
            new[] { Cue.ScrapGun, Cue.AmmoLoad, Cue.ApeDoor, Cue.StaffSweep, Cue.BaboonSwipe, Cue.ArmorOn, Cue.KnightSlash, Cue.KnightThrust, Cue.StaffThrust, Cue.RigPunch, Cue.RigShot },
            new[] { Cue.HandRise, Cue.HandGrip, Cue.EagleCall, Cue.EagleTalon, Cue.QuillVolley, Cue.HyenaCall, Cue.HyenaBite, Cue.GiraffeNeck, Cue.FishFloat, Cue.FishOut },
            new[] { Cue.EnemySwipe, Cue.LionCall, Cue.LionPaw, Cue.DogCall, Cue.DogBite, Cue.LightGateOpen, Cue.LightGateMelt, Cue.GolemRise, Cue.GolemPunch, Cue.GolemSmash, Cue.StoneThrow, Cue.StoneBreak,
                Cue.LavaRise, Cue.LavaPunch, Cue.LavaSmash, Cue.LavaSpit, Cue.LavaSplash, Cue.AnglerBite, Cue.WoodStomp, Cue.WoodStakes, Cue.VineLash, Cue.WoodRam } };
        readonly HashSet<Cue> heard = new();
        LevelDirector level;
        WindupFilm film;
        TestDevices devices;
        Enemy mark;
        float markX, music;
        bool castWas, godWas, pausedWas, ammoWas;
        PlayerController Hero => level.Player;

        internal static bool Start(LevelDirector level, string dir, int hero)
        {
            if (running || !level || !level.Player || level.Player.Gear == null || string.IsNullOrEmpty(dir) || hero < 0 || hero >= Wanted.Length) return false;
            running = new GameObject("moves sound film").AddComponent<SfxMovesFilm>();
            running.level = level;
            running.StartCoroutine(running.Run(dir, hero));
            return true;
        }

        void Say(string what) => Debug.Log($"[SfxFilm] {(film ? film.Frames : 0)} step {what}");
        void Heard(Cue cue, float volume) { heard.Add(cue); Debug.Log($"[SfxFilm] {(film ? film.Frames : 0)} {cue} {volume:0.00}"); }

        void LateUpdate()
        {
            if (mark) { mark.Body.x = markX; mark.Body.depth = Depth; }
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != Hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
            foreach (var npc in FindObjectsByType<NpcIdle>(FindObjectsSortMode.None)) npc.gameObject.SetActive(false);
            foreach (var lift in FindObjectsByType<SkyLift>(FindObjectsSortMode.None)) lift.gameObject.SetActive(false);
            if (level.GearFloor && level.GearFloor.gameObject.activeSelf) level.GearFloor.gameObject.SetActive(false);
        }

        IEnumerator Hold(float seconds, params Key[] keys)
        {
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
            float until = Time.time + seconds;
            do yield return null; while (Time.time < until);
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return null; yield return null;
        }
        static WaitForSeconds Wait(float seconds) => new(seconds);

        /// The hero `before` in front of a held enemy that cannot fall.
        IEnumerator Face(float before, bool fresh = true)
        {
            if (fresh)
            {
                foreach (var e in Enemy.All.ToArray()) if (e) e.gameObject.SetActive(false);
                markX = Stand + 3.6f;
                mark = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "shieldmech"), markX, Depth, moves: 1);
                mark.maxHp = mark.hp = 10000000;
            }
            Hero.Teleport(markX - before, Depth, 1f); level.SnapCamera();
            yield return Wait(.4f);
        }

        IEnumerator Cast(int route, int stage, float after)
        {
            string guide = PracticeSkillBook.GuideId(Hero.Def.id, route, stage);
            var skill = Hero.Kit is YamiKit yami ? yami.TestSkill(guide) : Hero.Kit.PracticeSkill(guide);
            for (float t = 0f; t < 5f && Hero.State != PlayerState.Free; t += Time.deltaTime) yield return null;
            skill?.Refund();
            Say(guide);
            if (skill == null || !Hero.UseSkillForTest(skill)) Debug.LogError("[SfxFilm] not cast: " + guide);
            yield return Wait(after);
        }

        IEnumerator Run(string dir, int hero)
        {
            castWas = DeveloperSkillAccess.DevCast; godWas = Dev.God; pausedWas = Enemy.AiPaused; ammoWas = Dev.InfiniteAmmo; music = GameAudio.MusicGain;
            Dev.SetGod(true); Enemy.AiPaused = true; DeveloperSkillAccess.DevCast = true; GameAudio.SetGain(true, 0f);
            devices = new TestDevices("moves sound film");
            for (float t = 0f; t < 5f && Hero.CharIndex != hero; t += .25f) { Hero.ApplyDeveloperCharacter(hero); yield return Wait(.25f); }
            if (Hero.RunGrowth is { levels: not null } growth)
                for (int route = 0; route < 6; route++) for (int stage = 0; stage < 4; stage++) growth.levels[RunSkillGrowth.Node(route, stage)] = 1;
            Hero.Gear.Clear(); Hero.TickGearNow(); Hero.ClearFollowers();
            yield return Face(3.6f);
            film = WindupFilm.Begin(dir);
            GameAudio.Played += Heard;
            yield return Wait(.6f);
            yield return hero switch { 0 => Rhino(), 1 => Buck(), 2 => Yami(), _ => Relie() };
            yield return Wait(1f);
            Say("end");
            film.End();
            var never = Wanted[hero].Where(c => !heard.Contains(c)).ToArray();
            Debug.Log($"[SfxFilm] done {Hero.Def.id}: {Wanted[hero].Length - never.Length} of {Wanted[hero].Length} heard{(never.Length > 0 ? ", never: " + string.Join(" ", never) : "")}");
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            GameAudio.Played -= Heard;
            devices?.Dispose();
            Dev.InfiniteAmmo = ammoWas; DeveloperSkillAccess.DevCast = castWas; Dev.SetGod(godWas); Enemy.AiPaused = pausedWas;
            GameAudio.SetGain(true, music);
        }

        const int Ride = PlayerController.RideSlot, Call = PlayerController.SummonSlot;

        IEnumerator Rhino()
        {
            Say("follower"); Hero.AddFollower(null); yield return Wait(5.4f);
            Hero.ClearFollowers();
            yield return Cast(Call, 2, 6.2f);
            yield return Cast(Call, 3, 8f);
            yield return Cast(Call, 1, 1f);
            for (float t = 0f; t < 16f && !heard.Contains(Cue.FrogBurst); t += Time.deltaTime) yield return null;
        }

        IEnumerator Buck()
        {
            Say("follower"); Hero.AddFollower(null); yield return Wait(3.4f);
            Hero.ClearFollowers();
            Dev.InfiniteAmmo = false;
            yield return Cast(Call, 1, 1.4f);
            for (float t = 0f; t < 14f && !heard.Contains(Cue.AmmoLoad); ) { float at = Time.time; yield return Hold(.05f, Key.J); yield return Hold(.12f); t += Time.time - at; }
            yield return Wait(1.2f);
            Dev.InfiniteAmmo = true;
            yield return Cast(Call, 2, 5f);
            yield return Cast(Call, 3, 6f);
            Hero.Kit.LeaveRoom();
            for (int stage = 1; stage <= 2; stage++)
            {
                yield return Face(1.8f, false);
                yield return Cast(Ride, stage, 1.8f);
                Say("K x4"); for (int i = 0; i < 4; i++) { yield return Hold(.05f, Key.K); yield return Wait(.2f); }
                yield return Wait(.9f); yield return Face(stage == 1 ? 1.8f : 3.4f, false);
                Say("J"); yield return Hold(.05f, Key.J); yield return Wait(1.1f);
                yield return Face(2f, false);
                Say("J+L"); yield return Hold(.06f, Key.J, Key.L); yield return Wait(1.5f);
                Wear(); yield return Wait(1.2f);
            }
            yield return Face(3.4f, false);
            yield return Cast(Ride, 3, 2.4f);
            Say("J"); for (int i = 0; i < 2; i++) { yield return Hold(.06f, Key.J); yield return Wait(.75f); }
            yield return Face(1.7f, false);
            Say("K x3"); for (int i = 0; i < 6; i++) { yield return Hold(.05f, Key.K); yield return Wait(.1f); }
            yield return Wait(.6f);
            Say("jump K"); yield return Hold(.06f, Key.Space); yield return Wait(.2f); yield return Hold(.06f, Key.K); yield return Wait(1.2f);
            Wear();
        }
        void Wear() { Dev.SetGod(false); Hero.ApplyDamage(100000, new HitInfo { tick = true }, null); Dev.SetGod(true); }

        IEnumerator Yami()
        {
            Say("follower"); Hero.AddFollower(null); yield return Wait(5.4f);
            Hero.ClearFollowers();
            yield return Cast(Call, 1, 1.4f);
            for (int i = 0; i < 3; i++) { yield return Hold(.05f, Key.J); yield return Wait(.9f); }
            yield return Wait(1.5f);
            yield return Cast(Call, 2, 4.5f);
            yield return Cast(Call, 3, 5f);
            Hero.Kit.LeaveRoom();
            yield return Face(3f, false);
            yield return Cast(Ride, 0, 2f);
            for (int stage = 1; stage <= 3; stage++)
            {
                yield return Face(stage == 2 ? 6f : 1.7f, false);
                yield return Cast(Ride, stage, 2f);
                if (stage == 2) { Say("run"); yield return Hold(1.3f, Key.D); yield return Wait(.8f); }
                else
                {   // its card may have carried her past the enemy
                    yield return Face(1.7f, false);
                    Say("K x2"); for (int i = 0; i < 2; i++) { yield return Hold(.05f, Key.K); yield return Wait(.95f); }
                }
                (Hero.Kit as YamiKit).Practice.ExpireForm(0f); yield return Wait(1.2f);
            }
        }

        IEnumerator Spirit(int stage)
        {
            yield return Face(1.7f, false);
            yield return Cast(Ride, stage, 1.6f);
            (Hero.Kit as WizardKit).Practice.ExpireForm(30f);
            if (stage != 3)
            {
                Say("K x3"); for (int i = 0; i < 3; i++) { yield return Hold(.05f, Key.K); yield return Wait(.3f); }
                yield return Wait(.6f); yield return Face(1.7f, false);
                Say("jump K"); yield return Hold(.06f, Key.Space); yield return Wait(.25f); yield return Hold(.05f, Key.K); yield return Wait(1.2f);
            }
            else
            {   // 木之灵 stamps and its stakes come up by themselves; J and K only at the gallop, held
                yield return Wait(1.6f);
                foreach (var key in new[] { Key.J, Key.K })
                {
                    yield return Face(12f, false);
                    Say($"{key} held at the gallop"); yield return Hold(.9f, Key.D); yield return Hold(.7f, Key.D, key); yield return Hold(.6f, Key.D); yield return Wait(1f);
                }
                (Hero.Kit as WizardKit).Practice.ExpireForm(); yield return Wait(.8f);
                yield break;
            }
            yield return Face(3.6f, false);
            Say("J x2"); for (int i = 0; i < 2; i++) { yield return Hold(.05f, Key.J); yield return Wait(.8f); }
            Say("J held"); yield return Hold(1.6f, Key.J); yield return Wait(1.2f);
            (Hero.Kit as WizardKit).Practice.ExpireForm(); yield return Wait(.8f);
        }

        IEnumerator Relie()
        {
            Say("follower"); Hero.AddFollower(null); yield return Wait(4.2f);
            Hero.ClearFollowers();
            yield return Cast(Call, 1, 4f);
            yield return Cast(Call, 2, 4f);
            yield return Cast(Call, 3, 6f);
            Hero.Kit.LeaveRoom();
            yield return Face(3f, false);
            yield return Cast(Ride, 0, 2.2f);
            for (int stage = 1; stage <= 3; stage++) yield return Spirit(stage);
            // her other doors: 符咒之门, 火焰之门, 元素之门, 八卦阵 (召唤之门 and 木之灵's stood above)
            foreach (int route in new[] { PlayerController.TechniqueSlot, PlayerController.ChargeSlot, PlayerController.RapidSlot, PlayerController.ComboSlot })
            {
                yield return Face(5f, false);
                yield return Cast(route, 3, 3f);
                (Hero.Kit as WizardKit).Practice.QaEndGates();
                yield return Wait(1.6f);
            }
        }
    }

    internal sealed partial class WizardPractice
    {
        /// Every door she has open goes now, the way it goes by itself.
        internal void QaEndGates() => gates.Clear();
    }
}
#endif
