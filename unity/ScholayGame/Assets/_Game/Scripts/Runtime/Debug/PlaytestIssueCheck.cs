#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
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
    /// What the lead's play on a real machine asked for (12-27), pressed on a simulated keyboard in chapter 1's first room:
    /// 长按 J, 脱战疾跑, the 技能板 (what is left, left and right, 遗忘), the gear's question, an armour or a spirit taken off, the scope's
    /// way to a room not explored yet. Run by EditorTools.PlaytestIssuePlaytest.
    public sealed class PlaytestIssueCheck : MonoBehaviour
    {
        public static bool Requested, Done;
        public static string Report = "";
        readonly StringBuilder log = new();
        int fails;
        LanMenu menu;
        LevelDirector level;
        PlayerController p;
        TestDevices devices;
        WindupFilm film;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested || FindFirstObjectByType<PlaytestIssueCheck>()) return;
            Done = false; Report = "";
            var go = new GameObject("PlaytestIssueCheck");
            DontDestroyOnLoad(go);
            go.AddComponent<PlaytestIssueCheck>();
        }

        void Check(bool ok, string what) { if (!ok) fails++; Say((ok ? "PASS " : "FAIL ") + what); }
        void Say(string what) { log.AppendLine($"{(film ? film.Frames : 0),5} {what}"); Debug.Log("[Issues] " + what); }
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
        T Field<T>(string name) => (T)typeof(LanMenu).GetField(name, Any).GetValue(menu);
        void Call(string name) => typeof(LanMenu).GetMethod(name, Any).Invoke(menu, null);
        string Page => typeof(LanMenu).GetField("page", Any).GetValue(menu).ToString();
        Selectable Named(string name) => Field<RectTransform>("panel").GetComponentsInChildren<Selectable>().FirstOrDefault(c => c.name == name);
        static string Cursor => EventSystem.current && EventSystem.current.currentSelectedGameObject ? EventSystem.current.currentSelectedGameObject.name : "-";

        IEnumerator Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return null; yield return null; yield return null;
        }
        void Hold(params Key[] keys) => InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
        static IEnumerator Real(float seconds) { yield return new WaitForSecondsRealtime(seconds); }
        /// Seconds of game time under a pause too: the film's frames.
        IEnumerator Look(int frames) { for (int i = 0; i < frames; i++) yield return null; }

        /// The menu's page as it stands, drawn by a camera of its own: the film has the room and the HUD only.
        void Shoot(string name)
        {
            string to = Environment.GetEnvironmentVariable("SCHOLAY_FILM");
            if (string.IsNullOrEmpty(to)) return;
            var canvas = Field<Canvas>("canvas");
            var eye = new GameObject("shot").AddComponent<Camera>();
            eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = Color.black; eye.orthographic = true;
            var shot = new RenderTexture(1600, 900, 24);
            eye.targetTexture = shot;
            var mode = canvas.renderMode;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = eye; canvas.planeDistance = 1;
            eye.cullingMask = 1 << canvas.gameObject.layer;
            Canvas.ForceUpdateCanvases();
            eye.Render();
            RenderTexture.active = shot;
            var still = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            still.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); still.Apply();
            RenderTexture.active = null;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(to, name + ".png"), still.EncodeToPNG());
            canvas.renderMode = mode; canvas.worldCamera = null;
            Destroy(eye.gameObject); Destroy(shot); Destroy(still);
        }

        /// 440: the three ways a figure can stand on the floor: its own shape (画质高), the ellipse (中 and 低), nothing.
        IEnumerator Shadows()
        {
            int kind = FloorShadow.Kind; float dark = FloorShadow.Dark;
            foreach (string way in new[] { "shape", "ellipse", "none" })
            {
                FloorShadow.Kind = way == "ellipse" ? 1 : 2; FloorShadow.Dark = way == "none" ? 0f : dark;
                Say("440 " + way);
                p.Teleport(7f, 1.6f, 1f); level.SnapCamera();
                yield return Look(40);
                Hold(Key.D); yield return Look(50); Hold(); yield return Look(10);
            }
            FloorShadow.Kind = kind; FloorShadow.Dark = dark;
        }

        IEnumerator Start()
        {
            var run = Walk();
            var stack = new System.Collections.Generic.Stack<IEnumerator>();
            stack.Push(run);
            while (stack.Count > 0)
            {
                object step = null;
                try { if (!stack.Peek().MoveNext()) { stack.Pop(); continue; } step = stack.Peek().Current; }
                catch (Exception e) { Check(false, "stopped: " + e); break; }
                if (step is IEnumerator inner) { stack.Push(inner); continue; }
                yield return step;
            }
            if (film) film.End();
            yield return Real(1f);
            devices?.Dispose();
            log.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Report = log.ToString();
            Debug.Log("[Issues]\n" + Report);
            string to = Environment.GetEnvironmentVariable("SCHOLAY_FILM");
            if (!string.IsNullOrEmpty(to)) System.IO.File.WriteAllText(System.IO.Path.Combine(to, "steps.txt"), Report);
            Done = true;
        }

        IEnumerator Walk()
        {
            yield return Real(.3f);
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-issue-hero");
            string hero = at >= 0 && at + 1 < args.Length ? args[at + 1] : "gorilla";
            LanMenu.StartSolo(CharacterDef.Roster.FindIndex(h => h.id == hero));
            yield return PlaytestReadiness.Room("campa");
            var camp = FindAnyObjectByType<LevelDirector>();
            LevelDirector.StandAtExit(camp.Player, 1.2f);
            yield return PlaytestReadiness.Room("c1a", camp);
            level = FindAnyObjectByType<LevelDirector>();
            menu = FindAnyObjectByType<LanMenu>();
            p = level.Player;
            devices = new TestDevices("issues");
            Dev.SetGod(true); Dev.InfiniteAmmo = true;
            string to = Environment.GetEnvironmentVariable("SCHOLAY_FILM");
            if (!string.IsNullOrEmpty(to)) film = WindupFilm.Begin(to, 1280, 720, true);
            yield return Look(20);

            // 431: how long a full charge takes, and the rest after it
            Enemy.AiPaused = true;
            for (float until = Time.unscaledTime + 10; (level.EnemiesAlive == 0 || level.Story.Showing) && Time.unscaledTime < until;) { if (level.Story.Showing) level.Story.Skip(); yield return null; }
            var growth = level.SoloGrowth; var bag = LanMenu.LocalBag;
            Check(growth != null && bag != null && growth.Occupies, "the moves take the gear's attributes");
            int main = SkillLoadout.OpenRoute(hero);
            var lent = new GearAttrs(); for (int k = 0; k < 3; k++) lent[k] = 40;
            bag.RoomBoost = lent; GearBag.Version++; p.TickGearNow();
            for (int r = 0; r < RunSkillGrowth.Routes; r++) if (growth.Level(r, 0) == 0) level.StudySoloSkill(r, 0);   // 长按 J, and the gate before the first middle move
            yield return Look(30);
            yield return Charge(1); yield return Charge(2);

            for (float until = Time.unscaledTime + 60; !level.Cleared && Time.unscaledTime < until;)
            {
                if (level.Story.Showing) level.Story.Skip();
                else foreach (var enemy in Enemy.All.ToArray()) if (enemy.Alive) enemy.ApplyDamage(999999, new HitInfo { damage = 999999, type = HitType.Light }, null);
                yield return null;
            }
            Check(level.Cleared, "the first room is cleared");
            for (int i = 0; i < 90; i++) { if (level.Story.Showing) level.Story.Skip(); yield return null; }
            Enemy.AiPaused = false;

            // 433: a run held on speeds up once more
            const float left = 3f;
            p.Teleport(left, 1.6f, 1f); level.SnapCamera();
            yield return Look(10);
            Hold(Key.D);
            float from = Time.time, last = p.X, first = 0, best = 0;
            while (Time.time - from < 3.4f)
            {
                yield return null;
                float v = Time.deltaTime > 0 ? (p.X - last) / Time.deltaTime : 0; last = p.X;
                float t = Time.time - from;
                if (t > .8f && t < 1.3f) first = Mathf.Max(first, v);
                if (t > 2.4f) best = Mathf.Max(best, v);
            }
            Hold();
            yield return Look(20);
            Check(best > first * 1.2f && best < first * 1.4f, $"433 a run held on: {first:0.00} then {best:0.00} a second");

            yield return Shadows();

            // 432, 435, 436: the board
            for (int s = 1; s < 4; s++) { string why = growth.StudyBlock(hero, main, s); Check(level.StudySoloSkill(main, s), $"learns {StudyName(hero, main, s)} {why}"); }
            yield return Look(20);
            yield return Press(Key.P);
            Check(Page == "Study", "P opens the board");
            yield return Look(40);
            Shoot("板-剩余");
            var used = growth.Used; var have = bag.Attrs();
            string shown = string.Join(" ", Field<RectTransform>("panel").GetComponentsInChildren<Text>().Select(t => t.text).Where(t => int.TryParse(t, out _)));
            bool all = true; for (int r = 0; r < 3; r++) all &= (" " + shown + " ").Contains($" {Mathf.FloorToInt((float)(have[r] - used[r]) + 1e-4f)} ");
            Check(all, $"432 what is left is shown: has {have[0]}/{have[1]}/{have[2]}, taken {used[0]}/{used[1]}/{used[2]}, on the page {shown}");
            var row = Field<RectTransform>("panel").GetComponentsInChildren<Selectable>().Where(c => c.name.EndsWith(".a") || c.name.EndsWith(".b")).OrderBy(c => c.transform.position.x).ToArray();
            Say("the row: " + string.Join(" ", row.Select(c => c.name)));
            if (row.Length > 3)
            {
                row[0].Select(); yield return Look(8);
                int steps = 0;
                for (int i = 1; i < row.Length; i++) { yield return Press(Key.D); yield return Look(6); if (Cursor == row[i].name) steps++; }
                Check(steps == row.Length - 1, $"435 right walks the whole middle row ({steps} of {row.Length - 1}), ends on {Cursor}");
                for (int i = 1; i < row.Length; i++) { yield return Press(Key.A); yield return Look(3); }
                Check(Cursor == row[0].name, "435 and left walks back, on " + Cursor);
            }
            string ult = PracticeSkillBook.GuideId(hero, main, 3), core = PracticeSkillBook.GuideId(hero, main, 0);
            Named(core)?.Select(); yield return Look(12);
            Check(growth.ForgetBlock(main, 0) != null, "436 the core stays while moves stand on it: " + growth.ForgetBlock(main, 0));
            yield return Press(Key.Delete);
            Named(ult)?.Select(); yield return Look(20);
            double before = growth.Used[0] + growth.Used[1] + growth.Used[2];
            Shoot("板-选中终极");
            yield return Press(Key.Delete); yield return Look(30);
            Shoot("板-忘掉之后");
            double after = growth.Used[0] + growth.Used[1] + growth.Used[2];
            Check(growth.Level(main, 3) == 0 && after < before && Page == "Study", $"436 Del forgets the ultimate, taken {before} -> {after}");
            yield return Press(Key.Escape); yield return Look(20);
            Check(level.StudySoloSkill(main, 3), "learned again"); yield return Look(10);

            // 437: the gear asks before it takes a move back
            bag.worn.Clear(); bag.pack.Clear();
            var piece = DesignData.Current.gear.items.First(i => i.slot == "body" && i.type == "stat" && i.attr == Main(growth, main));
            bag.Add(piece, hero, "check"); GearBag.Version++; p.TickGearNow();
            var with = bag.Attrs(); used = growth.Used;
            for (int k = 0; k < 3; k++) lent[k] = Mathf.Max(0, (float)used[k] - (float)(with[k] - lent[k]));   // just enough with the piece on
            bag.RoomBoost = lent; GearBag.Version++; p.TickGearNow(); yield return Look(10);
            int[] levels = Enumerable.Range(0, 4).Select(s => growth.Level(main, s)).ToArray();
            Call("OpenGear"); yield return Look(20);
            var worn = Named("身上0") ?? Field<RectTransform>("panel").GetComponentsInChildren<Button>().FirstOrDefault(b => b.GetComponentsInChildren<Image>().Any(i => i.sprite && i.sprite.name == piece.icon));
            Say("worn cell: " + (worn ? worn.name : "none") + "; cells " + string.Join(" ", Field<RectTransform>("panel").GetComponentsInChildren<Button>().Select(b => b.name).Take(40)));
            typeof(LanMenu).GetMethod("WornClicked", Any).Invoke(menu, new object[] { 0 });
            yield return Look(50);
            Shoot("脱装确认");
            Check(Named("不换") && bag.worn.Count == 1, "437 taking it off asks first: " + string.Join("，", Field<RectTransform>("panel").Find("收回确认") is { } ask && ask ? ask.GetComponentsInChildren<Text>().Select(t => t.text) : new string[0]));
            yield return Press(Key.Escape); yield return Look(20);
            Check(!Named("不换") && bag.worn.Count == 1 && Page == "Gear", "437 Esc: nothing changed, the page stays");
            typeof(LanMenu).GetMethod("WornClicked", Any).Invoke(menu, new object[] { 0 }); yield return Look(20);
            yield return Press(Key.D); yield return Look(10);
            Check(Cursor == "照样换", "437 right goes to 照样换, on " + Cursor);
            yield return Press(Key.Enter); yield return Look(30);
            Check(bag.worn.Count == 0 && Enumerable.Range(0, 4).Any(s => growth.Level(main, s) < levels[s]), "437 a yes takes it off and the moves with it");
            yield return Press(Key.Escape); yield return Look(20);
            Check(Page == "Playing", "back in play: " + Page);

            // 438: the same move again
            for (int k = 0; k < 3; k++) lent[k] = 60;
            bag.RoomBoost = lent; GearBag.Version++; p.TickGearNow();
            if (hero == "gorilla") yield return Armour();
            if (hero == "zebra") yield return Spirit();

            // 434: the scope goes to a room not explored yet
            var s1 = CampaignState.Current;
            var goes = s1.MazeScopeTargets();
            Check(goes.Any(c => !s1.MazeIsCleared(c)), "434 rooms to go to: " + string.Join(" ", goes) + "; cleared " + string.Join(" ", s1.mazeCleared));
            yield return Press(Key.M); yield return Look(60);
            string pick = goes.FirstOrDefault(c => !s1.MazeIsCleared(c)), here = s1.MazeCell;
            Check(MazeMiniMap.Shown && MazeMiniMap.Steering, "434 the scope is up and picks: " + MazeMiniMap.Shown?.DevState);
            yield return Press(Key.J);
            for (float until = Time.unscaledTime + 20; CampaignState.Current.MazeCell == here && Time.unscaledTime < until;) yield return null;
            Check(CampaignState.Current.MazeCell != here, $"434 from {here} straight to {CampaignState.Current.MazeCell}");
            yield return Look(90);
        }

        static string StudyName(string hero, int route, int stage) => PracticeSkillBook.GuideId(hero, route, stage);
        static string Main(RunSkillGrowth g, int route) { var u = g.Used; int at = 0; for (int r = 1; r < 3; r++) if (u[r] > u[at]) at = r; return new[] { "int", "tech", "phys" }[at]; }

        IEnumerator Charge(int time)
        {
            Say("charge " + time);
            float from = Time.time, full = -1;
            Hold(Key.J);
            while (Time.time - from < 4.4f)
            {
                yield return null;
                if (full < 0 && p.RangedChargeProgress >= .995f) full = Time.time - from;
                if (full > 0 && Time.time - from > full + .8f) break;
            }
            Hold();
            if (time == 1) Check(Mathf.Abs(full - p.Def.chargeSeconds) < .12f, $"431 full after {full:0.00} s (set {p.Def.chargeSeconds})");
            else Check(full > p.Def.chargeSeconds + .2f, $"431 pressed again at once: full after {full:0.00} s, with the rest in it");
            yield return Look(time == 1 ? 8 : 60);
        }

        IEnumerator Armour()
        {
            var suit = ((BuckKit)p.Kit).Combat;
            string id = BuckArmour();
            var skill = p.Kit.PracticeSkill(id);
            DeveloperSkillAccess.DevCast = true;
            Check(p.UseSkillForTest(skill), "438 puts on " + id);
            yield return new WaitForSeconds(2.5f);
            Check(suit.FumboArmor != null, $"438 worn {suit.FumboArmor}: {suit.ArmorHp}/{suit.ArmorMax}");
            Say("439 walks and runs in it");
            Hold(Key.A); yield return new WaitForSeconds(2f); Hold(); yield return Look(10);
            Dev.SetGod(false); p.ApplyDamage(Mathf.RoundToInt(suit.ArmorMax * .4f), new HitInfo { tick = true }, null); Dev.SetGod(true);
            int left = suit.ArmorHp;
            Check(p.UseSkillForTest(skill), "438 the same move again");
            yield return new WaitForSeconds(1.2f);
            Check(suit.FumboArmor == null && skill.CooldownLeft < 3f, $"438 off, ready again in {skill.CooldownLeft:0.0} s");
            yield return new WaitForSeconds(2f);
            Check(p.UseSkillForTest(skill), "438 on once more");
            yield return new WaitForSeconds(2f);
            Check(Mathf.Abs(suit.ArmorHp - left) <= 1, $"438 with what was left in it: {suit.ArmorHp} of {suit.ArmorMax}, was {left}");
            p.UseSkillForTest(skill);
            yield return new WaitForSeconds(1.5f);
            DeveloperSkillAccess.DevCast = false;
        }
        static string BuckArmour() => "gorilla.fumbo.ride.a";

        IEnumerator Spirit()
        {
            DeveloperSkillAccess.DevCast = true;
            int spirits = Enumerable.Range(0, RunSkillGrowth.Routes).First(r => StudyName("zebra", r, 1).Contains("transform"));
            for (int st = 1; st < 4; st++) Check(level.StudySoloSkill(spirits, st), "learns " + StudyName("zebra", spirits, st));
            yield return new WaitForSeconds(.5f);
            var back = p.Skills.Where(k => k != null && k.turnBack != null).ToArray();
            Check(back.Length == 3, "438 three spirits turn back: " + string.Join(" ", back.Select(b => b.id)));
            foreach (var skill in back)
            {
                Check(p.UseSkillForTest(skill), "438 " + skill.id);
                yield return new WaitForSeconds(3.2f);
                Check(skill.WaitingForEnd, $"438 {skill.id} is on");
                Check(p.UseSkillForTest(skill), $"438 {skill.id} again");
                yield return new WaitForSeconds(2f);
                Check(!skill.WaitingForEnd, $"438 {skill.id} is off");
            }
            DeveloperSkillAccess.DevCast = false;
        }
    }
}
#endif
