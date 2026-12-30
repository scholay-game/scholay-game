#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    /// 登机录像 (do flightfilm k=<dir>, in the camp): the hero presses E on the landing pad, the four board and fly off, come
    /// down the ladder into the next room (indoors); that room is won, and the plane passes and drops its crate. WindupFilm records.
    internal sealed class FlightFilm : MonoBehaviour
    {
        static FlightFilm running;
        bool alone;   // the room's own waves stay out of the picture

        void Update()
        {
            if (!alone) return;
            foreach (var e in FindObjectsByType<Enemy>(FindObjectsSortMode.None))
            {
                foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
                if (e.Body.shadow) e.Body.shadow.GetComponent<Renderer>().forceRenderingOff = true;
            }
        }

        internal static bool Start(LevelDirector level, string dir)
        {
            if (running || !level || !level.Player || string.IsNullOrEmpty(dir)) return false;
            running = new GameObject("flight film").AddComponent<FlightFilm>();
            DontDestroyOnLoad(running.gameObject);
            running.StartCoroutine(Camp.Here ? running.Run(level, dir) : running.Yard(level, dir));
            return true;
        }

        /// Outside the camp: a crate comes down under the open sky, in the school field.
        IEnumerator Yard(LevelDirector level, string dir)
        {
            Dev.SetGod(true);
            Enemy.AiPaused = true;
            alone = true;
            yield return new WaitForSeconds(1f);
            level.DevShowRoomArt("c1field");
            var hero = level.Player;
            hero.Teleport(12f, 2.4f, 1f);
            level.SnapCamera();
            yield return new WaitForSeconds(5f);
            var field = GearField.Attach(level, level.transform);
            var film = WindupFilm.Begin(dir);
            yield return new WaitForSeconds(.4f);
            field.DropCrate(1, new System.Collections.Generic.List<GearOwned>(), 0, 10, 15.4f, 2.4f, hero.Def.id);
            yield return new WaitForSeconds(4.2f);
            film.End();
            Enemy.AiPaused = false;
            Debug.Log("[FlightFilm] done");
            Destroy(field.gameObject);
            Destroy(gameObject);
        }

        IEnumerator Run(LevelDirector level, string dir)
        {
            Dev.SetGod(true);
            CampPad.TestBoard(level.Player, press: false);
            level.SnapCamera();
            yield return new WaitForSeconds(1f);
            var film = WindupFilm.Begin(dir);
            DontDestroyOnLoad(film.gameObject);
            yield return new WaitForSeconds(.8f);
            CampPad.TestBoard(level.Player, press: true);
            while (level) yield return null;                 // until the next room is built
            while (!(level = FindAnyObjectByType<LevelDirector>()) || !level.Player || LoadingScreen.Showing) yield return null;
            Enemy.AiPaused = true;
            yield return new WaitForSeconds(3f);
            for (int i = 0; i < 4 && !level.Cleared; i++)
            {
                level.ClearEnemies();
                yield return new WaitForSeconds(1.6f);
            }
            yield return new WaitForSeconds(4.5f);
            Enemy.AiPaused = false;
            film.End();
            Debug.Log("[FlightFilm] done");
            Destroy(gameObject);
        }
    }
}
#endif
