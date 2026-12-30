using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The version line players see and the 更新内容 notes. BuildGame stamps the build number, day and commit into
    /// Resources/BuildStamp.txt for the duration of a build; the editor has no stamp and says 开发中.
    public static class BuildInfo
    {
        public const string StampAsset = "Assets/_Game/Resources/BuildStamp.txt";
        static string[] stamp;

        static string Field(int i)
        {
            stamp ??= (Resources.Load<TextAsset>("BuildStamp")?.text ?? "").Split('\n');
            return i < stamp.Length ? stamp[i].Trim() : "";
        }

        /// The CI run number, "local" for a build on a desk machine, or empty in the editor.
        public static string Number => Field(0);
        public static string Day => Field(1);
        public static string Commit => Field(2);
        /// When the commit was made (Unix seconds): the same for every platform, and higher in a later package of the same version.
        /// Only the update check reads it (GameUpdate); players never see it. 0: unknown.
        internal static long Order => long.TryParse(Field(3), out long n) ? n : 0;

        /// 例：「0.1.0 · 第 12 次构建 · 12-04」
        public static string Line
        {
            get
            {
                if (Number == "") return $"{Application.version} · 开发中";
                string build = Number == "local" ? "本地构建" : $"第 {Number} 次构建";
                return $"{Application.version} · {build} · {Day}";
            }
        }

        /// Resources/Changelog.txt split at its "## " headings, newest first; lines starting with // are notes for us.
        public static List<(string heading, string body)> Changelog()
        {
            var sections = new List<(string, string)>();
            string text = Resources.Load<TextAsset>("Changelog")?.text ?? "";
            string heading = null;
            var body = new System.Text.StringBuilder();
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.StartsWith("//")) continue;
                if (line.StartsWith("## "))
                {
                    if (heading != null) sections.Add((heading, body.ToString().Trim()));
                    heading = line.Substring(3).Trim();
                    body.Clear();
                }
                else if (heading != null) body.AppendLine(line);
            }
            if (heading != null) sections.Add((heading, body.ToString().Trim()));
            return sections;
        }
    }
}
