using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 第 4 章图灵测试房 (主创 第一百零五段: 「算力中心用那个图灵测试房间（必出）来决定，一方面猜对了有奖励，猜错了没奖励，
    /// 另一方面，会根据作答的结果，额外判定开什么门，也是哑谜」; planning 7d, 第一百二十七段: 第一版不接模型, 按种子抽).
    /// One of chapter 4's 「趣」 rooms (by the run's seed) holds two booths and their host 恩吉鲁图 (a grey parrot). When a
    /// hero comes near, the parrot asks two questions and each booth answers; one booth is a machine. A hero stands at a
    /// booth and presses E to name it the machine: right pays every hero 经费, wrong pays nothing. Either way the side
    /// chosen notes which corridor opens in the next fight (seeded, no real meaning: the riddle). One guess a party.
    /// Every machine builds the room from the seed; the host runs the talk and the guess and sends where it stands
    /// (`maze.turing`); guests press E through LanWorld like the fire alarm.
    public sealed class MazeTuring : MonoBehaviour
    {
        internal const int Chapter = 4;
        /// The test's own painted room: two glass booths, a desk between them with the parrot's stand (outputs/2026-12-20-趣味房整间/说明.md).
        internal const string Room = "ftu";
        /// In the painting's pixels: the middle of each booth's glass and the box of its patches, the top of the stand.
        static readonly (int middle, int x0, int x1)[] Booths = { (3040, 2880, 3252), (3770, 3600, 3990) };
        const int BoothY0 = 51, BoothY1 = 690, StandPx = 3360, StandPy = 433;
        static readonly string[] Lights = { "white", "green", "red" };
        internal static int Reward = 40;
        const float LineSeconds = 2.8f, Reach = 1.6f, ReachDepth = .8f, Near = 5.5f;
        const int Lines = 6, GuessFrom = 3;   // two rounds of question, left, right; a guess once the first round is said

        /// The LAN check and the dev action: build it in the room the party stands in, whatever the chapter.
        internal static bool TestHere;
        /// In MazeLayout.used: the party has named a booth this chapter. It is kept with the run (the save, the voyage a
        /// guest gets), so leaving the game and coming back does not stand the test up again for another reward.
        internal const string Mark = "turing!";
        internal static bool Answered(CampaignState s) => s != null && s.Layout.used.Contains(Mark);
        /// False: it was noted already.
        internal static bool NoteAnswered(CampaignState s)
        {
            if (s == null || Answered(s)) return false;
            s.Layout.used.Add(Mark);
            return true;
        }

        sealed class Talk { public string q, human, machine; public Talk(string q, string h, string m) { this.q = q; human = h; machine = m; } }
        static readonly Talk[] Talks =
        {
            new("你今天早上吃了什么？", "豆浆油条，油条有点凉了。", "我摄入了一份均衡的早餐，营养全面，令人满意。"),
            new("说一个你讨厌的东西。", "蚊子。还有周一。", "作为一个助手，我没有个人好恶，但很乐意帮你列举常见的讨厌事物。"),
            new("一加一等于几？", "二啊，你问这个干嘛？", "等于二。如需进一步的数学帮助，请随时告诉我！"),
            new("讲个笑话。", "……想不出来，你先讲。", "为什么程序员分不清万圣节和圣诞节？因为 Oct 31 = Dec 25。"),
            new("你小时候怕什么？", "怕黑，现在也有点。", "我没有童年，不过很多人小时候怕黑，这很正常。"),
            new("今天天气怎么样？", "不知道，这屋里没窗。", "我无法获取实时天气信息，建议查看当地天气预报。"),
            new("你是机器吗？", "你才是机器。", "我不是机器。我是一个普通的人类，喜欢人类的活动。"),
        };

        internal static MazeTuring Current;
        LevelDirector level;
        readonly SpriteRenderer[,] lit = new SpriteRenderer[2, 3];   // each booth's glass lit white, green, red
        NpcIdle parrot;
        static float BoothDepth => DepthBody.MaxDepth - .5f;
        static float PaintX(float px) => LevelDirector.RoomMinX + px / 100f;
        static float MiddleX => PaintX((Booths[0].middle + Booths[1].middle) / 2f);
        bool machineLeft;
        Talk[] talks;
        string key;

        // where it stands: the host's, mirrored on guests
        internal int Line = -1;   // -1 waiting for a hero; 0..5 the line being said; 6 all said
        internal int Guess = -1;  // 0 left, 1 right
        float lineAt, sendAt, verdictUntil;

        static uint Seed(CampaignState s, uint salt) => unchecked(MazeRng.ChapterSeed(s.mazeSeed, s.chapter) ^ salt);

        /// The 「趣」 room of this chapter's maze that holds the test, by the seed (the same on every machine), or null.
        internal static string Cell(CampaignState s)
        {
            if (s == null || !s.UsesMaze) return null;
            var fun = new List<string>();
            foreach (var c in s.MazeRoomCells()) if (s.MazeCodeIn(s.Layout, c) == "趣") fun.Add(c);
            if (fun.Count == 0) return null;
            // 12-22 (只开不关; 总台: 第 4 章次数要够): a fun room the party can walk to and where a door can open, when
            // the deal has one
            var good = fun.FindAll(c => MazeShifts.OpenableAsDealt(s, c));
            if (good.Count > 0) fun = good;
            fun.Sort(string.CompareOrdinal);
            return fun[(int)(new MazeRng(Seed(s, 0x7u)).Next() * fun.Count) % fun.Count];
        }

        /// Naming the right booth opens the door that stands shut in this room's wall; the wrong one changes nothing
        /// (主创 12-22: 后五章只开不关).
        internal const string Right = MazeShifts.Open + ":by=turing";

        /// Every machine, when a room is built: the test room of chapter 4, until the party has guessed.
        internal static void RoomBuilt(LevelDirector level)
        {
            var s = CampaignState.Current;
            var n = level.Node;
            if (!level.CampaignMode || LanMenu.CampPractice != null || s == null || !s.UsesMaze || n.cell == null) return;
            if (!TestHere && (s.chapter != Chapter || n.cell != Cell(s) || (n.kind != NodeKind.Curio && n.kind != NodeKind.Fun))) return;
            // the host decides, as the party walks in, the door a right answer opens: it stands shut in the wall
            if ((!LanSession.Active || LanSession.IsHost) && (s.chapter == Chapter || TestHere) && !Answered(s)) MazeTriggerRoom.Arm(level);
            Build(level);
        }

        internal static MazeTuring Build(LevelDirector level)
        {
            var s = CampaignState.Current;
            string key = s.mazeSeed + ":" + s.chapter;
            if (Answered(s) && !TestHere) return null;
            if (Current) Destroy(Current.gameObject);
            var t = new GameObject("Turing test").AddComponent<MazeTuring>();
            t.level = level; t.key = key;
            Current = t;
            var rng = new MazeRng(Seed(s, 0x70u));
            t.machineLeft = rng.Next() < .5;
            int i = (int)(rng.Next() * Talks.Length) % Talks.Length, j = (i + 1 + (int)(rng.Next() * (Talks.Length - 1))) % Talks.Length;
            t.talks = new[] { Talks[i], Talks[j] };
            for (int side = 0; side < 2; side++)
                for (int k = 0; k < Lights.Length; k++)
                {
                    string id = $"booth-{side + 1}-{Lights[k]}";
                    var sr = t.lit[side, k] = DoorPaint.Stretch(t.transform, id, $"room-{Room}-{id}", Booths[side].x0, BoothY0, Booths[side].x1, BoothY1, -39, -.1f);
                    if (sr && k > 0) sr.color = new Color(1f, 1f, 1f, .7f);   // the verdict fills the glass: held back, no brighter than the fights' lights
                }
            t.Light(0, -1); t.Light(1, -1);
            var bird = level.SpawnNpc("ngirutu", PaintX(StandPx), DepthBody.MaxDepth, Resident.None);
            if (bird)
            {   // up on its stand: every machine stands its own, a guest's copy of the host's would stand on the floor
                bird.transform.SetParent(t.transform, true);
                t.parrot = bird.GetComponent<NpcIdle>();
                t.parrot.ownOnEach = true;
                var body = t.parrot.Body;
                body.seatLift = PaintedRoom.RoomTop - StandPy / 100f - DepthBody.ScreenY(body.depth);
                if (body.shadow) body.shadow.gameObject.SetActive(false);
            }
            Debug.Log($"[Maze] Turing test in {level.Node.cell}: the machine sits {(t.machineLeft ? "left" : "right")}");
            return t;
        }

        /// Booth `side`'s glass lit (an index of Lights), or dark (-1).
        void Light(int side, int light)
        {
            for (int k = 0; k < Lights.Length; k++) if (lit[side, k]) lit[side, k].enabled = k == light;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        static Vector2 BoothSpot(int side) => new(PaintX(Booths[side].middle), BoothDepth);

        /// The booth a hero at `at` (x, depth) stands at: 0 left, 1 right, -1 none.
        int SideAt(Vector2 at)
        {
            for (int side = 0; side < 2; side++)
            {
                var b = BoothSpot(side);
                if (Mathf.Abs(at.x - b.x) <= Reach && Mathf.Abs(at.y - b.y) <= ReachDepth) return side;
            }
            return -1;
        }

        bool CanGuess => Guess < 0 && Line >= GuessFrom;

        /// The prompt for a hero at `at`, or null (NpcConversation; on guests from the host's state).
        internal static string Hint(Vector2 at)
        {
            if (!Current || !Current.CanGuess) return null;
            int side = Current.SideAt(at);
            return side < 0 ? null : "E";   // the key alone: the hero stands at the booth it names
        }

        internal static Vector2? Spot(int side) => Current ? BoothSpot(side) : null;
        /// Checks: the light on a booth's glass now (white, green, red), or null.
        internal static string LightOn(int side)
        {
            if (Current) for (int k = 0; k < Lights.Length; k++) if (Current.lit[side, k] && Current.lit[side, k].enabled) return Lights[k];
            return null;
        }

        /// A hero pressed E (the single player's, or a co-op hero's on the host). True when it named a booth.
        internal static bool Interact(PlayerController p)
        {
            if (!Current || !p || !Current.CanGuess) return false;
            int side = Current.SideAt(new Vector2(p.Body.x, p.Body.depth));
            if (side < 0) return false;
            p.InteractPose();
            Current.Decide(side);
            return true;
        }

        bool Correct => Guess >= 0 && (Guess == 0) == machineLeft;

        void Decide(int side)
        {
            Guess = side;
            var s = CampaignState.Current;
            bool first = NoteAnswered(s);   // the reward is paid once a chapter, whatever stood the test up again
            if (Correct && (first || TestHere))
            {
                if (LanSession.Active) LanProgress.PayEveryone(Reward);
                else RunState.Current?.AddCurrency(Reward);
            }
            bool noted = MazeTriggerRoom.Resolve(s, Correct, "turing");
            if (!noted && first) { if (LanSession.Active) LanProgress.MazeChanged(); else s.Save(); }   // no door was armed: keep the answer all the same
            GameAudio.Play(Correct ? GameAudio.Cue.Pickup : GameAudio.Cue.Denied);
            Debug.Log($"[Maze] Turing test: named the {(side == 0 ? "left" : "right")} booth, {(Correct ? "right" : "wrong")}; {(noted ? Correct ? "its door opens" : "nothing changes" : "no door was ready here")}");
            Shown();
            sendAt = 0;
        }

        void Update()
        {
            if (!level) return;
            float now = Time.time;
            bool host = !LanSession.Active || LanSession.IsHost;
            if (host)
            {
                if (Line < 0 && AnyHeroNear()) { Line = 0; lineAt = now; Shown(); }
                else if (Line >= 0 && Line < Lines && now - lineAt >= LineSeconds) { Line++; lineAt = now; Shown(); }
                if (LanSession.Active && now >= sendAt)
                {
                    sendAt = now + .25f;
                    LanSession.Broadcast("maze.turing", JsonUtility.ToJson(new State { line = Line, guess = Guess }));
                }
            }
        }

        bool AnyHeroNear()
        {
            if (LanSession.Active)
            {
                foreach (var slot in LanSession.Slots)
                {
                    var a = LanWorld.ForSeat(slot.seat);
                    if (slot.online && a && a.IsAlive && Mathf.Abs(a.Body.x - MiddleX) <= Near) return true;
                }
                return false;
            }
            var p = level.Player;
            return p && p.IsAlive && Mathf.Abs(p.Body.x - MiddleX) <= Near;
        }

        [Serializable] sealed class State { public int line, guess; }

        /// A guest: where the host's test stands.
        internal static void Receive(string json)
        {
            if (!Current) return;
            var st = JsonUtility.FromJson<State>(json);
            if (st.line == Current.Line && st.guess == Current.Guess) return;
            bool guessedNow = st.guess >= 0 && Current.Guess < 0;
            Current.Line = st.line; Current.Guess = st.guess;
            if (guessedNow)
            {
                NoteAnswered(CampaignState.Current);
                Debug.Log($"[Maze] Turing test: the party named the {(st.guess == 0 ? "left" : "right")} booth, {(Current.Correct ? "right" : "wrong")}");
            }
            Current.Shown();
        }

        /// The pictures for where it stands: the booths talking while they answer, the verdict once named.
        void Shown()
        {
            if (Guess >= 0)
            {   // the machine's booth green, the other red: the one named is green when right
                bool greenLeft = (Guess == 0) == Correct;
                Light(0, greenLeft ? 1 : 2); Light(1, greenLeft ? 2 : 1);
                if (verdictUntil <= 0f) GameAudio.Play(Correct ? GameAudio.Cue.Bounty : GameAudio.Cue.Denied);   // the verdict is heard, not read (第五张清单)
                verdictUntil = Time.time + 4f;
            }
            else for (int side = 0; side < 2; side++) Light(side, Speaking(Line) == side + 1 ? 0 : -1);
            if (parrot) parrot.SetTalking(Guess >= 0 ? Time.time < verdictUntil : Speaking(Line) == 0);
        }

        /// Who says line `i`: 0 the parrot, 1 the left booth, 2 the right booth, -1 nobody.
        static int Speaking(int i) => i < 0 || i >= Lines ? -1 : i % 3;

        string Words(int i)
        {
            var t = talks[i / 3];
            int who = Speaking(i);
            if (who == 0) return t.q;
            bool machine = (who == 1) == machineLeft;
            return machine ? t.machine : t.human;
        }

        internal static string Describe() => !Current ? "none" :
            $"line {Current.Line} guess {Current.Guess} machine {(Current.machineLeft ? "left" : "right")} lights {LightOn(0) ?? "-"} {LightOn(1) ?? "-"}";

        internal static bool MachineLeft => Current && Current.machineLeft;

        void OnGUI()
        {
            if (LanMenu.BlocksInput || !Camera.main || !level) return;
            string words; Vector3 head;
            if (Guess >= 0)
            {
                // the verdict has no words (第五张清单): the booths light green and red, the parrot squawks on, a sound
                if ((Time.time >= verdictUntil || !parrot) && parrot) parrot.SetTalking(false);
                return;
            }
            else
            {
                int who = Speaking(Line);
                if (who < 0) return;
                words = Words(Line);
                head = who == 0 ? (parrot ? parrot.Body.GroundPoint + Vector3.up * (parrot.Body.seatLift + 1.5f) : Vector3.zero)
                    : new Vector3(BoothSpot(who - 1).x, PaintedRoom.RoomTop - 4f, 0f);
            }
            StonePlate.Say(Camera.main.WorldToScreenPoint(head), words, 300f);
        }
    }
}
