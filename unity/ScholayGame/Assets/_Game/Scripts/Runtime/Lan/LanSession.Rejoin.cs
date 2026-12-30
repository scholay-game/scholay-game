using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace ScholayGame
{
    /// One seat came, dropped out or came back (LanSession.SeatJoined / SeatDropped / SeatReturned). Every machine of the
    /// party raises them for every seat, its own included.
    public sealed class LanSeatNote
    {
        public int seat, character;
        public string name, playerId;
        /// The address it called from and the one of the host's it called; only the host knows, "" elsewhere.
        public string address = "";
        /// Dropped: why, as far as this machine knows. `left`: by its own choice, the run is given up.
        public string reason = "";
        public bool left, inGame;
        /// Returned: seconds it was away. `times`: how often this seat has dropped out so far.
        public float away;
        public int times;
    }

    /// 断线重连 (主创 2026-12-25). A guest whose connection breaks in the middle of a run stays on the picture it had and tries the
    /// host's addresses in turn for RejoinSeconds; then the player decides. The host keeps the seat as before (LanWorld.DropGrace,
    /// LanProgress.SeatLeft). The room last played in is kept on this machine, so that a game that was closed finds it again.
    public sealed partial class LanSession
    {
        const string HostClosed = "房主关掉了房间";
        const float RejoinSeconds = 30f, TrySeconds = 6f;

        public static event Action<LanSeatNote> SeatJoined, SeatDropped, SeatReturned;

        /// Every line of the connection's own log: who came and went, why, over which address, with the time of day.
        internal static void Log(string text) => Debug.Log($"[LAN] {DateTime.Now:HH:mm:ss} {text}");

        // ------------------------------------------------------------------ who is here
        sealed class SeatMemory { public string playerId; public bool online; public float droppedAt; public int times; }
        readonly Dictionary<int, SeatMemory> seats = new();
        readonly Dictionary<ulong, float> heard = new();   // when each peer last sent anything (the guest's only peer is the host)

        /// Compare the roster with what this machine last knew and tell of every difference.
        void NoteSeats(string reason = "", bool left = false, string from = "")
        {
            foreach (var slot in roster)
            {
                seats.TryGetValue(slot.seat, out var was);
                if (was != null && was.playerId != slot.playerId) was = null;
                if (was == null) { seats[slot.seat] = was = new SeatMemory { playerId = slot.playerId }; if (!slot.online) continue; }
                else if (was.online == slot.online) continue;
                bool returned = slot.online && was.times > 0;
                was.online = slot.online;
                if (!slot.online) { was.times++; was.droppedAt = Time.realtimeSinceStartup; }
                Tell(slot, was, returned, reason, left, from);
            }
            foreach (int gone in seats.Keys.Where(k => roster.All(r => r.seat != k)).ToArray()) seats.Remove(gone);
        }

        void Tell(LanSlot slot, SeatMemory was, bool returned, string reason, bool left, string from)
        {
            var note = new LanSeatNote { seat = slot.seat, character = slot.character, name = slot.name, playerId = slot.playerId, inGame = InGame,
                times = was.times, address = slot.online ? from : "", reason = slot.online ? "" : reason, left = !slot.online && left,
                away = returned ? Time.realtimeSinceStartup - was.droppedAt : 0f };
            string who = $"seat {slot.seat + 1} ({slot.name})" + (from.Length > 0 ? " from " + from : "");
            if (!slot.online) Log($"{who} {(left ? "left" : "dropped out")}{(reason.Length > 0 ? ": " + reason : "")}");
            else if (returned) Log($"{who} is back after {note.away:0.0} s, time {was.times}");
            else Log($"{who} joined");
            (slot.online ? returned ? SeatReturned : SeatJoined : SeatDropped)?.Invoke(note);
        }

        string CameFrom(ulong peer)
        {
            var endpoint = transport.GetEndpoint(peer);
            string on = HostSockets.ReachedOn(endpoint);
            return endpoint.Address + (on != null ? " on " + on : "");
        }

        /// Its connection still counts as open, but nothing has come from it for a while. Guests send their moves twenty times
        /// a second, so this one is dead and only waits for the transport's ten seconds.
        bool Silent(LanSlot slot)
        {
            if (!InGame) return false;
            foreach (var peer in peers)
                if (peer.Value == slot) return peer.Key != NetworkManager.ServerClientId && Time.realtimeSinceStartup - heard.GetValueOrDefault(peer.Key) > 2.5f;
            return true;
        }

        /// The player who owns the seat has proved who it is while its old connection still hangs: close that one, and give
        /// the room a moment to see the seat empty (LanWorld.SyncPresence) before it is taken again.
        bool TakesOver(Pending p)
        {
            var slot = roster.Find(r => r.playerId == p.hello.playerId);
            if (slot == null || !slot.online) return false;
            foreach (var old in peers.Where(e => e.Value == slot).Select(e => e.Key).ToArray())
            { peers.Remove(old); lastOffer.Remove(old); heard.Remove(old); net.DisconnectClient(old); }
            slot.online = slot.ready = false;
            NoteSeats("换了新连接"); Publish();
            p.seatAt = Time.realtimeSinceStartup + .2f;
            return true;
        }

        void SeatTakeovers(float now)
        {
            foreach (var entry in pending.Where(e => e.Value.seatAt > 0f && now >= e.Value.seatAt).ToArray()) Seat(entry.Key, entry.Value);
        }

        // ------------------------------------------------------------------ the addresses to try
        readonly List<string> ways = new();
        int Tries => Mathf.Clamp(ways.Count * 2, 3, 6);

        /// The address that was asked for, then the other ones of the same room.
        void FindWays()
        {
            ways.Clear(); ways.Add(lastIp);
            var room = discovery.Find(null, lastIp);
            if (room != null) foreach (string way in discovery.Ways(room)) if (!ways.Contains(way)) ways.Add(way);
        }

        /// The host says where else it can be reached; the address that worked stays first.
        void KeepWays(Lobby lobby)
        {
            if (IsHost || lobby.addresses == null) return;
            string worked = transport.ConnectionData.Address;
            ways.Clear(); ways.Add(worked); lastIp = worked;
            foreach (string way in lobby.addresses.Take(4)) if (System.Net.IPAddress.TryParse(way, out _) && !ways.Contains(way)) ways.Add(way);
            if (lobby.port is > 0 and < 65536) lastPort = (ushort)lobby.port;
        }

        /// Nothing answered: say what is known about it, and "可能" where it is a guess.
        string WhyNoAnswer(string reason)
        {
            if (reason != "连接超时" && reason != "连接中断") return reason;
            if (LanDiscovery.LocalAddresses(real: true).Length == 0) return "这台电脑没连上网络";
            var room = discovery.Find(null, lastIp);
            if (room == null) return $"找不到房主：{lastIp} 没有回应。房间可能关了，地址可能不对，也可能被防火墙挡了";
            return !string.IsNullOrEmpty(room.version) && room.version != Compatibility ? "版本不同，两边要用同一个包"
                : "看得到房间，连不进去：可能被防火墙挡了，两边都要让游戏通过防火墙";
        }

        // ------------------------------------------------------------------ coming back
        bool rejoining, rejoinOver, fromHome;
        float rejoinUntil, nextTry, tryUntil, hostSeenAt, droppedAt;
        int rejoinTries;
        string rejoinWhy = "", rejoinHost = "";

        /// The connection broke in a run (or 「回到刚才那局」 was pressed) and this machine is on its way back; the game keeps its last picture.
        public static bool Rejoining => self && self.rejoining;
        /// The tries are used up, or the host said no: the player decides.
        internal static bool RejoinOver => Rejoining && self.rejoinOver;
        internal static string RejoinWhy => Rejoining ? self.rejoinWhy : "";
        internal static float RejoinLeft => Rejoining && !self.rejoinOver ? Mathf.Clamp01((self.rejoinUntil - Time.realtimeSinceStartup) / RejoinSeconds) : 0f;
        /// Our own network is up and the host has not been heard for a while: it is the host that is gone.
        internal static bool HostSilent => Rejoining && Time.realtimeSinceStartup - self.hostSeenAt > 8f;
        /// Seconds without a word from the host, for a guest in a run whose connection still counts as open.
        internal static float Quiet => self && InGame && !IsHost && !self.rejoining && self.heard.TryGetValue(NetworkManager.ServerClientId, out float at)
            ? Time.realtimeSinceStartup - at : 0f;

        /// Nothing has come for longer than two snapshots take: a guest keeps the last picture as it was instead of letting
        /// the heroes and enemies run out one by one.
        internal static bool HoldPicture => Rejoining || Quiet > .12f;

        void BeginRejoin(string reason)
        {
            rejoinHost = roster.Count > 0 ? ShortId(roster[0].playerId) : "";
            fromHome = false;
            droppedAt = Time.realtimeSinceStartup;
            var own = roster.Find(r => r.seat == LocalSeat);
            if (own != null) { own.online = false; NoteSeats(reason); }
            Restart();
            if (reason == HostClosed) Over(reason);
            Changed?.Invoke();
        }

        void Restart()
        {
            rejoining = true; rejoinOver = false; rejoinWhy = ""; rejoinTries = 0;
            float now = Time.realtimeSinceStartup;
            rejoinUntil = now + RejoinSeconds; hostSeenAt = now; nextTry = now + .5f; tryUntil = 0f;
            discovery.Browse();
            Log($"trying to get back for {RejoinSeconds:0} s, over {string.Join(", ", ways)}");
        }

        void StopRejoin()
        {
            if (!rejoining) return;
            rejoining = rejoinOver = false; tryUntil = 0f;
            discovery.StopBrowsing();
        }

        void Over(string why)
        {
            rejoinOver = true; rejoinWhy = why; tryUntil = 0f;
            HangUp();
            Log($"not back after {rejoinTries} tries: {why}");
            Changed?.Invoke();
        }

        void HangUp() { if (net && net.IsListening && !net.ShutdownInProgress) net.Shutdown(); }

        void TickRejoin(float now)
        {
            if (rejoinOver) return;
            var room = discovery.Find(rejoinHost, null);
            if (room != null)
            {
                hostSeenAt = now; lastPort = room.port;
                foreach (string way in discovery.Ways(room)) if (!ways.Contains(way)) ways.Add(way);
            }
            if (tryUntil > 0f)
            {
                if (now >= tryUntil) { HangUp(); RejoinFailed("没有回应"); }
                else if (net.IsConnectedClient && now >= nextRequest) { nextRequest = now + 1; Wire(NetworkManager.ServerClientId,"!hello","",true); }
                return;
            }
            if (now >= rejoinUntil)
            {
                Over(LanDiscovery.LocalAddresses(real: true).Length == 0 ? "这台电脑没连上网络"
                    : room != null ? "看得到房间，连不进去：可能被防火墙挡了" : fromHome ? "找不到那间房：房主可能关了，或者不在同一个网络里" : "找不到房主：房主可能断了，或者关了游戏");
                return;
            }
            if (now < nextTry || net.IsListening || net.ShutdownInProgress) return;
            string to = ways[rejoinTries++ % ways.Count];
            tryUntil = now + TrySeconds; nextRequest = 0f;
            transport.MaxConnectAttempts = 4;
            transport.SetConnectionData(to,lastPort);
            net.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Hello { version=OfferedVersion, playerId=LocalPlayerId, publicKey=LanIdentity.PublicKey, name=lastName, camp=CampLevels.Level }));
            Log($"try {rejoinTries}: {to}:{lastPort}");
            try { if (net.StartClient()) { Register(); return; } }
            catch (Exception e) { Log("the client did not start: " + e.Message); }
            RejoinFailed("无法连接");
        }

        void RejoinFailed(string reason)
        {
            if (!rejoining || rejoinOver) return;
            tryUntil = 0f; nextTry = Time.realtimeSinceStartup + .5f;
            if (reason == HostClosed) Over(reason);
        }

        void RejoinRefused(string reason)
        {
            HangUp();
            // the old connection still hangs there, or the party is on its way to camp: a moment later it is another answer
            if (reason == "已在房内" || reason.Contains("稍后")) { tryUntil = 0f; nextTry = Time.realtimeSinceStartup + 1.5f; return; }
            if (HasGivenUp(reason)) Forget();
            Over(reason);
        }
        static bool HasGivenUp(string reason) => reason.StartsWith("这一局已退出", StringComparison.Ordinal);

        /// The host let us in and the party is in its run: the room is loaded as on a first joining.
        void Rejoined()
        {
            Log($"back in the run over {transport.ConnectionData.Address} after {Time.realtimeSinceStartup - droppedAt:0.0} s, {rejoinTries} tries");
            StopRejoin();
        }

        /// The host let us in, but its party is not in a run (it opened the room again from the save): to the room page.
        void RejoinedLobby()
        {
            Log("back in the room; the run has not started");
            StopRejoin();
            if (!InGame) return;
            InGame = false; LanProgress.Leave();
        }

        internal static void TryAgain()
        {
            if (!RejoinOver) return;
            self.Restart(); Changed?.Invoke();
        }

        /// Home from the sign: this is no leaving, the host keeps the seat and the room stays noted here.
        internal static void StopTrying() { if (Rejoining) self.End(""); }

        /// Out while the host says nothing but the connection still counts as open: as after a break, not a leaving.
        internal static void HangUpQuietly() { if (self && InGame && !IsHost) self.End(""); }

        // ------------------------------------------------------------------ the room last played in, across a restart
        [Serializable] sealed class LastRoom { public string host, hostName, name; public string[] addresses; public int port; public long when; }
        const float KeptHours = 12f;
        static LastRoom last;
        static bool lastRead;
        static string LastPath => Path.Combine(LanProgress.DataPath, "lan-last-room.json");

        static LastRoom Last
        {
            get
            {
                if (lastRead) return last;
                lastRead = true;
                try
                {
                    var kept = File.Exists(LastPath) ? JsonUtility.FromJson<LastRoom>(File.ReadAllText(LastPath)) : null;
                    if (kept?.addresses is { Length: > 0 } && kept.port is > 0 and < 65536 && !string.IsNullOrEmpty(kept.host) &&
                        kept.addresses.All(a => System.Net.IPAddress.TryParse(a, out _)) && DateTimeOffset.UtcNow.ToUnixTimeSeconds() - kept.when < KeptHours * 3600) last = kept;
                }
                catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { Log("the last room is unreadable: " + e.Message); }
                return last;
            }
        }

        void Remember()
        {
            if (IsHost || roster.Count == 0) return;
            last = new LastRoom { host = ShortId(roster[0].playerId), hostName = roster[0].name, name = lastName, addresses = ways.ToArray(), port = lastPort,
                when = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
            lastRead = true;
            try { File.WriteAllText(LastPath, JsonUtility.ToJson(last)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("the last room was not kept: " + e.Message); }
        }

        static void Forget()
        {
            last = null; lastRead = true;
            try { File.Delete(LastPath); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        internal static bool HasLastRoom => Last != null;
        internal static string LastHostName => Last?.hostName ?? "";
        /// The host of the last room is heard on the network now (LanSession.Discover has to be on).
        internal static LanRoom LastRoomNow => self && Last != null ? self.discovery.Find(Last.host, null) : null;

        /// 「回到刚才那局」 on the home page: the same tries as after a break, from outside the game.
        internal static bool ReturnToLast()
        {
            var s = Get();
            if (Last == null || s.rejoining || !s.Idle()) return false;
            s.lastName = Last.name; s.lastPort = (ushort)Last.port; s.lastIp = Last.addresses[0];
            s.ways.Clear(); s.ways.AddRange(Last.addresses);
            s.rejoinHost = Last.host; s.fromHome = true; s.droppedAt = Time.realtimeSinceStartup;
            s.Restart(); Changed?.Invoke();
            return true;
        }

        static string ShortId(string playerId) => string.IsNullOrEmpty(playerId) ? "" : playerId.Substring(0, Mathf.Min(12, playerId.Length));
    }
}
