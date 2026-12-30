#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 同行下云梯录像 (do ladderfilm k=<dir>), 1080p: the room's enemies fall, the crate comes down, the heroes nobody plays
    /// climb down after it, while the player walks up to the crate and opens it. The times go to the console.
    internal sealed class LadderFilm : MonoBehaviour
    {
        static LadderFilm running;

        internal static bool Start(LevelDirector level, string dir)
        {
            if (running || !level || !level.Player || level.Cleared || string.IsNullOrEmpty(dir)) return false;
            running = new GameObject("ladder film").AddComponent<LadderFilm>();
            running.StartCoroutine(running.Run(level, dir));
            return true;
        }

        IEnumerator Run(LevelDirector level, string dir)
        {
            var hero = level.Player;
            var film = WindupFilm.Begin(dir, 1920, 1080);
            yield return null;
            float start = Time.time, kill = start + 1f;
            while (!level.Cleared) { if (Time.time >= kill) { DevMode.KillAll(); kill = Time.time + .4f; } yield return null; }
            float cleared = Time.time, crate = -1f, first = -1f, last = -1f;
            bool ran = false, frozen = false;
            using (var devices = new TestDevices("ladder film"))
            {
                while (Time.time < cleared + 8.5f)
                {
                    var field = level.GearFloor;
                    if (crate < 0f && field && field.CrateDown) crate = Time.time;
                    var up = level.Bystanders.Where(b => b).Select(b => b.GetComponent<DepthBody>()).ToList();
                    if (first < 0f && up.Any(b => b.shadow && b.shadow.gameObject.activeSelf)) first = Time.time;
                    if (last < 0f && up.Count > 0 && up.All(b => b.height <= 0f)) last = Time.time;
                    ran |= up.Any(b => b.GetComponent<NpcWalk>());
                    frozen |= SkyLift.Holding(hero);
                    float to = field ? (field.LandedAt?.x ?? hero.X) - 1.2f : hero.X;
                    bool go = crate > 0f && Time.time > crate + .3f && hero.X < to;
                    InputSystem.QueueStateEvent(devices.kb, go ? new KeyboardState(UnityEngine.InputSystem.Key.D) : new KeyboardState());
                    yield return null;
                }
            }
            film.End();
            Debug.Log($"[LadderFilm] cleared at {cleared - start:0.00} s; after that: crate down {crate - cleared:0.00}, first ladder {first - cleared:0.00}, " +
                $"all standing {last - cleared:0.00}; walked in {ran}, player held {frozen}; " +
                string.Join(" ", level.Bystanders.Where(b => b).Select(b => $"{b.name}@{b.GetComponent<DepthBody>().x:0.0},{b.GetComponent<DepthBody>().depth:0.0}")) +
                $"; crate {(level.GearFloor ? level.GearFloor.LandedAt : null)}, room to {LevelDirector.PlayerMaxX:0.0}");
            Destroy(gameObject);
        }
    }
}
#endif
