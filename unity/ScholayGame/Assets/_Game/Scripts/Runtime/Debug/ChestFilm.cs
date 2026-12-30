#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 宝箱动态录像 (do chestfilm k=<dir>): in the painted room c3a each of the four crates comes down in turn;
    /// the hero walks up and opens it, the pieces lie a while (<dir>-<colour>.png), the hero takes the first. WindupFilm records.
    internal sealed class ChestFilm : MonoBehaviour
    {
        static ChestFilm running;

        internal static bool Start(LevelDirector level, string dir)
        {
            if (running || !level || !level.Player || level.Player.Gear == null || string.IsNullOrEmpty(dir)) return false;
            running = new GameObject("chest film").AddComponent<ChestFilm>();
            running.StartCoroutine(running.Run(level, dir));
            return true;
        }

        static GearOwned Piece(string hero, string q) =>
            new(DesignData.Current.gear.items.First(i => i.tier == q && i.type != "affix" && GameSprites.Get(i.icon) && GearBag.Fits(i, hero)), "录像");

        void Update()
        {   // the room's own waves stay out of the picture
            foreach (var e in FindObjectsByType<Enemy>(FindObjectsSortMode.None))
            {
                foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
                if (e.Body.shadow) e.Body.shadow.GetComponent<Renderer>().forceRenderingOff = true;
            }
        }

        IEnumerator Run(LevelDirector level, string dir)
        {
            Dev.SetGod(true);
            Enemy.AiPaused = true;
            level.DevShowRoomArt("c3a");
            var hero = level.Player;
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
            hero.Gear.Clear();
            hero.Teleport(12f, 2.4f, 1f);
            level.SnapCamera();
            yield return new WaitForSeconds(4f);   // and their arrival lights are gone
            GearField field = null;
            var film = WindupFilm.Begin(dir);
            using (var devices = new TestDevices("chest film"))
            {
                IEnumerator Walk(float to)
                {
                    for (float t = 0f; t < 4f && hero.X < to; t += Time.deltaTime)
                    {
                        InputSystem.QueueStateEvent(devices.kb, new KeyboardState(UnityEngine.InputSystem.Key.D));
                        yield return null;
                    }
                    for (int i = 0; i < 4; i++) { InputSystem.QueueStateEvent(devices.kb, new KeyboardState()); yield return null; }
                }
                for (int colour = 0; colour < 4; colour++)
                {
                    if (field) Destroy(field.gameObject);
                    field = GearField.Attach(level, level.transform);
                    hero.Teleport(12f, 2.4f, 1f);
                    level.SnapCamera();
                    yield return new WaitForSeconds(.5f);
                    var inside = new List<GearOwned> { Piece(hero.Def.id, new[] { "common", "elite", "epic", "legend" }[colour]) };
                    if (colour == 3) inside.Add(Piece(hero.Def.id, "epic"));
                    field.DropCrate(colour, inside, 2, 0, 15.4f, 2.4f, hero.Def.id);
                    yield return new WaitForSeconds(PlanePass.Lead + 1.7f);
                    ScreenCapture.CaptureScreenshot($"{dir}-{GearField.Colours[colour]}-shut.png");
                    yield return Walk(13.95f);
                    field.OpenAt(hero);   // F (主创 12-22)
                    yield return new WaitForSeconds(1.6f);
                    ScreenCapture.CaptureScreenshot($"{dir}-{GearField.Colours[colour]}.png");
                    yield return new WaitForSeconds(.5f);
                    yield return Walk(15.9f);
                    yield return new WaitForSeconds(.5f);
                }
            }
            film.End();
            Destroy(field.gameObject);
            Destroy(gameObject);
        }
    }
}
#endif
