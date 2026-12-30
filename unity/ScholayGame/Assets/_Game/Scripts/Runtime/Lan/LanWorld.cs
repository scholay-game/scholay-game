using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    // Only the host creates gameplay components. On guests the scene contains room art and read-only visual replicas.
    [DefaultExecutionOrder(-150)]
    public sealed partial class LanWorld : MonoBehaviour
    {
        internal static LanWorld Current { get; private set; }
        internal static LevelDirector Level => Current ? Current.level : null;
        internal static bool HostWorld => Current && LanSession.Active && LanSession.IsHost;
        /// The room's imported clips, on the host and on guests alike (guests look frames up in it by name).
        internal static GameAssets Assets => Current && Current.level ? Current.level.assets : null;
        bool developerStudyRoom;
        internal static bool DeveloperStudyRoom => LanSession.Active &&
            (LanSession.IsHost ? DeveloperSkillAccess.Enabled : Current && Current.baseline ? Current.developerStudyRoom : LanSession.DeveloperStudyLobby);
        public bool Playing { get; private set; }
        /// The players a room's enemies are counted and scaled for (CoopScaling): those online when it began, fewer once
        /// someone has left the run, or has been gone for DropGrace seconds (FitParty). It never grows inside a room: whoever
        /// comes back counts again from the next one.
        public int PartySize { get; private set; } = 1;
        readonly PlayerController[] players = new PlayerController[4];
        readonly SeatInput[] controls = { new(), new(), new(), new() };
        readonly bool[] loaded = new bool[4], confirmed = new bool[4], skips = new bool[4], connected = new bool[4];
        readonly float[] rescueTime = new float[4];
        readonly int[] rescueTarget = { -1,-1,-1,-1 }, rescueHits = new int[4];
        LevelDirector level;
        bool baseline, sceneLeaving, started, wipe;
        float helloAt, nextSnapshot, storySince, wipeAt;
        int storyIndex = -1, snapshotTick, myMoveSeq, myEdgeSeq, padSlot;
        float nextInput;
        LanRoomState remote;
        readonly HashSet<int> knownOnline = new();

        [Serializable] sealed class RoomData { public int epoch; public string room, label, progress; public bool developerStudy; }
        [Serializable] sealed class Stamp { public int epoch, index, camp; }
        [Serializable] sealed class InputData
        {
            public int epoch, seq, page = -1, slot = -1, pad;
            public float x, d;
            public int holds;
            public bool cursor,cancelAim;
            public Vector2 ground;
            public bool fire, firePress, fireRelease, fireCancel, help, interact, ride, jump, hop, melee, meleeHeld;
            public bool hopHeld;   // L held: 空中 L keeps its evade going while it is (PlayerController.AirEvade, coop25)
            public bool assist;   // this player's 连点辅助 setting
            public bool touch;   // played by touch: no 搓招 is read off the walking (an older host ignores it)
            public int motion;   // touch: the thumb's 搓招, read on its own machine and sent with the button (TouchMotion.Pack)
            public int chord = -1;   // J+L or K+L judged on the sender's machine: the row slot, sent with the second key
        }
        sealed class SeatInput
        {
            internal int moveSeq, edgeSeq;
            internal Vector2 move; internal bool fire, help, meleeHeld, hopHeld, assist, vehicleUsedForHold;
            internal int holds;
            internal Vector2? ground;
            internal float lastMove;
            internal void Clear() { move = Vector2.zero; fire = help = meleeHeld = hopHeld = vehicleUsedForHold = false; holds=0; ground=null; }
        }

        internal void Attach(LevelDirector director)
        {
            Current = this; level = director;
            SkyLift.ShowFor = actor => !LanSession.Active || !Current || actor.LanSeat < 0 || Current.CellOf(actor.LanSeat) == Current.LocalCell;
            RefreshRoster();
            LanSession.Changed += RefreshRoster;
            LanSession.Message += Receive;
            if (LanSession.IsHost) CombatEvents.Hit += SendHit;
        }

        void OnDestroy()
        {
            if (!LanSession.IsHost) for(int i=0;i<4;i++) VehicleDetonationPreview.Hide(i);
            LanSession.Message -= Receive;
            CombatEvents.Hit -= SendHit;
            LanSession.Changed -= RefreshRoster;
            if (Current == this) Current = null;
        }

        static bool Valid(int seat) => seat >= 0 && seat < 4;
        internal static bool Online(int seat) => Current && Valid(seat) && Current.connected[seat];
        void RefreshRoster()
        {
            Array.Clear(connected, 0, connected.Length);
            foreach (var slot in LanSession.Slots)
                if (slot != null && Valid(slot.seat)) connected[slot.seat] = slot.online;
        }
        internal static bool Available(PlayerController actor) => actor && actor.IsAlive && actor.gameObject.activeInHierarchy;
        internal static bool BlocksActor(PlayerController actor) => !Current || !Current.Playing || Current.sceneLeaving || Current.wipe ||
            (Current.level.Story && Current.level.Story.Showing) || !Online(actor.LanSeat) || SkyLift.Holding(actor);
        internal static void HealAlly(PlayerController caster)
        {
            var best = caster; float ratio = caster.Hp / (float)caster.maxHp;
            foreach (var p in Current.players)
            {
                if (!Available(p) || Mathf.Abs(p.X-caster.X)>3f || Mathf.Abs(p.Depth-caster.Depth)>1f) continue;
                float hp = p.Hp / (float)p.maxHp;
                if (hp < ratio) { best = p; ratio = hp; }
            }
            ((ICombatant)best).Heal(25);
        }

        internal void SpawnParty()
        {
            foreach (var slot in LanSession.Slots)
            {
                if (slot == null || !Valid(slot.seat) || slot.character < 0 || slot.character >= CharacterDef.Roster.Count) continue;
                var p = level.SpawnPlayer(slot.seat, slot.character);
                players[slot.seat] = p; p.LanSeat = slot.seat; p.keyboardEnabled = false;
                int seat = slot.seat;
                p.Notice += msg => { notices[seat] = msg; noticeSeqs[seat]++; };
                LanProgress.Bind(slot.seat, p);
                level.PlaceAtMazeArrival(p, slot.seat);
                SetPresence(p, slot.online);
            }
        }
        internal void BeginLoading()
        {
            started = true;
            if (LanSession.IsHost) { loaded[0] = true; baseline = true; }
            else RequestRoom();
        }
        void RequestRoom()
        {
            helloAt = Time.unscaledTime + 1f;
            LanSession.SendHost("world.hello", "{}");
        }
        RoomData RoomMessage()
        {
            return new RoomData { epoch = LanSession.RoomEpoch, room = level.CurrentRoom, label = level.RoomLabel,
                progress = LanProgress.MakeSnapshot(),developerStudy=DeveloperStudyRoom };
        }
        bool AllOnline(bool[] votes)
        {
            for (int i=0;i<players.Length;i++)
                if (players[i] && Online(i) && !votes[i]) return false;
            return true;
        }

        void Receive(int seat, string kind, string json)
        {
            // the room's own messages (world.*), the maze's (maze.*: the door vote, the ladders, who stands where) and the
            // rooms' play (room.*: 挑战房 …, LanWorld.Rooms)
            if (!started || !LanSession.Active ||
                !(kind.StartsWith("world.", StringComparison.Ordinal) || kind.StartsWith("maze.", StringComparison.Ordinal) ||
                  kind.StartsWith("room.", StringComparison.Ordinal))) return;
            if (kind == "room.fish") { if (LanSession.IsHost && !sceneLeaving && Valid(seat) && seat != 0 && Online(seat)) FunFishing.ReceiveAngler(seat, json); return; }   // a guest's own cast
            if (kind.StartsWith("room.", StringComparison.Ordinal)) { if (seat == 0 && !sceneLeaving) ReceiveRoom(kind, json); return; }
            if (LanSession.IsHost)
            {
                if (sceneLeaving || !Valid(seat) || seat == 0 || !Online(seat) || !players[seat]) return;
                if (kind == "world.hello")
                {
                    // A reconnecting client can restart input sequence numbers on the same seat.
                    loaded[seat] = false;
                    controls[seat] = new SeatInput();
                    players[seat].ResetLanInput();
                    LanSession.SendSeat(seat,"world.room",JsonUtility.ToJson(RoomMessage()));
                }
                else if (kind == "world.loaded")
                {
                    var stamp = JsonUtility.FromJson<Stamp>(json);
                    if (stamp != null && stamp.epoch == LanSession.RoomEpoch) 
                    {
                        loaded[seat] = true; SendCells(seat);
                        LanProgress.SeatCampLevel(seat, stamp.camp);
                        if (Playing && level.StallHere) LanProgress.OpenStalls(level.Node.chapter.number);   // it came in late
                    }
                }
                else if (kind == "world.story")
                {
                    var s = JsonUtility.FromJson<Stamp>(json);
                    if (s.epoch == LanSession.RoomEpoch && level.Story && level.Story.Showing)
                    {
                        if (s.index == SkipIndex) skips[seat] = true;
                        else if (s.index == storyIndex) confirmed[seat] = true;
                    }
                }
                else if (kind == "world.move" || kind == "world.edge")
                {
                    if (!Playing || !loaded[seat] || BlocksActor(players[seat])) return;
                    Input(seat, JsonUtility.FromJson<InputData>(json), kind == "world.edge");
                }
                else if (kind == "world.leaving") SeatClimbsOut(seat);
                else if (kind == "world.flightskip")
                {
                    var stamp = JsonUtility.FromJson<Stamp>(json);
                    if (stamp != null && stamp.epoch == LanSession.RoomEpoch && CampFlight.Running) flightSkips[seat] = true;
                }
                else if (kind == "world.cheat") QuickCheats.Receive(seat, json);   // F2 / F3 five times (锁血, 加经费)
                else if (kind == "maze.scope") ReceiveScopeVote(seat, json);
                else if (kind == "maze.gear") GearMaze.Receive(seat, json);   // 空白支票
                return;
            }
            if (seat != 0 || sceneLeaving) return;
            if (kind == "world.room")
            {
                var data = JsonUtility.FromJson<RoomData>(json);
                if (data.epoch < LanSession.RoomEpoch) return;
                if (baseline && data.epoch != LanSession.RoomEpoch) { ChangeRoom(data); return; }
                LanSession.RoomEpoch = data.epoch;
                developerStudyRoom=data.developerStudy;
                if (!baseline)
                {
                    LanProgress.ApplySnapshot(data.progress);
                    level.LoadRemoteRoom(data.room, data.label);
                    baseline = true;
                }
                LanSession.SendHost("world.loaded",JsonUtility.ToJson(new Stamp { epoch=data.epoch, camp=CampLevels.Level }));
            }
            else if (kind == "world.change")
            {
                var data = JsonUtility.FromJson<RoomData>(json);
                if (data.epoch > LanSession.RoomEpoch) ChangeRoom(data);
            }
            else if (kind == "maze.vote") { if (baseline) ReceiveVote(json); }
            else if (kind == "maze.lift") { if (baseline) ReceiveLift(json); }
            else if (kind == "world.flight") { if (baseline) ReceiveFlight(json); }
            else if (kind == "world.plane") { if (baseline) ReceivePlane(json); }
            else if (kind == "maze.cells") { if (baseline) ReceiveCells(json); }
            else if (kind == "maze.flood") { if (baseline) MazeFlood.Receive(level, json); }
            else if (kind == "maze.turing") { if (baseline) MazeTuring.Receive(json); }
            else if (baseline) ReceiveSnapshot(kind, json);
        }
        void ChangeRoom(RoomData data)
        {
            sceneLeaving = true; Playing = false; LanSession.RoomEpoch = data.epoch;
            LanProgress.ApplySnapshot(data.progress);
            LoadingScreen.CoverNow();   // the room changes this frame, as before; the loading screen only hides it
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
        void Reload()
        {
            sceneLeaving = true; Playing = false; LanSession.RoomEpoch++;
            LanSession.Broadcast("world.change",JsonUtility.ToJson(new RoomData { epoch=LanSession.RoomEpoch, progress=LanProgress.MakeSnapshot() }));
            LoadingScreen.CoverNow();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
        void Update()
        {
            if (!started || !LanSession.Active || sceneLeaving) return;
            if (!LanSession.IsHost && !baseline) { if (Time.unscaledTime >= helloAt) RequestRoom(); return; }
            if (LanSession.IsHost)
            {
                SyncPresence();
                if (!Playing && AllOnline(loaded))
                {
                    PartySize = Mathf.Clamp(knownOnline.Count,1,4);
                    Playing = true; level.BeginRoom();
                }
                if (Playing) { FitParty(); StoryTick(); }
            }
            if (Playing)
            {
                CaptureInput();
                if (LanSession.IsHost) DrivePlayers();
            }
            if (LanSession.IsHost && Time.unscaledTime >= nextSnapshot)
            {
                // a steady 15 a second, whatever the frame rate (each snapshot carries the host's time: LanSmoothing)
                nextSnapshot = Mathf.Max(nextSnapshot + SnapshotPeriod, Time.unscaledTime);
                PublishSnapshot(++snapshotTick);
            }
            if (!LanSession.IsHost) { RenderReplicas(); RenderShades(); SyncStory(); level.TickMazeDoors(); level.TickGuestStall(); }
        }
        /// The claw is taking the party back to camp: nobody comes into a room that is about to close.
        internal static bool Falling => Current && Current.wipe;

        /// A dropped connection may come back this long before the room gets easier (主创 12-20).
        internal const float DropGrace = 20f;
        readonly float[] droppedAt = { -1f, -1f, -1f, -1f };   // when the seat dropped out of this room; -1 = it did not

        /// The party has become smaller in the middle of a room: at once when someone left the run, after DropGrace when the
        /// connection dropped.
        void FitParty()
        {
            int here = 0;
            for (int seat = 0; seat < 4; seat++)
                if (knownOnline.Contains(seat)) { here++; droppedAt[seat] = -1f; }
                else if (droppedAt[seat] >= 0f && !LanProgress.HasLeft(seat) && Time.unscaledTime - droppedAt[seat] < DropGrace) here++;
            here = Mathf.Max(1, here);
            if (here >= PartySize) return;
            Debug.Log($"[LAN] the room goes on for {here} instead of {PartySize}");
            PartySize = here;
            level.FitEnemies(here);
        }

        void SyncPresence()
        {
            for (int seat=0;seat<4;seat++)
            {
                var p = players[seat]; if (!p) continue;
                bool online = Online(seat);
                if (!online && knownOnline.Remove(seat))
                {
                    if (Playing) droppedAt[seat] = Time.unscaledTime;
                    loaded[seat] = confirmed[seat] = skips[seat] = false; controls[seat] = new SeatInput(); scopeBallot[seat] = null;
                    rescueTarget[seat] = -1; rescueTime[seat] = 0; p.SetRescuing(false); p.CancelRangedInput(); p.ResetLanInput();
                    SkyLift.Release(p); climbedAt[seat] = 0f;   // back on the floor for when it comes back
                }
                if (online && knownOnline.Add(seat) && level.Cleared && !p.IsAlive) p.Revive();
                SetPresence(p, online && (!Playing || loaded[seat]));
            }
        }
        static void SetPresence(PlayerController actor, bool online)
        {
            if (actor.gameObject.activeSelf == online) return;
            actor.gameObject.SetActive(online);
            // Owls are world objects and are not children of their summoner.
            if (actor.Kit is YamiKit owls) owls.SetLanPresence(online);
            actor.SetLanEffectsVisible(online);
            if (actor.Body.shadow) actor.Body.shadow.gameObject.SetActive(online);
        }

        const int SkipIndex = -2;   // world.story: this seat wants the rest of the scene skipped
        string storyScene;

        /// The host: a line goes on once everyone online has read it, a scene is skipped once everyone online wants it. A seat
        /// that asked to skip counts as having read every line of that scene; one that dropped out is not waited for.
        void StoryTick()
        {
            if (!level.Story || !level.Story.Showing) { storyIndex = -1; return; }
            if (level.Story.CurrentScene != storyScene) { storyScene = level.Story.CurrentScene; Array.Clear(skips, 0, 4); }
            if (storyIndex != level.Story.Shown)
            {
                storyIndex = level.Story.Shown; Array.Clear(confirmed,0,4); storySince=Time.unscaledTime;
            }
            if (level.Story.Skippable && AllOnline(skips)) { level.Story.SkipScene(); storyIndex = -1; }
            else if (level.Story.Reading)
            {
                for (int seat = 0; seat < 4; seat++) if (skips[seat] && level.Story.Skippable) confirmed[seat] = true;
                if (AllOnline(confirmed)) { level.Story.Advance(); storyIndex = -1; }
            }
            level.Player.keyboardEnabled = false;
        }

        /// This machine's player held the key down (StoryStage).
        internal static void SkipStory()
        {
            if (!StoryVisible) return;
            if (LanSession.IsHost) Current.skips[LanSession.LocalSeat] = true;
            else LanSession.SendHost("world.story", JsonUtility.ToJson(new Stamp { epoch = LanSession.RoomEpoch, index = SkipIndex }));
        }
        void CaptureInput()
        {
            var kb = Keyboard.current; var gp = Gamepad.current;
            bool focused = Application.isFocused;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            focused |= TestDevicesDrive;
#endif
            bool block = LanMenu.BlocksInput || !focused || MazeMiniMap.Steering;   // picking a room on the scope: stand still
            bool story = LanSession.IsHost ? level.Story && level.Story.Showing : remote != null && remote.storyIndex >= 0;
            if (story && !block && (kb?.enterKey.wasPressedThisFrame==true || KeyBinds.Down(GameKey.Fire, pad: false) ||
                kb?.spaceKey.wasPressedThisFrame==true || gp?.buttonSouth.wasPressedThisFrame==true))
            {
                if (LanSession.IsHost) { if (Time.unscaledTime-storySince>.25f) confirmed[0]=true; }
                else LanSession.SendHost("world.story",JsonUtility.ToJson(new Stamp {epoch=LanSession.RoomEpoch,index=remote.storyIndex}));
            }
            var d=new InputData {epoch=LanSession.RoomEpoch};
            bool acceptsInput = !block && !story;
            if (acceptsInput)
            {
                // the left stick held in aims a quick slot (5b): the seat stands still and the slot goes out on the let-go
                int stickSlot=padStick.Read(gp);
                Vector2 m=padStick.Aiming ? Vector2.zero : gp?.leftStick.ReadValue() ?? Vector2.zero;
                // one skill row (SkillLoadout): the six cores answer to universal inputs, the quick slots to their own keys
                // (below) and to 搓招 the host reads from the directions sent. The keys are this player's own (KeyBinds).
                m+=KeyBinds.Walk();
                if(padSlot<SkillLoadout.Cores)padSlot=SkillLoadout.Cores;
                d.pad=padSlot;
                m=Vector2.ClampMagnitude(m,1); d.x=m.x; d.d=m.y;
                d.fire=KeyBinds.Held(GameKey.Fire);
                d.firePress=KeyBinds.Down(GameKey.Fire);
                d.help=KeyBinds.Held(GameKey.Interact);
                d.interact=KeyBinds.Down(GameKey.Interact);
                d.ride=KeyBinds.Down(GameKey.Ride);   // vehicles: F
                d.jump=KeyBinds.Down(GameKey.Jump);
                d.hop=KeyBinds.Down(GameKey.Hop);
                d.melee=KeyBinds.Down(GameKey.Melee);
                d.meleeHeld=KeyBinds.Held(GameKey.Melee);
                d.hopHeld=KeyBinds.Held(GameKey.Hop);
                d.assist=GameSettings.TapAssist;
                // J+L and K+L are judged here, where the keys are; the host takes back what the first key started
                d.touch=PadInHand.Touch;
                if(d.touch)d.motion=TouchPad.Motion(players[LanSession.LocalSeat] ? players[LanSession.LocalSeat].Facing : 1f);
                d.chord=TouchPad.Chord>=0 ? TouchPad.Chord : chords.Read(Time.unscaledTime,d.firePress,d.melee,d.hop,KeyBinds.Held(GameKey.Chord, kb: false));
                // keys 1-8 cast the quick slots (第 5 阶段); the host casts what sits there on this seat's row
                if (KeyBinds.SkillDown() is var hit && hit>=0) d.slot=SkillLoadout.Cores+hit;
                if (stickSlot>=0) d.slot=stickSlot;
                if (hudSlot>=0) {d.slot=hudSlot;hudSlot=-1;}
                d.holds=PlayerController.PhysicalSkillHolds();
                if ((d.holds&(1<<RhinoMachines.MouseControl))!=0 || (sentHolds&(1<<RhinoMachines.MouseControl))!=0)
                    d.cursor=PlayerController.WorldVehiclePointer(out d.ground);
            }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (testFrame != null && !story && !LanMenu.BlocksInput)
            {
                d = testFrame;
                acceptsInput = true;
                d.firePress |= d.fire && !sentFire;
                d.interact |= d.help && !sentHelp;
                testFrame = new InputData {epoch=d.epoch,x=d.x,d=d.d,fire=d.fire,help=d.help,meleeHeld=d.meleeHeld,hopHeld=d.hopHeld,pad=d.pad};
            }
#endif
            d.firePress &= !sentFire;
            d.fireRelease = acceptsInput && !d.fire && (sentFire || d.firePress);
            d.fireCancel = !acceptsInput && sentFire;
            d.cancelAim=(!acceptsInput || lostWindowFocus) && sentHolds!=0;
            lostWindowFocus=false;
            localMove=new Vector2(d.x,d.d);
            if(!LanSession.IsHost) Anticipate(d);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (!LanSession.IsHost && Time.unscaledTime < testSilentUntil) return;   // a check: nothing leaves this machine, its keys stay as they are
#endif
            int directionAxes=PlayerController.CombatDirectionMask(localMove,sentDirectionAxes);
            bool changed=d.cancelAim || d.fire != sentFire || d.help != sentHelp || d.meleeHeld != sentMeleeHeld || d.hopHeld != sentHopHeld || d.holds!=sentHolds || (sentMove.sqrMagnitude > .0001f) != (localMove.sqrMagnitude > .0001f)
                || directionAxes != sentDirectionAxes;
            if(changed || Time.unscaledTime>=nextInput)
            {
                d.seq=++myMoveSeq;
                if(LanSession.IsHost)Input(0,d,false);
                else { LanSession.SendHost("world.move",JsonUtility.ToJson(d),changed); RecordSentMove(d.seq,localMove); }
                nextInput=Time.unscaledTime+.05f; sentFire=d.fire; sentHelp=d.help; sentMeleeHeld=d.meleeHeld; sentHopHeld=d.hopHeld; sentMove=localMove; sentDirectionAxes=directionAxes;
                sentHolds=d.holds;
            }
            if(d.firePress||d.fireRelease||d.fireCancel||d.interact||d.ride||d.jump||d.hop||d.melee||d.page>=0||d.slot>=0||d.chord>=0)
            {
                d.seq=++myEdgeSeq;
                if(LanSession.IsHost)Input(0,d,true); else LanSession.SendHost("world.edge",JsonUtility.ToJson(d));
            }
        }
        readonly ChordReader chords=new();
        readonly PlayerController.PadStickCast padStick=new();   // 5b: the left stick held in, then a direction
        /// This machine's left-stick aim for the HUD's top strip (5c): the quick slot it points at (0-7) or -1.
        internal static int LocalPadPointing => Current ? Current.padStick.Pointing : -1;
        internal static bool LocalPadAiming => Current && Current.padStick.Aiming;
        Vector2 localMove, sentMove; bool sentFire,sentHelp,sentMeleeHeld,sentHopHeld;
        int sentDirectionAxes;
        int sentHolds;
        bool lostWindowFocus;
        void OnApplicationFocus(bool focus)
        {
            if (!focus) lostWindowFocus=true;
        }
        void Input(int seat,InputData d,bool edge)
        {
            if(d==null || d.epoch!=LanSession.RoomEpoch || !players[seat] || float.IsNaN(d.x) || float.IsNaN(d.d) || float.IsInfinity(d.x) || float.IsInfinity(d.d)) return;
            var s=controls[seat]; var p=players[seat];
            if (Away(seat)) KeepToWalking(d);
            if(edge)
            {
                if(d.seq<=s.edgeSeq)return; s.edgeSeq=d.seq;
                p.NetworkSkillHolds=d.holds; p.TouchSeat=d.touch;
                if(d.touch)p.TakeTouchMotion(new Vector2(d.x,d.d),d.motion); else p.SampleCombatDirections(new Vector2(d.x,d.d));
                if ((d.ride || d.interact) && NearbyDownedSeat(p) < 0)
                {
                    // F (LT on a gamepad) gets on and off the rhino's cars; E (or LT) talks
                    string hint = d.ride ? RhinoMachines.InteractionHint(p) : null;
                    if (!string.IsNullOrEmpty(hint) && RhinoMachines.TryInteract(p))
                    {
                        s.vehicleUsedForHold = true;
                        if (seat == LanSession.LocalSeat)
                        {
                            handledVehicleFrame = Time.frameCount;
                            handledVehicleHint = hint;
                        }
                    }
                    else if (d.interact && level && level.GearFloor && level.GearFloor.TakeAt(p)) { }   // 按 E 捡: its own piece on the floor
                    else if (d.ride && level && level.GearFloor && level.GearFloor.OpenAt(p)) { }   // F: its own air-drop crate (主创 12-22)
                    else if (d.interact && FireAlarmTriggers.Interact(p)) { }   // pulls the fire alarm it stands at
                    else if (d.interact && MazeTuring.Interact(p)) { }   // names a Turing booth the machine
                    else if (d.interact && RoomProp.Interact(p)) { }            // a room's thing it stands at (第 7 阶段房间线)
                    else if (d.interact && NpcConversation.Nearest(new Vector2(p.X, p.Depth))) p.InteractPose();
                    else if (d.ride && FirstHint(p) == null && MountHint(p) is { } saddle)
                    {   // F: up on 雅美's white giraffe or 热烈's 木之灵, and down again
                        if (!YamiPracticeCombat.TryRide(p)) WizardPractice.TryRide(p);
                        s.vehicleUsedForHold = true;
                        if (seat == LanSession.LocalSeat) { handledVehicleFrame = Time.frameCount; handledVehicleHint = saddle; }
                    }
                }
                // a chord the hero can start replaces the second key, which came in the same packet
                if (d.chord>=0 && p.QueueLanChord(d.chord)) d.firePress=d.hop=d.melee=false;
                if (d.fireCancel) p.ClearHeldAttack();
                else
                {
                    if (d.firePress) p.QueueRangedEdge(true);
                    if (d.fireRelease) p.QueueRangedEdge(false);
                }
                p.autoJumpPress|=d.jump;
                if (d.hop) p.QueueLanHop(new Vector2(d.x,d.d));
                if (d.melee && !p.TryCombatCommand('K')) p.autoMeleePress=true;
                if(d.page>=0 && d.page<=PlayerController.PageEquipment)p.autoPage=d.page;
                if(d.slot>=0 && d.slot<PracticeSkillBook.Slots)p.autoSlot=d.slot;
            }
            else
            {
                if(d.seq<=s.moveSeq)return; s.moveSeq=d.seq;
                if(d.cancelAim && p.TryGetComponent<RhinoMachines>(out var machine)) machine.CancelDetonationAim();
                if(!d.touch)p.SampleCombatDirections(new Vector2(d.x,d.d));
                s.move=Vector2.ClampMagnitude(new Vector2(d.x,d.d),1f);
                s.fire=d.fire;s.help=d.help;s.meleeHeld=d.meleeHeld;s.hopHeld=d.hopHeld;s.assist=d.assist;s.lastMove=Time.unscaledTime; p.padSlot=Mathf.Clamp(d.pad,0,PracticeSkillBook.Slots-1);
                s.holds=d.holds&0x3fff;
                s.ground=d.cursor && float.IsFinite(d.ground.x) && float.IsFinite(d.ground.y) ? d.ground : null;
                if (!d.help) s.vehicleUsedForHold = false;
            }
        }
        /// No input from a seat for this long: it stops walking, the keys it held stay held (12-30: a stall of half a second on
        /// the network lost every charge, and nothing went out on release).
        const float InputStall = .35f;
        /// And for this long: its held keys are let go too. Longer than the longest charge (巴克's 1.7 s), so a stall can lie
        /// anywhere in one, and far under the 10 s after which the transport calls the machine gone (LanSession's
        /// DisconnectTimeoutMS; BlocksActor then drops everything at once).
        const float InputLost = 2f;
        void DrivePlayers()
        {
            for(int seat=0;seat<4;seat++)
            {
                var p=players[seat]; if(!p || !p.gameObject.activeSelf)continue;
                var s=controls[seat];
                float quiet=Time.unscaledTime-s.lastMove;
                bool lost=quiet>InputLost || BlocksActor(p);
                if(lost || quiet>InputStall)
                {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    if (lost && p.IsChargingRanged) Debug.Log($"[LanTest] seat {seat}'s held J dropped: no input for {quiet:0.00} s, this frame {Time.unscaledDeltaTime:0.00} s, blocked {BlocksActor(p)}");
#endif
                    if (p.TryGetComponent<RhinoMachines>(out var machine)) machine.CancelDetonationAim();
                    bool fire=s.fire, melee=s.meleeHeld;
                    s.Clear();
                    if (lost) p.CancelRangedInput(); else { s.fire=fire; s.meleeHeld=melee; }
                }
                p.autoMove=s.move; p.autoFire=s.fire; p.NetworkMeleeHeld=s.meleeHeld; p.NetworkHopHeld=s.hopHeld; p.NetworkTapAssist=s.assist; p.keyboardEnabled=false;
                p.NetworkSkillHolds=s.holds; p.NetworkVehiclePointer=s.ground;
                Rescue(seat,p,s);
            }
        }
        void Rescue(int seat,PlayerController p,SeatInput input)
        {
            int target=p.IsAlive && input.help && !input.vehicleUsedForHold && input.move.sqrMagnitude<.04f && !input.fire ? NearbyDownedSeat(p) : -1;
            if(target!=rescueTarget[seat] || rescueHits[seat]!=p.HitsTaken)
            {rescueTime[seat]=0;rescueTarget[seat]=target;rescueHits[seat]=p.HitsTaken;}
            p.SetRescuing(target >= 0, target >= 0 ? players[target].X : p.X);
            if(target<0)return;
            // 塔吉巴 specialists help a fallen teammate up faster.
            rescueTime[seat]+=Time.deltaTime*GrowthBonuses.RescueScale(p.RunGrowth);
            if (rescueTime[seat] >= 2f)
            {
                p.SetRescuing(false);
                players[target].Revive(assisted: true);
                level.CountHelp(seat);
                rescueTime[seat] = 0;
                rescueTarget[seat] = -1;
            }
        }
        static bool InRescueRange(float x, float depth, float otherX, float otherDepth) =>
            Mathf.Abs(x - otherX) <= 1.6f && Mathf.Abs(depth - otherDepth) <= .65f;

        int NearbyDownedSeat(PlayerController p)
        {
            for (int seat = 0; seat < players.Length; seat++)
            {
                var ally = players[seat];
                if (ally && ally != p && Online(seat) && !ally.IsAlive && InRescueRange(p.X,p.Depth,ally.X,ally.Depth))
                    return seat;
            }
            return -1;
        }

        int handledVehicleFrame = -1;
        string handledVehicleHint;
        /// What E (F for the cars) does where this hero stands, worked out on the host and sent to each seat: the rhino's
        /// cars, chapter 1's fire alarm, a teammate one can ride.
        string VehicleHint(PlayerController actor) => FirstHint(actor) ?? MountHint(actor);
        /// The mounts come after everything else there is to press a key at (NpcConversation.Update, the same order).
        string MountHint(PlayerController actor)
        {
            if (!actor || !actor.IsAlive || NearbyDownedSeat(actor) >= 0 || Away(actor.LanSeat)) return null;
            if ((YamiPracticeCombat.RideHint(actor) ?? WizardPractice.RideHint(actor)) == null) return null;
            var at = new Vector2(actor.Body.x, actor.Body.depth);
            if (MazeTuring.Hint(at) != null || RoomProp.At(at, null, out string said) is { } prop && prop.Shown(said) != null ||
                level && level.GearStall && level.GearStall.Hint(at) != null || CampChief.Near(at) || Merchant.Near(at) || NpcConversation.Nearest(at)) return null;
            return "F ";
        }
        string FirstHint(PlayerController actor)
        {
            if (!actor || !actor.IsAlive || NearbyDownedSeat(actor) >= 0) return null;
            if (Away(actor.LanSeat)) return null;   // alone in another room: nothing of the party's room is there to press E at (KeepToWalking)
            string hint = RhinoMachines.InteractionHint(actor);
            if (!string.IsNullOrEmpty(hint)) return hint;
            var at = new Vector2(actor.Body.x, actor.Body.depth);
            hint = level && level.GearFloor ? level.GearFloor.HintFor(actor) : null;   // a piece on the floor (GearField.FromHint)
            if (hint != null) return hint;
            if (level && level.GearFloor && level.GearFloor.CanOpen(actor)) return "F";   // its own crate, closed: the key alone
            var alarm = FireAlarmTriggers.AlarmSpot();
            if (alarm != null && FireAlarmTriggers.Near(alarm.Value, at)) return "E";   // the key alone (NpcConversation)
            return null;
        }

        internal static string LocalVehicleHint
        {
            get
            {
                int seat = LanSession.LocalSeat;
                if (!Ready || !Valid(seat) || StoryVisible) return null;
                if (!LanSession.IsHost) return Current.meters[seat]?.vehicleHint;
                if (Current.handledVehicleFrame == Time.frameCount) return Current.handledVehicleHint;
                return Current.VehicleHint(Current.players[seat]);
            }
        }

        internal static bool DownedAllyNearby(Vector2 position)
        {
            for (int seat = 0; seat < 4; seat++)
                if (seat != LanSession.LocalSeat && Online(seat) &&
                    TrySeatState(seat, out var at, out int hp, out _) && hp <= 0 &&
                    InRescueRange(position.x, position.y, at.x, at.y)) return true;
            return false;
        }
        /// The story moved the party on (a final's last scene): leave the room without walking to the door.
        /// False if the save could not move on (the caller opens the exit, and the door retries).
        internal bool AdvanceNow()
        {
            if (!LanSession.IsHost || sceneLeaving) return sceneLeaving;
            if (!LanProgress.CanAdvance || !LanProgress.Advance()) return false;
            Reload();
            return true;
        }

        internal void RoomCleared()
        {
            foreach(var p in players) if(p && Online(p.LanSeat) && !p.IsAlive)p.Revive();
            LanProgress.RoomCleared();
        }
        bool CanExit => level.Cleared && !level.SpoilsComing && !(level.Story && level.Story.Showing) && AllOnline(loaded) && LanProgress.CanAdvance;
        internal bool CheckOutcome()
        {
            if (sceneLeaving) return true;
            if (wipe) { if (Time.unscaledTime >= wipeAt) Reload(); return true; }
            bool any = false, gathered = true, entered = false;
            foreach(var p in players)
            {
                if(!Available(p))continue;
                any=true;
                if (p.X < LevelDirector.ExitX - .9f) gathered = false;
                if (level.AtRoomExit(p.X, p.Depth)) entered = true;
            }
            if(!any)
            {
                if(LanProgress.TeamWipe()){wipe=true;wipeAt=Time.unscaledTime+SkyLift.ClawSeconds+.4f;ClawEveryoneAway();}
                return true;
            }
            if (Camp.Here) return TickPad();   // the camp: the party boards at the landing pad
            if (level.MazeDoorsActive) return TickMazeVote();   // a maze room: the party leaves by a door vote
            if (level.LeavesByLadder) return TickLadderExit();
            if (CanExit && gathered && entered && LanProgress.Advance()) Reload();
            return sceneLeaving;
        }
    }
}
