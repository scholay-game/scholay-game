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
        public const float RoomMinX = -9.6f, RoomMaxX = 38.4f;      // 48 units = 2.5 screens
        public const float PlayerMinX = -8.8f, PlayerMaxX = 37.7f;
        public const float ExitX = 36.6f;
        // spawn spots (x, depth) laid out on the old 3-deep floor and spread over the deeper one (DepthBody.Stretch)
        static readonly Vector2[] Wave1 = Stretched(new Vector2(4f, 1.0f), new Vector2(7.5f, 2.2f), new Vector2(10f, 0.5f));
        static readonly Vector2[] Wave2 = Stretched(new Vector2(22f, 0.4f), new Vector2(25f, 1.6f), new Vector2(27.5f, 2.6f), new Vector2(30f, 1.0f));
        // campaign rooms field bigger crowds: five in the first wave, six in the second, spread over the floor's depth
        static readonly Vector2[] CampaignWave1 = Stretched(
            new Vector2(4f, 1.0f), new Vector2(6f, 2.6f), new Vector2(7.5f, 0.3f), new Vector2(9f, 1.8f), new Vector2(11f, 0.8f));
        static readonly Vector2[] CampaignWave2 = Stretched(
            new Vector2(21f, 0.4f), new Vector2(23f, 2.2f), new Vector2(25f, 1.2f), new Vector2(27f, 2.7f), new Vector2(28.5f, 0.5f), new Vector2(30f, 1.7f));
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
        public int TotalWaves => !CampaignMode ? 2 : Node.kind == NodeKind.Normal || Node.kind == NodeKind.Elite ? 2 : Node.kind == NodeKind.Hub || Node.kind == NodeKind.Interlude ? 0 : 1;

        /// Campaign mode (CAMPAIGN.md): the room, enemies and boss come from CampaignState. Off for the legacy playtest,
        /// which stages its own checks in the first Scola corridor (c1a).
        public static bool UseCampaign = true;
        public bool CampaignMode { get; private set; }
        public CampaignState.Node Node { get; private set; }
        internal bool SoloCampaign => !LanSession.Active && CampaignMode;
        internal bool SoloCampaignCamp => SoloCampaign && Node.kind == NodeKind.Hub;
        public string CurrentRoom { get; private set; } = RoomId;
        public string RoomLabel { get; private set; } = "";
        public StoryCard Story { get; private set; }
        public Enemy CampaignBoss { get; private set; }
        float advanceIn = -1f;
        public bool Cleared { get; private set; }      // all waves dead, exit open
        public bool Completed { get; private set; }    // player walked through the exit
        public bool AutoWaves = true;                  // the playtest turns this off to stage its own checks
        public readonly List<Enemy> Spawned = new List<Enemy>();

        Transform world, actors, rig, parallax;
        SpriteRenderer door, doorGlow;
        LevelHud hud;
        float waveDelay = -1f, restartIn = -1f;
        bool fallen;   // the death below was handled: the drop is made once, however long the fade to the restart takes

        public int EnemiesAlive
        {
            get { if (lan && !LanSession.IsHost) return lan.ReplicaEnemyCount; int n = 0; foreach (var e in Enemy.All) if (e.Alive) n++; return n; }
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
                    _ => $"{PlaythroughName(s.playthrough)} · 第 {Node.chapter.number} 章 {Node.chapter.name} · {KindName(Node.kind)} · ",
                };
            }
            world = new GameObject("World").transform;
            actors = new GameObject("Actors").transform;
            gameObject.AddComponent<NpcConversation>();
            BuildCamera();
            if (lan && !LanSession.IsHost) return; // Wait for the host to identify the room.
            BuildRoom();
            if (lan) lan.SpawnParty();
            else
            {
                int selected = Mathf.Clamp(CampaignState.Current.soloCharacter, 0, CharacterDef.Roster.Count - 1);
                SpawnPlayer(0, selected);
                // The legacy combat regression stages individual moves on an empty floor.
                if (!LevelAutopilot.Requested)
                    for (int i = 0; i < CharacterDef.Roster.Count; i++)
                        if (i != selected && (!CampaignMode || CampaignState.Current.IsRecruited(i))) SpawnPlayer(Heroes.Count, i);
                bool practice = LanMenu.CampPractice != null;
                RunState.Begin(Player, practice ? new RunData() : null);
                if (CampaignMode && !practice) LanProgress.BindSoloSkills(Player);
            }
            BuildHud();
            if (!lan) SpawnDroppedCurrency();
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

        /// If the player died here earlier and has not picked the currency back up, put it where they fell.
        public CurrencyCache SpawnDroppedCurrency()
        {
            if (lan) return null;
            var drop = RunState.Current?.Dropped;
            if (drop == null || drop.room != CurrentRoom) return null;
            var c = CurrencyCache.Spawn(drop, Player, hud, world);
            hud.Banner($"遗落的 {drop.amount} 经费还在倒下的地方", 2.5f);
            return c;
        }

        void Start()
        {
            if (lan) { lan.BeginLoading(); return; }
            BeginRoom();
        }

        internal void BeginRoom()
        {
            GameAudio.Room(CampaignMode ? Node.kind : NodeKind.Normal);
            if (!CampaignMode) { if (AutoWaves) SpawnWave(1); return; }
            Story = hud.gameObject.AddComponent<StoryCard>();
            Story.Init(assets, Player);
            if (Node.kind == NodeKind.Hub)
            {
                bool practice = LanMenu.CampPractice != null;
                BeginCampStory();
                if (!lan) CampTrainingRange.Attach(this);
                OpenExit();
                var next = Campaign.Chapter(CampaignState.Current.nextChapter);
                var saved = CampaignState.Current;
                string departure = saved.restingAtCamp
                    ? (saved.chapter <= Campaign.Chapters.Length ? $"向右出发：继续第 {saved.chapter} 章" : "向右出发：继续终战")
                    : next != null ? $"向右出发：第 {next.number} 章 {next.place}" : "向右出发：周目终战";
                if (lan) departure += "（队友到齐后一起出发）";
                hud.Banner(practice ? "营地试炼 · J 攻击木人" :
                    departure, practice ? 2f : 3f);
            }
            else if (Node.kind == NodeKind.Interlude) BeginInterlude();
            else
            {
                if (AutoWaves) SpawnWave(1);
                BeginRoomStory();
            }
        }

        static string PlaythroughName(int p) => p <= Campaign.Playthroughs ? $"{"一二三"[p - 1]}周目" : "循环";
        static string KindName(NodeKind k) => k switch
        {
            NodeKind.Normal => "普通房", NodeKind.Elite => "精英房", NodeKind.Fun => "趣味关", NodeKind.Boss => "关底",
            NodeKind.Interlude => "过渡", _ => "",
        };

        /// A non-combat character standing in the room (hub residents, the tapir while he travels with the party).
        public GameObject SpawnNpc(string prefix, float x, float depth) =>
            SpawnNpc(prefix, x, depth, prefix == "tapir" ? Resident.Tapir : Resident.Lookout);

        GameObject SpawnNpc(string prefix, float x, float depth, Resident role)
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

        void BuildRoom()
        {
            float front = DepthBody.FloorY, back = DepthBody.FloorY + DepthBody.MaxDepth * DepthBody.DepthToScreen + 0.3f;
            float w = RoomMaxX - RoomMinX, cx = (RoomMinX + RoomMaxX) / 2f;
            var art = assets ? (CampaignMode ? assets.Room(CurrentRoom) : null) ?? assets.room : null;
            if (art && art.HasArt)
            {   // painted room (game-assets/scenes/<room>); the blocks below are the placeholder fallback
                var painted = PaintedRoom.Build(art, world, ExitX, front, back);
                parallax = painted.parallax; door = painted.doorLamp; doorGlow = painted.doorGlow;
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
                float y0 = front + d * DepthBody.DepthToScreen, hgt = 0.75f * DepthBody.DepthToScreen;
                int col = 0;
                for (float x = RoomMinX; x < RoomMaxX; x += 2.4f, col++)
                    if ((row + col) % 2 == 0)
                        WorldUtil.Rect(world, "Tile", new Vector3(x + 1.2f, y0 + hgt / 2f, 0), new Vector2(2.4f, hgt), new Color32(0x76, 0x98, 0x88, 0xFF), -21);
            }
            for (float d = 0; d <= DepthBody.MaxDepth + 0.01f; d += 0.75f)
                WorldUtil.Rect(world, "DepthLine", new Vector3(cx, front + d * DepthBody.DepthToScreen, 0), new Vector2(w, 0.025f), new Color32(0x5E, 0x7E, 0x70, 0xFF), -20);
            WorldUtil.Rect(world, "FrontEdge", new Vector3(cx, front - 0.85f, 0), new Vector2(w, 0.7f), new Color32(0x37, 0x59, 0x53, 0xFF), -18);
            // side walls and the exit door on the right
            float wallMid = (PaintedRoom.RoomTop + PaintedRoom.RoomBottom) / 2f;
            WorldUtil.Rect(world, "LeftWall", new Vector3(RoomMinX - 2f, wallMid, 0), new Vector2(4f, 16f), new Color32(0x37, 0x59, 0x53, 0xFF), 2000);
            WorldUtil.Rect(world, "RightWall", new Vector3(RoomMaxX + 2f, wallMid, 0), new Vector2(4f, 16f), new Color32(0x37, 0x59, 0x53, 0xFF), 2000);
            WorldUtil.Rect(world, "DoorFrame", new Vector3(ExitX, back + 1.25f, 0), new Vector2(2.2f, 2.5f), new Color32(0x3A, 0x4E, 0x48, 0xFF), -24);
            door = WorldUtil.Rect(world, "Door", new Vector3(ExitX, back + 1.15f, 0), new Vector2(1.8f, 2.3f), new Color32(0xB8, 0x5C, 0x4A, 0xFF), -23);
            doorGlow = WorldUtil.Rect(world, "DoorMat", new Vector3(ExitX, (front + back) / 2f, 0), new Vector2(2.2f, back - front), new Color(1f, 0.95f, 0.6f, 0f), -19);
        }

        internal void LoadRemoteRoom(string room, string label)
        {
            if (CampaignMode) Node = CampaignState.Current.CurrentNode();
            GameAudio.Room(CampaignMode ? Node.kind : NodeKind.Normal);
            CurrentRoom = room;
            RoomLabel = label;
            BuildRoom();
            BuildHud();
            // guests draw the host's story pages from their own copy of the script (LanWorld.SyncStory)
            Story = hud.gameObject.AddComponent<StoryCard>();
            Story.Init(assets, null);
        }

        internal PlayerController SpawnPlayer(int seat, int character)
        {
            var go = new GameObject("Player");
            go.transform.SetParent(actors);
            var body = go.AddComponent<DepthBody>();
            body.x = -6f + (seat % 2) * 0.9f; body.depth = DepthBody.Stretch(1.2f + (seat / 2) * 0.65f);
            body.shadow = WorldUtil.Shadow(go.transform, 0.7f);
            go.AddComponent<LayeredCharacterView>();
            var actor = go.AddComponent<PlayerController>();
            actor.minX = PlayerMinX; actor.maxX = PlayerMaxX;
            actor.Level = this;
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

        PlayerController AddSoloCompanion(int character)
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
            // World-space canvas glued to the camera rig: exactly the 1920x1080 reference frame, independent of the window size.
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
            go.AddComponent<UnityEngine.UI.GraphicRaycaster>();   // clickable HUD (workshop buttons)
            if (!FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>())
                new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            go.AddComponent<DamageNumbers>();
            // the route has no strip in battle any more; the pause menu's route page shows it
            if (CampaignMode && LanMenu.CampPractice == null) LanMenu.RefreshRouteIfOpen();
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
        static void ReloadScene() =>
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);

        /// Endless mode (dev panel): keep this many grunts on screen, one new one every EndlessInterval seconds.
        public static int EndlessCount = 5;
        public static float EndlessInterval = 1.2f;
        float endlessClock;
        public int EndlessSpawned { get; private set; }

        void EndlessTick()
        {
            if (!Dev.Endless || !Player || !Player.IsAlive) return;
            if ((endlessClock -= Time.deltaTime) > 0) return;
            int grunts = 0; foreach (var e in Enemy.All) if (e.Alive && !e.isBoss) grunts++;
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
            FxClip.Play("aura-" + BossCatalog.Theme(e.clipPrefix), e.Body.GroundPoint, e.Body.SortingOrder + 5, width: 3.6f, seconds: 1.3f, fade: .3f, share: true);
            GameAudio.Action(GameAudio.Cue.BossArrive, e.X);
            GameFeel.Shake(0.4f, 0.4f);
            hud.Banner(e.displayName, 1.6f);
            return e;
        }
        public static int BossHp = 2400;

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

        /// Spawn a campaign enemy.
        public Enemy SpawnCampaignEnemy(EnemyDef def, float x, float depth)
        {
            var s = CampaignState.Current;
            int ch = Node.chapter != null ? Node.chapter.number : 6;
            float scale = (1f + 0.18f * (ch - 1)) * (1f + 0.6f * (s.playthrough - 1));   // later chapters and playthroughs hit harder
            var go = new GameObject(def.prefix);
            go.transform.SetParent(actors);
            go.AddComponent<DepthBody>();
            go.AddComponent<LayeredCharacterView>();
            var e = go.AddComponent<Enemy>();
            e.minX = PlayerMinX; e.maxX = PlayerMaxX;
            e.displayName = def.name;
            e.CombatLevel = 1 + ((Mathf.Max(1,s.playthrough)-1)*Campaign.Chapters.Length + ch-1)*3 + (int)def.tier;
            e.clipPrefix = def.prefix;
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
                    break;
                default:
                    e.isBoss = true;
                    e.maxHp = Mathf.RoundToInt(BossHp * scale * def.hpMult * (Node.kind == NodeKind.Final ? 1.5f : 1f));
                    e.poiseMax = 160; e.moveSpeed = 1.5f * def.speedMult; e.depthSpeed = 1.0f;
                    e.attackDamage = Mathf.RoundToInt(16 * Mathf.Sqrt(scale)) + def.damageBonus;
                    e.bounty = 200 + 40 * ch;
                    e.halfWidth = 1.0f; e.bodyHeight = 1.9f;
                    break;
            }
            if (lan) e.maxHp = Mathf.CeilToInt(e.maxHp * lan.EnemyHealthScale);
            // bigger than the heroes for weight; a boss sizes itself from its art in Init
            if (def.tier == EnemyTier.Mob) e.visualScale = Enemy.MobScale;
            else if (def.tier == EnemyTier.Elite) e.visualScale = Enemy.EliteScale;
            e.Init(assets, Player, x, depth);
            if (registerWave && lan) LanProgress.RegisterEnemy(e);
            Spawned.Add(e);
            bool big = def.tier == EnemyTier.Boss;
            if (def.tier == EnemyTier.Elite) e.ShowAura(EliteAura(def.prefix));
            FxClip.Play(big ? "aura-" + BossCatalog.Theme(e.clipPrefix) : "enemy-spawn", e.Body.GroundPoint, e.Body.SortingOrder + 5, width: big ? 3.6f : 1.9f,
                        seconds: big ? 1.3f : .9f, fade: big ? .3f : 0f, share: true);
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

        void CampaignWave(int n)
        {
            var c = Node.chapter;
            EnemyDef RandomMob() => c.mobs[Random.Range(0, c.mobs.Length)];
            switch (Node.kind)
            {
                case NodeKind.Normal:
                    foreach (var p in n == 1 ? CampaignWave1 : CampaignWave2) SpawnCampaignEnemy(RandomMob(), p.x, p.y);
                    hud.Banner(n == 1 ? c.place : "第 2 波", 1.4f);
                    break;
                case NodeKind.Elite:
                    if (n == 1) { foreach (var p in CampaignWave1) SpawnCampaignEnemy(RandomMob(), p.x, p.y); hud.Banner("精英房", 1.4f); }
                    else
                    {   // the elite in the middle, four of the chapter's mobs around it
                        SpawnCampaignEnemy(c.elite, CampaignWave2[2].x, CampaignWave2[2].y);
                        foreach (int i in new[] { 0, 1, 3, 4 }) SpawnCampaignEnemy(RandomMob(), CampaignWave2[i].x, CampaignWave2[i].y);
                        hud.Banner("精英：" + c.elite.name, 1.6f);
                    }
                    break;
                case NodeKind.Fun:
                {   // the physics experiment: knock down every measuring target (they stand still and never hit back)
                    float[] xs = { 6f, 10f, 14f, 18f, 22f };
                    for (int i = 0; i < xs.Length; i++)
                    {
                        var t = SpawnCampaignEnemy(c.mobs[i % c.mobs.Length], xs[i], DepthBody.Stretch(0.6f + (i % 3) * 0.9f));
                        t.moveSpeed = 0f; t.depthSpeed = 0f; t.attackDamage = 0; t.maxHp = t.hp = Mathf.RoundToInt(Enemy.TunedHp * (lan ? lan.EnemyHealthScale : 1f));
                        t.displayName = "测量靶";
                    }
                    hud.Banner("物理实验：击倒全部测量靶", 2.2f);
                    break;
                }
                default:   // Boss / Final
                {
                    var b = SpawnCampaignEnemy(Node.boss, 4.5f, DepthBody.Stretch(1.4f));   // on screen at once: the camera starts around x 0
                    CampaignBoss = b;
                    GameFeel.Shake(0.4f, 0.4f);
                    hud.Banner(Node.boss.name, 1.8f);
                    break;
                }
            }
        }

        bool registerWave;
        public void SpawnWave(int n)
        {
            if (CampaignMode) { Wave = n; registerWave = true; try { CampaignWave(n); } finally { registerWave = false; } return; }
            Wave = n;
            foreach (var p in n == 1 ? Wave1 : Wave2) SpawnEnemy(p.x, p.y);
            hud.Banner(n == 1 ? "第 1 波" : "第 2 波", 1.2f);
        }

        // ---------------------------------------------------------------- loop
        void Update()
        {
            if (LanMenu.SoloPaused) return;
            if (lan && (!LanSession.IsHost || !lan.Playing || lan.CheckOutcome())) return;
            float dt = Time.unscaledDeltaTime;
            Spawned.RemoveAll(e => !e);
            EndlessTick();
            if (AutoWaves && Wave > 0 && !Cleared && EnemiesAlive == 0)
            {
                if (Wave < TotalWaves)
                {
                    if (waveDelay < 0) waveDelay = 1.0f;
                    else if ((waveDelay -= dt) <= 0) { waveDelay = -1f; SpawnWave(Wave + 1); }
                }
                else OpenExit();
            }
            if (lan) return;
            if (Cleared && !Completed && Player.IsAlive && Player.Body.x >= ExitX - 0.9f && !(Story && Story.Showing))
            {
                Completed = true;
                if (LanMenu.CampPractice != null) { LanMenu.LeaveCampPractice(); return; }
                if (CampaignMode)
                {   // on to the next room of the campaign: save, then rebuild the level for it
                    CampaignState.Current.Advance();
                    advanceIn = 0.75f;   // then a quarter second of fade into the loading screen
                    hud.Banner("前进…", 999f);
                }
                else hud.Banner("通关！", 999f);
            }
            if (advanceIn > 0 && (advanceIn -= dt) <= 0) LoadingScreen.Load(ReloadScene);
            if (Cleared)
            {
                var c = doorGlow.color; c.a = 0.18f + 0.12f * Mathf.Sin(Time.unscaledTime * 5f); doorGlow.color = c;
            }
            if (!Player.IsAlive)
            {   // defeat: restart the room after a moment (Enter restarts at once)
                if (!fallen)
                {   // soulslike: the carried currency drops here; an older unrecovered drop is lost for good
                    fallen = true;
                    restartIn = 3.5f;
                    var run = RunState.Current;
                    var drop = run?.OnDeath(CurrentRoom, Player.Body.x, Player.Body.depth);
                    if (CurrencyCache.Active) Destroy(CurrencyCache.Active.gameObject);
                    string msg = "倒下了…";
                    if (drop != null) msg += $" 遗落 {drop.amount} 经费";
                    if (CampaignMode && LanMenu.CampPractice == null)
                    {
                        CampaignState.Current.RestAtCamp();
                        CampaignState.Current.Save();
                        msg += " · 即将返回营地";
                    }
                    hud.Banner(msg, 999f);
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
            if (door) door.color = new Color32(0x7F, 0xE0, 0xC8, 0xFF);
        }

        public void OpenExit()
        {
            if (Cleared) return;
            if (!CampaignMode || !Peaceful) GameAudio.Play(GameAudio.Cue.Clear);
            Cleared = true;
            if (lan && LanSession.IsHost) lan.RoomCleared();
            if (!lan && Player.IsAlive)
                foreach (var hero in Heroes)
                    if (hero.Companion != null && !hero.IsAlive) hero.Revive();
            if (!CampaignMode || Node.kind == NodeKind.Boss || Node.kind == NodeKind.Final)
                foreach (var hero in Heroes)
                    if (hero && hero.isActiveAndEnabled && hero.IsAlive) hero.VictoryPose();
            if (!lan && CampaignMode && LanMenu.CampPractice == null) LanProgress.AwardSoloRoom(Player, CampaignState.Current);
            door.color = new Color32(0x7F, 0xE0, 0xC8, 0xFF);
            if (!CampaignMode) { hud.Banner("通关！出口已打开 →", 3f); return; }
            if (!(Story && Story.Showing))   // no banner across a scene already playing (the mandrill's end)
            {
                if (Node.kind == NodeKind.Fun)
                    hud.Banner("实验报告：观测值与标准答案不符，扣 2 分", 3.5f);
                else if (Node.kind == NodeKind.Boss || Node.kind == NodeKind.Final)
                    hud.Banner($"击败 {Node.boss.name}！出口已打开 →", 3f);
                else if (!Peaceful)
                    hud.Banner("清场！出口已打开 →", 2.5f);
            }
            if (!lan || LanSession.IsHost) ClearedStory();
        }

        /// The camp and the interlude rooms: nobody to fight, nothing to win.
        internal bool Peaceful => CampaignMode && (Node.kind == NodeKind.Hub || Node.kind == NodeKind.Interlude);

        bool cameraPlaced;
        void LateUpdate()
        {
            // a fixed-size camera follows this machine's hero, left/right and up/down; the far layer drifts slower (parallax)
            if (!parallax) return;
            if (!cameraPlaced) { SnapCamera(); return; }
            var want = CameraTarget();
            float k = 1f - Mathf.Pow(0.002f, Time.unscaledDeltaTime);
            var at = Vector2.Lerp(rig.position, want, k);
            rig.position = new Vector3(at.x, at.y, 0);
            parallax.position = new Vector3(at.x * 0.35f, at.y * 0.35f, 0);
        }

        /// Jump the camera to its target at once (room start; test helper).
        public void SnapCamera()
        {
            if (!parallax || (!lan && !Player)) return;
            var want = CameraTarget();
            rig.position = new Vector3(want.x, want.y, 0);
            parallax.position = new Vector3(want.x * 0.35f, want.y * 0.35f, 0);
            cameraPlaced = true;
        }

        /// Where the camera looks: a little ahead of the hero (in co-op this machine's own hero, LanWorld.Focus) and at the
        /// height that suits the depth the hero stands at.
        Vector2 CameraTarget()
        {
            const float half = 9.6f;
            float focus = lan ? lan.ViewX + lan.ViewFacing * 1.2f : Player.Body.x + Player.Facing * 1.2f;
            float depth = lan ? lan.ViewDepth : Player.Body.depth;
            return new Vector2(Mathf.Clamp(focus, RoomMinX + half, RoomMaxX - half), CameraY(depth));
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
            float feet = DepthBody.FloorY + Mathf.Clamp(depth, DepthBody.MinDepth, DepthBody.MaxDepth) * DepthBody.DepthToScreen;
            return Mathf.Clamp(feet + Chest, low, high);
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
