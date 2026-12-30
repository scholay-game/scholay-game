#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// JSON API behind the developer panel window (runs on the main thread, see DevServer).
    ///   GET /api/state            everything the panel shows
    ///   GET /api/tuning           tunable values grouped (characters, general, enemy)
    ///   GET /api/do?a=ACTION&...  change something; returns {"ok":true|false,"msg":...}
    public static class DevApi
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Handle(string path, Dictionary<string, string> q)
        {
            switch (path)
            {
                case "/api/state": return State();
                case "/api/tuning": return TuningJson();
                case "/api/do": return Do(q);
                default: return "{\"error\":\"unknown\"}";
            }
        }

        static LevelDirector Level => Object.FindFirstObjectByType<LevelDirector>();

        // ---------------------------------------------------------------- JSON helpers
        public static string Str(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': break;
                    default: if (c < 32) sb.Append(' '); else sb.Append(c); break;
                }
            }
            return sb.Append('"').ToString();
        }

        static string Num(float v) => float.IsNaN(v) || float.IsInfinity(v) ? "0" : v.ToString("0.####", Inv);
        static string B(bool v) => v ? "true" : "false";

        // ---------------------------------------------------------------- state
        static string State()
        {
            var sb = new StringBuilder("{");
            var lvl = Level;
            var p = lvl ? lvl.Player : null;
            var run = RunState.Current;
            sb.Append("\"fps\":").Append(Num(DevMode.Fps));
            sb.Append(",\"speed\":").Append(Num(Dev.TimeScale));
            sb.Append(",\"paused\":").Append(B(Dev.Paused));
            sb.Append(",\"flags\":{\"god\":").Append(B(Dev.God)).Append(",\"ammo\":").Append(B(Dev.InfiniteAmmo)).Append(",\"nocd\":").Append(B(Dev.NoCooldown)).Append(",\"ragelock\":").Append(B(Dev.RageLock)).Append(",\"endless\":").Append(B(Dev.Endless))
              .Append(",\"hitboxes\":").Append(B(Dev.ShowHitboxes)).Append(",\"keys\":").Append(B(Dev.ShowInput))
              .Append(",\"weaponmounts\":").Append(B(Dev.ShowWeaponMounts)).Append(",\"freeze\":").Append(B(Enemy.AiPaused)).Append('}');
            if (Dev.ShowWeaponMounts) sb.Append(",\"weaponMountText\":").Append(Str(DevMode.WeaponMountText));
            sb.Append(",\"tuningSource\":").Append(Str(Tuning.LastLoadSource));
            sb.Append(",\"tuningChanged\":").Append(Tuning.ChangedCount);
            sb.Append(",\"characters\":[");
            for (int i = 0; i < CharacterDef.Roster.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Str(CharacterDef.Roster[i].displayName)); }
            sb.Append(']');
            sb.Append(",\"developerCharacterIndex\":").Append(CharacterSelection.DeveloperCharacterIndex);
            sb.Append(",\"characterOccupancy\":[");
            for (int i = 0; i < CharacterDef.Roster.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Str(CharacterSelection.Occupancy(i)));
            }
            sb.Append(']');
            if (p)
            {
                sb.Append(",\"player\":{\"index\":").Append(p.CharIndex)
                  .Append(",\"id\":").Append(Str(p.Def.id))
                  .Append(",\"name\":").Append(Str(p.Def.displayName))
                  .Append(",\"weapon\":").Append(Str(p.Def.weaponName))
                  .Append(",\"state\":").Append(Str(p.State.ToString()))
                  .Append(",\"hp\":").Append(p.Hp).Append(",\"maxHp\":").Append(p.maxHp)
                  .Append(",\"ammo\":").Append(p.Ammo).Append(",\"maxAmmo\":").Append(p.Def.ammo)
                  .Append(",\"depth\":").Append(Num(p.Body.depth)).Append(",\"height\":").Append(Num(p.Body.height))
                  .Append(",\"facing\":").Append(Num(p.Facing))
                  .Append(",\"airShots\":").Append(p.AirShotsThisJump).Append(",\"maxAirShots\":").Append(PlayerController.MaxAirShots)
                  .Append(",\"supply\":").Append(p.Supply != null ? p.Supply.SupplyRemaining : 0)
                  .Append(",\"form\":").Append(Str(p.Forms.Current?.name))
                  .Append(",\"kit\":").Append(Str(p.Kit?.Title))
                  .Append(",\"page\":").Append(p.Page)
                  .Append(",\"skills\":[");
                var skills = p.Skills;
                if (skills != null)
                    for (int i = 0; i < skills.Count; i++)
                    {
                        var sk = skills[i];
                        if (i > 0) sb.Append(',');
                        if (sk == null) { sb.Append("null"); continue; }   // a slot with no skill learned yet
                        sb.Append("{\"name\":").Append(Str(sk.name)).Append(",\"desc\":").Append(Str(sk.Describe()))
                          .Append(",\"cd\":").Append(Num(sk.CooldownLeft)).Append(",\"uses\":").Append(sk.Uses)
                          .Append(",\"why\":").Append(Str(sk.blocked?.Invoke())).Append('}');
                    }
                sb.Append("],\"stats\":{");
                bool first = true;
                foreach (Stat st in System.Enum.GetValues(typeof(Stat)))
                {
                    if (!first) sb.Append(','); first = false;
                    sb.Append(Str(StatNames.Get(st))).Append(':').Append(Num(p.Stats.Get(st)));
                }
                sb.Append("}}");
            }
            sb.Append(",\"enemies\":").Append(lvl ? lvl.EnemiesAlive : 0);
            sb.Append(",\"room\":").Append(Str(lvl ? lvl.CurrentRoom : null));
            {   // the maze (single-player campaign): where the party is, what it has cleared and sees, the doors here
                var cs = CampaignState.Current;
                if (lvl && lvl.CampaignMode && cs.UsesMaze)
                {
                    sb.Append(",\"maze\":{\"chapter\":").Append(cs.chapter).Append(",\"seed\":").Append(cs.mazeSeed)
                      .Append(",\"cell\":").Append(Str(cs.MazeCell)).Append(",\"code\":").Append(Str(cs.MazeCode(cs.MazeCell)))
                      .Append(",\"kind\":").Append(Str(lvl.Node.kind.ToString())).Append(",\"revisit\":").Append(lvl.Node.revisit ? "true" : "false")
                      .Append(",\"interlude\":").Append(cs.mazeInterlude ? "true" : "false")
                      .Append(",\"boss\":").Append(Str(cs.Dealt.boss)).Append(",\"cleared\":").Append(cs.mazeCleared.Count)
                      .Append(",\"seen\":").Append(cs.MazeSeen().Count).Append(",\"doors\":[");
                    bool first = true;
                    foreach (var d in cs.MazeOpenDoors())
                    {
                        if (!first) sb.Append(','); first = false;
                        sb.Append("{\"side\":").Append(Str(d.side.ToString())).Append(",\"to\":").Append(Str(d.to))
                          .Append(",\"code\":").Append(Str(cs.MazeCode(d.to))).Append('}');
                    }
                    sb.Append("]}");
                }
            }
            sb.Append(",\"enemyAt\":[");   // where the living enemies stand (x, depth): framing checks
            bool firstEnemy = true;
            foreach (var e in Enemy.All)
            {
                if (!e || !e.Alive) continue;
                if (!firstEnemy) sb.Append(','); firstEnemy = false;
                sb.Append('[').Append(Num(e.X)).Append(',').Append(Num(e.Depth)).Append(']');
            }
            sb.Append(']');
            var camera = Camera.main;
            if (camera) sb.Append(",\"camera\":[").Append(Num(camera.transform.position.x)).Append(',').Append(Num(camera.transform.position.y)).Append(']');
            if (run != null)
            {
                var d = run.Data;
                sb.Append(",\"run\":{\"currency\":").Append(d.Currency)
                  .Append(",\"dropped\":").Append(d.Dropped != null ? d.Dropped.amount : 0)
                  .Append(",\"treasures\":[");
                for (int i = 0; i < d.Treasures.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Str(d.Treasures[i].name)); }
                sb.Append("],\"reagents\":[");
                for (int i = 0; i < d.Reagents.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    var (def, n) = d.Reagents[i];
                    sb.Append(def != null ? $"{{\"name\":{Str(def.name)},\"count\":{n}}}" : "null");
                }
                sb.Append("]}");
            }
            // catalogs for the buttons
            sb.Append(",\"treasureList\":[");
            bool f2 = true;
            foreach (var it in ItemCatalog.All) if (it.kind == ItemKind.Treasure) { if (!f2) sb.Append(','); f2 = false; sb.Append($"{{\"id\":{Str(it.id)},\"name\":{Str(it.name)},\"desc\":{Str(it.Describe())}}}"); }
            sb.Append("],\"reagentList\":[");
            f2 = true;
            foreach (var it in ItemCatalog.All) if (it.kind == ItemKind.Reagent) { if (!f2) sb.Append(','); f2 = false; sb.Append($"{{\"id\":{Str(it.id)},\"name\":{Str(it.name)},\"desc\":{Str(it.Describe())}}}"); }
            sb.Append("],\"statusList\":[");
            f2 = true;
            foreach (var st in StatusDef.All)
            {
                if (st == StatusDef.Regen || st == StatusDef.Fury || st == StatusDef.Frozen) continue;
                if (!f2) sb.Append(','); f2 = false;
                sb.Append($"{{\"id\":{Str(st.id)},\"name\":{Str(st.name)}}}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        // ---------------------------------------------------------------- tuning
        static string TuningJson()
        {
            var groups = new List<string> { "rhino", "gorilla", "giraffe", "zebra", "global", "enemy" };
            var titles = new Dictionary<string, string> { { "global", "通用：跳跃、跳射、闪避、随从" }, { "enemy", "小怪（新刷出来的生效）" } };
            foreach (var c in CharacterDef.Roster) titles[c.id] = $"{c.displayName} · {c.weaponName}";
            var sb = new StringBuilder("{\"changed\":").Append(Tuning.ChangedCount).Append(",\"source\":").Append(Str(Tuning.LastLoadSource)).Append(",\"groups\":[");
            for (int g = 0; g < groups.Count; g++)
            {
                if (g > 0) sb.Append(',');
                sb.Append("{\"id\":").Append(Str(groups[g])).Append(",\"title\":").Append(Str(titles[groups[g]])).Append(",\"params\":[");
                bool first = true;
                foreach (var prm in Tuning.All)
                {
                    if (prm.group != groups[g]) continue;
                    if (!first) sb.Append(','); first = false;
                    sb.Append("{\"key\":").Append(Str(prm.key)).Append(",\"label\":").Append(Str(prm.label))
                      .Append(",\"min\":").Append(Num(prm.min)).Append(",\"max\":").Append(Num(prm.max))
                      .Append(",\"value\":").Append(Num(prm.Value)).Append(",\"def\":").Append(Num(prm.defaultValue))
                      .Append(",\"int\":").Append(B(prm.isInt)).Append(",\"changed\":").Append(B(prm.Changed)).Append('}');
                }
                sb.Append("]}");
            }
            return sb.Append("]}").ToString();
        }

        // ---------------------------------------------------------------- actions
        static System.Collections.IEnumerator TapJ(PlayerController p)
        {
            p.autoFire = true; yield return null; yield return null; p.autoFire = false;
        }

        static System.Collections.IEnumerator CastFlashStress(Vector3 hero, bool fresh)
        {
            bool was = FxBurst.Cast;
            for (float until = Time.time + 6f; Time.time < until;)
            {
                for (int i = 0; i < 8; i++)
                {
                    var at = hero + new Vector3(UnityEngine.Random.Range(-1f, 9f), UnityEngine.Random.Range(.5f, 3.5f), 0f);
                    float width = new[] { .7f, 1.2f, 2f, 3.2f }[i % 4];
                    if (fresh) { FxBurst.Cast = true; FxBurst.Flash(at, 6000, width, Color.white); FxBurst.Cast = was; }
                    else FxClip.Play("spell-flash", at, 6000, width: width, tint: Color.white, seconds: .3f);
                }
                yield return new WaitForSeconds(.1f);
            }
        }

        static System.Collections.IEnumerator CastFlashRows(Vector3 hero)
        {
            float[] widths = { .7f, 1.2f, 2f, 3.2f };
            Color[] inks = { new Color32(255, 214, 128, 255), new Color32(130, 224, 245, 255), new Color32(255, 150, 54, 255), Color.white };
            bool was = FxBurst.Cast;
            for (int round = 0; round < 5; round++)
            {
                for (int i = 0; i < 4; i++)
                {
                    var at = hero + new Vector3(1.8f + i * 2.3f, 0f, 0f);
                    FxClip.Play("spell-flash", at + Vector3.up * 3.4f, 6000, width: widths[i], tint: inks[i], seconds: .3f);
                    FxBurst.Cast = true; FxBurst.Flash(at + Vector3.up * 1f, 6000, widths[i], inks[i]); FxBurst.Cast = was;
                }
                yield return new WaitForSeconds(.9f);
            }
        }

        static System.Collections.IEnumerator HoldJ(PlayerController p, float seconds)
        {
            p.autoFire = true; yield return new WaitForSeconds(seconds); p.autoFire = false;
        }

        /// `hold`: seconds to keep it down (0: two frames).
        static System.Collections.IEnumerator PressKey(UnityEngine.InputSystem.Keyboard kb, UnityEngine.InputSystem.Key key, float hold = 0f)
        {
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(key));
            yield return null; yield return null;
            for (float until = Time.unscaledTime + hold; Time.unscaledTime < until;)
            {   // again every frame: the real keyboard's own events (someone types on this machine) would let it go
                if (!kb.enabled) UnityEngine.InputSystem.InputSystem.EnableDevice(kb);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(key));
                yield return null;
            }
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState());
        }

        static System.Collections.IEnumerator PressPad(UnityEngine.InputSystem.Gamepad pad, UnityEngine.InputSystem.LowLevel.GamepadButton button)
        {
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(pad, new UnityEngine.InputSystem.LowLevel.GamepadState().WithButton(button));
            yield return null; yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(pad, new UnityEngine.InputSystem.LowLevel.GamepadState());
        }

        /// The loading cards: every picture is there, and drawn 3000 times over the three playthroughs none is one the
        /// player has not reached and none comes twice running.
        static bool LoadingCardsHold(out string note)
        {
            var cards = DesignData.Current.loading.cards;
            foreach (var c in cards)
                if (!UnityEngine.Resources.Load<UnityEngine.Sprite>("Sprites/" + c.picture)) { note = $"{c.id}: no picture {c.picture}"; return false; }
            var early = new HashSet<string>();
            for (int i = 0, run = 1; run <= 3; run++)
                for (int chapter = 1; chapter <= 7; chapter++)
                {
                    string last = null;
                    for (int n = 0; n < 143; n++, i++)
                    {
                        var c = LoadingScreen.Draw(cards, last, run, chapter);
                        if (c == null) { note = $"run {run} chapter {chapter}: no card"; return false; }
                        if (!c.OpenAt(run, chapter) || c.id == last) { note = $"run {run} chapter {chapter}: {c.id} after {last}"; return false; }
                        last = c.id;
                        if (run == 1 && chapter == 1) early.Add(c.id);
                    }
                }
            note = $"{cards.Length} cards hold; first chapter: {string.Join(", ", early)}; next: {LoadingScreen.Card?.id}";
            return true;
        }

        static string Ok(bool ok, string msg = null) => "{\"ok\":" + B(ok) + (msg != null ? ",\"msg\":" + Str(msg) : "") + "}";

        static string Do(Dictionary<string, string> q)
        {
            q.TryGetValue("a", out var a);
            q.TryGetValue("v", out var v);
            q.TryGetValue("k", out var key);
            float fv = 0f;
            if (v != null) float.TryParse(v, NumberStyles.Float, Inv, out fv);
            var lvl = Level;
            var p = lvl ? lvl.Player : null;
            var run = RunState.Current;
            var dm = DevMode.Instance;
            switch (a)
            {
                case "god": Dev.God = !Dev.God; return Ok(true);
                case "ammo": Dev.InfiniteAmmo = !Dev.InfiniteAmmo; return Ok(true);
                case "ammoaffix":   // 3b bullet affixes by hand, no gear needed: ?a=ammoaffix&k=fire&v=2 (v=0 takes it off), k=clear takes all off
                {
                    if (!p) return Ok(false);
                    var ammo = p.Rounds;
                    if (key == "clear") ammo.Dev.Clear();
                    else if (AmmoAffixes.TryParse(key ?? "", out var affix))
                    {
                        int level = Mathf.Max(0, Mathf.RoundToInt(fv));
                        if (level == 0) ammo.Dev.Remove(affix); else ammo.Dev[affix] = level;
                    }
                    else return Ok(false, "k = pierce / homing / bounce / split / explode / fire / ice / shock / clear");
                    ammo.Reset();
                    return Ok(true, string.Join("，", ammo.Active().ConvertAll(x => AmmoAffixes.NameOf(x.affix) + x.level)));
                }
                case "affixfoes":   // targets that do not die, for looking at the affixes: v of them ahead over the depth lines, k = how near
                {
                    if (!p || !lvl) return Ok(false);
                    p.ClearFollowers();
                    int n = Mathf.Clamp(Mathf.RoundToInt(fv), 1, 8);
                    float near = key != null && float.TryParse(key, NumberStyles.Float, Inv, out var kn) ? kn : 3f;   // k = the first one's distance
                    for (int i = 0; i < n; i++)
                        lvl.SpawnEnemy(Mathf.Clamp(p.X + p.Facing * (near + 1.1f * i), LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX),
                            p.Depth + (i % 3 - 1) * .45f, 99999);
                    return Ok(true);
                }
                case "nocd":
                    Dev.NoCooldown = !Dev.NoCooldown;
                    if (Dev.NoCooldown && p && p.Skills != null) foreach (var sk in p.Skills) sk.ReadyAt = 0f;
                    return Ok(true);
                case "skill":
                    if (!p) return Ok(false);
                    var said = new List<string>();
                    System.Action<string> listen = m => said.Add(m);
                    p.Notice += listen;
                    bool used = p.UseSkill(Mathf.RoundToInt(fv));
                    p.Notice -= listen;
                    return Ok(used, said.Count > 0 ? said[0] : null);
                case "hitboxes": Dev.ShowHitboxes = !Dev.ShowHitboxes; return Ok(true);
                case "weaponmounts": Dev.ShowWeaponMounts = !Dev.ShowWeaponMounts; return Ok(true);
                case "keys": Dev.ShowInput = !Dev.ShowInput; return Ok(true);
                case "freeze": Enemy.AiPaused = !Enemy.AiPaused; return Ok(true);
                case "speed": DevMode.SetSpeed(fv); return Ok(true);
                case "pause": DevMode.SetPaused(!Dev.Paused); return Ok(true);
                case "step": DevMode.StepFrame(); return Ok(true);
                case "spawn1": return Ok(dm && dm.SpawnAhead());
                case "endless": Dev.Endless = !Dev.Endless; return Ok(true, Dev.Endless ? "无尽刷怪：开" : "无尽刷怪：关（场上的怪还在）");
                case "loadcard":   // 加载卡: ?a=loadcard&k=<card id>: that card up for 6 seconds; no k: the next one drawn, and 3000 draws checked
                    return string.IsNullOrEmpty(key) ? Ok(LoadingCardsHold(out var cardNote), cardNote) : Ok(LoadingScreen.Preview(key), "没有这张卡，或者正在加载");
                case "campaign":   // v = chapter 1..6, 7 = playthrough final, 8 = hidden fight, 0 = hub; k = playthrough
                {
                    int pt = 0; if (key != null) int.TryParse(key, out pt);
                    CampaignState.JumpTo(Mathf.RoundToInt(fv), pt);
                    if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == LanMenu.LobbyScene)
                    {   // from the title menu: start a solo run the way the menu does (hero=<roster index>, default 牛犀犀)
                        int hero = q.TryGetValue("hero", out var h) && int.TryParse(h, out var hi) ? hi : 0;
                        LanMenu.StartSolo(hero);
                        return Ok(true, "从菜单出发");
                    }
                    UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                    return Ok(true, "跳转中");
                }
                case "roomart":   // ?a=roomart&k=c1b: show another painted room around the current fight (art checks)
                    return Ok(lvl && lvl.DevShowRoomArt(key), key);
                case "fishact":   // ?a=fishact[&k=t3][&v=<catches>]: the hero's fishing acts in a row, at chapter 3's painted pool (after roomart k=c3b) or on its quay (after roomart k=t3)
                    return FishingRehearsal.Begin(p, key, (int)fv) ? Ok(true) : Ok(false, "没有主角，或这个主角还没有钓鱼的动作");
                case "campwalk":   // the painted camp on foot: every spot reached, every fence held (the result is in the console)
                    if (!lvl || !Camp.Here || !p) return Ok(false, "不在营地里");
                    CampWalkCheck.Begin(lvl);
                    return Ok(true);
                case "summonwalk":   // this hero's summons across the camp's river: walkers round by the bridge, flyers over (console)
                    if (!lvl || !Camp.Here || !p) return Ok(false, "不在营地里");
                    SummonWalkCheck.Begin(lvl);
                    return Ok(true);
                case "campaignreset":
                    CampaignState.Reset();
                    UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                    return Ok(true, "存档已清空，回到一周目开头");
                case "mazego":   // ?a=mazego&k=Up|Right|Down|Left: clear the room and walk into that door (maze rooms)
                {
                    if (!lvl || !lvl.MazeDoorsActive || !p) return Ok(false, "不在迷宫房间里");
                    if (!System.Enum.TryParse<CampaignState.MazeSide>(key, out var side)) return Ok(false, "k = Up/Right/Down/Left");
                    if (!CampaignState.Current.MazeOpenDoors().Exists(d => d.side == side)) return Ok(false, "这一侧没有门");
                    lvl.ClearEnemies(); lvl.OpenExit();
                    var spot = LevelDirector.MazeDoorSpot(side);
                    p.Teleport(spot.x, spot.y, 1f);
                    return Ok(true, "往" + CampaignState.SideName[(int)side] + "走");
                }
                case "mazeshift":   // ?a=mazeshift&k=open|close|both&v=1: change this room's doors now (v=0: ask for it as a chapter
                {                   // trigger does: it happens once the room is clear)
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze) return Ok(false, "不在迷宫里");
                    string what = string.IsNullOrEmpty(key) ? "open" : key;
                    if (fv < .5f) return Ok(cs.MazeDecide(what), cs.Layout.pending != "" ? "记下了，这间房清完就变：" + cs.Layout.pending : "没有这种变化");
                    bool done = lvl.RunMazeShift(what, out var why);
                    return Ok(done, why);
                }
                case "mazejump":   // ?a=mazejump&k=r,c: the party is in that room now (the scene reloads there; pictures)
                {
                    var js = CampaignState.Current;
                    if (!lvl || !js.UsesMaze || LanSession.Active) return Ok(false, "不在单人迷宫里");
                    if (!js.MazeRoomCells().Contains(key)) return Ok(false, "没有这间房：" + string.Join(" ", js.MazeRoomCells()));
                    js.mazeCell = key; js.mazeEnteredBy = -1; js.Save();
                    UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                    return Ok(true, key + " " + js.MazeCode(key));
                }
                case "mazedoor":   // ?a=mazedoor&k=r,c&v=0|1: the door from this room to that neighbour stands shut (0) or as designed (1); pictures
                {
                    var ds = CampaignState.Current;
                    if (!lvl || !ds.UsesMaze) return Ok(false, "不在迷宫里");
                    string pair = MazeLayout.Pair(ds.MazeCell, key);
                    ds.Layout.shut.Remove(pair);
                    if (fv < .5f) { if (!ds.MazeDesignCorridor(ds.MazeCell, key)) return Ok(false, "设计里没有这条走廊"); ds.Layout.shut.Add(pair); }
                    lvl.RelayMazeDoors();
                    return Ok(true, string.Join(" ", ds.MazeDoors(ds.MazeCell).ConvertAll(d => d.side + ">" + d.to)));
                }
                case "sidewalk":   // ?a=sidewalk&v=0|1: side doors left sideways, out of the picture (the lead's sample, 12-22)
                    DoorWalk.Sideways = fv > .5f;
                    DoorWalk.SideWallX = key != null && float.TryParse(key, out float wallX) ? LevelDirector.RoomMinX + wallX : float.NaN;   // k = the doorway in the side wall, units from the end
                    return Ok(true, DoorWalk.Sideways ? "侧身走出" : "背身走进门");
                case "sideway":   // ?a=sideway&v=0–4[&k=Left|Right|Up|Down,right|post|hang|front|sealed,dark|set]: arrow boards on the side doors, the dark and a post in their place, both (k: the end without a door), or the room ends painted anew (4: k = a side more, the right end's picture, out by the dark)
                    SideWay.Now = (SideWay.Way)Mathf.Clamp(Mathf.RoundToInt(fv), 0, 4);
                    SideWay.Extra.Clear(); SideWay.Set = false; SideWay.Board = "right"; SideWay.ByDark = false; SideWay.LeftLook = 0; SideWay.LeftBreath = SideWay.SignBreath = 0f;
                    foreach (var word in (key ?? "").Split(','))
                        if (word is "right" or "front" or "post" or "hang" or "lean" or "sealed") SideWay.Board = word;
                        else if (word == "set") (SideWay.Set, SideWay.LeftBreath, SideWay.SignBreath) = (true, SideWay.Clear, SideWay.Slight);   // every room its own
                        else if (word == "dark") SideWay.ByDark = true;
                        else if (word is "breath1" or "breath2") SideWay.LeftBreath = word[6] == '1' ? SideWay.Slight : SideWay.Clear;
                        else if (word == "signbreath") SideWay.SignBreath = SideWay.Slight;
                        else if (word is "frame1" or "frame2") SideWay.LeftLook = word[5] - '0';
                        else if (System.Enum.TryParse<CampaignState.MazeSide>(word, out var bare)) SideWay.Extra.Add(bare);
                    SideWay.ByDark = SideWay.Shut || SideWay.ByDark && !SideWay.Barred;   // barriers and the dark never stand together
                    DoorWalk.Sideways = SideWay.Now == SideWay.Way.Dark; DoorWalk.SideWallX = float.NaN;
                    if (lvl) lvl.DevRelayDoors();
                    return Ok(true, "侧门 " + SideWay.Now);
                case "postlamp":   // ?a=postlamp&k=strength|reach|falloff|people|low|onpeople|redglass|redlamp&v=: the light the lamps on the posts throw
                    if (key == "redglass") PostLamp.RedGlass = fv; else if (key == "redlamp") PostLamp.RedLamp = fv; else if (key == "strength") PostLamp.Strength = fv; else if (key == "reach") PostLamp.Reach = fv; else if (key == "falloff") PostLamp.Falloff = fv;
                    else if (key == "people") PostLamp.People = fv; else if (key == "low") PostLamp.Low = fv; else if (key == "onpeople") PostLamp.OnPeople = fv;
                    if (lvl) lvl.DevRelayDoors();
                    return Ok(true, key + " " + fv);
                case "doorlight":   // ?a=doorlight&k=red|yellow|green,Left|Right|Up|Down|All: this side's lamps as if such a room lay behind it; k empty: as it is
                {
                    var part = (key ?? "").Split(',');
                    if (fv > 0f) DoorLight.GreenDown = fv;
                    DoorLight.TryKind = part[0] == "red" ? DoorLight.Kind.Boss : part[0] == "green" ? DoorLight.Kind.Safe : DoorLight.Kind.Unknown;
                    DoorLight.TrySide = part.Length > 1 && System.Enum.TryParse<CampaignState.MazeSide>(part[1], out var trySide) ? trySide : null;
                    DoorLight.TryAll = part.Length > 1 && part[1] == "All";
                    return Ok(true, part[0] + " " + key);
                }
                case "mazelook":   // ?a=mazelook&k=Up|Right|Down|Left: the hero stands by that side's door and the camera goes there (pictures)
                {
                    if (!lvl || !p || !System.Enum.TryParse<CampaignState.MazeSide>(key, out var look)) return Ok(false, "k = Up/Right/Down/Left");
                    var at = LevelDirector.MazeDoorSpot(look);
                    // beside the door, outside its reach (a cleared room's door takes whoever stands in it)
                    float dx = look == CampaignState.MazeSide.Left ? 3.2f : look == CampaignState.MazeSide.Right ? -3.2f : 2.6f;
                    float dy = look == CampaignState.MazeSide.Up ? -.6f : look == CampaignState.MazeSide.Down ? 1.4f : 0f;
                    p.Teleport(at.x + dx, Mathf.Clamp(at.y + dy, DepthBody.MinDepth, DepthBody.MaxDepth), dx > 0 ? -1f : 1f);
                    lvl.SnapCamera();
                    return Ok(true, at + " " + lvl.CurrentRoom);
                }
                case "mazearm":   // ?a=mazearm: decide this room's pair of doors now, as a trigger room does when the party walks in
                {
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze) return Ok(false, "不在迷宫里");
                    bool armed = MazeTriggerRoom.Armed(cs) || MazeTriggerRoom.Arm(lvl);
                    return Ok(armed, $"开 {cs.Layout.planOpen}");
                }
                case "mazebout":   // ?a=mazebout[&k=red|blue]: chapter 2's boxing ring now (k unset: as the seed says)
                {
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze) return Ok(false, "不在迷宫里");
                    bool red = key == "red" || (key != "blue" && MazeBout.RedWins(cs));
                    if (!MazeTriggerRoom.Armed(cs) && !MazeTriggerRoom.Arm(lvl)) return Ok(false, "这间房没有能开的门");
                    return Ok(MazeBout.Play(cs, red, lvl), cs.Layout.pending);
                }
                case "turing":   // ?a=turing: chapter 4's Turing test in this room now; &k=left|right names a booth
                {
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze) return Ok(false, "不在迷宫里");
                    if (key == "left" || key == "right")
                    {
                        var spot = MazeTuring.Spot(key == "left" ? 0 : 1);
                        if (spot == null || !p) return Ok(false, "这间没有图灵测试");
                        MazeTuring.Current.Line = System.Math.Max(MazeTuring.Current.Line, 3);
                        p.Teleport(spot.Value.x, spot.Value.y, 1f);
                        return Ok(MazeTuring.Interact(p), MazeTuring.Describe());
                    }
                    MazeTuring.TestHere = true;
                    var t = MazeTuring.Build(lvl);
                    MazeTuring.TestHere = false;
                    return Ok(t, MazeTuring.Describe());
                }
                case "oracle":   // ?a=oracle: chapter 6's sun oracle decides now (any chapter), as halfway through a fight
                {
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze) return Ok(false, "不在迷宫里");
                    if (!MazeTriggerRoom.Armed(cs) && !MazeTriggerRoom.Arm(lvl)) return Ok(false, "这间房没有能开的门");
                    bool light = key == "light" || (key != "shade" && MazeMind.Oracle(cs) == MazeShifts.Open);
                    return Ok(MazeMind.Decide(cs, light, lvl), cs.Layout.pending);
                }
                case "onezi":   // ?a=onezi: chapter 5's Onezi waits before this room's trigger door, its key on his back (any room)
                {
                    // &k=run[&v=seconds]: he runs now (with so long left); &k=kill: struck down; alone: put him there
                    if (!lvl) return Ok(false, "不在关卡里");
                    var cs = CampaignState.Current;
                    Enemy o = null;
                    foreach (var e in Enemy.All) if (e && e.Living && e.GetComponent<MazeOnezi>()) o = e;
                    if (key == "state")   // &k=state: only read where the run stands for him
                        return Ok(true, $"fight {MazeOnezi.FightNumber(cs)} of {cs.MazeCell}, his from fight {MazeOnezi.RoomOf(cs)}, first-time fight room {lvl.MazeShiftRoom}, cleared {lvl.Cleared}, enemies {lvl.EnemiesAlive}, he is {(o ? "here" : "not here")}, door {lvl.MazePlanSide}, used {string.Join(" ", cs.Layout.used)}");
                    if (!o)
                    {
                        if (cs.UsesMaze && !MazeTriggerRoom.Armed(cs)) MazeTriggerRoom.Arm(lvl);
                        o = MazeOnezi.Spawn(lvl);
                    }
                    if (!o) return Ok(false, "");
                    if (key == "run" || fv > 0f) MazeOnezi.DevRun(o, fv);
                    if (key == "kill") DamageSystem.Deal(new DamagePacket { attacker = lvl.Player, owner = lvl.Player, min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, o);
                    return Ok(true, $"{o.hp}/{o.maxHp} hp at {o.Body.x:0.0},{o.Body.depth:0.0}, door {lvl.MazePlanSide}, {MazeOnezi.LeftOf(o):0.0} s left");
                }
                case "mazeluck":   // ?a=mazeluck&k=good|bad|seed: how chapter 2's bout and chapter 6's sun end when a room is won
                    MazeBout.Fixed = key == "good" ? 1 : key == "bad" ? -1 : 0;
                    MazeMind.Oracle = key == "good" ? _ => MazeShifts.Open : key == "bad" ? _ => MazeShifts.Close : MazeMind.SeededOracle;
                    return Ok(true, key);
                case "mazeflood":   // ?a=mazeflood[&k=slow]: chapter 3's flood alarm now: the party's vote (k=slow: at random)
                {
                    // ?a=mazeflood[&v=seconds]: this room floods now (12 s unless said); &k=state only reads it
                    if (key == "state") return Ok(MazeFlood.Here, MazeFlood.Describe());
                    // &k=end: as if the room were won now (a room walked into by mazejump is clear already)
                    if (key == "end") { MazeFlood.RoomCleared(lvl); return Ok(true, MazeFlood.Describe()); }
                    MazeTriggerRoom.Rearm(CampaignState.Current);
                    bool done = MazeFlood.DevStart(lvl, fv > 0 ? fv : 12f, out var why);
                    return Ok(done, why);
                }
                case "floodvote":   // ?a=floodvote&k=r,c: this machine's player votes for that room in the flood vote
                {
                    return Ok(false, "投票没有了（12-22）");
                }
                case "firealarm":   // ?a=firealarm[&k=alarm|pull|go]: where this room's fire alarm stands (chapter 1) and the rooms that
                {                   // have one; k=alarm: walk the hero there, k=pull: and pull it as E does
                    if (key == "go")   // into a room whose alarm has not been pulled (the scene reloads there; films)
                    {
                        var gs = CampaignState.Current;
                        if (!lvl || !gs.UsesMaze || LanSession.Active) return Ok(false, "不在单人迷宫里");
                        var waiting = FireAlarmTriggers.Unused(gs).FindAll(c => !gs.MazeIsCleared(c) && c != gs.MazeCell);
                        if (waiting.Count == 0) return Ok(false, "没有还没拉过的火警");
                        gs.mazeCell = waiting[0]; gs.mazeEnteredBy = -1; gs.Save();
                        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                        return Ok(true, waiting[0]);
                    }
                    var alarmAt = FireAlarmTriggers.ButtonSpot();
                    if ((key == "alarm" || key == "pull") && alarmAt != null && p) p.Teleport(alarmAt.Value.x, alarmAt.Value.y, 1f);
                    bool pulled = key == "pull" && p && FireAlarmTriggers.Interact(p);
                    var fs = CampaignState.Current;
                    return Ok(key == "pull" ? pulled : alarmAt != null, $"alarm {alarmAt?.ToString() ?? "-"} rooms {string.Join(" ", FireAlarmTriggers.Cells(fs))} used {string.Join(" ", fs.Layout.used)} pending {fs.Layout.pending} | {FireAlarmTriggers.Describe()}");
                }
                case "funroom":   // ?a=funroom[&k=fish|skinner|table|trolley]: the 趣味房's play here (k: this room plays as that one from
                {                 // now, fresh); k=leave: the trolley leaves now, k=past: it is past everything now
                    if (!lvl) return Ok(false);
                    var fr = lvl.Fun;
                    if (key == "leave" || key == "past")
                    {
                        if (fr is not FunTrolley trolley) return Ok(false, "这间房不是电车难题");
                        if (key == "leave") trolley.DevLeave(); else trolley.DevPast();
                    }
                    else if (!string.IsNullOrEmpty(key))
                    {
                        var kind = FunRooms.Parse(key);
                        if (kind == null) return Ok(false, "fish / skinner / table / mendel / db / trolley / leave / past");
                        fr = lvl.DevFun(kind.Value);
                    }
                    if (!fr) return Ok(false, "这间房没有趣味房的玩法");
                    // where to stand (do tp v=x k=depth): the pool's edge, inside each booth, at each card
                    string Spot(Vector2 at) => $"{at.x:0.00},{at.y:0.00}";
                    string Spots(int n, System.Func<int, Vector2> at) { var all = new List<string>(); for (int i = 0; i < n; i++) all.Add(Spot(at(i))); return string.Join(" / ", all); }
                    string spots = fr switch
                    {
                        FunFishing f => "岸边 " + Spot(f.EdgeSpot),
                        FunSkinner sk => "小屋里 " + Spots(sk.Count, sk.InsideSpot),
                        FunTable t => "牌 " + Spots(3, t.CardSpot),
                        FunMendel m => $"炉 {Spot(m.Spot(0))} · 左夹具 {Spot(m.Spot(1))} · 右夹具 {Spot(m.Spot(2))}",
                        FunCounter c => $"血瓶 {Spot(c.PaySpot)} · 契约 {Spot(c.SignSpot)} · 档 {c.TierOf(0)}",
                        FunTrolley tr => $"闸 {Spot(tr.LeverSpot)} · 直道 {Spots(FunTrolley.ThingCount, tr.ThingSpot)} · 岔道 {Spot(tr.ThingSpot(FunTrolley.ThingCount))} · 阶段 {tr.Phase} 闸 {tr.Lever} 走 {tr.Route}",
                        _ => "",
                    };
                    return Ok(true, $"{FunRooms.Name(fr.Kind, fr.Chapter)}（{FunRooms.Key(fr.Kind)}）· 装备 {FunRooms.GearId(fr.Chapter, fr.Kind) ?? "无"} · {spots}");
                }
                case "funcheck":   // [FunRoomsCheck] lines, then STATUS
                {
                    bool started = FunRoomsCheck.Start(lvl);
                    return Ok(started, started ? "检查开始，看日志里的 [FunRoomsCheck]" : "不在单人迷宫里，或检查已在跑");
                }
                case "roome":   // ?a=roome: the solo hero's E at the room's thing it stands at (as the E key; the key needs the editor in front)
                {
                    if (!p || LanSession.InGame) return Ok(false, "solo hero only");
                    var prop = RoomProp.At(new Vector2(p.X, p.Depth), p, out string propSays);
                    return Ok(prop && propSays != null && propSays.StartsWith("E ") && prop.Use(new Vector2(p.X, p.Depth), p), propSays ?? "这里没有可按 E 的东西");
                }
                case "roomk":   // ?a=roomk: the hero's K (a melee swing)
                {
                    bool swung = p && !LanSession.InGame && p.Melee();
                    return Ok(swung, swung ? "K" : "solo hero only, or no swing now");
                }
                case "fungo":   // into a 趣味房 of this chapter not cleared yet (the scene reloads there); k=fish|skinner|table: every
                {               // 「趣」 room plays as that one until a fungo without k
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze || LanSession.Active) return Ok(false, "不在单人迷宫里");
                    FunRooms.DevForce = string.IsNullOrEmpty(key) ? null : FunRooms.Parse(key);
                    foreach (var (cell, code) in cs.Dealt.types)
                    {
                        if (code != "趣" || cs.MazeIsCleared(cell) || (cs.chapter == MazeTuring.Chapter && cell == MazeTuring.Cell(cs))) continue;
                        cs.mazeCell = cell; cs.mazeEnteredBy = -1; cs.Save();
                        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                        return Ok(true, cell + "（" + FunRooms.Name(FunRooms.Of(cs, cs.chapter, cell), cs.chapter) + "）");
                    }
                    return Ok(false, "这一章没有没清过的趣味房");
                }
                case "interludego":   // into this chapter's 过场 after the boss (the scene reloads there)
                {
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze || LanSession.Active) return Ok(false, "不在单人迷宫里");
                    cs.mazeInterlude = true; cs.mazeEnteredBy = -1; cs.Save();
                    UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                    return Ok(true, "过场");
                }
                case "bossgo":   // into this chapter's boss room (the scene reloads there)
                {
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze || LanSession.Active) return Ok(false, "不在单人迷宫里");
                    foreach (var (cell, code) in cs.Dealt.types)
                    {
                        if (code != "王") continue;
                        cs.mazeCell = cell; cs.mazeEnteredBy = -1; cs.Save();
                        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                        return Ok(true, cell);
                    }
                    return Ok(false, "这一章没有首领房");
                }
                case "challenge":   // ?a=challenge[&k=Timed|NoHit|Guard|MeleeOnly|RangedOnly|ThreeWaves|timeup|break]: the 挑战房's rule
                {                   // and how it stands; k = a rule: watched by that one from now; timeup / break: missed now
                    var cr = lvl ? lvl.Challenge : null;
                    if (lvl && !string.IsNullOrEmpty(key) && System.Enum.TryParse<ChallengeRule>(key, out var rule)) cr = lvl.DevChallenge(rule);
                    else if (key == "timeup" && cr) cr.DevTimeUp();
                    else if (key == "break" && cr) cr.DevDevice(0f);
                    return Ok(cr, cr ? $"{cr.Rule} · {cr.StatusLine(out _)} · {cr.Elapsed:0.0} 秒 · 仪器 {cr.Device:0.00} · 全队没做到 {cr.PartyFailed}" : "这间房不是挑战房");
                }
                case "challengego":   // into a 挑战房 of this chapter not cleared yet (the scene reloads there; screenshots);
                {                     // k=beside: into the room beside it instead, cleared, its sign by the door
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze || LanSession.Active) return Ok(false, "不在单人迷宫里");
                    foreach (var (cell, code) in cs.Dealt.types)
                    {
                        if (code != "挑" || cs.MazeIsCleared(cell)) continue;
                        string go = cell;
                        if (key == "beside")
                        {
                            go = null;
                            foreach (var d in cs.MazeDoors(cell))
                                if (cs.MazeCode(d.to) != "挑" && cs.MazeCode(d.to) != "王" && cs.MazeCode(d.to) != "") { go = d.to; break; }
                            if (go == null) continue;
                            if (!cs.mazeCleared.Contains(go)) cs.mazeCleared.Add(go);
                        }
                        cs.mazeCell = go; cs.mazeEnteredBy = -1; cs.Save();
                        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                        return Ok(true, go + "（挑战房 " + cell + "：" + ChallengeRules.Short(ChallengeRules.Of(cs.mazeSeed, cs.chapter, cell)) + "）");
                    }
                    return Ok(false, "这一章没有没清过的挑战房");
                }
                case "chest":   // ?a=chest[&k=levers|balance|trap|solve][&v=lasers|turntable|eels|wind]: the 宝箱房's mechanism here (no k: what it is now)
                {
                    if (!lvl) return Ok(false);
                    if (key == "solve")
                    {
                        var held = lvl.Chest;
                        if (!held) return Ok(false, "这间房没有宝箱机关");
                        held.DevSolve();
                        return Ok(held.Solved, $"解开了 {held.Solved} · 落箱 {held.Released} 次");
                    }
                    if (key == "levers" || key == "balance")
                    {
                        var made = lvl.DevChest(key == "levers" ? ChestStyle.Levers : ChestStyle.Balance);
                        return Ok(made, made ? ChestStyles.Name(made.Style) : "不在迷宫房间里");
                    }
                    if (key == "trap")
                    {   // v: one kind (else the chapter's)
                        if (System.Enum.TryParse<TrapKind>(v ?? "", true, out var kind)) ChestTraps.DevKind = kind;
                        var made = lvl.DevChest(ChestStyle.Trap);
                        ChestTraps.DevKind = null;
                        return Ok(made, made && made.Trap != null ? $"{ChestTraps.Name(made.Trap.Kind)} · 锁在{(made.Trap.Dir > 0 ? "右" : "左")}头" : "不在迷宫房间里");
                    }
                    var cr = lvl.Chest;
                    return Ok(cr, cr ? $"{ChestStyles.Name(cr.Style)}{(cr.Trap != null ? "（" + ChestTraps.Name(cr.Trap.Kind) + "）" : "")} · 解开 {cr.Solved} · 落箱 {cr.Released} 次 · {cr.StatusLine(out _)}" : "这间房没有宝箱机关");
                }
                case "chestgo":   // into a 宝箱房 of this chapter not cleared yet (k=levers|balance|trap|plain: one played as that; the scene reloads there)
                {
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze || LanSession.Active) return Ok(false, "不在单人迷宫里");
                    foreach (var (cell, _) in cs.Dealt.types)
                    {
                        if (cs.MazeCode(cell) != "宝" || cs.MazeIsCleared(cell)) continue;
                        var style = ChestStyles.Of(cs.mazeSeed, cs.chapter, cell);
                        if (!string.IsNullOrEmpty(key) && !string.Equals(style.ToString(), key, System.StringComparison.OrdinalIgnoreCase)) continue;
                        cs.mazeCell = cell; cs.mazeEnteredBy = -1; cs.Save();
                        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                        return Ok(true, cell + "（" + ChestStyles.Name(style) + "）");
                    }
                    return Ok(false, "这一章没有这样的、没清过的宝箱房");
                }
                case "supply":   // ?a=supply[&k=state]: the 补给房's three bottles in this room (k=state: who drank which)
                {
                    if (!lvl) return Ok(false);
                    if (key == "state") { var sr = lvl.Supply; return Ok(sr, sr ? "喝过（按座位位）：" + string.Join(",", sr.drank) : "这间房没有补给"); }
                    var made = lvl.DevSupply();
                    return Ok(made, made ? $"三瓶从左到右：{made.placed[0]}{made.placed[1]}{made.placed[2]}（0 浅 1 中 2 深）" : "不在战役里");
                }
                case "pupilcheck":   // 笼中小动物: [CagedPupilsCheck] lines, then STATUS
                    return Ok(CagedPupilsCheck.Start(lvl), "不在单人迷宫里，或检查已在跑");
                case "pupils":   // ?a=pupils[&v=1|2][&k=arch|square]: that many whole cages in this fight room; without v: how they stand
                {
                    CagedPupils.DevCage = key is "arch" or "square" ? "pupil-cage-" + key : null;
                    var cages = CagedPupilRoom.Current;
                    if (cages && int.TryParse(v, out int cageCount) && !LanSession.Active) cages.DevReset(Mathf.Clamp(cageCount, 1, CagedPupils.MaxPerRoom));
                    string rooms = "本章有笼子的房间：" + string.Join(" ", CagedPupils.CellsLeft(CampaignState.Current));
                    return Ok(cages, rooms + (cages ? "；这间：" + string.Join("，", cages.pupils.ConvertAll(x => $"{x.x:0.0},{x.depth:0.0} 状态 {x.state}")) : "；这间不是战斗房"));
                }
                case "pupilgo":   // into a room of this chapter with a cage (the scene reloads there), its animals back in their cages
                {
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze || LanSession.Active) return Ok(false, "不在单人迷宫里");
                    cs.mazePupils.Clear();
                    foreach (string cell in CagedPupils.CellsLeft(cs))
                    {
                        cs.mazeCleared.Remove(cell);
                        cs.mazeCell = cell; cs.mazeEnteredBy = -1; cs.Save();
                        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                        return Ok(true, "有笼子的房间 " + cell);
                    }
                    return Ok(false, "这一章没有");
                }
                case "supplygo":   // into this chapter's dealt 补给房 (the scene reloads there; screenshots)
                {
                    var cs = CampaignState.Current;
                    if (!lvl || !cs.UsesMaze || LanSession.Active) return Ok(false, "不在单人迷宫里");
                    foreach (var (cell, code) in cs.Dealt.types)
                    {
                        if (code != "补") continue;
                        cs.mazeCell = cell; cs.mazeEnteredBy = -1; cs.Save();
                        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                        return Ok(true, "补给房 " + cell);
                    }
                    return Ok(false, "这一章没有补给房");
                }
                case "roomscheck": return Ok(RoomsCheck.Start(lvl), "不在单人迷宫里，或检查已在跑");   // [RoomsCheck] lines, then STATUS
                case "mazelayout":   // the maze's changes so far, as the save holds them
                    return Ok(CampaignState.Current.UsesMaze, JsonUtility.ToJson(CampaignState.Current.Layout));
                case "coins":   // ?a=coins[&v=<n>]: this machine's 肖莱币 (camp.json); v sets them
                    if (!string.IsNullOrEmpty(v)) ScholayCoins.Set(Mathf.RoundToInt(fv));
                    return Ok(true, $"肖莱币 {ScholayCoins.Balance} · 示波器 {ScopeUpgrade.Bought} 级");
                case "camppage":   // ?a=camppage&v=<0 Chief, 1 Market, 2 Archive, 3 Compass>: open that camp page (in the camp; page checks)
                    return Ok(LanMenu.OpenCamp((LanMenu.CampPage)Mathf.Clamp(Mathf.RoundToInt(fv), 0, 3)));
                case "camplevels":   // ?a=camplevels: CampLevelsCheck (the lines are in the console)
                {
                    string r = CampLevelsCheck.Run();
                    return Ok(r == "PASS", r);
                }
                case "fall":   // ?a=fall: the solo party goes down now (god mode aside)
                    if (!p || LanSession.Active) return Ok(false, "只限单人");
                    foreach (var h in lvl.Heroes) if (h && h.IsAlive) h.TakeHit(99999, h.X - 1f, true);
                    return Ok(true);
                case "camplevel":   // 营地等级: ?a=camplevel&v=<1-6> (camp.json)
                    if (!string.IsNullOrEmpty(v)) CampLevels.Level = Mathf.RoundToInt(fv);
                    if (Camp.Here) lvl.OpenCampPeople();
                    return Ok(true, $"营地 {CampLevels.Level} 级 · 肖莱币 {ScholayCoins.Balance}");
                case "scopelevel":   // 示波器升级: ?a=scopelevel&v=<0-3> sets what camp bought (camp.json)
                {
                    int n = Mathf.RoundToInt(fv);
                    ScopeUpgrade.Bought = n;
                    var map = Object.FindFirstObjectByType<MazeMiniMap>();
                    if (map) map.Rebuild();
                    return Ok(true, $"bought {ScopeUpgrade.Bought}, works at {ScopeUpgrade.Level}");
                }
                case "mazevote":   // ?a=mazevote&v=<voters 0-4>&k=<progress 0-1>: a pretend door vote here (its light and dots)
                {
                    float prog = 0f; if (key != null) float.TryParse(key, NumberStyles.Float, Inv, out prog);
                    string at = lvl ? lvl.DevMazeVote(Mathf.RoundToInt(fv), prog) : null;
                    return Ok(at != null, at ?? "no maze door here");
                }
                case "mazereveal":   // every room counts as cleared (screenshots of the whole map: 7h, each chapter's corridors)
                {
                    var cs = CampaignState.Current;
                    if (!cs.UsesMaze) return Ok(false, "not in a maze");
                    foreach (var cell in cs.MazeRoomCells()) if (!cs.mazeCleared.Contains(cell)) cs.mazeCleared.Add(cell);
                    var map = Object.FindFirstObjectByType<MazeMiniMap>();
                    if (map) map.Rebuild();
                    return Ok(true, cs.mazeCleared.Count.ToString());
                }
                case "scope":   // raise or lower the 示波器, as M does
                    var scope = Object.FindFirstObjectByType<MazeMiniMap>();
                    if (scope) scope.Toggle();
                    return Ok(scope);
                case "filmsize":   // ?a=filmsize&v=720|1080: the height of the frames `record` writes from now on
                    WindupFilm.Height = Mathf.RoundToInt(fv) >= 1080 ? 1080 : 720;
                    WindupFilm.Width = WindupFilm.Height * 16 / 9;
                    return Ok(true, $"{WindupFilm.Width}x{WindupFilm.Height}");
                case "chatter":   // ?a=chatter&v=0|1: the teammates' talk over their heads, off in the game (主创 12-22), on to look at it
                    BystanderTalk.Shown = fv >= .5f;
                    return Ok(true, BystanderTalk.Shown ? "开" : "关");
                case "devlabels":   // ?a=devlabels&v=0|1: the corner labels of dev mode off or on (films for the lead)
                    DevMode.HideLabels = fv < .5f;
                    return Ok(true, DevMode.HideLabels ? "隐藏" : "显示");
                case "scopekey":   // ?a=scopekey&k=m|left|right|up|down|j: a key on the scope as the player's hand presses it (its lamps, 迦翌's word); no k: what it shows
                {
                    var sk = Object.FindFirstObjectByType<MazeMiniMap>();
                    if (!sk) return Ok(false, "没有示波器");
                    if (!string.IsNullOrEmpty(key)) MazeMiniMap.DevKey = key;
                    return Ok(true, sk.DevState);
                }
                case "scopego":   // ?a=scopego&k=<cell>: go there from the scope as a solo player's J would, if the rules allow; no k: the rooms it may
                {
                    var cs = CampaignState.Current;
                    string rooms = $"在 {cs.MazeCell}，走过 {string.Join(" ", cs.mazeCleared)}；能传：{(lvl && lvl.ScopeTravels ? string.Join(" ", cs.MazeScopeTargets()) : "现在不能")}";
                    return string.IsNullOrEmpty(key) ? Ok(true, rooms) : Ok(lvl && lvl.ScopeTravel(key), rooms);
                }
                case "scopenews":   // ?a=scopenews&v=<0 broadcast, 1 story (M shows it), 2 clue, 3 talk, 4 story opening its close-up>&k=<words>
                {
                    int kind = Mathf.Clamp(Mathf.RoundToInt(fv), 0, 4);
                    string words = string.IsNullOrEmpty(key) ? "测试消息" : key;
                    if (kind == 4) ScopeNews.PostStory("dev:" + Time.unscaledTime, words, opensItself: true);
                    else ScopeNews.Post((ScopeNews.Kind)kind, words);
                    return Ok(true);
                }
                case "campaignskip":
                    if (!lvl || !lvl.CampaignMode) return Ok(false, "不在战役模式");
                    lvl.ClearEnemies(); lvl.OpenExit();
                    if (p) LevelDirector.StandAtExit(p, CampaignState.Current.FirstChapterPracticeRoom ? DepthBody.MaxDepth : 1.2f);
                    return Ok(true, "跳过这个房间");
                case "boss":
                    if (!lvl || !p) return Ok(false);
                    if (Enemy.Boss) return Ok(false, "场上已经有一只 Boss 了");
                    lvl.SpawnBoss(Mathf.Clamp(p.Body.x + p.Facing * 6f, LevelDirector.PlayerMinX + 1f, LevelDirector.PlayerMaxX - 1f), p.Body.depth);
                    return Ok(true, Enemy.Boss ? Enemy.Boss.Name + "出场" : "Boss 出场");
                case "tough":
                    if (!lvl || !p) return Ok(false);
                    lvl.SpawnEnemy(Mathf.Clamp(p.Body.x + p.Facing * 3f, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX), p.Body.depth, 0, LevelDirector.ToughKind);
                    return Ok(true);
                case "spawn3": if (dm) dm.SpawnGroup(); return Ok(dm);
                case "foe":   // k = a campaign enemy id (rusher, finpack, ...): one of it 5 ahead of the hero, as strong as in chapter 6;
                {             // v = the playthrough whose moves it has (2: the first chapters' grunts' extra moves, Enemy.ExtraMovesFrom)
                    if (!lvl || !p) return Ok(false);
                    EnemyDef def = null;
                    foreach (var d in Campaign.AllEnemies()) if (d.prefix == key) { def = d; break; }
                    if (def == null) return Ok(false, "没有这种敌人：" + key);
                    if (def.tier == EnemyTier.Boss && Enemy.Boss) return Ok(false, "场上已经有一只 Boss 了");
                    int.TryParse(v, out int moves);
                    var foe = lvl.SpawnCampaignEnemy(def, Mathf.Clamp(p.Body.x + p.Facing * 5f, LevelDirector.PlayerMinX + 1f, LevelDirector.PlayerMaxX - 1f), p.Body.depth,
                        Mathf.Max(0, moves));
                    return Ok(foe, def.name);
                }
                case "killall": DevMode.KillAll(); return Ok(true);
                case "crowd":   // ?a=crowd&v=<n>&k=old|new: the room's mobs replaced by n of the chapter's, the old way or the new (怪物群)
                    if (!lvl || !lvl.CampaignMode || lvl.Node.chapter == null) return Ok(false, "not in a campaign room");
                    lvl.DevCrowd(Mathf.Max(1, Mathf.RoundToInt(fv)), key != "old");
                    return Ok(true, $"{Enemy.All.Count} enemies, {(key != "old" ? "new" : "old")}");
                case "brain":   // ?a=brain: what each enemy's brain is doing (怪物群)
                {
                    var sb = new System.Text.StringBuilder();
                    foreach (var e in Enemy.All) sb.Append($"{e.displayName}@{e.X:0.0},{e.Depth:0.0} {e.State} pack {e.Pack} {(e.Brained ? (e.Noticed ? "awake " : "unaware ") + e.TemperOf : "old")}; ");
                    return Ok(true, sb.ToString());
                }
                case "film":   // ?a=film&v=<seconds>&k=<dir>: 20 frames a second of the game view into dir (960×540 jpg), the hero walking right for the first part
                    CrowdFilm.Start(key, fv > 0f ? fv : 10f);
                    return Ok(true, "filming");
                case "heal": if (p) p.Heal(); return Ok(p);
                case "down":   // the hero falls where it stands (a tick hit of its whole health): to look at the crawl and the claw
                    if (!p || !p.IsAlive) return Ok(false, "没有站着的主角");
                    Dev.God = false;
                    p.ApplyDamage(p.Hp, new HitInfo { damage = p.Hp, tick = true }, null);
                    foreach (var mate in lvl.Heroes) if (mate && mate != p && mate.IsAlive) mate.ApplyDamage(mate.Hp, new HitInfo { damage = mate.Hp, tick = true }, null);
                    return Ok(!p.IsAlive);
                case "refill": if (p) p.SetAmmo(p.Def.ammo); return Ok(p);
                case "company":   // the other three heroes join the solo hero in this room as computer teammates, in a row behind it
                {
                    if (!lvl || !p) return Ok(false, "没有主角");
                    for (int i = 0, n = 0; i < CharacterDef.Roster.Count; i++)
                    {
                        if (i == p.CharIndex) continue;
                        var mate = lvl.Heroes.Find(h => h && h.CharIndex == i);
                        if (!mate) mate = lvl.AddSoloCompanion(i);
                        CampaignState.Current.recruitedHeroes |= 1 << i;   // they come along into the next rooms
                        n++;
                        if (mate) mate.Teleport(p.X - 2.1f * n, p.Depth + (n % 2 == 1 ? 1.1f : -.9f), 1f);
                    }
                    return Ok(true);
                }
                case "climbout": LanMenu.ClimbOutForChecks(); return Ok(true);   // the pause page's way out
                case "lift":   // ?a=lift&k=down|up|throw|off[&v=1: the player's hero alone, the others put away]: 云梯 down or up, the claw's throw, for the party where it stands (the claw's take: a=down)
                {
                    if (!lvl) return Ok(false, "不在房间里");
                    foreach (var old in Object.FindObjectsByType<SkyLift>(FindObjectsSortMode.None)) Object.DestroyImmediate(old.gameObject);
                    var party = new List<PlayerController>();
                    foreach (var h in lvl.Heroes) if (h && h.gameObject.activeInHierarchy && h.IsAlive) { h.Body.height = 0f; party.Add(h); }
                    if (fv >= 1f) foreach (var h in party.ToArray()) if (h != lvl.Player) { h.gameObject.SetActive(false); party.Remove(h); }
                    if (key == "up") SkyLift.Up(lvl.WorldRoot, party);
                    else if (key == "throw") SkyLift.Throw(lvl.WorldRoot, party);
                    else if (key != "off") SkyLift.Ladder(lvl.WorldRoot, party);
                    return Ok(true);
                }
                case "rage":
                case "ragelock":
                {
                    if (!p) return Ok(false);
                    int buck = CharacterDef.Roster.FindIndex(x => x.id == "gorilla");
                    if (p.CharIndex != buck && !CharacterSelection.TryDeveloperSwitch(buck, out var blocked)) return Ok(false, blocked);
                    var bk = p.Kit as BuckKit;
                    if (bk == null) return Ok(false);
                    if (a == "ragelock") Dev.RageLock = !Dev.RageLock;
                    if (a == "rage") bk.DevFillRage();
                    return Ok(true, a == "rage" ? "怒气已满" : Dev.RageLock ? "怒气锁满：开" : "怒气锁满：关");
                }
                case "switch":
                    bool switched = CharacterSelection.TryDeveloperSwitch(Mathf.RoundToInt(fv), out var reason);
                    return Ok(switched, reason);
                case "currency": run?.AddCurrency(Mathf.RoundToInt(fv)); return Ok(run != null);
                case "treasure": run?.AddTreasure(ItemCatalog.Find(v)); return Ok(run != null);
                case "cleartreasures": run?.ClearTreasures(); return Ok(run != null);
                case "gear":   // v = a gear.json item id (k = a quality to raise a 传奇 to): into the run's gear, worn when its slot has room
                {
                    var bag = p ? p.Gear : null;
                    var item = DesignData.Current.Item(v);
                    if (bag == null) return Ok(false, "不在单人迷宫里");
                    if (item == null) return Ok(false, "没有这件装备：" + v);
                    bool on = bag.Add(item, p.Def.id, "开发者", string.IsNullOrEmpty(key) ? null : key);
                    CampaignState.Current.Save();
                    return Ok(true, item.name + (on ? "：穿上了" : "：放进背包"));
                }
                case "holy":   // ?a=holy: 祝圣 now, as the trolley's branch (GearHoly); reports what turned 圣堂
                {
                    var bag = p ? p.Gear : null;
                    if (bag == null) return Ok(false, "不在单人迷宫里");
                    GearHoly.After(bag, "trolley", "branch");
                    var blessed = GearHoly.Settle(bag, p.Def.id);
                    p.TickGearNow();
                    return Ok(blessed != null, blessed != null ? blessed.id + " → 圣堂" : "身上没有能祝圣的传奇（或这局已经祝圣过）");
                }
                case "affix":   // ?a=affix&k=pierce: one 词条件 for that bullet effect (again: it levels up); reports the worn level
                {
                    var bag = p ? p.Gear : null;
                    if (bag == null) return Ok(false, "不在单人迷宫里");
                    var it = System.Array.Find(DesignData.Current.gear.items, x => x.type == "affix" && x.affix == key);
                    if (it == null) return Ok(false, "pierce / home / bounce / split / blast / fire / ice / shock");
                    bag.Add(it, p.Def.id, "开发者");
                    p.Rounds.Changed();
                    return Ok(true, $"{it.name} 身上 Lv{bag.AffixLevel(key)}；子弹：" +
                        string.Join("，", p.Rounds.Active().ConvertAll(x => AmmoAffixes.NameOf(x.affix) + x.level)));
                }
                case "geartest":   // the attribute check: wear k = int / tech / phys pieces worth v points and report the derived stats
                {
                    var bag = p ? p.Gear : null;
                    if (bag == null) return Ok(false, "不在单人迷宫里");
                    bag.Clear();
                    foreach (var it in DesignData.Current.gear.items)
                        if (it.type == "stat" && (string.IsNullOrEmpty(key) || it.attr == key)) bag.Add(it, p.Def.id, "开发者");
                    return Ok(true, bag.Attrs().ToString());
                }
                case "gearfloor":   // the room's crates and lying pieces, and what the hero carries
                {
                    var bag = p ? p.Gear : null;
                    var f = lvl ? lvl.GearFloor : null;
                    string lying = f ? string.Join("、", System.Linq.Enumerable.Select(f.Lying, o => o.item.name + "(" + o.q + ")")) : "";
                    return Ok(bag != null, $"{(lvl ? lvl.Node.kind.ToString() : "")} 箱 {(f ? f.CratesLeft : 0)} 地上 {(f ? f.PiecesLeft : 0)}：{lying} · 身上 {bag?.worn.Count} 背包 {bag?.pack.Count} · {bag?.Attrs()} · 经费 {RunState.Current?.Currency} · 英雄在 {(p ? p.Body.x.ToString("0.0") + "," + p.Body.depth.ToString("0.0") : "-")} 脚下 {(f && p && f.PieceNear(p, out var near, out bool mine, out bool room) ? near.item.name + (mine ? " 自己的" : " 别人的") + (room ? " 有空位" : " 包满") : "无")} 提示 {NpcConversation.FloorPiece?.item.name ?? "无"} · {(f ? f.Describe : "")} · 活 {(p && p.IsAlive)} 高 {(p ? p.Body.height : 0):0.0}");
                }
                case "fishfilm": return Ok(FishFilm.Start(lvl, key, (int)fv), "不在钓鱼的房间里，或正在录");   // k = dir, v = clip 0–5
                case "cratecheck": return Ok(CrateCheck.Start(lvl), "不在单人迷宫里，或检查已在跑");   // 空投箱的开法: [CrateCheck] lines, then STATUS
                case "cratefilm": return Ok(CrateCheck.Film(lvl, key), "不在单人迷宫里，或正在录");   // k = dir: beside it, F, another's, a swing
                case "chestfilm": return Ok(ChestFilm.Start(lvl, key), "不在单人迷宫里，或正在录");   // k = dir: the four crates' three moves in c3a
                case "bosschestcheck": return Ok(BossChestCheck.Start(lvl, null, key == "skip"), "不在没打完的首领房里（先 bossgo），或检查已在跑");   // 首领宝箱: [BossChest] lines, then STATUS
                case "bosschestfilm": return Ok(!string.IsNullOrEmpty(key) && BossChestCheck.Start(lvl, key), "不在没打完的首领房里，没写目录，或正在录");   // k = dir
                case "ladderfilm": return Ok(LadderFilm.Start(lvl, key), "不在单人迷宫里，或正在录");   // k = dir: the room is won, the crate falls, the others come down 云梯
                case "wayupfilm": return Ok(WayUpFilm.Start(lvl, key, fv > 0f), "不在首领房里，或正在录");   // k = dir: the boss falls, the ladder falls, the player climbs it; v=1: checked, not filmed
                case "storyroom":   // ?a=storyroom&k=1-1 (any scene of the script)[&hero=0–3]: into the room where it plays, still to be played
                {
                    if (!StoryFilm.Into(key, q.TryGetValue("hero", out var who) && int.TryParse(who, out var w) ? w : 0)) return Ok(false, "no scene " + key);
                    var cs = CampaignState.Current;
                    return Ok(true, cs.CurrentNode().kind + " " + cs.CurrentNode().room);
                }
                case "storyfilm": return Ok(StoryFilm.Start(lvl, key, (int)fv), "没有房间，或正在录");   // k = dir: the room's story from now on (in a boss room the boss falls first); v=1 only checked, 2 skipped half way
                case "flightfilm": return Ok(FlightFilm.Start(lvl, key), "正在录");   // k = dir: in the camp, boarding, the next room, the plane before its crate; elsewhere the plane over the school field
                case "sfxfilm": return Ok(SfxFilm.Start(lvl, key, fv > 0), "不在单人迷宫里，或正在录");   // k = dir: the sounds of 12-20 in turn, picture and sound; v=1: the last four, in the trolley room
                case "sfxmoves": return Ok(SfxMovesFilm.Start(lvl, key, (int)fv), "不在单人迷宫里，或正在录");   // k = dir, v = hero 0–3: every move with a sound of its own since 12-24 (SfxFilm.Moves.cs)
                case "formfilm": return Ok(FormFilm.Start(lvl, key, (int)fv), "不在单人迷宫里，或正在录");   // 变身、载具和门: k = dir, v = 1 召唤之门, 11 猿之重械
                case "feelfilm": return Ok(FeelFilm.Start(lvl, key, (int)fv), "不在单人迷宫里，或正在录");   // k = dir, v = 0 both heroes' J, 1 巴克, 2 牛犀犀, 3 only measures, 10-13 a hero's steps (牛犀犀, 巴克, 雅美, 热烈)
                case "summonfilm": return Ok(SummonFilm.Start(lvl, key, (int)fv), "不在单人迷宫里，或正在录");   // k = dir, v = hero 0–3 (+ 10: to the left): the summon core's follower comes, walks, fights and goes; then three
                case "guardfilm": return Ok(GuardFilm.Start(lvl, key, (int)fv), "不在单人迷宫里，或正在录");   // 越狱猩猩: v = 0 each thing he does, checked (k = dir: and filmed); 1 / 2: blows on 巴克 in 60 s with / without him
                case "truckfilm": return Ok(TruckFilm.Start(lvl, key, (int)fv), "不在单人迷宫里，或正在录");   // k = dir: 牛犀犀's 酸液飞弹车, driven and checked; v=3 his 扑翼机, v=4 how often he is hit in it, v=5 his 公交车, v=6 called from the air and sent off
                case "itemhalo": ItemLook.Halo = Mathf.Clamp01(fv); return Ok(true, "halo " + ItemLook.Halo);
                case "gearcrate": return Ok(lvl && lvl.DevGearCrate(string.IsNullOrEmpty(key) ? "battle" : key), "不在单人迷宫里");   // k = battle / challenge / chest / boss
                case "sleep":   // 麻醉针 on the nearest enemy for v seconds (default 3): its sleep bubble, for a look
                {
                    Enemy near = null;
                    foreach (var e in Enemy.All) if (e && e.Alive && p && (!near || Mathf.Abs(e.Body.x - p.Body.x) < Mathf.Abs(near.Body.x - p.Body.x))) near = e;
                    return Ok(near && near.GearSleep(fv > 0 ? fv : 3f, 0f), "身边没有能睡的敌人");
                }
                case "fun":   // v unused; k = "<gear.json fun room id>:<outcome>" (c2.table:win, c1.backdoor:take ...): what that room gives, beside the hero
                {
                    var parts = (key ?? "").Split(':');
                    if (!lvl || parts.Length != 2) return Ok(false, "k=房间:结果");
                    int n = lvl.FunRoomGear(parts[0], parts[1]);
                    var bag = p ? p.Gear : null;
                    return Ok(true, $"放下 {n} 件 · 饰品格 {(bag != null ? bag.trinketCap : 0)} · 拒绝过 {GearFun.Refusals(bag)} 次");
                }
                case "stall": return Ok(lvl && lvl.DevGearStall(), "不在单人迷宫里");
                case "stallwalk":   // put the hero at the next unsold shelf of the stall
                {
                    var at = lvl && lvl.GearStall ? lvl.GearStall.NextShelf() : null;
                    if (!p || at == null) return Ok(false, "没有货架或都卖完了");
                    p.Teleport(at.Value.x, at.Value.y, p.Facing);
                    return Ok(true, lvl.GearStall.Hint(at.Value));
                }
                case "stallswap":   // the swap sign: put the hero there and press E (k=look: only look)
                {
                    var st = lvl ? lvl.GearStall : null;
                    var at = st ? st.SwapSpot() : null;
                    if (!p || at == null) return Ok(false, "没有摊位");
                    p.Teleport(at.Value.x, at.Value.y, p.Facing);
                    string before = st.Hint(at.Value);
                    if (key != "look") st.Use(at.Value, p);
                    return Ok(true, $"{before} → {st.Hint(at.Value)}");
                }
                case "stallfood":   // v = 0 / 1 / 2 the plates, -1 the hookah: put the hero there
                {
                    var at = lvl && lvl.GearStall ? lvl.GearStall.FoodSpot((int)fv) : null;
                    if (!p || at == null) return Ok(false, "没有摊位");
                    p.Teleport(at.Value.x, at.Value.y, p.Facing);
                    return Ok(true, lvl.GearStall.Hint(at.Value));
                }
                case "sethp": if (p) p.SetFormHealth((int)fv); return Ok(p, $"hp {(p ? p.Hp : 0)}/{(p ? p.maxHp : 0)} 水烟欠 {(p && p.Gear != null ? p.Gear.hookahDebt : 0):0.0}");
                case "foodhere": { var f = lvl ? lvl.GearFloor : null; if (!p || !f) return Ok(false, "没有地面"); f.DropFood((int)fv, p.X + 1.5f, p.Depth); return Ok(true); }
                case "stallbuy":   // E at the shelf the hero stands at
                    return Ok(p && lvl && lvl.GearStall && lvl.GearStall.Use(new Vector2(p.X, p.Depth), p), "这里没东西可买");
                case "gearwalk":   // put the hero on the next crate, else on the next lying piece
                {
                    var f = lvl ? lvl.GearFloor : null;
                    if (!p || !f) return Ok(false, "没有装备");
                    var at = f.Next();
                    if (at == null) return Ok(false, "地上没东西");
                    p.Teleport(at.Value.x, at.Value.y, p.Facing);
                    return Ok(true, at.Value.ToString());
                }
                case "gearopen":   // F where the hero stands: opens its crate
                {
                    var f = lvl ? lvl.GearFloor : null;
                    return Ok(p && f && f.OpenAt(p), "身边没有自己的空投箱");
                }
                case "geartake":   // E where the hero stands: takes its piece on the floor (按 E 捡)
                {
                    var f = lvl ? lvl.GearFloor : null;
                    return Ok(p && f && f.TakeAt(p), "脚下没有能捡的装备");
                }
                case "gearcount":   // k = a set's run count (rule.3.feed, rule.6.knots), v = what it stands at
                    if (!p || p.Gear == null || string.IsNullOrEmpty(key) || !float.TryParse(v, out float stands)) return Ok(false);
                    p.Gear.SetRunNum(key, stands);
                    return Ok(true, $"{key} = {p.Gear.RunNum(key):0.#}");
                case "gearwater":   // a chalk stub beside the hero, for looking at it
                    if (!p) return Ok(false);
                    GearChalk.Drop(p, new PaperCrownFx(), p.X - 1.5f, p.Depth, 30f);
                    return Ok(true);
                case "ammodamage": return Ok(AmmoMeasure.Start(lvl, key, fv), "不在单人迷宫里，或正在量");   // each hero's J damage by attribute level ([AmmoDamage] lines)
                case "skilldamage": return Ok(SkillMeasure.Start(lvl, key), "不在单人迷宫里，或正在量");   // each main-school move's own damage at Lv 1, 3, 5 ([SkillDamage] lines)
                case "gearfx": return Ok(GearFxCheck.Start(lvl), "不在单人迷宫里，或检查已在跑");   // the worn pieces' 词条, one by one ([GearFx] lines in the console)
                case "windupfilm": return Ok(WindupFilm.Solo(lvl, key), "没有英雄、没写目录（k=<dir>），或正在录");   // every kind of wind-up in turn, picture and sound
                case "princecheck": return Ok(PrinceCheck.Start(lvl, null), "没有英雄，联机中，或正在查");   // 王子's own moves one by one ([Prince] lines)
                case "princemoves": return Ok(!string.IsNullOrEmpty(key) && PrinceCheck.Start(lvl, key, moves: true), "没写目录（k=<dir>），或正在录");   // only his 扑冲 and 教鞭连刺
                case "princefilm": return Ok(!string.IsNullOrEmpty(key) && PrinceCheck.Start(lvl, key), "没写目录（k=<dir>），或正在录");   // a whole fight against him, the bot playing
                case "pupacheck": return Ok(PupaCheck.Start(lvl, null), "没有英雄，联机中，或正在查");   // 咒之蛹's own moves one by one ([Pupa] lines)
                case "pupamoves": return Ok(!string.IsNullOrEmpty(key) && PupaCheck.Start(lvl, key, moves: true), "没写目录（k=<dir>），或正在录");   // each of its moves in turn, for a film
                case "pupanet": return Ok(!string.IsNullOrEmpty(key) && PupaCheck.Start(lvl, key, moves: true, net: true), "没写目录（k=<dir>），或正在录");   // only its 天罗地网
                case "pupafilm": return Ok(!string.IsNullOrEmpty(key) && PupaCheck.Start(lvl, key), "没写目录（k=<dir>），或正在录");   // a whole fight against it, the bot playing
                case "bugcheck": return Ok(BugCheck.Start(lvl, null), "没有英雄，联机中，或正在查");   // 虫之蛹's own moves one by one ([Bug] lines)
                case "bugmoves": return Ok(!string.IsNullOrEmpty(key) && BugCheck.Start(lvl, key, moves: true), "没写目录（k=<dir>），或正在录");   // each of its moves in turn, for a film
                case "bugfilm": return Ok(!string.IsNullOrEmpty(key) && BugCheck.Start(lvl, key), "没写目录（k=<dir>），或正在录");   // a whole fight against it, the bot playing
                // the bosses with a kit of their own (Enemy.BossKit.cs): k=<boss>, k=<boss>:<dir>, k=<boss>:<dir>
                case "bosscheck": return Ok(BossCheck.Start(lvl, key, 0), "没有英雄，联机中，正在查，或没有这位首领的检查（k=difa）");
                case "bossmoves": return Ok(BossCheck.Start(lvl, key, 1), "没写首领和目录（k=difa:<dir>），或正在录");   // each of its moves in turn, for a film
                case "bossfight": return Ok(BossCheck.Start(lvl, key, 2), "没写首领和目录（k=difa:<dir>），或正在录");   // a whole fight against it, the bot playing
                case "hitfilm": return Ok(WindupFilm.SoloHits(lvl, key), "没有英雄、没写目录（k=<dir>），或正在录");   // everyone struck in turn: nobody turns white
                case "gearhook":   // k = a 挂钩 name, v = its value: put it on the first worn piece (in memory only) and read back what it moved (12-22)
                {
                    var bag = p ? p.Gear : null;
                    if (bag == null || bag.worn.Count == 0) return Ok(false, "身上没有装备");
                    var it = DesignData.Current.Item(bag.worn[0].id);
                    if (it == null || !float.TryParse(v, out float hv)) return Ok(false, "k=挂钩名 v=数值");
                    var list = new List<KeyNum>(it.hooks ?? System.Array.Empty<KeyNum>());
                    list.RemoveAll(h => h.key == key);
                    if (hv != 0f) list.Add(new KeyNum { key = key, value = hv });
                    it.hooks = list.ToArray();
                    GearBag.Version++;
                    p.Rounds.Changed();
                    return Ok(true, "挂上了：" + it.name + " " + key + "=" + hv + "（下一帧生效，用 gearhookread 看）");
                }
                case "gearhookread":
                {
                    if (!p) return Ok(false, "没有英雄");
                    var levels = new List<string>();
                    foreach (var (a2, lv) in p.Rounds.Active()) levels.Add(AmmoAffixes.NameOf(a2) + lv);
                    return Ok(true, $"子弹属性 [{string.Join(" ", levels)}] 触发×{p.GearTriggerStep:0.00} 暴击 {p.Stats.Get(Stat.CritChance) * 100f:0.0}% " +
                        $"攻速×{p.Stats.Get(Stat.AttackSpeed):0.00} 火伤×{p.GearElementScale(Element.Fire):0.00} 灼烧层+{p.GearStackBonus(StatusDef.Burn)} " +
                        $"冷却×{p.GearCooldownScale:0.00} 符巫姆挂钩 {p.GearHook("fumbo"):0} 暴击挂钩 {p.GearHook("crit")} 包里 {p.Gear?.Hook("crit")} 版本 {GearBag.Version}");
                }
                case "geardrop":   // v = a backpack index: 丢弃, it lands in front of the hero, anyone's (12-21)
                {
                    var bag = p ? p.Gear : null;
                    bool ok = bag != null && int.TryParse(v, out int at) && LevelDirector.DropFromPack(p, bag, at);
                    if (ok) CampaignState.Current.Save();
                    return Ok(ok, "没有这件，或这里不能丢");
                }
                case "gearclear": { var bag = p ? p.Gear : null; bag?.Clear(); return Ok(bag != null); }
                case "reagent": return Ok(run != null && run.AddReagent(ItemCatalog.Find(v)), "槽满了或这种试剂已满 3 个");
                case "status":
                    var sd = System.Array.Find(StatusDef.All, x => x.id == v);
                    if (sd != null && p) foreach (var e in Enemy.All) if (e.Alive) e.Status.Apply(sd, 1, p);
                    return Ok(sd != null);
                case "set": return Ok(Tuning.Set(key, fv));
                case "reset": var prm = Tuning.Find(key); if (prm != null) prm.Value = prm.defaultValue; return Ok(prm != null);
                case "resetgroup": Tuning.ResetGroup(v); return Ok(true);
                case "resetall": Tuning.ResetToDefaults(); return Ok(true);
                case "save": return Ok(true, "已保存：" + Tuning.Save());
                case "reload": Tuning.LoadOnStartup(); return Ok(true, "已读取：" + Tuning.LastLoadSource);
                case "fullscreen": DevMode.ToggleFullscreen(); return Ok(true);
                case "lineup":   // ?a=lineup&k=c1a:hopper,rusher&path=/abs/file.png: the four heroes and those enemies standing in that room
                    return Ok(ActorLineup.Show(lvl, key, q.TryGetValue("path", out var lineupPng) ? lineupPng : null), key);
                case "record": return Ok(ActorLineup.Record(key, fv > 0f ? fv : 10f), "没给目录，或正在录");   // ?a=record&k=<dir>&v=<seconds>: real time, with sound
                case "frametime": ActorLineup.FrameTime(fv > 0f ? fv : 5f); return Ok(true, "测帧时间，结果在控制台");
                // how the actors sit in the room (ActorLighting, ContactShadow); each takes v
                case "actorlight": ActorLighting.Amount = Mathf.Clamp01(fv); return Ok(true, "actor light " + ActorLighting.Amount);
                case "actorlum": ActorLighting.Level = Mathf.Clamp(fv, .2f, 1.2f); return Ok(true, "actor brightness " + ActorLighting.Level);
                case "actorlift": ActorLighting.Lift = Mathf.Clamp(fv, 0f, .5f); return Ok(true, "extra brightness in the darkest rooms " + ActorLighting.Lift);
                case "actorcap": ActorLighting.Cap = Mathf.Clamp(fv, 0f, 4f); return Ok(true, "brightest a room lamp makes the actors " + ActorLighting.Cap);
                case "actorchroma": ActorLighting.Chroma = Mathf.Clamp01(fv); return Ok(true, "room hue on actors " + ActorLighting.Chroma);
                case "actordesat": ActorLighting.Desat = Mathf.Clamp01(fv); return Ok(true, "actor desat " + ActorLighting.Desat);
                case "actorfoot": ActorLighting.Foot = Mathf.Clamp01(fv); return Ok(true, "foot shade " + ActorLighting.Foot);
                case "actorrim": ActorLighting.Rim = Mathf.Clamp01(fv); return Ok(true, "rim " + ActorLighting.Rim);
                case "blackrim": LayeredCharacterView.BlackRim = Mathf.Clamp(fv, 0f, 4f); return Ok(true, "brighter rim on black mobs x" + (1f + LayeredCharacterView.BlackRim));
                case "shadowkind": FloorShadow.Kind = Mathf.Clamp((int)fv, 0, 2); return Ok(true, "shadow kind " + FloorShadow.Kind);   // 0 as it is, 1 a sharp ellipse, 2 the actor's own shape
                case "shadowset":   // ?a=shadowset&k=dark|foot|wide|flat|squash|lean|lamp&v=: the look of kinds 1 and 2
                    switch (key)
                    {
                        case "dark": FloorShadow.Dark = fv; break;
                        case "foot": FloorShadow.FootDark = fv; break;
                        case "wide": FloorShadow.Wide = fv; break;
                        case "flat": FloorShadow.Flat = fv; break;
                        case "squash": FloorShadow.Squash = fv; break;
                        case "lean": FloorShadow.Lean = fv; break;
                        case "lamp": FloorShadow.LampLean = fv; break;
                        default: return Ok(false, "k = dark|foot|wide|flat|squash|lean|lamp");
                    }
                    return Ok(true, key + " " + fv);
                case "shadowtour": return Ok(ShadowTour.Start(lvl, key, (int)fv), "不在单人迷宫里、没写目录（k=<dir>），或正在录");   // v = 0 cars, 1 summons, 奔袭机甲 and the cage, 2 the giraffe ridden, 3 the unicorn ridden
                case "shadowfilm": return Ok(ShadowFilm.Start(lvl, key, film: true), "没有主角、没写目录（k=<dir>），或正在录");   // one fight, the three kinds
                case "shadowshot": return Ok(ShadowFilm.Start(lvl, key, film: false), "没有主角、没写路径，或正在录");   // k = path without ending: this moment, the three kinds
                case "shadowput": return Ok(ShadowFilm.PutOne(lvl, key, fv), "没有这只怪");   // k = prefix, v = how far ahead: the room emptied, this one standing still in it (k empty: only emptied)
                case "shadowstage": return Ok(ShadowBench.Stage(lvl, fv > 0f), "不在单人迷宫里");   // the bench's scenes alone: v = 0 plain, 1 full
                case "shadowbench": return Ok(ShadowBench.Start(lvl, key, (int)fv), "不在单人迷宫里，或正在量");   // k = result file, v = rounds: the three kinds' cost, 12 enemies solo, then the fullest scene
                case "graphicsbench": return Ok(ShadowBench.Start(lvl, key, (int)fv, true), "不在单人迷宫里，或正在量");   // the same for 画质 高 / 中 / 低
                case "graphicsshots": return Ok(GraphicsShots.Start(lvl, key), "没有主角、没写目录，或正在拍");   // k = directory: each choice of 设置 · 画面, on and off
                case "graphics":   // 设置 · 画面: k = quality (v 2 high, 1, 0) | shaped | glow | fewer | shake | bright | vsync | cap | full
                    switch (key)
                    {
                        case "quality": GraphicsSettings.SetPreset((GraphicsSettings.Quality)Mathf.Clamp((int)fv, 0, 2)); break;
                        case "shaped": GraphicsSettings.SetShaped(fv > 0f); break;
                        case "glow": GraphicsSettings.SetGlow(fv > 0f); break;
                        case "fewer": GraphicsSettings.SetFewer(fv > 0f); break;
                        case "shake": GraphicsSettings.SetShake((int)fv); break;
                        case "bright": GraphicsSettings.SetBrightness(fv); break;
                        case "vsync": GraphicsSettings.SetVSync(fv > 0f); break;
                        case "cap": GraphicsSettings.SetCap((int)fv); break;
                    }
                    return Ok(true, $"{GraphicsSettings.Preset} shaped {GraphicsSettings.ShapedShadows} glow {GraphicsSettings.Glow} fewer {GraphicsSettings.FewerParticles} shake {GraphicsSettings.ShakeStep} bright {GraphicsSettings.Brightness:0.00} | " +
                        $"full {GraphicsSettings.Fullscreen} height {GraphicsSettings.Height} screen {Screen.width}x{Screen.height} {Screen.fullScreenMode} display {Display.main.systemWidth}x{Display.main.systemHeight} vsync {QualitySettings.vSyncCount} cap {Application.targetFrameRate} " +
                        $"kept {GraphicsSettings.Kept} trying {GraphicsSettings.Trying} {GraphicsSettings.TrialLeft} | bloom {SceneAmbience.GlowShown} shadow {FloorShadow.Kind} | focus {(UnityEngine.EventSystems.EventSystem.current && UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject.name : "")}");
                case "shadowdark": ContactShadow.Dark = Mathf.Clamp01(fv); return Ok(true, "shadow " + ContactShadow.Dark);
                case "shadowwide": ContactShadow.Wide = Mathf.Clamp(fv, .2f, 4f); return Ok(true, "shadow width x" + ContactShadow.Wide);
                case "shadowdeep": ContactShadow.Deep = Mathf.Clamp(fv, .02f, 1f); return Ok(true, "shadow depth " + ContactShadow.Deep);
                case "story":   // close every story card on screen (screenshots of a room)
                {
                    var card = Object.FindFirstObjectByType<StoryStage>();
                    int n = 0;
                    while (card && card.Showing && n < 200) { card.Skip(); n++; }
                    return Ok(true, n + " story steps closed");
                }
                case "storyseen":   // ?a=storyseen&k=1-C1,1-C5,2-C4: mark story scenes as played (map and route checks)
                {
                    int n = 0;
                    foreach (var id in (key ?? "").Split(',')) if (id.Length > 0 && CampaignState.Current.MarkSeen(id.Trim())) n++;
                    return Ok(true, n + " marked");
                }
                case "guide":       // ?a=guide&k=地图: open the field guide on a category
                    return Ok(LanMenu.DevOpenGuide(key ?? ""));
                case "storyplay":   // ?a=storyplay&k=2-F-2 (or @axiao for an achievement): act it here now, whatever room this is
                {
                    if (!lvl || !lvl.Story || string.IsNullOrEmpty(key)) return Ok(false, "no level story or k=scene missing");
                    if (key.StartsWith("@")) { lvl.Story.PlayAchievement(key.Substring(1)); return Ok(true, "1 card"); }
                    var scene = StoryScript.Main ? StoryScript.Main.Scene(key) : null;
                    if (scene == null || scene.rows.Length == 0) return Ok(false, "no scene " + key);
                    lvl.Story.Play(scene);
                    return Ok(true, scene.rows.Length + " rows");
                }
                case "storynext":   // the next story row (or finish the action on screen)
                {
                    var card = Object.FindFirstObjectByType<StoryStage>();
                    if (!card || !card.Showing) return Ok(false, "no story on screen");
                    card.Skip();
                    return Ok(true, !card.Showing ? "story over" : card.CurrentKey != "" ? card.CurrentKey : "action");
                }
                case "castfx":
                    if (key == "stress" && p) { p.StartCoroutine(CastFlashStress(p.transform.position, fv > .5f)); return Ok(true, fv > .5f ? "新的，6 秒" : "旧的，6 秒"); }   // k=stress&v=0|1: 80 spell flashes a second for 6 s, old or new (frame time)
                    if (key == "flash" && p) { p.StartCoroutine(CastFlashRows(p.transform.position)); return Ok(true, "上旧下新"); }   // k=flash: the old spell flash above, the new one below, four sizes, five times
                    FxBurst.Cast = fv > .5f; return Ok(true, "施法光效（粒子） " + (FxBurst.Cast ? "开" : "关"));   // ?a=castfx&v=0|1: the spell flash, charged J and wind-up as particles (主创 12-23)
                case "cast":    // ?a=cast&k=<skill id>: any route skill of the current hero, learned or not
                {
                    if (!p || key == null) return Ok(false, "hero or id missing");
                    DeveloperSkillAccess.DevCast = true;   // learned or not: the kits' Knows() checks pass from now on
                    var skill = p.Kit is YamiKit yami ? yami.TestSkill(key) : p.Kit?.PracticeSkill(key);
                    if (skill == null) return Ok(false, "no skill " + key);
                    skill.ReadyAt = 0f;
                    return Ok(p.UseSkillForTest(skill), key);
                }
                case "armour":   // ?a=armour[&v=<damage>]: Buck's armour and the three cooldowns; v: a blow of that much on it first (god mode aside)
                {
                    if (!p || p.Kit is not BuckKit { Combat: var suit } buck || !suit) return Ok(false, "not Buck");
                    if (fv > 0f)
                    {
                        bool god = Dev.God; Dev.God = false;
                        p.ApplyDamage(Mathf.RoundToInt(fv), new HitInfo { tick = true }, null);
                        Dev.God = god;
                    }
                    string cooling = string.Join(" ", System.Array.ConvertAll(new[] { "a", "b", "ult" }, s => $"{buck.PracticeSkill("gorilla.fumbo.ride." + s).CooldownLeft:0}"));
                    return Ok(true, $"{suit.FumboArmor ?? "none"} {suit.ArmorHp}/{suit.ArmorMax}, he {p.Hp}, cooling {cooling}");
                }
                case "tapj":    // one J press and release over two frames (confirms an aimed throw)
                {
                    if (!p) return Ok(false);
                    p.StartCoroutine(TapJ(p));
                    return Ok(true);
                }
                case "holdj":   // ?a=holdj&v=1.2: hold J that many seconds of game time, then let go (a charged shot)
                {
                    if (!p) return Ok(false);
                    p.StartCoroutine(HoldJ(p, fv > 0f ? fv : 1.2f));
                    return Ok(true);
                }
                case "click":   // ?a=click&k=更新内容: click the UI button of that name on screen (lobby pages too, where there is no hero)
                {
                    if (key == null) return Ok(false, "k missing");
                    var button = System.Array.Find(Object.FindObjectsByType<UnityEngine.UI.Button>(),
                        b => b.isActiveAndEnabled && b.gameObject.name == key);
                    if (!button || !button.interactable) return Ok(false, "no such button on screen: " + key);
                    button.onClick.Invoke();
                    return Ok(true, key);
                }
                case "press":   // ?a=press&k=b (a keyboard Key name) or k=dpadup / dpaddown / dpadleft / dpadright / padsouth / padeast, on the title pages too: press and release over two frames; v = seconds to hold a key
                {
                    MonoBehaviour by = p ? p : UnityEngine.Object.FindAnyObjectByType<LanMenu>();
                    if (!by || key == null) return Ok(false, "hero, menu or k missing");
                    // the editor drops queued input while another app has focus (the terminal driving it)
                    UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
                    UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    if (key.StartsWith("pad") || key.StartsWith("dpad"))
                    {
                        var pad = UnityEngine.InputSystem.Gamepad.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();
                        var button = key switch
                        {
                            "dpadup" => UnityEngine.InputSystem.LowLevel.GamepadButton.DpadUp,
                            "dpaddown" => UnityEngine.InputSystem.LowLevel.GamepadButton.DpadDown,
                            "dpadleft" => UnityEngine.InputSystem.LowLevel.GamepadButton.DpadLeft,
                            "dpadright" => UnityEngine.InputSystem.LowLevel.GamepadButton.DpadRight,
                            "padsouth" => UnityEngine.InputSystem.LowLevel.GamepadButton.South,
                            "padeast" => UnityEngine.InputSystem.LowLevel.GamepadButton.East,
                            _ => (UnityEngine.InputSystem.LowLevel.GamepadButton)(-1)
                        };
                        if ((int)button < 0) return Ok(false, "unknown pad button " + key);
                        by.StartCoroutine(PressPad(pad, button));
                        return Ok(true, key);
                    }
                    if (!System.Enum.TryParse<UnityEngine.InputSystem.Key>(key, true, out var k)) return Ok(false, "unknown key " + key);
                    var kb = UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
                    by.StartCoroutine(PressKey(kb, k, Mathf.Max(0f, fv)));
                    return Ok(true, k.ToString());
                }
                case "touch":   // ?a=touch&k=on|off|check|film: the touch buttons in the editor; check and film play them by fingers (TouchFilm)
                    return Ok(TouchFilm.Do(key));
                case "study":   // ?a=study&v=3: give the local hero v of each study resource (study checks without farming)
                {
                    var growth = LevelHud.LocalGrowth(lvl);
                    if (growth == null) return Ok(false, "no run growth here (camp trial, developer skills or LAN guest)");
                    for (int r = 0; r < StudyResource.Count; r++) growth.Add(r, Mathf.RoundToInt(fv));
                    return Ok(true);
                }
                case "learn":   // ?a=learn&k=<route>,<stage>: the solo hero studies that move once (as the 技能板; needs a cleared room and resources or attributes)
                {
                    var growth = lvl ? lvl.SoloGrowth : null;
                    var parts = (key ?? "").Split(',');
                    if (growth == null || parts.Length != 2 || !int.TryParse(parts[0], out int route) || !int.TryParse(parts[1], out int stage))
                        return Ok(false, "solo run only, k=<route>,<stage>");
                    string block = growth.StudyBlock(p.Def.id, route, stage);
                    return Ok(block == null && lvl.StudySoloSkill(route, stage), block ?? (lvl.StudyOpen ? null : "study is closed in this room"));
                }
                case "merchant":   // ?a=merchant: the trader beside the solo hero in any room, his panel open (panel checks)
                    if (!lvl || !lvl.DevSummonMerchant()) return Ok(false, "solo campaign only");
                    LanMenu.OpenMerchant(lvl);
                    return Ok(true);
                case "drop":    // ?a=drop&v=<resource 0-2>&k=<amount>: a solo pile at the hero's feet, not from the backpack (floor checks)
                {
                    int resource = Mathf.RoundToInt(fv), amount = 1;
                    if (key != null) int.TryParse(key, out amount);
                    if (!p || !StudyResource.Valid(resource) || amount < 1) return Ok(false, "hero, v=0-2 or k>=1 missing");
                    ResourceField.DropSolo(resource, amount, p.Body.x, p.Body.depth, lockSeat: 0);
                    return Ok(true);
                }
                case "tp":      // ?a=tp&v=<x>&k=<depth>: put the hero there and snap the camera (framing checks)
                {
                    if (!p || !float.TryParse(key, NumberStyles.Float, Inv, out var depth)) return Ok(false, "hero or k=depth missing");
                    p.Teleport(fv, depth, p.Facing);
                    lvl.SnapCamera();
                    return Ok(true);
                }
                case "critters":   // ?a=critters: where the floor critters are now (x,depth per critter), for framing checks
                {
                    var spots = new System.Collections.Generic.List<string>();
                    foreach (var c in Object.FindObjectsByType<Critter>(FindObjectsSortMode.None))
                    {
                        var b = c.GetComponent<DepthBody>();
                        spots.Add(c.name + " " + b.x.ToString("0.00", Inv) + " " + b.depth.ToString("0.00", Inv));
                    }
                    return Ok(true, string.Join("; ", spots));
                }
                case "roomshot":   // ?a=roomshot&path=/abs/file.png: the whole painted room as the camera draws it, 1080 high, no HUD
                {
                    var cam = Camera.main;
                    if (!cam || !q.TryGetValue("path", out var rp) || string.IsNullOrEmpty(rp)) return Ok(false, "path or camera missing");
                    float size = cam.orthographicSize, aspect = cam.aspect; var at = cam.transform.position; var target = cam.targetTexture;
                    float h = PaintedRoom.RoomTop - PaintedRoom.RoomBottom, w = LevelDirector.RoomMaxX - LevelDirector.RoomMinX;
                    int wide = Mathf.RoundToInt(1080f * w / h);
                    var rt = new RenderTexture(wide, 1080, 24);
                    cam.targetTexture = rt; cam.orthographicSize = h / 2f; cam.aspect = w / h;
                    cam.transform.position = new Vector3(LevelDirector.RoomMinX + w / 2f, (PaintedRoom.RoomTop + PaintedRoom.RoomBottom) / 2f, at.z);
                    var canvases = new List<Canvas>();
                    foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (cv.enabled) { cv.enabled = false; canvases.Add(cv); }
                    Canvas.ForceUpdateCanvases();
                    cam.Render();
                    foreach (var cv in canvases) cv.enabled = true;
                    var was = RenderTexture.active; RenderTexture.active = rt;
                    var tex = new Texture2D(wide, 1080, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, wide, 1080), 0, 0); tex.Apply();
                    RenderTexture.active = was;
                    cam.targetTexture = target; cam.orthographicSize = size; cam.aspect = aspect; cam.transform.position = at; cam.ResetAspect();
                    System.IO.File.WriteAllBytes(rp, tex.EncodeToPNG());
                    Object.Destroy(tex); rt.Release(); Object.Destroy(rt);
                    return Ok(true, $"{w:0.0} x {h:0.0} units from x {LevelDirector.RoomMinX:0.0}");
                }
                case "shot":    // ?a=shot&path=/abs/file.png, written at the end of the frame
                {
                    if (!q.TryGetValue("path", out var path) || string.IsNullOrEmpty(path)) return Ok(false, "path missing");
                    ScreenCapture.CaptureScreenshot(path);
                    return Ok(true, path);
                }
                default: return Ok(false, "unknown action " + a);
            }
        }
    }
}
#endif
