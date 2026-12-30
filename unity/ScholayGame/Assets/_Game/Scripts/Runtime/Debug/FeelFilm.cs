#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 手感录像 (do feelfilm k=<dir>[&v=1|2|3|4|5], in the maze): 巴克's J (plain, charged, in the air, off a back hop, with 火 / 冰 / 电), then
    /// 牛犀犀's J (three plain swings, then charged short, half and full), pressed on a pretend keyboard at normal speed. WindupFilm
    /// records the picture and the sound; steps and sounds are logged with their frame ([FeelFilm] lines). The music is off
    /// meanwhile. v: 1 only 巴克, 2 only 牛犀犀, 3 no film: what a charged swing deals to one enemy in the middle of where it lands,
    /// 4 牛犀犀's 铁花加特林 right beside a boss, to its finish, 5 the same at one 4 off, then at one near, one in the middle and one far, 10 + hero how that hero walks, jumps and fires on the move (Steps),
    /// 20 + hero its K without and with attack speed, 30 + hero its 速射 with the bullet attributes (FeelFilm.Pace).
    internal sealed partial class FeelFilm : MonoBehaviour
    {
        static FeelFilm running;
        const float Stand = 10f, Depth = 2.4f;
        WindupFilm film;
        LevelDirector level;
        Enemy mark;
        float markX, music = .55f;
        int charge = 1;   // the level of 长按 J
        PlayerController Hero => level.Player;

        internal static bool Start(LevelDirector level, string dir, int part)
        {
            if (running || !level || !level.Player || level.Player.Gear == null || string.IsNullOrEmpty(dir)) return false;
            running = new GameObject("feel film").AddComponent<FeelFilm>();
            running.level = level;
            running.StartCoroutine(running.Run(dir, part));
            return true;
        }

        void Heard(GameAudio.Cue cue, float volume) => Debug.Log($"[FeelFilm] {(film ? film.Frames : 0)} {cue} {volume:0.00}");
        void Say(string what) => Debug.Log($"[FeelFilm] {(film ? film.Frames : 0)} step {what}");

        /// The target is held where it stands, or the knock would carry it out of the next shot.
        void LateUpdate()
        {
            if (mark) { mark.Body.x = markX; mark.Body.depth = Depth; }
            foreach (var (e, x, depth) in others) if (e) { e.Body.x = x; e.Body.depth = depth; }
            foreach (var npc in FindObjectsByType<NpcIdle>(FindObjectsSortMode.None)) npc.gameObject.SetActive(false);
        }
        readonly List<(Enemy e, float x, float depth)> others = new();

        IEnumerator Put(float x, string who = "shieldmech")
        {
            foreach (var e in Enemy.All.ToArray()) if (e) e.gameObject.SetActive(false);
            mark = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == who), x, Depth, moves: 1);
            mark.maxHp = mark.hp = 10000000;
            markX = x;
            yield return new WaitForSeconds(.8f);
        }

        void Learn(string guide, int level)
        {
            if (Hero.RunGrowth is { levels: not null } growth && PracticeSkillBook.TryFind(Hero.Def.id, guide, out int route, out int stage))
                growth.levels[RunSkillGrowth.Node(route, stage)] = level;
        }

        IEnumerator Be(int hero)
        {
            for (float t = 0; t < 5f && Hero.CharIndex != hero; t += .25f)
            {
                Hero.ApplyDeveloperCharacter(hero);   // not CharacterSelection: the companion this film put away would refuse
                yield return new WaitForSeconds(.25f);
            }
            // 长按 J at the level this film wants, whatever the save has learned: without it a held J is only a plain shot
            Learn(PracticeSkillBook.GuideId(Hero.Def.id, PlayerController.ChargeSlot, 0), charge);
            Hero.Gear.Clear(); Hero.TickGearNow(); Hero.ClearFollowers();
            Hero.Rounds.Dev.Clear(); Hero.Rounds.Reset();
            Hero.Teleport(Stand, Depth, 1f);
            level.SnapCamera();
        }

        static IEnumerator Hold(TestDevices devices, float seconds, params Key[] keys)
        {
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
            float until = Time.time + seconds;
            do yield return null; while (Time.time < until);
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return null; yield return null;
        }

        IEnumerator Again()
        {
            yield return new WaitForSeconds(.2f);
            Hero.Teleport(Stand, Depth, 1f);
            Hero.SetAmmo(Hero.Def.ammo);
        }

        IEnumerator Run(string dir, int part)
        {
            Dev.SetGod(true);
            bool paused = Enemy.AiPaused;
            Enemy.AiPaused = true;
            devCastWas = DeveloperSkillAccess.DevCast;
            armed = true;
            DeveloperSkillAccess.DevCast = true;
            music = GameAudio.MusicGain;
            GameAudio.SetGain(true, 0f);
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != Hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
            if (part == 3) yield return Measure();
            else
            {
                yield return Be(part >= 10 ? part % 10 : part is 2 or 4 or 5 ? 0 : 1);
                yield return new WaitForSeconds(1f);
                film = WindupFilm.Begin(dir);
                GameAudio.Played += Heard;
                using var devices = new TestDevices("feel film");
                if (part >= 30) yield return Attributes();
                else if (part >= 20) yield return Paces();
                else if (part >= 10) yield return Steps(devices, dir);
                else if (part == 4) yield return Gatling(devices, 3f);
                else if (part == 5) { yield return Gatling(devices, 4f, "shieldmech"); yield return Again(); yield return Gatling(devices, 2.6f, "shieldmech", (4.8f, .4f), (7.4f, -.3f)); }
                else
                {
                    if (part != 2) yield return Buck(devices);
                    if (part != 1) yield return Rhino(devices);
                }
                Say("end");
                film.End();
            }
            Enemy.AiPaused = paused;
            Debug.Log("[FeelFilm] done");
            Destroy(gameObject);
        }

        IEnumerator Buck(TestDevices devices)
        {
            yield return Be(1);
            yield return Put(Stand + 5.5f);
            Say("buck J");
            for (int i = 0; i < 3; i++) { yield return Again(); yield return Hold(devices, .06f, Key.J); yield return new WaitForSeconds(.7f); }
            Say("buck charged");
            for (int i = 0; i < 2; i++) { yield return Again(); yield return Hold(devices, .95f, Key.J); yield return new WaitForSeconds(1f); }
            Say("buck air");
            for (int i = 0; i < 2; i++)
            {
                yield return Again();
                yield return Hold(devices, .06f, Key.Space);
                yield return new WaitForSeconds(.2f);
                yield return Hold(devices, .06f, Key.J);
                yield return new WaitForSeconds(1.1f);
            }
            Say("buck hop");
            for (int i = 0; i < 2; i++)
            {
                yield return Again();
                yield return Hold(devices, .06f, Key.L);
                yield return new WaitForSeconds(.1f);
                yield return Hold(devices, .06f, Key.J);
                yield return new WaitForSeconds(1.2f);
            }
            foreach (var affix in new[] { AmmoAffix.Fire, AmmoAffix.Ice, AmmoAffix.Shock })
            {
                Say("buck " + affix);
                for (int i = 0; i < 2; i++)
                {
                    yield return Again();
                    Hero.Rounds.Dev.Clear(); Hero.Rounds.Dev[affix] = 4; Hero.Rounds.Reset(); Hero.Rounds.TriggerNow();
                    yield return Hold(devices, .06f, Key.J);
                    yield return new WaitForSeconds(1f);
                }
            }
            Hero.Rounds.Dev.Clear(); Hero.Rounds.Reset();
        }

        IEnumerator Gatling(TestDevices devices, float ahead, string who = "prince", params (float ahead, float aside)[] more)
        {
            yield return Put(Stand + ahead, who);
            foreach (var (far, aside) in more)
            {
                var e = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == who), Stand + far, Depth + aside, moves: 1);
                e.maxHp = e.hp = 10000000;
                others.Add((e, Stand + far, Depth + aside));
            }
            if (more.Length > 0) yield return new WaitForSeconds(.8f);
            Say("gatling");
            Learn(RhinoRapidBuff.GatlingId, 1);
            var skill = Hero.Kit.PracticeSkill(RhinoRapidBuff.GatlingId);
            skill.ReadyAt = 0f;
            Hero.UseSkillForTest(skill);
            for (float t = 0f; t < 3f && Hero.Supply == null; t += Time.deltaTime) yield return null;
            int finishes = RhinoRapidBuff.Finishes;
            yield return Hold(devices, 4.6f, Key.J);
            for (float t = 0f; t < 4f && RhinoRapidBuff.Finishes == finishes; t += Time.deltaTime) yield return null;
            Say("finish");
            yield return new WaitForSeconds(1.6f);
        }

        IEnumerator Rhino(TestDevices devices)
        {
            yield return Be(0);
            yield return Put(Stand + 4f);
            Say("rhino J");
            for (int i = 0; i < 3; i++) { yield return Again(); yield return Hold(devices, .06f, Key.J); yield return new WaitForSeconds(1.3f); }
            foreach (var (name, held) in new[] { ("short", .27f), ("half", .5f), ("full", .95f) })
            {
                yield return Put(Stand + RhinoBatSpark.RazeMiddle(PlayerController.ChargedPower(held)));
                Say("rhino " + name);
                for (int i = 0; i < 2; i++) { yield return Again(); yield return Hold(devices, held, Key.J); yield return new WaitForSeconds(2.6f); }
            }
        }

        /// One charged swing at a time at one enemy in the middle of where its sparks come down; what it lost on average.
        IEnumerator Measure()
        {
            const int Swings = 40;
            yield return Be(0);
            Time.timeScale = 2f;
            foreach (int level in new[] { 1, 3, 5 })
            foreach (float held in new[] { PlayerController.RangedHoldThreshold, .35f, .5f, .62f, PlayerController.RangedFullChargeTime })
            {
                charge = level;
                yield return Be(0);
                float power = PlayerController.ChargedPower(held);
                yield return Put(Stand + RhinoBatSpark.RazeMiddle(power));
                Random.InitState(20261222);
                int hits = 0;
                void Count(HitEvent hit) { if (hit.target == (ICombatant)mark) hits++; }
                CombatEvents.Hit += Count;
                long before = mark.hp;
                for (int i = 0; i < Swings; i++)
                {
                    RhinoBatSpark.Fan(Hero, new Vector3(Stand + .7f, DepthBody.ScreenY(Depth) + 1f), 1f, BatSwing.Charged, power, default, DamageSource.Weapon);
                    yield return new WaitForSeconds(.25f);
                }
                while (RhinoBatSpark.Alive > 0) yield return null;
                CombatEvents.Hit -= Count;
                Debug.Log($"[FeelFilm] level {charge} held {held:0.00}s power {power:0.00}: middle {RhinoBatSpark.RazeMiddle(power):0.0} ahead, {(before - mark.hp) / (float)Swings:0.0} damage a swing, {hits / (float)Swings:0.0} hits");
            }
            Time.timeScale = Dev.BaseTimeScale;
        }

        bool armed, devCastWas;   // the skill switch as the film found it: check runskill refuses to run with it on

        void OnDestroy()
        {
            if (armed) DeveloperSkillAccess.DevCast = devCastWas;   // stopped half way too
            GameAudio.Played -= Heard;
            GameAudio.SetGain(true, music);
        }
    }
}
#endif
