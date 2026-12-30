using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Automated playtest of Level01. Stages each locked rule in isolation (AI paused), then lets a simple
    /// bot clear both waves and walk through the exit. Screenshots go to <repo>/outputs/unity-level/.
    public partial class LevelAutopilot : MonoBehaviour
    {
        public static bool Requested;
        public static bool Done;
        public static string Report = "", Partial = "";
        /// Optional: run only these sections (comma separated, see Sections) instead of the whole scenario; empty = all.
        public static string Only = "";
        public const string SectionNames = "throw,dev,systems,inputs,devices,kits,combo,ammo,evade,boss,run";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested) return;
            if (FindFirstObjectByType<LevelAutopilot>()) return;   // already running (the room was reloaded mid-test)
            Done = false;
            var d = FindFirstObjectByType<LevelDirector>();
            if (d) d.AutoWaves = false;
            new GameObject("LevelAutopilot").AddComponent<LevelAutopilot>();
        }

        string outDir;
        readonly StringBuilder log = new StringBuilder();
        readonly HashSet<int> ownMaterial = new HashSet<int>();
        LevelDirector d;
        PlayerController p;
        float nextBotTap; bool botBacksOff;

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);   // keeps testing across the room reload after a death
            RhinoMachines.FuseOffForTests = true;   // the 老爷车 checks ride it 5 s without L; EvadeChecks tests the fuse
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../outputs/unity-level"));
            Directory.CreateDirectory(outDir);
            yield return new WaitForSecondsRealtime(0.5f);
            d = FindFirstObjectByType<LevelDirector>();
            if (!d || !d.Player) { Finish("FAIL: no LevelDirector / player in the scene"); yield break; }
            p = d.Player;
            d.AutoWaves = false; d.RestartEnabled = false;
            d.ClearEnemies();
            Enemy.AiPaused = true;
            p.keyboardEnabled = false;
            Dev.ResetAll();
            Tuning.ResetToDefaults();   // the rules are checked against the code defaults, not a saved tuning file
            yield return null;
            var stack = new Stack<IEnumerator>();
            stack.Push(string.IsNullOrEmpty(Only) ? Scenario() : Sections(Only));
            while (stack.Count > 0)
            {
                var current = stack.Peek();
                object step;
                try
                {
                    if (!current.MoveNext()) { stack.Pop(); continue; }
                    step = current.Current;
                }
                catch (Exception ex)
                {
                    Check(false, $"exception in {current.GetType().Name}: {ex}");
                    stack.Pop();
                    if (stack.Count == 0) Finish("FAILED CHECKS");
                    continue;   // an independent parent section can still report its remaining checks
                }
                if (step is IEnumerator nested) stack.Push(nested);
                else yield return step;
            }
        }

        /// The self-contained parts of the scenario, for a quick single check from the editor (tools/unity check level <names>).
        IEnumerator Sections(string names)
        {
            foreach (var raw in names.Split(','))
            {
                string name = raw.Trim();
                log.AppendLine("SECTION " + name);
                switch (name)
                {
                    case "throw": p.Teleport(4f, 1.0f, 1f); d.SnapCamera(); yield return Wait(0.2f); yield return SchoolbagThrowChecks(); break;
                    case "dev": yield return DevModeChecks(); break;
                    case "systems": yield return SystemsChecks(); break;
                    case "inputs": yield return UniversalInputChecks(); break;
                    case "devices": yield return DeviceInputChecks(); break;
                    case "kits": yield return KitChecks(); break;
                    case "combo": yield return ComboChecks(); break;
                    case "ammo": yield return AmmoChecks(); break;
                    case "evade": yield return EvadeChecks(); break;
                    case "boss": yield return BossChecks(); break;
                    case "run": yield return RealRun(); break;
                    default: Check(false, $"unknown section '{name}' (have {SectionNames})"); break;
                }
            }
            Finish("OK");
        }

        IEnumerator Scenario()
        {
            Check(p.Def.id == "rhino" && p.Def.ThrowsBall && p.View.clip && p.View.clip.id == "rhino-schoolbag-idle",
                "level starts with schoolbag Rhino, clip " + (p.View.clip ? p.View.clip.id : "none"));
            d.SnapCamera();
            Capture("00_start");

            // ---- 1 movement: x and depth, weapon stowed, walk/run clips
            float x0 = p.Body.x, d0 = p.Body.depth;
            yield return Wait(1.0f);   // let the first slow frames of the scene pass
            // sample every frame: walking first, running once the direction has been held for RunDelay
            // (the first batch-mode frames can each take longer than the default delay, so stretch it for this check)
            float runDelay = PlayerController.RunDelay;
            PlayerController.RunDelay = 0.45f;
            p.autoMove = new Vector2(1, 0);
            string walkClip = "", runClip = "";
            float tMove = Time.time;   // game time, so a slow frame doesn't shorten the walk
            while (Time.time - tMove < 0.9f)
            {
                yield return null;
                var id = p.View.clip ? p.View.clip.id : "";
                if (walkClip == "" && id.Contains("walk")) walkClip = id;
                runClip = id;
            }
            PlayerController.RunDelay = runDelay;
            Check(p.Body.x > x0 + 1.5f, $"moved right {p.Body.x - x0:0.00} units");
            Check(walkClip == "rhino-schoolbag-walk" && runClip == "rhino-schoolbag-run", $"schoolbag walk then run ({walkClip} -> {runClip})");
            Check(!p.WeaponVisible, "weapon stowed while moving");
            // 2.6 and 1.4 times a grunt, not 3 and 1.6: 主创 12-21「整局难度 D」 made the grunts faster on purpose (76a903b82,
            // 1.6 → 1.9) and left the heroes as they were
            const float RunOver = 2.6f, WalkOver = 1.4f;
            float slowRun = CharacterDef.Roster.Min(x => x.runSpeed), slowWalk = CharacterDef.Roster.Min(x => x.walkSpeed), grunt = Enemy.TunedMoveSpeed;
            Check(slowRun >= grunt * RunOver && slowWalk >= grunt * WalkOver, $"every character outruns a grunt (grunt {grunt:0.0}, " +
                $"slowest run {slowRun:0.0} = {slowRun / grunt:0.00}x of {RunOver:0.0}x, slowest walk {slowWalk:0.0} = {slowWalk / grunt:0.00}x of {WalkOver:0.0}x)");
            p.autoMove = new Vector2(0, 1);
            yield return Wait(0.5f);
            Check(p.Body.depth > d0 + 0.5f, $"walked into the screen: depth {d0:0.00} -> {p.Body.depth:0.00}");
            p.autoMove = Vector2.zero;
            yield return Wait(0.1f);

            // ---- 2 ground throw: one held ball is released on the sixth authored pose.
            p.Teleport(4f, 1.0f, 1f);
            d.SnapCamera();
            yield return Wait(0.2f);
            yield return SchoolbagThrowChecks();
            var near = d.SpawnEnemy(p.X + 4f, p.Depth, 9000);
            var other = d.SpawnEnemy(near.X, p.Depth + 1.4f, 9000);
            float xr = p.Body.x;
            p.autoMove = Vector2.right;
            yield return TapUntil(() => near.hitsTaken >= 1, 1.5f);
            Check(near.hitsTaken >= 1, "moving ground throw hits the enemy on the same depth line");
            Capture("01_rhino_fire");
            yield return TapUntil(() => false, .45f);
            p.autoMove = Vector2.zero;
            Check(p.Body.x > xr + 0.5f, $"walked while throwing (moved {p.Body.x - xr:0.00} with move held)");
            yield return Wait(0.5f);
            Check(other.hitsTaken == 0, $"enemy 1.4 depth away was not hit (same x, {near.hitsTaken} hits on the aligned one)");

            yield return Until(() => p.State == PlayerState.Free, 1f);
            yield return Wait(1.35f);
            Check(!p.Armed && !p.WeaponVisible && p.View.clip && p.View.clip.id == "rhino-schoolbag-idle",
                "Rhino recovers to empty hands with the schoolbag still on");

            // ---- 4 jump: vertical, air shots 40 degrees down, max 3, hover
            near.Teleport(p.Body.x + 2.7f, p.Body.depth);
            float depthBefore = p.Body.depth; int hitsBefore = near.hitsTaken;
            Check(p.Jump(), "jump accepted");
            yield return Until(() => p.Body.height > .1f, 1f);   // first rendered jump pose precedes the throw
            Check(p.View.clip && p.View.clip.id == "rhino-schoolbag-jump", "Rhino uses the schoolbag jump before the aerial attack");
            float? shotAngle = null;
            int fans0 = RhinoBatSpark.Fans;
            float nextRightTap = Time.time, hoverHeld = 0f, stationary = 0f, chained = 0f, hoverChain = 0f;
            int shotsSeen = p.AirShotsThisJump;
            float tEnd = Time.unscaledTime + 3f;
            // every frame of this jump is 1/60 s: the picture taken in it (02_air_shot) stalls a slow machine for a third of a
            // second, and that one frame was counted as the throw's hang (0.47 s on the T420s, 0.22 s without it)
            float jumpCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                while (p.State == PlayerState.Air && Time.unscaledTime < tEnd)
                {
                    float height = p.Body.height;
                    TapWhenDue(ref nextRightTap);
                    yield return null;
                    if (!shotAngle.HasValue && RhinoBatSpark.Fans > fans0)
                    {   // 打铁花: the middle of the first fan of iron sparks, taken when it left the bat
                        shotAngle = RhinoBatSpark.LastFanAngle;
                        Capture("02_air_shot");
                    }
                    // each throw's own hang: a throw that comes while the last one still hangs starts its hang afresh, so
                    // the jump may stand still for up to MaxAirShots hangs in a row (chained, reported, not judged)
                    bool still = p.State == PlayerState.Air && height > 0f && Mathf.Abs(p.Body.height - height) < .001f;
                    if (p.AirShotsThisJump != shotsSeen) { shotsSeen = p.AirShotsThisJump; stationary = 0f; }
                    stationary = still ? stationary + Time.deltaTime : 0f;
                    chained = still ? chained + Time.deltaTime : 0f;
                    hoverHeld = Mathf.Max(hoverHeld, stationary);
                    hoverChain = Mathf.Max(hoverChain, chained);
                }
            }
            finally { Time.captureDeltaTime = jumpCapture; }
            p.CancelRangedInput();
            Check(p.AirShotsThisJump == PlayerController.MaxAirShots, $"air shots this jump: {p.AirShotsThisJump} (limit {PlayerController.MaxAirShots})");
            Check(shotAngle.HasValue && Mathf.Abs(shotAngle.Value + PlayerController.AirShotAngle) < 3f,
                $"rightward air shot angle {shotAngle?.ToString("0.0") ?? "not observed"} degrees");
            Check(hoverHeld > 0.1f && hoverHeld < 0.3f, $"hover per air shot {hoverHeld:0.00} s (rule 0.15, Rhino's throw ×4/3), " +
                $"{hoverChain:0.00} s standing still with the throws chained (at most {PlayerController.MaxAirShots} hangs)");
            Check(hoverChain < PlayerController.MaxAirShots * PlayerController.AirHover * (4f / 3f) + .15f,
                $"chained air hang {hoverChain:0.00} s within {PlayerController.MaxAirShots} hangs");
            yield return Until(() => p.State == PlayerState.Free, 2f);
            Check(Mathf.Abs(p.Body.depth - depthBefore) < 0.001f && p.Body.height == 0, "landed on the same depth line");
            yield return Wait(0.3f);
            Check(near.hitsTaken > hitsBefore, $"air shots hit the ground enemy ahead ({near.hitsTaken - hitsBefore} hits)");

            // ---- 4b the same jump shot facing LEFT, tapping from take-off, (a) standing, (b) holding left
            for (int variant = 0; variant < 2; variant++)
            {
                bool holdLeft = variant == 1;
                yield return Until(() => p.State == PlayerState.Free, 2f);
                p.Teleport(8f, 1.0f, -1f);
                near.Teleport(8f - (holdLeft ? 3.4f : 2.7f), 1.0f);
                d.SnapCamera();
                yield return Wait(0.2f);
                int hb = near.hitsTaken, firedBefore = p.ShotsFired;
                float px0 = p.Body.x;
                if (holdLeft) { p.autoMove = new Vector2(-1, 0); yield return Wait(0.15f); }
                Check(p.Jump(), $"left jump {(holdLeft ? "while holding left" : "standing")}: jump accepted (facing {p.Facing:+0;-0})");
                float nextAirTap = Time.time;
                float leftAngle = 999f, spawnDx = 999f, travel = 0f, firstShotHeight = -1f; bool capturedLeft = false, first = false;
                int fansBefore = RhinoBatSpark.Fans;
                float tl = Time.unscaledTime + 3f;
                while (p.State == PlayerState.Air && Time.unscaledTime < tl)
                {
                    TapWhenDue(ref nextAirTap);
                    yield return null;
                    if (!first && RhinoBatSpark.Fans > fansBefore)
                    {   // the first fan of 打铁花's sparks, as it left the bat
                        first = true;
                        leftAngle = RhinoBatSpark.LastFanAngle;
                        spawnDx = RhinoBatSpark.LastFanX - p.transform.position.x;
                        firstShotHeight = p.Body.height;
                    }
                    foreach (var s in FindObjectsByType<RhinoBatSpark>(FindObjectsSortMode.None)) travel = Mathf.Min(travel, s.Flight);
                    if (first && !capturedLeft) { capturedLeft = true; Capture(holdLeft ? "02c_air_shot_left_moving" : "02b_air_shot_left"); }
                }
                p.CancelRangedInput(); p.autoMove = Vector2.zero;
                string tag = holdLeft ? "left jump while holding left" : "left standing jump";
                Check(p.ShotsFired - firedBefore == PlayerController.MaxAirShots, $"{tag}: {p.ShotsFired - firedBefore} air shots fired (limit 3)");
                Check(Mathf.Abs(Mathf.DeltaAngle(leftAngle, -140f)) < 3f, $"{tag}: shot angle {leftAngle:0.0} (expect about -140, i.e. down-left)");
                Check(spawnDx < 0.2f, $"{tag}: shot starts in front of the character (dx {spawnDx:0.00})");
                Check(firstShotHeight >= PlayerController.MinAirShotHeight - 0.05f, $"{tag}: first tap at take-off waited until height {firstShotHeight:0.00} (min {PlayerController.MinAirShotHeight})");
                Check(travel < -0.3f, $"{tag}: shot flew left ({travel:0.00} units)");
                yield return Until(() => p.State == PlayerState.Free, 2f);
                yield return Wait(0.3f);
                Check(near.hitsTaken > hb, $"{tag}: air shots hit the ground enemy on the left ({near.hitsTaken - hb} hits, player moved {p.Body.x - px0:0.00})");
            }
            // ---- 4c empty magazine in the air: visible dry fire, then the reload starts by itself on landing
            yield return Until(() => p.State == PlayerState.Free, 2f);
            Check(p.Def.Unlimited && !p.StartReload(), "rhino's basic attack needs no reload");
            Check(p.SwitchTo(1), "use Buck for shell and reload controls");
            int preDraw = p.ShotsFired;
            Check(p.TryAttack(), "Buck draws the shotgun");
            yield return Until(() => p.ShotsFired > preDraw, 1f);
            Check(p.WeaponVisible && p.LastDrawSeconds >= .04f && p.LastDrawSeconds <= .05f + Time.maximumDeltaTime,
                $"Buck shows the shotgun and fires after the draw ({p.LastDrawSeconds:0.000} s)");
            yield return Until(() => p.State == PlayerState.Free, 1f);
            yield return Wait(1.35f);
            Check(!p.Armed && !p.WeaponVisible, "Buck automatically stows the shotgun after the shot");
            p.SetAmmo(0);   // as if the magazine ran dry on the last ground shot
            yield return Wait(0.6f);
            Check(!p.Reloading, "empty magazine does not reload by itself (attack is the reload)");
            int dry0 = p.DryFires, fired0 = p.ShotsFired;
            Check(p.Ammo == 0 && p.Jump(), "jump with an empty magazine");
            p.autoFirePress = true;
            yield return Until(() => p.State != PlayerState.Air, 3f);
            Check(p.DryFires > dry0 && p.ShotsFired == fired0, $"empty magazine in the air: {p.DryFires - dry0} dry-fire puffs, no shots");
            yield return Until(() => p.Reloading, 0.5f);
            Check(p.Reloading, "attack pressed in the air on empty: reload started on landing");
            yield return Until(() => !p.Reloading, 3f);
            Check(p.Ammo == p.Def.ammo, "auto reload refilled to " + p.Ammo);

            p.Teleport(-4f, 1.0f, 1f);
            near.Teleport(p.Body.x + 2.7f, 1.0f);
            d.SnapCamera();

            // ---- 5 magazine + reload
            near.Teleport(20f, 0.1f);   // out of the way
            int guard = 0;
            while (p.Ammo > 0 && guard++ < 400) { p.TryAttack(); yield return null; }
            yield return Until(() => p.State == PlayerState.Free, 1f);
            Check(p.Ammo == 0 && !p.Reloading, "Buck fired both shells; reload starts on the next attack");
            p.TryAttack();
            Check(p.Reloading, "attack on an empty magazine reloads");
            // reloading doesn't root you: walk while the hands reload
            float rx = p.Body.x;
            p.autoMove = new Vector2(1, 0);
            yield return Wait(0.3f);
            string rclip = p.View.clip ? p.View.clip.id : "none";
            Check(p.Reloading && p.ReloadMoving && p.Body.x > rx + 0.4f && rclip.EndsWith("reload-walk"),
                  $"walked {p.Body.x - rx:0.00} units while reloading ({rclip})");
            string loading = Lamps();   // Buck's two shells are two lamps: the one going in fills orange, a loaded one is white
            Capture("03b_reload_walk");
            p.autoMove = Vector2.zero;
            // Loaded, the two lamps stay white only ReloadSettleTime (0.14 s). The bar is drawn at the end of his Update,
            // before this coroutine resumes, so read it in the frame the reload ends and take the screenshot after: on a
            // busy machine a screenshot alone can take longer than that, and the read used to wait behind one.
            yield return Until(() => !p.Reloading, 2f);
            string loaded = Lamps();
            Capture("03_reload");
            Check(p.Ammo == p.Def.ammo, "reloaded to " + p.Ammo);
            Check(loading.Split(' ').Length == 2 && loading.Contains("Orange") && loaded == "White White",
                $"meter: Buck's two shells are two lamps over his head, filling as they go in ({loading}) and white once loaded ({loaded})");
            Check(p.SwitchTo(0), "return to rhino for the horn combo");

            // ---- 6 dodge with invulnerability
            yield return Wait(0.2f);
            float xd = p.Body.x; int hp0 = p.Hp;
            Check(p.StartDodge(new Vector2(-1, 0)), "dodge accepted");
            yield return Wait(0.1f);
            bool hurtInDodge = p.TakeHit(10, p.Body.x + 1, false);
            Capture("04_dodge");
            Check(!hurtInDodge && p.Hp == hp0, "invulnerable during the dodge (hit ignored)");
            yield return Until(() => p.State == PlayerState.Free, 1f);
            Check(xd - p.Body.x > 1.2f, $"dodge moved {xd - p.Body.x:0.00} units");

            // ---- 7 melee launch, juggle, knock-down, get-up (enemy reactions)
            // The launch-to-follow-up window is short. Rendering the editor proof frame must not
            // advance the combat clock by a variable fraction of the enemy's flight time.
            float priorCaptureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                yield return Wait(0.3f);
                p.Teleport(-4f, 1.0f, 1f);
                near.Teleport(p.Body.x + 1.0f, p.Body.depth);
                d.SnapCamera();
                int h7 = near.hitsTaken, m7 = p.MeleeCount;
                Check(p.Melee(), "melee accepted");
                // K mashed: two light bat swings chain into the third, the horn butt, which knocks down (the fourth, ComboChecks)
                float tCombo = Time.unscaledTime + 2f;
                bool launchedEarly = false;
                while (Time.unscaledTime < tCombo && !near.Airborne)
                {
                    p.Melee();
                    yield return null;
                }
                launchedEarly = p.MeleeCount - m7 < 3;
                Check(near.Airborne && !launchedEarly && near.hitsTaken - h7 >= 3,
                      $"two bat swings lead into the horn butt that knocks the enemy off its feet ({p.MeleeCount - m7} swings, {near.hitsTaken - h7} hits)");
                Check(p.View.clip && p.View.clip.id == "rhino-schoolbag-horn-butt", $"third hit plays the horn butt ({(p.View.clip ? p.View.clip.id : "none")})");
                int shotsBeforeJuggle = p.ShotsFired;
                bool sawDown = false, sawGetUp = false; int jug = 0;
                tEnd = Time.unscaledTime + 5f;
                while (Time.unscaledTime < tEnd && near && near.Alive)
                {
                    if (near.Airborne) p.TryAttack();
                    if (jug == 0 && near.juggle > 0) Capture("05_melee_launch");
                    jug = Mathf.Max(jug, near.juggle);
                    sawDown |= near.State == EnemyState.Down;
                    sawGetUp |= near.State == EnemyState.GetUp;
                    if (sawGetUp && near.State == EnemyState.Chase) break;
                    yield return null;
                }
                Check(jug >= 1, $"shots juggled the airborne enemy ({jug} juggle hits from {p.ShotsFired - shotsBeforeJuggle} follow-up shots)");
                Check(!near || !near.Alive || (sawDown && sawGetUp), near && near.Alive ? "enemy landed, lay down and got up again" : "enemy was defeated in the air");
            }
            finally { Time.captureDeltaTime = priorCaptureDelta; }

            // ---- 8 player hurt, knock-down, get-up, and a real enemy attack
            yield return Until(() => p.State == PlayerState.Free, 1f);
            yield return Wait(0.4f);
            int hp1 = p.Hp;
            Check(p.TakeHit(10, p.Body.x + 1, false) && p.State == PlayerState.Hurt && p.Hp == hp1 - 10, "light hit: hurt reaction, -10 HP");
            float whitest = 0f, faintest = 1f;
            for (int i = 0; i < 12; i++) { yield return null; whitest = Mathf.Max(whitest, p.View.flash); faintest = Mathf.Min(faintest, p.View.tint.a); }
            Check(whitest == 0f && faintest < .6f, $"a struck hero keeps its colours and blinks in and out, not white (flash {whitest:0.00}, faintest {faintest:0.00})");
            Check(!p.TakeHit(10, p.Body.x + 1, false), "1 s of invulnerability after being hurt");
            yield return Wait(1.2f);
            Check(p.TakeHit(10, p.Body.x + 1, true) && p.State == PlayerState.Down, "heavy hit knocks the player down");
            yield return Wait(0.75f);
            Capture("06_player_down");
            Check(!p.TakeHit(10, p.Body.x + 1, false), "invulnerable while down");
            yield return Until(() => p.State == PlayerState.Free, 3f);
            Check(p.State == PlayerState.Free, "player got up again");
            yield return Wait(0.5f);
            d.ClearEnemies();
            var attacker = d.SpawnEnemy(p.Body.x + 1.6f, p.Body.depth + 0.6f, 9000);
            int taken = p.HitsTaken;
            Enemy.AiPaused = false;
            bool sawWindup = false;
            tEnd = Time.unscaledTime + 8f;
            while (Time.unscaledTime < tEnd && p.HitsTaken == taken)
            {
                if (!sawWindup && attacker.State == EnemyState.Strike) { sawWindup = true; Capture("07_enemy_attack"); }
                yield return null;
            }
            Enemy.AiPaused = true;
            Check(p.HitsTaken > taken, "enemy walked up, lined up its depth and landed an attack");
            yield return Wait(1.2f);
            yield return Until(() => p.State == PlayerState.Free, 3f);
            p.Heal();

            // ---- 9 the other three characters
            for (int i = 1; i < CharacterDef.Roster.Count; i++)
            {
                var def = CharacterDef.Roster[i];
                d.ClearEnemies();
                yield return null;
                p.Teleport(-4f, 1.5f, 1f);
                yield return Wait(1.1f);
                Check(p.SwitchTo(i) && p.Def.id == def.id && p.View.weapon && p.View.weapon.id == def.weaponId,
                    $"switched to {def.id} with {def.weaponId}");
                yield return Wait(0.3f);
                Check(!p.WeaponVisible && p.View.clip && p.View.clip.id == (def.idleClipId ?? def.id + "-idle"), $"{def.id}: unarmed idle ({(p.View.clip ? p.View.clip.id : "none")})");
                var targets = new List<Enemy>();
                if (def.pellets > 1)
                {   // The shotgun fan widens in flight. Put the centre target behind its side lanes.
                    targets.Add(d.SpawnEnemy(p.Body.x + 6.1f, 1.5f, 9000));
                    targets.Add(d.SpawnEnemy(p.Body.x + 5.0f, 2.15f, 9000));
                    targets.Add(d.SpawnEnemy(p.Body.x + 5.0f, 0.85f, 9000));
                }
                else if (def.pierce > 1)
                {   // rifle: three in a row
                    targets.Add(d.SpawnEnemy(p.Body.x + 3f, 1.5f, 9000));
                    targets.Add(d.SpawnEnemy(p.Body.x + 4.6f, 1.5f, 9000));
                    targets.Add(d.SpawnEnemy(p.Body.x + 6.2f, 1.5f, 9000));
                }
                else targets.Add(d.SpawnEnemy(p.Body.x + 3.5f, 1.5f, 9000));
                d.SnapCamera();
                yield return Wait(0.2f);
                int shots = p.ShotsFired;
                p.TryAttack();
                yield return Until(() => p.ShotsFired > shots, 1f);
                var shotClip = p.View.clip;
                bool releasedBowPose = shotClip && shotClip.id == "giraffe-bow-leaf-shoot" && shotClip.HasBakedWeapon
                    && shotClip.projectileReleaseFrame > 0 && p.View.frame >= shotClip.projectileReleaseFrame
                    && p.View.transform.Find("Body").GetComponent<SpriteRenderer>().sprite == shotClip.body[p.View.frame];
                yield return Until(() => targets[0].hitsTaken > 0, 1.5f);
                Capture($"1{i}_{def.id}_fire");
                yield return Wait(0.5f);
                int hitCount = 0; foreach (var t in targets) if (!t || t.hitsTaken > 0) hitCount++;
                if (def.pellets > 1) Check(hitCount == 3, $"{def.id}: one shotgun blast hit enemies on {hitCount}/3 depth lines");
                else if (def.pierce > 1) Check(hitCount == 3, $"{def.id}: one rifle shot went through {hitCount}/3 enemies in a row");
                else Check(hitCount == 1, $"{def.id}: shot hit");
                if (def.Unlimited)
                {
                    Check(p.Ammo == -1 && !p.StartReload(), $"{def.id}: unlimited ({def.weaponName}), no reload");
                    if (def.id == "giraffe") Check(releasedBowPose, $"{def.id}: baked empty bow release pose ({shotClip?.id}, frame {p.View.frame})");
                    yield return Until(() => p.State == PlayerState.Free, 1f);
                }
                else
                {
                    yield return Until(() => p.State == PlayerState.Free, 1f);
                    guard = 0;
                    while (p.Ammo > 0 && guard++ < 400) { p.TryAttack(); yield return null; }
                    yield return Until(() => p.State == PlayerState.Free, 1f);
                    p.TryAttack();
                    Check(p.Reloading, $"{def.id}: magazine of {def.ammo} emptied, attack reloaded");
                    yield return Wait(0.5f);
                    Capture($"1{i}_{def.id}_reload");
                    yield return Until(() => !p.Reloading, 2.5f);
                    Check(p.Ammo == def.ammo, $"{def.id}: reloaded to {p.Ammo}");
                }
                // melee + jump shot poses for the picture record
                yield return Until(() => p.State == PlayerState.Free, 1.5f);
                p.Melee();
                yield return Wait(0.16f);
                Capture($"1{i}_{def.id}_melee");
                yield return Until(() => p.State == PlayerState.Free, 1.5f);
                p.Jump();
                yield return Until(() => p.Body.height > 1.2f, 1f);
                p.TryAttack();
                yield return null;
                Capture($"1{i}_{def.id}_air");
                yield return Until(() => p.State == PlayerState.Free, 2f);
            }

            // ---- 9b developer mode (editor / development builds only)
            yield return DevModeChecks();

            // ---- 9c shared combat systems (SYSTEMS.md): stats, triggers, statuses, currency, reagents, gauges, forms
            yield return SystemsChecks();

            // ---- 9c' the skill row's universal inputs: J+L, K+L, L at the jump's peak, held K, the passive, keys 1-3
            yield return UniversalInputChecks();

            // ---- 9c'' the same inputs pressed on a keyboard and a gamepad the Input System takes for real ones
            yield return DeviceInputChecks();

            // ---- 9d character kits: three starting skills each, used from the skills page (U + 1-0)
            yield return KitChecks();
            yield return ComboChecks();
            yield return AmmoChecks();
            yield return EvadeChecks();

            // ---- 9e the tough grunt, the legacy boss and the endless spawner
            yield return BossChecks();

            // ---- 10 real run
            yield return RealRun();

            // ---- 11 defeat (carrying currency and a treasure, for the soulslike checks below)
            yield return Until(() => !p.Invulnerable, 3f);
            var overclock = ItemCatalog.Find("overclock");
            RunState.Current.AddCurrency(90);
            RunState.Current.AddTreasure(overclock);
            int carried = RunState.Current.Currency;
            float deathX = p.Body.x, deathDepth = p.Body.depth;
            p.TakeHit(9999, p.Body.x + 1, false);
            Check(p.State == PlayerState.Dead, "defeat state on 0 HP");
            yield return Wait(1.0f);
            Capture("32_defeat");
            yield return SoulsChecks(carried, deathX, deathDepth, overclock);
            Finish("OK");
        }

        /// Line up at ordinary firing range, tap toward the target, and switch to melee when crowded.
        /// Bot clears both waves, then walks through the exit.
        IEnumerator RealRun()
        {
            d.ClearEnemies();
            yield return Until(() => p.State == PlayerState.Free, 2f);
            yield return Wait(1.1f);
            p.SwitchTo(0);
            p.Heal();
            p.Teleport(-6f, 1.2f, 1f);
            d.SnapCamera();
            Enemy.AiPaused = false;
            d.AutoWaves = true;
            d.SpawnWave(1);
            float started = Time.unscaledTime, nextSwitch = started + 9f;
            int heals = 0, shotIdx = 0, nudges = 0, stalls = 0; bool shot2 = false; float wave2At = -1f, nextNudge = 0f;
            var used = new HashSet<string> { p.Def.id };
            float[] shotTimes = { 3.5f };
            float hurtAt = started; int left = -1;   // when the enemies last lost health, and how much they had
            while (!d.Cleared && Time.unscaledTime - started < 170f && p.IsAlive)
            {
                Bot();
                float t = Time.unscaledTime - started;
                if (shotIdx < shotTimes.Length && t > shotTimes[shotIdx]) { shotIdx++; Capture("20_fight_wave1"); }
                if (d.Wave == 2 && wave2At < 0) wave2At = t;
                if (wave2At > 0 && !shot2 && t > wave2At + 4f) { shot2 = true; Capture("21_fight_wave2"); }
                if (Time.unscaledTime > nextSwitch && p.State == PlayerState.Free)
                {
                    if (p.SwitchTo((p.CharIndex + 1) % CharacterDef.Roster.Count)) { nextSwitch = Time.unscaledTime + 9f; used.Add(p.Def.id); }
                }
                if (p.Hp < 30) { p.Heal(); heals++; }
                // the last one or two stragglers (stuck behind a prop, or kiting at the edge where the simple bot never
                // reaches them) are what made this check flaky: late on, the bot is put next to the nearest every 6 s.
                // The check is about waves, AI and the exit, not the bot's pathing.
                if (t > StragglerAfter && d.EnemiesAlive is > 0 and <= 2 && Time.unscaledTime >= nextNudge && p.State == PlayerState.Free)
                {
                    nextNudge = Time.unscaledTime + 6f;
                    Enemy closest = null;
                    foreach (var e in Enemy.AttackTargets)
                        if (e && e.Alive && (!closest || Mathf.Abs(e.X - p.X) < Mathf.Abs(closest.X - p.X))) closest = e;
                    if (closest) { p.Teleport(closest.X - 1.4f * Mathf.Sign(closest.X - p.X + .01f), closest.Depth, Mathf.Sign(closest.X - p.X + .01f)); nudges++; }
                }
                // A fight that hurts nobody. The simple bot can lock itself into its own swings (it once shot at the wall with its
                // back to the last grunt until the time ran out) and is then never Free above, neither to change heroes nor to
                // be put elsewhere. After StallAfter seconds without a wound it is taken out of it, whoever is left.
                int now = 0;
                foreach (var e in Enemy.All) if (e && e.Alive) now += e.hp;
                if (now != left) { left = now; hurtAt = Time.unscaledTime; }
                else if (now > 0 && Time.unscaledTime - hurtAt > StallAfter) { hurtAt = Time.unscaledTime; stalls++; BreakStall(); }
                yield return null;
            }
            p.CancelRangedInput(); p.autoMove = Vector2.zero;
            float clearTime = Time.unscaledTime - started;
            Check(d.Cleared, $"bot cleared both waves in {clearTime:0} s (enemies left {d.EnemiesAlive}, characters used: {string.Join("/", used)}, hits taken {p.HitsTaken}, test heals {heals}, put next to a straggler {nudges}×, out of a fight that hurt nobody {stalls}×)");
            yield return Wait(0.6f);
            Capture("30_cleared_exit_open");
            p.autoMove = new Vector2(1, 0);
            yield return Until(() => d.Completed, 25f);
            p.autoMove = Vector2.zero;
            Check(d.Completed, "walked through the exit: level complete");
            yield return Wait(0.5f);
            Capture("31_level_complete");
        }

        /// Out of the swing, at throwing distance from the nearest enemy on the side with more floor.
        void BreakStall()
        {
            Enemy closest = null;
            foreach (var e in Enemy.All)
                if (e && e.Alive && (!closest || Mathf.Abs(e.X - p.X) < Mathf.Abs(closest.X - p.X))) closest = e;
            if (!closest) return;
            log.AppendLine($"     no wound for {StallAfter:0} s: {p.Def.id} {p.State} at {p.X:0.0},{p.Depth:0.0}, {closest.clipPrefix} {closest.State} at " +
                $"{closest.X:0.0},{closest.Depth:0.0} with {closest.hp} of {closest.maxHp}, floor {LevelDirector.PlayerMinX:0.0} to {LevelDirector.PlayerMaxX:0.0}");
            float side = closest.X < (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f ? 1f : -1f;
            p.CancelRangedInput();
            p.Teleport(closest.X + 3f * side, closest.Depth, -side);
        }

        void Bot()
        {
            p.autoMove = Vector2.zero;
            Enemy best = null; float bestD = 1e9f;
            foreach (var e in Enemy.All)
            {
                if (!e.Alive) continue;
                float s = Mathf.Abs(e.X - p.Body.x) + Mathf.Abs(e.Depth - p.Body.depth) * 2f;
                if (s < bestD) { bestD = s; best = e; }
            }
            if (!best || (p.State != PlayerState.Free && p.State != PlayerState.Attack)) return;
            float dx = best.X - p.Body.x, dd = best.Depth - p.Body.depth;
            bool grounded = best.State == EnemyState.Down || best.State == EnemyState.GetUp;
            if (Mathf.Abs(dx) < 1.5f && Mathf.Abs(dd) < 0.45f && !grounded && p.State == PlayerState.Free)
            {
                p.Face(dx);
                if (p.Melee()) return;
            }
            Vector2 m = Vector2.zero;
            if (Mathf.Abs(dd) > 0.2f) m.y = Mathf.Sign(dd);
            bool walled = p.Body.x < LevelDirector.PlayerMinX + 0.6f || p.Body.x > LevelDirector.PlayerMaxX - 0.6f;
            // Too close: back off, and well clear before it shoots again. With one limit for both it stood right on it: a press
            // from one side of the limit went off after the step back had turned it round, and it shot at the wall for good.
            if (walled || Mathf.Abs(dx) > 2.6f) botBacksOff = false;
            else if (Mathf.Abs(dx) < 1.8f) botBacksOff = true;
            if (botBacksOff) { m.x = -Mathf.Sign(dx); p.CancelRangedInput(); }
            else if (Mathf.Abs(dx) > 6.5f) m.x = Mathf.Sign(dx);
            if (m == Vector2.zero || (!botBacksOff && Mathf.Abs(dd) <= 0.25f && Mathf.Abs(dx) >= 1.8f && Mathf.Abs(dx) <= 6.5f))
            {
                if (p.State == PlayerState.Free) p.Face(dx);
                if (Mathf.Sign(dx) == p.Facing) { TapWhenDue(ref nextBotTap); return; }
            }
            p.autoMove = m;
        }

        /// 打铁花 (0.2.0 M3): J swings the bat and knocks a fan of iron sparks off a ball from the schoolbag.
        IEnumerator SchoolbagThrowChecks()
        {
            var fixtures = new GameObject("SchoolbagThrowTargets");
            fixtures.transform.SetParent(d.transform, false);
            var dummy = CampTrainingDummy.Spawn(fixtures.transform, "试投木桩", p.X + 3.5f, p.Depth).GetComponent<Enemy>();
            var existing = new HashSet<Shot>(FindObjectsByType<Shot>());
            int shots = p.ShotsFired, releases = 0, releaseFrame = -1, sparksBefore = RhinoBatSpark.Alive, newSparks = 0;
            float muzzleAhead = -1f;
            void ObserveRelease(AttackEvent attack)
            {
                if (!ReferenceEquals(attack.attacker, p) || attack.source != DamageSource.Weapon) return;
                releases++;
                releaseFrame = p.View.frame;
                newSparks = RhinoBatSpark.Alive - sparksBefore;
                muzzleAhead = (p.LastGroundMuzzle.x - p.X) * p.Facing;
            }
            CombatEvents.Attacked += ObserveRelease;
            try
            {
                p.ResetBatSwings();
                Check(p.TryAttack(), "Rhino starts a single bat swing");
                var clip = p.View.clip;
                Check(clip && clip.id == "rhino-schoolbag-bat-sweep" && clip.projectileReleaseFrame == 5 && p.View.frame == 0,
                    $"the first swing of 打铁花 is the low sweep with its hit at pose six ({(clip ? clip.id : "none")})");
                Check(p.ShotsFired == shots && releases == 0 && Shot.Alive == existing.Count && RhinoBatSpark.Alive == sparksBefore,
                    "starting the swing creates no sparks");
                yield return Until(() => p.State == PlayerState.Free, 1.5f);
                yield return Until(() => dummy.hitsTaken > 0, 1f);
                Check(releaseFrame == 5 && releases == 1 && newSparks == RhinoBatSpark.Sparks && p.ShotsFired == shots + 1
                      && Shot.Alive == existing.Count && muzzleAhead > .3f && muzzleAhead < 1.4f,
                    $"one fan of iron sparks leaves the bat on pose six (pose {releaseFrame + 1}, {releases} releases, {newSparks} sparks, bat {muzzleAhead:0.00} ahead)");
                Check(dummy.hitsTaken > 0 && p.Ammo == -1 && !p.Reloading, "the sparks strike a wooden camp dummy with unlimited ammo");
            }
            finally
            {
                CombatEvents.Attacked -= ObserveRelease;
                Destroy(fixtures);
            }
        }

        IEnumerator DevModeChecks()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var dm = DevMode.Instance;
            Check(dm, "dev: developer mode is running");
            if (!dm) yield break;
            d.ClearEnemies();
            Enemy.AiPaused = true;
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(0);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.Heal();
            p.Teleport(4f, 1.2f, 1f);
            d.SnapCamera();
            yield return Wait(0.3f);

            // god mode
            Dev.God = true;
            int hpG = p.Hp;
            bool took = p.TakeHit(20, p.Body.x + 1, false);
            Check(!took && p.Hp == hpG, "dev: god mode ignores damage");
            Dev.God = false;

            // Exercise the cheat on a finite magazine; Rhino's schoolbag is unlimited on its own.
            Check(p.SwitchTo(1), "dev: switch to Buck to test the infinite magazine override");
            p.SetAmmo(p.Def.ammo);
            Dev.InfiniteAmmo = true;
            int a0 = p.Ammo, f0 = p.ShotsFired, guardA = 0;
            while (p.ShotsFired - f0 < p.Def.ammo + 2 && guardA++ < 400) { p.TryAttack(); yield return null; }
            Check(p.ShotsFired - f0 >= p.Def.ammo + 2 && p.Ammo == a0 && !p.Reloading,
                  $"dev: infinite ammo, {p.ShotsFired - f0} shots and still {p.Ammo}/{p.Def.ammo}");
            Dev.InfiniteAmmo = false;
            yield return Until(() => p.State == PlayerState.Free, 2f);
            Check(p.SwitchTo(0), "dev: return to Rhino before the live tuning checks");

            // live tuning + save / load round trip (to a temp file, never the real tuning.json)
            float fiDefault = CharacterDef.Roster[0].fireInterval, fiTuned = fiDefault + .15f;
            Check(Tuning.Set("rhino.fireInterval", fiTuned) && Mathf.Approximately(p.Def.fireInterval, fiTuned), "dev: tuning changes the live character value");
            string tmp = Path.Combine(Application.temporaryCachePath, "tuning-test.json");
            Tuning.SaveTo(tmp);
            string saved = File.ReadAllText(tmp);
            Tuning.ResetToDefaults();
            Check(Mathf.Approximately(p.Def.fireInterval, fiDefault), $"dev: reset to default ({fiDefault})");
            Tuning.LoadFrom(tmp);
            Check(Mathf.Approximately(p.Def.fireInterval, fiTuned) && saved.Contains("rhino.fireInterval") && !saved.Contains("zebra"),
                  "dev: save/load round trip keeps only the changed value");
            Tuning.ResetToDefaults();
            Check(Tuning.All.Count > 60, $"dev: {Tuning.All.Count} tunable values registered");

            // a global feel value takes effect: one air shot per jump
            Tuning.Set("air.max", 1);
            p.SetAmmo(p.Def.ammo);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            Check(p.Jump(), "dev: jump started with the live tuning applied");
            yield return TapUntil(() => p.State != PlayerState.Air, 3f);
            Check(p.AirShotsThisJump == 1, $"dev: tuned 'air shots per jump' = 1 took effect ({p.AirShotsThisJump})");
            Tuning.ResetToDefaults();
            yield return Until(() => p.State == PlayerState.Free, 2f);

            // spawning
            int n0 = Enemy.All.Count;
            var spawned = dm.SpawnAhead();
            Check(spawned && Enemy.All.Count == n0 + 1 && spawned.X > p.Body.x && Mathf.Abs(spawned.Depth - p.Body.depth) < 0.01f,
                  "dev: spawned one blob ahead of the player on its depth line");
            dm.SpawnGroup();
            Check(Enemy.All.Count == n0 + 4, $"dev: spawned a group of 3 ({Enemy.All.Count - n0} total)");

            // hit boxes overlay, with real enemy attacks going on (god mode keeps the test player standing)
            Dev.ShowHitboxes = true; Dev.God = true; Enemy.AiPaused = false;
            float tA = Time.unscaledTime + 4f; bool sawAttackBox = false;
            while (Time.unscaledTime < tA && !sawAttackBox)
            {
                yield return null;
                foreach (var e in Enemy.All) if (e.State == EnemyState.Windup || e.State == EnemyState.Strike) sawAttackBox = true;
            }
            yield return null;
            Capture("40_dev_hitboxes");
            Check(dm.overlay.ActiveCount > 20, $"dev: hit-box overlay drawn ({dm.overlay.ActiveCount} pieces)");
            Check(sawAttackBox, "dev: an enemy attack box appeared");
            p.Jump();
            yield return Until(() => p.Body.height > 1.2f, 1f);
            Capture("41_dev_air_aim");
            Enemy.AiPaused = true;
            yield return Until(() => p.State == PlayerState.Free, 2f);
            DevMode.KillAll();
            yield return Wait(0.2f);
            Check(d.EnemiesAlive == 0, "dev: clear all enemies");
            Dev.ShowHitboxes = false; Dev.God = false;

            // slow motion; ordinary hits never freeze or blur, big moments blur the edges
            DevMode.SetSpeed(0.25f);
            yield return null;
            Check(Mathf.Approximately(Time.timeScale, 0.25f), $"dev: slow motion 0.25x (timeScale {Time.timeScale})");
            int blurs = GameFeel.Blurs;
            var plain = d.SpawnEnemy(p.Body.x + 3f, p.Body.depth);
            plain.TakeHit(new HitInfo { damage = 5, type = HitType.Light, dirX = 1, knock = 2, point = plain.Center });
            yield return null;
            Check(Mathf.Approximately(Time.timeScale, 0.25f) && GameFeel.Blurs == blurs && GameFeel.BlurWeight <= 0f,
                  $"dev: an ordinary hit neither freezes the game nor blurs it (timeScale {Time.timeScale})");
            GameFeel.Blur(0.2f);
            yield return null;
            Check(GameFeel.Blurs == blurs + 1 && GameFeel.BlurWeight > 0.1f, $"dev: a big moment blurs the edges (blur {GameFeel.BlurWeight:0.00})");
            Capture("45_hit_blur");
            yield return Wait(0.5f);
            Check(GameFeel.BlurWeight <= 0f, "dev: the hit blur clears");
            d.ClearEnemies();
            DevMode.SetSpeed(1f);

            // pause + single frame step
            DevMode.SetPaused(true);
            yield return null; yield return null;
            float t0 = Time.time;
            yield return null; yield return null; yield return null;
            Check(Time.time == t0, "dev: paused, game time stands still");
            DevMode.StepFrame();
            for (int i = 0; i < 4; i++) yield return null;
            Check(Mathf.Abs(Time.time - t0 - 1f / 60f) < 0.002f, $"dev: one step advanced {(Time.time - t0) * 1000f:0.0} ms (one 60 fps frame)");
            DevMode.SetPaused(false);
            yield return null;
            Check(Mathf.Approximately(Time.timeScale, 1f), "dev: unpaused at normal speed");
            // panel window: the game serves the page and the API on 127.0.0.1
            Check(DevServer.Running && DevServer.Url != null, $"dev: panel server running at {DevServer.Url}");
            string page = null, state = null, tune = null, act = null;
            var http = System.Threading.Tasks.Task.Run(() =>
            {
                using (var wc = new System.Net.WebClient { Encoding = System.Text.Encoding.UTF8 })
                {
                    page = wc.DownloadString(DevServer.Url);
                    state = wc.DownloadString(DevServer.Url + "api/state");
                    tune = wc.DownloadString(DevServer.Url + "api/tuning");
                    act = wc.DownloadString(DevServer.Url + "api/do?a=god");
                }
            });
            float until = Time.unscaledTime + 8f;
            while (!http.IsCompleted && Time.unscaledTime < until) yield return null;
            Check(page != null && page.Contains("开发者面板"), $"dev: the panel page is served ({page?.Length ?? 0} bytes)");
            Check(state != null && state.Contains("\"player\"") && state.Contains(p.Def.displayName), "dev: /api/state reports the live player");
            Check(tune != null && tune.Contains("\"groups\"") && tune.Contains("rhino.fireInterval"), "dev: /api/tuning lists the tunable values");
            Check(act != null && act.Contains("\"ok\":true") && Dev.God, "dev: /api/do?a=god switched god mode on from the panel window");
            Dev.ResetAll();
            Tuning.ResetToDefaults();
#else
            yield break;
#endif
        }

        class CountEffect : IEffect
        {
            public int n;
            public void Run(in TriggerContext c) { n++; }
            public string Describe() => "count";
        }

        static bool Near(float a, float b, float eps = 0.001f) => Mathf.Abs(a - b) <= eps;

        /// Average flight angle of the shots in the air (a scatter volley fans out around the aim).
        IEnumerator SystemsChecks()
        {
            d.ClearEnemies();
            Enemy.AiPaused = true;
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(0);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.Heal();
            p.SetAmmo(p.Def.ammo);
            p.Teleport(2f, 1.2f, 1f);
            d.SnapCamera();
            yield return Wait(0.3f);
            p.Forms.Exit();   // the rhino's chamber kit is tested later; the generic checks start with no form
            var run = RunState.Current;
            Check(run != null, "sys: a run state exists for this level");
            if (run == null) yield break;
            run.ClearTreasures();

            // ---- stats: (base + flat) x (1 + sum of percents) x product of multipliers, removable by source
            var sb = new StatBlock(); object s1 = new object(), s2 = new object();
            sb.Add(StatMod.Flat(Stat.Damage, 0.5f), s1); sb.Add(StatMod.Pct(Stat.Damage, 0.2f), s1);
            sb.Add(StatMod.Pct(Stat.Damage, 0.3f), s2); sb.Add(StatMod.Mul(Stat.Damage, 2f), s2);
            Check(Near(sb.Get(Stat.Damage), 4.5f), $"sys: stat math (1+0.5) x (1+0.5) x 2 = {sb.Get(Stat.Damage):0.###}");
            sb.RemoveSource(s2);
            Check(Near(sb.Get(Stat.Damage), 1.8f), $"sys: removing a source removes its modifiers ({sb.Get(Stat.Damage):0.###})");

            // ---- a stat treasure changes the real weapon
            float fi0 = p.FireInterval;
            run.AddTreasure(ItemCatalog.Find("overclock"));
            Check(Near(p.FireInterval, fi0 / 1.2f), $"sys: +20% attack speed treasure: fire interval {fi0:0.###} -> {p.FireInterval:0.###}");
            run.ClearTreasures();
            Check(Near(p.FireInterval, fi0), "sys: clearing treasures restores the weapon");

            // ---- trigger rules on synthetic hits: internal cooldown, proc coefficient, zero coefficient, other owners
            var target = d.SpawnEnemy(p.Body.x + 3f, p.Body.depth, 99999);
            yield return null;
            var count = new CountEffect();
            using (var ts = new TriggerSet(p, 7))
            {
                ts.Add(new TriggerDef { on = TriggerOn.Hit, chance = 1f, cooldown = 0.3f, effects = new IEffect[] { count } }, this);
                for (int i = 0; i < 10; i++) CombatEvents.RaiseHit(new HitEvent { attacker = p, owner = p, target = target, procCoef = 1f, source = DamageSource.Weapon });
                Check(count.n == 1, $"sys: internal cooldown 0.3 s: 10 hits in one frame fired {count.n} time(s)");
            }
            count.n = 0;
            using (var ts = new TriggerSet(p, 11))
            {
                ts.Add(new TriggerDef { on = TriggerOn.Hit, chance = 0.5f, effects = new IEffect[] { count } }, this);
                for (int i = 0; i < 2000; i++) CombatEvents.RaiseHit(new HitEvent { attacker = p, owner = p, target = target, procCoef = 0.6f, source = DamageSource.Summon });
                Check(count.n > 520 && count.n < 680, $"sys: summon proc coefficient 0.6 x 50% chance: {count.n}/2000 (expect about 600)");
                int before = count.n;
                for (int i = 0; i < 200; i++) CombatEvents.RaiseHit(new HitEvent { attacker = null, owner = p, target = target, procCoef = 0f, source = DamageSource.Status });
                Check(count.n == before, "sys: status damage (coefficient 0) never triggers items");
                for (int i = 0; i < 200; i++) CombatEvents.RaiseHit(new HitEvent { attacker = target, owner = target, target = p, procCoef = 1f, source = DamageSource.Enemy });
                Check(count.n == before, "sys: other owners' hits do not trigger the player's items");
            }

            // ---- a real trigger treasure on real shots: armor break raises the damage the enemy takes
            run.AddTreasure(ItemCatalog.Find("armor-nail"));
            int h0 = target.hitsTaken;
            yield return TapUntil(() => target.Status.Has(StatusDef.ArmorBreak), 4f);
            int ab = target.Status.Stacks(StatusDef.ArmorBreak);
            Check(ab >= 1 && target.Stats.Get(Stat.DamageTaken) > 1.01f,
                  $"sys: armor-break treasure: {ab} stack(s) after {target.hitsTaken - h0} hits, enemy takes x{target.Stats.Get(Stat.DamageTaken):0.00} damage");
            run.ClearTreasures();
            target.Status.ClearAll();
            yield return Until(() => p.State == PlayerState.Free, 2f);
            yield return Until(() => RhinoBatSpark.Alive == 0, 2f);   // 打铁花's sparks still in the air would land on the target

            // ---- statuses: burn ticks, ticks never proc, chill freezes, shock detonates
            count.n = 0;
            using (var ts = new TriggerSet(p, 3))
            {
                ts.Add(new TriggerDef { on = TriggerOn.Hit, chance = 1f, effects = new IEffect[] { count } }, this);
                int hpB = target.hp;
                target.Status.Apply(StatusDef.Burn, 3, p);
                yield return Wait(1.2f);
                Check(target.hp < hpB, $"sys: 3 burn stacks ticked {hpB - target.hp} damage in 1.2 s");
                Check(count.n == 0, "sys: burn ticks did not trigger item effects");
            }
            target.Status.ClearAll();
            Enemy.AiPaused = false;
            target.Status.Apply(StatusDef.Chill, 5, p);
            Check(target.Frozen && target.Status.Freezes >= 1, "sys: 5 chill stacks freeze the enemy");
            float fx0 = target.X;
            p.Teleport(target.X - 2.5f, target.Depth, 1f);
            yield return Wait(0.5f);
            Check(Mathf.Abs(target.X - fx0) < 0.01f && target.State == EnemyState.Chase, "sys: a frozen enemy does not move or attack");
            yield return Until(() => !target.Frozen, 2.5f);
            Check(!target.Frozen, "sys: the freeze wears off");
            Enemy.AiPaused = true;
            int hpS = target.hp, det0 = target.Status.Detonations;
            target.Status.Apply(StatusDef.Shock, 5, p);
            Check(target.Status.Detonations == det0 + 1 && target.hp < hpS && !target.Status.Has(StatusDef.Shock),
                  $"sys: 5 shock stacks detonate ({hpS - target.hp} damage) and clear");
            target.Status.Apply(StatusDef.ArmorBreak, 5, p);
            Check(Near(target.Stats.Get(Stat.DamageTaken), 1.4f), $"sys: 5 armor-break stacks: enemy takes x{target.Stats.Get(Stat.DamageTaken):0.00}");
            target.Status.ClearAll();
            Check(Near(target.Stats.Get(Stat.DamageTaken), 1f), "sys: statuses removed, stats back to normal");

            // ---- currency: a kill pays the bounty
            d.ClearEnemies();
            yield return null;
            p.Teleport(2f, 1.2f, 1f);
            var weak = d.SpawnEnemy(p.Body.x + 2.5f, p.Body.depth, 20);
            int cur0 = run.Currency;
            p.SetAmmo(p.Def.ammo);
            yield return TapUntil(() => !weak.Alive, 3f);
            Check(!weak.Alive && run.Currency == cur0 + weak.bounty, $"sys: kill paid {run.Currency - cur0} 经费 (bounty {weak.bounty})");
            yield return Until(() => p.State == PlayerState.Free, 2f);

            // ---- reagents
            p.Heal();
            yield return Wait(1.1f);   // let any hurt invulnerability end
            p.TakeHit(40, p.Body.x + 1f, false);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            int hpR = p.Hp;
            var heal = ItemCatalog.Find("heal-vial");
            Check(run.AddReagent(heal) && run.ReagentCount(heal) == 1, "sys: picked up a healing reagent");
            Check(p.UseReagent() && p.Hp > hpR && run.ReagentCount(heal) == 0, $"sys: healing reagent used: {hpR} -> {p.Hp} HP, slot emptied");
            var fury = ItemCatalog.Find("fury-vial");
            run.AddReagent(fury);
            p.UseReagent();
            Check(Near(p.Stats.Get(Stat.Damage), 1.25f) && p.Status.Has(StatusDef.Fury), $"sys: fury reagent: damage x{p.Stats.Get(Stat.Damage):0.00}");
            p.Status.ClearAll();
            for (int i = 0; i < 5; i++) run.AddReagent(ItemCatalog.Find("frost-vial"));
            Check(run.ReagentCount(ItemCatalog.Find("frost-vial")) == 3, "sys: a reagent slot holds at most 3");
            var near1 = d.SpawnEnemy(p.Body.x + 2f, p.Body.depth, 9000);
            var far1 = d.SpawnEnemy(p.Body.x + 9f, p.Body.depth, 9000);
            yield return null;
            p.UseReagent();
            Check(near1.Frozen && !far1.Frozen, "sys: frost reagent freezes nearby enemies only");
            for (int i = 0; i < RunState.ReagentSlots; i++) while (run.UseReagent(i)) { }
            Check(run.ReagentTotal == 0, "sys: all reagent slots used up");

            // ---- fixed slots (keys 1-0): an item keeps its slot when an earlier slot runs out
            run.AddReagent(heal); run.AddReagent(fury);
            Check(run.Reagents[0].def == heal && run.Reagents[1].def == fury, "sys: reagents go into slots 1 and 2");
            run.UseReagent(0);
            Check(run.Reagents[0].def == null && run.Reagents[1].def == fury, "sys: slot 1 emptied, the reagent in slot 2 stays in slot 2");
            Check(!run.UseReagent(0), "sys: an empty slot does nothing");
            run.UseReagent(1);
            p.Status.ClearAll();

            // ---- keys: K is melee, U/I/O turn the action page, 1-0 use the slot on that page
            yield return Until(() => p.State == PlayerState.Free, 2f);
            yield return Wait(0.3f);
            int meleeBefore = p.MeleeCount;
            p.autoMeleePress = true;
            yield return null; yield return null;
            Check(p.State == PlayerState.Melee && p.MeleeCount == meleeBefore + 1, $"sys: K does the close-range move (state {p.State})");
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.autoPage = PlayerController.PageConsumables; yield return null;
            Check(p.Page == PlayerController.PageConsumables, "sys: I turns to the consumables page");
            p.autoPage = PlayerController.PageEquipment; yield return null;
            Check(p.Page == PlayerController.PageEquipment, "sys: O turns to the equipment page");
            p.autoPage = PlayerController.PageSkills; yield return null;
            Check(p.Page == PlayerController.PageSkills, "sys: U turns back to the skills page");
            yield return Wait(0.2f);
            var sk0 = p.CampSkillBar != null ? p.CampSkillBar.At(0)?.skill : p.Skills?[0];
            int uses0 = sk0 != null ? sk0.Uses : 0;
            if (sk0 != null) sk0.ReadyAt = 0f;
            p.autoSlot = 0; yield return null; yield return Until(() => sk0 != null && sk0.Uses > uses0, 1.5f);
            Check(sk0 != null && sk0.Uses == uses0 + 1, $"sys: on the skills page key 1 uses the first skill ({sk0?.name})");
            string said = null; System.Action<string> listen = m => said = m;
            p.Notice += listen;
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.autoSlot = 0; yield return null; yield return null;
            p.Notice -= listen;
            Check(sk0 != null && sk0.Uses == uses0 + 1 && said != null, $"sys: pressing it again during the cool-down says why ({said})");
            yield return Until(() => p.State == PlayerState.Free, 2f);

            // ---- L: back-hop, with one airborne attack per hop
            yield return Wait(0.3f);
            p.Teleport(10f, 1.2f, 1f);
            p.SetAmmo(p.Def.ammo);
            float bx = p.Body.x;
            int hops = p.BackHops;
            p.autoBackHopPress = true;
            yield return null; yield return null;
            Check(p.BackHops == hops + 1 && p.State == PlayerState.Air && p.Facing > 0, $"sys: L back-hop: airborne, still facing right (state {p.State})");
            yield return Until(() => p.Body.height > 0.15f, 0.4f);
            // on the skill row a back-hop carries no ranged shot (the hop-and-shoot is the learned J+L, the lead 2026-12-11)
            Check(!p.TryAttack(), "sys: no air shot during the back-hop on the skill row");
            Check(p.Melee(), "sys: the back-hop can still open with melee");
            yield return Until(() => p.State != PlayerState.Air, 3f);
            Check(p.Body.x < bx - 1.0f && p.Facing > 0, $"sys: the back-hop moved {bx - p.Body.x:0.00} units backwards and kept the facing");
            yield return Until(() => p.State == PlayerState.Free, 2f);
            Check(p.BackHop() && p.Melee(), "sys: the next back-hop can open with melee");
            Check(!p.TryAttack() && !p.Melee(), "sys: melee spends this back-hop's attack opportunity");
            yield return Until(() => p.State == PlayerState.Free, 2f);
            // two hops from x 10 end where the 老爷车 called above still stands since the hop got shorter (12-17), and on
            // the car L and K do nothing: carry on from where the longer hops used to end
            p.Teleport(3.66f, 1.2f, 1f);
            yield return null;
            Check(!RhinoMachines.StandsOnVehicle(p), "sys: off the 老爷车 for the melee and dodge checks");
            var dummy = d.SpawnEnemy(p.X + 0.8f, p.Depth, 9000);
            Check(p.Melee() && !p.BackHop(), "sys: back-hop cannot skip melee wind-up");
            int swings = p.MeleeCount;
            p.autoMeleePress = true;
            yield return Until(() => dummy.hitsTaken > 0, 1f);
            p.autoBackHopPress = true;
            yield return null; yield return null;
            Check(p.State == PlayerState.Air && p.MeleeCount == swings, $"sys: back-hop cancels melee recovery before the buffered combo (state {p.State}, swings +{p.MeleeCount - swings})");
            yield return Until(() => p.State == PlayerState.Free, 2f);
            // direction + L: dodge (a roll), not the back-hop
            yield return Wait(0.2f);
            hops = p.BackHops;
            p.autoMove = new Vector2(1, 0); yield return null;
            var stateBefore = p.State;
            p.autoBackHopPress = true; yield return null;
            var pressed = p.State;
            yield return null;
            p.autoMove = Vector2.zero;
            Check(p.State == PlayerState.Dodge && p.BackHops == hops, $"sys: direction + L dodges instead of back-hopping (state {stateBefore} -> {pressed} -> {p.State}, hops +{p.BackHops - hops})");
            yield return Until(() => p.State == PlayerState.Free, 2f);

            // ---- gauge -> forms (rage-style bar: frenzy at 50, a super-armor form at 100)
            var frenzy = new FormDef { id = "t-frenzy", name = "狂热", switchCooldown = 0f, switchStagger = 0f,
                                       mods = new[] { StatMod.Pct(Stat.AttackSpeed, 0.3f), StatMod.Pct(Stat.DamageTaken, 0.2f) } };
            var armored = new FormDef { id = "t-armored", name = "霸体", switchCooldown = 0f, switchStagger = 0f, flags = ActorFlag.SuperArmor | ActorFlag.NoDodge,
                                      mods = new[] { StatMod.Pct(Stat.DamageTaken, -0.4f), StatMod.Pct(Stat.MoveSpeed, -0.3f) } };
            var rage = p.AddGauge(new Gauge("rage", 100f, 50f, 100f) { decayPerSecond = 20f, decayDelay = 1f });
            System.Action<Gauge, int, int> onLevel = (g, o, n) => p.Forms.TryEnter(n == 0 ? null : n == 1 ? frenzy : armored, true);
            rage.LevelChanged += onLevel;
            yield return Wait(1.1f);   // let the hurt invulnerability from the reagent test end before building rage
            float fiBase = p.FireInterval;
            rage.Add(60f);
            Check(p.Forms.Current == frenzy && Near(p.FireInterval, fiBase / 1.3f), $"sys: rage 60 -> frenzy, fire interval {fiBase:0.###} -> {p.FireInterval:0.###}");
            rage.Add(50f);
            Check(p.Forms.Current == armored && p.Stats.Has(ActorFlag.SuperArmor) && !p.StartDodge(Vector2.left), "sys: rage 100 -> armored form: super armor, no dodge");
            int hpV = p.Hp;
            p.TakeHit(5, p.Body.x + 1f, false);
            Check(p.Hp < hpV && p.State == PlayerState.Free, $"sys: super armor: took damage ({hpV} -> {p.Hp}) without being interrupted (state {p.State})");
            yield return Wait(1.6f);   // decay after 1 s pause, 20 per second
            Check(rage.Value < 100f && p.Forms.Current == frenzy, $"sys: rage decays ({rage.Value:0}) and drops back to frenzy");
            rage.Set(0f);
            Check(p.Forms.Current == null && Near(p.Stats.Get(Stat.AttackSpeed), 1f) && !p.Stats.Has(ActorFlag.SuperArmor), "sys: rage 0 -> no form, stats restored");
            rage.LevelChanged -= onLevel;
            p.RemoveGauge("rage");

            // ---- manual form switch (rhino chambers): bullet attribute + switch cost
            yield return Wait(1.1f);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            var fireChamber = new FormDef { id = "t-fire", name = "火焰弹膛", switchCooldown = 1.5f, switchStagger = 0.2f,
                                            bulletElement = Element.Fire, bulletStatus = StatusDef.Burn };
            var iceChamber = new FormDef { id = "t-ice", name = "冰霜弹膛", switchCooldown = 1.5f, switchStagger = 0.2f,
                                           bulletElement = Element.Ice, bulletStatus = StatusDef.Chill };
            Check(p.SwitchForm(fireChamber) && p.State == PlayerState.Hurt, "sys: switching chamber staggers briefly");
            Check(!p.SwitchForm(iceChamber), "sys: switching again right away is refused (cool-down)");
            yield return Until(() => p.State == PlayerState.Free, 1f);
            near1.Teleport(p.Body.x + 3f, p.Body.depth);
            near1.Status.ClearAll();
            yield return null;
            int hb = near1.hitsTaken;
            p.SetAmmo(p.Def.ammo);
            yield return TapUntil(() => near1.hitsTaken > hb, 2f);
            Check(near1.Status.Has(StatusDef.Burn), "sys: fire chamber bullets set the target burning");
            yield return Wait(1.6f);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            Check(p.SwitchForm(iceChamber), "sys: switching is allowed again after the cool-down");
            yield return Until(() => p.State == PlayerState.Free, 1f);
            p.Forms.Exit();
            Check(p.Forms.Current == null, "sys: back to no form");

            run.ClearTreasures();
            p.Status.ClearAll();
            p.Heal();
            d.ClearEnemies();
            yield return null;
        }

        /// Death in the legacy room: the room really reloads, the carried 经费 and the treasures stay (no camp to return to).
        /// Returning to camp (campaign defeat, co-op wipe) clears the 经费; nothing is dropped on the floor any more.
        IEnumerator SoulsChecks(int carried, float deathX, float deathDepth, ItemDef treasure)
        {
            var data = RunData.Current;
            Check(data != null && data.Currency == carried && data.Dropped == null,
                  $"funding: a legacy-room death keeps the {carried} 经费 and leaves nothing on the floor");
            var oldD = d;
            d.RestartEnabled = true;
            yield return Until(() => { var nd = FindFirstObjectByType<LevelDirector>(); return nd && nd != oldD; }, 8f);
            yield return Wait(0.4f);
            d = FindFirstObjectByType<LevelDirector>();
            Check(d && d != oldD && d.Player && d.Player.IsAlive, "funding: the room restarted after the death");
            if (!d || d == oldD || !d.Player) yield break;
            p = d.Player;
            d.AutoWaves = false; d.RestartEnabled = false;
            d.ClearEnemies();
            Enemy.AiPaused = true;
            p.keyboardEnabled = false;
            var run = RunState.Current;
            Check(run != null && run.Currency == carried && run.Treasures.Contains(treasure) && Near(p.FireInterval, p.Def.fireInterval / 1.2f),
                  $"funding: after the restart: {carried} 经费 carried, treasure kept (fire interval {p.FireInterval:0.###})");
            Capture("33_currency_kept");
            int lost0 = RunData.Current.LostTotal;
            int lost = run.ReturnToCamp();
            Check(lost == carried && run.Currency == 0 && run.LastLost == carried && RunData.Current.LostTotal == lost0 + carried && run.Treasures.Contains(treasure),
                  "funding: returning to camp clears the 经费 and keeps the treasure");
            run.AddCurrency(carried);
        }

        /// The real-run check: after this many seconds the bot is put next to the last stragglers (see there).
        const float StragglerAfter = 120f;
        /// The real-run check: this long without a wound is a bot that is stuck (BreakStall).
        const float StallAfter = 10f;

        void TapWhenDue(ref float nextTap)
        {
            if (Time.time < nextTap) return;
            p.autoFirePress = true; // A quick down/up within the same sampled input frame.
            nextTap = Time.time + .12f;
        }

        IEnumerator TapUntil(Func<bool> cond, float timeout)
        {
            float end = Time.unscaledTime + timeout, nextTap = Time.time;
            while (!cond() && Time.unscaledTime < end)
            {
                TapWhenDue(ref nextTap);
                yield return null;
            }
            p.CancelRangedInput(); // Don't carry unused buffered test taps into the next fixture.
        }

        IEnumerator FireUntil(System.Func<bool> cond, float timeout)
        {
            p.SetAmmo(p.Def.ammo);
            yield return TapUntil(cond, timeout);
            yield return Until(() => p.State == PlayerState.Free, 2f);
        }

        bool skillUsed;

        /// Use skill i of the current character the way the skills page does (cool-down cleared first), and wait for its cast.
        IEnumerator UseSkillNow(int i)
        {
            yield return Until(() => p.State == PlayerState.Free, 2f);
            var list = p.Skills;
            if (list != null && i < list.Count) list[i].ReadyAt = 0f;
            p.autoPage = PlayerController.PageSkills;
            yield return null;
            skillUsed = p.UseSkill(i);
            yield return Until(() => p.State != PlayerState.Cast, 1.5f);
        }

        IEnumerator ShieldCheck(string who, float hp, int slot = 2)
        {
            yield return Wait(1.1f);   // hurt invulnerability from earlier hits
            yield return Until(() => p.State == PlayerState.Free, 2f);
            yield return UseSkillNow(slot);
            Check(skillUsed && Near(p.ShieldHp, hp), $"kit: {who}'s shield skill gives {p.ShieldHp:0} shield");
            int hp0 = p.Hp;
            p.TakeHit(20, p.X + 1f, false);
            Check(p.Hp == hp0 && Near(p.ShieldHp, hp - 20) && p.State != PlayerState.Hurt, $"kit: the shield soaked a 20 hit (HP {hp0} -> {p.Hp}, shield {p.ShieldHp:0}, state {p.State})");
            p.GiveShield(0, 0, Color.white);
        }

        IEnumerator BossChecks()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            d.ClearEnemies();
            Enemy.AiPaused = true;
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(0);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.Heal();
            p.Teleport(2f, 1.2f, 1f);
            d.SnapCamera();

            // the tough grunt
            var bt = d.SpawnEnemy(p.X + 3f, p.Depth, 0, LevelDirector.ToughKind);
            yield return null; yield return null;
            var btView = bt.GetComponent<LayeredCharacterView>();
            Check(bt.Name == "双索牵引机甲" && btView.clip && btView.clip.id.StartsWith(LevelDirector.ToughKind + "-") && bt.maxHp > Enemy.TunedHp,
                  $"boss: tough grunt spawns with its own art ({(btView.clip ? btView.clip.id : "none")}, {bt.maxHp} HP)");
            int bh = bt.hitsTaken;
            yield return FireUntil(() => bt.hitsTaken > bh, 2f);
            Check(bt.hitsTaken > bh, "boss: the tough grunt can be shot");
            d.ClearEnemies();
            yield return null;
            yield return Until(() => RhinoBatSpark.Alive == 0, 2f);   // or they would land on the boss

            // the legacy boss
            var boss = d.SpawnBoss(p.X + 6f, p.Depth);
            yield return null; yield return null;
            Check(Enemy.Boss == boss && boss.hp == LevelDirector.BossHp && boss.Name == "王子", $"boss: {boss.Name} spawned with {boss.hp} HP");
            int hp0 = boss.hp;
            boss.TakeHit(new HitInfo { damage = 20, type = HitType.Launch, dirX = 1, knock = 6, point = boss.Center });
            Check(boss.hp == hp0 - 20 && boss.State == EnemyState.Chase,
                  $"boss: a launching hit does not flinch it ({boss.State}, -{hp0 - boss.hp})");
            // 主创 12-21 (Enemy.BossBaseline.cs): no poise breaks; a boss drops only in its openings
            boss.TakeHit(new HitInfo { damage = 200, type = HitType.Light, dirX = 1, knock = 2, point = boss.Center });
            Check(boss.PoiseBreaks == 0 && boss.State != EnemyState.Down, $"boss: a heavy blow does not knock it down ({boss.State})");
            yield return Wait(0.3f);
            Capture("50_boss_down");
            yield return Until(() => boss.State == EnemyState.Chase, 4f);
            Check(boss.State == EnemyState.Chase && boss.Poise == boss.poiseMax, "boss: it gets up with a full poise meter");

            // telegraphed charge along its depth line, then close-range moves
            p.Teleport(boss.X - 6f, boss.Depth, 1f);
            d.SnapCamera();
            Dev.God = true;
            Enemy.AiPaused = false;
            float tCharge = Time.unscaledTime + 8f;
            while (Time.unscaledTime < tCharge && !boss.Telegraphing)
            {   // stay at range on its depth line until it decides to charge
                if (Mathf.Abs(boss.X - p.X) < 5f) p.Teleport(boss.X - 6f, boss.Depth, 1f);
                yield return null;
            }
            Check(boss.Telegraphing && boss.LastBossMove == "Charge", $"boss: warns before charging down the lane (move {boss.LastBossMove})");
            Capture("51_boss_charge_warning");
            float bx = boss.X;
            yield return Until(() => boss.State == EnemyState.Recover, 3f);
            Check(Mathf.Abs(boss.X - bx) > 3f && boss.BossMoves >= 1, $"boss: charged {Mathf.Abs(boss.X - bx):0.0} units");
            int moves = boss.BossMoves;
            float tEnd = Time.unscaledTime + 12f;
            bool sawSlamWarning = false;
            while (Time.unscaledTime < tEnd && !(sawSlamWarning && boss.BossMoves > moves + 1))
            {   // stand next to it: it bites, and slams the ground when the slam is ready
                if (boss.State == EnemyState.Chase) p.Teleport(boss.X - 1.4f, boss.Depth, 1f);
                if (boss.Telegraphing && boss.LastBossMove == "Slam" && !sawSlamWarning) { sawSlamWarning = true; Capture("52_boss_slam_warning"); }
                yield return null;
            }
            Check(sawSlamWarning && boss.BossMoves > moves + 1, $"boss: close-range moves with a slam warning ({boss.BossMoves - moves} moves, last {boss.LastBossMove})");
            Enemy.AiPaused = true;
            Dev.God = false;

            // half health: enraged; then defeat
            boss.TakeHit(new HitInfo { damage = boss.hp - boss.maxHp / 2 + 1, type = HitType.Light, dirX = 1, point = boss.Center });
            Check(boss.Enraged, $"boss: enraged below half health ({boss.hp}/{boss.maxHp})");
            boss.TakeHit(new HitInfo { damage = 999999, type = HitType.Light, dirX = 1, point = boss.Center });
            yield return null;
            Check(!boss.Alive && Enemy.Boss == null, "boss: defeated");
            yield return Wait(0.3f);
            d.ClearEnemies();
            yield return null;

            // endless spawner (dev panel): keeps a set number of grunts around the player
            p.Teleport(10f, 1.2f, 1f);
            float iv = LevelDirector.EndlessInterval; int spawned0 = d.EndlessSpawned;
            LevelDirector.EndlessInterval = 0.1f;
            Dev.Endless = true;
            yield return Until(() => d.EnemiesAlive >= LevelDirector.EndlessCount, 5f);
            yield return Wait(0.5f);
            Check(d.EnemiesAlive == LevelDirector.EndlessCount && d.EndlessSpawned - spawned0 == LevelDirector.EndlessCount,
                  $"boss: endless mode fills up to {LevelDirector.EndlessCount} grunts and stops ({d.EnemiesAlive} alive)");
            DevMode.KillAll();
            yield return Until(() => d.EndlessSpawned - spawned0 >= LevelDirector.EndlessCount + 2, 5f);
            Check(d.EndlessSpawned - spawned0 >= LevelDirector.EndlessCount + 2, "boss: endless mode replaces the ones that die");
            Dev.Endless = false;
            LevelDirector.EndlessInterval = iv;
            d.ClearEnemies();
            p.Heal();
            yield return null;
