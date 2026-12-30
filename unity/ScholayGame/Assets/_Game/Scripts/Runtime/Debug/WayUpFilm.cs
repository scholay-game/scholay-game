#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 打完首领落云梯录像和检查 (do wayupfilm k=<dir>), 1080p, solo, in a boss room: the boss falls, the crate and the companions
    /// come down, the ladder falls, the player walks up on the keyboard, presses E and climbs. v=1: nothing is filmed, and first
    /// the hero stands at the far door, which must do nothing. The times go to the console.
    internal sealed class WayUpFilm : MonoBehaviour
    {
        static WayUpFilm running;

        internal static bool Start(LevelDirector level, string dir, bool check)
        {
            if (running || !level || !level.Player || !level.LeavesByLadder || (!check && string.IsNullOrEmpty(dir))) return false;
            running = new GameObject("way up film").AddComponent<WayUpFilm>();
            running.StartCoroutine(running.Run(level, check ? null : dir));
            return true;
        }

        IEnumerator Run(LevelDirector level, string dir)
        {
            var hero = level.Player;
            var film = dir != null ? WindupFilm.Begin(dir, 1920, 1080) : null;
            float start = Time.time, kill = start + 1.2f;
            while (!level.Cleared) { if (Time.time >= kill) { DevMode.KillAll(); kill = Time.time + .4f; } yield return null; }
            float cleared = Time.time;
            string wrong = "";
            using (var devices = new TestDevices("way up film"))
            {
                float turn = 0f;
                while (!level.WayUpHanging && Time.time < cleared + 40f)
                {   // the chapter's page is turned as a player would
                    bool page = level.Story && level.Story.Showing && (turn += Time.deltaTime) > 1f;
                    if (page) turn = 0f;
                    InputSystem.QueueStateEvent(devices.kb, page ? new KeyboardState(Key.Enter) : new KeyboardState());
                    yield return null;
                }
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
                if (!level.WayUpHanging) { Debug.Log("[WayUpFilm] FAIL no ladder"); Destroy(gameObject); yield break; }
                float hung = Time.time;
                var at = level.WayUpAt.Value;
                var cam = Camera.main;
                float inView = Mathf.Abs(at.x - cam.transform.position.x) / (cam.orthographicSize * cam.aspect);
                if (inView > .95f) wrong += " out of view";
                Debug.Log($"[WayUpFilm] ladder {hung - cleared:0.00} s after the win at {at.x:0.0}, {at.y:0.0}; hero {hero.X:0.0}, {hero.Depth:0.0}; crate {(level.GearFloor ? level.GearFloor.LandedAt : null)}; " +
                    $"{inView:0.00} of the way to the picture's edge");
                if (dir == null)
                {
                    float back = hero.X, deep = hero.Depth;
                    hero.Teleport(LevelDirector.ExitX, 1.2f, 1f);
                    yield return new WaitForSeconds(2f);
                    if (level.Completed || SkyLift.Holding(hero)) wrong += " the far door let the hero out";
                    var lamp = GameObject.Find("DoorLamp");
                    if (lamp && lamp.GetComponent<SpriteRenderer>().color is var c && c.g > c.r) wrong += " the far lamp is teal";
                    InputSystem.QueueStateEvent(devices.kb, new KeyboardState(Key.E)); yield return null; yield return null;
                    InputSystem.QueueStateEvent(devices.kb, new KeyboardState()); yield return null; yield return null;
                    if (level.Completed) wrong += " E at the far door let the hero out";
                    hero.Teleport(back, deep, 1f);
                }
                yield return new WaitForSeconds(1.6f);
                float walk = Time.time;
                while (Time.time < walk + 8f && (Mathf.Abs(hero.X - at.x) > .6f || Mathf.Abs(hero.Depth - at.y) > .4f))
                {
                    var keys = new KeyboardState();
                    if (Mathf.Abs(hero.X - at.x) > .5f) keys.Set(hero.X < at.x ? Key.D : Key.A, true);
                    if (Mathf.Abs(hero.Depth - at.y) > .3f) keys.Set(hero.Depth < at.y ? Key.W : Key.S, true);
                    InputSystem.QueueStateEvent(devices.kb, keys);
                    yield return null;
                }
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
                yield return new WaitForSeconds(.9f);
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState(Key.E)); yield return null; yield return null;
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState()); yield return null;
                if (!level.Completed || !SkyLift.Holding(hero)) wrong += $" E at the ladder did nothing (hero {hero.X:0.0}, {hero.Depth:0.0})";
                yield return new WaitForSeconds(1.55f);
            }
            if (film) film.End();
            Debug.Log($"[WayUpFilm] {(wrong == "" ? "PASS" : "FAIL" + wrong)}; next: {CampaignState.Current.CurrentNode().kind}");
            Destroy(gameObject);
        }
    }
}
#endif
