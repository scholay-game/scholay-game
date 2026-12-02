#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// Developer mode (editor and Development Builds only; this whole file is left out of release builds).
    ///
    /// Hot keys (on a Mac laptop hold fn for the F keys):
    ///   F1 or `  panel window    F2 hit boxes + depth lines     F3 speed 1 / 0.5 / 0.25 / 0.1
    ///   F4 pause               F5 step one frame (pauses)      F6 god mode     F7 infinite ammo
    ///   F8 spawn a blob ahead  F9 key display  F10 fullscreen / window
    /// F1 opens a separate desktop tool for this game's live controls and tuning.
    [DefaultExecutionOrder(-1000)]
    public class DevMode : MonoBehaviour
    {
        public static DevMode Instance { get; private set; }
        public static readonly float[] Speeds = { 1f, 0.5f, 0.25f, 0.1f };
        public static int StepsTaken { get; private set; }

        LevelDirector level;
        PlayerController Player => level ? level.Player : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (DevPanelLaunch.IsTool) { DevPanelTool.Boot(); return; }
            if (Instance) return;
            var go = new GameObject("DevMode");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<DevMode>();
            DevServer.Start();
            // keep running while the panel window has focus (players' release builds still pause when unfocused)
            Application.runInBackground = true;
            // development builds open in a window so the panel window can sit next to the game (F10 toggles fullscreen)
            if (!Application.isEditor && !Application.isBatchMode) Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            DevPanelLaunch.ClosedGame();
            DevServer.Stop();
            Dev.ResetAll();
            Time.captureDeltaTime = 0f;
        }

        // ---------------------------------------------------------------- time control
        public static void SetSpeed(float s)
        {
            Dev.TimeScale = Mathf.Clamp(s, 0.05f, 2f);
            if (!Dev.Paused) Time.timeScale = Dev.TimeScale;
        }

        public static void CycleSpeed()
        {
            int i = System.Array.IndexOf(Speeds, Dev.TimeScale);
            SetSpeed(Speeds[(i + 1) % Speeds.Length]);
        }

        public static void SetPaused(bool paused)
        {
            Dev.Paused = paused;
            if (paused) Time.timeScale = 0f;
            else Time.timeScale = Dev.TimeScale;
        }

        static bool stepRequested;
        static int stepFrame = -1;

        /// Advance the game by exactly one 1/60 s frame, then stay paused.
        public static void StepFrame()
        {
            if (!Dev.Paused) SetPaused(true);
            stepRequested = true;
        }

        // ---------------------------------------------------------------- cheats
        public Enemy SpawnAhead(float distance = 3f)
        {
            var p = Player;
            if (!level || !p) return null;
            float x = Mathf.Clamp(p.Body.x + p.Facing * distance, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX);
            return level.SpawnEnemy(x, p.Body.depth);
        }

        public void SpawnGroup()
        {
            var p = Player;
            if (!level || !p) return;
            for (int i = 0; i < 3; i++)
            {
                float x = Mathf.Clamp(p.Body.x + p.Facing * (3f + i * 1.2f), LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX);
                level.SpawnEnemy(x, Mathf.Clamp(p.Body.depth + (i - 1) * 0.9f, DepthBody.MinDepth, DepthBody.MaxDepth));
            }
        }

        public static void KillAll()
        {
            foreach (var e in new List<Enemy>(Enemy.All))
                if (e && e.Alive) e.TakeHit(new HitInfo { damage = 999999, type = HitType.Heavy, dirX = 1, knock = 6, point = e.Center });
        }

        // ---------------------------------------------------------------- update
        void Update()
        {
            if (stepFrame >= 0 && Time.frameCount > stepFrame)
            {   // the stepped frame has run: freeze again
                stepFrame = -1;
                Time.captureDeltaTime = 0f;
                if (Dev.Paused) Time.timeScale = 0f;
            }
            if (stepRequested)
            {
                stepRequested = false;
                Time.captureDeltaTime = 1f / 60f;   // next frame advances exactly 1/60 s
                Time.timeScale = 1f;
                stepFrame = Time.frameCount;
                StepsTaken++;
            }

            fpsFrames++;
            if (Time.unscaledTime - fpsClock > 0.5f) { fps = fpsFrames / (Time.unscaledTime - fpsClock); fpsFrames = 0; fpsClock = Time.unscaledTime; }
            DevServer.Pump();
            if (!level) level = FindFirstObjectByType<LevelDirector>();
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f1Key.wasPressedThisFrame || kb.backquoteKey.wasPressedThisFrame) OpenPanelWindow();
            if (kb.f10Key.wasPressedThisFrame) ToggleFullscreen();
            if (kb.f2Key.wasPressedThisFrame) Dev.ShowHitboxes = !Dev.ShowHitboxes;
            if (kb.f3Key.wasPressedThisFrame) CycleSpeed();
            if (kb.f4Key.wasPressedThisFrame) SetPaused(!Dev.Paused);
            if (kb.f5Key.wasPressedThisFrame) StepFrame();
            if (kb.f6Key.wasPressedThisFrame) Dev.God = !Dev.God;
            if (kb.f7Key.wasPressedThisFrame) Dev.InfiniteAmmo = !Dev.InfiniteAmmo;
            if (kb.f8Key.wasPressedThisFrame) SpawnAhead();
            if (kb.f9Key.wasPressedThisFrame) Dev.ShowInput = !Dev.ShowInput;
        }

        void LateUpdate()
        {
            overlay.Begin();
            if (Dev.ShowHitboxes) DrawHitboxes();
            if (Dev.ShowWeaponMounts) DrawWeaponMounts();
            overlay.End();
        }

        internal static string WeaponMountText { get; private set; }

        void DrawWeaponMounts()
        {
            var p = Player;
            var view = p ? p.View : null;
            var gun = view ? view.VisibleNearWeapon : null;
            if (!gun || view.GripWorld() is not Vector3 rearHand || view.MuzzleWorld() is not Vector3 muzzle)
            {
                WeaponMountText = "按 J 举起武器，可用 F4 暂停、F5 单步查看。";
                return;
            }
            var frame = view.frame;
            var track = view.clip.near;
            var look = frame < view.clip.weaponVariant.Length ? view.weapon.Variant(view.clip.weaponVariant[frame]) : view.weapon;
            string rear = DrawGrip(view.transform, rearHand, gun.position);
            string front = "无握点";
            if (look.hasFrontGrip && frame < track.frontGrip.Length && track.frontGrip[frame] != Vector2.zero)
                front = DrawGrip(view.transform, view.transform.TransformPoint(track.frontGrip[frame]), gun.TransformPoint(look.frontGrip));
            var diamond = Vector2.one * .044f;
            overlay.Fill((Vector2)muzzle - diamond, (Vector2)muzzle + diamond, Color.yellow);
            WeaponMountText = $"{look.id} · {view.clip.id} 第 {frame+1} 帧\n后手偏差 {rear}　前手偏差 {front}";
        }

        string DrawGrip(Transform actor, Vector2 hand, Vector2 mounted)
        {
            var r = Vector2.one * .072f;
            overlay.Box(hand - r, hand + r, Color.cyan, .018f);
            overlay.Line(hand, mounted, Color.white, .014f);
            overlay.Fill(mounted - r * .38f, mounted + r * .38f, new Color(1f, .43f, .14f));
            float pixels = Vector2.Distance(actor.InverseTransformPoint(hand), actor.InverseTransformPoint(mounted)) * GameConst.PPU;
            return $"{pixels:0.#} px";
        }

        // ---------------------------------------------------------------- hit box overlay (world space, shows in screenshots)
        public readonly Overlay overlay = new Overlay();
        public static readonly Color ColDepth = new Color(1f, 1f, 1f, 0.22f), ColBand = new Color(1f, 0.85f, 0.2f, 0.16f),
            ColBandLine = new Color(1f, 0.85f, 0.2f, 0.9f), ColHurt = new Color(0.3f, 1f, 0.45f, 0.95f), ColHurtOff = new Color(0.6f, 0.6f, 0.6f, 0.8f),
            ColEnemyAtk = new Color(1f, 0.55f, 0.1f, 0.95f), ColEnemyStrike = new Color(1f, 0.15f, 0.15f, 0.95f), ColMelee = new Color(0.8f, 0.4f, 1f, 0.95f),
            ColShot = new Color(1f, 1f, 1f, 0.95f), ColAim = new Color(0.4f, 0.9f, 1f, 0.9f), ColFeet = new Color(0.4f, 0.9f, 1f, 1f);

        void DrawHitboxes()
        {
            var cam = Camera.main;
            if (!cam) return;
            float halfW = cam.orthographicSize * cam.aspect + 1f;
            float left = cam.transform.position.x - halfW, right = cam.transform.position.x + halfW;
            float Y(float depth) => DepthBody.FloorY + depth * DepthBody.DepthToScreen;

            for (int d = 0; d <= (int)DepthBody.MaxDepth; d++)
                overlay.Line(new Vector2(left, Y(d)), new Vector2(right, Y(d)), ColDepth, 0.02f);

            var p = Player;
            if (p)
            {
                float pd = p.Body.depth, tol = PlayerController.DepthTolerance;
                // the player's bullet line: shots only hit what stands inside this band
                overlay.Fill(new Vector2(left, Y(pd - tol)), new Vector2(right, Y(pd + tol)), ColBand);
                overlay.Line(new Vector2(left, Y(pd)), new Vector2(right, Y(pd)), ColBandLine, 0.025f);
                var g = p.Body.GroundPoint;
                overlay.Line(g + new Vector3(-0.25f, 0), g + new Vector3(0.25f, 0), ColFeet, 0.04f);
                if (p.Body.height > 0.01f) overlay.Line(g, g + Vector3.up * p.Body.height, ColFeet, 0.02f);

                if (p.State == PlayerState.Melee || p.InAirMelee)
                {
                    int stage = p.ActiveMeleeStage;
                    float f = p.Facing, x0 = p.Body.x - .3f * f, x1 = p.Body.x + p.MeleeReach(stage) * f;
                    float low = Mathf.Max(0f, p.Body.height - p.MeleeHeight(stage));
                    overlay.Box(new Vector2(Mathf.Min(x0, x1), g.y + low), new Vector2(Mathf.Max(x0, x1), g.y + p.Body.height + p.MeleeHeight(stage)), ColMelee);
                }
                if (p.State == PlayerState.Air && p.AirShotsThisJump < PlayerController.MaxAirShots)
                {   // where the next air shot would go
                    Vector3 m = p.View.MuzzleWorld() ?? (g + new Vector3(p.Facing * 0.7f, p.Body.height + 0.5f));
                    float h = m.y - g.y;
                    if (h > 0.05f)
                    {
                        float a = PlayerController.AirShotAngle * Mathf.Deg2Rad;
                        float dx = h / Mathf.Max(0.05f, Mathf.Tan(a));
                        overlay.Dashed(m, new Vector2(m.x + p.Facing * dx, g.y), p.Body.height >= PlayerController.MinAirShotHeight ? ColAim : ColHurtOff);
                    }
                }
            }

            foreach (var e in Enemy.All)
            {
                if (!e || !e.Alive) continue;
                var eg = e.Body.GroundPoint;
                bool inLine = p && Mathf.Abs(e.Depth - p.Body.depth) <= PlayerController.DepthTolerance;
                // exact hurt box (Shot.Update): x +- halfWidth, height .. height + bodyHeight, on its own depth line
                overlay.Box(new Vector2(e.X - e.halfWidth, eg.y + e.Height), new Vector2(e.X + e.halfWidth, eg.y + e.Height + e.bodyHeight),
                            inLine ? ColHurt : ColHurtOff);
                if (e.State == EnemyState.Windup || e.State == EnemyState.Strike)
                {   // exact attack box (PlayerController.CanBeHitBy): ahead -0.2..1.15, player height < 0.7, depth +-0.42
                    float f = e.Facing, x0 = e.X - 0.2f * f, x1 = e.X + 1.15f * f;
                    overlay.Box(new Vector2(Mathf.Min(x0, x1), eg.y), new Vector2(Mathf.Max(x0, x1), eg.y + 0.7f),
                                e.State == EnemyState.Strike ? ColEnemyStrike : ColEnemyAtk, 0.05f);
                }
            }

            foreach (var s in FindObjectsByType<Shot>(FindObjectsSortMode.None))
            {
                var c = (Vector2)s.transform.position;
                overlay.Box(c - Vector2.one * 0.12f, c + Vector2.one * 0.12f, ColShot, 0.025f);
            }
        }

        /// Pooled world-space rectangles (one 1x1 sprite stretched and rotated).
        public class Overlay
        {
            Transform root;
            readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();
            int used;
            public int ActiveCount => used;

            public void Begin() { used = 0; }

            public void End()
            {
                for (int i = used; i < pool.Count; i++) if (pool[i] && pool[i].enabled) pool[i].enabled = false;
            }

            SpriteRenderer Next()
            {
                if (!root) { root = new GameObject("DevOverlay").transform; DontDestroyOnLoad(root.gameObject); pool.Clear(); }
                if (used == pool.Count)
                {
                    var go = new GameObject("dev");
                    go.transform.SetParent(root, false);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = SpriteFactory.Get(SpriteFactory.Kind.Square);
                    sr.material = new Material(sr.sharedMaterial);
                    sr.sortingOrder = 32000;
                    pool.Add(sr);
                }
                var r = pool[used++];
                r.enabled = true;
                return r;
            }

            public void Line(Vector2 a, Vector2 b, Color c, float thick)
            {
                var r = Next();
                Vector2 d = b - a;
                r.color = c;
                r.transform.position = (a + b) / 2f;
                r.transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                r.transform.localScale = new Vector3(d.magnitude / 0.32f, thick / 0.32f, 1);
            }

            public void Fill(Vector2 min, Vector2 max, Color c)
            {
                var r = Next();
                r.color = c;
                r.transform.position = (min + max) / 2f;
                r.transform.rotation = Quaternion.identity;
                r.transform.localScale = new Vector3(Mathf.Abs(max.x - min.x) / 0.32f, Mathf.Abs(max.y - min.y) / 0.32f, 1);
            }

            public void Box(Vector2 min, Vector2 max, Color c, float thick = 0.035f)
            {
                Line(new Vector2(min.x, min.y), new Vector2(max.x, min.y), c, thick);
                Line(new Vector2(min.x, max.y), new Vector2(max.x, max.y), c, thick);
                Line(new Vector2(min.x, min.y), new Vector2(min.x, max.y), c, thick);
                Line(new Vector2(max.x, min.y), new Vector2(max.x, max.y), c, thick);
            }

            public void Dashed(Vector2 a, Vector2 b, Color c, float dash = 0.18f)
            {
                float len = Vector2.Distance(a, b);
                int n = Mathf.Clamp(Mathf.FloorToInt(len / dash), 1, 60);
                for (int i = 0; i < n; i += 2)
                    Line(Vector2.Lerp(a, b, i / (float)n), Vector2.Lerp(a, b, Mathf.Min(1f, (i + 1) / (float)n)), c, 0.035f);
            }
        }

        // ---------------------------------------------------------------- in-game overlay (small: badges + optional key display)
        // The panel itself is a separate window (DevServer / DevPanelPage), so nothing big covers the game.
        GUIStyle badge, hint, keyOn, keyOff;
        static float fps, fpsClock; static int fpsFrames;
        public static float Fps => fps;

        void Styles()
        {
            if (badge != null) return;
            badge = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperRight, normal = { textColor = new Color(1f, 0.8f, 0.45f) } };
            hint = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.LowerRight, normal = { textColor = new Color(0.75f, 0.85f, 0.8f, 0.85f) } };
            var on = new Texture2D(1, 1); on.SetPixel(0, 0, new Color(1f, 0.76f, 0.45f, 0.95f)); on.Apply();
            var off = new Texture2D(1, 1); off.SetPixel(0, 0, new Color(0.1f, 0.2f, 0.17f, 0.85f)); off.Apply();
            keyOn = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.MiddleCenter, normal = { background = on, textColor = Color.black } };
            keyOff = new GUIStyle(keyOn) { normal = { background = off, textColor = new Color(0.8f, 0.9f, 0.85f) } };
        }

        /// F1 opens or activates this game's desktop developer panel.
        public static void OpenPanelWindow()
        {
            if (!DevServer.Running) DevServer.Start();
            DevPanelLaunch.Open();
        }

        /// F10: development builds start in a window (so the panel window fits beside it); this toggles fullscreen.
        public static void ToggleFullscreen()
        {
            if (Application.isEditor) return;
            if (Screen.fullScreenMode == FullScreenMode.Windowed)
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            else
                Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
        }

        void OnGUI()
        {
            Styles();
            float scale = Mathf.Max(0.6f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float sw = Screen.width / scale, sh = Screen.height / scale;
            if (Dev.ShowInput) DrawKeys(sw, sh);
            Badges(sw);
            GUI.Label(new Rect(sw - 420, sh - 52, 410, 24), DevServer.Running ? "F1 开发者面板（单独窗口）" : "开发者面板未启动", hint);
        }

        void Badges(float sw)
        {
            var list = new List<string>();
            if (Dev.Paused) list.Add("暂停");
            if (!Mathf.Approximately(Dev.TimeScale, 1f)) list.Add($"{Dev.TimeScale:0.##}x");
            if (Dev.God) list.Add("无敌");
            if (Dev.InfiniteAmmo) list.Add("无限子弹");
            if (Dev.ShowHitboxes) list.Add("判定框");
            if (Enemy.AiPaused) list.Add("怪物冻结");
            if (list.Count == 0) return;
            GUI.Label(new Rect(sw - 520, 100, 500, 26), "DEV · " + string.Join(" · ", list), badge);
        }

        static readonly (string label, Key[] keys)[] KeyMap =
        {
            ("W", new[] { Key.W, Key.UpArrow }), ("A", new[] { Key.A, Key.LeftArrow }), ("S", new[] { Key.S, Key.DownArrow }),
            ("D", new[] { Key.D, Key.RightArrow }), ("J 远程", new[] { Key.J }), ("K 近战", new[] { Key.K }),
            ("L 后跳", new[] { Key.L }), ("空格 跳", new[] { Key.Space }),
        };

        void DrawKeys(float sw, float sh)
        {
            var kb = Keyboard.current;
            float w = 74, h = 40, gap = 6, x = sw - KeyMap.Length * (w + gap) - 12, y = sh - h - 70;
            foreach (var (lab, keys) in KeyMap)
            {
                bool down = false;
                if (kb != null) foreach (var k in keys) down |= kb[k].isPressed;
                GUI.Box(new Rect(x, y, w, h), lab, down ? keyOn : keyOff);
                x += w + gap;
            }
        }
    }
}
#endif
