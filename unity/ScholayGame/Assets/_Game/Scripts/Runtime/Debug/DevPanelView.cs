#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ScholayGame
{
    // The player tool and floating Editor window render the same commands and live results.
    public sealed class DevPanelView
    {
        static readonly string[] Tabs = { "实时", "战斗", "战役", "道具与状态", "调参" };
        // enemies with a move of their own, to try it out (Enemy.Dash.cs, Enemy.Ranged.cs, Enemy.Blink.cs, Enemy.Ambush.cs);
        // the first chapters' grunts have theirs from the second playthrough on, and come with it here in any playthrough
        // (Enemy.Pounce.cs, Enemy.Hook.cs, Enemy.Spit.cs; DevApi "foe" v=2)
        static readonly (string id, string label)[][] Movers =
        {
            new[] { ("finpack", "合群鳍阵 · 突进"), ("rusher", "奔袭机甲 · 突进"), ("lockdown", "封控机甲 · 突进") },
            new[] { ("twintank", "双罐喷射手 · 远程"), ("armturret", "固定机械臂 · 远程"), ("courier", "传讯机甲 · 远程"), ("twinseal", "双印守卫 · 盖印") },
            new[] { ("predictor", "预判机甲 · 闪现"), ("doorkeeper", "自主守门者 · 闪现"), ("camomech", "拟色伏击机甲 · 绕后") },
            new[] { ("hopper", "外骨骼跳跃者 · 扑击"), ("tether", "拖索机 · 钩人"), ("indicator", "显色巡检球 · 吐酸") },
        };
        static readonly string[] SecondPlaythrough = { "hopper", "tether", "indicator" };
        readonly Action<string, string, string> command;
        readonly Vector2[] scroll = new Vector2[Tabs.Length];
        JObject state, tuning;
        Font font;
        GUIStyle heading, note;
        int tab, group;
        string sliderKey, editKey, editText, hover;
        float sliderValue;
        double nextSliderUpdate;
        public string Message { get; set; }

        public DevPanelView(Action<string, string, string> command) { this.command = command; }

        public static bool ChangesTuning(string action) =>
            action == "set" || action == "save" || action == "reload" || action.StartsWith("reset", StringComparison.Ordinal);

        public void Receive(string path, string json)
        {
            try
            {
                var data = JObject.Parse(json);
                if (data["error"] != null) { Message = (string)data["error"]; return; }
                if (path == "/api/state") state = data;
                else if (path == "/api/tuning") tuning = data;
                else Message = data.Value<bool>("ok")
                    ? data.Value<string>("msg") ?? "已执行"
                    : data.Value<string>("msg") ?? "当前游戏状态无法执行";
            }
            catch (Exception e) { Message = "无法读取游戏数据：" + e.Message; }
        }

        static string S(JToken t, string key) => (string)t?[key] ?? "";
        static int I(JToken t, string key) => (int?)t?[key] ?? 0;
        static float F(JToken t, string key) => (float?)t?[key] ?? 0f;
        static bool B(JToken t, string key) => (bool?)t?[key] ?? false;
        static JArray Items(JToken t, string key) => t?[key] as JArray ?? new JArray();
        static string Number(float value) => value.ToString("0.####", CultureInfo.InvariantCulture);
        void Act(string action, string v = null, string k = null) => command(action, v, k);
        void Button(string label, string action, string v = null, string key = null)
        {
            if (GUILayout.Button(label, GUILayout.MinHeight(27))) Act(action, v, key);
        }
        void Flag(string name, string action)
        {
            bool active = B(state?["flags"], action);
            Color old = GUI.backgroundColor;
            if (active) GUI.backgroundColor = new Color(.52f, .88f, .70f);
            Button((active ? "✓ " : "") + name, action);
            GUI.backgroundColor = old;
        }
        void Title(string label) { GUILayout.Space(9); GUILayout.Label(label, heading); }

        public void Draw()
        {
            if (!font) font = UiSkin.SystemFont(16);
            Font previous = GUI.skin.font;
            if (font) GUI.skin.font = font;
            if (heading == null)
            {
                heading = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, fontSize = 17 };
                note = new GUIStyle(GUI.skin.label) { font = font, wordWrap = true };
            }
            GUILayout.BeginVertical(GUI.skin.box, GUILayout.ExpandHeight(true));
            GUILayout.Label(state == null ? "正在连接游戏…" :
                $"帧率 {F(state, "fps"):0}    速度 {(B(state,"paused") ? "暂停" : Number(F(state,"speed")) + "×")}    敌人 {I(state,"enemies")}", heading);
            tab = GUILayout.Toolbar(tab, Tabs, GUILayout.Height(32));
            scroll[tab] = GUILayout.BeginScrollView(scroll[tab], GUILayout.ExpandHeight(true));
            if (state != null)
            {
                switch (tab)
                {
                    case 0: Live(); break;
                    case 1: Combat(); break;
                    case 2: Campaign(); break;
                    case 3: Inventory(); break;
                    case 4: TuningControls(); break;
                }
            }
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint) hover = GUI.tooltip;
            GUILayout.Label(!string.IsNullOrEmpty(hover) ? hover : Message ?? " ", note, GUILayout.MinHeight(24));
            GUILayout.EndVertical();
            GUI.skin.font = previous;
        }

        void Live()
        {
            Title("时间与显示");
            GUILayout.BeginHorizontal();
            foreach (string v in new[] { "1", "0.5", "0.25", "0.1" }) Button(v + "×", "speed", v);
            Button(B(state,"paused") ? "继续" : "暂停", "pause"); Button("单步", "step");
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); Flag("碰撞框", "hitboxes"); Flag("按键显示", "keys"); Button("切换全屏", "fullscreen"); GUILayout.EndHorizontal();
            Title("角色读数");
            var p = state["player"];
            if (p == null) GUILayout.Label("进入关卡后显示角色读数。", note);
            else
            {
                GUILayout.Label($"{S(p,"name")}  ·  {S(p,"weapon")}    {S(p,"state")}    {S(p,"form")}  {S(p,"kit")}", note);
                GUILayout.Label($"生命 {I(p,"hp")}/{I(p,"maxHp")}     弹药 {I(p,"ammo")}/{I(p,"maxAmmo")}     空中射击 {I(p,"airShots")}/{I(p,"maxAirShots")}", note);
                GUILayout.Label($"纵深 {F(p,"depth"):0.00}     高度 {F(p,"height"):0.00}     朝向 {(F(p,"facing") >= 0 ? "右" : "左")}     技能页 {I(p,"page") + 1}", note);
                if (p["stats"] is JObject stats)
                    GUILayout.Label(string.Join("     ", stats.Properties().Select(x => x.Name + " " + x.Value)), note);
            }
            Title("数值来源");
            GUILayout.Label(S(state, "tuningSource") + "  ·  已改 " + I(state, "tuningChanged") + " 项", note);
        }

        void Combat()
        {
            Title("开发者切角");
            var roster = Items(state, "characters");
            var occupied = Items(state, "characterOccupancy");
            int current = (int?)state["developerCharacterIndex"] ?? -1;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < roster.Count; i++)
            {
                string owner = i < occupied.Count ? (string)occupied[i] : "";
                bool previous = GUI.enabled;
                GUI.enabled = previous && i != current && string.IsNullOrEmpty(owner);
                Button((string)roster[i] + (i == current ? " · 当前" : string.IsNullOrEmpty(owner) ? "" : " · " + owner), "switch", i.ToString());
                GUI.enabled = previous;
            }
            GUILayout.EndHorizontal();
            Title("战斗开关");
            Flag("武器挂点", "weaponmounts");
            if (B(state["flags"], "weaponmounts"))
                GUILayout.Label("青框是手，橙点是握把，黄点是实际发射位置。\n" + S(state, "weaponMountText"), note);
            GUILayout.BeginHorizontal(); Flag("无敌", "god"); Flag("无限弹药", "ammo"); Flag("无冷却", "nocd"); Flag("冻结敌人", "freeze"); GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); Button("回满生命", "heal"); Button("装满弹药", "refill"); Button("填满怒气", "rage"); Flag("锁定怒气", "ragelock"); Button("进入金刚", "vajra"); GUILayout.EndHorizontal();
            Title("场上敌人");
            GUILayout.BeginHorizontal(); Button("刷一只", "spawn1"); Button("刷三只", "spawn3"); Button("刷精英", "tough"); Button("刷 Boss", "boss"); Flag("无尽刷怪", "endless"); Button("清场", "killall"); GUILayout.EndHorizontal();
            foreach (var row in Movers)
            {   // one of each enemy with a move of its own (DevApi "foe"), in front of the hero
                GUILayout.BeginHorizontal();
                foreach (var (id, label) in row) Button(label, "foe", Array.IndexOf(SecondPlaythrough, id) >= 0 ? "2" : null, id);
                GUILayout.EndHorizontal();
            }
            Title("技能");
            var skills = Items(state["player"], "skills");
            for (int i = 0; i < skills.Count; i++)
            {
                var s = skills[i];
                GUILayout.BeginHorizontal();
                if (GUILayout.Button((i + 1) + "  " + S(s,"name"), GUILayout.Width(140), GUILayout.MinHeight(28))) Act("skill", i.ToString());
                string blocked = S(s,"why");
                GUILayout.Label((blocked.Length > 0 ? blocked + " · " : "") + S(s,"desc") +
                    $"   冷却 {F(s,"cd"):0.0} 秒 · 已用 {I(s,"uses")} 次", note);
                GUILayout.EndHorizontal();
            }
        }

        // the playthrough the camp and chapter buttons jump into (0 = the save's own)
        static readonly string[] Cycles = { "沿用当前周目", "一周目", "二周目", "三周目" };
        int cycle;

        void Campaign()
        {
            Title("周目");
            cycle = GUILayout.Toolbar(cycle, Cycles, GUILayout.Height(28));
            string k = cycle > 0 ? cycle.ToString() : null;
            Title("章节");
            GUILayout.BeginHorizontal();
            Button("基地", "campaign", "0", k);
            for (int i = 1; i <= 6; i++) Button("第 " + i + " 章", "campaign", i.ToString(), k);
            GUILayout.EndHorizontal();
            GUILayout.Label(cycle > 0 ? $"跳进{Cycles[cycle]}：敌人按{Cycles[cycle]}的系数刷；换了周目，局内技能和资源从头算，和正常进入新周目一样。" :
                "沿用存档当前的周目；要进二周目先在上面选。", note);
            Title("周目与结局");
            GUILayout.BeginHorizontal();
            for (int i = 1; i <= 3; i++) Button(i + " 周目最终战", "campaign", "7", i.ToString());
            Button("隐藏战", "campaign", "8", "3");
            GUILayout.EndHorizontal();
            Title("进度");
            GUILayout.BeginHorizontal(); Button("跳过当前房间", "campaignskip"); Button("重置战役存档", "campaignreset"); GUILayout.EndHorizontal();
        }

        void Inventory()
        {
            var run = state["run"];
            Title("经费与背包");
            GUILayout.BeginHorizontal();
            GUILayout.Label($"经费 {I(run,"currency")}    遗落 {I(run,"dropped")}");
            Button("+100 经费", "currency", "100"); Button("清空宝物", "cleartreasures");
            GUILayout.EndHorizontal();
            GUILayout.Label("宝物  " + string.Join("、", Items(run, "treasures").Select(x => (string)x)), note);
            GUILayout.Label("试剂  " + string.Join("  /  ", Items(run, "reagents").Select(x => x.Type == JTokenType.Null ? "空" : S(x,"name") + " ×" + I(x,"count"))), note);
            Catalog("添加宝物", "treasureList", "treasure");
            Catalog("添加试剂", "reagentList", "reagent");
            Catalog("给场上敌人施加状态", "statusList", "status");
        }

        void Catalog(string title, string key, string action)
        {
            Title(title);
            JArray items = Items(state, key);
            for (int i = 0; i < items.Count; i += 4)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < Math.Min(i + 4, items.Count); j++)
                {
                    var item = items[j];
                    if (GUILayout.Button(new GUIContent(S(item,"name"), S(item,"desc")), GUILayout.MinHeight(27))) Act(action, S(item,"id"));
                }
                GUILayout.EndHorizontal();
            }
        }

        void TuningControls()
        {
            var groups = Items(tuning, "groups");
            if (groups.Count == 0) { GUILayout.Label("正在读取调参项…", note); return; }
            Title("参数组");
            int selected = GUILayout.SelectionGrid(group, groups.Select(x => S(x, "title")).ToArray(), 3);
            if (selected != group) { group = selected; editKey = null; }
            var selectedGroup = groups[group];
            GUILayout.BeginHorizontal();
            Button("保存", "save"); Button("重新读取", "reload"); Button("恢复本组", "resetgroup", S(selectedGroup,"id")); Button("恢复全部默认值", "resetall");
            GUILayout.EndHorizontal();
            GUILayout.Label(S(tuning, "source") + "    已改 " + I(state, "tuningChanged") + " 项", note);
            foreach (var p in Items(selectedGroup, "params"))
            {
                string key = S(p, "key");
                float value = sliderKey == key ? sliderValue : F(p, "value");
                GUILayout.BeginHorizontal();
                GUILayout.Label((B(p,"changed") ? "● " : "") + S(p,"label"), GUILayout.Width(150));
                float slid = GUILayout.HorizontalSlider(value, F(p,"min"), F(p,"max"), GUILayout.MinWidth(45), GUILayout.ExpandWidth(true));
                if (B(p, "int")) slid = Mathf.Round(slid);
                if (!Mathf.Approximately(slid, value))
                {
                    sliderKey = key;
                    sliderValue = slid;
                    editKey = null;
                    if (Time.realtimeSinceStartupAsDouble >= nextSliderUpdate)
                    {
                        nextSliderUpdate = Time.realtimeSinceStartupAsDouble + .12d;
                        Act("set", Number(slid), key);
                    }
                }
                string shown = editKey == key ? editText : Number(sliderKey == key ? sliderValue : value);
                string typed = GUILayout.TextField(shown, GUILayout.Width(66));
                if (typed != shown) { editKey = key; editText = typed; }
                if (GUILayout.Button("应用", GUILayout.Width(45)))
                {
                    if (float.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out float entered) && !float.IsNaN(entered) && !float.IsInfinity(entered))
                    {
                        Act("set", Number(entered), key);
                        editKey = null;
                    }
                    else Message = "请输入有效数字";
                }
                if (GUILayout.Button(new GUIContent("还原", "默认值 " + Number(F(p,"def"))), GUILayout.Width(45))) { editKey = null; Act("reset", null, key); }
                GUILayout.EndHorizontal();
            }
            if (sliderKey != null && Event.current.rawType == EventType.MouseUp)
            {
                Act("set", Number(sliderValue), sliderKey);
                sliderKey = null;
            }
        }
    }
}
#endif
