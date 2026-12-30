using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ScholayGame
{
    /// Hands the records to the office server after a run, at the next start, and when a phone is put away or taken out again. It calls into the network, as the co-op lobby
    /// does, and asks the address in Resources/RecordsServer.txt too (the Wi-Fi is another network, a call does not cross); the
    /// server that answers gets them, so a server that moved is still found. Nobody answers at home: they stay here for the next
    /// time. "-recordsServer host:port", or a file records-server.txt with that line in the save directory, goes before all that.
    /// Nothing here waits on the game's own thread.
    internal static class RecordSender
    {
        const int CallPort = 47781; // UDP
        const string Call = "SCHOLAY-RECORDS/1 ?", Answer = "SCHOLAY-RECORDS/1 ";
        const float Again = 600f;                            // a long session tries now and then

        static float next = float.PositiveInfinity;
        static volatile bool working;
        static HttpClient http;

        /// Tests play thousands of rooms nobody played: only a real player's records go out by themselves.
        static bool Allowed => GameSettings.PlayRecords && (Named != null || !Application.isBatchMode && !Application.isEditor && !Tested);
        static bool? tested;
        /// A script plays, in a window of its own (scripts/lan_playtest.py --windows, the release smoke test, -growth-ui-test and its like).
        internal static bool Tested => tested ??= Array.Exists(LaunchArgs.Get(),
            a => a.StartsWith("-lanTest", StringComparison.Ordinal) || a.StartsWith("-release-smoke", StringComparison.Ordinal) || a.StartsWith("-touch-check", StringComparison.Ordinal) || a.StartsWith("-touch-film", StringComparison.Ordinal) || a.StartsWith("-", StringComparison.Ordinal) && a.EndsWith("test", StringComparison.Ordinal));
        static string named; static bool looked;
        static string Named
        {
            get
            {
                if (looked) return named;
                looked = true;
                named = LanProgress.CommandValue("-recordsServer");
                string file = Path.Combine(LanProgress.DataPath, "records-server.txt");
                try { if (named == null && File.Exists(file)) named = File.ReadAllText(file).Trim(); } catch (Exception) { }
                if (string.IsNullOrEmpty(named)) named = null;
                return named;
            }
        }

        internal static void Soon(float seconds = 1f) => next = Time.unscaledTime + seconds;

        /// The game is about to stand still: no frame comes any more that would call Tick.
        internal static void Now() { Soon(0f); Tick(); }

        internal static void Tick()
        {
            if (working || Time.unscaledTime < next) return;
            next = Time.unscaledTime + Again;
            if (!Allowed) return;
            string server = Named, known = (Resources.Load<TextAsset>("RecordsServer")?.text ?? "").Trim();
            _ = RecordFile.Folder;   // the save directory is read on the game's thread
            working = true;
            Task.Run(() => { try { Send(server, known); } catch (Exception) { } finally { working = false; } });
        }

        static void Send(string server, string known)
        {
            RecordFile.Settle(2000);
            var files = RecordFile.Files(prune: true).FindAll(f => Sent(f) < f.Length);
            if (files.Count == 0) return;
            server ??= Find(known);
            if (server == null) return;
            http ??= new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) };
            foreach (var f in files)
            {
                byte[] body;
                using (var read = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                { body = new byte[read.Length]; int got = 0, n; while (got < body.Length && (n = read.Read(body, got, body.Length - got)) > 0) got += n; }
                using var reply = http.PutAsync($"http://{server}/records/{f.Name}", new ByteArrayContent(body)).GetAwaiter().GetResult();
                // refused for good (too big, not a record): not again and again
                if (reply.IsSuccessStatusCode || reply.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge)
                    File.WriteAllText(f.FullName + ".sent", body.Length.ToString());
                else return;
            }
        }

        static long Sent(FileInfo f)
        {
            try { return File.Exists(f.FullName + ".sent") && long.TryParse(File.ReadAllText(f.FullName + ".sent"), out long n) ? n : -1; }
            catch (Exception) { return -1; }
        }

        /// Calls out of every network card and asks the known address; the first answer from a private address is the server.
        internal static string Find(string known)
        {
            var to = new List<(IPAddress from, IPAddress to)>();
            if (IPAddress.TryParse(known, out var there)) to.Add((IPAddress.Any, there));
            foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var a in card.GetIPProperties().UnicastAddresses)
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork && Private(a.Address)) to.Add((a.Address, Wide(a)));
            }
            var call = Encoding.ASCII.GetBytes(Call);
            foreach (var way in to)
                try
                {
                    using var udp = new UdpClient(new IPEndPoint(way.from, 0)) { EnableBroadcast = true };
                    udp.Client.ReceiveTimeout = 800;
                    udp.Send(call, call.Length, new IPEndPoint(way.to, CallPort));
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    string said = Encoding.ASCII.GetString(udp.Receive(ref from));
                    if (said.StartsWith(Answer) && int.TryParse(said.Substring(Answer.Length), out int port) && port > 0 && port < 65536 && Private(from.Address))
                        return from.Address + ":" + port;
                }
                catch (Exception) { }   // nobody there, or this card does not send
            return null;
        }

        static IPAddress Wide(UnicastIPAddressInformation a)
        {
            var ip = a.Address.GetAddressBytes();
            byte[] mask = null;
            try { mask = a.IPv4Mask?.GetAddressBytes(); } catch (Exception) { }
            if (mask == null || mask.Length != 4 || mask[0] == 0) mask = new byte[] { 255, 255, 255, 0 };
            for (int i = 0; i < 4; i++) ip[i] |= (byte)~mask[i];
            return new IPAddress(ip);
        }

        static bool Private(IPAddress ip)
        {
            var b = ip.GetAddressBytes();
            return b.Length == 4 && (b[0] == 10 || b[0] == 127 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32);
        }
    }
}
