#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// The three kinds of floor shadow in one and the same fight (do shadowfilm k=<dir>, in a battle room of the solo maze):
    /// each 30th of a second is played once and photographed three times, time standing still while the other two kinds are
    /// put in, so nothing but the shadows differs between <dir>/0, 1 and 2.
    /// do shadowshot k=<path without ending>: the same for the picture on screen now (-0, -1, -2 .png).
    internal sealed class ShadowFilm : MonoBehaviour
    {
        const int Rate = 30, W = 1920, H = 1080;
        static ShadowFilm running;
        LevelDirector level;
        RenderTexture rt;
        Texture2D small;
        readonly List<Enemy> crowd = new();
        PlayerController Hero => level.Player;

        internal static bool Start(LevelDirector level, string to, bool film)
        {
            if (running || !level || !level.Player || string.IsNullOrEmpty(to)) return false;
            running = new GameObject("shadow film").AddComponent<ShadowFilm>();
            running.level = level;
            running.StartCoroutine(film ? running.Film(to) : running.Shot(to));
            return true;
        }

        void Take(string file)
        {
            if (!rt)
            {
                rt = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);   // the screenshot is encoded already
                small = new Texture2D(W, H, TextureFormat.RGB24, false);
            }
            var full = ScreenCapture.CaptureScreenshotAsTexture();
            full.filterMode = FilterMode.Bilinear;
            Graphics.Blit(full, rt);
            var was = RenderTexture.active; RenderTexture.active = rt;
            small.ReadPixels(new Rect(0, 0, W, H), 0, 0); small.Apply();
            RenderTexture.active = was;
            Destroy(full);
            File.WriteAllBytes(file, file.EndsWith(".png") ? small.EncodeToPNG() : small.EncodeToJPG(92));
        }

        IEnumerator Shot(string path)
        {
            int kind = FloorShadow.Kind; float speed = Time.timeScale;
            Time.timeScale = .0005f;   // not 0: the cars see to their shadows only while time runs
            foreach (int k in new[] { 2, 0, 1 })
            {
                FloorShadow.Kind = k;
                for (int i = 0; i < 4; i++) yield return null;   // a silhouette is made in the first LateUpdate after the switch and drawn from the second
                yield return new WaitForEndOfFrame();
                Take($"{path}-{k}.png");
            }
            FloorShadow.Kind = kind; Time.timeScale = speed;
            Debug.Log("[ShadowFilm] shot " + path);
            End();
        }

        Enemy Put(string prefix, float x, float depth)
        {
            var e = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == prefix), x, depth);
            e.maxHp = e.hp = 100000000;
            crowd.Add(e);
            return e;
        }

        internal static bool PutOne(LevelDirector level, string prefix, float ahead)
        {
            if (!level || !level.Player) return false;
            Dev.SetGod(true); Enemy.AiPaused = true;
            foreach (var h in level.Heroes.Where(h => h && h.Companion != null).ToArray()) { level.Heroes.Remove(h); h.gameObject.SetActive(false); }
            foreach (var e in Enemy.All.ToArray()) if (e) Destroy(e.gameObject);
            level.Player.Teleport((level.Player.minX + level.Player.maxX) * .5f, 2.4f, 1f);
            if (string.IsNullOrEmpty(prefix)) return true;
            var def = Campaign.AllEnemies().FirstOrDefault(d => d.prefix == prefix);
            if (def == null) return false;
            _ = def.tier == EnemyTier.Boss ? level.SpawnBoss(level.Player.X + ahead, 2.4f, prefix) : level.SpawnCampaignEnemy(def, level.Player.X + ahead, 2.4f);
            return true;
        }

        /// The keys held at a moment of the 12 seconds: across the room, a jump, up to the back wall, past its lamps, into the crowd.
        static KeyboardState Keys(float t)
        {
            bool In(float a, float b) => t >= a && t < b;
            var held = new List<Key>();
            if (In(.3f, 2.4f) || In(4.8f, 5.6f)) held.Add(Key.D);
            if (In(9.9f, 10.6f)) held.Add(Key.A);
            if (In(2.7f, 4.1f)) held.Add(Key.W);
            if (In(5.3f, 6.2f)) held.Add(Key.S);
            if (In(1.2f, 1.3f) || In(8.9f, 9f) || In(10.1f, 10.2f)) held.Add(Key.Space);
            if (In(6.8f, 6.9f) || In(7.1f, 7.2f) || In(7.4f, 7.5f) || In(11f, 11.1f) || In(11.3f, 11.4f)) held.Add(Key.J);
            return new KeyboardState(held.ToArray());
        }

        IEnumerator Film(string dir)
        {
            for (int k = 0; k < 3; k++) Directory.CreateDirectory(Path.Combine(dir, k.ToString()));
            int kind = FloorShadow.Kind; float speed = Time.timeScale;
            Dev.SetGod(true);
            foreach (var e in Enemy.All.ToArray()) if (e) Destroy(e.gameObject);
            foreach (var h in level.Heroes.Where(h => h && h.Companion != null).ToArray()) { level.Heroes.Remove(h); h.gameObject.SetActive(false); }   // the save's company
            Hero.ApplyDeveloperCharacter(0);
            float x0 = level.Player.minX + 3f;
            Hero.Teleport(x0, 2f, 1f);
            Random.InitState(1224);
            Enemy.AiPaused = true;
            for (int i = 0; i < 5; i++) Put("rusher", x0 + 11f + 1.2f * i, .9f + (i * 2 % 5) * .75f);
            Put("armturret", x0 + 9.8f, 3.4f);
            for (int i = 0; i < 40; i++) yield return null;   // the camera gets there
            using (var devices = new TestDevices("shadow film"))
            {
                Time.captureFramerate = Rate;
                for (int i = 0; i < 12 * Rate; i++)
                {
                    float t = i / (float)Rate;
                    Enemy.AiPaused = t < 5f;
                    if (i == 7 * Rate || i == 10 * Rate)
                    {   // a warning on the floor: it must stay readable over the shadows. Only a boss's is drawn, so this one is made to be
                        var ring = Hazard.Circle(crowd[0], Hero.X + (i == 7 * Rate ? .6f : -.5f), Hero.Depth, 1.7f, .8f, 1.3f, 1, true, new Color(1f, .3f, .25f, .6f));
                        ring.GetComponent<SpriteRenderer>().forceRenderingOff = false;
                    }
                    Time.timeScale = 1f; FloorShadow.Kind = 2;
                    InputSystem.QueueStateEvent(devices.kb, Keys(t));
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    Take(Path.Combine(dir, "2", $"f{i:0000}.jpg"));
                    Time.timeScale = 0f;
                    for (int k = 0; k < 2; k++)
                    {
                        FloorShadow.Kind = k;
                        yield return null;
                        yield return new WaitForEndOfFrame();
                        Take(Path.Combine(dir, k.ToString(), $"f{i:0000}.jpg"));
                    }
                }
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
                Time.captureFramerate = 0;
            }
            Enemy.AiPaused = false;
            FloorShadow.Kind = kind; Time.timeScale = speed;
            Debug.Log("[ShadowFilm] done " + dir);
            End();
        }

        void End()
        {
            if (rt) rt.Release();
            if (small) Destroy(small);
            Destroy(gameObject);
        }

        void OnDestroy() { Time.captureFramerate = 0; }
    }
}
#endif
