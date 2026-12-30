#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 酸液飞弹车录像 (do truckfilm k=<dir>, in the maze): 牛犀犀 calls the truck, gets in with F, drives it all four ways, backs up,
    /// swings the launcher, throws acid, gets out and in again and stays by it until it falls apart, all from a pretend keyboard.
    /// WindupFilm records it; what should hold at each step is checked and logged ([TruckFilm] PASS / FAIL lines).
    internal sealed partial class TruckFilm : MonoBehaviour
    {
        static TruckFilm running;
        WindupFilm film;
        LevelDirector level;
        TestDevices devices;
        float music = .55f;
        bool armed, devCastWas, pausedWas, alone;
        int failed;
        PlayerController Hero => level.Player;
        RhinoMachines Kit => Hero.GetComponent<RhinoMachines>();
        (Vector2 at, float face, float side, float acid, bool riding, bool breaking) Now => (Kit ? Kit.TruckNow : null) ?? default;

        internal static bool Start(LevelDirector level, string dir, int mode = 0)
        {
            if (running || !level || !level.Player || string.IsNullOrEmpty(dir)) return false;
            running = new GameObject("truck film").AddComponent<TruckFilm>();
            running.level = level;
            running.StartCoroutine(running.Run(dir, mode));
            return true;
        }

        void Heard(GameAudio.Cue cue, float volume) => Debug.Log($"[TruckFilm] {(film ? film.Frames : 0)} sound {cue}");
        void Say(string what) { var n = Now; Debug.Log($"[TruckFilm] {(film ? film.Frames : 0)} {what}: x {n.at.x:0.00} depth {n.at.y:0.00} face {n.face} side {n.side} acid {n.acid:0.0} hero {Hero.X:0.00}"); }
        void Check(bool ok, string what)
        {
            if (!ok) failed++;
            Debug.Log($"[TruckFilm] {(film ? film.Frames : 0)} {(ok ? "PASS" : "FAIL")} {what}");
        }

        /// The companions would come back down the ladder in the middle of the film.
        void LateUpdate()
        {
            if (!alone) return;
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != Hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
        }

        void Keys(params Key[] keys) => InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
        IEnumerator Hold(float seconds, params Key[] keys)
        {
            Keys(keys);
            float until = Time.time + seconds;
            do yield return null; while (Time.time < until);
            Keys();
            yield return null; yield return null;
        }
        static IEnumerator Wait(float seconds) { yield return new WaitForSeconds(seconds); }

        IEnumerator Drive(string name, Vector2 way, float seconds, params Key[] keys)
        {
            var from = Now;
            yield return Hold(seconds, keys);
            yield return Wait(.35f);
            var to = Now; var gone = to.at - from.at;
            Say(name);
            Check((way.x == 0f || gone.x * way.x > .8f) && (way.y == 0f || gone.y * way.y > .25f), $"{name}: moved {gone.x:0.00}, {gone.y:0.00}");
            Check(to.face == from.face, $"{name}: the car did not turn round");
        }

        Enemy Put(float x, float depth, bool tough = true)
        {
            var e = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "shieldmech"), x, depth, moves: 1);
            if (tough) e.maxHp = e.hp = 100000;
            return e;
        }

        IEnumerator Run(string dir, int mode)
        {
            Dev.SetGod(true);
            pausedWas = Enemy.AiPaused; Enemy.AiPaused = true;
            devCastWas = DeveloperSkillAccess.DevCast; armed = true; DeveloperSkillAccess.DevCast = true;
            music = GameAudio.MusicGain; GameAudio.SetGain(true, 0f);
            alone = true;
            for (float t = 0; t < 5f && Hero.CharIndex != 0; t += .25f) { Hero.ApplyDeveloperCharacter(0); yield return Wait(.25f); }
            foreach (var e in Enemy.All.ToArray()) if (e) e.gameObject.SetActive(false);
            float middle = (Hero.minX + Hero.maxX) * .5f, x = Mathf.Clamp(middle - 3f, Hero.minX + 5f, Hero.maxX - 5f);
            float depth = Mathf.Lerp(DepthBody.MinDepth, DepthBody.MaxDepth, .3f);
            Hero.ClearFollowers();
            Hero.Teleport(x, depth, 1f);
            level.SnapCamera();
            Debug.Log($"[TruckFilm] room {Hero.minX:0.0}..{Hero.maxX:0.0} depth {DepthBody.MinDepth:0.0}..{DepthBody.MaxDepth:0.0}, starts {x:0.0},{depth:0.0}");
            yield return Wait(1f);
            using (devices = new TestDevices("truck film"))
            {
                film = WindupFilm.Begin(dir);
                GameAudio.Played += Heard;
                yield return Wait(.5f);
                if (mode is 5 or 6 or 8) Aside();
                if (mode == 6) { yield return BusFromTheAir(); yield break; }
                if (mode == 7) { yield return ShotsAboard(); yield break; }
                Check(RhinoMachines.Cast(Hero, mode is 5 or 8 ? "rhino.fumbo.ride.ult" : mode > 2 ? "rhino.fumbo.ride.a" : "rhino.fumbo.ride.b"), "it comes");
                float born = Time.time;
                yield return Wait(.8f);
                if (mode == 5) { yield return BusRide(born); yield break; }
                if (mode == 8) { yield return Spearmen(born); yield break; }
                if (mode > 2) { yield return mode == 3 ? Flight() : HowSafe(); yield break; }
                Say("parked");
                yield return Hold(.06f, Key.F);
                yield return Wait(.6f);
                Check(Now.riding, "F gets him in");
                yield return Drive("right", Vector2.right, .7f, Key.D);
                yield return Drive("left (reversing)", Vector2.left, .8f, Key.A);
                Check(Now.side == -1f, "the launcher swung to the left");
                yield return Drive("away", Vector2.up, .6f, Key.W);
                yield return Drive("toward", Vector2.down, .7f, Key.S);
                yield return Drive("right and away", new Vector2(1, 1), .5f, Key.D, Key.W);

                float side = Now.at.x;
                var right = Put(Mathf.Min(side + 6f, Hero.maxX - .5f), Now.at.y);
                var left = Put(Mathf.Max(side - 6f, Hero.minX + .5f), Now.at.y);
                yield return Wait(.3f);
                long before = right.hp;
                for (int i = 0; i < 4; i++) { yield return Hold(.06f, Key.J); yield return Wait(.32f); }
                Check(Now.acid < 1.9f, $"four presses empty the tubes ({Now.acid:0.0} left)");
                Check(Kit.MissilesFired == 4, $"four shots ({Kit.MissilesFired})");
                yield return Wait(.9f);
                long hit = right.hp;
                Check(hit < before, $"the acid hurt the one on the right ({before - hit})");
                yield return Wait(1.1f);
                Check(right.hp < hit, $"the pool goes on biting ({hit - right.hp})");
                yield return Wait(1.4f);
                Say("filled again");
                yield return Hold(.05f, Key.A);
                yield return Wait(.45f);
                Check(Now.side == -1f && Now.face == 1f, "turned: launcher left, car as it was");
                before = left.hp;
                yield return Hold(1.5f, Key.J);
                yield return Wait(.9f);
                Check(left.hp < before, $"held J hurts the one on the left ({before - left.hp})");
                right.gameObject.SetActive(false); left.gameObject.SetActive(false);

                // into one with its nose, into one backwards
                var ram = Put(Mathf.Min(Now.at.x + 5f, Hero.maxX - 1f), Now.at.y);
                before = ram.hp;
                yield return Hold(.7f, Key.D);
                yield return Wait(.3f);
                Check(ram.hp < before, $"rams forward ({before - ram.hp})");
                ram.gameObject.SetActive(false);
                ram = Put(Mathf.Max(Now.at.x - 5f, Hero.minX + 1f), Now.at.y);
                before = ram.hp;
                yield return Hold(.8f, Key.A);
                yield return Wait(.3f);
                Check(ram.hp < before, $"rams backing up ({before - ram.hp})");
                ram.gameObject.SetActive(false);

                yield return Hold(.06f, Key.F);
                yield return Wait(.7f);
                Check(!Now.riding && Hero.Body.seatLift == 0f, $"F gets him out ({Hero.X - Now.at.x:0.00}, {Hero.Depth - Now.at.y:0.00} from the car)");
                Say("out");
                yield return Hold(.06f, Key.F);
                yield return Wait(.6f);
                Check(Now.riding, "and in again");
                while (Time.time - born < 28.4f) yield return Hold(.35f, Mathf.Repeat(Time.time, 1.4f) < .7f ? Key.D : Key.A);
                var last = Put(Mathf.Min(Now.at.x + 1.6f, Hero.maxX - 1f), Now.at.y);
                before = last.hp;
                bool broke = false;
                for (float t = 0f; t < 5f && Kit.TruckNow != null; t += Time.deltaTime) { broke |= Now.breaking; yield return null; }
                Check(broke && Kit.TruckNow == null, $"falls apart and is gone after {Time.time - born:0.0} s");
                yield return Wait(.3f);
                Check(last.hp < before, $"its blast hurts ({before - last.hp})");
                Check(!RhinoMachines.StandsOnVehicle(Hero) && Hero.Body.seatLift == 0f, "he stands on the floor");
                yield return Wait(1.2f);
                last.gameObject.SetActive(false);
            }
            Finish();
        }

        void OnDestroy()
        {
            if (armed) DeveloperSkillAccess.DevCast = devCastWas;
            GameAudio.Played -= Heard;
            GameAudio.SetGain(true, music);
        }
    }
}
#endif
