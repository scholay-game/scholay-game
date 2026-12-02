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
        internal static bool HostWorld => Current && LanSession.Active && LanSession.IsHost;
        bool developerStudyRoom;
        internal static bool DeveloperStudyRoom => LanSession.Active &&
            (LanSession.IsHost ? DeveloperSkillAccess.Enabled : Current && Current.baseline ? Current.developerStudyRoom : LanSession.DeveloperStudyLobby);
        public bool Playing { get; private set; }
        public float EnemyHealthScale { get; private set; } = 1f;
        readonly PlayerController[] players = new PlayerController[4];
        readonly SeatInput[] controls = { new(), new(), new(), new() };
        readonly bool[] loaded = new bool[4], confirmed = new bool[4], connected = new bool[4];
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
        [Serializable] sealed class Stamp { public int epoch, index, rhinoSkills, buckSkills, studySkills; }
        [Serializable] sealed class InputData
        {
            public int epoch, seq, page = -1, slot = -1, pad;
            public float x, d;
            public int holds;
            public bool cursor,cancelAim;
            public Vector2 ground;
            public bool fire, firePress, fireRelease, fireCancel, help, interact, jump, hop, melee, meleeHeld;
        }
        sealed class SeatInput
        {
            internal int moveSeq, edgeSeq;
            internal Vector2 move; internal bool fire, help, meleeHeld, vehicleUsedForHold;
            internal int holds;
            internal Vector2? ground;
            internal float lastMove;
            internal void Clear() { move = Vector2.zero; fire = help = meleeHeld = vehicleUsedForHold = false; holds=0; ground=null; }
        }

        internal void Attach(LevelDirector director)
        {
            Current = this; level = director;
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
        static bool Online(int seat) => Current && Valid(seat) && Current.connected[seat];
        void RefreshRoster()
        {
            Array.Clear(connected, 0, connected.Length);
            foreach (var slot in LanSession.Slots)
                if (slot != null && Valid(slot.seat)) connected[slot.seat] = slot.online;
        }
        internal static bool Available(PlayerController actor) => actor && actor.IsAlive && actor.gameObject.activeInHierarchy;
        internal static bool BlocksActor(PlayerController actor) => !Current || !Current.Playing || Current.sceneLeaving || Current.wipe ||
            (Current.level.Story && Current.level.Story.Showing) || !Online(actor.LanSeat);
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
                if (!DeveloperStudyRoom)
                    p.Kit?.Equip(slot.seat == LanSession.LocalSeat ?
                        LanProgress.StudyChoice(slot.character) : RhinoSpecialization.Modern);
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
            if (!started || !LanSession.Active || !kind.StartsWith("world.", StringComparison.Ordinal)) return;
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
                else if (kind == "world.loaded" || kind == "world.rhino.skills" || kind == "world.buck.skills" || kind == "world.study.skills")
                {
                    var settings = JsonUtility.FromJson<Stamp>(json);
                    if (settings == null || settings.epoch != LanSession.RoomEpoch) return;
                    if (DeveloperStudyRoom)
                    {
                        if (kind=="world.loaded") loaded[seat]=true;
                        return;
                    }
                    if (settings.rhinoSkills >= 1 && settings.rhinoSkills <= RhinoSpecialization.MaxChoice + 1 &&
                        players[seat].Kit is RhinoKit rhino)
                        rhino.Equip(settings.rhinoSkills - 1);
                    if (settings.buckSkills >= 1 && settings.buckSkills <= RhinoSpecialization.MaxChoice + 1 &&
                        players[seat].Kit is BuckKit buck) buck.Equip(settings.buckSkills - 1);
                    if (settings.studySkills > 0 && settings.studySkills <= RhinoSpecialization.MaxChoice + 1)
                        players[seat].Kit?.Equip(settings.studySkills - 1);
                    if (kind == "world.loaded") loaded[seat] = true;
                }
                else if (kind == "world.story")
                {
                    var s = JsonUtility.FromJson<Stamp>(json);
                    if (s.epoch == LanSession.RoomEpoch && s.index == storyIndex && level.Story && level.Story.Showing)
                        confirmed[seat] = true;
                }
                else if (kind == "world.move" || kind == "world.edge")
                {
                    if (!Playing || !loaded[seat] || BlocksActor(players[seat])) return;
                    Input(seat, JsonUtility.FromJson<InputData>(json), kind == "world.edge");
                }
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
                LanSession.SendHost("world.loaded",JsonUtility.ToJson(new Stamp {
                    epoch=data.epoch, studySkills=developerStudyRoom ? 0 : LocalStudyChoice()+1 }));
            }
            else if (kind == "world.change")
            {
                var data = JsonUtility.FromJson<RoomData>(json);
                if (data.epoch > LanSession.RoomEpoch) ChangeRoom(data);
            }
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
        static int LocalStudyChoice()
        {
            var mine = Array.Find(LanSession.Slots,s=>s.seat==LanSession.LocalSeat);
            return mine != null && LanSession.ValidCharacter(mine.character) ? LanProgress.StudyChoice(mine.character) : -1;
        }
        internal static void SetLocalStudySkills(int choice)
        {
            var world = Current;
            if (!world || !LanSession.InGame || choice < 0 || choice > RhinoSpecialization.MaxChoice) return;
            int seat = LanSession.LocalSeat;
            if (!Valid(seat)) return;
            if (LanSession.IsHost) world.players[seat]?.Kit?.Equip(choice);
            else LanSession.SendHost("world.study.skills", JsonUtility.ToJson(new Stamp {
                epoch=LanSession.RoomEpoch, studySkills=choice+1 }));
        }

        internal static void SetLocalBuckSkills(int choice)
        {
            if (!Current || !LanSession.InGame || choice < 0 || choice > RhinoSpecialization.MaxChoice) return;
            int seat = LanSession.LocalSeat;
            if (!Valid(seat)) return;
            if (LanSession.IsHost)
            {
                if (Current.players[seat] && Current.players[seat].Kit is BuckKit buck) buck.Equip(choice);
            }
            else LanSession.SendHost("world.buck.skills", JsonUtility.ToJson(new Stamp {
                epoch=LanSession.RoomEpoch, buckSkills=choice+1 }));
        }

        internal static void SetLocalRhinoSkills(int choice)
        {
            if (!Current || !LanSession.InGame || choice < 0 || choice > RhinoSpecialization.MaxChoice) return;
            int seat = LanSession.LocalSeat;
            if (!Valid(seat)) return;
            if (LanSession.IsHost)
            {
                if (Current.players[seat] && Current.players[seat].Kit is RhinoKit rhino) rhino.Equip(choice);
            }
            else LanSession.SendHost("world.rhino.skills", JsonUtility.ToJson(new Stamp {
                epoch=LanSession.RoomEpoch, rhinoSkills=choice+1 }));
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
                    int n = knownOnline.Count;
                    EnemyHealthScale = 1f + .65f * Mathf.Max(0,n-1);
                    Playing = true; level.BeginRoom();
                }
                if (Playing) StoryTick();
            }
            if (Playing)
            {
                CaptureInput();
                if (LanSession.IsHost) DrivePlayers();
            }
            if (LanSession.IsHost && Time.unscaledTime >= nextSnapshot)
            {
                nextSnapshot = Time.unscaledTime + .067f;
                PublishSnapshot(++snapshotTick);
            }
            if (!LanSession.IsHost) { RenderReplicas(); SyncStory(); }
        }
        void SyncPresence()
        {
            for (int seat=0;seat<4;seat++)
            {
                var p = players[seat]; if (!p) continue;
                bool online = Online(seat);
                if (!online && knownOnline.Remove(seat))
                {
                    loaded[seat] = confirmed[seat] = false; controls[seat] = new SeatInput();
                    rescueTarget[seat] = -1; rescueTime[seat] = 0; p.SetRescuing(false); p.CancelRangedInput(); p.ResetLanInput();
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

        void StoryTick()
        {
            if (!level.Story || !level.Story.Showing) { storyIndex = -1; return; }
            if (storyIndex != level.Story.Shown)
            {
                storyIndex = level.Story.Shown; Array.Clear(confirmed,0,4); storySince=Time.unscaledTime;
            }
            if (AllOnline(confirmed))
            {
                level.Story.Advance(); storyIndex=-1; level.Player.keyboardEnabled=false;
            }
        }
        void CaptureInput()
        {
            var kb = Keyboard.current; var gp = Gamepad.current;
            bool block = LanMenu.BlocksInput || !Application.isFocused;
            bool story = LanSession.IsHost ? level.Story && level.Story.Showing : remote != null && remote.storyIndex >= 0;
            if (story && !block && (kb?.enterKey.wasPressedThisFrame==true || kb?.jKey.wasPressedThisFrame==true ||
                kb?.spaceKey.wasPressedThisFrame==true || gp?.buttonSouth.wasPressedThisFrame==true))
            {
                if (LanSession.IsHost) { if (Time.unscaledTime-storySince>.25f) confirmed[0]=true; }
                else LanSession.SendHost("world.story",JsonUtility.ToJson(new Stamp {epoch=LanSession.RoomEpoch,index=remote.storyIndex}));
            }
            var d=new InputData {epoch=LanSession.RoomEpoch};
            bool acceptsInput = !block && !story;
            if (acceptsInput)
            {
                Vector2 m=gp?.leftStick.ReadValue() ?? Vector2.zero;
                if (kb!=null)
                {
                    if(kb.aKey.isPressed || kb.leftArrowKey.isPressed) m.x--;
                    if(kb.dKey.isPressed || kb.rightArrowKey.isPressed) m.x++;
                    if(kb.wKey.isPressed || kb.upArrowKey.isPressed) m.y++;
                    if(kb.sKey.isPressed || kb.downArrowKey.isPressed) m.y--;
                    // one skill row, keys 1-9 (SkillLoadout); there are no item pages in co-op
                    for(int i=0;i<PracticeSkillBook.Slots;i++) if(kb[SlotKeys[i]].wasPressedThisFrame)d.slot=i;
                }
                int slots=PracticeSkillBook.Slots;
                if(gp?.dpad.left.wasPressedThisFrame==true)padSlot=(padSlot+slots-1)%slots;
                if(gp?.dpad.right.wasPressedThisFrame==true)padSlot=(padSlot+1)%slots;
                if(gp?.rightShoulder.wasPressedThisFrame==true)d.slot=padSlot;
                d.pad=padSlot;
                m=Vector2.ClampMagnitude(m,1); d.x=m.x; d.d=m.y;
                d.fire=kb?.jKey.isPressed==true || gp?.buttonWest.isPressed==true || gp?.rightTrigger.isPressed==true;
                d.firePress=kb?.jKey.wasPressedThisFrame==true || gp?.buttonWest.wasPressedThisFrame==true || gp?.rightTrigger.wasPressedThisFrame==true;
                d.help=kb?.eKey.isPressed==true || gp?.leftTrigger.isPressed==true;
                d.interact=kb?.eKey.wasPressedThisFrame==true || gp?.leftTrigger.wasPressedThisFrame==true;
                d.jump=kb?.spaceKey.wasPressedThisFrame==true || gp?.buttonSouth.wasPressedThisFrame==true;
                d.hop=kb?.lKey.wasPressedThisFrame==true || gp?.buttonEast.wasPressedThisFrame==true;
                d.melee=kb?.kKey.wasPressedThisFrame==true || gp?.buttonNorth.wasPressedThisFrame==true;
                d.meleeHeld=kb?.kKey.isPressed==true || gp?.buttonNorth.isPressed==true;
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
                testFrame = new InputData {epoch=d.epoch,x=d.x,d=d.d,fire=d.fire,help=d.help,meleeHeld=d.meleeHeld,pad=d.pad};
            }
#endif
            d.firePress &= !sentFire;
            d.fireRelease = acceptsInput && !d.fire && (sentFire || d.firePress);
            d.fireCancel = !acceptsInput && sentFire;
            d.cancelAim=(!acceptsInput || lostWindowFocus) && sentHolds!=0;
            lostWindowFocus=false;
            localMove=new Vector2(d.x,d.d);
            if(!LanSession.IsHost) Anticipate(d);
            int directionAxes=PlayerController.CombatDirectionMask(localMove,sentDirectionAxes);
            bool changed=d.cancelAim || d.fire != sentFire || d.help != sentHelp || d.meleeHeld != sentMeleeHeld || d.holds!=sentHolds || (sentMove.sqrMagnitude > .0001f) != (localMove.sqrMagnitude > .0001f)
                || directionAxes != sentDirectionAxes;
            if(changed || Time.unscaledTime>=nextInput)
            {
                d.seq=++myMoveSeq;
                if(LanSession.IsHost)Input(0,d,false);
                else LanSession.SendHost("world.move",JsonUtility.ToJson(d),changed);
                nextInput=Time.unscaledTime+.05f; sentFire=d.fire; sentHelp=d.help; sentMeleeHeld=d.meleeHeld; sentMove=localMove; sentDirectionAxes=directionAxes;
                sentHolds=d.holds;
            }
            if(d.firePress||d.fireRelease||d.fireCancel||d.interact||d.jump||d.hop||d.melee||d.page>=0||d.slot>=0)
            {
                d.seq=++myEdgeSeq;
                if(LanSession.IsHost)Input(0,d,true); else LanSession.SendHost("world.edge",JsonUtility.ToJson(d));
            }
        }
        static readonly Key[] SlotKeys={Key.Digit1,Key.Digit2,Key.Digit3,Key.Digit4,Key.Digit5,Key.Digit6,Key.Digit7,Key.Digit8,Key.Digit9,Key.Digit0};
        Vector2 localMove, sentMove; bool sentFire,sentHelp,sentMeleeHeld;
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
            if(edge)
            {
                if(d.seq<=s.edgeSeq)return; s.edgeSeq=d.seq;
                p.NetworkSkillHolds=d.holds;
                p.SampleCombatDirections(new Vector2(d.x,d.d));
                if (d.interact && NearbyDownedSeat(p) < 0)
                {
                    string hint = RhinoMachines.InteractionHint(p);
                    if (!string.IsNullOrEmpty(hint) && RhinoMachines.TryInteract(p))
                    {
                        s.vehicleUsedForHold = true;
                        if (seat == LanSession.LocalSeat)
                        {
                            handledVehicleFrame = Time.frameCount;
                            handledVehicleHint = hint;
                        }
                    }
                    else if (NpcConversation.Nearest(new Vector2(p.X, p.Depth))) p.InteractPose();
                }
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
                if(d.slot>=0 && d.slot<10)p.autoSlot=d.slot;
            }
            else
            {
                if(d.seq<=s.moveSeq)return; s.moveSeq=d.seq;
                if(d.cancelAim && p.TryGetComponent<RhinoMachines>(out var machine)) machine.CancelDetonationAim();
                p.SampleCombatDirections(new Vector2(d.x,d.d));
                s.move=Vector2.ClampMagnitude(new Vector2(d.x,d.d),1f);
                s.fire=d.fire;s.help=d.help;s.meleeHeld=d.meleeHeld;s.lastMove=Time.unscaledTime; p.padSlot=Mathf.Clamp(d.pad,0,9);
                s.holds=d.holds&0x3fff;
                s.ground=d.cursor && float.IsFinite(d.ground.x) && float.IsFinite(d.ground.y) ? d.ground : null;
                if (!d.help) s.vehicleUsedForHold = false;
            }
        }
        void DrivePlayers()
        {
            for(int seat=0;seat<4;seat++)
            {
                var p=players[seat]; if(!p || !p.gameObject.activeSelf)continue;
                var s=controls[seat];
                if(Time.unscaledTime-s.lastMove>.35f || BlocksActor(p))
                {
                    if (p.TryGetComponent<RhinoMachines>(out var machine)) machine.CancelDetonationAim();
                    s.Clear();
                    p.CancelRangedInput();
                }
                p.autoMove=s.move; p.autoFire=s.fire; p.NetworkMeleeHeld=s.meleeHeld; p.keyboardEnabled=false;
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
            rescueTime[seat]+=Time.deltaTime;
            if (rescueTime[seat] >= 2f)
            {
                p.SetRescuing(false);
                players[target].Revive(assisted: true);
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
        string VehicleHint(PlayerController actor) => actor && actor.IsAlive && NearbyDownedSeat(actor) < 0
            ? RhinoMachines.InteractionHint(actor) : null;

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
        internal bool CheckOutcome()
        {
            if (sceneLeaving) return true;
            if (wipe) { if (Time.unscaledTime >= wipeAt) Reload(); return true; }
            bool any=false, atDoor=true;
            foreach(var p in players)
            {
                if(!Available(p))continue;
                any=true;
                if(p.X<LevelDirector.ExitX-.9f)atDoor=false;
            }
            if(!any)
            {
                if(LanProgress.TeamWipe()){wipe=true;wipeAt=Time.unscaledTime+2f;}
                return true;
            }
            if (level.Cleared && atDoor && !(level.Story && level.Story.Showing) && AllOnline(loaded) && LanProgress.CanAdvance && LanProgress.Advance()) Reload();
            return sceneLeaving;
        }
    }
}
