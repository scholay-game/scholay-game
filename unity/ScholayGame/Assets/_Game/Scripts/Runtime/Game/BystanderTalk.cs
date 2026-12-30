using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 没入队的主角站在空投箱旁说一两句 (收尾二, stage 7 plan 7g; 第一百二十七段: Claude 按章先写一版, 6 章 × 4 人 × 2 句,
    /// 带线索, 主创看过再定; 第五张清单 12-19: 不带名字，长的缩短). A hero nobody plays waits in a cleared room (LevelDirector.Party: by the air-drop crate when
    /// one fell, else by the exit). When this machine's hero comes up to one, it says one of its two lines for the
    /// chapter, once a room. Which line goes by how many rooms the run has entered and who speaks, so every machine
    /// shows the same; each machine shows it to its own player (no message).
    public sealed class BystanderTalk : MonoBehaviour
    {
        const float Reach = 2.4f, ReachDepth = 1.4f, Seconds = 4f;

        // [chapter 1..6][roster index: rhino, gorilla (巴克), giraffe (雅美), zebra (热烈)][line]
        static readonly string[][][] Lines =
        {
            new[]
            {   // 1 斯科拉学校: 天才班, 物理实验的评分标准, 禁闭室按座位表敲墙
                new[] { "评分表只认标准答案，做对了也没用？", "禁闭室的墙是空的。座位表上那个空位是谁？" },
                new[] { "警铃一响，防火门就落。", "门锁新换了，旧锁还挂在外面。" },
                new[] { "操场上的脚印全朝着一个方向，像排过队。", "座位表上少了一个名字，我数了三遍。" },
                new[] { "这里的粉笔灰里有一点点魔力，很淡。", "禁闭室？听起来像关过很厉害的人。" },
            },
            new[]
            {   // 2 卢德萨娱乐城: 黑拳台, 后厨旁的后门实验室, 夜市商人
                new[] { "黑拳台两台机甲，用同一种关节油。", "后厨的冰柜不冷，里面放的不是吃的。" },
                new[] { "赔率一直在变，有人在后面看着。", "后门那条走廊，地上有轮子压过的印子。" },
                new[] { "夜市的商人，会跟着我们走。", "舞台转过来时，墙后面有声音。" },
                new[] { "这里的灯太亮了，亮得像在藏东西。", "骰子的点数有花纹，不是随便刻的。" },
            },
            new[]
            {   // 3 拉科拉水族研究所: 水位警报, 小舱房, 旧实验室废墟 (四人当年逃出来的地方)
                new[] { "水位一涨，水密门就落，像在把什么关起来。", "这股消毒水的味道……我好像闻过。" },
                new[] { "挑战房打得快，泄洪就听我们的。", "旧实验室那边，我不想去。" },
                new[] { "这里的鱼都不怕人。它们见过很多人。", "我们小时候……是不是从这种走廊跑出去过？" },
                new[] { "水底下有光，一闪一闪的，像在数数。", "四个人一起的时候，那扇门才会开吧。" },
            },
            new[]
            {   // 4 卡尔肯算力中心: 三条迹象 (机房不发热、耗电对不上、电解液运进来), 空白区, 图灵测试
                new[] { "这么多机柜，机房却一点都不热。", "运进来的电解液，够泡一整栋楼。" },
                new[] { "电表和机柜对不上，差的电去哪了？", "地图右上角的空白，像是被擦掉了。" },
                new[] { "那只鹦鹉学人说话，学得太像了。", "冷通道打开的时候，风里有一股甜味。" },
                new[] { "这里的算力是活的，我能感觉到它在呼吸。", "它问你问题的时候，其实是在学你。" },
            },
            new[]
            {   // 5 库里恩会堂: 奥内齐, 档案室里的《肖莱市政设施总图》, 封控机甲封住中轴
                new[] { "档案室那份总图，能点亮整座城的路。", "中轴走廊一封，只能从两翼绕。" },
                new[] { "那个飞快的家伙，八秒抓不住就没了。", "会堂的票数，好像早就数好了。" },
                new[] { "奥内齐跑过的那扇门，贴上了封条。", "两翼的厅长得一样，但回声不一样。" },
                new[] { "这里每个人都在表决，可是没人说话。", "封控机甲一倒，门就重新开了。" },
            },
            new[]
            {   // 6 特莫拉教堂: 日影, 朱鹭老师的教堂学校教室, 交叉口正下方的地下
                new[] { "正午的光照到哪，哪里的墙就会开门。", "朱鹭老师还在耳堂那边上课吗？" },
                new[] { "祭坛一转，来的路就变了。", "交叉口下面是空的，脚步声不对。" },
                new[] { "彩窗上的鸟，和老师的样子很像。", "打完圣像，路会往下走。" },
                new[] { "阴影里的房间，换了用途不会说。", "神谕说的话，都是给听得懂的人的。" },
            },
        };

        /// The line roster index `hero` says in `chapter` for the run's `roomsEntered` (null when none is written).
        internal static string Line(int chapter, int hero, int roomsEntered)
        {
            if (chapter < 1 || chapter > Lines.Length || hero < 0 || hero >= Lines[chapter - 1].Length) return null;
            var two = Lines[chapter - 1][hero];
            return two[(roomsEntered + hero) % two.Length];
        }

        LevelDirector level;
        readonly HashSet<int> spoken = new();
        readonly Dictionary<int, (Vector2 at, float since)> still = new();   // a hero speaks once it stands (not walking in)
        string roomKey;
        int speaker = -1;
        Vector3 speakerHead;
        float until;

        /// What this machine said last (the LAN check): roster index and words.
        internal static int LastHero = -1;
        internal static string LastSaid;

        void Awake() => level = GetComponent<LevelDirector>();

        /// The talk is drawn (主创 12-22: 「闲聊字幕关掉」: not by default, alone or in co-op; the lines and who would say
        /// them stay, ?a=chatter&v=1 shows them).
        internal static bool Shown;

        void Update()
        {
            if (!level || !level.CampaignMode) return;
            var s = CampaignState.Current;
            if (s == null || !s.UsesMaze || level.Node.kind == NodeKind.Hub || level.Node.kind == NodeKind.Interlude) return;
            string key = s.chapter + ":" + s.MazeCell + ":" + s.Layout.roomsEntered;
            if (key != roomKey) { roomKey = key; spoken.Clear(); still.Clear(); speaker = -1; }
            var standing = new List<(int, DepthBody)>();
            foreach (var (hero, body) in Speakers())
            {
                if (!body) continue;
                if (body.height > .02f) { still.Remove(hero); continue; }   // on its ladder, or still above
                var here = new Vector2(body.x, body.depth);
                if (!still.TryGetValue(hero, out var was) || (was.at - here).sqrMagnitude > .0004f) still[hero] = (here, Time.time);
                else if (Time.time - was.since >= .5f) standing.Add((hero, body));
            }
            if (Time.time < until) return;
            speaker = -1;
            if (!Local(out var at)) return;
            // the nearest one standing within reach who has not spoken in this room
            standing.RemoveAll(o => spoken.Contains(o.Item1) || Mathf.Abs(o.Item2.x - at.x) > Reach || Mathf.Abs(o.Item2.depth - at.y) > ReachDepth);
            standing.Sort((a, b) => (new Vector2(a.Item2.x, a.Item2.depth) - at).sqrMagnitude.CompareTo((new Vector2(b.Item2.x, b.Item2.depth) - at).sqrMagnitude));
            foreach (var (hero, body) in standing)
            {
                string words = Line(s.chapter, hero, s.Layout.roomsEntered);
                if (words == null) continue;
                spoken.Add(hero);
                speaker = hero; speakerHead = body.GroundPoint + Vector3.up * 2.3f; until = Time.time + Seconds;
                LastHero = hero; LastSaid = words;
                Debug.Log($"[Bystander] {CharacterDef.Roster[hero].displayName}: {words}");
                return;
            }
        }

        /// This machine's hero (x, depth).
        bool Local(out Vector2 at)
        {
            at = default;
            if (LanSession.InGame)
            {
                if (!LanWorld.TrySeatState(LanSession.LocalSeat, out var pos, out var hp, out _) || hp <= 0) return false;
                at = new Vector2(pos.x, pos.y);
                return true;
            }
            var p = level.Player;
            if (!p || !p.IsAlive) return false;
            at = new Vector2(p.X, p.Depth);
            return true;
        }

        /// The heroes standing by: the host's (or the single player's) own; on a guest, the host's pictures of them.
        IEnumerable<(int, DepthBody)> Speakers()
        {
            if (LanSession.InGame && !LanSession.IsHost)
            {
                if (LanWorld.Current) foreach (var r in LanWorld.Current.BystanderReplicas(level)) yield return r;
                yield break;
            }
            foreach (var pair in level.BystanderPairs)
                if (pair.Value && pair.Value.TryGetComponent<DepthBody>(out var b)) yield return (pair.Key, b);
        }

        void OnGUI()
        {
            if (!Shown || speaker < 0 || Time.time >= until || LanMenu.BlocksInput || !Camera.main) return;
            StonePlate.Say(Camera.main.WorldToScreenPoint(speakerHead), LastSaid, 320f);   // no 「名字：」 (第五张清单): the hero it floats over is the one speaking
        }
    }
}
