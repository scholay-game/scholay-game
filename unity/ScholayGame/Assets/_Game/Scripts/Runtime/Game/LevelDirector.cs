using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// First playable room: a DNF-style depth floor about 2.5 screens wide, two waves of jelly blobs,
    /// camera follow, an exit on the right that opens when the room is clear.
    /// Everything (background, actors, HUD) is built at runtime; the background is TEMPORARY procedural art.
    public partial class LevelDirector : MonoBehaviour
    {
        public GameAssets assets;
        public static float RoomMinX => RoomSpace.MinX;      // 48 units = 2.5 screens; the camp is wider (RoomSpace)
        public static float RoomMaxX => RoomSpace.MaxX;
        public static float PlayerMinX => RoomSpace.MinX + .8f;
        public static float PlayerMaxX => RoomSpace.MaxX - .7f;
        public const float ExitX = 36.6f;
        // spawn spots (x, depth) laid out on the old 3-deep floor and spread over the deeper one (DepthBody.Stretch)
        static readonly Vector2[] Wave1 = Stretched(new Vector2(4f, 1.0f), new Vector2(7.5f, 2.2f), new Vector2(10f, 0.5f));
        static readonly Vector2[] Wave2 = Stretched(new Vector2(22f, 0.4f), new Vector2(25f, 1.6f), new Vector2(27.5f, 2.6f), new Vector2(30f, 1.0f));
        // Campaign rooms field crowds spread over the floor's depth. The one-player numbers (主创 2026-12-08, the heavy
        // row of the difficulty plan; 5, 6 and 4 before): seven mobs in the first wave of a normal or elite room, eight in
        // a normal room's second, six beside the elite(s) in an elite room's second. Tuning keys waves.first,
        // waves.second, waves.eliteMobs (Tuning.cs); a co-op party adds mobs to each (CoopScaling).
        public static int SoloWave1 = 7, SoloWave2 = 8, EliteWaveMobs = 6;
        // What those mobs pay between them, counted in mobs: the extra mobs add fighting, not loot (主创 2026-12-08:
        // 「物品掉落的有点多」, drops are to be held at the source). Seven mobs pay the 经费 and drops five paid before,
        // eight what six did, the six beside an elite room's elites what four did; a co-op party's bigger wave shares the
        // same (CoopScaling.Share).
        public static int PaidWave1 = 5, PaidWave2 = 6, PaidEliteMobs = 4;
        // Each wave has CoopScaling.MaxWaveCap spots: the one-player wave's first, then the ones a co-op party's extra mobs
        // take, in order. The first wave stands well ahead of the entrance, the second deeper in the room, as before.
        static readonly Vector2[] CampaignWave1 = Stretched(
            new Vector2(4f, 1.0f), new Vector2(6f, 2.6f), new Vector2(7.5f, 0.3f), new Vector2(9f, 1.8f), new Vector2(11f, 0.8f),
            new Vector2(12.5f, 2.3f), new Vector2(5.5f, 0.2f), new Vector2(8f, 2.8f), new Vector2(13.5f, 1.2f), new Vector2(10.5f, 2.7f),
            new Vector2(14.5f, 0.4f), new Vector2(6.8f, 1.5f));
        static readonly Vector2[] CampaignWave2 = Stretched(
            new Vector2(21f, 0.4f), new Vector2(23f, 2.2f), new Vector2(25f, 1.2f), new Vector2(27f, 2.7f), new Vector2(28.5f, 0.5f), new Vector2(30f, 1.7f),
            new Vector2(31.5f, 0.3f), new Vector2(19.5f, 1.6f), new Vector2(25f, 2.8f), new Vector2(26.5f, 0.2f),
            new Vector2(33f, 1.4f), new Vector2(24f, 0.2f));
        // where an elite room's second wave puts its elites, first to last (indexes into CampaignWave2)
        static readonly int[] EliteSpots = { 2, 5, 0, 4, 1, 3 };
        // and its mobs, first to last: the four around the elite in the middle, the rest of the wave's spots, and last the
        // two only an elite stands on. A spot an elite took is skipped.
        static readonly int[] EliteRoomMobSpots = { 0, 1, 3, 4, 6, 7, 8, 9, 10, 11, 5, 2 };
        static Vector2[] Stretched(params Vector2[] spots)
        {
            for (int i = 0; i < spots.Length; i++) spots[i].y = DepthBody.Stretch(spots[i].y);
            return spots;
        }

        public PlayerController Player { get; private set; }
        internal event System.Action<PlayerController> PracticeHeroChanged;
        internal readonly List<PlayerController> Heroes = new();
        readonly Dictionary<int, PlayerController> soloReserves = new();
        public int Wave { get; private set; }
        public int TotalWaves => !CampaignMode ? 2 : Node.revisit || Calm(Node.kind) ? 0 :
            Node.kind == NodeKind.Normal ? 2 : Node.kind == NodeKind.Elite ? ChallengeWaves :
            Node.kind == NodeKind.Hub || Node.kind == NodeKind.Interlude ? 0 : 1;

        /// The maze's rooms without a fight yet (phase 1 shells): their doors open as the party walks in.
        internal static bool Calm(NodeKind k) => k == NodeKind.Curio || k == NodeKind.Shop || k == NodeKind.Chest || k == NodeKind.Story || k == NodeKind.Fixed || k == NodeKind.Supply;

        /// Campaign mode (CAMPAIGN.md): the room, enemies and boss come from CampaignState. Off for the legacy playtest,
        /// which stages its own checks in the first Scola corridor (c1a).
        public static bool UseCampaign = true;
        public bool CampaignMode { get; private set; }
        public CampaignState.Node Node { get; private set; }
        internal bool SoloCampaign => !LanSession.Active && CampaignMode;
        internal bool SoloCampaignCamp => SoloCampaign && Node.kind == NodeKind.Hub;
        public string CurrentRoom { get => currentRoom; private set => currentRoom = SideDoorRoom = value; }
        string currentRoom = RoomId;
        public string RoomLabel { get; private set; } = "";
        public StoryStage Story { get; private set; }
        public Enemy CampaignBoss { get; private set; }
        float advanceIn = -1f;
        public bool Cleared { get; private set; }      // all waves dead, exit open
        public bool Completed { get; private set; }    // player walked through the exit
        public bool AutoWaves = true;                  // the playtest turns this off to stage its own checks
        public readonly List<Enemy> Spawned = new List<Enemy>();
        int approachOrder;
        internal int NextApproachOrder() => approachOrder++;

        Transform world, actors, rig, parallax;
        SpriteRenderer door;
        LevelHud hud;
        float waveDelay = -1f, restartIn = -1f;
        bool fallen;   // the death below was handled: the drop is made once, however long the fade to the restart takes

        public int EnemiesAlive
        {
            get { if (lan && !LanSession.IsHost) return lan.ReplicaEnemyCount; int n = pendingSpawns; foreach (var e in Enemy.All) if (e.Living && !e.FleeWaiting) n++; return n; }
        }

        LanWorld lan;
        void Awake()
        {
            Enemy.AiPaused = false;
            Time.timeScale = Dev.BaseTimeScale;
            CombatEvents.Clear();   // a new run: no listeners left over from the previous one
            CampaignMode = UseCampaign && !LevelAutopilot.Requested;
            if (LanSession.Active)
            {
                lan = gameObject.AddComponent<LanWorld>();
                lan.Attach(this);
            }
            if (CampaignMode && (!lan || LanSession.IsHost))
            {
                var s = CampaignState.Current;
                Node = s.CurrentNode();
                CurrentRoom = Node.room;
                RoomLabel = Node.kind switch
                {
                    NodeKind.Hub => $"{PlaythroughName(s.playthrough)} · 无主之地 · ",
                    NodeKind.Final => $"{PlaythroughName(s.playthrough)} · 终战 · ",
                    NodeKind.Normal when s.FirstChapterPracticeRoom => $"{PlaythroughName(s.playthrough)} · 第 1 章 斯科拉 · 操场试招 · ",
                    _ when Node.revisit => $"{PlaythroughName(s.playthrough)} · 第 {Node.chapter.number} 章 {Node.chapter.name} · {KindName(Node.kind)}（已清） · ",
                    _ => $"{PlaythroughName(s.playthrough)} · 第 {Node.chapter.number} 章 {Node.chapter.name} · {KindName(Node.kind)} · ",
                };
            }
            world = new GameObject("World").transform;
            actors = new GameObject("Actors").transform;
            dropView = ResourceDropView.Attach(world);
            gameObject.AddComponent<NpcConversation>();
            gameObject.AddComponent<BystanderTalk>();
            BuildCamera();
            if (lan && !LanSession.IsHost) return; // Wait for the host to identify the room.
            BuildRoom();
            if (CampaignMode) BuildMazeDoors();
            if (CampaignMode) FireAlarmTriggers.Place(this);   // 第 1 章火警 (迷宫变换)
            if (CampaignMode) MazeTriggerRoom.RoomBuilt(this);   // 第 2、6 章: is it this room's turn (its two doors stand from now)
            if (CampaignMode) MazeFlood.RoomBuilt(this);   // 第 3 章水位警报: the challenge room's clock
            if (CampaignMode) MazeBout.RoomShown();   // 第 2 章: a bout decided here before stands decided behind the glass
            if (CampaignMode) MazeTuring.RoomBuilt(this);   // 第 4 章图灵测试房 (the host's; a guest's in LoadRemoteRoom)
            BeginRoomPlay();                                   // 第 7 阶段房间线: 挑战房 … (LevelDirector.Rooms)
            if (lan) lan.SpawnParty();
            else
            {
                int selected = Mathf.Clamp(CampaignState.Current.soloCharacter, 0, CharacterDef.Roster.Count - 1);
                SpawnPlayer(0, selected);
                if (CampaignMode) PlaceAtMazeArrival(Player);
                // The legacy combat regression stages individual moves on an empty floor.
                if (!LevelAutopilot.Requested)
                    for (int i = 0; i < CharacterDef.Roster.Count; i++)
                        if (i != selected && (!CampaignMode || CampaignState.Current.IsRecruited(i))) SpawnPlayer(Heroes.Count, i);
                bool practice = LanMenu.CampPractice != null;
                RunState.Begin(Player, practice ? new RunData() : null);
                if (CampaignMode && !practice) LanProgress.BindSoloSkills(Player);
            }
            BuildHud();
        }

        /// Room id used for the soulslike currency drop (one room for now).
        public const string RoomId = "c1a";

        /// Legacy-mode and dev-panel enemies: the chapter 1 shield mech as the grunt, the twin-tether mech as the tough one,
        /// the prince as the boss (the slime / beetle stand-ins are gone).
        public const string GruntKind = "shieldmech", ToughKind = "twintether", LegacyBossKind = "prince";
        static string NameOf(string prefix)
        {
            foreach (var d in Campaign.AllEnemies()) if (d.prefix == prefix) return d.name;
            return prefix;
        }

        void Start()
        {
            if (lan) { lan.BeginLoading(); return; }
            BeginRoom();
        }

        internal void BeginRoom()
        {
            BeginRoomGrowth();
            GameAudio.Room(CampaignMode ? Node.kind : NodeKind.Normal);
            if (!CampaignMode) { if (AutoWaves) SpawnWave(1); return; }
            bool won = CampaignState.Current.roomWon;   // come back to a room already won (CampaignState.Resume)
            if (!lan && LanMenu.CampPractice == null) CampaignState.Current.MarkRoom(won);
            StoryCollection.RestoreSoloFinaleReward();
            Story = StoryStage.Build(this, rig, Player);
            if (Node.cell != null && Node.kind != NodeKind.Hub && !SceneWaits && LanMenu.CampPractice == null) DropInByLadder();
            BeginGearStall();
            DropStartCrate();
            if (Node.kind == NodeKind.Hub)
            {
                BeginCampStory();
                if (!lan) CampaignState.Current.ResetRunHealth();   // the camp rests the party (co-op resets per seat itself)
                if (!lan) CampTrainingRange.Attach(this);
                OpenExit();   // the exit's lit door is the way on: no banner (第五张清单删字)
                if (LanMenu.CampPractice == null) ThrownOnThePad();
            }
            else if (Node.kind == NodeKind.Interlude) BeginInterlude();
            else if (Node.revisit) OpenQuietly();             // a maze room cleared before: doors open, nothing to win again
            else if (Calm(Node.kind)) { OpenExit(); BeginRoomStory(); }
            else if (won) OpenExit();   // nobody left to fight: its prizes again, by the same dice
            else
            {
                if (AutoWaves) SpawnWave(1);
                BeginRoomStory();
            }
        }

        static string PlaythroughName(int p) => p <= Campaign.Playthroughs ? $"{"一二三"[p - 1]}周目" : "循环";
        internal static string KindName(NodeKind k) => k switch
        {
            NodeKind.Normal => "普通房", NodeKind.Elite => "精英房", NodeKind.Fun => "物理实验室", NodeKind.Boss => "关底",
            NodeKind.Interlude => "过渡", NodeKind.Curio => "趣味房", NodeKind.Shop => "商人", NodeKind.Chest => "宝箱房",
            NodeKind.Story => "剧情房", NodeKind.Fixed => "操场", NodeKind.Supply => "补给房", _ => "",
        };

        /// A non-combat character standing in the room (hub residents, the tapir while he travels with the party).
        public GameObject SpawnNpc(string prefix, float x, float depth) =>
            SpawnNpc(prefix, x, depth, prefix == "tapir" ? Resident.Tapir : Resident.Lookout);

        internal GameObject SpawnNpc(string prefix, float x, float depth, Resident role)
        {
            var clip = assets.Clip(prefix + "-idle");
            if (!clip) return null;
            var go = new GameObject("Npc-" + prefix);
            go.transform.SetParent(actors);
            var body = go.AddComponent<DepthBody>();
            body.x = x; body.depth = depth;
            body.shadow = WorldUtil.Shadow(go.transform, 0.7f);
            var view = go.AddComponent<LayeredCharacterView>();
            view.holds = assets.holds;
            view.SetMaterial(assets.flashMaterial);   // residents stand in the room light like the heroes (ActorLighting)
            var npc = go.AddComponent<NpcIdle>();
            npc.Role = role;
            npc.Init(view, clip, body, assets.Clip(prefix + "-talk"));
            return go;
        }

        // ---------------------------------------------------------------- setup
        void BuildCamera()
        {
            var cam = Camera.main;
            rig = new GameObject("CameraRig").transform;
            rig.position = Vector3.zero;
            cam.transform.SetParent(rig, false);
            cam.transform.localPosition = new Vector3(0, 0, -10);   // GameFeel shakes this local position
            if (!cam.GetComponent<CameraFit>()) cam.gameObject.AddComponent<CameraFit>();
        }

        internal const float SchoolExitMinDepth = DepthBody.StandardDepth - .75f;

        Transform backdrop;
        /// The scene's own layers, for co-op to hide the party room's things while this machine shows another room.
        internal Transform WorldRoot => world;
        internal LevelHud Hud => hud;
        internal Transform ActorsRoot => actors;
        internal Transform Backdrop => backdrop;
        internal bool IsMazeDoorGlow(Transform t)
        {
            foreach (var g in mazeDoorGlows.Values) if (g && g.transform == t) return true;
            foreach (var m in mazeDoorMarkers.Values) if (m && m.transform == t) return true;
            if (mazeNoDoor && mazeNoDoor == t) return true;
            return false;
        }

        void BuildRoom()
        {
            var art = assets ? (CampaignMode ? assets.Room(CurrentRoom) : null) ?? assets.room : null;
            RoomSpace.Use(art);
            float front = DepthBody.FloorY, back = DepthBody.ScreenY(DepthBody.MaxDepth) + 0.3f;
            float w = RoomMaxX - RoomMinX, cx = (RoomMinX + RoomMaxX) / 2f;
            if (art && art.HasArt)
            {   // painted room (game-assets/scenes/<room>); the blocks below are the placeholder fallback
                backdrop = new GameObject("背景").transform;   // its own parent, so co-op can swap it (ShowMazeRoom)
                backdrop.SetParent(world, false);
                var painted = PaintedRoom.Build(art, backdrop, ExitX);
                parallax = painted.parallax; door = painted.doorLamp;
                if (Camp.Here) Camp.Build(this, backdrop);
                return;
            }
            // far layer (parallax): pale lab skyline blocks
            parallax = new GameObject("Parallax").transform;
            parallax.SetParent(world);
            WorldUtil.Rect(world, "Sky", new Vector3(cx, 2.2f, 0), new Vector2(w + 30f, 8f), new Color32(0xB9, 0xD6, 0xC6, 0xFF), -40);
            var rnd = new System.Random(7);
            for (float x = RoomMinX - 6f; x < RoomMaxX + 10f; x += 2.6f)
            {
                float h = 1.2f + (float)rnd.NextDouble() * 2.4f;
                WorldUtil.Rect(parallax, "Far", new Vector3(x, back + 1.6f + h / 2f, 0), new Vector2(2.0f, h), new Color32(0xA6, 0xC8, 0xB8, 0xFF), -39);
            }
            // back wall with panels, windows, shelves and a pipe
            float wallH = 3.0f, wallY = back + wallH / 2f;
            WorldUtil.Rect(world, "Wall", new Vector3(cx, wallY, 0), new Vector2(w, wallH), new Color32(0x8E, 0xAB, 0x96, 0xFF), -30);
            WorldUtil.Rect(world, "WallTop", new Vector3(cx, back + wallH, 0), new Vector2(w, 0.14f), new Color32(0x5C, 0x7C, 0x6C, 0xFF), -28);
            WorldUtil.Rect(world, "Skirting", new Vector3(cx, back + 0.12f, 0), new Vector2(w, 0.24f), new Color32(0x5C, 0x7C, 0x6C, 0xFF), -28);
            WorldUtil.Rect(world, "Pipe", new Vector3(cx, back + 2.55f, 0), new Vector2(w, 0.12f), new Color32(0xD9, 0xA0, 0x66, 0xFF), -27);
            int k = 0;
            for (float x = RoomMinX + 2.4f; x < RoomMaxX - 3f; x += 4.8f, k++)
            {
                WorldUtil.Rect(world, "Seam", new Vector3(x - 2.4f, wallY, 0), new Vector2(0.05f, wallH), new Color32(0x7C, 0x9A, 0x86, 0xFF), -29);
                if (k % 2 == 0)
                {   // window
                    WorldUtil.Rect(world, "WindowFrame", new Vector3(x, back + 1.55f, 0), new Vector2(2.3f, 1.5f), new Color32(0x4E, 0x6E, 0x62, 0xFF), -27);
                    WorldUtil.Rect(world, "Window", new Vector3(x, back + 1.55f, 0), new Vector2(2.1f, 1.3f), new Color32(0xCF, 0xEE, 0xF2, 0xFF), -26);
                    WorldUtil.Rect(world, "WindowBar", new Vector3(x, back + 1.55f, 0), new Vector2(0.08f, 1.3f), new Color32(0x4E, 0x6E, 0x62, 0xFF), -25);
                }
                else
                {   // shelf with flasks
                    WorldUtil.Rect(world, "Shelf", new Vector3(x, back + 1.2f, 0), new Vector2(2.4f, 0.1f), new Color32(0x6B, 0x4F, 0x3A, 0xFF), -26);
                    Color32[] cols = { new Color32(0xFF, 0xB3, 0x6B, 0xFF), new Color32(0x7F, 0xE0, 0xC8, 0xFF), new Color32(0xC9, 0xA7, 0xF0, 0xFF), new Color32(0xF2, 0xE0, 0x7A, 0xFF) };
                    for (int i = 0; i < 4; i++)
                    {
                        float fx = x - 0.9f + i * 0.6f, fh = 0.35f + (i % 2) * 0.15f;
                        WorldUtil.Rect(world, "Flask", new Vector3(fx, back + 1.25f + fh / 2f, 0), new Vector2(0.3f, fh), cols[(i + k) % 4], -25, SpriteFactory.Kind.Circle);
                        WorldUtil.Rect(world, "FlaskNeck", new Vector3(fx, back + 1.25f + fh + 0.06f, 0), new Vector2(0.1f, 0.16f), new Color32(0xEE, 0xF6, 0xF0, 0xFF), -25);
                    }
                }
            }
            // floor: base, checker tiles in perspective bands, depth lines, front edge
            WorldUtil.Rect(world, "Floor", new Vector3(cx, (front - 1.2f + back) / 2f, 0), new Vector2(w, back - front + 1.2f), new Color32(0x6E, 0x8F, 0x80, 0xFF), -22);
            int row = 0;
            for (float d = 0; d < DepthBody.MaxDepth; d += 0.75f, row++)
            {
                float y0 = DepthBody.ScreenY(d), hgt = DepthBody.ScreenY(d + 0.75f) - y0;
                int col = 0;
                for (float x = RoomMinX; x < RoomMaxX; x += 2.4f, col++)
                    if ((row + col) % 2 == 0)
                        WorldUtil.Rect(world, "Tile", new Vector3(x + 1.2f, y0 + hgt / 2f, 0), new Vector2(2.4f, hgt), new Color32(0x76, 0x98, 0x88, 0xFF), -21);
            }
            for (float d = 0; d <= DepthBody.MaxDepth + 0.01f; d += 0.75f)
                WorldUtil.Rect(world, "DepthLine", new Vector3(cx, DepthBody.ScreenY(d), 0), new Vector2(w, 0.025f), new Color32(0x5E, 0x7E, 0x70, 0xFF), -20);
            WorldUtil.Rect(world, "FrontEdge", new Vector3(cx, front - 0.85f, 0), new Vector2(w, 0.7f), new Color32(0x37, 0x59, 0x53, 0xFF), -18);
            // side walls and the exit door on the right
            float wallMid = (PaintedRoom.RoomTop + PaintedRoom.RoomBottom) / 2f;
            WorldUtil.Rect(world, "LeftWall", new Vector3(RoomMinX - 2f, wallMid, 0), new Vector2(4f, 16f), new Color32(0x37, 0x59, 0x53, 0xFF), 2000);
            WorldUtil.Rect(world, "RightWall", new Vector3(RoomMaxX + 2f, wallMid, 0), new Vector2(4f, 16f), new Color32(0x37, 0x59, 0x53, 0xFF), 2000);
            WorldUtil.Rect(world, "DoorFrame", new Vector3(ExitX, back + 1.25f, 0), new Vector2(2.2f, 2.5f), new Color32(0x3A, 0x4E, 0x48, 0xFF), -24);
            door = WorldUtil.Rect(world, "Door", new Vector3(ExitX, back + 1.15f, 0), new Vector2(1.8f, 2.3f), new Color32(0xB8, 0x5C, 0x4A, 0xFF), -23);
        }

        /// Dev / art checks: rebuild only the painted room around the actors with another room's art (DevApi "roomart").
        internal bool DevShowRoomArt(string room)
        {
            var art = assets ? assets.Room(room) : null;
            if (!art || !art.HasArt) return false;
            RoomSpace.Use(art);
            for (int i = world.childCount - 1; i >= 0; i--) Destroy(world.GetChild(i).gameObject);
            foreach (var c in world.GetComponents<RuntimeSprites>()) Destroy(c);
            var painted = PaintedRoom.Build(art, world, ExitX);
            parallax = painted.parallax; door = painted.doorLamp;
            CurrentRoom = room;   // the maze's doors are laid from this painting's own patches
            return true;
        }

        internal void LoadRemoteRoom(string room, string label)
        {
            if (CampaignMode) Node = CampaignState.Current.CurrentNode();
            GameAudio.Room(CampaignMode ? Node.kind : NodeKind.Normal);
            CurrentRoom = room;
            RoomLabel = label;
            BuildRoom();
            if (CampaignMode) BuildMazeDoors();
            if (CampaignMode) MazeBout.RoomShown();
            MazeFlood.RoomLoaded();   // 第 3 章水位: the host says whether this room floods
            if (CampaignMode) MazeTuring.RoomBuilt(this);   // 第 4 章图灵测试房: every machine builds it from the seed
            BeginRoomPlay();
            BuildHud();
            // guests act the host's story rows from their own copy of the script (LanWorld.SyncStory)
            Story = StoryStage.Build(this, rig, null);
        }

        internal PlayerController SpawnPlayer(int seat, int character)
        {
            var go = new GameObject("Player");
            go.transform.SetParent(actors);
            var body = go.AddComponent<DepthBody>();
            body.x = -6f + (seat % 2) * 0.9f; body.depth = DepthBody.Stretch(1.2f + (seat / 2) * 0.65f);
            if (Camp.Here) { var at = Camp.Arrival(seat); body.x = at.x; body.depth = at.y; }
            body.shadow = WorldUtil.Shadow(go.transform, 0.7f);
            WalkGuard.Attach(go);
            go.AddComponent<LayeredCharacterView>();
            var actor = go.AddComponent<PlayerController>();
            actor.minX = PlayerMinX; actor.maxX = PlayerMaxX;
            actor.Level = this;
            if (lan) actor.LanSeat = seat;
            Heroes.Add(actor);
            if (seat == 0) Player = actor;
            else if (!lan)
            {
                actor.keyboardEnabled = false;
                actor.Companion = new SoloCompanion(actor, seat);
                Vector2 start = actor.Companion.FormationPosition();
                body.x = start.x; body.depth = start.y;
            }
            actor.Init(assets, character);
            return actor;
        }

        internal bool CanManageSoloParty => !LanSession.Active && CampaignMode && Node.kind == NodeKind.Hub &&
            !Completed && Player && Player.IsAlive && !(Story && Story.Showing);

        int OpenCompanionSlot()
        {
            for (int seat = 1; seat < CharacterDef.Roster.Count; seat++)
                if (!Heroes.Exists(hero => hero.Companion?.Slot == seat)) return seat;
            return -1;
        }

        internal PlayerController AddSoloCompanion(int character)
        {
            int slot = OpenCompanionSlot();
            if (slot < 0) return null;
            if (!soloReserves.Remove(character, out var hero)) return SpawnPlayer(slot, character);
            var companion = new SoloCompanion(hero, slot);
            var at = companion.FormationPosition();
            Heroes.Add(hero);
            hero.JoinFromCamp();
            if (!hero.IsAlive) hero.Revive();
            hero.SetPracticeControl(companion, at.x, at.y, Player.Facing);
            return hero;
        }

        void SendToCamp(PlayerController hero)
        {
            hero.WaitAtCamp();
            Heroes.Remove(hero);
            soloReserves[hero.CharIndex] = hero;
        }

        internal bool ToggleRecruit(int character)
        {
            if (!CanManageSoloParty || !LanSession.ValidCharacter(character) || character == Player.CharIndex) return false;
            var campaign = CampaignState.Current;
            if (campaign.IsRecruited(character))
            {
                var member = Heroes.Find(h => h.CharIndex == character);
                if (member) SendToCamp(member);
                campaign.recruitedHeroes &= ~(1 << character);
            }
            else
            {
                if (!AddSoloCompanion(character)) return false;
                campaign.recruitedHeroes |= 1 << character;
            }
            campaign.Save();
            PartyChangedInCamp();
            return true;
        }

        /// Changing the controlled hero does not recruit the hero who gives up control.
        public bool TrySwitchPracticeHero(int rosterIndex)
        {
            var practice = LanMenu.CampPractice;
            if (practice == null || !CanManageSoloParty || !LanSession.ValidCharacter(rosterIndex)) return false;
            var next = Heroes.Find(hero => hero && hero.CharIndex == rosterIndex);
            if (!next) next = AddSoloCompanion(rosterIndex);
            if (!next) return false;
            if (!next.IsAlive) next.Revive();
            var previous = Player;
            if (next == previous) return true;

            int slot = next.Companion.Slot;
            float x = previous.X, depth = previous.Depth, face = previous.Facing;
            float reserveX = next.X, reserveDepth = next.Depth, reserveFace = next.Facing;
            RhinoMachines.LeaveSeat(previous);
            RhinoMachines.LeaveSeat(next);
            Heroes[Heroes.IndexOf(next)] = previous;
            Heroes[0] = Player = next;
            previous.SetPracticeControl(new SoloCompanion(previous, slot), reserveX, reserveDepth, reserveFace);
            next.SetPracticeControl(null, x, depth, face);
            next.SetPage(previous.Page);
            next.padSlot = previous.padSlot;
            practice.soloCharacter = rosterIndex;
            if (!practice.IsRecruited(previous.CharIndex)) SendToCamp(previous);
            RunState.Begin(next, RunState.Current.Data);
            PartyChangedInCamp();
            PracticeHeroChanged?.Invoke(next);
            return true;
        }

        internal PlayerController NearestHero(float x, float depth)
        {
            PlayerController closest = null;
            float best = float.MaxValue;
            foreach (var hero in Heroes)
            {
                if (!LanWorld.Available(hero)) continue;
                float dx = hero.X - x, dz = hero.Depth - depth;
                float distance = dx * dx + dz * dz;
                if (distance < best) { best = distance; closest = hero; }
            }
            return closest;
        }

        void BuildHud()
        {
            // World-space canvas glued to the camera rig: the 1920x1080 reference frame, fitted into the view by HudFit.
            var go = new GameObject("HUD", typeof(RectTransform));
            go.transform.SetParent(rig, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            canvas.sortingOrder = 5000;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(1920, 1080);
            rt.localScale = Vector3.one / GameConst.PPU;
            rt.localPosition = Vector3.zero;
            go.AddComponent<HudFit>();   // windows that are not 16:9: keep the panels inside the cropped view
            go.AddComponent<UnityEngine.UI.GraphicRaycaster>();   // clickable HUD (workshop buttons)
            if (!FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>())
                new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            go.AddComponent<DamageNumbers>();
            // the route has no strip in battle any more; the pause menu's route page shows it
            if (CampaignMode && LanMenu.CampPractice == null) LanMenu.RefreshRouteIfOpen();
            if (CampaignMode && LanMenu.CampPractice == null) MazeMiniMap.Attach(rt, this);   // 示波器 (maze chapters only; co-op too)
            // co-op guests get the same HUD as the host, fed by their seat's HUD row (LanWorld.LocalSeatHud)
            hud = go.AddComponent<LevelHud>();
            hud.Init(this, assets);
            SetLoadingRunner();
        }

        /// The local hero runs on the loading screen (a co-op guest's own character, not the host's).
        void SetLoadingRunner()
        {
            CharacterDef def = null;
            if (lan && !LanSession.IsHost)
            {
                var mine = System.Array.Find(LanSession.Slots, s => s.seat == LanSession.LocalSeat);
                if (mine != null && LanSession.ValidCharacter(mine.character)) def = CharacterDef.Roster[mine.character];
            }
            else if (Player) def = Player.Def;
            if (def != null) LoadingScreen.SetRunner(assets.Clip(def.groundRunId ?? def.id + "-run", def.id + "-run", def.id + "-walk"));
        }

        /// Rebuild the level for the room the campaign moved to (or the same room after a defeat).
        static void ReloadScene() => SceneSwap.Again();

        /// Endless mode (dev panel): keep this many grunts on screen, one new one every EndlessInterval seconds.
        public static int EndlessCount = 5;
        public static float EndlessInterval = 1.2f;
        float endlessClock;
        public int EndlessSpawned { get; private set; }

        void EndlessTick()
        {
            if (!Dev.Endless || !Player || !Player.IsAlive) return;
            if ((endlessClock -= Time.deltaTime) > 0) return;
            int grunts = 0; foreach (var e in Enemy.All) if (e.Living && !e.isBoss) grunts++;
            if (grunts >= EndlessCount) return;
            endlessClock = EndlessInterval;
            float side = Random.value < 0.5f ? -1f : 1f;
            float x = Player.Body.x + side * Random.Range(6f, 9f);
            if (x < PlayerMinX + 0.5f || x > PlayerMaxX - 0.5f) x = Player.Body.x - side * Random.Range(6f, 9f);
            x = Mathf.Clamp(x, PlayerMinX, PlayerMaxX);
            SpawnEnemy(x, Random.Range(DepthBody.MinDepth + 0.2f, DepthBody.MaxDepth - 0.2f), 0, Random.value < 0.3f ? ToughKind : GruntKind);
            EndlessSpawned++;
        }

        /// The legacy boss: the prince with a boss brain (see Enemy).
        /// Big banner across the screen (boss lines).
        public void Announce(string text, float seconds) { if (hud) hud.Banner(text, seconds); }
        /// A banner for this machine only (its own camp.json, as what the chief sold it): a host's is not sent to the guests.
        internal void AnnounceHere(string text, float seconds) { if (hud) hud.Banner(text, seconds, shared: false); }

        /// A boss outside the campaign flow (legacy room, dev panel, boss playtest). Without a prefix: the legacy boss (the prince's
        /// body with the first boss's four moves); with one: that boss with its own move list.
        public Enemy SpawnBoss(float x, float depth, string prefix = null)
        {
            var go = new GameObject(prefix ?? LegacyBossKind);
            go.transform.SetParent(actors);
            go.AddComponent<DepthBody>();
            go.AddComponent<LayeredCharacterView>();
            var e = go.AddComponent<Enemy>();
            e.minX = PlayerMinX; e.maxX = PlayerMaxX;
            e.clipPrefix = prefix ?? LegacyBossKind; e.bossDef = prefix == null ? BossCatalog.Legacy : BossCatalog.For(prefix); e.displayName = NameOf(prefix ?? LegacyBossKind); e.isBoss = true;
            e.CombatLevel = 3;
            e.maxHp = BossHp; e.poiseMax = 160; e.moveSpeed = 1.5f; e.depthSpeed = 1.0f; e.attackDamage = 16; e.bounty = 200;
            e.halfWidth = 1.0f; e.bodyHeight = 1.9f;
            e.Init(assets, Player, x, depth);
            Spawned.Add(e);
            e.ArriveFx();
            GameAudio.Action(GameAudio.Cue.BossArrive, e.X);
            GameFeel.Shake(0.4f, 0.4f);
            return e;
        }
        public static int BossHp = 3600;   // 2400 before 主创 2026-12-08 (the heavy row of the difficulty plan)

        public Enemy SpawnEnemy(float x, float depth, int hp = 0, string kind = GruntKind)
        {
            var go = new GameObject(kind);
            go.transform.SetParent(actors);
            go.AddComponent<DepthBody>();
            go.AddComponent<LayeredCharacterView>();
            var e = go.AddComponent<Enemy>();
            e.minX = PlayerMinX; e.maxX = PlayerMaxX;
            e.maxHp = hp > 0 ? hp : Enemy.TunedHp;
            e.moveSpeed = Enemy.TunedMoveSpeed; e.attackDamage = Enemy.TunedAttack; e.bounty = Enemy.TunedBounty;
            e.clipPrefix = kind; e.displayName = NameOf(kind);
            if (kind == ToughKind)
            {   // the tough one: more HP, a little slower, hits harder
                e.CombatLevel = 2;
                if (hp <= 0) e.maxHp = Mathf.RoundToInt(Enemy.TunedHp * 1.5f);
                e.moveSpeed *= 0.85f; e.attackDamage += 4; e.bounty += 5; e.halfWidth = 0.55f;
            }
            e.Init(assets, Player, x, depth);
            Spawned.Add(e);
            FxClip.Play("enemy-spawn", e.Body.GroundPoint, e.Body.SortingOrder + 5, width: 1.9f, seconds: .9f, share: true);
            GameAudio.Action(GameAudio.Cue.EnemySpawn, e.X);
            return e;
        }

        /// Every campaign kill's 经费 is the bounty below times this, rounded (tuning key bounty.scale). 经费 only buys study
        /// resources from the merchant, so this sets how much a player can buy.
        public static float BountyScale = .08f;   // 1 before 主创 2026-12-08 (中档 of the loot plan)

        /// Spawn a campaign enemy. moves: the playthrough whose moves it has (0: this one's; the developer panel asks
        /// for the second playthrough's extra moves of the first chapters' grunts, Enemy.ExtraMovesFrom).
        public Enemy SpawnCampaignEnemy(EnemyDef def, float x, float depth, int moves = 0)
        {
            var s = CampaignState.Current;
            int ch = Node.chapter != null ? Node.chapter.number : 6;
            // later chapters and playthroughs hit harder (the playthrough's share is CycleBalance.Strength)
            float scale = (1f + 0.18f * (ch - 1)) * CycleBalance.StrengthOf(s.playthrough);
            var go = new GameObject(def.prefix);
            go.transform.SetParent(actors);
            go.AddComponent<DepthBody>();
            go.AddComponent<LayeredCharacterView>();
            var e = go.AddComponent<Enemy>();
            e.minX = PlayerMinX; e.maxX = PlayerMaxX;
            e.displayName = def.name;
            e.CombatLevel = 1 + ((Mathf.Max(1,s.playthrough)-1)*Campaign.Chapters.Length + ch-1)*3 + (int)def.tier;
            e.clipPrefix = def.prefix;
            e.playthrough = moves > 0 ? moves : Mathf.Max(1, s.playthrough);
            e.studyWorth = StudyDrops.WorthOf(def.tier);
            e.moveSpeed = Enemy.TunedMoveSpeed * def.speedMult;
            switch (def.tier)
            {
                case EnemyTier.Mob:
                    e.maxHp = Mathf.RoundToInt(Enemy.TunedHp * scale * def.hpMult);
                    e.attackDamage = Mathf.RoundToInt(Enemy.TunedAttack * Mathf.Sqrt(scale)) + def.damageBonus;
                    e.bounty = Enemy.TunedBounty + 2 * ch;
                    break;
                case EnemyTier.Elite:
                    e.maxHp = Mathf.RoundToInt(Enemy.TunedHp * 3.2f * scale * def.hpMult);
                    e.attackDamage = Mathf.RoundToInt((Enemy.TunedAttack + 6) * Mathf.Sqrt(scale)) + def.damageBonus;
                    e.bounty = Enemy.TunedBounty * 4 + 5 * ch;
                    e.moveSpeed *= 0.9f; e.halfWidth = 0.7f; e.bodyHeight = 1.2f;
                    e.isElite = true;   // a poise meter instead of flinching (Enemy.ElitePoise)
                    break;
                default:
                    e.isBoss = true;
                    e.enrageAt = CycleBalance.EnrageOf(s.playthrough);
                    e.maxHp = Mathf.RoundToInt(BossHp * scale * def.hpMult * (Node.kind == NodeKind.Final ? 1.5f : 1f));
                    e.poiseMax = 160; e.moveSpeed = 1.5f * def.speedMult; e.depthSpeed = 1.0f;
                    e.attackDamage = Mathf.RoundToInt(16 * Mathf.Sqrt(scale)) + def.damageBonus;
                    e.bounty = 200 + 40 * ch;
                    e.halfWidth = 1.0f; e.bodyHeight = 1.9f;
                    break;
            }
            if (BountyScale != 1f) e.bounty = Mathf.Max(0, Mathf.FloorToInt(e.bounty * BountyScale + .5f));
            if (Party > 1)
            {   // a co-op party meets tougher enemies (CoopScaling); their attack is the one-player game's
                e.maxHp = Mathf.RoundToInt(e.maxHp * CoopScaling.Health(def.tier, Party));
                if (e.isBoss) e.poiseMax = Mathf.RoundToInt(e.poiseMax * CoopScaling.BossPoise(Party));
                e.coopParty = Party; e.coopTier = def.tier;
            }
            // bigger than the heroes for weight; a boss sizes itself from its art in Init
            if (def.tier == EnemyTier.Mob) e.visualScale = Enemy.MobScale;
            else if (def.tier == EnemyTier.Elite) e.visualScale = Enemy.EliteScale;
            e.Init(assets, Player, x, depth);
            if (brainPack != NoBrain && def.tier != EnemyTier.Boss) e.GiveBrain(brainPack, brainArena);   // 怪物群 (Enemy.Brain.cs)
            if (registerWave && lan) LanProgress.RegisterEnemy(e);
            Spawned.Add(e);
            bool big = def.tier == EnemyTier.Boss;
            if (def.tier == EnemyTier.Elite) e.ShowAura(EliteAura(def.prefix));
            if (big) e.ArriveFx();
            else FxClip.Play("enemy-spawn", e.Body.GroundPoint, e.Body.SortingOrder + 5, width: 1.9f, seconds: .9f, share: true);
            if (e.clipPrefix == "prince")
                SkillFx.Flash(e.Body.GroundPoint + Vector3.up * .28f, new Color(1f, .70f, .27f), 2.65f, 1.15f, 1.6f, share: true, peakAt: .43f);
            GameAudio.Action(big ? GameAudio.Cue.BossArrive : GameAudio.Cue.EnemySpawn, e.X);
            return e;
        }

        /// Each chapter's elite wears its own element: the tether machines crackle, the tank sprayer burns, and so on.
        static string EliteAura(string prefix) => prefix switch
        {
            "twintether" => "thunder", "twintank" => "fire", "finpack" => "water", "predictor" => "wind", "lockdown" => "dark",
            "twinseal" => "poison", _ => "light"
        };

        /// A boss's summoned helpers: the chapter's grunts in the campaign, jelly blobs in the legacy room.
        public Enemy SpawnMinion(float x, float depth)
        {
            if (!CampaignMode) return SpawnEnemy(x, depth);
            var pool = Node.chapter != null ? Node.chapter.mobs : Campaign.Chapters[Random.Range(0, Campaign.Chapters.Length)].mobs;
            return SpawnCampaignEnemy(pool[Random.Range(0, pool.Length)], x, depth);
        }

        // The first pair arrives in the entrance lane, within one dash of each other. In the
        // next wave each lane has its own pair, so changing lanes or using an area skill matters.
        void FirstChapterPracticeWave(int wave)
        {
            var mobs = Node.chapter.mobs;
            var shield = System.Array.Find(mobs, m => m.prefix == GruntKind);
            if (wave == 1)
            {
                float lane = DepthBody.Stretch(1.2f);
                SpawnCampaignEnemy(shield, 1.4f, lane);
                SpawnCampaignEnemy(shield, 3.1f, lane);
                return;
            }

            var hopper = System.Array.Find(mobs, m => m.prefix == "hopper");
            var tether = System.Array.Find(mobs, m => m.prefix == "tether");
            float front = DepthBody.Stretch(.65f), back = DepthBody.Stretch(2.15f);
            SpawnCampaignEnemy(hopper, 10f, front);
            SpawnCampaignEnemy(tether, 11.5f, front);
            SpawnCampaignEnemy(hopper, 10f, back);
            SpawnCampaignEnemy(tether, 11.5f, back);
        }

        void SpawnLabCombat()
        {
            // A nearby pair engages first; the remaining three have farther to travel.
            // Use the regular enemy and bounty pipelines, including the party and playthrough scaling.
            var mobs = Node.chapter.mobs;
            var hopper = System.Array.Find(mobs, m => m.prefix == "hopper");
            var tether = System.Array.Find(mobs, m => m.prefix == "tether");
            var shield = System.Array.Find(mobs, m => m.prefix == GruntKind);
            void Spawn(EnemyDef enemy, float x, float lane)
            {
                var actor = SpawnCampaignEnemy(enemy, x, DepthBody.Stretch(lane));
                actor.hp = actor.maxHp = Mathf.Max(1, Mathf.RoundToInt(actor.maxHp * .7f));
                actor.attackDamage = Mathf.Max(1, Mathf.RoundToInt(actor.attackDamage * .7f));
            }
            Spawn(hopper, 1.4f, .95f);
            Spawn(tether, 3.4f, 1.55f);
            Spawn(shield, 12f, 1.25f);
            Spawn(hopper, 14.5f, 2.2f);
            Spawn(tether, 17f, .65f);
        }

        /// The players a room's enemies are counted and scaled for: 1 in the one-player game and in a co-op room with a
        /// single seat online.
        int Party => lan ? lan.PartySize : 1;

        /// The co-op party has become smaller in the middle of a room (LanWorld.FitParty): every enemy standing there keeps its
        /// share of health and poise on the smaller meters. What has yet to come is counted for the new size by itself.
        internal void FitEnemies(int players)
        {
            foreach (var e in Enemy.All)
                if (e && e.coopParty > players) e.FitParty(players);
        }

        void CampaignWave(int n)
        {
            var c = Node.chapter;
            EnemyDef RandomMob() => c.mobs[Random.Range(0, c.mobs.Length)];
            // now, or in a locked room's batches (Arena)
            void Spawn(System.Action a) { if (arenaQueue != null) arenaQueue.Add(a); else a(); }
            // The chapter's mobs on `spots`, first to last: the one-player wave's `solo` of them, and more for a co-op
            // party, next to `others` enemies that are not mobs. Together the mobs pay what `paid` mobs pay (PaidWave1).
            void Mobs(IReadOnlyList<Vector2> spots, int solo, int paid, int others = 0)
            {
                int count = Mathf.Min(CoopScaling.WaveMobs(solo, Party, others), spots.Count);
                paid = Mathf.Min(paid, solo);
                for (int i = 0; i < count; i++)
                {
                    var def = RandomMob(); var at = spots[i]; int k = i;
                    Spawn(() => CoopScaling.Share(SpawnCampaignEnemy(def, at.x, at.y), paid, count, k));
                }
            }
            switch (Node.kind)
            {
                case NodeKind.Normal:
                    if (CampaignState.Current.FirstChapterPracticeRoom)
                    {   // a staged lesson: a co-op party meets the same few mobs, with co-op health
                        FirstChapterPracticeWave(n);
                        break;
                    }
                    if (Enemy.BrainOn) { Packs(n == 1 ? SoloWave1 : SoloWave2, n == 1 ? PaidWave1 : PaidWave2); break; }   // 分区刷怪
                    if (n == 1) Mobs(CampaignWave1, SoloWave1, PaidWave1); else Mobs(CampaignWave2, SoloWave2, PaidWave2);
                    break;
                case NodeKind.Elite:
                    // a locked room: awake from the start, out of the floor a few at a time (Enemy.Brain.cs)
                    if (n == 1) Arena(() => Mobs(CampaignWave1, SoloWave1, PaidWave1));
                    else if (n < TotalWaves) Arena(() => Mobs(CampaignWave2, SoloWave2, PaidWave2));   // 撑过三波: more mobs before the elites
                    else Arena(() =>
                    {   // the elite in the middle (more of them by playthrough, CycleBalance.Elites), EliteWaveMobs of the
                        // chapter's mobs around it; a third elite or more takes a mob's place
                        int elites = Mathf.Clamp(CycleBalance.ElitesOf(CampaignState.Current.playthrough), 0, EliteSpots.Length);
                        for (int i = 0; i < elites; i++) { var at = CampaignWave2[EliteSpots[i]]; Spawn(() => SpawnCampaignEnemy(c.elite, at.x, at.y)); }
                        var free = new List<Vector2>();
                        foreach (int i in EliteRoomMobSpots)
                        {   // free unless one of this room's elites stands on it (spots 6 and up never hold an elite)
                            int elite = System.Array.IndexOf(EliteSpots, i);
                            if (elite < 0 || elite >= elites) free.Add(CampaignWave2[i]);
                        }
                        Mobs(free, EliteRoomSoloMobs(elites), EliteRoomPaidMobs(elites), elites);
                    });
                    break;
                case NodeKind.Fun:
                    SpawnLabCombat();
                    break;
                default:   // Boss / Final
                {
                    var b = SpawnCampaignEnemy(Node.boss, 4.5f, DepthBody.Stretch(1.4f));   // on screen at once: the camera starts around x 0
                    CampaignBoss = b;
                    GameFeel.Shake(0.4f, 0.4f);
                    break;
                }
            }
        }

        // ---------------------------------------------------------------- 怪物群：分区和分批 (第五张清单第 19–21 条)
        const int NoBrain = int.MinValue;
        int brainPack = NoBrain, nextPack, pendingSpawns;
        bool brainArena;
        /// Batches a locked room's enemies come out in, this far apart (tuning key enemy.arenaBatch; 0: all at once).
        public static float ArenaBatchSeconds = .8f;
        public static int ArenaBatchSize = 2;

        /// An ordinary maze room: the wave's mobs in 2–3 small packs, each standing in its own patch of the room, not yet
        /// aware of anyone (Enemy.Brain.cs). The same mobs, count and pay as before; only where and when they come at you.
        void Packs(int solo, int paid, int exact = 0)
        {
            var c = Node.chapter;
            int count = exact > 0 ? exact : Mathf.Min(CoopScaling.WaveMobs(solo, Party, 0), CoopScaling.MaxWaveCap);
            paid = Mathf.Min(paid, solo);
            int packs = count <= 3 ? 1 : count <= 6 ? 2 : 3;
            // the first patch beyond a half screen from the door (Enemy.AlertRange), the last short of the far end
            float from = 15f, to = PlayerMaxX - 5f;
            var centres = new Vector2[packs];
            for (int p = 0; p < packs; p++)
            {
                float x = packs == 1 ? (from + to) * .5f : Mathf.Lerp(from, to, p / (float)(packs - 1));
                centres[p] = new Vector2(x + Random.Range(-1.5f, 1.5f), Random.Range(.7f, 2.3f));
            }
            int first = nextPack;
            nextPack += packs;
            for (int i = 0; i < count; i++)
            {
                int p = i % packs;
                var at = centres[p] + new Vector2(Random.Range(-1.6f, 1.6f), Random.Range(-.75f, .75f));
                float depth = DepthBody.Stretch(Mathf.Clamp(at.y, .15f, 2.85f));
                brainPack = first + p; brainArena = false;
                try { CoopScaling.Share(SpawnCampaignEnemy(c.mobs[Random.Range(0, c.mobs.Length)], Mathf.Clamp(at.x, PlayerMinX + 2f, PlayerMaxX - 1f), depth), paid, count, i); }
                finally { brainPack = NoBrain; }
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// The crowd comparison (do crowd): clear the room, then `count` of the chapter's mobs, the new way (packs, not yet
        /// aware, walked by the graph) or the old (the first wave's spots, all coming at once).
        internal void DevCrowd(int count, bool brained)
        {
            foreach (var e in Enemy.All.ToArray()) if (e && !e.isBoss) Destroy(e.gameObject);
            Spawned.RemoveAll(e => !e);
            bool was = Enemy.BrainOn;
            Enemy.BrainOn = brained;
            try
            {
                if (brained) Packs(count, count, count);
                else for (int i = 0; i < count && i < CampaignWave1.Length; i++)
                    SpawnCampaignEnemy(Node.chapter.mobs[Random.Range(0, Node.chapter.mobs.Length)], CampaignWave1[i].x, CampaignWave1[i].y);
            }
            finally { Enemy.BrainOn = was; }
        }
#endif

        /// A locked room's wave: everything it spawns is awake at once and comes out of the floor ArenaBatchSize at a time.
        void Arena(System.Action spawn)
        {
            if (!Enemy.BrainOn) { spawn(); return; }
            var batch = new List<System.Action>();
            arenaQueue = batch;
            brainPack = -1; brainArena = true;
            try { spawn(); } finally { brainPack = NoBrain; arenaQueue = null; }
            for (int i = 0; i < batch.Count; i++)
            {
                float delay = ArenaBatchSeconds * (i / Mathf.Max(1, ArenaBatchSize));
                if (delay <= 0f) { brainPack = -1; brainArena = true; try { batch[i](); } finally { brainPack = NoBrain; } }
                else { pendingSpawns++; StartCoroutine(SpawnLater(delay, batch[i])); }
            }
        }

        List<System.Action> arenaQueue;
        /// The host is still bringing a locked room's wave out of the floor (Arena): not all of it stands there yet.
        public bool StillSpawning => pendingSpawns > 0;

        System.Collections.IEnumerator SpawnLater(float delay, System.Action spawn)
        {
            yield return new WaitForSeconds(delay);
            pendingSpawns--;
            if (Completed || (lan && !LanSession.IsHost)) yield break;
            registerWave = true; brainPack = -1; brainArena = true;
            try { spawn(); } finally { registerWave = false; brainPack = NoBrain; }
        }

        /// Mobs one player meets beside `elites` elites in an elite room's second wave: a third elite or more takes a mob's place.
        public static int EliteRoomSoloMobs(int elites) => Mathf.Max(0, EliteWaveMobs - Mathf.Max(0, elites - 2));
        /// What they pay between them, counted in mobs (PaidEliteMobs, one fewer for each elite past the second).
        public static int EliteRoomPaidMobs(int elites) => Mathf.Min(EliteRoomSoloMobs(elites), Mathf.Max(0, PaidEliteMobs - Mathf.Max(0, elites - 2)));

        bool registerWave;
        public void SpawnWave(int n)
        {
            if (CampaignMode)
            {
                Wave = n; registerWave = true; try { CampaignWave(n); } finally { registerWave = false; }
                return;
            }
            Wave = n;
            foreach (var p in n == 1 ? Wave1 : Wave2) SpawnEnemy(p.x, p.y);
        }

        // ---------------------------------------------------------------- loop
        void Update()
        {
            if (LanMenu.SoloPaused) { SavePerformance(); return; }
            if (CampaignMode) ScholayCoins.Watch(CampaignState.Current);   // 肖莱币: every machine pays its own camp.json
            if (CampaignMode && LanMenu.CampPractice == null) CampSave.SeeGear(LanMenu.LocalBag);
            if (lan && (!LanSession.IsHost || !lan.Playing || lan.CheckOutcome())) return;
            float dt = Time.unscaledDeltaTime;
            Spawned.RemoveAll(e => !e);
            EndlessTick();
            TickPerformance();
            if (AutoWaves && Wave > 0 && !Cleared && EnemiesAlive == 0)
            {
                if (Wave < TotalWaves)
                {
                    if (waveDelay < 0) waveDelay = 1.0f;
                    else if ((waveDelay -= dt) <= 0) { waveDelay = -1f; SpawnWave(Wave + 1); }
                }
                else OpenExit();
            }
            TickMazeShift();   // 迷宫变化: what was asked for in this room happens once it is clear
            TickSpoils(dt);   // 首领宝箱, then the crates brought along
            TickWayUp(dt);
            if (lan) return;
            TickSoloGrowth();
            if (CampaignMode && MazeDoorsActive) { TickMazeExit(); TickMazeDoors(); }
            else if (Cleared && !Completed && !spoils && Player.IsAlive && !SkyLift.Holding(Player) && !(Story && Story.Showing) && AtRoomExit(Player.Body.x, Player.Body.depth))
            {
                if (LanMenu.CampPractice != null) { LanMenu.LeaveCampPractice(); return; }
                if (CampaignMode)
                {   // on to the next room of the campaign: save, then rebuild the level for it
                    if (!CampaignState.Current.Advance()) return;
                    advanceIn = 0.75f;   // then a quarter second of fade into the loading screen
                    if (Camp.Here) BoardFlight();
                }
                Completed = true;
            }
            if (advanceIn > 0 && (CampFlight.Running ? CampFlight.Over : (advanceIn -= dt) <= 0)) { advanceIn = -1f; LoadingScreen.Load(ReloadScene); }
            if (!Player.IsAlive)
            {   // defeat: restart the room after a moment (Enter restarts at once)
                if (!fallen)
                {   // back to camp: the carried 经费 is gone; resources and skill levels stay
                    fallen = true;
                    restartIn = 3.5f;
                    if (CampaignMode && LanMenu.CampPractice == null && Node.cell != null)
                        SkyLift.Claw(world, Heroes.FindAll(h => h && h.gameObject.activeInHierarchy));   // 迦翌学妹's claw takes the party home
                    if (CampaignMode && LanMenu.CampPractice == null)
                    {
                        RunState.Current?.ReturnToCamp();
                        // the run is over (主创 2026-12-17): back to the camp, and the next departure starts chapter 1 again
                        CampaignState.Current.Fall();
                        CampaignState.Current.Save();
                    }
                    FallVeil.Show(transform);   // no words (the lead, 12-18): the screen darkens with the hurt sound
                }
                else if (RestartEnabled && (restartIn -= dt) <= 0) LoadingScreen.Load(ReloadScene);   // asked again each frame of the fade: harmless
            }
            else if (fallen) { fallen = false; restartIn = -1f; }   // revived where they fell (camp trial, dev panel)
        }

        public bool RestartEnabled = true;

        internal void SetReplicaWave(int wave) => Wave = wave;
        internal void SetReplicaExit(bool announce)
        {
            if (announce && (!CampaignMode || !Peaceful)) GameAudio.Play(GameAudio.Cue.Clear);
            Cleared = true;
            if (door && !LeavesByLadder) door.color = new Color32(0x7F, 0xE0, 0xC8, 0xFF);
            ShowMerchant();
        }

        public void OpenExit()
        {
            if (Cleared) return;
            BeginSpoils();   // 表现: judged first, so that every save from here on has the same colours
            // leaving from here on comes back to the room as it is now, before its prizes fall (co-op: LanProgress.RoomCleared)
            if (!lan && CampaignMode && !Peaceful && LanMenu.CampPractice == null && !CampaignState.Current.roomWon)
                CampaignState.Current.MarkRoom(won: true);
            if (!CampaignMode || !Peaceful) GameAudio.Play(GameAudio.Cue.Clear);
            Cleared = true;
            if (lan && LanSession.IsHost) { lan.RoomCleared(); LanRoomGear(); }
            if (!lan) SoloRoomGrowth();
            ShowMerchant();
            if (!lan && Player.IsAlive)
                foreach (var hero in Heroes)
                    if (hero.Companion != null && !hero.IsAlive) hero.Revive();
            if (!CampaignMode || Node.kind == NodeKind.Boss || Node.kind == NodeKind.Final)
                foreach (var hero in Heroes)
                    if (hero && hero.isActiveAndEnabled && hero.IsAlive) hero.VictoryPose();
            if (!lan && CampaignMode && LanMenu.CampPractice == null) LanProgress.AwardSoloRoom(Player, CampaignState.Current);
            if (!lan) SoloRoomGear();
            if (CampaignMode) MazeFlood.RoomCleared(this);   // 第 3 章水位警报
            if (CampaignMode) MazeTriggerRoom.RoomCleared(this);   // 第 2 章黑拳台, 第 6 章日影: decided as the room is won
            if (door && !LeavesByLadder) door.color = new Color32(0x7F, 0xE0, 0xC8, 0xFF);   // a won boss room is left by the ladder (WayUp)
            SoloFunClearGear();
            // no banner (the lead, 12-18: no words in play): the clear sound, the exit lamp turning green and the doors
            // lighting up say the room is open; a boss's own death effect and sound say it fell
            if (!CampaignMode) return;
            // the rest of the four come in behind the party and wait by the exit (camp and interludes place their own)
            // (7g: by the air-drop crate when one fell, where every player goes; each says a line for the chapter, BystanderTalk)
            // (a chapter's boss room: with the 首领宝箱, TickSpoils, unless a scene needs them first)
            if (spoils) { if (spoilsPlaced = BossSceneToTell) PlaceBystanders(Gathering.Entrance, walkIn: true); }
            else if (Node.kind != NodeKind.Hub && Node.kind != NodeKind.Interlude) PlaceBystanders(CrateLanding != null ? Gathering.Crate : LeavesByLadder ? Gathering.Entrance : Gathering.Exit, walkIn: true);
            if (!lan || LanSession.IsHost) ClearedStory();
        }

        /// The camp and the interlude rooms: nobody to fight, nothing to win.
        internal bool Peaceful => CampaignMode && (Node.kind == NodeKind.Hub || Node.kind == NodeKind.Interlude || Node.revisit || Calm(Node.kind));

        bool cameraPlaced;
        float leaned;   // DoorWalk.Lean as the camera has it
        void LateUpdate()
        {
            // a fixed-size camera follows this machine's hero, left/right and up/down; the far layer drifts slower (parallax)
            if (!parallax) return;
            if (!cameraPlaced) { SnapCamera(); return; }
            if (Story && Story.Theatre && Story.Theatre.Frame(out var staged))
            {   // the story has the camera
                rig.position = new Vector3(staged.x, staged.y, 0); leaned = 0f;
                parallax.position = new Vector3(staged.x * .35f, staged.y * .35f, 0);
                return;
            }
            var want = CameraTarget();
            if (GlanceTarget(out var look)) want = look;   // 迷宫变化: a look at a door that changed out of sight
            float k = 1f - Mathf.Pow(0.002f, Time.unscaledDeltaTime);
            var at = Vector2.Lerp(rig.position - Vector3.right * leaned, want, k);
            leaned = DoorWalk.Lean; at.x += leaned;
            rig.position = new Vector3(at.x, at.y, 0);
            parallax.position = new Vector3(at.x * 0.35f, at.y * 0.35f, 0);
        }

        /// Jump the camera to its target at once (room start; test helper).
        public void SnapCamera()
        {
            if (!parallax || (!lan && !Player)) return;
            var want = CameraTarget(snap: true); leaned = DoorWalk.Lean; want.x += leaned;
            rig.position = new Vector3(want.x, want.y, 0);
            parallax.position = new Vector3(want.x * 0.35f, want.y * 0.35f, 0);
            cameraPlaced = true;
        }

        /// Half the width of the band around the middle of the view the hero moves in without moving the camera.
        internal const float CameraDeadZone = 1.6f;
        float cameraFocusX;

        /// Where the camera looks: the hero (in co-op this machine's own hero, LanWorld.Focus) left and right, at the height
        /// that suits the depth the hero stands at. Left and right the camera holds still while the hero stays within
        /// CameraDeadZone of the middle and only follows once the hero walks past that band, so turning round or stepping
        /// back and forth in a fight does not swing the view (it used to look 1.2 ahead of the facing, which jumped 2.4
        /// at every turn and made players dizzy; 2026-12-11).
        Vector2 CameraTarget(bool snap = false)
        {
            var cam = Camera.main;   // half the view width: 9.6 at 16:9, less in narrower windows (CameraFit)
            float half = cam ? Mathf.Min(9.6f, cam.orthographicSize * cam.aspect) : 9.6f;
            float hero = lan ? lan.ViewX : Player.Body.x;
            float depth = lan ? lan.ViewDepth : Player.Body.depth;
            float lo = RoomMinX + half, hi = RoomMaxX - half;
            if (CampFlight.Look is { } pad) return new Vector2(Mathf.Clamp(pad.x, lo, hi), CameraY(DepthBody.MaxDepth));
            // the band lives in clamped camera space, so against a room wall the hero does not first have to walk back
            // through a band the camera never showed
            if (snap) cameraFocusX = hero;
            else cameraFocusX = Mathf.Clamp(cameraFocusX, hero - CameraDeadZone, hero + CameraDeadZone);
            cameraFocusX = Mathf.Clamp(cameraFocusX, lo, hi);
            return new Vector2(cameraFocusX, CameraY(depth));
        }

        /// Camera height for a hero standing at `depth`: centred on the hero's chest, but never past the painted room. Over the
        /// front of the floor that keeps it at the room's bottom (the whole floor, the lip and the foreground pieces in view);
        /// towards the back wall it rises with the hero and shows more of the wall.
        internal static float CameraY(float depth)
        {
            const float Chest = 1.2f;   // the point of the hero the camera centres on, above the feet
            var cam = Camera.main;
            float halfH = cam ? cam.orthographicSize : 5.4f;
            float low = PaintedRoom.RoomBottom + halfH, high = PaintedRoom.RoomTop - halfH;
            if (low >= high) return (low + high) / 2f;
            float feet = DepthBody.ScreenY(Mathf.Clamp(depth, DepthBody.MinDepth, DepthBody.MaxDepth));
            return Mathf.Clamp(feet + Chest, low, high);
        }

        internal bool AtRoomExit(float x, float depth) => Camp.Here ? CampPad.SoloAboard : !LeavesByLadder &&
            x >= ExitX - .9f && (!CampaignMode || !CampaignState.Current.FirstChapterPracticeRoom || depth >= SchoolExitMinDepth);

        /// Test helper: put a hero where it leaves the room: the right end, aboard at the camp's landing pad, or up the ladder
        /// of a won boss room (at once when it hangs, else as soon as it does).
        internal static void StandAtExit(PlayerController p, float depth = float.NaN)
        {
            if (Camp.Here) CampPad.TestBoard(p, press: true);
            else if (FindFirstObjectByType<LevelDirector>() is { LeavesByLadder: true } d) { if (!d.atLadder.Contains(p)) d.atLadder.Add(p); }
            else if (float.IsNaN(depth)) p.Body.x = ExitX;
            else p.Teleport(ExitX, depth, 1f);
        }

        /// Test helper: remove every enemy at once.
        public void ClearEnemies()
        {
            foreach (var e in Enemy.All.ToArray())
            {
                if (e.Body.shadow) Destroy(e.Body.shadow.gameObject);
                e.gameObject.SetActive(false);
                Destroy(e.gameObject);
            }
            Spawned.Clear();
        }
    }
}
