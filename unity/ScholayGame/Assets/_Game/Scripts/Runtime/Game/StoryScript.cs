using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The story as written in planning/剧情脚本.md, exported by planning/export_story.py to Resources/Story.scholaystory
    /// (StoryScriptImporter). Scenes keep the script's ids: "1-0" opening, "1-C3" chapter card, "1-T2" interlude room,
    /// "2-F" playthrough final, "3-H" hidden fight, "3-E" ending. Change the words in the Markdown, never here.
    public sealed class StoryScript : ScriptableObject
    {
        public int version;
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
    }

    [Serializable]
    public sealed class StoryScene
    {
        public string id = "", title = "", setting = "";
        public StorySegment[] segments = Array.Empty<StorySegment>();

        /// The name after the label: "第 1 章通关卡片：名册" -> "名册".
        public string ShortTitle
        {
            get { int i = title.LastIndexOf('：'); return i >= 0 ? title.Substring(i + 1) : title; }
        }

        public bool Has(string key)
        {
            foreach (var s in segments) if (s.key == key) return true;
            return false;
        }
    }

    [Serializable]
    public sealed class StorySegment
    {
        public string key = "", form = "", trigger = "";   // key: "" pre phase post wake door finish; form: card room fight
        public StoryShot[] shots = Array.Empty<StoryShot>();
        public bool IsCard => form == "card";
    }

    [Serializable]
    public sealed class StoryShot
    {
        public string panel = "", desc = "";               // panel: story-<scene>-<n> on card shots
        public StoryLine[] lines = Array.Empty<StoryLine>();
    }

    [Serializable]
    public sealed class StoryLine
    {
        public string kind = "", speaker = "", name = "", text = "", note = "", cond = "";
        public bool IsStage => kind == "stage";            // a 演出 line: a direction, drawn muted and without a speaker
        public bool IsNarration => IsStage || speaker == "narrator";
    }

    [Serializable]
    public sealed class StoryAchievement
    {
        public string id = "", title = "", image = "", art = "", text = "", scene = "";
    }

    /// One screen of the story: a card page (panel and up to three lines) or one line in the dialogue box.
    /// Its Key names it on both ends of a LAN game: guests rebuild the same page from their own copy of the script.
    public sealed class StoryPage
    {
        public const int CardLines = 3;

        public string sceneId = "";
        public int segment, shot;
        public int[] lines = Array.Empty<int>();
        public string achievement;   // an achievement card instead of a script page

        public StoryScene Scene => StoryScript.Main ? StoryScript.Main.Scene(sceneId) : null;
        public StorySegment Segment { get { var s = Scene; return s != null && segment < s.segments.Length ? s.segments[segment] : null; } }
        public StoryShot Shot { get { var s = Segment; return s != null && shot < s.shots.Length ? s.shots[shot] : null; } }
        public bool IsCard => achievement != null || (Segment?.IsCard ?? true);

        public IEnumerable<StoryLine> Lines()
        {
            var s = Shot;
            if (s == null) yield break;
            foreach (int i in lines) if (i >= 0 && i < s.lines.Length) yield return s.lines[i];
        }

        public string Key => achievement != null ? "@" + achievement : $"{sceneId}|{segment}|{shot}|{string.Join(",", lines)}";

        public static StoryPage FromKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key[0] == '@') return new StoryPage { achievement = key.Substring(1) };
            var parts = key.Split('|');
            if (parts.Length != 4 || !int.TryParse(parts[1], out int seg) || !int.TryParse(parts[2], out int shot)) return null;
            var lines = new List<int>();
            foreach (var p in parts[3].Split(',')) if (int.TryParse(p, out int i)) lines.Add(i);
            return new StoryPage { sceneId = parts[0], segment = seg, shot = shot, lines = lines.ToArray() };
        }

        /// The pages of one segment of a scene ("" = the scene's only or first unnamed segment), in reading order.
        /// Cards show up to three lines per page over the shot's panel (a shot without lines still shows its panel);
        /// rooms and fights put one line at a time in the dialogue box. `include` drops conditional lines (the door joiners).
        public static List<StoryPage> Build(string sceneId, string key, Func<StoryLine, bool> include = null)
        {
            var pages = new List<StoryPage>();
            var scene = StoryScript.Main ? StoryScript.Main.Scene(sceneId) : null;
            if (scene == null) return pages;
            for (int g = 0; g < scene.segments.Length; g++)
            {
                var segment = scene.segments[g];
                if (segment.key != key) continue;
                for (int s = 0; s < segment.shots.Length; s++)
                {
                    var shown = new List<int>();
                    var lines = segment.shots[s].lines;
                    for (int i = 0; i < lines.Length; i++)
                        if (include == null || string.IsNullOrEmpty(lines[i].cond) || include(lines[i])) shown.Add(i);
                    if (segment.IsCard)
                    {
                        if (shown.Count == 0) pages.Add(new StoryPage { sceneId = sceneId, segment = g, shot = s });
                        for (int i = 0; i < shown.Count; i += CardLines)
                            pages.Add(new StoryPage { sceneId = sceneId, segment = g, shot = s,
                                lines = shown.GetRange(i, Mathf.Min(CardLines, shown.Count - i)).ToArray() });
                    }
                    else foreach (int i in shown)
                        pages.Add(new StoryPage { sceneId = sceneId, segment = g, shot = s, lines = new[] { i } });
                }
            }
            return pages;
        }

        /// The small label over a card's title.
        public string Kicker
        {
            get
            {
                if (achievement != null) return "成就卡";
                var parts = sceneId.Split('-');
                if (parts.Length != 2 || !int.TryParse(parts[0], out int p)) return "";
                string run = p >= 1 && p <= 3 ? $"{"一二三"[p - 1]}周目" : "";
                string kind = parts[1];
                if (kind == "0") return run + " · 开场";
                if (kind.StartsWith("C")) return $"知晓新的事 · {run} · 第 {kind.Substring(1)} 章";
                if (kind == "F") return run + " · 终战";
                if (kind == "H") return "隐藏战";
                if (kind == "E") return "结局";
                return run;
            }
        }
    }
}
