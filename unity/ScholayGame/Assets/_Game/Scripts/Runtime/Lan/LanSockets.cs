using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Jobs;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;
using UnityEngine;

namespace ScholayGame
{
    /// Builds the network driver of a session: a host listens on every address it has (HostSockets), a guest and everything
    /// else use the transport's own UDP.
    sealed class LanDriver : INetworkStreamDriverConstructor
    {
        internal static void Install() => UnityTransport.s_DriverConstructor ??= new LanDriver();

        public void CreateDriver(UnityTransport transport, out NetworkDriver driver, out NetworkPipeline unreliable,
            out NetworkPipeline unreliableSequenced, out NetworkPipeline reliable)
        {
            var settings = transport.GetDefaultNetworkSettings();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LanSimulatedDriver.Apply(ref settings);
#endif
            driver = LanSession.IsHost
                ? NetworkDriver.Create(new HostSockets().WrapToUnmanaged(), settings)
                : NetworkDriver.Create(new UDPNetworkInterface(), settings);
            transport.GetDefaultPipelineConfigurations(ref driver, out var a, out var b, out var c);
            unreliable = driver.CreatePipeline(a); unreliableSequenced = driver.CreatePipeline(b); reliable = driver.CreatePipeline(c);
        }
    }

    /// The host's sockets: one per address of this machine, all on the game's port, instead of one on 0.0.0.0.
    ///
    /// A machine on two networks (wired and Wi-Fi) with one socket on 0.0.0.0 lets the system pick the address an answer
    /// leaves from: a guest that called 192.168.210.67 was answered by 192.168.200.14 (measured 2026-12-25), and a firewall
    /// that only lets in answers from the address that was called drops that. With a socket per address, whoever comes in on
    /// one is answered from the same one.
    sealed class HostSockets : INetworkInterface
    {
        /// Guests' packets that arrived together after this machine stood still: the largest pile so far.
        internal static int Deepest;
        /// The addresses this machine listens on now, best first (LanDiscovery.LocalAddresses).
        internal static string[] Listening = Array.Empty<string>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// The checks pull the cable: nothing comes in and nothing goes out while this is set.
        internal static bool TestUnplugged;
#endif
        const float LookAgain = 3f;       // an address may come and go while the room is open (Wi-Fi drops out)
        const int ConnectionReset = -1744830452;   // SIO_UDP_CONNRESET: Windows reports a guest's closed port on the next receive

        readonly Dictionary<IPAddress, Socket> sockets = new();
        readonly Dictionary<IPEndPoint, NetworkEndpoint> known = new();
        readonly Dictionary<NetworkEndpoint, (IPEndPoint to, Socket from)> routes = new();
        byte[] buffer = new byte[2048];
        static HostSockets open;
        /// Which of our addresses this guest calls; null when it is not known.
        internal static string ReachedOn(NetworkEndpoint guest) =>
            open != null && open.routes.TryGetValue(guest, out var route) ? ((IPEndPoint)route.from.LocalEndPoint).Address.ToString() : null;
        ushort port;
        NetworkEndpoint local;
        Task<IPAddress[]> look;
        float nextLook, lastReceive;

        public NetworkEndpoint LocalEndpoint => local;
        public int Initialize(ref NetworkSettings settings, ref int packetPadding) => 0;
        public int Listen() => 0;

        public int Bind(NetworkEndpoint endpoint)
        {
            Close();
            port = endpoint.Port;
            foreach (var address in Mine())
            {
                var error = Open(address);
                if (error == SocketError.Success) continue;
                // another game has the port: that is a failure to open the room, not an address to do without
                if (error is SocketError.AddressAlreadyInUse or SocketError.AccessDenied) { Close(); return -1; }
                LanSession.Log($"cannot listen on {address}: {error}");
            }
            if (sockets.Count == 0) return -1;
            local = NetworkEndpoint.AnyIpv4.WithPort(port);
            Deepest = 0; open = this;
            nextLook = Time.realtimeSinceStartup + LookAgain;
            Announce();
            return 0;
        }

        static IPAddress[] Mine() => LanDiscovery.LocalAddresses().Append("127.0.0.1").Distinct().Select(IPAddress.Parse).ToArray();

