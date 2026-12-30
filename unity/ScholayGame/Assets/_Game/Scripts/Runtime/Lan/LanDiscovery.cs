using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    [Serializable]
    public sealed class LanRoom
    {
        public string address, name;
        public ushort port;
        public int players;
        public bool inGame;
        /// Random per hosting machine and run, so one host seen through several network cards is one room (empty from hosts
        /// older than 2026-12-11: those rooms are told apart by address, as before).
        public string id;
        /// Round trip to `address` in milliseconds as this machine measured it; -1 until the first answer. Not sent.
        [NonSerialized] public int ping = -1;
        /// Every address the host listens on, best first; its player (a short fingerprint) and its game, so that a room can be
        /// found again and one of another version is told apart before joining. Empty from hosts before 0.3.9.
        public string[] addresses;
        public string host, version;

        internal bool Answers(string ip) => address == ip || (addresses != null && Array.IndexOf(addresses, ip) >= 0);
    }

    // Discovery is optional. The gameplay transport can always connect to an IPv4 address directly.
    //
    // A host with more than one network card (wired + Wi-Fi on the same LAN, a VPN, a virtual switch) beacons out of every
    // one of them, so a client hears the same room from several addresses, and some of those paths are much slower than
    // others (seen in play 2026-12-10: two host IPs listed, one of them laggy). The beacon carries a host id, the client
    // folds every address of one host into one room, pings each address through the beacon socket and offers the fastest.
    sealed class LanDiscovery : IDisposable
    {
        const int BeaconPort = 47771;
        const string Prefix = "SCHOLAY-COOP/1 ", PingPrefix = "SCHOLAY-PING/1 ", PongPrefix = "SCHOLAY-PONG/1 ";
        const float Forget = 4f;

        sealed class Path
        {
            public IPEndPoint beaconFrom;   // the host's beacon socket as seen from here: pings go there
            public float seen, nextPing;
            public double rtt = -1;          // smoothed, milliseconds
            public readonly Dictionary<int, long> pending = new();
        }

        sealed class Seen
        {
            public LanRoom room;
            public float seen;
            public readonly Dictionary<string, Path> paths = new();
            public string chosen;
        }

        readonly Dictionary<string, Seen> rooms = new();
        readonly List<IPAddress> destinations = new();
        readonly string hostId = Guid.NewGuid().ToString("N").Substring(0, 12);
        UdpClient receiver, sender;
        float nextBeacon;
        int pingSeq;

        public LanRoom[] Rooms => rooms.Values.Select(Pick).OrderBy(r => r.name).ThenBy(r => r.address).ToArray();

        /// The room of this host player, or the one that answers on this address; null when neither was heard lately.
        internal LanRoom Find(string host, string ip) =>
            Rooms.FirstOrDefault(r => !string.IsNullOrEmpty(host) && r.host == host) ?? Rooms.FirstOrDefault(r => ip != null && r.Answers(ip));

        /// Where to try this room: the address picked for it, the others it was heard from, the rest it says it has.
        internal IEnumerable<string> Ways(LanRoom room)
        {
            var seen = rooms.Values.FirstOrDefault(s => s.room == room);
            var heard = seen == null ? Enumerable.Empty<string>()
                : seen.paths.OrderBy(p => p.Value.rtt < 0 ? double.MaxValue : p.Value.rtt).Select(p => p.Key);
            return new[] { room.address }.Concat(heard).Concat(room.addresses ?? Array.Empty<string>())
                .Where(a => !string.IsNullOrEmpty(a) && !a.StartsWith("198.18.", StringComparison.Ordinal)).Distinct();   // 198.18.x: a proxy program's own network on this machine
        }

        /// This machine's addresses, best first: a physical card with a gateway, wired before Wi-Fi; VPNs and virtual
        /// switches last, or not at all with `real`.
        public static string[] LocalAddresses(bool real = false)
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses
                        .Where(ip => ip.Address.AddressFamily == AddressFamily.InterNetwork && ip.Address.GetAddressBytes()[0] != 169)
                        .Select(ip => (n, ip.Address)))
                    .Where(a => !real || AdapterRank(a.n) >= 4)
                    .OrderByDescending(a => AdapterRank(a.n))
                    .Select(a => a.Address.ToString()).Distinct().ToArray();
            }
            catch (NetworkInformationException) { return Array.Empty<string>(); }
        }

        static readonly string[] VirtualNames =
            { "vethernet", "vmware", "virtualbox", "vbox", "hyper-v", "docker", "bridge", "utun", "tun", "tap", "tailscale",
              "zerotier", "wireguard", "vpn", "awdl", "llw", "loopback", "npcap", "hamachi", "radmin" };

        static int AdapterRank(NetworkInterface n)
        {
            int rank = 0;
            string name = (n.Name + " " + n.Description).ToLowerInvariant();
            if (!VirtualNames.Any(name.Contains)) rank += 4;
            try { if (n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork)) rank += 2; }
            catch (NetworkInformationException) { }
            if (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet) rank += 1;
            return rank;
        }

        public void Browse()
        {
            // Opening the browser or pressing refresh binds the current network interface again.
            // Keep known rooms visible while waiting for the next periodic beacon.
            receiver?.Close();
            receiver = null;
            try
            {
                receiver = new UdpClient(AddressFamily.InterNetwork);
                receiver.ExclusiveAddressUse = false;
                receiver.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                receiver.Client.Bind(new IPEndPoint(IPAddress.Any, BeaconPort));
                receiver.Client.Blocking = false;
            }
            catch (SocketException) { receiver?.Close(); receiver = null; }
        }

        public void StopBrowsing()
        {
            receiver?.Close();
            receiver = null;
            rooms.Clear();
        }

        public void Poll(LanRoom advertisement)
        {
            float now = Time.realtimeSinceStartup;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (HostSockets.TestUnplugged) advertisement = null;   // the checks' pulled cable
#endif
            if (advertisement != null) Advertise(advertisement, now);
            else if (sender != null) { sender.Close(); sender = null; }
            if (receiver != null) Listen(now);
            foreach (var key in rooms.Where(r => now - r.Value.seen > Forget).Select(r => r.Key).ToArray()) rooms.Remove(key);
        }

        void Advertise(LanRoom advertisement, float now)
        {
            try
            {
                if (sender == null)
                {
                    sender = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true, Ttl = 1 };
                    sender.Client.Blocking = false;
                    destinations.Clear();
                    destinations.Add(IPAddress.Broadcast);
                    foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                        foreach (var ip in adapter.GetIPProperties().UnicastAddresses)
                        {
                            if (ip.Address.AddressFamily != AddressFamily.InterNetwork || ip.IPv4Mask == null) continue;
                            byte[] b = ip.Address.GetAddressBytes(), mask = ip.IPv4Mask.GetAddressBytes();
                            for (int i = 0; i < 4; i++) b[i] |= (byte)~mask[i];
                            var address = new IPAddress(b);
                            if (!destinations.Contains(address)) destinations.Add(address);
                        }
                    }
                }
                // answer the browsers' pings on the socket the beacons leave from, so no second port has to be open
                for (int i = 0; i < 32 && sender.Available > 0; i++)
                {
                    IPEndPoint origin = null;
                    byte[] data = sender.Receive(ref origin);
                    if (data.Length > 64) continue;
                    string text = Encoding.ASCII.GetString(data);
                    if (!text.StartsWith(PingPrefix, StringComparison.Ordinal)) continue;
                    byte[] pong = Encoding.ASCII.GetBytes(PongPrefix + text.Substring(PingPrefix.Length));
                    try { sender.Send(pong, pong.Length, origin); } catch (SocketException) { }
                }
                if (now < nextBeacon) return;
                nextBeacon = now + 1f;
                advertisement.id = hostId;
                byte[] packet = Encoding.UTF8.GetBytes(Prefix + JsonUtility.ToJson(advertisement));
                foreach (var ip in destinations)
                    try { sender.Send(packet, packet.Length, new IPEndPoint(ip, BeaconPort)); } catch (SocketException) { }
            }
            catch (SocketException) { }
            catch (NetworkInformationException) { }
        }

        void Listen(float now)
        {
            try
            {
                for (int i = 0; i < 48 && receiver.Available > 0; i++)
                {
                    IPEndPoint origin = null;
                    byte[] data = receiver.Receive(ref origin);
                    if (data.Length > 768) continue;
                    string text = Encoding.UTF8.GetString(data);
                    if (text.StartsWith(PongPrefix, StringComparison.Ordinal)) { Pong(text.Substring(PongPrefix.Length)); continue; }
                    if (!text.StartsWith(Prefix, StringComparison.Ordinal)) continue;
                    LanRoom room;
                    try { room = JsonUtility.FromJson<LanRoom>(text.Substring(Prefix.Length)); }
                    catch (ArgumentException) { continue; }
                    if (room == null || room.port == 0 || string.IsNullOrEmpty(room.name) || room.name.Length > 40) continue;
                    if (room.id != null && room.id.Length > 32) continue;
                    if (room.addresses != null) room.addresses = room.addresses.Where(a => IPAddress.TryParse(a, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork).Take(4).ToArray();
                    string address = origin.Address.ToString();
                    string key = (string.IsNullOrEmpty(room.id) ? address : room.id) + ":" + room.port;
                    if (!rooms.TryGetValue(key, out var seen)) rooms[key] = seen = new Seen();
                    seen.room = room;
                    seen.seen = now;
                    if (!seen.paths.TryGetValue(address, out var path)) seen.paths[address] = path = new Path();
                    path.beaconFrom = origin;
                    path.seen = now;
                }
            }
            catch (SocketException) { }
            // ping every address a room was heard from, twice a second, and count an unanswered ping as a slow answer
            foreach (var seen in rooms.Values)
                foreach (var path in seen.paths.Values)
                {
                    long stamp = Stopwatch.GetTimestamp();
                    foreach (var lost in path.pending.Where(p => Ms(stamp - p.Value) > 1000).Select(p => p.Key).ToArray())
                    {
                        path.pending.Remove(lost);
                        Sample(path, 1000);
                    }
                    if (now < path.nextPing || path.beaconFrom == null || string.IsNullOrEmpty(seen.room.id)) continue;
                    path.nextPing = now + .5f;
                    int seq = ++pingSeq;
                    byte[] ping = Encoding.ASCII.GetBytes(PingPrefix + seq);
                    try { receiver.Send(ping, ping.Length, path.beaconFrom); path.pending[seq] = Stopwatch.GetTimestamp(); }
                    catch (SocketException) { }
                }
        }

        void Pong(string body)
        {
            if (!int.TryParse(body, out int seq)) return;
            // matched by sequence number only: the host answers from whichever of its cards routes back here, which need
            // not be the address that was pinged
            long stamp = Stopwatch.GetTimestamp();
            foreach (var seen in rooms.Values)
                foreach (var path in seen.paths.Values)
                    if (path.pending.TryGetValue(seq, out long sent))
                    {
                        path.pending.Remove(seq);
                        Sample(path, Ms(stamp - sent));
                        return;
                    }
        }

        static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
        static void Sample(Path path, double ms) => path.rtt = path.rtt < 0 ? ms : path.rtt * .7 + ms * .3;

        /// The room as offered to the player: the address with the shortest round trip among those heard lately; keep the
        /// current pick unless another is clearly faster, so the row does not flicker between two near-equal cards.
        LanRoom Pick(Seen seen)
        {
            float now = Time.realtimeSinceStartup;
            var live = seen.paths.Where(p => now - p.Value.seen <= Forget).ToList();
            if (live.Count == 0) live = seen.paths.ToList();
            Path Get(string a) => a != null && seen.paths.TryGetValue(a, out var p) && now - p.seen <= Forget ? p : null;
            var current = Get(seen.chosen);
            var best = live.Where(p => p.Value.rtt >= 0).OrderBy(p => p.Value.rtt).FirstOrDefault();
            if (best.Key != null && (current == null || current.rtt < 0 || best.Value.rtt < current.rtt * .8 - 1))
                seen.chosen = best.Key;
            else if (current == null)
                seen.chosen = live.OrderByDescending(p => SameSubnet(p.Key)).Select(p => p.Key).First();
            seen.room.address = seen.chosen;
            var chosen = seen.paths[seen.chosen];
            seen.room.ping = chosen.rtt < 0 ? -1 : (int)Math.Round(chosen.rtt);
            return seen.room;
        }

        static bool SameSubnet(string address)
        {
            try
            {
                byte[] target = IPAddress.Parse(address).GetAddressBytes();
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var ip in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily != AddressFamily.InterNetwork || ip.IPv4Mask == null) continue;
                        byte[] mine = ip.Address.GetAddressBytes(), mask = ip.IPv4Mask.GetAddressBytes();
                        bool same = true;
                        for (int i = 0; i < 4; i++) same &= (mine[i] & mask[i]) == (target[i] & mask[i]);
                        if (same) return true;
                    }
                }
            }
            catch (Exception e) when (e is NetworkInformationException || e is FormatException) { }
            return false;
        }

        public void Dispose() { StopBrowsing(); sender?.Close(); sender = null; }
    }
}
