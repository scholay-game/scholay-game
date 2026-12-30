#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 音效试听录像 (do sfxfilm k=<dir>, in chapter 3's maze): 漏水警报, 祝圣, the lamp knocked over, an air-drop crate, 纸王冠's chalk,
    /// three triggered shots, then the fishing acts, each by the game's own code. WindupFilm records the picture and the sound;
    /// every sound played is logged with its frame ([SfxFilm] lines). The music is off meanwhile.
    internal sealed class SfxFilm : MonoBehaviour
    {
        static SfxFilm running;
        WindupFilm film;
        float music = .55f;

        internal static bool Start(LevelDirector level, string dir, bool rest = false)
        {
            if (running || !level || !level.Player || level.Player.Gear == null || string.IsNullOrEmpty(dir)) return false;
            running = new GameObject("sound film").AddComponent<SfxFilm>();
            running.StartCoroutine(rest ? running.Rest(level, dir) : running.Run(level, dir));
            return true;
        }

        void Heard(GameAudio.Cue cue, float volume) => Debug.Log($"[SfxFilm] {(film ? film.Frames : 0)} {cue} {volume:0.00}");
        void Say(string what) => Debug.Log($"[SfxFilm] {film.Frames} step {what}");

        static void Hide(Enemy e)
        {
            foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
            if (e.Body.shadow) e.Body.shadow.GetComponent<Renderer>().forceRenderingOff = true;
        }

        IEnumerator Run(LevelDirector level, string dir)
        {
            Dev.SetGod(true);
            Enemy.AiPaused = true;
            music = GameAudio.MusicGain;
            GameAudio.SetGain(true, 0f);
            level.DevShowRoomArt("c3b");
            var hero = level.Player;
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
            foreach (var e in Enemy.All.ToArray()) if (e) Hide(e);   // the room's own stay out of the picture
            hero.Gear.Clear();
            hero.Teleport(12f, 2.4f, 1f);
            level.SnapCamera();
            yield return new WaitForSeconds(4f);
            film = WindupFilm.Begin(dir);
            GameAudio.Played += Heard;
            yield return new WaitForSeconds(.5f);

            Say("flood");   // first: the maze takes one decision at a time; the scope comes up while the party votes
            if (!MazeFlood.DevStart(level, 2f, out var why)) Debug.LogError("[SfxFilm] no flood: " + why);
            yield return new WaitForSeconds(2.5f);

            Say("crate");
            var field = GearField.Attach(level, level.transform);
            var piece = new GearOwned(DesignData.Current.gear.items.First(i => i.tier == "epic" && i.type != "affix" && GameSprites.Get(i.icon) && GearBag.Fits(i, hero.Def.id)), "录像");
            hero.Teleport(12f, 2.4f, 1f);
            field.DropCrate(2, new List<GearOwned> { piece }, 1, 0, 15.4f, 2.4f, hero.Def.id);
            yield return new WaitForSeconds(2f);
            hero.Teleport(14.6f, 2.4f, 1f);
            yield return null;
            field.OpenAt(hero);
            yield return new WaitForSeconds(2.2f);
            Destroy(field.gameObject);

            Say("holy");
            hero.Gear.Clear();
            hero.Gear.Add(DesignData.Current.gear.items.First(i => i.tier == "legend" && i.ascend != null && i.ascend.Contains("holy") && GearBag.Fits(i, hero.Def.id)), hero.Def.id, "录像");
            yield return new WaitForSeconds(.8f);
            GearHoly.After(hero.Gear, "trolley", "branch");
            GearBag.Version++;
            hero.TickGearNow();
            yield return new WaitForSeconds(3f);

            Say("chalk");
            hero.Gear.Clear();
            hero.Gear.Add(DesignData.Current.gear.items.First(i => i.name == "纸王冠"), hero.Def.id, "录像");
            hero.TickGearNow();
            var worn = (IEnumerable)typeof(PlayerController).GetField("gearFx", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(hero);
            var crown = worn.OfType<PaperCrownFx>().FirstOrDefault();
            if (crown != null)
            {
                GearChalk.Drop(hero, crown, hero.X + 1.8f, hero.Depth, 10f);
                yield return new WaitForSeconds(1f);
                hero.Teleport(hero.X + 1.6f, hero.Depth, 1f);
            }
            else Debug.LogError("[SfxFilm] no paper crown worn");
            yield return new WaitForSeconds(1.2f);

            Say("trigger");
            hero.Gear.Clear();
            hero.TickGearNow();
            hero.Teleport(12f, 2.4f, 1f);
            var mark = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "shieldmech"), 16f, 2.4f, moves: 1);
            mark.maxHp = mark.hp = 100000;
            yield return new WaitForSeconds(1f);
            using (var devices = new TestDevices("sound film"))
                for (int i = 0; i < 3; i++)
                {
                    var affix = new[] { AmmoAffix.Fire, AmmoAffix.Ice, AmmoAffix.Shock }[i];
                    hero.Rounds.Dev.Clear(); hero.Rounds.Dev[affix] = 4; hero.Rounds.Reset(); hero.Rounds.TriggerNow();
                    for (int k = 0; k < 4; k++) { InputSystem.QueueStateEvent(devices.kb, new KeyboardState(Key.J)); yield return null; }
                    for (int k = 0; k < 4; k++) { InputSystem.QueueStateEvent(devices.kb, new KeyboardState()); yield return null; }
                    yield return new WaitForSeconds(1.3f);
                }
            hero.Rounds.Dev.Clear(); hero.Rounds.Reset();
            Hide(mark);

            Say("fish");
            if (FishingRehearsal.Begin(hero, null, 2))
            {
                var show = FindFirstObjectByType<FishingRehearsal>();
                while (show && !show.Done) yield return null;
            }

            Say("end");
            film.End();
            Destroy(gameObject);
        }

        /// The last four borrowed sounds (12-20): the trolley, 火 + 冰, the pod's animal, the slider's piston (over the fishing pose:
        /// the slider itself comes with the fishing room). In chapter 6's maze, in the trolley room.
        IEnumerator Rest(LevelDirector level, string dir)
        {
            Dev.SetGod(true);
            Enemy.AiPaused = true;
            music = GameAudio.MusicGain;
            GameAudio.SetGain(true, 0f);
            var hero = level.Player;
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
            foreach (var e in Enemy.All.ToArray()) if (e) Hide(e);
            hero.Gear.Clear();
            var trolley = level.Fun as FunTrolley;
            if (!trolley) { Debug.LogError("[SfxFilm] not in the trolley room"); Destroy(gameObject); yield break; }
            hero.Teleport(trolley.LeverSpot.x, trolley.LeverSpot.y, 1f);
            level.SnapCamera();
            yield return new WaitForSeconds(1.5f);
            film = WindupFilm.Begin(dir);
            GameAudio.Played += Heard;
            yield return new WaitForSeconds(.5f);

            Say("trolley");
            trolley.Use(hero);
            while (trolley.Phase < FunTrolley.Done) yield return null;
            yield return new WaitForSeconds(1.5f);

            Say("mix");   // 混调: 火 + 冰
            hero.Gear.Clear();
            foreach (var it in DesignData.Current.gear.items.Where(i => i.type == "set" && i.chapter == 2).Take(3)) hero.Gear.Add(it, hero.Def.id, "录像");
            hero.TickGearNow();
            hero.Teleport(8f, 1.6f, 1f);
            var mark = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "shieldmech"), 12f, 1.6f, moves: 1);
            mark.maxHp = mark.hp = 100000;
            yield return new WaitForSeconds(1f);
            using (var devices = new TestDevices("sound film"))
                for (int i = 0; i < 3; i++)
                {
                    mark.Status.Apply(AmmoAffixes.StatusOf(AmmoAffix.Fire), 1, hero);
                    hero.Rounds.Dev.Clear(); hero.Rounds.Dev[AmmoAffix.Ice] = 4; hero.Rounds.Reset(); hero.Rounds.TriggerNow();
                    for (int k = 0; k < 4; k++) { InputSystem.QueueStateEvent(devices.kb, new KeyboardState(Key.J)); yield return null; }
                    for (int k = 0; k < 4; k++) { InputSystem.QueueStateEvent(devices.kb, new KeyboardState()); yield return null; }
                    yield return new WaitForSeconds(2f);
                }
            hero.Rounds.Dev.Clear(); hero.Rounds.Reset();
            if (mark) Hide(mark);
            hero.Gear.Clear();
            hero.TickGearNow();

            Say("slider");
            level.DevShowRoomArt("c3b");
            if (FishingRehearsal.Begin(hero, null, 1))
            {
                var show = FindFirstObjectByType<FishingRehearsal>();
                bool fight = false;
                GameAudio.Played += (cue, _) => fight |= cue == GameAudio.Cue.FishFight;
                while (show && !show.Done && !fight) yield return null;
                for (int i = 0; i < 5; i++) { GameAudio.At(GameAudio.Cue.SliderBump, hero.X); yield return new WaitForSeconds(.45f); }
                while (show && !show.Done) yield return null;
            }

            Say("end");
            film.End();
            Destroy(gameObject);
        }

        void OnDestroy()
        {   // stopped half way too
            GameAudio.Played -= Heard;
            GameAudio.SetGain(true, music);
        }
    }
}
#endif
