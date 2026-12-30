#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// An angler by rule for this machine's own seat (checks, films, the LAN playtest): strikes the bite, works the slider
    /// with a FishHand, casts again while it is told to.
    [DefaultExecutionOrder(-200)]
    internal sealed class FishAuto : MonoBehaviour
    {
        internal enum Strike { Bite, Nibble, Never }
        internal Strike strike = Strike.Bite;
        /// Casts it still makes with K, how long it waits before each.
        internal int again;
        internal float rest = .4f;
        internal bool practised = true;
        internal int handSeed = 1;
        /// 0: no two goes alike; else its form (smaller = sharper).
        internal float sharp;
        FishHand hand;
        FishReel on;
        float ready;
        internal System.Action<bool> key;   // how K reaches the game (null: FishAngler.Auto*)
        bool down, first = true;   // `first`: the cast E made is not one of `again`
        int casts = -1;

        void Update()
        {
            var f = FunPlay.Current as FunFishing;
            var a = f ? f.Angler : null;
            if (!a) return;
            bool hold = false;
            var now = f.StanceOf(FunPlay.MySeat);
            if (now == FunFishing.Stance.Out && a.reel == null && a.bite != null)
            {
                float at = strike == Strike.Nibble && a.bite.nibbles.Length > 0 ? a.bite.nibbles[^1] + .15f : a.bite.bite + .22f;
                hold = strike != Strike.Never && a.waited >= at && a.waited < at + (strike == Strike.Nibble ? .12f : .35f);
            }
            if (a.reel != null && a.reel.result == 0 && now != FunFishing.Stance.Show)
            {
                if (on != a.reel) { on = a.reel; hand = new FishHand(practised, handSeed, sharp); }
                hold = hand.Hold(a.reel, Time.deltaTime);
            }
            if (now == FunFishing.Stance.Ready)
            {
                ready += Time.deltaTime;
                if (again > 0 && ready > rest) hold = ready < rest + .12f;
                if (ready > rest + .6f) ready = 0f;   // not heard, or the purse was short: once more
            }
            else ready = 0f;
            if (casts != f.casts[FunPlay.MySeat])
            {
                if (casts < 0) first = now == FunFishing.Stance.Off;   // here before its E: that cast is still to come
                else if (first) first = false;
                else again = Mathf.Max(0, again - 1);
                casts = f.casts[FunPlay.MySeat];
            }
            if (key != null) key(hold);
            else { FishAngler.AutoHeld = hold; if (hold && !down) FishAngler.AutoPress = true; }
            down = hold;
        }

        void OnDisable() { if (key != null) key(false); else FishAngler.AutoHeld = false; }
    }

    /// 钓鱼手感样片 (do fishfilm k=<dir> v=<clip>): one clip of the play in this room with the K key drawn beside it, worked by
    /// rule through a keyboard the Input System takes for real. 0 杂鱼, 1 大鱼, 2 池底老鲶, 3 大电鳗, 4 连钓三条再挨个捡,
    /// 5 咬钩三种 (虚惊没上当提中, 上当, 漏掉), 6 the quay's 海鳝, 7 one with a 宝物, 8 one that gets away,
    /// 11–17 each king by its number (its own pool or any other).
    internal sealed class FishFilm : MonoBehaviour
    {
        static FishFilm running;

        internal static bool Start(LevelDirector level, string dir, int clip)
        {
            if (running || !level || !level.Player || level.Fun is not FunFishing || string.IsNullOrEmpty(dir)) return false;
            running = new GameObject("fish film").AddComponent<FishFilm>();
            running.StartCoroutine(running.Run(level, (FunFishing)level.Fun, dir, clip));
            return true;
        }

        TestDevices devices;
        FishAuto auto;
        bool held;
        SpriteRenderer cap;
        TextMesh letter;
        Transform keyRoot;

        void Keycap()
        {
            keyRoot = new GameObject("key").transform;
            keyRoot.SetParent(transform);
            cap = WorldUtil.Rect(keyRoot, "cap", Vector3.zero, new Vector2(.95f, .95f), Color.gray, 31000);
            var go = new GameObject("letter");
            go.transform.SetParent(keyRoot);
            letter = go.AddComponent<TextMesh>();
            letter.text = "K"; letter.anchor = TextAnchor.MiddleCenter; letter.fontSize = 64; letter.characterSize = .1f; letter.color = Color.black;
            go.GetComponent<MeshRenderer>().sortingOrder = 31001;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (!cap || !cam) return;
            keyRoot.position = new Vector3(cam.transform.position.x - cam.orthographicSize * cam.aspect + 1.2f, cam.transform.position.y - cam.orthographicSize + 1.1f, 0f);
            cap.transform.localPosition = held ? Vector3.down * .07f : Vector3.zero;
            letter.transform.localPosition = cap.transform.localPosition;
            cap.color = held ? new Color32(255, 205, 70, 255) : new Color32(190, 190, 185, 255);
        }

        static FishBite Bite(float at, float window, params float[] nibbles) => new() { bite = at, window = window, nibbles = nibbles };
        static void Next(string track, FishBite bite, bool chest = false, int seed = 0) =>
            FunFishing.DevNext.Enqueue(new FunFishing.Forced { track = track, bite = bite, chest = chest, seed = seed });

        IEnumerator Press(Key k, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) { InputSystem.QueueStateEvent(devices.kb, new KeyboardState(k)); yield return null; }
            for (int i = 0; i < 3; i++) { InputSystem.QueueStateEvent(devices.kb, new KeyboardState()); yield return null; }
        }

        IEnumerator WalkTo(PlayerController hero, Vector2 to)
        {
            for (float t = 0f; t < 6f && (Mathf.Abs(hero.X - to.x) > .3f || Mathf.Abs(hero.Depth - to.y) > .2f); t += Time.deltaTime)
            {
                var keys = new List<Key>();
                if (Mathf.Abs(hero.X - to.x) > .25f) keys.Add(hero.X < to.x ? Key.D : Key.A);
                if (Mathf.Abs(hero.Depth - to.y) > .15f) keys.Add(hero.Depth < to.y ? Key.W : Key.S);
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys.ToArray()));
                yield return null;
            }
            for (int i = 0; i < 2; i++) { InputSystem.QueueStateEvent(devices.kb, new KeyboardState()); yield return null; }
        }

        IEnumerator Run(LevelDirector level, FunFishing f, string dir, int clip)
        {
            Dev.SetGod(true);
            while (level.Story && level.Story.Showing) { level.Story.Skip(); yield return null; }   // the quay: 食梦貘's words first
            var hero = level.Player;
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != hero) { if (other.Body.shadow) other.Body.shadow.gameObject.SetActive(false); other.gameObject.SetActive(false); }
            RunState.For(hero).AddCurrency(60);
            FunFishing.DevNext.Clear();
            f.Hear(0, f.casts[0], FunFishing.Word.Leave, false, false);
            f.lying.Clear();
            hero.Teleport(f.EdgeSpot.x, f.EdgeSpot.y - .1f, 1f);
            level.SnapCamera();
            yield return new WaitForSeconds(1f);
            Keycap();
            devices = new TestDevices("fish film");
            auto = gameObject.AddComponent<FishAuto>();
            auto.handSeed = 12; auto.sharp = .3f; auto.rest = .5f;
            if (clip >= 100) { auto.handSeed = clip / 100; auto.sharp = .25f; clip %= 100; }   // another take of it
            auto.key = down => { held = down; InputSystem.QueueStateEvent(devices.kb, down ? new KeyboardState(Key.K) : new KeyboardState()); };
            auto.enabled = false;
            int casts = 1, before = f.casts[0];
            switch (clip)
            {
                case 0: Next("small.a", Bite(1.8f, .6f)); break;
                case 1: Next("big.a", Bite(2.6f, .6f, .9f)); break;
                case 2: Next("king.1", Bite(3.2f, .6f, .8f, 1.9f)); break;
                case 3: Next("king.3", Bite(3.2f, .6f, .8f, 1.9f)); break;
                case 6: Next("king.7", Bite(2.2f, .6f, .8f)); break;
                case > 10 and < 18: auto.sharp = .1f; Next($"king.{clip - 10}", Bite(1.6f, .6f)); break;
                case 7: Next("good.sink.a", Bite(1.2f, .6f), true); break;
                case 8: auto.practised = false; auto.sharp = 2.5f; Next("odd.turn", Bite(1.2f, .6f)); break;
                case 4: casts = 3; Next("small.b", Bite(1.5f, .6f)); Next("good.sink.a", Bite(1.9f, .6f, .8f), true); Next("small.c", Bite(1.4f, .6f)); break;
                default: casts = 3; Next("good.rise.a", Bite(4f, .6f, .9f, 2.3f)); Next("big.a", Bite(4.2f, .6f, 1f, 2.4f)); Next("good.sink.b", Bite(2.6f, .6f, 1f)); break;
            }
            var film = WindupFilm.Begin(dir);
            int firstFrame = Time.frameCount; float firstTime = Time.realtimeSinceStartup;
            yield return new WaitForSeconds(.8f);
            yield return Press(Key.E, .08f);
            auto.again = casts - 1;
            auto.enabled = true;
            for (float t = 0f; t < 150f; t += Time.deltaTime)
            {
                if (clip == 5) auto.strike = f.casts[0] - before == 2 ? FishAuto.Strike.Nibble : f.casts[0] - before == 3 ? FishAuto.Strike.Never : FishAuto.Strike.Bite;
                if (auto.again == 0 && f.StanceOf(0) == FunFishing.Stance.Ready) break;
                yield return null;
            }
            auto.enabled = false;
            yield return new WaitForSeconds(clip > 10 ? 4f : 1.2f);
            Debug.Log($"[FishFilm] clip {clip}: {f.lying.Count} on the floor, last {(FunFishing.Word)f.last[0]}, {(Time.frameCount - firstFrame) / (Time.realtimeSinceStartup - firstTime):0} frames a second");
            foreach (var c in f.lying.ToArray())
            {
                yield return WalkTo(hero, new Vector2(c.x, c.depth));
                yield return new WaitForSeconds(.25f);
            }
            yield return new WaitForSeconds(1f);
            film.End();
            devices.Dispose();
            Destroy(gameObject);
        }
    }
}
#endif
