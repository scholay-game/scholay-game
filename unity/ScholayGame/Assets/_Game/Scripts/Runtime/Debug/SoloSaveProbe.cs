using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Drives the real lobby through the single-player save pages by pressing its buttons: no save goes straight to the
    /// hero picker; with a save the page shows hero · playthrough · chapter, 继续冒险 preselects the saved hero, 新的冒险
    /// asks again (取消 leaves the file alone), and 清空并重新开始 copies the old file to campaign-replaced-*.json, resets
    /// the run and keeps the achievement cards. Also reads the home page's version line and the 更新内容 page: every
    /// note on a page inside its box, the keyboard focus drawn on every page, the page turned by a keyboard and a gamepad
    /// the Input System takes for real ones, and the line breaking on sentences the notes do not have yet.
    /// Needs an empty -scholayDataPath (the probe writes saves). Started by EditorTools.SoloSavePlaytest.
    public class SoloSaveProbe : MonoBehaviour
    {
        public static bool Requested, Done;
        public static string Report = "";
        readonly StringBuilder log = new StringBuilder();
        int fails;
        LanMenu menu;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested || FindFirstObjectByType<SoloSaveProbe>()) return;
            Done = false;
            new GameObject("SoloSaveProbe").AddComponent<SoloSaveProbe>();
        }

        void Check(bool ok, string what) { if (!ok) fails++; log.AppendLine((ok ? "PASS " : "FAIL ") + what); }

        string Page => typeof(LanMenu).GetField("page", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(menu).ToString();
        T Field<T>(string name) => (T)typeof(LanMenu).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(menu);
        string Texts => string.Join(" | ", menu.GetComponentsInChildren<Text>().Where(t => t.isActiveAndEnabled && t.text != "").Select(t => t.text));

        Button Named(string label) => menu.GetComponentsInChildren<Button>().FirstOrDefault(b => b.gameObject.name == label && b.isActiveAndEnabled);
        bool Clickable(string label) { var button = Named(label); return button && button.interactable; }
        bool Greyed(string label) { var button = Named(label); return button && !button.interactable; }
        string Focus => menu.FramedControl ?? "nothing";

        IEnumerator Press(string label)
        {
            var button = Named(label);
            Check(button && button.interactable, $"button 「{label}」 is there");
            if (button && button.interactable) button.onClick.Invoke();
            yield return null;
            yield return null;
        }

        // the key goes down for two frames and is let go for two (the lobby takes a held confirm key once)
        static IEnumerator Tap(Keyboard kb, Key key)
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return null; yield return null;
        }

        static IEnumerator Tap(Gamepad pad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null; yield return null;
        }

        /// A note of the 更新内容 page that is not wholly inside its box above the buttons: what is wrong with it, else null.
        /// `floor` is the top of the button row, in the panel's coordinates (down is positive).
        internal static string OutsideBox(Text entry, float floor)
        {
            var box = entry.rectTransform;
            float bottom = -box.anchoredPosition.y + box.sizeDelta.y;
            if (bottom <= floor + .5f && entry.preferredHeight <= box.sizeDelta.y + 1 && entry.preferredWidth <= box.sizeDelta.x + 1) return null;
            return $"{entry.text.Split('\n')[0]} (bottom {bottom:0}, floor {floor:0}, " +
                   $"wants {entry.preferredWidth:0}×{entry.preferredHeight:0} in {box.sizeDelta.x:0}×{box.sizeDelta.y:0})";
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            float t0 = Time.realtimeSinceStartup;
            while (!(menu = FindFirstObjectByType<LanMenu>()) && Time.realtimeSinceStartup - t0 < 10) yield return null;
            yield return null; yield return null;
            string dir = LanProgress.DataPath;
            log.AppendLine("data " + dir);
            if (!menu) { Check(false, "lobby menu loaded"); Finish(); yield break; }
            if (File.Exists(CampaignState.SavePath) || Directory.GetFiles(dir, "campaign-replaced-*.json").Length > 0)
            { Check(false, "starts from an empty data folder"); Finish(); yield break; }

            // home: the version line and the changelog
            Check(Page == "Home", "starts on the home page");
            Check(Texts.Contains(BuildInfo.Line), $"home shows the version line 「{BuildInfo.Line}」");
            yield return Press("更新内容");
            var sections = BuildInfo.Changelog();
            Check(Page == "Updates" && sections.Count > 0 && Texts.Contains(sections[0].heading),
                  $"更新内容 opens on the newest day 「{(sections.Count > 0 ? sections[0].heading : "-")}」 ({sections.Count} days)");
            log.AppendLine("  updates page: " + Texts);
            Check(Greyed("上一页") && Greyed("较新") && Clickable("下一页"), "on the first page 上一页 and 较新 are greyed");
            // 下一页 runs through every heading. Every note has to be on a page in full: inside its box, above the buttons.
            // These clicks come from a coroutine, after the frame's Update calls: the old page's controls are still there
            // in LateUpdate then, and the focus frame carried over from them used to stay switched off. It must be drawn.
            var shown = new Dictionary<string, StringBuilder>();
            int pages = 1, outside = 0, unframed = 0;
            for (; pages <= 200; pages++)
            {
                var texts = menu.GetComponentsInChildren<Text>().Where(t => t.isActiveAndEnabled).ToList();
                string heading = sections.Select(s => s.heading).FirstOrDefault(h => texts.Any(t => t.text == h)) ?? "?";
                if (!shown.TryGetValue(heading, out var notes)) shown[heading] = notes = new StringBuilder();
                if (menu.FramedControl == null) { unframed++; log.AppendLine($"  no keyboard focus drawn on page {pages} (「{heading}」)"); }
                float floor = -((RectTransform)Named("返回").transform).anchoredPosition.y;
                foreach (var entry in texts.Where(t => t.name == "Entry"))
                {
                    notes.Append(entry.text);
                    string wrong = OutsideBox(entry, floor);
                    if (wrong == null) continue;
                    outside++;
                    log.AppendLine($"  outside its box on 「{heading}」: {wrong}");
                }
                if (!Clickable("下一页")) break;
                yield return Press("下一页");
            }
            static string Bare(string text) => new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray());
            int notesInFile = 0, missing = 0;
            foreach (var (heading, body) in sections)
                foreach (string raw in body.Split('\n'))
                {
                    string note = raw.Trim();
                    if (note == "") continue;
                    notesInFile++;
                    if (note.StartsWith("- ")) note = note.Substring(2);
                    if (shown.TryGetValue(heading, out var notes) && Bare(notes.ToString()).Contains(Bare(note))) continue;
                    missing++;
                    log.AppendLine($"  not shown in full under 「{heading}」: {note}");
                }
            Check(shown.Count == sections.Count && missing == 0,
                  $"下一页 shows every note of every heading in full ({notesInFile} notes, {sections.Count} headings, {pages} pages)");
            Check(outside == 0, "every note fits its box above the buttons" +
                  (menu.GetComponentsInChildren<Text>().Any(t => t.name == "Entry" && t.preferredWidth > 1) ? "" : " (no glyph metrics in this run: sizes are estimates)"));
            Check(unframed == 0, $"the keyboard focus is drawn on every page turned by a click ({pages - unframed} of {pages})");
            Check(Greyed("下一页") && Greyed("更早") && Named("返回"), "on the last page 下一页 and 更早 are greyed, not gone");
            if (pages > 1)
            {
                string lastPage = Texts;
                yield return Press("上一页");
                Check(Texts != lastPage && Clickable("下一页"), "上一页 turns back");
            }
            yield return Press("返回");
            if (sections.Count > 1)
            {
                yield return Press("更新内容");
                yield return Press("更早");
                Check(Texts.Contains(sections[1].heading) && !Texts.Contains(sections[0].heading), "更早 jumps to the heading before");
                yield return Press("较新");
                Check(Texts.Contains(sections[0].heading), "较新 jumps back");
                yield return Press("返回");
            }
            yield return UpdatesByKeys(pages);
            WrapChecks();

            // no save: straight to the hero picker
            yield return Press("单人游戏");
            Check(Page == "Solo", "without a save 单人游戏 goes straight to the hero picker");
            yield return Press("返回");
            Check(Page == "Home", "返回 goes home");

            // a save in the middle of chapter 3 with 雅美, some growth, and an achievement card
            var s = CampaignState.Current;
            s.soloCharacter = 2; s.chapter = 3; s.step = 1; s.nextChapter = 3;
            s.GrowthFor("giraffe").Add(StudyResource.Data, 3);
            s.Save();
            StoryCollection.Unlock("axiao");
            string oldJson = File.ReadAllText(CampaignState.SavePath);
            string summary = s.Summary();
            log.AppendLine("  saved: " + summary);

            yield return Press("单人游戏");
            Check(Page == "SoloSave", "with a save 单人游戏 opens the save page");
            Check(Texts.Contains(summary) && summary.Contains("雅美") && summary.Contains("一周目"), $"the save page shows 「{summary}」");
            log.AppendLine("  save page: " + Texts);
            yield return Press("继续冒险");
            Check(Page == "Solo" && Field<int>("soloChoice") == 2, "继续冒险 opens the hero picker with 雅美 chosen");
            yield return Press("返回");
            Check(Page == "SoloSave", "返回 from the hero picker comes back to the save page");

            yield return Press("新的冒险");
            Check(Page == "SoloSave" && Field<bool>("confirmNewSolo") && Texts.Contains("开始新的冒险？"), "新的冒险 asks once more");
            log.AppendLine("  confirm page: " + Texts);
            yield return Press("取消");
            Check(!Field<bool>("confirmNewSolo") && File.ReadAllText(CampaignState.SavePath) == oldJson &&
                  Directory.GetFiles(dir, "campaign-replaced-*.json").Length == 0, "取消 keeps the save as it was");

            yield return Press("新的冒险");
            yield return Press("清空并重新开始");
            var replaced = Directory.GetFiles(dir, "campaign-replaced-*.json");
            Check(replaced.Length == 1 && File.ReadAllText(replaced[0]) == oldJson,
                  "the old save is copied to " + (replaced.Length > 0 ? Path.GetFileName(replaced[0]) : "campaign-replaced-*.json (missing)"));
            var fresh = CampaignState.Current;
            Check(fresh.playthrough == 1 && fresh.chapter == 0 && fresh.step == 0 && fresh.GrowthFor("giraffe").HeldTotal == 0,
                  $"the run starts over at the first camp (playthrough {fresh.playthrough}, chapter {fresh.chapter}, 雅美 holds {fresh.GrowthFor("giraffe").HeldTotal})");
            Check(Page == "Solo" && Field<int>("soloChoice") == -1, "then the hero picker opens with nobody chosen");
            StoryCollection.Forget();
            Check(StoryCollection.Has("axiao") && File.Exists(StoryCollection.SavePath), "the achievement card 《阿魈》 is kept");
            Finish();
        }

        /// 更新内容 turned by a keyboard and a gamepad the Input System takes for real ones, down the lobby's own key
        /// handling: after every turn the focus is still on the button pressed, with its frame drawn; at the end the
        /// button greys, keeps the focus, and one press more does nothing.
        IEnumerator UpdatesByKeys(int pages)
        {
            using var devices = new TestDevices("Probe");
            yield return null;
            Check(Keyboard.current == devices.kb && Gamepad.current == devices.pad, "keys: the lobby reads the test keyboard and gamepad");
            yield return Press("更新内容");
            Check(Focus == "返回", $"keys: 更新内容 opens with the focus on 返回 ({Focus})");
            yield return Tap(devices.kb, Key.RightArrow);
            Check(Focus == "下一页", $"keys: → passes the greyed 上一页 and lands on 下一页 ({Focus})");
            int turned = 1, lost = 0;
            string before;
            while (turned < 200 && Clickable("下一页"))
            {
                before = Texts;
                yield return Tap(devices.kb, Key.Enter);
                if (Texts == before) break;
                turned++;
                if (Focus != "下一页") { lost++; log.AppendLine($"  keys: Enter turned to page {turned}, the focus is on {Focus}"); }
            }
            Check(turned == pages && lost == 0, $"keys: Enter on 下一页 turns all {pages} pages and the focus stays on it ({turned} pages, lost {lost} times)");
            Check(Greyed("下一页") && Focus == "下一页", $"keys: on the last page 下一页 is greyed and keeps the focus ({Focus})");
            before = Texts;
            yield return Tap(devices.kb, Key.Enter);
            Check(Page == "Updates" && Texts == before && Focus == "下一页", $"keys: one Enter more does nothing (page {Page}, focus {Focus})");
            yield return Tap(devices.kb, Key.LeftArrow);
            Check(Focus == "上一页", $"keys: ← moves to 上一页 ({Focus})");
            before = Texts;
            yield return Tap(devices.pad, GamepadButton.South);
            Check(Texts != before && Focus == "上一页", $"pad: A on 上一页 turns back and the focus stays on it ({Focus})");
            yield return Tap(devices.pad, GamepadButton.DpadRight);
            Check(Focus == "下一页", $"pad: the D-pad moves to 下一页 ({Focus})");
            before = Texts;
            yield return Tap(devices.pad, GamepadButton.South);
            Check(Texts != before && Greyed("下一页") && Focus == "下一页", $"pad: A on 下一页 turns to the last page again, greyed with the focus ({Focus})");
            yield return Tap(devices.pad, GamepadButton.East);
            Check(Page == "Home", $"pad: B goes back to the home page ({Page})");
        }

        /// The page's line breaking on sentences the notes do not have yet. Each sentence is pushed across the end of a
        /// line in small steps (whole characters, then a few narrow letters), so every way it can fall over the break
        /// is tried.
        void WrapChecks()
        {
            const float width = 520;
            const int size = 18;
            IEnumerable<List<string>> Broken(string sentence)
            {
                for (int wide = 0; wide < 40; wide++)
                    for (int narrow = 0; narrow < 8; narrow++)
                        yield return menu.Wrap(new string('x', narrow) + new string('字', wide) + sentence, width, size);
            }
            string split = "";
            foreach (string number in new[] { "12:30", "1,000", "1～3", "2~4", "5—6", "0.2.0", "K+L" })
                if (Broken("活动 " + number + " 开始，再见。").Any(lines => !string.Join("\n", lines).Contains(number))) split += " " + number;
            Check(split == "", "wrap: numbers and key names stay on one line (12:30, 1,000, 1～3, 2~4, 5—6, 0.2.0, K+L)" + (split == "" ? "" : ": split" + split));

            // 「…按 L。」 with the break before L: the orphan rule brings 按 down, and the space must come down with it
            int down = 0, glued = 0;
            foreach (var lines in Broken("松手前按 L。"))
            {
                if (lines.Count > 1 && lines[lines.Count - 1].StartsWith("按")) down++;
                if (lines.Any(l => l.Contains("按L"))) glued++;
            }
            Check(down > 0 && glued == 0, $"wrap: 「按 L。」 keeps its space on a short last line ({down} breaks before 按, {glued} lost the space)");

            int halves = 0;
            foreach (var lines in Broken("还有\U00020BB7了。"))
                foreach (string l in lines)
                    for (int i = 0; i < l.Length; i++)
                        if (char.IsHighSurrogate(l[i]) ? i + 1 >= l.Length || !char.IsLowSurrogate(l[i + 1])
                            : char.IsLowSurrogate(l[i]) && (i == 0 || !char.IsHighSurrogate(l[i - 1]))) halves++;
            Check(halves == 0, $"wrap: a character of two code units is never cut in half ({halves} halves)");

            string url = "https://example.com/" + new string('a', 150);
            var cut = menu.Wrap("下载地址 " + url + " 就这些。", width, size);
            Check(cut.Count >= 3 && cut.All(l => l.Length <= 64) && string.Concat(cut).Replace(" ", "").Contains(url),
                  $"wrap: a word longer than a line is cut to fit, nothing lost ({cut.Count} lines, longest {cut.Max(l => l.Length)} characters)");
        }

        void Finish()
        {
            log.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Report = log.ToString();
            Debug.Log("[SoloSaveProbe]\n" + Report);
            Done = true;
        }
    }
}