#else
            yield break;
#endif
        }

        IEnumerator KitChecks()
        {
            var run = RunState.Current;
            d.ClearEnemies();
            Enemy.AiPaused = true;
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.Heal();

            // ================= Buck: rage, 跳跃砸, 护盾
            p.SwitchTo(1);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.Teleport(2f, 1.2f, 1f);
            d.SnapCamera();
            var buck = p.Kit as BuckKit;
            Check(buck != null && p.GetGauge("rage") == buck?.Rage && p.Skills?.Count == 2, "kit: Buck has the rage gauge and 2 skills");
            if (buck != null)
            {
                var e = d.SpawnEnemy(p.X + 3f, p.Depth, 99999);
                yield return null;
                buck.Rage.Set(0f);   // the 12-21 Ta checks before this leave it nearly full
                float r0 = buck.Rage.Value;
                yield return FireUntil(() => e.hitsTaken >= 5, 3f);
                Check(buck.Rage.Value > r0, $"kit: Buck's hits build rage ({r0:0} -> {buck.Rage.Value:0})");
                yield return Wait(1.1f);
                float r1 = buck.Rage.Value;
                p.TakeHit(10, p.X + 1f, false);
                Check(buck.Rage.Value > r1 + 5f, $"kit: getting hit builds rage ({r1:0} -> {buck.Rage.Value:0})");
                yield return Wait(1.1f);
                // 跳跃砸: leap forward, the landing knocks down whoever is under it
                yield return Until(() => p.State == PlayerState.Free, 2f);
                p.Teleport(0f, 1.2f, 1f);
                d.SnapCamera();
                e.Teleport(p.X + 2f, p.Depth);
                int slams = buck.Slams, h0 = e.hitsTaken; float x0 = p.X;
                yield return UseSkillNow(0);
                Check(skillUsed && p.State == PlayerState.Air, $"kit: 跳跃砸 leaps (state {p.State})");
                float te = Time.unscaledTime + 3f;
                while (Time.unscaledTime < te && p.State == PlayerState.Air) { e.Teleport(p.X + 0.4f, p.Depth); yield return null; }
                yield return null;
                Check(buck.Slams == slams + 1 && buck.LastSlamHits >= 1 && e.hitsTaken > h0 && p.X > x0 + 1f,
                      $"kit: the slam landed {p.X - x0:0.0} ahead and hit {buck.LastSlamHits} enemy");
                yield return Wait(0.2f);
                Check(e.State == EnemyState.Down || e.State == EnemyState.Air || e.State == EnemyState.GetUp, $"kit: the slam knocked the enemy down ({e.State})");
                Capture("42b_buck_slam");
                d.ClearEnemies();
                yield return null;
                yield return ShieldCheck("Buck", BuckKit.ShieldHp, 1);
            }

            // ================= Rhino: 火冰电切换, 火力倾泻, 自爆小机器人
            yield return Wait(1.1f);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(0);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            var rk = p.Kit as RhinoKit;
            Check(rk != null && p.Forms.Current == rk.Current, $"kit: Rhino's chamber form is on ({p.Forms.Current?.name})");
            if (rk != null)
            {
                for (int k = 0; k < 3 && rk.Index != 0; k++)   // the key test earlier may have turned the chamber
                {
                    yield return UseSkillNow(0);
                    yield return Until(() => p.State == PlayerState.Free, 2f);
                }
                Check(rk.Index == 0 && p.Forms.Current == RhinoKit.FireChamber, "kit: Rhino back on the fire chamber");
                p.Teleport(2f, 1.2f, 1f);
                var e = d.SpawnEnemy(p.X + 3f, p.Depth, 99999);
                yield return null;
                yield return FireUntil(() => e.Status.Has(StatusDef.Burn), 3f);
                Check(e.Status.Has(StatusDef.Burn), "kit: the fire-infused ball sets the enemy burning");
                yield return UseSkillNow(0);
                Check(skillUsed && rk.Index == 1 && p.Forms.Current == RhinoKit.IceChamber, $"kit: skill 1 switched to the ice chamber (index {rk.Index})");
                yield return Until(() => p.State == PlayerState.Free, 2f);
                e.Status.ClearAll();
                yield return FireUntil(() => e.Status.Has(StatusDef.Chill) || e.Frozen, 3f);
                Check(e.Status.Has(StatusDef.Chill) || e.Frozen, "kit: the ice-infused ball chills the enemy");
                yield return UseSkillNow(0);
                Check(rk.Index == 2 && p.Forms.Current == RhinoKit.ShockChamber, "kit: skill 1 again: shock chamber");
                yield return Until(() => p.State == PlayerState.Free, 2f);
                e.Status.ClearAll();
                yield return FireUntil(() => e.Status.Has(StatusDef.Shock) || e.Status.Detonations > 0, 3f);
                Check(e.Status.Has(StatusDef.Shock) || e.Status.Detonations > 0, "kit: the shock-infused ball shocks the enemy");
                yield return UseSkillNow(0);
                Check(rk.Index == 0 && p.Forms.Current == RhinoKit.FireChamber, "kit: and round again to fire");
                yield return Until(() => p.State == PlayerState.Free, 2f);

                // 火力倾泻
                p.SetAmmo(p.Def.ammo);
                float fi0 = p.FireInterval;
                yield return UseSkillNow(1);
                Check(skillUsed && p.Status.Has(RhinoKit.Barrage) && p.Stats.Has(ActorFlag.FreeAmmo) && Near(p.FireInterval, fi0 / 2.5f),
                      $"kit: 火力倾泻: attack speed x2.5 (interval {fi0:0.###} -> {p.FireInterval:0.###}), free ammo");
                int shots0 = p.ShotsFired;
                yield return TapUntil(() => false, 1.2f);
                Check(p.ShotsFired - shots0 >= 4 && p.Def.Unlimited && !p.Reloading, $"kit: {p.ShotsFired - shots0} attacks in 1.2 s without reloading");
                yield return Until(() => !p.Status.Has(RhinoKit.Barrage), 3f);
                Check(Near(p.FireInterval, fi0), "kit: 火力倾泻 wears off");
                yield return Until(() => p.State == PlayerState.Free, 2f);

                // 自爆小机器人 (fire chamber: the blast burns)
                d.ClearEnemies();
                yield return null;
                e = d.SpawnEnemy(p.X + 4f, p.Depth + 0.4f, 99999);
                yield return null;
                int hb = e.hitsTaken;
                yield return UseSkillNow(2);
                var bot = BomberBot.All.Count > 0 ? BomberBot.All[BomberBot.All.Count - 1] : null;
                Check(skillUsed && bot != null, "kit: 自爆小机器人 spawned a robot");
                if (bot != null)
                {
                    yield return Wait(0.4f);
                    Capture("44_rhino_bomber");
                    float tb = Time.unscaledTime + 5f;
                    while (Time.unscaledTime < tb && !bot.Exploded) yield return null;
                    Check(bot.Exploded && bot.Hits >= 1 && e.hitsTaken > hb && e.Status.Has(StatusDef.Burn),
                          $"kit: the robot walked to the enemy and blew up ({bot.Hits} hit, burning {e.Status.Has(StatusDef.Burn)})");
                }
                d.ClearEnemies();
                yield return null;
            }

            // ================= Yami: owls that inherit items; 召唤物切换, 天降箭矢, 祝福法阵
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(2);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            var yk = p.Kit as YamiKit;
            if (yk != null && p.AllGuideSkills)
            {
                Check(yk.Summons.Count == 0, "kit: developer skill mode enters without automatic owls");
                // Summon by cycling the same starter skill a player uses. Return to its original flock.
                for (int style = 0; style < YamiKit.Styles.Length; style++) yield return UseSkillNow(0);
            }
            Check(yk != null && Summon.All.Count == 3 && yk.Style == YamiKit.Flock, $"kit: Yami brings 3 owls ({Summon.All.Count})");
            if (yk != null && yk.Summons.Count == 3)
            {
                p.Teleport(2f, 1.2f, 1f);
                d.SnapCamera();
                var e = d.SpawnEnemy(p.X + 3f, p.Depth, 99999);
                int summonHits = 0; float coef = -1f; ICombatant who = null;
                System.Action<HitEvent> spy = ev => { if (ev.source == DamageSource.Summon) { summonHits++; coef = ev.procCoef; who = ev.owner; } };
                CombatEvents.Hit += spy;
                yield return Until(() => summonHits >= 2, 5f);
                Check(summonHits >= 2 && ReferenceEquals(who, p) && Near(coef, CombatEvents.SummonProcCoef),
                      $"kit: owls hit the enemy as Yami's hits ({summonHits} hits, proc coefficient {coef:0.##})");
                Capture("43_yami_owls");
                run.AddTreasure(ItemCatalog.Find("armor-nail"));
                e.Status.ClearAll();
                yield return Until(() => e.Status.Has(StatusDef.ArmorBreak), 5f);
                Check(e.Status.Has(StatusDef.ArmorBreak), "kit: owls trigger Yami's armor-break treasure (items inherited)");
                run.ClearTreasures();
                CombatEvents.Hit -= spy;
                float rs = YamiKit.RespawnSeconds;
                YamiKit.RespawnSeconds = 0.5f;
                var victim = yk.Summons[0];
                victim.ApplyDamage(1, new HitInfo(), e);
                yield return null; yield return null;
                Check(victim.Alive && victim.GetComponent<LayeredCharacterView>().flash == 0f, "kit: a struck owl keeps its colours");
                victim.ApplyDamage(9999, new HitInfo(), e);
                yield return Wait(0.2f);
                Check(yk.AliveCount == 2, $"kit: a fallen owl leaves {yk.AliveCount}/3, Yami unharmed ({p.Hp} HP)");
                yield return Until(() => yk.AliveCount == 3, 3f);
                YamiKit.RespawnSeconds = rs;
                Check(yk.AliveCount == 3, "kit: the fallen owl came back after its cool-down");
                yield return UseSkillNow(0);
                Check(skillUsed && yk.Style == YamiKit.Big && yk.AliveCount == 1 && Summon.All.FindAll(x => x.Alive).Count == 1, $"kit: 召唤物切换: one big owl ({Summon.All.FindAll(x => x.Alive).Count} alive)");
                yield return UseSkillNow(0);
                Check(yk.Style == YamiKit.Spread && Summon.All.FindAll(x => x.Alive).Count == 2, $"kit: 召唤物切换 again: two spore owls ({Summon.All.FindAll(x => x.Alive).Count} alive)");
                e.Status.ClearAll();
                var e2 = d.SpawnEnemy(e.X + 0.5f, e.Depth, 99999);
                yield return Until(() => e.Status.Has(StatusDef.Spore) && e2.Status.Has(StatusDef.Spore), 5f);
                Check(e.Status.Has(StatusDef.Spore) && e2.Status.Has(StatusDef.Spore), "kit: spores reach the enemy and spread to the one touching it");
                yield return UseSkillNow(0);
                Check(yk.Style == YamiKit.Flock && yk.AliveCount == 3, "kit: 召唤物切换 cycles back to the flock");
                d.ClearEnemies();
                yield return null;

                // 天降箭矢
                p.Teleport(2f, 1.2f, 1f);
                e = d.SpawnEnemy(p.X + 3.5f, p.Depth, 99999);
                var e3 = d.SpawnEnemy(p.X + 4.3f, p.Depth + 0.4f, 99999);
                yield return null;
                yield return UseSkillNow(1);
                Check(skillUsed && ArrowRain.Last != null, "kit: 天降箭矢 started");
                yield return Wait(0.6f);
                Capture("43b_yami_arrow_rain");
                yield return Wait(1.4f);
                var rain = ArrowRain.Last;
                Check(!ReferenceEquals(rain, null) && rain.Hits >= 4 && e.hitsTaken > 0 && e3.hitsTaken > 0, $"kit: the arrows hit both enemies in the area ({rain?.Hits} arrow hits; front {e.hitsTaken} at {e.X:0.0}/{e.Depth:0.0} {e.State}, back {e3.hitsTaken} at {e3.X:0.0}/{e3.Depth:0.0} {e3.State}, alive {e.Alive}/{e3.Alive}, Yami at {p.X:0.0}/{p.Depth:0.0})");
                d.ClearEnemies();
                yield return null;

                // 祝福法阵
                yield return Wait(1.1f);
                p.TakeHit(30, p.X + 1f, false);
                yield return Wait(1.1f);
                yield return Until(() => p.State == PlayerState.Free, 2f);
                int hpB = p.Hp;
                float dmg0 = p.Stats.Get(Stat.Damage);
                yield return UseSkillNow(2);
                yield return Until(() => p.Status.Has(BlessingCircle.Blessing), 1.5f);
                Check(skillUsed && p.Status.Has(BlessingCircle.Blessing) && Near(p.Stats.Get(Stat.Damage), dmg0 * 1.25f, 0.02f),
                      $"kit: 祝福法阵 blesses Yami standing in it (damage x{p.Stats.Get(Stat.Damage):0.##})");
                yield return Wait(1.5f);
                Check(p.Hp > hpB, $"kit: the circle slowly heals ({hpB} -> {p.Hp})");
                Capture("43c_yami_blessing");
                p.Teleport(p.X - 5f, p.Depth, 1f);
                yield return Wait(1.2f);
                Check(!p.Status.Has(BlessingCircle.Blessing), "kit: stepping out of the circle ends the blessing");
                if (BlessingCircle.Last) Destroy(BlessingCircle.Last.gameObject);
            }

            // ================= Zebra: rainbow staff orbs; 追踪法弹, 范围挥击, 魔法护盾
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(3);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            Check(Summon.All.Count == 0, "kit: switching away from Yami sends the owls away");
            var wk = p.Kit as WizardKit;
            Check(wk != null && p.Def.Unlimited && p.Skills != null && p.Skills.Select(skill => skill.id).SequenceEqual(
                new[] { "zebra-homing", "zebra-sweep", "zebra-shield" }),
                "kit: Zebra has unlimited staff orbs and the three starter skills");
            if (wk != null)
            {
                p.Teleport(2f, 1.2f, 1f);
                d.SnapCamera();
                // casting: a bar fills over the head; a hit before it is full cancels the skill and refunds the cool-down
                yield return Until(() => p.State == PlayerState.Free, 2f);
                var hs = p.Skills[0]; hs.ReadyAt = 0f;
                int ci = p.CastsInterrupted;
                Check(p.UseSkill(0), "kit: zebra starts casting 追踪法弹");
                yield return null; yield return null;
                Check(p.State == PlayerState.Cast && p.CastProgress > 0f && p.CastProgress < 1f && DamageNumbers.CastBarVisible,
                      $"kit: casting shows a cast bar over the head (progress {p.CastProgress:0.00})");
                Capture("44c_zebra_castbar");
                p.TakeHit(5, p.X + 1f, false);
                yield return Until(() => p.CastsInterrupted > ci, 0.5f);
                Check(p.CastsInterrupted == ci + 1 && hs.CooldownLeft <= 0f && !DamageNumbers.CastBarVisible,
                      "kit: a hit interrupts the cast and refunds its cool-down");
                yield return Wait(1.1f);
                yield return Until(() => p.State == PlayerState.Free, 2f);

                // 追踪法弹: orbs find enemies off the depth line too
                var off = d.SpawnEnemy(p.X + 3f, p.Depth + 1.0f, 99999);
                var far = d.SpawnEnemy(p.X + 6f, p.Depth - 0.9f, 99999);
                yield return null;
                int th = HomingOrb.TotalHits;
                yield return UseSkillNow(0);
                Check(skillUsed && HomingOrb.All.Count >= 1, $"kit: 追踪法弹 cast {HomingOrb.All.Count} orbs");
                yield return Wait(0.35f);
                Capture("44_zebra_homing");
                yield return Until(() => off.hitsTaken > 0 && far.hitsTaken > 0, 3f);
                Check(off.hitsTaken > 0 && far.hitsTaken > 0, $"kit: homing orbs hit both off-line enemies ({HomingOrb.TotalHits - th} hits)");
                d.ClearEnemies();
                yield return null;

                // 范围挥击: launches enemies in front
                yield return Until(() => p.State == PlayerState.Free, 2f);
                var e = d.SpawnEnemy(p.X + 1.0f, p.Depth + 0.3f, 99999);
                var e2 = d.SpawnEnemy(p.X + 1.6f, p.Depth - 0.3f, 99999);
                yield return null;
                int sw0 = wk.SweepHits;
                yield return UseSkillNow(1);
                yield return Until(() => e.Airborne && e2.Airborne, 0.6f);
                Check(skillUsed && wk.SweepHits >= sw0 + 2 && e.Airborne && e2.Airborne, $"kit: 范围挥击 launched {wk.SweepHits - sw0} enemies");
                Capture("44b_zebra_sweep");
                d.ClearEnemies();
                yield return null;
                yield return ShieldCheck("Zebra", WizardKit.ShieldHp);
            }
            d.ClearEnemies();
            p.Heal();
            yield return null;
        }

        // ------------------------------------------------------------ plumbing
        static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

        static IEnumerator Until(Func<bool> cond, float timeout)
        {
            float end = Time.unscaledTime + timeout;
            while (!cond() && Time.unscaledTime < end) yield return null;
        }

        void Check(bool ok, string what)
        {
            log.AppendLine((ok ? "PASS " : "FAIL ") + what);
            Partial = log.ToString();
        }

        void Finish(string status)
        {
            if (status == "OK" && log.ToString().Contains("FAIL ")) status = "FAILED CHECKS";
            log.AppendLine("STATUS " + status);
            Report = log.ToString();
            File.WriteAllText(Path.Combine(outDir, "report.txt"), Report);
            Debug.Log("[LevelAutopilot]\n" + Report);
            Done = true;
        }

        void Capture(string name)
        {
            // batch-mode captures mix up textures when sprites share a material: give each renderer its own
            foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                if (ownMaterial.Add(sr.GetInstanceID()) && sr.sharedMaterial) sr.material = new Material(sr.sharedMaterial);
            var cam = Camera.main;
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev; }
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            rt.Release();
        }
    }
}
