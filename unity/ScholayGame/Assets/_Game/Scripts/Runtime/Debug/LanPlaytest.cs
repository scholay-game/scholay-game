#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    // Started only by scripts/lan_playtest.py in isolated player profiles. All peers use the real LAN session.
    public sealed class LanPlaytest : MonoBehaviour
    {
        int ordinal, count, rooms, stage, lastEpoch = -1;
        ushort port;
        string scenario, slot, address;
        float deadline, nextLobby, nextAdvance, roomAt, finishAt, lastReport, firstX;
        bool everStarted, sentProof, finishing, moved, rescued, downed, observedDown, proofOfReward;
        bool disconnectRequested, sawOffline, rejoinVerified;
        bool jumpSent, openingFireSent, sawHeight;
        float downAt, interruptedAt;
        int rejoinSeat, beforeCurrency;
        // `-lanTestShots <dir>`: each seat saves its screen once per room, so host and guest HUDs can be compared
        string shots; int shotRoom;
        readonly HashSet<int> proofs = new HashSet<int>();
        readonly HashSet<int> finishAcks = new HashSet<int>();
        readonly HashSet<int> downWitnesses = new HashSet<int>();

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
            slot = Arg("-lanTestSlot", "lan-acceptance"); address = Arg("-lanTestHost", "127.0.0.1");
            moved = Array.IndexOf(Environment.GetCommandLineArgs(), "-lanTestRejoin") >= 0;
            shots = Arg("-lanTestShots");
            sawHeight = moved;
            deadline = Time.realtimeSinceStartup + (scenario == "campaign" ? 1150 : 230);
            LanSession.Message += Handle;
            if (ordinal != 0) return;
            if (!LanProgress.HostLoad(slot)) { Fail("could not load isolated slot"); return; }
            var roster = LanProgress.Roster.Select(m=>new LanSlot {seat=m.seat, playerId=m.playerId, character=m.character, name=m.name}).ToArray();
            if (!LanSession.Host("Test 0", roster, port)) { Fail("Host: " + LanSession.Status); return; }
            Debug.Log("[LanTest] HOST LISTENING");
        }
        void OnDestroy() { LanSession.Message -= Handle; }

        void Handle(int sender, string kind, string payload)
        {
            if (kind == "qa/seen-down" && LanSession.IsHost) downWitnesses.Add(sender);
            if (kind == "qa/proof" && LanSession.IsHost) proofs.Add(sender);
            if (kind == "qa/end" && !LanSession.IsHost && sender == 0)
            {
                if (!sentProof) { Fail("host completed without local replica proof"); return; }
                string[] fields = payload.Split('|');
                if (fields.Length != 3 || !int.TryParse(fields[0], out int epoch) ||
                    !int.TryParse(fields[2], out int points) || epoch != LanSession.RoomEpoch ||
                    fields[1] != LanWorld.RoomId || LanProgress.SkillPoints != points) return;
                LanSession.SendHost("qa/end-ack", ""); Pass();
            }
            if (kind == "qa/end-ack" && LanSession.IsHost) finishAcks.Add(sender);
        }

        void Fail(string reason)
        {
            if (finishing) return;
            finishing = true; Debug.LogError("[LanTest] FAIL " + reason); Application.Quit(1);
        }
        void Pass()
        {
            if (finishing) return;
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
                if (mine != null && mine.online && mine.character < 0) LanSession.Configure(mine.seat);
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
                Debug.Log($"[LanTest] entered {lastEpoch} {LanWorld.RoomId}");
            }
            if (shots != null && shotRoom != rooms && now - roomAt > 1f)
            {
                shotRoom = rooms;
                System.IO.Directory.CreateDirectory(shots);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shots, $"seat{ordinal}-room{rooms}.png"));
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
            bool opening = rooms == 1 && now - roomAt < 2f;
            bool jump = opening && now - roomAt > .35f && !jumpSent;
            if (jump) jumpSent = true;
            bool tap = opening && now - roomAt > .65f && !openingFireSent;
            if (tap) openingFireSent = true;
            LanWorld.TestInput(opening ? Vector2.right : Vector2.zero,
                fireTap:tap, help:ordinal == 0, jump:jump);
            if (ordinal != 0) return;
            var director=FindFirstObjectByType<LevelDirector>();
            if (!director || now-roomAt < 1.1f) return;
            if (scenario == "reconnect" && rooms == 2 && director.Cleared && !rejoinVerified)
            {
                if (!disconnectRequested)
                {
                    var seat = LanSession.Slots.First(s => s.name == "Test 1");
                    var member = LanProgress.Roster.First(m => m.seat == seat.seat);
                    member.Capture(); rejoinSeat = seat.seat; beforeCurrency = member.currency;
                    disconnectRequested = true; Debug.Log("[LanTest] disconnect now");
                }
                return;
            }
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
                        DamageSystem.Deal(new DamagePacket {attacker=LanWorld.ForSeat(0),owner=LanWorld.ForSeat(0),
                            min=99999,max=99999,noCrit=true,reaction=new HitInfo{tick=true}},enemy);
            }
            if (director.Cleared && LanProgress.CanAdvance && (rooms!=2 || now-roomAt > 3))
                foreach (var s in LanSession.Slots)
                {
                    var actor=LanWorld.ForSeat(s.seat);
                    if (s.online && actor && actor.IsAlive) actor.Body.x=LevelDirector.ExitX;
                }
        }

        bool roomWon(LevelDirector director)
        {
            if (scenario=="resume") return rooms>=2 && director.Cleared;
            if (scenario=="campaign") return LanProgress.Campaign.playthrough >=4 && LanProgress.Campaign.hiddenCleared
                && LanProgress.Campaign.chapter == 1 && director.Cleared;
            return rooms>=3 && director.Cleared;
        }
    }
}
#endif
