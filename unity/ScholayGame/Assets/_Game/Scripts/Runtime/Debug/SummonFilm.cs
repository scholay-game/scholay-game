#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 随从录像 (do summonfilm k=<dir>&v=<hero, + 10 to the left>, in the solo maze): the summon core's follower comes out of a kill, stands by its
    /// hero, walks after them, meets an enemy held in place and goes when its time is up; then three of them on one enemy
    /// (热烈: her three dogs).
    /// v + 100 / 200 / 300: the summon route's middle A, middle B or ultimate instead: cast with nothing to fight, a walk, three enemies
    /// (one a little away), and once more straight at them.
    /// v = 501 巴克 and 装弹手 changing guns, 601 装弹手's feet, 901 the change of guns where the hero stands now (a door, a small room).
    /// v = 700 + hero (+ 10 to the left) + 1000 x stage: how that summon goes after its hero: a run of 5 s, back, a walk, three enemies. feet.csv.
    /// WindupFilm records the picture and the sound; the steps are logged with their frame ([SummonFilm] lines).
    [DefaultExecutionOrder(9000)]   // it writes down what is drawn, so after whatever draws
    internal sealed class SummonFilm : MonoBehaviour
    {
        static SummonFilm running;
        const float Depth = 2.4f;
        WindupFilm film;
        LevelDirector level;
        string directory;
        Enemy mark;
        float markX, music, side = 1f;   // side: which way the film goes
        float Stand => side > 0f ? 7f : LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX - 7f;
        bool castWas, pausedWas, armed;
        PlayerController Hero => level.Player;

        internal static bool Start(LevelDirector level, string dir, int hero)
        {
            if (running || !level || !level.Player || level.Player.Gear == null || string.IsNullOrEmpty(dir)) return false;
            running = new GameObject("summon film").AddComponent<SummonFilm>();
            running.level = level;
            running.side = hero % 100 >= 10 ? -1f : 1f;
            running.after = hero % 1000 / 100 == 7 ? hero / 1000 : -1;
            running.here = hero / 100 == 9;
            running.guns = hero / 100 is 5 or 6 or 9;
            running.feet = hero / 100 == 6;
            running.directory = dir;
            running.StartCoroutine(running.Run(dir, hero % 10, running.guns ? 1 : running.after >= 0 ? 7 : hero / 100));
            return true;
        }

        void Say(string what) => Debug.Log($"[SummonFilm] {(film ? film.Frames : 0)} step {what}");

        void LateUpdate()
        {
            Track();
            if (mark) { mark.Body.x = markX; mark.Body.depth = Depth; }
            // the companions come down the ladder after the room is won, and the crate with them: neither belongs in this film
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != Hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
            foreach (var npc in FindObjectsByType<NpcIdle>(FindObjectsSortMode.None)) npc.gameObject.SetActive(false);
            foreach (var lift in FindObjectsByType<SkyLift>(FindObjectsSortMode.None)) lift.gameObject.SetActive(false);
            if (level.GearFloor && level.GearFloor.gameObject.activeSelf) level.GearFloor.gameObject.SetActive(false);
        }

        void Clear() { foreach (var e in Enemy.All.ToArray()) if (e) e.gameObject.SetActive(false); mark = null; }

        Enemy Put(float x)
        {
            Clear();
            mark = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "shieldmech"), x, Depth, moves: 1);
            mark.maxHp = mark.hp = 10000000;
            markX = x;
            return mark;
        }

        static IEnumerator Hold(TestDevices devices, float seconds, params Key[] keys)
        {
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
            float until = Time.time + seconds;
            do yield return null; while (Time.time < until);
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return null; yield return null;
        }

        IEnumerator Be(int hero)
        {
            for (float t = 0; t < 5f && Hero.CharIndex != hero; t += .25f)
            {
                Hero.ApplyDeveloperCharacter(hero);
                yield return new WaitForSeconds(.25f);
            }
            string core = PracticeSkillBook.GuideId(Hero.Def.id, PlayerController.SummonSlot, 0);
            if (Hero.RunGrowth is { levels: not null } growth && PracticeSkillBook.TryFind(Hero.Def.id, core, out int route, out _))
                for (int stage = 0; stage < 4; stage++) growth.levels[RunSkillGrowth.Node(route, stage)] = 1;   // the kits' Knows() reads these
            Hero.Gear.Clear(); Hero.TickGearNow(); Hero.ClearFollowers();
            if (here) yield break;
            Hero.Teleport(Stand, Depth, side);
            level.SnapCamera();
        }

        /// The enemy of the film and two more held beside it.
        void PutThree(float x)
        {
            Put(x);
            for (int i = 0; i < 2; i++)
            {
                var more = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "shieldmech"), x + (i == 0 ? 1.2f : 3f) * side, Depth + (i == 0 ? -.5f : .3f), moves: 1);
                more.maxHp = more.hp = 10000000;
            }
        }

        IEnumerator Cast(int stage)
        {
            string id = PracticeSkillBook.GuideId(Hero.Def.id, PlayerController.SummonSlot, stage);
            var skill = Hero.Kit is YamiKit yami ? yami.TestSkill(id) : Hero.Kit.PracticeSkill(id);
            for (float t = 0f; t < 30f && (skill.WaitingForEnd || Hero.State != PlayerState.Free); t += Time.deltaTime) yield return null;
            skill.ReadyAt = 0f;
            if (!Hero.UseSkillForTest(skill)) Debug.LogError("[SummonFilm] not cast: " + id);
            for (float t = 0f; t < 3f && !skill.WaitingForEnd; t += Time.deltaTime) yield return null;
            Say("out");
            casting = skill;
        }
        Skill casting;

        /// 巴克 and 装弹手 changing guns (v = 501, + 10 to the left): standing, walking, in a jump and under the wings.
        bool guns, here;
        IEnumerator Guns(TestDevices devices)
        {
            var combat = Hero.GetComponent<BuckSkillCombat>();
            IEnumerator Ready()
            {
                for (float t = 0f; t < 5f && !(combat.RelayReady && Hero.State == PlayerState.Free && Hero.Ammo == Hero.Def.ammo); t += Time.deltaTime) yield return null;
                yield return new WaitForSeconds(.7f);
            }
            IEnumerator Empty(params Key[] with)
            {
                int swaps = combat.RelaySwaps;
                for (float t = 0f; t < 3f && combat.RelaySwaps == swaps;)
                {
                    float at = Time.time;
                    yield return Hold(devices, .04f, with.Append(Key.J).ToArray());
                    yield return Hold(devices, .04f, with);
                    t += Time.time - at;
                }
                Say("handed " + combat.RelaySwaps + ", thrown " + combat.GunsThrown);
            }
            var on = side > 0f ? Key.D : Key.A;
            var back = side > 0f ? Key.A : Key.D;
            phase = "guns";
            yield return Ready();
            for (int i = 0; i < 2; i++) { Say("standing"); yield return Empty(); yield return Ready(); }
            Say("walking");
            yield return Hold(devices, 1.1f, back);
            yield return Hold(devices, .1f, on);
            yield return Ready();
            for (int i = 0; i < 2; i++) { yield return Hold(devices, .2f, on); yield return Empty(on); yield return Hold(devices, .3f, on); yield return Ready(); }
            yield return Empty(on);
            yield return Hold(devices, .3f, on);
            yield return Ready();
            for (int i = 0; i < 2; i++)
            {
                Say("jump");
                yield return Hold(devices, .1f, Key.Space);
                yield return new WaitForSeconds(.08f);
                yield return Empty();
                yield return Hold(devices, .05f, Key.J);
                yield return Ready();
            }
            Say("wings");
            combat.Cast(1, "mech-wings");
            for (float t = 0f; t < 2f && !combat.WingsHolding; t += Time.deltaTime) yield return null;
            yield return Empty();
            yield return Hold(devices, .05f, Key.J);
            yield return Ready();
            yield return new WaitForSeconds(1f);
            phase = null;
            System.IO.File.WriteAllLines(System.IO.Path.Combine(directory, "feet.csv"), rows);
        }

        /// 装弹手's feet (v = 601): 巴克 fires on the walk, runs, and turns to and fro, 5 s of each. feet.csv beside the pictures has where
        /// he stood and which picture he was in, frame by frame, for measuring what the planted foot does on the floor.
        bool feet;
        string phase;
        readonly System.Collections.Generic.List<string> rows = new();
        Transform loader;

        void Track()
        {
            if (after >= 0 && phase != null)
            {
                foreach (var pet in FindObjectsByType<BuckFumboCompanion>(FindObjectsSortMode.None)) Foot(pet);
                foreach (var pet in FindObjectsByType<SummonSprite>(FindObjectsSortMode.None)) Foot(pet);
            }
            if (!guns || phase == null) return;
            if (!loader) loader = FindObjectsByType<BuckFumboCompanion>(FindObjectsSortMode.None).FirstOrDefault(c => c.Instrument == "recorder")?.transform;
            if (!loader || !loader.TryGetComponent<SpriteRenderer>(out var sr) || !sr.sprite) return;
            rows.Add(System.FormattableString.Invariant($"{phase},{Time.time:0.0000},{loader.position.x:0.0000},{loader.position.y:0.0000},{loader.localScale.x:0.0000},{(sr.flipX ? -1 : 1)},{sr.sprite.name},{Hero.X:0.0000},{Hero.Facing:0},{(Hero.View.clip ? Hero.View.clip.id : "-")},{Hero.View.frame},{Hero.Ammo}"));
        }

        /// One line a frame for every summon on its feet: the same columns, and last whose line it is.
        void Foot(Component pet)
        {
            if (pet.TryGetComponent<SpriteRenderer>(out var sr) && sr.sprite && sr.enabled)
                rows.Add(System.FormattableString.Invariant($"{phase},{Time.time:0.0000},{pet.transform.position.x:0.0000},{pet.transform.position.y:0.0000},{Mathf.Abs(pet.transform.lossyScale.x):0.0000},{(sr.flipX ? -1 : 1)},{sr.sprite.name},{Hero.X:0.0000},{Hero.Facing:0},{(film ? film.Frames : 0)},{Camera.main.transform.position.x:0.0000},{Camera.main.orthographicSize:0.0000},{pet.GetInstanceID()}"));
        }

        int after = -1;   // the stage of the summon route whose legs are filmed; -1: another film
        IEnumerator After(TestDevices devices)
        {
            void Press(params Key[] keys) => InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
            int sync = QualitySettings.vSyncCount, rate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;   // as it is played
            Clear();
            Hero.Teleport(side > 0f ? LevelDirector.PlayerMinX + 3f : LevelDirector.PlayerMaxX - 3f, Depth, side);
            level.SnapCamera();
            var on = side > 0f ? Key.D : Key.A;
            var back = side > 0f ? Key.A : Key.D;
            if (after == 0) Hero.AddFollower(null); else yield return Cast(after);
            yield return new WaitForSeconds(after == 0 ? .9f : 1.8f);   // 拆件猴 lives 6 s
            Say("running"); phase = "run";
            Press(on); yield return new WaitForSeconds(5f);
            Press(); yield return new WaitForSeconds(.8f);
            Say("back"); phase = "back";
            Press(back); yield return new WaitForSeconds(1.6f);
            Press(); yield return new WaitForSeconds(.6f);
            if (after == 0) { Hero.AddFollower(null); yield return new WaitForSeconds(1.2f); }   // its fuse is 6 s
            Say("walking"); phase = "walk";
            for (float from = Time.time; Time.time < from + 1.6f;)
            {
                Press(back, Key.J); yield return new WaitForSeconds(.05f);
                Press(back); yield return new WaitForSeconds(.2f);
            }
            Press(); yield return new WaitForSeconds(.6f);
            Say("fight"); phase = "fight";
            PutThree(Hero.X - 5.5f * side);
            yield return new WaitForSeconds(3.4f);
            phase = null;
            QualitySettings.vSyncCount = sync; Application.targetFrameRate = rate;
            System.IO.File.WriteAllLines(System.IO.Path.Combine(directory, "feet.csv"), rows);
        }

        IEnumerator Feet(TestDevices devices)
        {
            void Press(params Key[] keys) => InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
            int sync = QualitySettings.vSyncCount, rate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;   // as it is played
            Clear();
            Hero.Teleport(side > 0f ? LevelDirector.PlayerMinX + 4f : LevelDirector.PlayerMaxX - 4f, Depth, side);
            var on = side > 0f ? Key.D : Key.A;
            var back = side > 0f ? Key.A : Key.D;
            yield return new WaitForSeconds(3f);
            Say("walking"); phase = "walk";
            for (float from = Time.time; Time.time < from + 5f;)
            {
                Press(on, Key.J); yield return new WaitForSeconds(.05f);
                Press(on); yield return new WaitForSeconds(.2f);
            }
            Say("running"); phase = "run";
            Press(on); yield return new WaitForSeconds(5f);
            Press(); yield return new WaitForSeconds(1f);
            Say("turning"); phase = "turn";
            for (int i = 0; i < 8; i++)
            {
                var way = i % 2 == 0 ? back : on;
                for (float from = Time.time; Time.time < from + (i == 3 ? 1.3f : .6f);)
                {
                    Press(way, Key.J); yield return new WaitForSeconds(.05f);
                    Press(way); yield return new WaitForSeconds(.2f);
                }
            }
            Press(); yield return new WaitForSeconds(1.5f);
            phase = null;
            QualitySettings.vSyncCount = sync; Application.targetFrameRate = rate;
            System.IO.File.WriteAllLines(System.IO.Path.Combine(directory, "feet.csv"), rows);
        }

        IEnumerator Route(TestDevices devices, int stage)
        {
            bool frog = stage == 1 && Hero.Def.id == "rhino";   // 蛙腿发动机 roams first, and sees far
            Say("cast");
            yield return Cast(stage);
            yield return new WaitForSeconds(frog ? 8f : 1.4f);
            Say("walk");
            yield return Hold(devices, 1.4f, side > 0f ? Key.D : Key.A);
            yield return new WaitForSeconds(1.6f);
            Say("fight");
            PutThree(Hero.X + (frog ? 6.5f : stage == 2 && Hero.Def.id == "rhino" ? 3f : 5.5f) * side);   // 发酵炮 stays where it was put
            if (feet) { yield return Feet(devices); yield break; }
            if (guns) { yield return Guns(devices); yield break; }
            if (stage == 1 && Hero.Def.id == "gorilla")
            {   // 装弹手: fires on and on, standing, walking off and coming back, and is handed a full gun each time he is empty
                foreach (var step in new[] { (3.2f, Key.None), (1.2f, side > 0f ? Key.A : Key.D), (2.4f, Key.None), (.7f, side > 0f ? Key.D : Key.A), (2.4f, Key.None) })
                    for (float t = 0f; t < step.Item1;)
                    {
                        float at = Time.time;
                        if (step.Item2 == Key.None) { yield return Hold(devices, .05f, Key.J); yield return Hold(devices, .05f); }
                        else { yield return Hold(devices, .05f, step.Item2, Key.J); yield return Hold(devices, .05f, step.Item2); }
                        t += Time.time - at;
                    }
                Say("handed " + Hero.GetComponent<BuckSkillCombat>().RelaySwaps);
                yield return Cast(stage);   // called again: this one leaves, the next comes
                yield return new WaitForSeconds(2f);
                yield break;
            }
            if (stage == 1 && Hero.Def.id == "giraffe")
                for (int i = 0; i < 2; i++)
                {   // 金雕 dives on whoever her arrow marked
                    yield return new WaitForSeconds(.8f);
                    yield return Hold(devices, .05f, Key.J);
                }
            if (stage == 3 && Hero.Def.id == "rhino")
            {   // 撞角披毛犀 runs well past them: he goes up to them, so that the picture has both ends of its runs
                yield return new WaitForSeconds(2.2f);
                yield return Hold(devices, 1f, side > 0f ? Key.D : Key.A);
            }
            for (float t = 0f; t < 17f && casting.WaitingForEnd; t += Time.deltaTime) yield return null;
            Say("gone");
            yield return new WaitForSeconds(1.6f);
            Clear();
            Hero.Teleport(Stand, Depth, side);
            PutThree(Stand + 5.5f * side);
            yield return new WaitForSeconds(1f);
            Say("again");
            yield return Cast(stage);
            for (float t = 0f; t < 6f && casting.WaitingForEnd; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(1.4f);
        }

        IEnumerator Run(string dir, int hero, int route)
        {
            Dev.SetGod(true);
            pausedWas = Enemy.AiPaused; Enemy.AiPaused = true;
            castWas = DeveloperSkillAccess.DevCast; DeveloperSkillAccess.DevCast = true;
            music = GameAudio.MusicGain; GameAudio.SetGain(true, 0f);
            armed = true;
            yield return Be(hero);
            Clear();
            yield return new WaitForSeconds(1f);
            film = WindupFilm.Begin(dir);
            using var devices = new TestDevices("summon film");
            yield return new WaitForSeconds(.5f);

            if (route > 0)
            {
                if (after >= 0) yield return After(devices); else yield return Route(devices, route);
                Say("end");
                film.End();
                Clear();
                Debug.Log("[SummonFilm] done");
                Destroy(gameObject);
                yield break;
            }
            var fallen = Put(Stand + 2.6f * side);
            yield return new WaitForSeconds(1.6f);   // its own spawn ring is gone by then
            Say("follower");
            bool made = Hero.AddFollower(fallen);
            Clear();
            if (!made) Debug.LogError("[SummonFilm] no follower for " + Hero.Def.id);
            yield return new WaitForSeconds(1.3f);
            Say("walk");
            yield return Hold(devices, 1.2f, side > 0f ? Key.D : Key.A);
            yield return new WaitForSeconds(.4f);
            Say("fight");
            Put(Hero.X + 6f * side);
            for (float t = 0f; t < 9f && Hero.Followers > 0; t += Time.deltaTime) yield return null;
            Say("gone");
            yield return new WaitForSeconds(1.6f);

            Hero.Teleport(Stand, Depth, side);
            Put(Stand + 5.5f * side);
            yield return new WaitForSeconds(.4f);
            bool dogs = hero == 3;
            Say(dogs ? "dogs" : "three");
            if (dogs)
            {
                if (!Hero.UseSkillForTest(Hero.Kit.PracticeSkill(RunSkillTuning.Dogs))) Debug.LogError("[SummonFilm] the dogs are still on their cooldown");
                yield return new WaitForSeconds(6f);
            }
            else for (int i = 0; i < 3; i++) { Hero.AddFollower(null); yield return new WaitForSeconds(.45f); }
            for (float t = 0f; t < 9f && Hero.Followers > 0; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(1.4f);
            Say("end");
            film.End();
            Clear();
            Debug.Log("[SummonFilm] done");
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (!armed) return;
            Enemy.AiPaused = pausedWas;
            if (level && level.GearFloor) level.GearFloor.gameObject.SetActive(true);
            DeveloperSkillAccess.DevCast = castWas;
            GameAudio.SetGain(true, music);
        }
    }
}
#endif
