#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    // Started only by scripts/lan_playtest.py in isolated player profiles. All peers use the real LAN session.
    public sealed partial class LanPlaytest : MonoBehaviour
    {
        int ordinal, count, rooms, stage, lastEpoch = -1;
        ushort port;
        string scenario, slot, address;
        float deadline, nextLobby, nextAdvance, roomAt, finishAt, lastReport, firstX;
        bool everStarted, sentProof, finishing, moved, rescued, downed, observedDown, proofOfReward;
        bool disconnectRequested, sawOffline, rejoinVerified;
        bool jumpSent, openingFired, sawHeight;
        const float OpeningFireLimit = 14f;
        float downAt, interruptedAt, nextProbeJump, nextOpeningTap;
        string offeredRoom;
        int growthStage, growthLevel;
        float nextGrowthSend;
        bool rejoining;
        int rejoinSeat, beforeCurrency;
        // `-lanTestShots <dir>`: each seat saves its screen once per room, so host and guest HUDs can be compared
        // (and once in every form or step in the forms and visuals scenarios), see SaveScreen
        string shots; int shotRoom;
        readonly List<(string path, Texture2D picture)> shotsTaken = new();   // taken and not yet in their files
        readonly HashSet<int> proofs = new HashSet<int>();
        int exitStage, guestWalkEpoch = -1;
        float exitStageAt;
        readonly HashSet<int> finishAcks = new HashSet<int>();
        readonly HashSet<int> downWitnesses = new HashSet<int>();
        // First cleared room: every seat picks up its own drops, then studies its own core once (see StudyRound).
        readonly HashSet<int> grown = new HashSet<int>();
        int studyPhase; float studyPhaseAt; bool studyDone;

        Enemy warningBoss;
        int warningEnds;
        bool bossLogged;   // cycle2: the second playthrough's boss was seen alive (and its health logged) once
        readonly HashSet<int> sawBands = new(), sawEllipse = new();

        static string Arg(string key, string fallback = null)
        {
            var args = LaunchArgs.Get();
            int i = Array.IndexOf(args, key);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Arg("-lanTestSeat") == null || FindFirstObjectByType<LanPlaytest>()) return;
            new GameObject("LAN acceptance driver").AddComponent<LanPlaytest>();
        }

        void Start()
        {
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;
            RhinoMachines.FuseOffForTests = true;   // the expiry and visuals scenarios ride the 老爷车 its whole 5 s without L
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 35;
            ordinal = int.Parse(Arg("-lanTestSeat")); count = int.Parse(Arg("-lanTestCount", "2"));
            port = ushort.Parse(Arg("-lanTestPort", "7777")); scenario = Arg("-lanTestScenario", "smoke");
            if (scenario == "smoke") BeginMotionTrace();
            if (scenario == "tap-walk") Application.targetFrameRate = 60;   // what it feels like is judged at a player's frame rate
            if (scenario == "firealarm") FireAlarmTriggers.TestEveryRoom = true;
            if (scenario == "pupils") CagedPupils.TestEveryRoom = true;
            if (scenario == "oracle") MazeMind.TestChapter = MazeMind.Church;
            if (scenario == "turing") MazeTuring.TestHere = true;
            GearField.WalkOverTakes = scenario != "gear";   // the gear scenario takes its pieces with E (按 E 捡); the rest walk over them
            slot = Arg("-lanTestSlot", "lan-acceptance"); address = Arg("-lanTestHost", "127.0.0.1");
            rejoining = Array.IndexOf(LaunchArgs.Get(), "-lanTestRejoin") >= 0;
            moved = rejoining;
            shots = Arg("-lanTestShots");
            rides = scenario == "campaign" && Array.IndexOf(LaunchArgs.Get(), "-lanTestRides") >= 0;
            sawHeight = moved;
            deadline = Time.realtimeSinceStartup + (scenario == "campaign" ? 3500 : scenario is "suits" or "skills" ? 400 : 230);
            LanSession.Message += Handle;
            // forms: every sound this machine plays, in its log, so that a guest's can be held against the host's
            if (scenario == "forms") GameAudio.Played += (cue, volume) => Debug.Log($"[LanTest] heard {cue} {volume:0.00} at {Time.realtimeSinceStartup:0.00}");
            if (ordinal != 0) return;
            if (scenario == "lobby") { Debug.Log("[LanTest] HOST LISTENING"); return; }   // it opens its room by the menu
            if (!LanProgress.HostLoad(slot)) { Fail("could not load isolated slot"); return; }
            if (scenario == "bosschest" && BossStory) LanProgress.Campaign.playthrough = 3;
            if (scenario == "cycle2" || scenario == "scaling-cycle2")
            {   // 0.2.0 acceptance: a fresh co-op save that already finished the first playthrough
                var campaign = LanProgress.Campaign;
                if (campaign.playthrough != 1 || campaign.chapter != 0) { Fail(scenario + " needs a fresh co-op slot"); return; }
                campaign.playthrough = 2;
                Debug.Log("[LanTest] starting at playthrough 2");
            }
            var roster = LanProgress.Roster.Select(m=>new LanSlot {seat=m.seat, playerId=m.playerId, character=m.character, name=m.name}).ToArray();
            if (!LanSession.Host("Test 0", roster, port)) { Fail("Host: " + LanSession.Status); return; }
            Debug.Log("[LanTest] HOST LISTENING");
        }
        void OnDestroy() { EndMotionTrace(); LanSession.Message -= Handle; }

        void Handle(int sender, string kind, string payload)
        {
            if (scenario == "indicators")
            {
                if (kind == "world.warningEnd" && sender == 0) warningEnds++;
                if (kind == "qa/bands" && LanSession.IsHost) sawBands.Add(sender);
                if (kind == "qa/ellipse" && LanSession.IsHost) sawEllipse.Add(sender);
            }
            if (scenario == "expiry") HandleExpiry(sender, kind, payload);
            if (scenario == "summonfeet") HandleSummonFeet(sender, kind, payload);
            if (scenario == "numbers") HandleNumbers(sender, kind, payload);
            if (scenario == "guard") HandleGuard(sender, kind, payload);
            if (scenario == "touch") HandleTouch(sender, kind, payload);
            if (scenario == "skills") HandleSkills(sender, kind, payload);
            if (scenario == "suits") HandleSuits(sender, kind, payload);
            if (scenario == "guns") HandleGuns(sender, kind, payload);
            if (scenario == "forms") HandleForms(sender, kind, payload);
            if (scenario == "formmoves") HandleFormMoves(sender, kind, payload);
            if (scenario == "visuals") HandleVisuals(sender, kind, payload);
            if (scenario == "ironfan") HandleIronFan(sender, kind, payload);
            if (scenario == "tap-walk") HandleTapWalk(sender, kind, payload);
            if (scenario == "deck") HandleDeck(sender, kind, payload);
            if (scenario == "carclaw") HandleCarClaw(sender, kind, payload);
            if (scenario == "air-evade") HandleAirEvade(sender, kind, payload);
            if (scenario == "cheats") HandleCheats(sender, kind, payload);
            if (scenario == "maze") HandleMaze(sender, kind, payload);
            if (scenario.StartsWith("flight", StringComparison.Ordinal)) HandleFlight(sender, kind, payload);
            if (scenario == "lift") HandleLift(sender, kind, payload);
            if (scenario == "quit") HandleQuit(sender, kind, payload);
            if (scenario == "story") HandleStory(sender, kind, payload);
            if (scenario == "rejoin") HandleBack(sender, kind, payload);
            if (scenario == "slow") HandleSlow(sender, kind, payload);
            if (scenario == "hud") HandleHud(sender, kind, payload);
            if (scenario == "gear") HandleGear(sender, kind, payload);
            if (scenario == "bosschest") HandleBossChest(sender, kind, payload);
            if (scenario == "crates") HandleCrates(sender, kind, payload);
            if (scenario == "mazeshift") HandleMazeShift(sender, kind, payload);
            if (scenario == "seatvotes") HandleSeatVotes(sender, kind, payload);
            if (scenario == "firealarm") HandleFireAlarm(sender, kind, payload);
            if (scenario == "chapters23") HandleChapters23(sender, kind, payload);
            if (scenario == "onezi") HandleOnezi(sender, kind, payload);
            if (scenario == "quay") HandleQuay(sender, kind, payload);
            if (scenario == "fun") HandleFun(sender, kind, payload);
            if (scenario == "oracle") HandleOracle(sender, kind, payload);
            if (scenario == "turing") HandleTuring(sender, kind, payload);
            if (scenario == "bystanders") HandleBystanders(sender, kind, payload);
            if (scenario == "chief") HandleChief(sender, kind, payload);
            if (scenario == "camplevels") HandleCampLevels(sender, kind, payload);
            if (scenario == "shop") HandleShop(sender, kind, payload);
            if (scenario == "camp") HandleCamp(sender, kind, payload);
            if (scenario == "gearfx") HandleGearFx(sender, kind, payload);
            if (scenario == "gearmaze") HandleGearMaze(sender, kind, payload);
            if (scenario == "summons") HandleSummons(sender, kind, payload);
            if (scenario == "walkout") HandleWalkOut(sender, kind, payload);
            if (scenario == "ammo") HandleAmmo(sender, kind, payload);
            if (scenario == "pace") HandlePace(sender, kind, payload);
            if (scenario == "rooms") HandleRooms(sender, kind, payload);
            if (scenario == "chest") HandleChest(sender, kind, payload);
            if (scenario == "traps") HandleTraps(sender, kind, payload);
            if (scenario == "pupils") HandlePupils(sender, kind, payload);
            if (scenario == "routes") HandleRoutes(sender, kind, payload);
            if (scenario is "windup" or "prince") HandleWindup(sender, kind, payload);
            if (scenario == "shadows") HandleShadows(sender, kind, payload);
            if (scenario == "shadowbench") HandleShadowBench(sender, kind, payload);
            if (kind == "qa/walk-up" && sender == 0 && ordinal == 1 && int.TryParse(payload, out int epochToWalk))
                guestWalkEpoch = epochToWalk;
            if (kind == "qa/fired" && sender == 0) openingFired = true;
            if (kind == "qa/seen-down" && LanSession.IsHost) downWitnesses.Add(sender);
            if (kind == "qa/grown" && LanSession.IsHost) grown.Add(sender);
            if (kind == "qa/proof" && LanSession.IsHost) proofs.Add(sender);
            if (kind == "qa/end" && !LanSession.IsHost && sender == 0)
            {
                if (offeredRoom != null) return;
                if (!sentProof) { Fail("host completed without local replica proof"); return; }
                string[] fields = payload.Split('|');
                if (fields.Length != 3 || !int.TryParse(fields[0], out int epoch) ||
                    !int.TryParse(fields[2], out int points) || epoch != LanSession.RoomEpoch ||
                    fields[1] != LanWorld.RoomId || LanProgress.SkillPoints != points) return;
                LanSession.SendHost("qa/end-ack", ""); Pass();
            }
            if (kind == "qa/end-ack" && LanSession.IsHost) finishAcks.Add(sender);
            if (scenario.StartsWith("scaling", StringComparison.Ordinal)) HandleScaling(sender, kind, payload);
        }

        /// -lanTestShots: this machine's picture of the room, into that directory. In a window it is the screen, HUD
        /// included. Without a window (the script's default: no window takes the keyboard from whoever is at the
        /// Mac) there is no screen, so the room's camera is drawn into a picture of the same size: the room as this
        /// machine shows it. centerX (windowless only): the picture is taken with the camera over that spot of the
        /// room and not over this machine's own hero, so every machine frames the same part of the room and the
        /// pictures can be laid side by side.
        /// Without a window the picture is only taken here; WriteShots packs it into its file.
        /// -lanTestCastFx with -lanTestShots: a guest's picture of the first three bursts it is sent (the spell flash), a moment after each.
        public static void BurstSeen(float x)
        {
            var test = FindAnyObjectByType<LanPlaytest>();
            if (test && test.shots != null && test.burstShots < 3) test.StartCoroutine(test.BurstShot(++test.burstShots, x));
        }
        int burstShots;
        System.Collections.IEnumerator BurstShot(int n, float x)
        {
            yield return new WaitForSeconds(.1f);
            SaveScreen($"burst{n}-seat{ordinal}.png", x);
            WriteShots();
        }

        void SaveScreen(string file, float? centerX = null, float? centerY = null)
        {
            System.IO.Directory.CreateDirectory(shots);
            string path = System.IO.Path.Combine(shots, file);
            if (!Application.isBatchMode) { ScreenCapture.CaptureScreenshot(path); return; }
            var cam = Camera.main;
            if (!cam) return;
            LayeredCharacterView.ShadeAll();   // as LateUpdate does before the real screen: a hero that changed its frame just now would be all bright edge
            foreach (var form in FindObjectsByType<RoomStand>(FindObjectsSortMode.None)) form.Shade();   // and a hero's other shape too
            float began = Time.realtimeSinceStartup;
            // batch-mode captures mix up textures when sprites share a material (LevelAutopilot.Capture): every
            // renderer gets its own for this one picture, and its shared one back afterwards
            var renderers = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
            var shared = new Material[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                shared[i] = renderers[i].sharedMaterial;
                if (shared[i]) renderers[i].sharedMaterial = new Material(shared[i]);
            }
            var home = cam.transform.position;
            if (centerX.HasValue) cam.transform.position = new Vector3(centerX.Value, centerY ?? home.y, home.z);
            var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else { var before = cam.targetTexture; cam.targetTexture = target; cam.Render(); cam.targetTexture = before; }
            var active = RenderTexture.active;
            RenderTexture.active = target;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            picture.Apply();
            RenderTexture.active = active;
            shotsTaken.Add((path, picture));
            target.Release(); Destroy(target);
            cam.transform.position = home;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (!shared[i] || !renderers[i]) continue;
                var own = renderers[i].sharedMaterial;
                renderers[i].sharedMaterial = shared[i];
                Destroy(own);
            }
            float stood = Time.realtimeSinceStartup - began;
            if (stood >= .2f) Debug.Log($"[LanTest] picture {file}: taking it stopped this machine for {stood * 1000f:0} ms");
        }

        /// Packs the pictures taken so far into their files. That is the slow part, and for as long as it takes this
        /// machine sends and answers nothing; the host lets go of a guest's held keys after .35 s without its news
        /// (LanWorld.DrivePlayers), which would end an aim or a held K in the middle of a step. So the scenarios
        /// that time what they see call this between their steps.
        void WriteShots()
        {
            foreach (var (path, picture) in shotsTaken)
            {
                System.IO.File.WriteAllBytes(path, picture.EncodeToPNG());
                Destroy(picture);
            }
            shotsTaken.Clear();
        }

        void Fail(string reason)
        {
            if (finishing) return;
            WriteShots();
            finishing = true; Debug.LogError("[LanTest] FAIL " + reason); Application.Quit(1);
        }
        void Pass()
        {
            if (finishing) return;
            WriteShots();
            finishing = true; Debug.Log("[LanTest] PASS " + scenario + " rooms=" + rooms + " skillPoints=" + LanProgress.SkillPoints);
            finishAt = Time.realtimeSinceStartup + 1.2f;
        }

        void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (finishing) { if (finishAt > 0 && now >= finishAt) Application.Quit(0); return; }
            if (now > deadline) { Fail($"timeout {LanSession.Status} epoch={LanSession.RoomEpoch} stage={stage} room={LanWorld.RoomId} ready={LanWorld.Ready} story={LanWorld.StoryVisible}"); return; }
            if (now >= lastReport + 12)
            {
                lastReport = now;
                Debug.Log($"[LanTest] waiting net={LanSession.Status} seat={LanSession.LocalSeat} epoch={LanSession.RoomEpoch} room={LanWorld.RoomId} ready={LanWorld.Ready} story={LanWorld.StoryVisible} stage={stage} proofs={proofs.Count}");
            }
            if (scenario == "rejoin" && BackWatch(now)) return;
            if (scenario == "chat" && ChatWatch()) return;
            if (scenario == "lobby" && LobbyWatch()) return;
            if (scenario == "lift" && LanSession.RejoinOver && LiftEnded()) return;   // the host closed the room: the sign over the last picture says so
            if (!LanSession.InGame)
            {
                if (everStarted && scenario == "lift" && LiftEnded()) return;
                if (scenario == "quit" && QuitLobby(now)) return;
                if (scenario == "hud" && HudLobby()) return;
                if (quayLeft) { Pass(); return; }
                if (everStarted) { Fail("session ended before completion: " + LanSession.Status); return; }
                if (now < nextLobby) return;
                nextLobby = now + 0.45f;
                if (ordinal > 0 && !LanSession.Active && !LanSession.Connecting)
                {
                    LanSession.Join(address, "Test " + ordinal, port);
                    return;
                }
                var mine = LanSession.Slots.FirstOrDefault(s=>s.seat==LanSession.LocalSeat);
                // forms: seat 0 plays 雅美 and seat 1 热烈, whatever the party's size
                if (mine != null && mine.online && mine.character < 0)
                    LanSession.Configure(scenario == "forms" || System.Array.IndexOf(LaunchArgs.Get(), "-lanTestSwapHeroes") >= 0 ? (mine.seat + 2) % CharacterDef.Roster.Count
                        : scenario == "formmoves" ? mine.seat + 1 : mine.seat);   // formmoves: the guest plays 雅美
                else if (mine != null && mine.online && !mine.ready) LanSession.Ready(true);
                if (ordinal == 0 && LanSession.Slots.Count(s=>s.online) == (scenario == "quit" ? QuitExpected : count) && LanSession.CanStart) LanSession.StartGame();
                return;
            }
            everStarted = true;
            if (ordinal == 0 && disconnectRequested && !rejoinVerified)
            {
                var seat = LanSession.Slots.FirstOrDefault(s => s.seat == rejoinSeat);
                if (seat != null && !seat.online && !sawOffline)
                {
                    sawOffline = true; Debug.Log("[LanTest] seat offline");
                }
                if (seat != null && seat.online && sawOffline && LanWorld.Ready)
                {
                    var member = LanProgress.Roster.First(m => m.seat == rejoinSeat);
                    member.Capture();
                    if (seat.name != "Test 1" || member.currency != beforeCurrency) { Fail("reconnected wallet or seat mismatch"); return; }
                    if (JsonUtility.ToJson(member.gear) != beforeGear) { Fail("reconnected gear mismatch"); return; }
                    rejoinVerified = true; Debug.Log("[LanTest] rejoin verified");
                }
            }
            if (scenario == "story") { StoryWatch(now); return; }
            if (scenario == "bosschest" && LanWorld.StoryVisible) BossChestStory(now);
            if (LanWorld.StoryVisible && now >= nextAdvance)
            {
                nextAdvance = now + .18f; LanWorld.TestConfirmStory();
            }
            if (!LanWorld.Ready || LanWorld.StoryVisible || SceneManager.GetActiveScene().name != LanMenu.GameScene) return;
            if (lastEpoch != LanSession.RoomEpoch)
            {
                lastEpoch = LanSession.RoomEpoch; roomAt = now; rooms++; RideArrived();
                exitStage = 0;
                var campaign = LanProgress.Campaign;
                if (!campaign.restingAtCamp && campaign.chapter == 1 && campaign.ChosenSchoolBranch is NodeKind path &&
                    campaign.CurrentNode().kind == path)
                    Debug.Log($"[LanTest] synchronized branch {path} room={LanWorld.RoomId} seat={LanSession.LocalSeat}");
                Debug.Log($"[LanTest] entered {lastEpoch} {LanWorld.RoomId}");
                if (ordinal == 0 && scenario == "reconnect" && rooms == 3 && sawOffline)
                    Debug.Log("[LanTest] advanced with offline seat");
            }
            if (shots != null && shotRoom != rooms && now - roomAt > 1f)
            {
                shotRoom = rooms;
                SaveScreen($"seat{ordinal}-room{rooms}.png");
                WriteShots();
            }

            if (scenario.StartsWith("scaling", StringComparison.Ordinal)) { ScalingTick(now); return; }
            if (scenario == "indicators") { IndicatorTick(now); return; }
            if (scenario == "expiry") { ExpiryTick(now); return; }
            if (scenario == "summonfeet") { SummonFeetTick(now); return; }
            if (scenario == "numbers") { NumbersTick(now); return; }
            if (scenario == "guard") { GuardTick(now); return; }
            if (scenario == "touch") { TouchTick(now); return; }
            if (scenario == "skills") { SkillsTick(now); return; }
            if (scenario == "suits") { SuitsTick(now); return; }
            if (scenario == "guns") { GunsTick(now); return; }
            if (scenario == "forms") { FormsTick(now); return; }
            if (scenario == "formmoves") { FormMovesTick(now); return; }
            if (scenario == "visuals") { VisualsTick(now); return; }
            if (scenario == "ironfan") { IronFanTick(now); return; }
            if (scenario == "tap-walk") { TapWalkTick(now); return; }
            if (scenario == "deck") { DeckTick(now); return; }
            if (scenario == "carclaw") { CarClawTick(now); return; }
            if (scenario == "air-evade") { AirEvadeTick(now); return; }
            if (scenario == "cheats") { CheatsTick(now); return; }
            if (scenario == "maze") { MazeTick(now); return; }
            if (scenario.StartsWith("flight", StringComparison.Ordinal)) { FlightTick(now); return; }
            if (scenario == "lift") { LiftTick(now); return; }
            if (scenario == "quit") { QuitTick(now); return; }
            if (scenario == "rejoin") { BackTick(now); return; }
            if (scenario == "slow") { SlowTick(now); return; }
            if (scenario == "hud") { HudTick(now); return; }
            if (scenario == "gear") { GearTick(now); return; }
            if (scenario == "gearfx") { GearFxTick(now); return; }
            if (scenario == "gearmaze") { GearMazeTick(now); return; }
            if (scenario == "bosschest") { BossChestTick(now); return; }
            if (scenario == "crates") { CratesTick(now); return; }
            if (scenario == "mazeshift") { MazeShiftTick(now); return; }
            if (scenario == "seatvotes") { SeatVotesTick(now); return; }
            if (scenario == "firealarm") { FireAlarmTick(now); return; }
            if (scenario == "chapters23") { Chapters23Tick(now); return; }
            if (scenario == "onezi") { OneziTick(now); return; }
            if (scenario == "quay") { QuayTick(now); return; }
            if (scenario == "fun") { FunTick(now); return; }
            if (scenario == "oracle") { OracleTick(now); return; }
            if (scenario == "turing") { TuringTick(now); return; }
            if (scenario == "bystanders") { BystandersTick(now); return; }
            if (scenario == "chief") { ChiefTick(now); return; }
            if (scenario == "camplevels") { CampLevelsTick(now); return; }
            if (scenario == "shop") { ShopTick(now); return; }
            if (scenario == "camp") { CampTick(now); return; }
            if (scenario == "summons") { SummonsTick(now); return; }
            if (scenario == "walkout") { WalkOutTick(now); return; }
            if (scenario == "ammo") { AmmoTick(now); return; }
            if (scenario == "pace") { PaceTick(now); return; }
            if (scenario == "rooms") { RoomsTick(now); return; }
            if (scenario == "chest") { ChestTick(now); return; }
            if (scenario == "traps") { TrapsTick(now); return; }
            if (scenario == "pupils") { PupilsTick(now); return; }
            if (scenario == "routes") { RoutesTick(now); return; }
            if (scenario == "shadows") { ShadowsTick(now); return; }
            if (scenario == "shadowbench") { ShadowBenchTick(now); return; }
            if (scenario is "windup" or "prince") { if (scenario == "prince") PrinceWatch(); WindupTick(now); return; }
            CheckGrowth(now);
            if (scenario is "campaign" or "reconnect") GearKeptTick(now);
            if (finishing) return;
            if (guestWalkEpoch == LanSession.RoomEpoch && ordinal == 1)
            {
                LanWorld.TestInput(Vector2.up);
                return;
            }
            if (LanWorld.TrySeatState(LanSession.LocalSeat,out var pos,out int hp,out _))
            {
                if (jumpSent && pos.z > .08f) sawHeight = true;
                if (!moved && rooms == 1)
                {
                    if (now-roomAt < .3f) firstX=pos.x;
                    if (now-roomAt > .5f && pos.x > firstX + .35f) moved = true;
                }
                if (!observedDown && LanWorld.TrySeatState(1,out _,out var guestHp,out _) && guestHp == 0)
                {
                    observedDown = true;
                    if (ordinal != 0) LanSession.SendHost("qa/seen-down","");
                }
                if (LanProgress.LocalMember != null && (LanProgress.LocalMember.currency > 0 || (LanProgress.LocalRun?.Data.Currency ?? 0) > 0)) proofOfReward = true;
                if (!sentProof && moved && sawHeight && (proofOfReward || scenario=="resume") && hp>0)
                {
                    sentProof = true;
                    if (ordinal!=0) LanSession.SendHost("qa/proof","");
                }
            }
            // The opening uses real per-player movement messages; later scripted positioning accelerates long campaign tests.
            bool provingResume = scenario == "resume" && rooms == 1 && (!moved || !sawHeight);
            bool opening = rooms == 1 && (now - roomAt < 2f || provingResume);
            bool jump = opening && !LanMenu.BlocksInput && now - roomAt > .35f &&
                (!jumpSent || provingResume && !sawHeight && now >= nextProbeJump);
            if (jump) { jumpSent = true; nextProbeJump = now + .7f; }
            // One press can be lost: on a slow machine it lands low in the jump's fall, where no shot is allowed. So each seat
            // presses again until the host has seen every seat's shot (qa/fired), as a player would.
            bool tap = rooms == 1 && !openingFired && now - roomAt > .65f && now - roomAt < OpeningFireLimit && now >= nextOpeningTap && !LanMenu.BlocksInput;
            if (tap) { nextOpeningTap = now + .5f; openingFired |= scenario == "resume"; }   // nobody looks for it there
            LanWorld.TestInput(opening ? Vector2.right : Vector2.zero,
                fireTap:tap, help:ordinal == 0, jump:jump);
            if (rides) RidesWatch(now);
            if (ordinal != 0) return;
            var director=FindFirstObjectByType<LevelDirector>();
            if (!director || now-roomAt < 1.1f) return;
            if (scenario == "smoke" && ObserveEnemyChase(director, now)) return;
            if (scenario == "campaign") CampaignNote(LanProgress.Campaign);
            if (scenario == "reconnect" && rooms == 2 && director.Cleared && !rejoinVerified)
            {
                if (!disconnectRequested)
                {
                    var seat = LanSession.Slots.First(s => s.name == "Test 1");
                    var member = LanProgress.Roster.First(m => m.seat == seat.seat);
                    member.Capture(); rejoinSeat = seat.seat; beforeCurrency = member.currency; beforeGear = JsonUtility.ToJson(member.gear);
                    disconnectRequested = true; Debug.Log("[LanTest] disconnect now");
                }
                if (!sawOffline) return;
            }
            if (scenario == "reconnect" && rooms == 3 && !rejoinVerified) return;
            // A recovered offer can briefly occupy the UI in camp. Give every peer time to
            // perform and observe the opening movement and jump before leaving that room.
            if (scenario == "resume" && rooms == 1 && (!sentProof || proofs.Count < count - 1 || opening)) return;   // the opening's step right would walk the host out of the door again
            if (rooms==1 && scenario!="resume")
            {
                if (now-roomAt < 2.2f) return;
                var guest=LanWorld.ForSeat(1); var helper=LanWorld.ForSeat(0);
                if (!guest || !helper) return;
                if (!downed)
                {
                    foreach (var player in LanSession.Slots)
                        if (LanWorld.ForSeat(player.seat).ShotsFired <= 0)
                        {
                            if (now - roomAt > OpeningFireLimit + 1f) Fail($"opening fire missing at seat {player.seat} after {now - roomAt:0} s of presses");
                            return;
                        }
                    openingFired = true; LanSession.Broadcast("qa/fired", "");
                    Debug.Log($"[LanTest] every seat's opening shot seen {now - roomAt:0.0} s into the room");
                    guest.Body.x=helper.Body.x; guest.Body.depth=helper.Body.depth;
                    guest.ApplyDamage(10000,new HitInfo{tick=true},null); downed = !guest.IsAlive;
                    downAt = now;
                }
                if (!rescued)
                {
                    if (downed && interruptedAt == 0 && now - downAt > 1f)
                    {
                        int hits = helper.HitsTaken;
                        helper.ApplyDamage(1, new HitInfo { tick=true }, null);
                        if (helper.HitsTaken <= hits) { Fail("rescue interruption did not hit the helper"); return; }
                        interruptedAt = now;
                    }
                    if (!downed || !guest.IsAlive) return;
                    if (interruptedAt == 0 || now - interruptedAt < 1.85f ||
                        guest.Hp != Mathf.CeilToInt(guest.maxHp*.3f) || downWitnesses.Count < count-1)
                    { Fail("interrupted rescue timer, revived health or peer observations disagree"); return; }
                    rescued=true; Debug.Log("[LanTest] rescue verified");
                }
            }
            // The orchestrator kills the host after the first permanent reward is durable. Keep peers in the
            // completed room until the genuine disconnect callback reaches the lobby.
            if (scenario == "host-crash" && FirstPermanentReward(director)) return;
            if (roomWon(director))
            {
                if (stage==0) { stage=1; Debug.Log("[LanTest] verifying peer results"); }
                if (proofs.Count < count-1 || !sentProof) return;
                if (finishAcks.Count == count-1) { if (!rides || RidesDone()) Pass(); return; }
                if (LanProgress.CanAdvance && now >= nextAdvance)
                {
                    LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                    nextAdvance = now + .4f;
                }
                return;
            }
            if (rides && !director.Cleared && director.CampaignBoss && RidesHold(director, now)) return;   // the boss waits while he rides
            if (!director.Cleared)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                    {
                        if (scenario == "cycle2" && enemy.isBoss && !bossLogged)
                        {
                            bossLogged = true;
                            Debug.Log($"[LanTest] playthrough {LanProgress.Campaign.playthrough} boss {enemy.clipPrefix} hp {enemy.maxHp}");
                        }
                        DamageSystem.Deal(new DamagePacket {attacker=LanWorld.ForSeat(0),owner=LanWorld.ForSeat(0),
                            min=99999,max=99999,noCrit=true,reaction=new HitInfo{tick=true}},enemy);
                    }
            }
            if (!director.Cleared || !LanProgress.CanAdvance || (rooms == 2 && now-roomAt <= 3f)) return;
            if (rooms == 1 && scenario != "resume" && !StudyRound(now)) return;
            if (rides && rooms > 1 && !LanProgress.Campaign.restingAtCamp && RidesHold(director, now)) return;
            if (LanProgress.Campaign.FirstChapterPracticeRoom)
            {
                DriveSchoolExit(now);
                return;
            }
            if (director.MazeDoorsActive && scenario == "campaign") { CampaignMazeDoor(LanProgress.Campaign); return; }
            if (director.MazeDoorsActive)
            {   // the save may stand in a dead end: its one door leads back through rooms already open (ScalingMazeDoor)
                if (scenario == "resume") ScalingMazeDoor(LanProgress.Campaign, director); else DriveMazeDoor();
                return;
            }
            foreach (var slot in LanSession.Slots)
            {
                var actor = LanWorld.ForSeat(slot.seat);
                if (slot.online && actor && actor.IsAlive) LevelDirector.StandAtExit(actor);
            }
        }

        // Host, first cleared room. Each hero walks over the piles only it can see (the real pickup path); then the host
        // tops every backpack up to its seat's next core level, and waits until every machine has sent its own study
        // request and seen exactly one new level come back (CheckGrowth). Nobody leaves the room before that.
        bool StudyRound(float now)
        {
            if (studyDone) return true;
            if (studyPhase == 0) { studyPhase = 1; studyPhaseAt = now; }
            if (studyPhase == 1)
            {
                int left = 0;
                foreach (var slot in LanSession.Slots)
                {
                    var actor = LanWorld.ForSeat(slot.seat);
                    if (!slot.online || !actor || !actor.IsAlive) continue;
                    var own = LanProgress.TestDropsFor(slot.seat);
                    if (own.Count == 0) continue;
                    left += own.Count;
                    actor.Teleport(own[0].x, own[0].depth, 1f);
                }
                if (left > 0)
                {
                    if (now - studyPhaseAt > 8f) Fail(left + " own drops were never picked up");
                    return false;
                }
                foreach (var slot in LanSession.Slots)
                    if (slot.online && !LanProgress.TestTopUpCore(slot.seat)) { Fail("could not top up seat " + slot.seat); return false; }
                Debug.Log("[LanTest] every seat picked up its own drops; backpacks topped up for one core level");
                studyPhase = 2; studyPhaseAt = now;
                return false;
            }
            int online = LanSession.Slots.Count(s => s.online);
            if (grown.Count < online)
            {
                if (now - studyPhaseAt > 30f) Fail($"only {grown.Count}/{online} seats studied in the first room");
                return false;
            }
            Debug.Log($"[LanTest] all {online} seats studied their own core");
            studyDone = true;
            return true;
        }

        void DriveSchoolExit(float now)
        {
            var walker = LanSession.Slots.FirstOrDefault(slot => slot.online && slot.name == "Test 1");
            if (walker == null) return;
            if (exitStage == 0)
            {
                // A guest is in the doorway, but the host is still two metres from the gathering area.
                foreach (var slot in LanSession.Slots)
                {
                    var actor = LanWorld.ForSeat(slot.seat);
                    if (!slot.online || !actor || !actor.IsAlive) continue;
                    float x = slot.seat == 0 ? LevelDirector.ExitX - 3f : LevelDirector.ExitX;
                    float depth = slot.seat == walker.seat ? DepthBody.MaxDepth : 1f;
                    actor.Teleport(x, depth, 1f);
                }
                exitStageAt = now; exitStage++;
            }
            else if (exitStage == 1 && now - exitStageAt > .7f)
            {
                // Now everyone has gathered on the right edge, but nobody is in the upper doorway.
                LevelDirector.StandAtExit(LanWorld.ForSeat(walker.seat), 3f);
                LevelDirector.StandAtExit(LanWorld.ForSeat(0), 1f);
                Debug.Log("[LanTest] guest in doorway waited for host; party gathered below upper exit");
                exitStageAt = now; exitStage++;
            }
            else if (exitStage == 2 && now - exitStageAt > 1.4f)
            {
                if (LanProgress.Campaign.ChosenSchoolBranch.HasValue && scenario != "resume")
                { Fail("practice room disclosed the random destination before entry"); return; }
                Debug.Log("[LanTest] guest walking into upper exit; host remains at front");
                LanSession.Broadcast("qa/walk-up", LanSession.RoomEpoch.ToString());
                exitStage++;
            }
        }

        // Rooms no longer stop for a draft. Once a room is clear, each seat studies whatever its resources allow,
        // repeating its request until the host's inventory shows the new level exactly once.
        void CheckGrowth(float now)
        {
            var member = LanProgress.LocalMember;
            var growth = member?.growth;
            if (growth == null) { Fail("missing campaign growth for local seat"); return; }
            string hero = CharacterDef.Roster[member.character].id;
            int main = SkillLoadout.OpenRoute(hero);   // the host tops up the main route's core (TestTopUpCore)
            if (offeredRoom != null)
            {
                int level = growth.Level(main, growthStage);
                if (level > growthLevel + 1) { Fail("study applied twice at seat " + member.seat); return; }
                if (level == growthLevel + 1)
                {
                    Debug.Log($"[LanTest] growth seat={member.seat} hero={hero} stage={growthStage} Lv{level}");
                    offeredRoom = null;
                    if (LanSession.IsHost) grown.Add(member.seat); else LanSession.SendHost("qa/grown", "");
                    return;
                }
            }
            else
            {
                var level = FindAnyObjectByType<LevelDirector>();
                if (!level || !level.StudyOpen) return;
                growthStage = -1;
                for (int stage = 0; stage < RunSkillGrowth.Stages && growthStage < 0; stage++)
                    if (growth.StudyBlock(hero, main, stage) == null) growthStage = stage;
                if (growthStage < 0) return;
                offeredRoom = "study";
                growthLevel = growth.Level(main, growthStage);
                nextGrowthSend = 0;
            }
            if (now < nextGrowthSend) return;
            nextGrowthSend = now + 2f;
            if (!LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Study, growthStage, main)) { Fail("study request rejected locally"); return; }
            // A guest may repeat the request before the host's snapshot arrives; the expected level makes it a no-op.
            if (!LanSession.IsHost) LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Study, growthStage, main);
        }

        void IndicatorTick(float now)
        {
            if (ordinal == 0)
            {
                if (stage == 0)
                {
                    var level = FindFirstObjectByType<LevelDirector>();
                    Enemy.AiPaused = true;
                    level.Player.Teleport(0f, 1f, 1f);
                    warningBoss = level.SpawnBoss(4f, 3f, "eelbattery");
                    warningBoss.BeginBossMove(BossCatalog.TwoLanes);
                    stage++;
                }
                else if (stage == 1 && sawBands.Count == count - 1)
                {
                    warningBoss.Teleport(4f, 3f);
                    warningBoss.BeginBossMove(Array.Find(warningBoss.bossDef.moves, m => m.kind == BossMoveKind.Slam));
                    stage++;
                }
                else if (stage == 2 && sawEllipse.Count == count - 1)
                {
                    warningBoss.Teleport(4f, 3f);
                    stage++;
                }
                if (stage == 3 && proofs.Count == count - 1 && now >= nextAdvance)
                {
                    nextAdvance = now + .3f;
                    LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                }
                if (stage == 3 && finishAcks.Count == count - 1) Pass();
                return;
            }
            var warnings = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.sprite &&
                AttackFootprint.IsMarker(r.sprite.name) && !r.sprite.name.StartsWith("shape-ThreatW", StringComparison.Ordinal) &&   // 电鳗电池's water lies there all the time
                r.sharedMaterial.shader.name == "Scholay/GroundWarning" &&
                !r.GetComponent<FloorDecal.Ghost>()).ToArray();   // not the print of an ended warning fading out
            if (stage == 0 && warnings.Length == 2 && warnings.All(r => r.sprite.name == "shape-ThreatCurrent") &&
                !warnings[0].bounds.Intersects(warnings[1].bounds))   // two of the floor's three lines, whatever the room's depth
            { LanSession.SendHost("qa/bands", ""); Debug.Log("[LanTest] two electric bands, open seam"); stage++; }
            else if (stage == 1 && warnings.Length == 1 && warnings[0].sprite.name == "shape-ThreatEllipse")
            { LanSession.SendHost("qa/ellipse", ""); Debug.Log("[LanTest] old bands cleared, ellipse rendered"); stage++; }
            else if (stage == 2 && warnings.Length == 0 && warningEnds >= 3)
            {
                sentProof = true; LanSession.SendHost("qa/proof", ""); stage++;
                Debug.Log("[LanTest] all three warning ends received, no remaining replica");
            }
        }

        bool FirstPermanentReward(LevelDirector director) => director.Cleared &&
            (director.Node.kind == NodeKind.Elite || director.Node.kind == NodeKind.Boss);

        int mazeDoorEpoch = -1;

        /// Somebody still hangs on the ladder or the claw: a hero put elsewhere now would be back at its ladder on landing.
        static bool OnLift()
        {
            foreach (var slot in LanSession.Slots) if (SkyLift.Holding(LanWorld.ForSeat(slot.seat))) return true;
            return false;
        }

        /// A cleared maze room (phase 2 on): the host stands in the door on the way to the nearest challenge room (cycle2: the
        /// chapter's boss room) and the others in the middle, so the door vote takes the party on (the old school route's right-hand exit is gone).
        void DriveMazeDoor()
        {
            if (mazeDoorEpoch == LanSession.RoomEpoch) return;
            if (OnLift()) return;
            var s = LanProgress.Campaign;
            var adj = s.MazeAdjacency();
            string goal = scenario == "cycle2" ? "王" : "挑";
            var dist = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var cell in adj.Keys)
                if (s.MazeCode(cell) == goal && !s.MazeIsCleared(cell))
                    foreach (var kv in MazeDeal.Distances(adj, cell))
                        if (!dist.TryGetValue(kv.Key, out var d) || kv.Value < d) dist[kv.Key] = kv.Value;
            var doors = s.MazeOpenDoors().FindAll(d => goal == "王" || s.MazeCode(d.to) != "王");
            if (doors.Count == 0) { Fail("no door out of " + s.MazeCell + " but the boss's"); return; }
            int Far((CampaignState.MazeSide side, string to) d) => dist.TryGetValue(d.to, out var v) ? v : 999;
            doors.Sort((x, y) => Far(x).CompareTo(Far(y)));
            var door = doors[0];
            Gather();
            var spot = LevelDirector.MazeDoorSpot(door.side);
            LanWorld.ForSeat(0).Teleport(spot.x, spot.y, 1f);
            mazeDoorEpoch = LanSession.RoomEpoch;
            Debug.Log($"[LanTest] maze door: {s.MazeCell} → {door.to} ({s.MazeCode(door.to)})");
        }

        bool roomWon(LevelDirector director)
        {
            if (scenario=="resume") return rooms>=2 && director.Cleared;
            if (scenario=="campaign") return LanProgress.Campaign.playthrough >= 2 && director.Cleared;   // one playthrough, back in the camp
            if (scenario == "cycle2") return director.Node.kind == NodeKind.Boss && director.Cleared;
            return FirstPermanentReward(director);
        }
    }
}
#endif
