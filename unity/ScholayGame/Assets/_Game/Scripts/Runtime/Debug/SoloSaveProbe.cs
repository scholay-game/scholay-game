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
    /// hero picker; with an unfinished run the page shows hero · playthrough · chapter and offers 继续游戏 and 重新开始, which
    /// asks again (取消 leaves the file alone) and loses the run: the playthrough, the camp, the field guide and the story seen
    /// stay. 设置 has no way to empty a save. Then it plays: leaving and coming
    /// back to a fight, a won room, a boss and an interlude (SoloSaveProbe.Resume.cs). Also reads the home page's version line and the 更新内容 page: every
    /// note on a page inside its box, the keyboard focus drawn on every page, the page turned by a keyboard and a gamepad
    /// the Input System takes for real ones, and the line breaking on sentences the notes do not have yet.
    /// Needs an empty -scholayDataPath (the probe writes saves). Started by EditorTools.SoloSavePlaytest.
    public partial class SoloSaveProbe : MonoBehaviour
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

        Button Named(string label) => menu.GetComponentsInChildren<Button>().Where(b => b.gameObject.name == label && b.isActiveAndEnabled)
            .OrderByDescending(b => b.transform.parent.name == "确认框").FirstOrDefault();   // the box over the page first: both may say 重新开始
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
            yield return HeroBoard();
            yield return Press("返回");
            Check(Page == "Home", $"返回 goes home ({Page}, save {File.Exists(CampaignState.SavePath)})");

            // a save in the middle of chapter 3 with 雅美, some growth, and an achievement card
            var s = CampaignState.Current;
            s.soloCharacter = 2; s.playthrough = 2; s.chapter = 3; s.step = 1; s.nextChapter = 3;
            s.recruitedHeroes = 1 << 1; s.hiddenCleared = true; s.gearUnlocked.Add("检查"); s.MarkSeen("1-0"); s.MarkSeen("1-C2");
            CampSave.Current.campLevel = 4; CampSave.Current.coins = 77; CampSave.Save();
            s.GrowthFor("giraffe").Add(StudyResource.Data, 3);
            s.Save();
            StoryCollection.Unlock("axiao");
            string oldJson = File.ReadAllText(CampaignState.SavePath);
            string summary = s.Summary();
            log.AppendLine("  saved: " + summary);

            yield return Press("单人游戏");
            Check(Page == "SoloSave", "with an unfinished run 单人游戏 opens the save page");
            Check(Texts.Contains(summary) && summary.Contains("雅美") && summary.Contains("二周目"), $"the save page shows 「{summary}」");
            log.AppendLine("  save page: " + Texts);
            Check(Clickable("继续游戏") && Clickable("重新开始") && !Named("继续冒险") && !Named("新的冒险"), "it offers 继续游戏 and 重新开始");
            yield return Press("重新开始");
            Check(Page == "SoloSave" && Field<bool>("asking") && Texts.Contains("重新开始？"), "重新开始 asks once more");
            log.AppendLine("  confirm page: " + Texts);
            yield return Press("取消");
            Check(!Field<bool>("asking") && File.ReadAllText(CampaignState.SavePath) == oldJson, "取消 keeps the save as it was");
            yield return Press("重新开始");
            yield return Press("重新开始");
            var fresh = CampaignState.Current;
            Check(fresh.playthrough == 2 && fresh.chapter == 0 && fresh.nextChapter == 1 && !fresh.HasRun && fresh.GrowthFor("giraffe").Held(1) == 3,
                  $"the run is lost: camp, chapter 1 next; the study record stays (chapter {fresh.chapter}, 雅美 holds {fresh.GrowthFor("giraffe").HeldTotal})");
            Check(Page == "Solo" && Field<int>("soloChoice") == 2, "then the hero picker opens with 雅美 chosen");
            yield return Press("返回");
            Check(Page == "Home", "返回 goes home: no unfinished run any more");

            // what 重新开始 must not cost, read back from the files
            ForgetMemory(); StoryCollection.Forget();
            typeof(CampSave).GetField("current", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null);
            fresh = CampaignState.Current;
            Check(fresh.playthrough == 2 && fresh.Seen("1-0") && fresh.Seen("1-C2") && fresh.hiddenCleared && fresh.IsRecruited(1) && fresh.gearUnlocked.Contains("检查"),
                  $"重新开始 keeps the playthrough, the story seen, the hidden fight, the recruits and the boss pieces (playthrough {fresh.playthrough}, {fresh.seenBeats.Count} scenes)");
            Check(CampLevels.Level == 4 && ScholayCoins.Balance == 77, $"and the camp (level {CampLevels.Level}, {ScholayCoins.Balance} 肖莱币)");
            Check(StoryCollection.Has("axiao") && File.Exists(StoryCollection.SavePath), "and the achievement card 《阿魈》");
            yield return Press("游戏设置");
            Check(!Named("清空存档") && !Named("回到一周目") && !Named("新的冒险"), "设置 has no button that empties the save");
            yield return Press("返回");
            fresh.playthrough = 1; fresh.hiddenCleared = false; fresh.recruitedHeroes = 0; fresh.gearUnlocked.Clear(); fresh.Save();
            yield return ResumeChecks();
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

        /// 选角板: the picture lights the hero under the mouse or on the focused name, and keyboard, gamepad and mouse all
        /// choose. Driven by test devices the Input System takes for real ones (the mouse goes through the UI module).
        IEnumerator HeroBoard()
        {
            var board = Field<RectTransform>("boardRoot");
            var heroes = Field<Image[]>("boardHero");
            Check(board && heroes.All(h => h && h.sprite), "board: the four-hero picture and the four cutouts are up");
            if (!board) yield break;
            int Lit() => (int)typeof(LanMenu).GetMethod("BoardLit", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, null);
            string Name() => Field<Text>("boardName").text;
            int rhino = HeroIndex("rhino"), giraffe = HeroIndex("giraffe"), gorilla = HeroIndex("gorilla"), zebra = HeroIndex("zebra");
            using var devices = new TestDevices("Board");
            var mouse = InputSystem.AddDevice<Mouse>("Board mouse");
            // this Mac's own pointer may rest on one of the heroes, and a hovered hero is the lit one
            var real = InputSystem.devices.Where(d => d is Mouse && d != mouse && d.enabled).ToArray();
            foreach (var d in real) InputSystem.DisableDevice(d);
            try
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(-50, -50) });   // off the picture
                yield return null; yield return null;
                yield return null;
                Check(Focus == "牛犀犀" && Lit() == rhino && Name() == "牛犀犀", $"board: opens on 牛犀犀, lit and named ({Focus}, lit {Lit()}, 「{Name()}」)");
                yield return Tap(devices.kb, Key.RightArrow);
                Check(Focus == "雅美" && Lit() == giraffe && Name() == "雅美", $"keys: → moves to 雅美 and lights her ({Focus}, lit {Lit()})");
                yield return Tap(devices.kb, Key.Enter);
                Check(Field<int>("soloChoice") == giraffe && Focus == "雅美", $"keys: Enter chooses 雅美 (choice {Field<int>("soloChoice")}, focus {Focus})");
                yield return Tap(devices.pad, GamepadButton.DpadRight);
                Check(Focus == "巴克" && Lit() == gorilla, $"pad: the D-pad moves to 巴克 and lights him ({Focus}, lit {Lit()})");
                yield return Tap(devices.pad, GamepadButton.South);
                Check(Field<int>("soloChoice") == gorilla, $"pad: A chooses 巴克 (choice {Field<int>("soloChoice")})");
                // a cutout lit fades in: after a few frames it is close to full colour, the others close to clear
                float waitUntil = Time.realtimeSinceStartup + .6f;
                while (Time.realtimeSinceStartup < waitUntil) yield return null;
                heroes = Field<Image[]>("boardHero");
                Check(heroes[gorilla].color.a > .9f && heroes[rhino].color.a < .1f, $"board: the lit cutout shows, the others stay dim (巴克 {heroes[gorilla].color.a:0.00}, 牛犀犀 {heroes[rhino].color.a:0.00})");

                // 运镜: choosing 巴克 closed the camera in on him
                var cam = Field<RectTransform>("boardCam");
                Check(cam && cam.localScale.x > 1.2f, $"camera: choosing 巴克 closes in on him (zoom {(cam ? cam.localScale.x : 0):0.00})");
                Check(Field<Text>("boardRole").text.Replace("\n", "").Contains("霰弹枪") && Field<Text>("boardText").text == "" && Field<Text>("boardWeapon").text == "",
                      $"card: 巴克's one line of role, no long description or weapon line (第五张清单; 「{Field<Text>("boardRole").text}」)");

                mouse.MakeCurrent();
                var corners = new Vector3[4];
                // points of the picture where they are on screen now (the camera has moved the picture)
                Vector2 At(float x, float y)
                {
                    Field<RectTransform>("boardCam").GetWorldCorners(corners);
                    return new Vector2(Mathf.Lerp(corners[0].x, corners[2].x, x), Mathf.Lerp(corners[2].y, corners[0].y, y));
                }
                IEnumerator MoveTo(Vector2 p, bool down = false)
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = p }.WithButton(MouseButton.Left, down));
                    for (int i = 0; i < 4; i++) yield return null;
                }
                // what the pointer is on at p: the first thing the mouse would hit there
                string On(Vector2 p)
                {
                    var hits = new List<UnityEngine.EventSystems.RaycastResult>();
                    var events = UnityEngine.EventSystems.EventSystem.current;
                    events.RaycastAll(new UnityEngine.EventSystems.PointerEventData(events) { position = p }, hits);
                    return $"{(hits.Count > 0 ? hits[0].gameObject.name : "nothing")} at {p.x:0},{p.y:0} of {Screen.width}×{Screen.height}";
                }
                yield return MoveTo(At(.5f, .45f));   // 巴克's chest
                Check(Field<int>("boardHover") == gorilla, $"mouse: 巴克's chest lights 巴克 (hover {Field<int>("boardHover")})");
                yield return MoveTo(At(.25f, .55f));  // 牛犀犀's chest
                Check(Field<int>("boardHover") == rhino, $"mouse: 牛犀犀's chest lights 牛犀犀 (hover {Field<int>("boardHover")})");
                yield return MoveTo(At(.15f, .04f));  // the dark sky above 雅美's cloak: nobody
                Check(Field<int>("boardHover") == -1, $"mouse: the empty sky lights nobody (hover {Field<int>("boardHover")})");
                var face = At(.72f, .2f);              // 热烈's face
                yield return MoveTo(face);
                Check(Field<int>("boardHover") == zebra && Lit() == zebra && Name() == "热烈", $"mouse: over 热烈's face lights her (hover {Field<int>("boardHover")}, 「{Name()}」, on {On(face)})");
                Check(Mathf.Abs(Field<RectTransform>("boardCam").localScale.x - cam.localScale.x) < .05f, "mouse: hovering does not move the camera");
                yield return MoveTo(face, true);
                yield return MoveTo(face);
                Check(Field<int>("soloChoice") == zebra, $"mouse: a click on her chooses 热烈 (choice {Field<int>("soloChoice")})");
                Check(Clickable("出发") && Clickable("营地试炼"), "board: with a hero chosen 出发 and 营地试炼 are open");
            }
            finally
            {
                foreach (var d in real) InputSystem.EnableDevice(d);
                if (mouse.added) InputSystem.RemoveDevice(mouse);
            }
            yield return null;

            static int HeroIndex(string id) => CharacterDef.Roster.FindIndex(h => h.id == id);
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
