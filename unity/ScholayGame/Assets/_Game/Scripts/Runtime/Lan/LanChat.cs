using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// One thing a player typed. `id` is made on the speaker's machine and is the same on every machine.
    [Serializable]
    public sealed class LanChatLine
    {
        public string id, name, playerId, text;
        public int seat, character = -1;
        /// Unix milliseconds on the speaker's (own line) or the host's clock (somebody else's).
        public long when;
        public bool inGame;
        /// Said on this machine.
        [NonSerialized] public bool mine;
        /// Mine, and the host has not sent it round yet; `Unsent` once that takes too long.
        [NonSerialized] public bool pending;
        /// It is in this machine's 游玩记录.
        [NonSerialized] public bool noted;
        [NonSerialized] internal float saidAt, askedAt, seen;
        internal bool Unsent => pending && (!LanSession.Active || LanSession.Rejoining || LanSession.Quiet > 2f || Time.realtimeSinceStartup - saidAt > 3f);
    }

    /// 打字聊天 (主创 2026-12-25): what the players type, solo too (a note to oneself). Only a player's own words go through here,
    /// never a message of the game's. The host hears a guest's line, puts the seat's name to it and sends it to everybody;
    /// a guest asks again until its line has come back, so one typed while the connection was broken goes out afterwards.
    public static class LanChat
    {
        public const int Longest = 100;
        const int Kept = 100, SentBack = 30;

        /// Once for every line on every machine, when it is said there or first arrives. Same `id` everywhere; `mine` on the speaker's.
        public static event Action<LanChatLine> Said;

        static readonly List<LanChatLine> lines = new();
        internal static IReadOnlyList<LanChatLine> Lines => lines;
        /// Goes up with every change the page has to draw.
        internal static int Version { get; private set; }

        [Serializable] sealed class Pack { public List<LanChatLine> lines = new(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear0() { lines.Clear(); Said = null; Version = 0; }

        /// Another room, or a run of one's own: the old talk goes. Not on coming back to the same room.
        internal static void Clear() { lines.Clear(); Version++; }

        /// One line, no control characters, no pictures the font has no drawing for, at most Longest characters.
        internal static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var b = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                char k = c is '\n' or '\r' or '\t' ? ' ' : c;
                if (Drawable(k)) b.Append(k);
                if (b.Length == Longest) break;
            }
            return b.ToString().Trim();
        }

        internal static bool Drawable(char c)
        {
            if (char.IsControl(c) || char.IsSurrogate(c) || c is >= '\uE000' and <= '\uF8FF' or '\uFFFD' or '\uFFFF' or >= '\u200B' and <= '\u200F' or >= '\uFE00' and <= '\uFE0F') return false;
            var font = UiSkin.UiFont;
            return !font || font.HasCharacter(c);
        }

        internal static void Say(string typed, string soloName, int soloHero)
        {
            string text = Clean(typed);
            if (text.Length == 0) return;
            bool room = LanSession.Active;
            var slot = room ? LanSession.Slots.FirstOrDefault(s => s.seat == LanSession.LocalSeat) : null;
            var line = new LanChatLine
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 12), text = text, when = Now, inGame = !room || LanSession.InGame,
                name = slot?.name ?? soloName, playerId = LanSession.LocalPlayerId, seat = slot?.seat ?? 0, character = slot?.character ?? soloHero,
                mine = true, pending = room && !LanSession.IsHost, saidAt = Time.realtimeSinceStartup,
            };
            Add(line);
            if (room && LanSession.IsHost) LanSession.ChatToAll(JsonUtility.ToJson(line));
            else Tick();
        }

        static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// A guest asks the host to pass its lines on, again every two seconds until they come back.
        internal static void Tick()
        {
            if (!LanSession.Active || LanSession.IsHost || LanSession.Rejoining) return;
            float now = Time.realtimeSinceStartup;
            foreach (var line in lines)
            {
                if (!line.pending || line.askedAt > 0f && now - line.askedAt < 2f) continue;
                line.askedAt = now;
                LanSession.ChatToHost(JsonUtility.ToJson(line));
                return;   // in the order they were said, one at a time
            }
        }

        /// The host heard a guest. The name, the hero and the seat are the host's own word for it. Returns what goes round, or null.
        internal static string HostHears(LanSlot from, string json, out bool again)
        {
            again = false;
            var line = Read(json);
            if (line == null) return null;
            var known = lines.Find(l => l.id == line.id);
            if (known != null) { again = known.playerId == from.playerId; return again ? JsonUtility.ToJson(known) : null; }
            line.text = Clean(line.text);
            if (line.text.Length == 0) return null;
            line.name = from.name; line.playerId = from.playerId; line.seat = from.seat; line.character = from.character;
            line.when = Now; line.inGame = LanSession.InGame;
            Add(line);
            return JsonUtility.ToJson(line);
        }

        /// A guest hears from the host: somebody's line, or its own come back.
        internal static void GuestHears(string json)
        {
            var line = Read(json);
            if (line != null) Take(line);
        }

        /// What the host still has, for one who just came (back) in.
        internal static string Recent()
        {
            var pack = new Pack();
            pack.lines.AddRange(lines.Skip(Math.Max(0, lines.Count - SentBack)));
            return pack.lines.Count == 0 ? null : JsonUtility.ToJson(pack);
        }

        internal static void TakeRecent(string json)
        {
            Pack pack = null;
            try { pack = JsonUtility.FromJson<Pack>(json); } catch (ArgumentException) { }
            if (pack?.lines == null) return;
            foreach (var line in pack.lines.Take(SentBack)) if (Valid(line)) Take(line);
        }

        static void Take(LanChatLine line)
        {
            var known = lines.Find(l => l.id == line.id);
            if (known != null)
            {
                if (!known.pending) return;
                known.pending = false; known.name = line.name; known.seat = line.seat; known.character = line.character;
                Version++;
                return;
            }
            line.text = Clean(line.text);
            line.mine = line.playerId == LanSession.LocalPlayerId;   // said before this game was closed and opened again
            if (line.text.Length > 0) Add(line);
        }

        static LanChatLine Read(string json)
        {
            try { var line = JsonUtility.FromJson<LanChatLine>(json); return Valid(line) ? line : null; }
            catch (ArgumentException) { return null; }
        }
        static bool Valid(LanChatLine line) => line != null && !string.IsNullOrEmpty(line.id) && line.id.Length <= 32 && line.text != null && line.text.Length <= Longest
            && (line.name == null || line.name.Length <= 40);

        static void Add(LanChatLine line)
        {
            line.name = string.IsNullOrEmpty(line.name) ? "玩家" : line.name;
            lines.Add(line);
            if (lines.Count > Kept) lines.RemoveAt(0);
            Version++;
            Debug.Log($"[CHAT] {DateTime.Now:HH:mm:ss} seat {line.seat + 1} {line.name}: {line.text}");
            Said?.Invoke(line);
        }
    }

    public sealed partial class LanSession
    {
        readonly Dictionary<ulong, List<float>> chatAsked = new();

        internal static void ChatToHost(string json) { if (Active && !IsHost && !Rejoining) self.Wire(NetworkManagerHost, "!say", json, true); }
        internal static void ChatToAll(string json)
        {
            if (!Active || !IsHost) return;
            foreach (var peer in peers.Keys.ToArray()) if (peer != NetworkManagerHost) self.Wire(peer, "!line", json, true);
        }
        const ulong NetworkManagerHost = Unity.Netcode.NetworkManager.ServerClientId;

        void ChatFrom(ulong peer, LanSlot sender, string json)
        {
            // six in four seconds: more than anybody types; the rest are asked for again by the guest itself
            if (!chatAsked.TryGetValue(peer, out var times)) chatAsked[peer] = times = new List<float>();
            float now = Time.realtimeSinceStartup;
            times.RemoveAll(t => now - t > 4f);
            if (times.Count >= 6) return;
            times.Add(now);
            string line = LanChat.HostHears(sender, json, out bool again);
            if (line == null) return;
            if (again) Wire(peer, "!line", line, true); else ChatToAll(line);
        }

        void SendChatSoFar(ulong peer) { if (LanChat.Recent() is { } json) Wire(peer, "!lines", json, true); }
    }
}
