using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ScholayGame
{
    [Serializable]
    public sealed class LanSlot
    {
        public int seat, character = -1;
        public string name, playerId;
        public bool online, ready;
    }

    public sealed class LanSession : MonoBehaviour
    {
        const string Channel = "scholay.coop";
        // Update this identifier on any incompatible change to the message or simulation contract.
        // coop14: 打铁花's sparks are replayed from world.ironfan / world.ironspark instead of sent sprite by sprite, so an
        // older guest would see none of them.
        // coop15: the 拔高 round's redrawn art (#63, #64, #65) goes to guests by new names (deer-hd_NN, relie-*-hd_NN,
        // relie-water-spirit_NN, relie-capture-spirit_NN, …). An older machine finds none of them and draws a white dot
        // instead (and the old names are gone from the new one), so mixed versions are told 「游戏版本不一致」.
        const string Rules = "school-exit-coop15";   // Host-authoritative chapter routes, room keys and wave order.
        const int MaxPacket = 512 * 1024;
        static string Compatibility => Rules + "/" + Application.version;
        static string OfferedVersion
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (LanSessionProbe.Mismatch) return "incompatible-test-version";
#endif
                return Compatibility;
            }
        }
        [Serializable] sealed class Hello { public string version, playerId, publicKey, name; }
        [Serializable] sealed class Lobby { public LanSlot[] slots; public int epoch; public bool locked, developerSwitch, developerStudy; }
        [Serializable] sealed class Opening { public Lobby lobby; public string progress; }

        static LanSession self;
        sealed class Pending { public Hello hello; public string challenge, rejection; public float deadline; }
        readonly Dictionary<ulong,Pending> pending = new();
        readonly Dictionary<ulong,float> lastOffer = new();
        int attempts;
        bool retryPending;
        float nextRetry, handshakeDeadline, nextRequest;
        static string localAddress;
        static readonly List<LanSlot> roster = new();
        static readonly Dictionary<ulong, LanSlot> peers = new();
        readonly LanDiscovery discovery = new();
        NetworkManager net;
        UnityTransport transport;
        ushort port;
        bool reserved, hostDeveloperSwitch, hostDeveloperStudy;
        internal static bool DeveloperStudyLobby => self && Active && (IsHost ? DeveloperSkillAccess.Enabled : self.hostDeveloperStudy);
        string lastIp, lastName;
        ushort lastPort;

        public static bool Active { get; private set; }
        public static bool IsHost { get; private set; }
        public static bool Connecting { get; private set; }
        public static bool InGame { get; private set; }
        public static int LocalSeat { get; private set; } = -1;
        public static int RoomEpoch { get; set; }
        public static string Status { get; private set; } = "";
        public static LanSlot[] Slots => roster.ToArray();
        public static LanRoom[] Discovered => self ? self.discovery.Rooms : Array.Empty<LanRoom>();
        public static string LocalAddress => localAddress ??= LanDiscovery.LocalAddress();
        public static bool CanReconnect => self && self.lastIp != null && !Active && !Connecting && (!self.net || (!self.net.IsListening && !self.net.ShutdownInProgress));
        public static bool RosterLocked => Active && self && self.reserved;
        static bool EnoughPlayers => roster.Count(s => s.online) >= (RosterLocked ? 1 : 2);
        static bool RosterReady => EnoughPlayers && roster.All(s => !s.online || (s.ready && ValidCharacter(s.character)))
            && UniqueCharacters(roster);
        public static bool CanStart => IsHost && Active && !InGame && RosterReady;

        static string RoomStatus() => !EnoughPlayers ? "等待队友加入" : !RosterReady ? "等待队员选角并准备"
            : IsHost ? "全员已准备，可以出发" : "全员已准备，等待房主出发";

        internal static void ClearLobbyStatus()
        {
            if (!Active && !Connecting) Status = "";
        }
        public static event Action<int,string,string> Message;
        public static event Action Started, Changed;

        public static string LocalPlayerId => LanIdentity.Id;

        internal static bool ValidCharacter(int character) => character >= 0 && character < CharacterDef.Roster.Count;
        static bool UniqueCharacters(IEnumerable<LanSlot> slots)
        {
            var chosen = new HashSet<int>();
            return slots.All(s => s.character == -1 || (ValidCharacter(s.character) && chosen.Add(s.character)));
        }

        static bool ValidId(string id) => !string.IsNullOrEmpty(id) && id.Length <= 64
            && id.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');
        static string NameOf(string name)
        {
            string clean = new string((name ?? "").Where(c => !char.IsControl(c) && c != '<' && c != '>').Take(24).ToArray()).Trim();
            return clean.Length == 0 ? "玩家" : clean;
        }

        static LanSession Get()
        {
            if (self) return self;
            var go = new GameObject("LAN Session");
            DontDestroyOnLoad(go);
            self = go.AddComponent<LanSession>();
            Application.runInBackground = true;
            return self;
        }

        void SetupTransport()
        {
            if (net) return;
            var go = new GameObject("LAN Netcode");
            DontDestroyOnLoad(go);
            transport = go.AddComponent<UnityTransport>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LanSimulatedDriver.Configure();
#endif
            transport.DisconnectTimeoutMS = 10000;
            transport.ConnectTimeoutMS = 800;
            transport.MaxConnectAttempts = 6;
            transport.MaxSendQueueSize = 2 * 1024 * 1024;
            net = go.AddComponent<NetworkManager>();
            net.NetworkConfig = new NetworkConfig {
                NetworkTransport = transport, EnableSceneManagement = false, ForceSamePrefabs = false,
                ConnectionApproval = true, TickRate = 30
            };
            net.ConnectionApprovalCallback = Approve;
            net.OnClientConnectedCallback += Connected;
            net.OnClientDisconnectCallback += Disconnected;
            net.OnTransportFailure += FailedTransport;
        }

        static bool Say(string msg) { Status = msg; Changed?.Invoke(); return false; }
        bool Idle()
        {
            SetupTransport();
            return !Active && !Connecting && !net.IsListening && !net.ShutdownInProgress;
        }

        public static void Discover() => Get().discovery.Browse();
        internal static void StopDiscovery() { if (self) self.discovery.StopBrowsing(); }

        public static bool Host(string name, LanSlot[] savedSlots = null, ushort port = 7777)
        {
            var s = Get();
            if (port == 0 || !s.Idle()) return Say("请先离开当前房间，稍后重试。");
            var seats = new List<LanSlot>();
            if (savedSlots != null && savedSlots.Length > 0)
            {
                foreach (var old in savedSlots)
                {
                    if (old == null || old.seat < 0 || old.seat > 3 || old.character < 0 || old.character > 3 ||
                        !ValidId(old.playerId) || seats.Any(r => r.seat == old.seat || r.character == old.character || r.playerId == old.playerId))
                        return Say("联机存档的席位无效。");
                    seats.Add(new LanSlot { seat = old.seat, character = old.character, playerId = old.playerId, name = NameOf(old.name) });
                }
                if (!seats.Any(r => r.seat == 0 && r.playerId == LocalPlayerId)) return Say("这份合作存档属于另一位房主。");
            }
            else seats.Add(new LanSlot { seat = 0, playerId = LocalPlayerId });
            roster.Clear(); peers.Clear(); roster.AddRange(seats.OrderBy(r => r.seat));
            var host = roster[0]; host.online = true; host.ready = ValidCharacter(host.character); host.name = NameOf(name);
            s.reserved = savedSlots != null && savedSlots.Length > 0;
            s.port = port;
            s.transport.SetConnectionData("127.0.0.1",port,"0.0.0.0");
            s.net.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Hello {version=OfferedVersion, playerId=LocalPlayerId, publicKey=LanIdentity.PublicKey, name=host.name}));
            IsHost = Active = true; Connecting = InGame = false; LocalSeat = 0; RoomEpoch = 0;
            peers[NetworkManager.ServerClientId] = host;
            try
            {
                if (!s.net.StartHost()) return s.End("开房失败，请检查端口是否已使用。");
                s.Register();
            }
            catch (Exception ex) { return s.End("开房失败：" + ex.Message); }
            Status = RoomStatus(); Changed?.Invoke(); return true;
        }

        public static bool Join(string ipv4, string name, ushort port = 7777)
        {
            var s = Get();
            if (port == 0 || !IPAddress.TryParse((ipv4 ?? "").Trim(),out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                return Say("请输入房主的 IPv4 地址。");
            if (!s.Idle()) return Say("连接尚未关闭，请稍后重试。");
            s.lastIp = ip.ToString(); s.lastName = NameOf(name); s.lastPort = port;
            s.attempts = 0;
            return s.BeginClient();
        }

        bool BeginClient()
        {
            attempts++; retryPending=false; handshakeDeadline=Time.realtimeSinceStartup+15; nextRequest=0;
            roster.Clear(); peers.Clear(); IsHost = Active = InGame = false; Connecting = true; LocalSeat = -1; RoomEpoch = 0;
            transport.SetConnectionData(lastIp,lastPort);
            net.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Hello {version=OfferedVersion, playerId=LocalPlayerId, publicKey=LanIdentity.PublicKey, name=lastName}));
            Status = $"正在连接 {lastIp}（{attempts}/3）";
            Debug.Log("[LAN] client connecting, attempt " + attempts);
            try
            {
                if (!net.StartClient()) return End("无法启动连接。");
                Register();
            }
            catch (Exception ex) { return End("连接失败：" + ex.Message); }
            Changed?.Invoke(); return true;
        }

        void RetryOrFail(string reason)
        {
            if (retryPending) return;
            if (attempts >= 3) { End(reason); return; }
            retryPending = true;
            nextRetry = Time.realtimeSinceStartup + attempts * 0.5f;
            handshakeDeadline = nextRetry + 8;
            if (net && net.IsListening && !net.ShutdownInProgress) net.Shutdown();
            Say(reason + "，正在重试。");
            Debug.Log("[LAN] retrying: " + reason);
        }

        public static bool Reconnect() => self && self.lastIp != null && Join(self.lastIp,self.lastName,self.lastPort);
        void Register() => net.CustomMessagingManager.RegisterNamedMessageHandler(Channel, Incoming);

        void Approve(NetworkManager.ConnectionApprovalRequest req, NetworkManager.ConnectionApprovalResponse reply)
        {
            reply.CreatePlayerObject = false; reply.Pending = false;
            if (req.ClientNetworkId == NetworkManager.ServerClientId) { reply.Approved = true; return; }
            Hello h = null;
            if (req.Payload != null && req.Payload.Length <= 800)
                try { h = JsonUtility.FromJson<Hello>(Encoding.UTF8.GetString(req.Payload)); } catch (ArgumentException) { }
            if (pending.Count >= 8) { reply.Reason = "房间正处理其他连接，请稍后重试。"; return; }
            string reject;
            if (h == null || h.version != Compatibility) reject = "游戏版本不一致，请使用同一版本。";
            else if (!LanIdentity.Identify(h.publicKey,out string id) || id != h.playerId) reject = "玩家身份验证失败。";
            else reject = Refusal(h.playerId);
            // NGO closes immediately after a negative approval; its optional reason can be lost on a busy LAN.
            // Accept the transport only, then send the refusal reliably before the client shuts it down.
            pending[req.ClientNetworkId] = new Pending { hello=h, rejection=reject, challenge=reject==null ? LanIdentity.Challenge() : null,
                deadline=Time.realtimeSinceStartup+12 };
            reply.Approved = true;
        }

        string Refusal(string id)
        {
            var slot = roster.Find(r => r.playerId == id);
            if (slot != null && slot.online) return "该玩家已在房内。";
            if (slot == null && (InGame || reserved)) return "已锁定阵容，仅原席位可以重连。";
            return slot == null && roster.Count >= 4 ? "房间已满。" : null;
        }

        void Connected(ulong peer)
        {
            if (IsHost) { Offer(peer); return; }
            if (Connecting)
            {
                handshakeDeadline=Time.realtimeSinceStartup+12;
                Say("网络已接通，正在验证席位。");
            }
        }

        // Custom messages can arrive before the client finishes NGO's connection-approved callback.
        // The client requests its offer until it receives its roster; repeated requests are safe.
        void Offer(ulong peer)
        {
            if (peer == NetworkManager.ServerClientId) return;
            float now = Time.realtimeSinceStartup;
            if (lastOffer.TryGetValue(peer,out var last) && now-last < 0.5f) return;
            lastOffer[peer] = now;
            if (pending.TryGetValue(peer,out var p))
            {
                if (p.rejection != null) Wire(peer,"!denied",p.rejection,true);
                else Wire(peer,"!challenge",p.challenge,true);
            }
            else if (peers.ContainsKey(peer))
            {
                Wire(peer,"!roster",JsonUtility.ToJson(Snapshot()),true);
                if (InGame) SendOpening(peer);
            }
        }

        void Admit(ulong peer,string proof)
        {
            if (!pending.TryGetValue(peer,out var p) || p.rejection != null) return;
            if (!LanIdentity.Verify(p.hello.publicKey,p.challenge,proof))
            { p.rejection = "玩家签名验证失败。"; Wire(peer,"!denied",p.rejection,true); return; }
            string rejection = Refusal(p.hello.playerId);
            if (rejection != null) { p.rejection = rejection; Wire(peer,"!denied",rejection,true); return; }
            pending.Remove(peer);
            var slot = roster.Find(r => r.playerId == p.hello.playerId);
            if (slot == null)
            {
                slot = new LanSlot { seat = Enumerable.Range(1,3).First(i => roster.All(r => r.seat != i)),
                    playerId = p.hello.playerId };
                roster.Add(slot); roster.Sort((a,b) => a.seat.CompareTo(b.seat));
            }
            slot.name = NameOf(p.hello.name); slot.online = true; slot.ready = InGame;
            peers[peer] = slot;
            Publish(); if (InGame) SendOpening(peer);
        }

        void Disconnected(ulong peer)
        {
            if (!Active && !Connecting) return;
            if (!IsHost)
            {
                string detail=net.DisconnectReason;
                if (!string.IsNullOrEmpty(detail)) Debug.Log("[LAN] disconnect: " + detail);
                string reason = DisconnectMessage(detail);
                if (Connecting) RetryOrFail(reason); else End(reason);
                return;
            }
            if (peer == NetworkManager.ServerClientId) { End("房间已关闭。"); return; }
            pending.Remove(peer); lastOffer.Remove(peer);
            if (!peers.Remove(peer,out var slot)) return;
            slot.online = slot.ready = false;
            if (!InGame && !reserved) roster.Remove(slot);
            Publish();
        }

        static string DisconnectMessage(string detail)
        {
            if (string.Equals(detail, "Disconnected due to host shutting down.", StringComparison.OrdinalIgnoreCase))
                return "房主已关闭房间。";
            if (detail != null && (detail.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0
                || detail.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0))
                return "与房主的连接超时，可重连或返回菜单。";
            return string.IsNullOrEmpty(detail) || detail.StartsWith("[", StringComparison.Ordinal)
                ? "房主离开或连接已中断，可重连或返回菜单。" : detail;
        }

        void FailedTransport() { if (Active || Connecting) End("网络传输中断，请检查网络后重连。"); }

        public static bool Configure(int character)
        {
            if (!Active || InGame || RosterLocked || !ValidCharacter(character) || !self) return false;
            if (roster.Any(r => r.character == character && r.seat != LocalSeat)) return Say("该角色已被选择。");
            if (IsHost) return self.SetCharacter(roster[0],character);
            self.Wire(NetworkManager.ServerClientId,"!char",character.ToString(),true); return true;
        }

        bool SetCharacter(LanSlot slot,int character)
        {
            if (InGame || reserved || !ValidCharacter(character) || roster.Any(r => r.seat != slot.seat && r.character == character)) return false;
            if (slot.character != character) { slot.character = character; slot.ready = slot.seat == 0; }
            Publish(); return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static bool TryDeveloperCharacter(int seat, int character, out string reason)
        {
            reason = "请先进入战役";
            if (!InGame || !ValidCharacter(character)) return false;
            var slot = roster.Find(s => s.seat == seat && s.online);
            if (slot == null) return false;
            if (roster.Any(s => s.seat != seat && s.character == character))
            { reason = "该角色已被队友占用"; return false; }
            if (slot.character == character) { reason = "当前已是这个角色"; return false; }
            if (!IsHost)
            {
                if (seat != LocalSeat) return false;
                if (!self.hostDeveloperSwitch) { reason = "房主使用正式版，局内角色已锁定"; return false; }
                self.Wire(NetworkManager.ServerClientId,"!dev-char",character.ToString(),true);
                reason = "已请求房主确认换角"; return true;
            }
            var actor = LanWorld.ForSeat(seat);
            if (!actor || actor.CharIndex != slot.character) { reason = "角色正在同步"; return false; }
            if (actor.State != PlayerState.Free) { reason = "角色正在行动，站定后再换"; return false; }
            if (!LanProgress.ChangeCharacter(seat, character))
            { reason = LanProgress.LastError ?? "无法保存角色选择"; return false; }
            actor.ApplyDeveloperCharacter(character);
            slot.character = character;
            self.Publish();
            reason = "已切换到" + CharacterDef.Roster[character].displayName;
            return true;
        }
#endif

        public static bool Ready(bool ready)
        {
            if (!Active || InGame || (ready && !roster.Any(s => s.seat == LocalSeat && ValidCharacter(s.character)))) return false;
            if (IsHost) { roster[0].ready = ready; self.Publish(); }
            else self.Wire(NetworkManager.ServerClientId,"!ready",ready ? "1" : "0",true);
            return true;
        }

        public static bool StartGame()
        {
            if (!CanStart) return Say("新局需要至少两名玩家，每人须选定不同的角色并准备。");
            if (!LanProgress.LockRoster()) return Say("无法锁定或保存本局阵容。");
            InGame = true; self.reserved = true; Status = "战役进行中";
            foreach (var peer in peers.Keys.ToArray()) if (peer != NetworkManager.ServerClientId) self.SendOpening(peer);
            Started?.Invoke(); Changed?.Invoke(); return true;
        }

        Lobby Snapshot() => new Lobby { slots = Slots, epoch = RoomEpoch, locked = reserved, developerSwitch = Debug.isDebugBuild || Application.isEditor,
            developerStudy=DeveloperSkillAccess.Enabled };
        void Publish()
        {
            if (!InGame) Status = RoomStatus();
            var payload = JsonUtility.ToJson(Snapshot());
            foreach (var peer in peers.Keys.ToArray())
                if (peer != NetworkManager.ServerClientId && net.ConnectedClients.ContainsKey(peer)) Wire(peer,"!roster",payload,true);
            Changed?.Invoke();
        }

        void SendOpening(ulong peer) => Wire(peer,"!start",JsonUtility.ToJson(new Opening { lobby=Snapshot(),progress=LanProgress.MakeSnapshot() }),true);

        bool AcceptLobby(Lobby lobby)
        {
            if (lobby?.slots == null || lobby.slots.Length == 0 || lobby.slots.Length > 4) return false;
            var slots = lobby.slots;
            if (!slots.All(s => s != null && s.seat >= 0 && s.seat < 4 && ValidId(s.playerId)
                    && (ValidCharacter(s.character) || (s.character == -1 && !lobby.locked && !s.ready)))
                || slots.Select(s => s.seat).Distinct().Count() != slots.Length
                || slots.Select(s => s.playerId).Distinct().Count() != slots.Length
                || !slots.Any(s => s.seat == 0) || !slots.Any(s => s.playerId == LocalPlayerId)
                || !UniqueCharacters(slots)) return false;
            reserved = lobby.locked; hostDeveloperSwitch = lobby.developerSwitch;hostDeveloperStudy=lobby.developerStudy;
            roster.Clear(); roster.AddRange(lobby.slots);
            LocalSeat = roster.Find(r => r.playerId == LocalPlayerId).seat;
            Connecting = false; Active = true;
            return true;
        }

        void Incoming(ulong peer, FastBufferReader reader)
        {
            int n = reader.Length - reader.Position;
            if (n < 2 || n > MaxPacket) return;
            byte[] bytes = new byte[n];
            reader.ReadBytesSafe(ref bytes,n);
            int split = Array.IndexOf(bytes,(byte)'\n');
            if (split < 1 || split > 64) return;
            string kind = Encoding.ASCII.GetString(bytes,0,split);
            string payload = Encoding.UTF8.GetString(bytes,split+1,n-split-1);
            if ((!IsHost && peer != NetworkManager.ServerClientId) || retryPending) return;
            if (!IsHost && Connecting && kind == "!denied") { End(payload); return; }
            if (IsHost && kind == "!hello") { Offer(peer); return; }
            if (IsHost && kind == "!proof") { Admit(peer,payload); return; }
            if (!IsHost && Connecting && kind == "!challenge" && payload.Length == 44)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (LanSessionProbe.WrongProof) payload = LanIdentity.Challenge();
#endif
                if (Status != "正在确认席位。") Say("正在确认席位。");
                Wire(NetworkManager.ServerClientId,"!proof",LanIdentity.Sign(payload),true); return;
            }
            if (kind[0] != '!')
            {
                if (!InGame) return;
                if (IsHost) { if (peers.TryGetValue(peer,out var sender)) Message?.Invoke(sender.seat,kind,payload); }
                else Message?.Invoke(0,kind,payload);
                return;
            }
            if (IsHost)
            {
                if (!peers.TryGetValue(peer,out var sender) || peer == NetworkManager.ServerClientId) return;
                if (InGame)
                {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (kind == "!dev-char" && int.TryParse(payload,out int role))
                    {
                        TryDeveloperCharacter(sender.seat, role, out var result);
                        Wire(peer,"!info",result,true);
                    }
#endif
                    return;
                }
                if (kind == "!char" && int.TryParse(payload,out int ch))
                {
                    if (!SetCharacter(sender,ch))
                    {
                        // Both messages use the ordered reliable channel. Refresh the roster before
                        // the rejection so its generic status cannot erase the reason in the same frame.
                        Publish();
                        Wire(peer,"!info","角色已锁定或已被选择。",true);
                    }
                }
                else if (kind == "!ready") { sender.ready = payload == "1" && ValidCharacter(sender.character); Publish(); }
            }
            else if (kind == "!roster")
            {
                if (AcceptLobby(JsonUtility.FromJson<Lobby>(payload)))
                {
                    if (!InGame) Status = RoomStatus();
                    Changed?.Invoke();
                }
            }
            else if (kind == "!start" && !InGame)
            {
                Opening open = JsonUtility.FromJson<Opening>(payload);
                if (open?.lobby == null || !open.lobby.locked || !AcceptLobby(open.lobby)) return;
                RoomEpoch = open.lobby.epoch; InGame = true;
                LanProgress.ApplySnapshot(open.progress); Status = "战役进行中";
                Started?.Invoke(); Changed?.Invoke();
            }
            else if (kind == "!info") Say(payload);
        }

        void Wire(ulong peer,string kind,string payload,bool reliable)
        {
            if (!net || !net.IsListening || net.ShutdownInProgress || net.CustomMessagingManager == null) return;
            byte[] bytes = Encoding.UTF8.GetBytes(kind + "\n" + payload);
            if (bytes.Length > MaxPacket) { Debug.LogWarning("LAN message exceeds limit: " + kind); return; }
            using var writer = new FastBufferWriter(bytes.Length,Allocator.Temp);
            writer.WriteBytesSafe(bytes);
            var mode = reliable || bytes.Length > 1000 ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.Unreliable;
            net.CustomMessagingManager.SendNamedMessage(Channel,peer,writer,mode);
        }

        static bool PublicKind(string kind) => !string.IsNullOrEmpty(kind) && kind.Length <= 64 && kind[0] != '!' && !kind.Contains("\n");
        public static void SendHost(string kind,string payload,bool reliable=true)
        {
            if (!Active || !InGame || !PublicKind(kind)) return;
            if (IsHost) Message?.Invoke(0,kind,payload);
            else self.Wire(NetworkManager.ServerClientId,kind,payload,reliable);
        }
        public static void Broadcast(string kind,string payload,bool reliable=true)
        {
            if (!IsHost || !Active || !InGame || !PublicKind(kind)) return;
            foreach (var peer in peers.Keys)
                if (peer != NetworkManager.ServerClientId && self.net.ConnectedClients.ContainsKey(peer)) self.Wire(peer,kind,payload,reliable);
        }
        public static void SendSeat(int seat,string kind,string payload,bool reliable=true)
        {
            if (!IsHost || !Active || !InGame || !PublicKind(kind)) return;
            if (seat==0) { Message?.Invoke(0,kind,payload); return; }
            foreach (var entry in peers)
                if (entry.Value.seat==seat && self.net.ConnectedClients.ContainsKey(entry.Key)) { self.Wire(entry.Key,kind,payload,reliable); return; }
        }

        public static void Leave() { if (self && (Active || Connecting || IsHost)) self.End("已离开房间。"); }
        bool End(string reason)
        {
            bool hadGame = InGame || Active || IsHost;
            IsHost = Active = InGame = Connecting = false; RoomEpoch = 0; LocalSeat = -1;
            retryPending=false; pending.Clear(); lastOffer.Clear(); peers.Clear(); roster.Clear();
            if (net && net.IsListening && !net.ShutdownInProgress) net.Shutdown();
            if (hadGame) LanProgress.Leave();
            return Say(reason);
        }

        void Update()
        {
            float now=Time.realtimeSinceStartup;
            if (Connecting)
            {
                if (retryPending)
                {
                    if (now>=nextRetry && !net.IsListening && !net.ShutdownInProgress) BeginClient();
                    else if (now>=handshakeDeadline) End("连接未能关闭，请稍后重试。");
                }
                else if (now>=handshakeDeadline) RetryOrFail("连接或席位验证超时");
                else if (net.IsConnectedClient && now>=nextRequest)
                {
                    nextRequest=now+1;
                    Wire(NetworkManager.ServerClientId,"!hello","",true);
                }
            }
            bool serving = IsHost && Active && roster.Count != 0;
            if (serving && pending.Count != 0)
            {
                foreach (var entry in pending.ToArray())
                    if (Time.realtimeSinceStartup >= entry.Value.deadline)
                    {
                        pending.Remove(entry.Key);
                        net.DisconnectClient(entry.Key,"席位验证超时。");
                    }
            }
            discovery.Poll(serving ? new LanRoom { name=roster[0].name,players=roster.Count(s=>s.online),port=port,inGame=InGame } : null);
        }
        void OnDestroy() { discovery.Dispose(); if (self == this) self = null; }
    }
}
