#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ScholayGame
{
    /// The pad's cursor on the gear page stays in its cell when the piece in it goes (总台 12-25): pressed on a simulated pad
    /// in chapter 1's first room. The keyboard and the mouse keep what they did. Run by EditorTools.GearCursorPlaytest.
    public sealed class GearCursorCheck : MonoBehaviour
    {
        public static bool Requested, Done;
        public static string Report = "";
        readonly StringBuilder log = new();
        int fails;
        LanMenu menu;
        GearBag bag;
        TestDevices devices;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested || FindFirstObjectByType<GearCursorCheck>()) return;
            Done = false; Report = "";
            var go = new GameObject("GearCursorCheck");
            DontDestroyOnLoad(go);
            go.AddComponent<GearCursorCheck>();
        }

        void Check(bool ok, string what) { if (!ok) fails++; log.AppendLine((ok ? "PASS " : "FAIL ") + what); }
        T Field<T>(string name) => (T)typeof(LanMenu).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(menu);
        void Call(string name) => typeof(LanMenu).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, null);
        string Page => typeof(LanMenu).GetField("page", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(menu).ToString();
        RectTransform Panel => Field<RectTransform>("panel");
        static GameObject Cursor => EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        static Vector2 Place => Cursor ? ((RectTransform)Cursor.transform).anchoredPosition : new Vector2(-1, -1);
        string Seen => $"{(Cursor ? Cursor.name : "nothing")} at {Place}, frame on {menu.FramedControl ?? "nothing" + Why()}";
        string Why()
        {
            var art = Field<Image>("focusArt"); var strips = Field<RectTransform>("focusFrame");
            return $" [on the page {(Cursor && Panel && Cursor.transform.IsChildOf(Panel))}, piece {Field<int>("gearFocus")}, art {(art ? $"{art.transform.parent.name} on={art.isActiveAndEnabled} sprite={(art.sprite ? art.sprite.name : "-")} child={art.transform.IsChildOf(Cursor.transform)}" : "none")}, lit {GearCorners.Lit(Cursor ? Cursor.transform : null)}, strips {(strips ? strips.parent.name : "none")}]";
        }
        Selectable Named(string name) => Panel.GetComponentsInChildren<Selectable>().FirstOrDefault(c => c.name == name);
        static string NameOf(GearPiece p) => DesignData.Current.Item(p.id).name;
        static string SlotOf(GearPiece p) => DesignData.Current.Item(p.id).slot;
        int Tab => Field<int>("gearTab");

        IEnumerator Pad(GamepadButton button, float hold = 0)
        {
            InputSystem.QueueStateEvent(devices.pad, new GamepadState().WithButton(button));
            yield return null; yield return null;
            for (float until = Time.unscaledTime + hold; Time.unscaledTime < until;) yield return null;
            InputSystem.QueueStateEvent(devices.pad, new GamepadState());
            yield return null; yield return null; yield return null;
        }

        IEnumerator Key(Key key)
        {
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState(key));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return null; yield return null; yield return null;
        }

        /// The cursor on `name`, one press of the pad, and it must be where it was with the page still open.
        IEnumerator Stays(string name, GamepadButton button, string what, float hold = 0)
        {
            if (Page != "Gear") { Call("OpenGear"); yield return null; yield return null; }
            var from = Named(name);
            if (!from) { Check(false, $"{what}: there is no {name} on the page"); yield break; }
            from.Select();
            yield return null;
            var at = Place;
            int before = bag.worn.Count * 100 + bag.pack.Count + bag.active * 10000, sold = Field<bool>("gearSelling") ? 1 : 0;
            bool compass = Field<bool>("gearCompass");
            yield return Pad(button, hold);
            int after = bag.worn.Count * 100 + bag.pack.Count + bag.active * 10000;
            bool did = before != after || sold != (Field<bool>("gearSelling") ? 1 : 0) || compass != Field<bool>("gearCompass");
            Check(did, $"{what}: the press did something");
            Check(Page == "Gear" && (Place - at).sqrMagnitude < 1 && menu.FramedControl != null, $"{what}: the cursor stays in its cell ({Seen}, was at {at})");
        }

        /// One press more on an emptied cell does nothing and leaves the page open.
        IEnumerator PressAgain(string what)
        {
            var at = Place;
            int before = GearBag.Version;
            yield return Pad(GamepadButton.South);
            Check(Page == "Gear" && GearBag.Version == before && (Place - at).sqrMagnitude < 1, $"{what}: one press more does nothing ({Page}, {Seen})");
        }

        /// With SCHOLAY_SHOTS=<directory>: the page as it stands, drawn by a camera of its own (a batch run has no screen to take).
        void Shoot(string name)
        {
            string to = System.Environment.GetEnvironmentVariable("SCHOLAY_SHOTS");
            if (string.IsNullOrEmpty(to)) return;
            var canvas = Field<Canvas>("canvas");
            var eye = new GameObject("shot").AddComponent<Camera>();
            eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = Color.black; eye.orthographic = true;
            var film = new RenderTexture(1280, 720, 24);
            eye.targetTexture = film;
            var mode = canvas.renderMode;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = eye; canvas.planeDistance = 1;
            eye.cullingMask = 1 << canvas.gameObject.layer;
            Canvas.ForceUpdateCanvases();
            eye.Render();
            RenderTexture.active = film;
            var still = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            still.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); still.Apply();
            RenderTexture.active = null;
            System.IO.Directory.CreateDirectory(to);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(to, name + ".png"), still.EncodeToPNG());
            canvas.renderMode = mode; canvas.worldCamera = null;
            Destroy(eye.gameObject); Destroy(film); Destroy(still);
        }

        IEnumerator Tabbed(int tab)
        {
            for (int k = 0; k < 9 && Tab != tab; k++) yield return Pad(GamepadButton.RightShoulder);
        }

        IEnumerator Start()
        {
            var run = Walk();
            while (true)
            {
                object step;
                try { if (!run.MoveNext()) break; step = run.Current; }
                catch (System.Exception e) { Check(false, "stopped: " + e); break; }
                yield return step;
            }
            devices?.Dispose();
            log.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Report = log.ToString();
            Debug.Log("[GearCursor]\n" + Report);
            Done = true;
        }

        IEnumerator Walk()
        {
            yield return new WaitForSecondsRealtime(.3f);
            LanMenu.StartSolo(0);
            yield return PlaytestReadiness.Room("campa");
            var camp = FindAnyObjectByType<LevelDirector>();
            LevelDirector.StandAtExit(camp.Player, 1.2f);
            yield return PlaytestReadiness.Room("c1a", camp);
            var level = FindAnyObjectByType<LevelDirector>();
            menu = FindAnyObjectByType<LanMenu>();
            for (float until = Time.unscaledTime + 25; !level.Cleared && Time.unscaledTime < until;)
            {
                if (level.Story.Showing) level.Story.Skip();
                else foreach (var enemy in Enemy.All.ToArray()) if (enemy.Alive) enemy.ApplyDamage(999999, new HitInfo { damage = 999999, type = HitType.Light }, null);
                yield return null;
            }
            Check(level.Cleared, "the first room is cleared");
            yield return new WaitForSecondsRealtime(1f);
            if (level.Story.Showing) level.Story.Skip();
            bag = LanMenu.LocalBag;
            if (bag == null) { Check(false, "the hero has a bag (needs -campaign-progression)"); yield break; }
            string hero = level.Player.Def.id;
            bag.worn.Clear(); bag.pack.Clear();
            // the first of each kind goes on, the rest are carried: two more hats, one more of the others
            foreach (var slot in new[] { "head", "body", "belt", "trinket", "mod" })
            {
                int want = slot == "head" ? 3 : slot == "trinket" ? 3 : 2;
                string mod = null;
                foreach (var it in DesignData.Current.gear.items)
                {
                    if (want == 0) break;
                    if (it.slot != slot || it.Withheld || it.type == "affix" || !GearBag.Fits(it, hero) || bag.IsWorn(it.id) || bag.pack.Exists(p => p.id == it.id)) continue;
                    if (slot == "mod") { if (bag.Cap(it) <= 0 || mod != null && it.mod != mod) continue; mod = it.mod; }
                    bag.Add(it, hero, "test"); want--;
                }
            }
            log.AppendLine("worn: " + string.Join(", ", bag.worn.Select(p => SlotOf(p) + " " + NameOf(p))));
            log.AppendLine("carried: " + string.Join(", ", bag.pack.Select(p => SlotOf(p) + " " + NameOf(p))));
            devices = new TestDevices("gear cursor");
            Call("OpenGear");
            yield return null; yield return null;
            Check(Page == "Gear", "the gear page is open");

            yield return PlainPresses();

            // ---- the worn side: a cap, a trinket, a mod
            foreach (var slot in new[] { "head", "trinket", "mod" })
            {
                var p = bag.worn.LastOrDefault(w => w.slot == slot);
                if (p == null) { Check(false, $"a {slot} is worn"); continue; }
                yield return Stays("身上" + NameOf(p), GamepadButton.South, "taking off " + slot);
                Shoot("off-" + slot);
                Check(Field<int>("gearFocus") < 0, $"taking off {slot}: no piece's details stay up");
                yield return PressAgain("taking off " + slot);
            }
            var empty = Cursor;
            yield return Pad(GamepadButton.DpadUp);
            Check(Cursor && Cursor != empty && menu.FramedControl != null, $"the D-pad leaves the emptied cell ({Seen})");

            // ---- the backpack, 总览: from the middle, and the last piece
            var carried = bag.pack.First(p => SlotOf(p) == "trinket");
            yield return Stays("背包" + NameOf(carried), GamepadButton.South, "putting on from 总览");
            carried = bag.pack[bag.pack.Count - 1];
            if (bag.worn.Exists(w => w.slot == SlotOf(carried) && SlotOf(carried) != "trinket" && SlotOf(carried) != "mod")) bag.TakeOff(bag.worn.FindIndex(w => w.slot == SlotOf(carried)));
            yield return null; yield return null;
            yield return Stays("背包" + NameOf(bag.pack[bag.pack.Count - 1]), GamepadButton.South, "putting on the last piece of 总览");

            // ---- every tab: its last piece goes on, or is thrown down
            var slots = new[] { "head", "body", "belt", "legs", "feet", "trinket", "mod" };
            for (int t = 1; t <= slots.Length; t++)
            {
                yield return Tabbed(t);
                var here = bag.pack.LastOrDefault(p => SlotOf(p) == slots[t - 1]);
                if (here == null) { Check(Page == "Gear" && Cursor && Cursor.name != "×", $"tab {slots[t - 1]} has nothing: the cursor is not on × ({Seen})"); continue; }
                yield return Stays("背包" + NameOf(here), GamepadButton.West, $"throwing down in tab {slots[t - 1]}", 1f);
                yield return PressAgain0(slots[t - 1]);
            }
            yield return Tabbed(0);

            // ---- the outfits
            var hat = bag.worn.FirstOrDefault(w => w.slot is "head" or "body" or "belt" or "legs" or "feet");
            if (hat == null) { var any = bag.pack.FindIndex(p => SlotOf(p) is "head" or "body" or "belt"); if (any >= 0) { bag.PutOn(any, hero); yield return null; yield return null; hat = bag.worn.FirstOrDefault(w => w.slot is "head" or "body" or "belt"); } }
            if (hat != null) { yield return Stays("身上" + NameOf(hat), GamepadButton.North, "the other outfit"); Shoot("outfit"); yield return PressAgain("the other outfit"); yield return Pad(GamepadButton.North); }
            else Check(false, "an outfit piece is left to change with");

            // ---- the buttons whose words change, and selling
            yield return Stays("肖莱罗盘", GamepadButton.South, "the compass opens");
            yield return Stays(Cursor.name, GamepadButton.South, "the compass closes");
            yield return Pad(GamepadButton.East);
            Check(Page == "Playing", "B closes the page");
            Check(level.DevGearStall(), "a stall stands in the room");
            while (bag.worn.Count > 0) bag.TakeOff(0);
            foreach (var it in DesignData.Current.gear.items.Where(i => i.slot == "body" && !i.Withheld && GearBag.Fits(i, hero)).Take(3)) if (!bag.pack.Exists(p => p.id == it.id)) bag.pack.Add(new GearPiece { id = it.id, q = it.tier, slot = "", from = "test", lv = 1 });
            Call("OpenGear");
            yield return null; yield return null;
            yield return Stays("卖给商人", GamepadButton.South, "selling starts");
            yield return Stays("背包" + NameOf(bag.pack[bag.pack.Count - 1]), GamepadButton.South, "selling the last piece");
            yield return PressAgain("selling the last piece");
            yield return Stays("背包" + NameOf(bag.pack[0]), GamepadButton.South, "selling the first piece");
            yield return Stays("不卖了", GamepadButton.South, "selling ends");

            // ---- the keyboard and the mouse, as they were: by the name, so the page's first button once the piece is gone
            int first = 0;
            foreach (var how in new[] { "keyboard", "mouse" })
            {
                var at = bag.pack.FindIndex(p => GearBag.Fits(DesignData.Current.Item(p.id), hero) && bag.worn.Count == 0);
                if (at < 0) { Check(false, $"{how}: a piece to wear is left"); break; }
                bag.PutOn(at, hero);
                yield return null; yield return null;
                var worn = Named("身上" + NameOf(bag.worn[first]));
                worn.Select();
                yield return null;
                if (how == "keyboard") yield return Key(UnityEngine.InputSystem.Key.Enter);
                else
                {
                    yield return Pad(GamepadButton.DpadDown);   // the pad was used last, then the mouse
                    var mouse = InputSystem.AddDevice<Mouse>("gear cursor mouse");
                    mouse.MakeCurrent();
                    InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                    yield return null; yield return null;
                    worn = Named("身上" + NameOf(bag.worn[first]));
                    worn.Select();
                    ((Button)worn).onClick.Invoke();
                    yield return null; yield return null;
                    InputSystem.QueueStateEvent(mouse, new MouseState());
                    yield return null; yield return null;
                    InputSystem.RemoveDevice(mouse);
                }
                Check(bag.worn.Count == 0 && Cursor && Cursor.name == "×", $"{how}: taking off goes as before ({Seen})");
            }
        }

        /// A cursor resting on a piece leaves the page alone (looking at a piece tries it on a copy of the bag, which used to
        /// count as a change: the page was drawn again every frame, X never filled, a click never landed).
        IEnumerator PlainPresses()
        {
            bool Wears(GearPiece p) => bag.worn.Exists(w => DesignData.Current.Item(w.id).SamePlace(DesignData.Current.Item(p.id)));
            foreach (var name in new[] { "身上" + NameOf(bag.worn[0]), "背包" + NameOf(bag.pack.First(Wears)) })
            {
                Named(name).Select();
                yield return null; yield return null;
                var page = Panel;
                int drawn = 0;
                for (int k = 0; k < 20; k++) { yield return null; if (Panel != page) { drawn++; page = Panel; } }
                Check(drawn == 0, $"the cursor rests on {name}: the page is drawn again {drawn} times in 20 frames");
            }
            var piece = bag.pack.First(p => Wears(p) && SlotOf(p) == "head");
            int carried = bag.pack.Count;
            Named("背包" + NameOf(piece)).Select();
            yield return null;
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState(UnityEngine.InputSystem.Key.X));
            for (float until = Time.unscaledTime + 1.2f; Time.unscaledTime < until;) yield return null;
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return null; yield return null;
            Check(bag.pack.Count == carried - 1, $"keyboard: X held throws a piece down ({carried} → {bag.pack.Count} carried)");
            if (Page != "Gear") { Call("OpenGear"); yield return null; yield return null; }

            // a real click, held a few frames as a hand does: the hat off, then on again
            var real = InputSystem.devices.OfType<Mouse>().Where(m => m.enabled).ToArray();
            foreach (var m in real) InputSystem.DisableDevice(m);
            var mouse = InputSystem.AddDevice<Mouse>("gear click mouse");
            mouse.MakeCurrent();
            var hat = bag.worn.First(w => w.slot == "head");
            foreach (var side in new[] { "身上", "背包" })
            {
                var cell = Named(side + NameOf(hat));
                if (!cell) { Check(false, $"mouse: no {side}{NameOf(hat)} to click"); break; }
                var c = new Vector3[4];
                ((RectTransform)cell.transform).GetWorldCorners(c);
                Vector2 at = (c[0] + c[2]) / 2;
                foreach (bool down in new[] { false, true, false })
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(MouseButton.Left, down));
                    for (int k = 0; k < 5; k++) yield return null;
                }
                Check(bag.IsWorn(hat.id) == (side == "背包"), $"mouse: a click on {side}{NameOf(hat)} {(side == "背包" ? "puts it on" : "takes it off")}");
            }
            InputSystem.RemoveDevice(mouse);
            foreach (var m in real) InputSystem.EnableDevice(m);
            if (!bag.IsWorn(hat.id)) bag.PutOn(bag.pack.FindIndex(p => p.id == hat.id), HeroId);
            yield return null; yield return null;
        }
        string HeroId => FindAnyObjectByType<LevelDirector>().Player.Def.id;

        /// After the drop the cursor's cell may hold the next piece: only an emptied one is pressed again.
        IEnumerator PressAgain0(string slot)
        {
            Shoot("tab-" + slot);
            if (Cursor && Cursor.GetComponent<Button>()) yield break;
            yield return PressAgain("throwing down in tab " + slot);
        }
    }
}
#endif
