using System;
using System.Collections.Generic;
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
    }

    // Discovery is optional. The gameplay transport can always connect to an IPv4 address directly.
    sealed class LanDiscovery : IDisposable
    {
        const int BeaconPort = 47771;
        const string Prefix = "SCHOLAY-COOP/1 ";
        readonly Dictionary<string, (LanRoom room, float seen)> rooms = new();
        readonly List<IPAddress> destinations = new();
        UdpClient receiver, sender;
        float nextBeacon;
        public LanRoom[] Rooms => rooms.Values.Select(r => r.room).OrderBy(r => r.name).ToArray();
        public static string LocalAddress()
        {
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Count != 0))
                    foreach (var ip in adapter.GetIPProperties().UnicastAddresses)
                        if (ip.Address.AddressFamily == AddressFamily.InterNetwork && ip.Address.GetAddressBytes()[0] != 169)
                            return ip.Address.ToString();
            }
            catch (NetworkInformationException) { }
            return "127.0.0.1";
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
            if (advertisement != null && now >= nextBeacon)
            {
                nextBeacon = now + 1f;
                try
                {
                    if (sender == null)
                    {
                        sender = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true, Ttl = 1 };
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
                    byte[] packet = Encoding.UTF8.GetBytes(Prefix + JsonUtility.ToJson(advertisement));
                    foreach (var ip in destinations)
                        try { sender.Send(packet, packet.Length, new IPEndPoint(ip, BeaconPort)); } catch (SocketException) { }
                }
                catch (SocketException) { }
                catch (NetworkInformationException) { }
            }
            if (receiver != null)
            {
                try
                {
                    for (int i = 0; i < 24 && receiver.Available > 0; i++)
                    {
                        IPEndPoint origin = null;
                        byte[] data = receiver.Receive(ref origin);
                        if (data.Length > 768) continue;
                        string json = Encoding.UTF8.GetString(data);
                        if (!json.StartsWith(Prefix, StringComparison.Ordinal)) continue;
                        LanRoom room;
                        try { room = JsonUtility.FromJson<LanRoom>(json.Substring(Prefix.Length)); }
                        catch (ArgumentException) { continue; }
                        if (room == null || room.port == 0 || string.IsNullOrEmpty(room.name) || room.name.Length > 40) continue;
                        room.address = origin.Address.ToString();
                        rooms[room.address + ":" + room.port] = (room, now);
                    }
                }
                catch (SocketException) { }
            }
            if (rooms.Count > 0)
                foreach (var key in rooms.Where(r => now - r.Value.seen > 4).Select(r => r.Key).ToArray()) rooms.Remove(key);
        }

        public void Dispose() { StopBrowsing(); sender?.Close(); sender = null; }
    }
}
