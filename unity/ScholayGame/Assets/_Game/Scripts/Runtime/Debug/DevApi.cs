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

        static System.Collections.IEnumerator HoldJ(PlayerController p, float seconds)
        {
            p.autoFire = true; yield return new WaitForSeconds(seconds); p.autoFire = false;
        }

        static System.Collections.IEnumerator PressKey(UnityEngine.InputSystem.Keyboard kb, UnityEngine.InputSystem.Key key)
        {
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(key));
            yield return null; yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState());
        }

        static System.Collections.IEnumerator PressPad(UnityEngine.InputSystem.Gamepad pad, UnityEngine.InputSystem.LowLevel.GamepadButton button)
        {
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(pad, new UnityEngine.InputSystem.LowLevel.GamepadState().WithButton(button));
            yield return null; yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(pad, new UnityEngine.InputSystem.LowLevel.GamepadState());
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
                case "campaignreset":
                    CampaignState.Reset();
                    UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                    return Ok(true, "存档已清空，回到一周目开头");
                case "campaignskip":
                    if (!lvl || !lvl.CampaignMode) return Ok(false, "不在战役模式");
                    lvl.ClearEnemies(); lvl.OpenExit();
                    p?.Teleport(LevelDirector.ExitX, CampaignState.Current.FirstChapterPracticeRoom ? DepthBody.MaxDepth : 1.2f, 1f);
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
                case "heal": if (p) p.Heal(); return Ok(p);
                case "refill": if (p) p.SetAmmo(p.Def.ammo); return Ok(p);
                case "rage":
                case "vajra":
                case "ragelock":
                {
                    if (!p) return Ok(false);
                    int buck = CharacterDef.Roster.FindIndex(x => x.id == "gorilla");
                    if (p.CharIndex != buck && !CharacterSelection.TryDeveloperSwitch(buck, out var blocked)) return Ok(false, blocked);
                    var bk = p.Kit as BuckKit;
                    if (bk == null) return Ok(false);
                    if (a == "ragelock") Dev.RageLock = !Dev.RageLock;
                    if (a == "rage") bk.DevFillRage();
                    if (a == "vajra") bk.DevVajra();
                    return Ok(true, a == "vajra" ? "已进入金刚" : a == "rage" ? "怒气已满，技能 1 变身" : Dev.RageLock ? "怒气锁满：开" : "怒气锁满：关");
                }
                case "switch":
                    bool switched = CharacterSelection.TryDeveloperSwitch(Mathf.RoundToInt(fv), out var reason);
                    return Ok(switched, reason);
                case "currency": run?.AddCurrency(Mathf.RoundToInt(fv)); return Ok(run != null);
                case "treasure": run?.AddTreasure(ItemCatalog.Find(v)); return Ok(run != null);
                case "cleartreasures": run?.ClearTreasures(); return Ok(run != null);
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
                case "actorlight": ActorLighting.Amount = Mathf.Clamp01(fv); return Ok(true, "actor light " + ActorLighting.Amount);
                case "actordesat": ActorLighting.Desat = Mathf.Clamp01(fv); return Ok(true, "actor desat " + ActorLighting.Desat);
                case "story":   // close every story card on screen (screenshots of a room)
                {
                    var card = Object.FindFirstObjectByType<StoryCard>();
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
                case "storyplay":   // ?a=storyplay&k=3-C4 (or 3-F/pre, or @axiao for an achievement card): show it now (art checks)
                {
                    if (!lvl || !lvl.Story || string.IsNullOrEmpty(key)) return Ok(false, "no level story or k=scene missing");
                    if (key.StartsWith("@")) { lvl.Story.Play(new[] { new StoryPage { achievement = key.Substring(1) } }); return Ok(true, "1 page"); }
                    int slash = key.IndexOf('/');
                    var pages = StoryPage.Build(slash < 0 ? key : key.Substring(0, slash), slash < 0 ? "" : key.Substring(slash + 1));
                    if (pages.Count == 0) return Ok(false, "no pages for " + key);
                    lvl.Story.Play(pages);
                    return Ok(true, pages.Count + " pages");
                }
                case "storynext":   // turn one story page (or finish the action on screen)
                {
                    var card = Object.FindFirstObjectByType<StoryCard>();
                    if (!card || !card.Showing) return Ok(false, "no story on screen");
                    card.Skip();
                    var page = card.CurrentPage;
                    return Ok(true, card.Showing ? page != null ? page.Key : "action" : "story over");
                }
                case "cast":    // ?a=cast&k=<skill id>: any route skill of the current hero, learned or not
                {
                    if (!p || key == null) return Ok(false, "hero or id missing");
                    var skill = p.Kit is YamiKit yami ? yami.TestSkill(key) : p.Kit?.PracticeSkill(key);
                    if (skill == null) return Ok(false, "no skill " + key);
                    skill.ReadyAt = 0f;
                    return Ok(p.UseSkillForTest(skill), key);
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
                case "press":   // ?a=press&k=b (a keyboard Key name) or k=dpadup / padsouth / padeast: press and release over two frames
                {
                    if (!p || key == null) return Ok(false, "hero or k missing");
                    // the editor drops queued input while another app has focus (the terminal driving it)
                    UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
                    UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    if (key.StartsWith("pad") || key.StartsWith("dpad"))
                    {
                        var pad = UnityEngine.InputSystem.Gamepad.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();
                        var button = key switch
                        {
                            "dpadup" => UnityEngine.InputSystem.LowLevel.GamepadButton.DpadUp,
                            "padsouth" => UnityEngine.InputSystem.LowLevel.GamepadButton.South,
                            "padeast" => UnityEngine.InputSystem.LowLevel.GamepadButton.East,
                            _ => (UnityEngine.InputSystem.LowLevel.GamepadButton)(-1)
                        };
                        if ((int)button < 0) return Ok(false, "unknown pad button " + key);
                        p.StartCoroutine(PressPad(pad, button));
                        return Ok(true, key);
                    }
                    if (!System.Enum.TryParse<UnityEngine.InputSystem.Key>(key, true, out var k)) return Ok(false, "unknown key " + key);
                    var kb = UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
                    p.StartCoroutine(PressKey(kb, k));
                    return Ok(true, k.ToString());
                }
                case "study":   // ?a=study&v=3: give the local hero v of each study resource (study checks without farming)
                {
                    var growth = LevelHud.LocalGrowth(lvl);
                    if (growth == null) return Ok(false, "no run growth here (camp trial, developer skills or LAN guest)");
                    for (int r = 0; r < StudyResource.Count; r++) growth.Add(r, Mathf.RoundToInt(fv));
                    return Ok(true);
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
