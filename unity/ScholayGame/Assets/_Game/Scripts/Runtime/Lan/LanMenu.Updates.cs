using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 更新内容：Resources/Changelog.txt, newest heading first. The notes are broken into lines here, because Unity's own
    /// wrapping only breaks at spaces and strands a "J" or a "1–3" inside a Chinese sentence on a line of its own, and
    /// cut into pages of whole entries that fit the panel, so nothing is clipped. 上一页 / 下一页 turn the pages and run
    /// on into the neighbouring heading; 较新 / 更早 jump a whole heading. At either end the buttons stay, greyed.
    public sealed partial class LanMenu
    {
        const float UpdatesTop = 188, UpdatesWidth = 520, UpdatesHeight = 294, UpdatesIndent = 20, UpdatesGap = 7, UpdatesSpacing = 1.15f;
        const int UpdatesSize = 18;
        // closing marks never start a line, opening ones never end it
        const string NoLineStart = "，。、；：！？）」』】》〉”’…—·％%)]},.;:!?";
        const string NoLineEnd = "（「『【《〈“‘([{";
        int updatesPage;   // the page within the heading listPage points at; int.MaxValue = its last page
        float updatesScale;   // the canvas scale the lines on screen were broken at (Update redraws when it changes)

        struct UpdateEntry { public string text; public float height; public bool bullet, indent; }

        void Updates()
        {
            var sections = BuildInfo.Changelog();
            updatesScale = canvas.scaleFactor;
            string build = BuildInfo.Commit == "" ? BuildInfo.Line : $"{BuildInfo.Line} · {BuildInfo.Commit}";
            Label(panel, "当前版本  " + build, 16, Muted, 34, 112, 520, 30);
            if (sections.Count == 0)
            {
                Label(panel, "暂无记录。", 19, Cream, 34, 150, 520, 40);
                Button("返回", 34, 492, 95, () => Show(Page.Home));
                return;
            }
            listPage = Mathf.Clamp(listPage, 0, sections.Count - 1);
            var (heading, body) = sections[listPage];
            var pages = UpdatePages(body);
            updatesPage = Mathf.Clamp(updatesPage, 0, pages.Count - 1);
            Label(panel, heading, 22, Gold, 34, 148, 400, 34, true);
            if (pages.Count > 1)
                Label(panel, $"{updatesPage + 1} / {pages.Count}", 16, Muted, 434, 150, 120, 30).alignment = TextAnchor.MiddleRight;
            float y = UpdatesTop;
            foreach (var entry in pages[updatesPage])
            {
                float indent = entry.indent ? UpdatesIndent : 0;
                if (entry.bullet) Label(panel, "•", UpdatesSize, Gold, 34, y, UpdatesIndent, UpdatesSize * 1.4f).alignment = TextAnchor.UpperLeft;
                var text = Label(panel, entry.text, UpdatesSize, Cream, 34 + indent, y, UpdatesWidth - indent, entry.height);
                text.name = "Entry";
                UpdatesStyle(text);
                y += entry.height + UpdatesGap;
            }
            bool first = listPage == 0, last = listPage == sections.Count - 1;
            Button("返回", 34, 492, 95, () => Show(Page.Home));
            // The four page buttons keep their places; one with nowhere to go is greyed. The keyboard focus stays on a
            // button that has just greyed itself (RestoreFocus), so a press too many does nothing. A button that
            // vanished handed the focus to 返回, and the next press left the page.
            Button("上一页", 140, 492, 95, () =>
            {
                if (updatesPage > 0) updatesPage--; else { listPage--; updatesPage = int.MaxValue; }
                Draw();
            }, enabled: updatesPage > 0 || !first);
            Button("下一页", 246, 492, 95, () =>
            {
                if (updatesPage < pages.Count - 1) updatesPage++; else { listPage++; updatesPage = 0; }
                Draw();
            }, enabled: updatesPage < pages.Count - 1 || !last);
            Button("较新", 353, 492, 95, () => { listPage--; updatesPage = 0; Draw(); }, enabled: !first);
            Button("更早", 459, 492, 95, () => { listPage++; updatesPage = 0; Draw(); }, enabled: !last);
        }

        static void UpdatesStyle(Text text)
        {
            text.alignment = TextAnchor.UpperLeft;
            text.lineSpacing = UpdatesSpacing;
            // the lines are already broken (Wrap): Unity must neither wrap them again nor drop one that is a pixel over
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
        }

        /// One heading's notes as pages of entries. An entry stays whole unless it is taller than a page by itself.
        List<List<UpdateEntry>> UpdatePages(string body)
        {
            var scratch = Label(panel, "", UpdatesSize, Cream, 0, 0, UpdatesWidth, 10);
            UpdatesStyle(scratch);
            float Height(List<string> lines, int from, int count)
            {
                scratch.text = string.Join("\n", lines.GetRange(from, count));
                float measured = scratch.preferredHeight;
                // a run without a graphics device has no glyph metrics: count lines instead
                return measured > 1 ? Mathf.Ceil(measured) : count * Mathf.Ceil(UpdatesSize * 1.4f);
            }
            var pages = new List<List<UpdateEntry>> { new List<UpdateEntry>() };
            float used = 0;
            void Place(List<string> lines, int from, int count, bool bullet, bool indent)
            {
                float height = Height(lines, from, count);
                var page = pages[pages.Count - 1];
                if (page.Count > 0 && used + UpdatesGap + height > UpdatesHeight) { pages.Add(page = new List<UpdateEntry>()); used = 0; }
                used += (page.Count > 0 ? UpdatesGap : 0) + height;
                page.Add(new UpdateEntry { text = string.Join("\n", lines.GetRange(from, count)), height = height, bullet = bullet, indent = indent });
            }
            foreach (var raw in body.Split('\n'))
            {
                string line = raw.Trim();
                if (line == "") continue;
                bool bullet = line.StartsWith("- ");
                var lines = Wrap(bullet ? line.Substring(2).Trim() : line, UpdatesWidth - (bullet ? UpdatesIndent : 0), UpdatesSize);
                if (Height(lines, 0, lines.Count) <= UpdatesHeight) { Place(lines, 0, lines.Count, bullet, bullet); continue; }
                // taller than a page: as many lines a page as fit
                int perPage = Mathf.Max(1, Mathf.FloorToInt(UpdatesHeight / (Height(lines, 0, lines.Count) / lines.Count)));
                for (int from = 0; from < lines.Count; from += perPage)
                    Place(lines, from, Mathf.Min(perPage, lines.Count - from), bullet && from == 0, bullet);
            }
            scratch.gameObject.SetActive(false);
            Destroy(scratch.gameObject);
            return pages;
        }

        /// Breaks a paragraph into lines no wider than `width` at the menu font's `size`: between any two Chinese
        /// characters, never inside a run of Latin letters and digits ("K+L", "1–3", "0.2.0", "12:30"), with closing
        /// marks kept off the start of a line (one may hang past the edge) and opening marks off the end. Only a word
        /// wider than a whole line (a URL) is cut, where the line fills up.
        internal List<string> Wrap(string paragraph, float width, int size)
        {
            // Text lays dynamic glyphs out at the canvas's pixel size and scales the result back: measure the same way.
            float scale = canvas ? Mathf.Max(canvas.scaleFactor, .01f) : 1;
            int pixels = Mathf.Max(1, Mathf.RoundToInt(size * scale));
            if (font.dynamic) font.RequestCharactersInTexture(paragraph, pixels, FontStyle.Normal);
            float Advance(string piece)
            {
                float sum = 0;
                foreach (char c in piece)
                    sum += font.dynamic && font.GetCharacterInfo(c, out var info, pixels, FontStyle.Normal) && info.advance > 0
                        ? info.advance / scale : c < 0x2E80 ? size * .55f : size;
                return sum;
            }
            float limit = width - size;   // room for one hanging mark inside the box
            var lines = new List<string>();
            var spaceAfter = new List<bool>();   // the break after this line took a space out of the sentence
            var line = new List<(string text, float width)>();
            float used = 0;
            void Flush()
            {
                var built = new StringBuilder();
                foreach (var piece in line) built.Append(piece.text);
                string text = built.ToString();
                lines.Add(text.TrimEnd(' '));
                spaceAfter.Add(text.EndsWith(" "));
                line.Clear();
                used = 0;
            }
            void SpaceTaken() { if (lines.Count > 0) spaceAfter[lines.Count - 1] = true; }
            IEnumerable<string> Fitting()
            {
                foreach (string piece in Pieces(paragraph))
                {
                    if (piece.Length < 2 || Advance(piece) <= limit) { yield return piece; continue; }
                    int from = 0;
                    float sum = 0;
                    for (int i = 0; i < piece.Length; i++)
                    {
                        float a = Advance(piece.Substring(i, 1));
                        if (i > from && sum + a > limit) { yield return piece.Substring(from, i - from); from = i; sum = 0; }
                        sum += a;
                    }
                    yield return piece.Substring(from);
                }
            }
            foreach (string piece in Fitting())
            {
                bool blank = piece == " ";
                if (blank && line.Count == 0) { SpaceTaken(); continue; }
                float w = Advance(piece);
                bool closing = NoLineStart.IndexOf(piece[0]) >= 0;
                if (line.Count > 0 && !blank && used + w > limit && !(closing && used + w <= limit + size))
                {
                    // Take down with the new piece what may not end the line, and what a closing mark may not start one without.
                    var carried = new List<(string text, float width)>();
                    bool needsCompany = closing, dropped = false;
                    while (line.Count > 1)
                    {
                        var tail = line[line.Count - 1];
                        bool space = tail.text == " ";
                        bool opening = !space && NoLineEnd.IndexOf(tail.text[tail.text.Length - 1]) >= 0;
                        if (!space && !opening && !needsCompany) break;
                        line.RemoveAt(line.Count - 1);
                        used -= tail.width;
                        if (space) { if (carried.Count > 0) carried.Insert(0, tail); else dropped = true; continue; }
                        carried.Insert(0, tail);
                        if (NoLineStart.IndexOf(tail.text[0]) < 0) needsCompany = false;
                    }
                    Flush();
                    if (dropped) SpaceTaken();
                    foreach (var moved in carried)
                    {
                        if (moved.text == " " && line.Count == 0) { SpaceTaken(); continue; }
                        line.Add(moved);
                        used += moved.width;
                    }
                }
                line.Add((piece, w));
                used += w;
            }
            if (line.Count > 0) Flush();
            // No orphan: a last line of one character and its mark takes the character above down with it (and gets back
            // the space the break took, as in 「按 L。」). Half of a surrogate pair stays where it is.
            if (lines.Count > 1 && lines[lines.Count - 1].Length <= 2)
            {
                string above = lines[lines.Count - 2];
                char moved = above[above.Length - 1];
                if (above.Length > 4 && moved >= 0x2E80 && !char.IsSurrogate(moved) && NoLineStart.IndexOf(moved) < 0 && NoLineEnd.IndexOf(moved) < 0
                    && NoLineEnd.IndexOf(above[above.Length - 2]) < 0)
                {
                    lines[lines.Count - 2] = above.Substring(0, above.Length - 1).TrimEnd(' ');
                    lines[lines.Count - 1] = moved + (spaceAfter[lines.Count - 2] ? " " : "") + lines[lines.Count - 1];
                }
            }
            return lines;
        }

        /// A paragraph as its unbreakable pieces: one Chinese character or mark, one space, or a whole Latin word or number.
        static IEnumerable<string> Pieces(string text)
        {
            for (int i = 0; i < text.Length;)
            {
                int start = i;
                if (WordChar(text[i])) while (i < text.Length && (WordChar(text[i]) || InNumber(text, i))) i++;
                else i += char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1;
                yield return text.Substring(start, i - start);
            }
        }

        static bool WordChar(char c) => c < 0x80 ? char.IsLetterOrDigit(c) || "+-./%#'".IndexOf(c) >= 0 : c == '–' || c == '×';

        // a mark between two digits belongs to the number: 1～3, 1~3, 1—3, 12:30, 1,000
        static bool InNumber(string text, int i) => i > 0 && i + 1 < text.Length && "~～—:：,".IndexOf(text[i]) >= 0
            && char.IsDigit(text[i - 1]) && char.IsDigit(text[i + 1]);
    }
}
