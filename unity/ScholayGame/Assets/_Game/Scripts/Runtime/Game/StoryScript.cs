using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The story as written on the design desk's 剧本页 (planning/design/script.json), exported by planning/export_story.py to
    /// Resources/Story.scholaystory (StoryScriptImporter). Every scene is a list of rows, acted out in the game's own rooms
    /// by the game's own characters (StoryTheatre). Scenes keep the script's ids: "1-0" the opening in camp, "1-3" after
    /// chapter 3's boss, "2-F-1" before a final, "3-E" the ending. Change the words on the script page, never here.
    public sealed class StoryScript : ScriptableObject
    {
        public int version;
        public StoryPerson[] people = Array.Empty<StoryPerson>();
        public StoryScene[] scenes = Array.Empty<StoryScene>();
        public StoryAchievement[] achievements = Array.Empty<StoryAchievement>();
        /// What the meerkats say in camp (random pick): sounds only, they do not speak.
        public string[] chatter = Array.Empty<string>();

        static StoryScript main;
        public static StoryScript Main => main ? main : (main = Resources.Load<StoryScript>("Story"));

        public StoryScene Scene(string id)
        {
            foreach (var s in scenes) if (s.id == id) return s;
            return null;
        }

        public StoryAchievement Achievement(string id)
        {
            foreach (var a in achievements) if (a.id == id) return a;
            return null;
        }

        public string NameOf(string person)
        {
            foreach (var p in people) if (p.id == person) return p.name;
            return "";
        }

        public bool IsPerson(string id)
        {
            foreach (var p in people) if (p.id == id) return true;
            return false;
        }
    }

    [Serializable]
    public sealed class StoryPerson { public string id = "", name = ""; }

    [Serializable]
    public sealed class StoryScene
    {
        public string id = "", name = "", enter = "", leave = "", filter = "", achievement = "";
        public int run;
        public bool walk;                      // 边走边说: the players keep walking, words over the heads (StoryStroll)
        public string[] late = Array.Empty<string>();   // people who are not there until their first row
        public StoryPlace[] places = Array.Empty<StoryPlace>();
        public StoryRow[] rows = Array.Empty<StoryRow>();

        [NonSerialized] int[] beats;
        /// The rows that start a beat: what is `together` runs with the row before it, and what takes no time (a sound, a
        /// look, a filter) runs with the row after it. A row that waits for a hero to come by (`near`) starts one of its own.
        internal int[] Beats
        {
            get
            {
                if (beats != null) return beats;
                var starts = new List<int>();
                bool open = false;
                for (int i = 0; i < rows.Length; i++)
                {
                    if (!string.IsNullOrEmpty(rows[i].near) || !open && !(i > 0 && rows[i].together)) starts.Add(i);
                    open = rows[i].Instant;
                }
                return beats = starts.ToArray();
            }
        }
        /// The row after the last one of the beat that starts at `row`.
        internal int BeatEnd(int row)
        {
            foreach (int b in Beats) if (b > row) return b;
            return rows.Length;
        }
        internal int RowsOf(string type)
        {
            int n = 0;
            foreach (var r in rows) if (r.type == type) n++;
            return n;
        }
    }

    [Serializable]
    public sealed class StoryPlace { public string name = "", room = ""; public StorySpot[] spots = Array.Empty<StorySpot>(); }

    /// Where something stands: x in hundredths of the room from its left end, y of its height from the top (-1: not given).
    [Serializable]
    public sealed class StorySpot { public string what = ""; public float x, y = -1f; public int count = 1; }

    [Serializable]
    public sealed class StoryRow
    {
        public string type = "";               // shot act line filter sound news wait
        public string[] who = Array.Empty<string>();
        public string what = "";               // shot: cut pan push black player; act: the motion; filter; sounds, "*" = goes on
        public string target = "", place = "", near = "", text = "", face = "";
        public float seconds;
        public bool together;

        internal string Who => who.Length > 0 ? who[0] : "";
        /// Nothing to wait for before the next row.
        internal bool Instant => type is "sound" or "filter" && seconds <= 0f || type == "shot" && what is "cut" or "player" ||
            type == "act" && what is "stand" or "face" or "aim";
        /// It stays until the players go on.
        internal bool Read => type == "line" || type == "news" && text.Length > 0;
    }

    [Serializable]
    public sealed class StoryAchievement
    {
        public string id = "", title = "", image = "", art = "", text = "", scene = "";
    }
}
