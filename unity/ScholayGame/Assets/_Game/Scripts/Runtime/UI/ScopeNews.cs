using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The 示波器's messages on this machine: broadcasts, story messages, clues and the co-op talk. 主创 12-18: they run on a
    /// dot strip on the device's bottom side, never on its screen, as dot script nobody can read; a story message gets a
    /// close-up with a translating subtitle (自动弹出 the first time its room is entered, otherwise the lamp blinks and M
    /// shows it); the others only flash by on the strip.
    internal static class ScopeNews
    {
        internal enum Kind { Broadcast, Story, Clue, Talk }

        internal readonly struct Item
        {
            internal readonly Kind kind;
            internal readonly string text;
            internal readonly float at;     // Time.unscaledTime it came in
            internal Item(Kind kind, string text, float at) { this.kind = kind; this.text = text; this.at = at; }
            /// The dot script's pattern: the same words always look the same, on every machine.
            internal uint Seed
            {
                get
                {
                    uint h = 2166136261u;
                    foreach (char c in text) h = (h ^ c) * 16777619u;
                    return h == 0 ? 1u : h;
                }
            }
            /// How many dot glyphs the line has: about one a character, at least four.
            internal int Glyphs => Mathf.Clamp(text.Length + 2, 4, 40);
        }

        internal const int Kept = 8;
        static readonly List<Item> items = new();
        static readonly HashSet<string> once = new();
        static readonly Dictionary<string, float> lastSaid = new();

        internal static IReadOnlyList<Item> Items => items;
        /// Changes with every message, so a screen knows to redraw its strip.
        internal static int Version { get; private set; }
        /// When the newest message came in (the receive lamp lights, the strip flashes); far in the past if none.
        internal static float NewestAt => items.Count > 0 ? items[items.Count - 1].at : -999f;

        internal static void Post(Kind kind, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            var item = new Item(kind, text, Time.unscaledTime);
            items.Add(item);
            if (items.Count > Kept) items.RemoveAt(0);
            Version++;
            if (kind == Kind.Story) { StoryWaiting = item; StoryOpensItself = false; }
            Debug.Log("[Scope] " + kind + ": " + text);
        }

        /// The story message whose close-up has not been looked at yet (the lamp keeps blinking; M shows it), if any.
        internal static Item? StoryWaiting { get; private set; }
        /// StoryWaiting opens its close-up by itself as soon as nothing is in the way (a story room's first entry).
        internal static bool StoryOpensItself { get; private set; }

        /// A story message for `key` (once per run): its close-up opens by itself if `opensItself`, else waits for M.
        internal static void PostStory(string key, string text, bool opensItself)
        {
            if (!once.Add(key)) return;
            Post(Kind.Story, text);
            StoryOpensItself = opensItself && StoryWaiting != null;
        }

        /// The close-up of StoryWaiting has been opened.
        internal static void StoryShown() { StoryWaiting = null; StoryOpensItself = false; }

        /// Post once for `key` (a chapter's broadcast, a story room's message) however often its room is loaded.
        internal static void PostOnce(string key, Kind kind, string text)
        {
            if (once.Add(key)) Post(kind, text);
        }

        /// Post unless the same words came in less than `seconds` ago (someone stepping in and out of a door).
        internal static void PostQuiet(Kind kind, string text, float seconds)
        {
            float now = Time.unscaledTime;
            if (lastSaid.TryGetValue(text, out float at) && now - at < seconds) return;
            lastSaid[text] = now;
            Post(kind, text);
        }

        /// A new run or a new session: the log starts empty.
        internal static void Clear()
        {
            items.Clear(); once.Clear(); lastSaid.Clear();
            StoryShown();
            Version++;
        }
    }
}
