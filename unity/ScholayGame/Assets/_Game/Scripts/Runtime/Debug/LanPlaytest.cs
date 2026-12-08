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
        bool jumpSent, openingFireSent, sawHeight;
        float downAt, interruptedAt, nextProbeJump;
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
            var args = Environment.GetCommandLineArgs();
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
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 35;
            ordinal = int.Parse(Arg("-lanTestSeat")); count = int.Parse(Arg("-lanTestCount", "2"));
            port = ushort.Parse(Arg("-lanTestPort", "7777")); scenario = Arg("-lanTestScenario", "smoke");
            if (scenario == "school-route") BeginMotionTrace();
            slot = Arg("-lanTestSlot", "lan-acceptance"); address = Arg("-lanTestHost", "127.0.0.1");
            rejoining = Array.IndexOf(Environment.GetCommandLineArgs(), "-lanTestRejoin") >= 0;
            moved = rejoining;
            shots = Arg("-lanTestShots");
            sawHeight = moved;
            deadline = Time.realtimeSinceStartup + (scenario == "campaign" ? 1150 : 230);
            LanSession.Message += Handle;
            if (ordinal != 0) return;
            if (!LanProgress.HostLoad(slot)) { Fail("could not load isolated slot"); return; }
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
            if (scenario == "skills") HandleSkills(sender, kind, payload);
            if (scenario == "forms") HandleForms(sender, kind, payload);
            if (scenario == "visuals") HandleVisuals(sender, kind, payload);
            if (scenario == "ironfan") HandleIronFan(sender, kind, payload);
            if (kind == "qa/walk-up" && sender == 0 && ordinal == 1 && int.TryParse(payload, out int epochToWalk))
                guestWalkEpoch = epochToWalk;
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
        void SaveScreen(string file, float? centerX = null)
        {
            System.IO.Directory.CreateDirectory(shots);
            string path = System.IO.Path.Combine(shots, file);
            if (!Application.isBatchMode) { ScreenCapture.CaptureScreenshot(path); return; }
            var cam = Camera.main;
            if (!cam) return;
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
            if (centerX.HasValue) cam.transform.position = new Vector3(centerX.Value, home.y, home.z);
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
            if (!LanSession.InGame)
            {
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
                    LanSession.Configure(scenario == "forms" ? (mine.seat + 2) % CharacterDef.Roster.Count : mine.seat);
                else if (mine != null && mine.online && !mine.ready) LanSession.Ready(true);
                if (ordinal == 0 && LanSession.Slots.Count(s=>s.online) == count && LanSession.CanStart) LanSession.StartGame();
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
                    rejoinVerified = true; Debug.Log("[LanTest] rejoin verified");
                }
            }
            if (LanWorld.StoryVisible && now >= nextAdvance)
            {
                nextAdvance = now + .18f; LanWorld.TestConfirmStory();
            }
            if (!LanWorld.Ready || LanWorld.StoryVisible || SceneManager.GetActiveScene().name != LanMenu.GameScene) return;
            if (lastEpoch != LanSession.RoomEpoch)
            {
                lastEpoch = LanSession.RoomEpoch; roomAt = now; rooms++;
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
            if (scenario == "skills") { SkillsTick(now); return; }
            if (scenario == "forms") { FormsTick(now); return; }
            if (scenario == "visuals") { VisualsTick(now); return; }
            if (scenario == "ironfan") { IronFanTick(now); return; }
            CheckGrowth(now);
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
            bool tap = opening && now - roomAt > .65f && !openingFireSent;
            if (tap) openingFireSent = true;
            LanWorld.TestInput(opening ? Vector2.right : Vector2.zero,
                fireTap:tap, help:ordinal == 0, jump:jump);
            if (ordinal != 0) return;
            var director=FindFirstObjectByType<LevelDirector>();
            if (!director || now-roomAt < 1.1f) return;
            if (scenario == "school-route" && ObserveSchoolEnemies(director, now)) return;
            if (scenario == "reconnect" && rooms == 2 && director.Cleared && !rejoinVerified)
            {
                if (!disconnectRequested)
                {
                    var seat = LanSession.Slots.First(s => s.name == "Test 1");
                    var member = LanProgress.Roster.First(m => m.seat == seat.seat);
                    member.Capture(); rejoinSeat = seat.seat; beforeCurrency = member.currency;
                    disconnectRequested = true; Debug.Log("[LanTest] disconnect now");
                }
                if (!sawOffline) return;
            }
            if (scenario == "reconnect" && rooms == 3 && !rejoinVerified) return;
            // A recovered offer can briefly occupy the UI in camp. Give every peer time to
            // perform and observe the opening movement and jump before leaving that room.
            if (scenario == "resume" && rooms == 1 && (!sentProof || proofs.Count < count - 1)) return;
            if (rooms==1 && scenario!="resume")
            {
                if (now-roomAt < 2.2f) return;
                var guest=LanWorld.ForSeat(1); var helper=LanWorld.ForSeat(0);
                if (!guest || !helper) return;
                if (!downed)
                {
                    foreach (var player in LanSession.Slots)
                        if (LanWorld.ForSeat(player.seat).ShotsFired <= 0) { Fail("opening fire missing at seat " + player.seat); return; }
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
                if (finishAcks.Count == count-1) { Pass(); return; }
                if (LanProgress.CanAdvance && now >= nextAdvance)
                {
                    LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                    nextAdvance = now + .4f;
                }
                return;
            }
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
            if (LanProgress.Campaign.FirstChapterPracticeRoom)
            {
                DriveSchoolExit(now);
                return;
            }
            foreach (var slot in LanSession.Slots)
            {
                var actor = LanWorld.ForSeat(slot.seat);
                if (slot.online && actor && actor.IsAlive) actor.Body.x = LevelDirector.ExitX;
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
                LanWorld.ForSeat(walker.seat).Teleport(LevelDirector.ExitX, 3f, 1f);
                LanWorld.ForSeat(0).Teleport(LevelDirector.ExitX, 1f, 1f);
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
                    warningBoss.BeginBossMove(Array.Find(warningBoss.bossDef.moves, m => m.kind == BossMoveKind.Lanes));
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
                AttackFootprint.IsMarker(r.sprite.name) && r.sharedMaterial.shader.name == "Scholay/GroundWarning").ToArray();
            if (stage == 0 && warnings.Length == 2 && warnings.All(r => r.sprite.name == "shape-ThreatCurrent") &&
                warnings.All(r => !r.bounds.Contains(new Vector3(0, DepthBody.ScreenY(2f), 0))))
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

        bool roomWon(LevelDirector director)
        {
            if (scenario=="resume") return rooms>=2 && director.Cleared;
            if (scenario=="campaign") return LanProgress.Campaign.playthrough >=4 && LanProgress.Campaign.hiddenCleared
                && LanProgress.Campaign.chapter == 1 && director.Cleared;
            if (scenario == "school-route" || scenario == "cycle2") return director.Node.kind == NodeKind.Boss && director.Cleared;
            return FirstPermanentReward(director);
        }
    }
}
#endif