        SocketError Open(IPAddress address)
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
            try
            {
                socket.ReceiveBufferSize = socket.SendBufferSize = 1024 * 1024;
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    socket.ExclusiveAddressUse = true;
                    try { socket.IOControl(ConnectionReset, new byte[4], null); } catch (SocketException) { }
                }
                socket.Bind(new IPEndPoint(address, port));
            }
            catch (SocketException e) { socket.Close(); return e.SocketErrorCode; }
            sockets[address] = socket;
            return SocketError.Success;
        }

        void Announce()
        {
            Listening = LanDiscovery.LocalAddresses().Where(a => sockets.Keys.Any(k => k.ToString() == a)).ToArray();
            LanSession.Log("the room listens on " + string.Join(", ", sockets.Keys) + ", port " + port);
        }

        /// Addresses that appeared get a socket, those that went away lose theirs. Asking the system can take a while, so it
        /// happens beside the game.
        void Refresh(float now)
        {
            if (look == null) { if (now >= nextLook) look = Task.Run(Mine); return; }
            if (!look.IsCompleted) return;
            var mine = look.Status == TaskStatus.RanToCompletion ? look.Result : null;
            look = null; nextLook = now + LookAgain;
            if (mine == null || mine.Length < 2) return;   // only 127.0.0.1: the network is out for the moment, keep what there is
            bool changed = false;
            foreach (var gone in sockets.Keys.Where(k => !mine.Contains(k)).ToArray())
            {
                sockets[gone].Close(); sockets.Remove(gone); changed = true;
                foreach (var stale in routes.Where(r => !sockets.ContainsValue(r.Value.from)).Select(r => r.Key).ToArray()) routes.Remove(stale);
            }
            foreach (var address in mine) if (!sockets.ContainsKey(address)) changed |= Open(address) == SocketError.Success;
            if (changed) Announce();
        }

        public JobHandle ScheduleReceive(ref ReceiveJobArguments arguments, JobHandle dep)
        {
            dep.Complete();
            float now = Time.realtimeSinceStartup;
            Refresh(now);
            int pile = 0;
            foreach (var socket in sockets.Values)
                for (int i = arguments.ReceiveQueue.Capacity; i > 0; i--)
                {
                    int size;
                    EndPoint origin = new IPEndPoint(IPAddress.Any, 0);
                    try
                    {
                        if (arguments.ReceiveQueue.Count >= arguments.ReceiveQueue.Capacity || socket.Available == 0) break;   // the rest waits in the system's buffer for the next frame
                        size = socket.ReceiveFrom(buffer, ref origin);
                    }
                    catch (SocketException) { break; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (TestUnplugged) continue;
#endif
                    var from = (IPEndPoint)origin;
                    if (size <= 0 || !arguments.ReceiveQueue.EnqueuePacket(out var packet)) continue;
                    if (size > packet.BytesAvailableAtEnd) { packet.Drop(); continue; }
                    if (!known.TryGetValue(from, out var endpoint)) known[from] = endpoint = Endpoint(from);
                    routes[endpoint] = (from, socket);
                    packet.EndpointRef = endpoint;
                    int at = 0;
                    for (; at + 8 <= size; at += 8) packet.AppendToPayload(BitConverter.ToUInt64(buffer, at));
                    for (; at < size; at++) packet.AppendToPayload(buffer[at]);
                    pile++;
                }
            if (pile > Deepest)
            {
                Deepest = pile;
                if (pile > 64) LanSession.Log($"{pile} packets were waiting after {now - lastReceive:0.00} s without a look at the network");
            }
            lastReceive = now;
            return default;
        }

        public JobHandle ScheduleSend(ref SendJobArguments arguments, JobHandle dep)
        {
            dep.Complete();
            for (int i = 0; i < arguments.SendQueue.Count; i++)
            {
                var packet = arguments.SendQueue[i];
                int size = packet.Length;
                if (size <= 0 || size > buffer.Length || !routes.TryGetValue(packet.EndpointRef, out var route)) continue;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (TestUnplugged) continue;
#endif
                MemoryMarshal.CreateReadOnlySpan(ref packet.GetPayloadDataRef<byte>(), size).CopyTo(buffer);
                // a full send buffer or a network that is gone loses the packet, as the wire may: the reliable ones go again
                try { route.from.SendTo(buffer, 0, size, SocketFlags.None, route.to); }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
            }
            return default;
        }

        static NetworkEndpoint Endpoint(IPEndPoint from)
        {
            var endpoint = NetworkEndpoint.AnyIpv4.WithPort((ushort)from.Port);
            using var raw = new NativeArray<byte>(from.Address.GetAddressBytes(), Allocator.Temp);
            endpoint.SetRawAddressBytes(raw);
            return endpoint;
        }

        void Close()
        {
            foreach (var socket in sockets.Values) socket.Close();
            sockets.Clear(); routes.Clear(); known.Clear();
            if (open == this) { open = null; Listening = Array.Empty<string>(); }
        }

        public void Dispose() => Close();
    }
}
