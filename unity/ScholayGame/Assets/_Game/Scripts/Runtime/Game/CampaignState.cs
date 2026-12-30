using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    /// Where the player is in the campaign, saved to campaign.json in the persistent data folder.
    /// Flow: camp -> school (two combat rooms, a random encounter, boss, interlude) -> chapters 2–6
    /// -> the playthrough final (third playthrough: then the hidden fight) -> camp of the next playthrough.
    /// The camp comes back only at a playthrough's start and after a defeat (restingAtCamp keeps the checkpoint).
    [Serializable]
    public partial class CampaignState
    {
        public int playthrough = 1;    // 1..3; 4+ = loop mode
        public int soloCharacter;
        public int recruitedHeroes;
        public bool IsRecruited(int character) => character >= 0 && character < CharacterDef.Roster.Count &&
            (recruitedHeroes & (1 << character)) != 0;
        public int chapter;            // 0 = in the hub, 1..6 = chapter, 7 = playthrough final, 8 = hidden fight
        public int step;               // index into the chapter's room list
        // An older checkpoint already past the first school fight finishes that chapter on its original itinerary.
        // Set this on departure or when leaving room zero, which is identical in both layouts.
        public bool branchingSchool;
        public enum SchoolPath { Undecided, Elite, Laboratory }
        public SchoolPath schoolPath;
        bool SchoolUsesRandomRoom => chapter != 1 || branchingSchool || step == 0;
        internal bool FirstChapterPracticeRoom => chapter == 1 && branchingSchool && step == 1 && !restingAtCamp;
        internal NodeKind? ChosenSchoolBranch => schoolPath switch
        {
            SchoolPath.Elite => NodeKind.Elite,
            SchoolPath.Laboratory => NodeKind.Fun,
            _ => null
        };
        // A receipt refers to a specific encounter, independently of its position on the map.
        // Preserve earlier elite, boss, camp and currency-drop identifiers for upgraded saves.
        internal int RewardStep => UsesMaze ? MazeRewardStep : chapter != 1 || !branchingSchool ? step : step switch
        {
            1 => 5, // the added training fight
            2 => schoolPath == SchoolPath.Elite ? 1 : playthrough == 1 ? 2 : 4,
            3 => playthrough == 1 ? 3 : 2,
            4 => playthrough == 1 ? 4 : 3,
            _ => step
        };
        // A rest visit changes the loaded room, while chapter, step and bossPick retain the combat checkpoint.
        public bool restingAtCamp;
        public string bossPick = "";   // the boss drawn for the current chapter (kept across deaths)
        /// Story already played, by StoryScript scene id ("1-0", "1-C3", "1-T2") or scene/segment ("1-F/pre").
        public List<string> seenBeats = new List<string>();
        public int nextChapter = 1;    // which chapter the hub sends the player to
        public bool hiddenCleared;
        public List<RunSkillGrowth> heroGrowth;
        /// Save format. 0 = before the 2026-12-17 dungeon redesign. Bump SaveVersion when old saves need changing.
        public int saveVersion;
        public const int SaveVersion = 2;

        internal RunSkillGrowth GrowthFor(string hero)
        {
            heroGrowth ??= new List<RunSkillGrowth>();
            var growth = heroGrowth.Find(item => item != null && item.heroId == hero);
            if (growth == null) { growth = new RunSkillGrowth(); heroGrowth.Add(growth); }
            growth.Ensure(hero, playthrough);
            return growth;
        }

        public struct Node
        {
            public NodeKind kind;
            public string room;
            public ChapterDef chapter;
            public EnemyDef boss;      // Boss / Final nodes
            public string cell;        // maze: the room's cell ("row,col"); null on the linear path
            public bool revisit;       // maze: a room already cleared, walked back into: no fight, doors open
        }

        // ------------------------------------------------------------ persistence
        static CampaignState current;
        public static string SavePath => Path.Combine(LanProgress.DataPath, "campaign.json");

        public static CampaignState Current
        {
            get
            {
                if (LanSession.Active) return LanProgress.Campaign;
                if (LanMenu.CampPractice != null) return LanMenu.CampPractice;
                if (current != null) return current;
                try { if (File.Exists(SavePath)) current = JsonUtility.FromJson<CampaignState>(File.ReadAllText(SavePath)); }
                catch (Exception e) { Debug.LogWarning($"[Campaign] save unreadable, starting over: {e.Message}"); }
                current ??= new CampaignState();
                current.UpgradeStory();
                if (current.UpgradeSave() && File.Exists(SavePath))
                {
                    try { File.Copy(SavePath, Path.Combine(LanProgress.DataPath, $"campaign-before-v{SaveVersion}-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true); }
                    catch (Exception e) { Debug.LogWarning($"[Campaign] could not back up the old save: {e.Message}"); }
                    current.Save();
                }
                return current;
            }
        }

        public void Save() => TrySave();

        internal bool TrySave()
        {
            if (LanSession.Active || LanMenu.CampPractice != null) return false;
            TakeWallet();
            return Write();
        }

        bool Write()
        {
            try { LanProgress.SaveAtomic(SavePath, this); return true; }
            catch (Exception e) { Debug.LogWarning($"[Campaign] save failed: {e.Message}"); return false; }
        }

        /// A single-player save exists (written on the first departure).
        public static bool HasSave => File.Exists(SavePath);

        /// One line for the save page: hero, playthrough, where the run stands.
        public string Summary()
        {
            int hero = Mathf.Clamp(soloCharacter, 0, CharacterDef.Roster.Count - 1);
            return $"{CharacterDef.Roster[hero].displayName} · {RunSummary()}";
        }

        internal string RunSummary()
        {
            string run = playthrough <= Campaign.Playthroughs ? $"{"一二三"[playthrough - 1]}周目" : "循环模式";
            var ch = chapter >= 1 && chapter <= Campaign.Chapters.Length ? Campaign.Chapter(chapter) : null;
            string where = ch != null ? $"第 {ch.number} 章 {ch.name}"
                : chapter == 0 ? "无主之地营地" : chapter == 8 ? "隐藏战" : "周目终战";
            if (restingAtCamp && chapter > 0) where += "（营地休整）";
            return $"{run} · {where}";
        }

        public static void Reset() { if (LanSession.Active || LanMenu.CampPractice != null) return; current = new CampaignState { saveVersion = SaveVersion }; RunData.Load(current.wallet); current.Write(); }

        /// Dev helper: jump straight to a chapter (1..6), the final (7) or the hidden fight (8).
        public static void JumpTo(int chapter, int playthrough = 0)
        {
            var s = Current;
            if (playthrough > 0) s.playthrough = playthrough;
            s.chapter = chapter; s.step = 0; s.bossPick = ""; s.restingAtCamp = false;
            s.branchingSchool = chapter == 1;
            s.schoolPath = SchoolPath.Undecided;
            s.nextChapter = Mathf.Clamp(chapter, 1, 6);
            s.ForgetRoomStart();
            s.ResetMaze(newRun: false);
            if (s.UsesMaze) s.StartMaze(chapter);   // single-player: the chapter's maze, at its entry
            s.Save();
        }

        // ------------------------------------------------------------ story
        public bool Seen(string key) => seenBeats.Contains(key);

        /// How far this playthrough has come at best: 1..6, or 7 from its final on. A defeat sends the run back to
        /// chapter 1, but the chapters cleared before it stay counted (their closing cards are in seenBeats).
        internal int FurthestChapter
        {
            get
            {
                int far = Mathf.Clamp(chapter, 1, 7);
                for (int c = far; c <= Campaign.Chapters.Length; c++) if (Seen($"{playthrough}-C{c}")) far = c + 1;
                return far;
            }
        }

        /// Record a scene as played (once per save). False if it already was.
        public bool MarkSeen(string key)
        {
            if (seenBeats.Contains(key)) return false;
            seenBeats.Add(key);
            Save();
            return true;
        }

        /// Saves from before the story script used other names for the same moments: the playthrough intros and the
        /// chapter memories map onto the new openings and chapter cards, so a running save does not replay them.
        internal void UpgradeStory()
        {
            var add = new List<string>();
            foreach (var key in seenBeats)
            {
                if (key.StartsWith("intro") && int.TryParse(key.Substring(5), out int p)) add.Add($"{p}-0");
                else if (key.StartsWith("mem"))
                {
                    var parts = key.Substring(3).Split('-');
                    if (parts.Length == 2 && int.TryParse(parts[0], out int run) && int.TryParse(parts[1], out int ch))
                        add.Add($"{run}-C{ch}");
                }
                // the finals' cards before 2026-12-30, by their segments
                else if (key == "2-F/pre") add.Add("2-F-1");
                else if (key == "3-F/pre") { add.Add("3-6"); add.Add("3-F-1"); }
                else if (key == "3-F/finish") add.Add("3-F-2");
                else if (key == "3-H/pre") add.Add("3-H-1");
            }
            foreach (var key in add) if (!seenBeats.Contains(key)) seenBeats.Add(key);
        }

        /// Brings an older save up to SaveVersion. True when something changed.
        /// v2 (2026-12-17, the dungeon redesign, lead's call): the run starts over from the camp before chapter 1 and
        /// in-run growth is cleared; playthrough, recruited heroes, chosen hero, seen story and the hidden-fight flag stay.
        /// Achievement cards live in collection.json and are not touched.
        internal bool UpgradeSave()
        {
            if (saveVersion >= SaveVersion) return false;
            if (saveVersion < 2)
            {
                chapter = 0; step = 0; nextChapter = 1; bossPick = ""; restingAtCamp = false;
                branchingSchool = false; schoolPath = SchoolPath.Undecided;
                heroGrowth = null;
            }
            saveVersion = SaveVersion;
            return true;
        }

        // ------------------------------------------------------------ flow
        public void RestAtCamp() => restingAtCamp = chapter > 0;

        /// Third playthrough: chapter 4 is the hidden area behind the computing centre's wall.
        public bool InHiddenArea(ChapterDef c) => c != null && !string.IsNullOrEmpty(c.hiddenNormal) && playthrough == 3;

        /// The rooms of a chapter in order.
        List<NodeKind> Steps(ChapterDef c)
        {
            var l = new List<NodeKind> { NodeKind.Normal };
            if (c.number == 1 && SchoolUsesRandomRoom)
            {
                l.Add(NodeKind.Normal);
                l.Add(ChosenSchoolBranch ?? NodeKind.Elite);
            }
            else
            {
                l.Add(NodeKind.Elite);
                if (!string.IsNullOrEmpty(c.roomFun) && playthrough == 1) l.Add(NodeKind.Fun);
            }
            l.Add(NodeKind.Boss);
            if (!string.IsNullOrEmpty(c.roomInterlude)) l.Add(NodeKind.Interlude);
            return l;
        }

        // A map can be opened before a boss has been drawn. Reading this projection must never
        // call CurrentNode(), which picks and saves a boss on first entry to the arena.
        internal CampaignRoute Route()
        {
            bool inCamp = chapter == 0 || restingAtCamp;
            int destination = chapter == 0 ? nextChapter : chapter;
            var area = Campaign.Chapter(destination);
            var nodes = new List<NodeKind>();
            var names = new List<string>();
            void Add(NodeKind kind, string name) { nodes.Add(kind); names.Add(name); }

            // where this stretch starts: the camp, or the room before it
            Add(NodeKind.Hub, inCamp || destination == 1 ? "营地" : destination <= Campaign.Chapters.Length ? "过渡" : "第 6 章");
            string title;
            if (area != null)
            {
                title = InHiddenArea(area) ? $"第 {area.number} 章 · {area.place} · 隐藏区域" : $"第 {area.number} 章 · {area.place}";
                var steps = Steps(area);
                for (int i = 0; i < steps.Count; i++)
                {
                    var kind = steps[i];
                    if (area.number == 1 && SchoolUsesRandomRoom && i == 1) { Add(kind, "操场试招"); continue; }
                    if (area.number == 1 && SchoolUsesRandomRoom && i == 2)
                    {
                        var drawn = ChosenSchoolBranch;
                        Add(drawn ?? NodeKind.RandomRoom, drawn == NodeKind.Elite ? "精英房" : drawn == NodeKind.Fun ? "物理实验室" : "随机房间");
                        continue;
                    }
                    Add(kind, kind switch
                    {
                        NodeKind.Normal => "战斗", NodeKind.Elite => "精英", NodeKind.Fun => "事件",
                        NodeKind.Boss => "首领", NodeKind.Interlude => "过渡", _ => ""
                    });
                }
                // then the next chapter's first room, or the final after the sixth
                if (area.number < Campaign.Chapters.Length) Add(NodeKind.Normal, "下一章");
                else Add(NodeKind.Final, "终战");
            }
            else
            {
                title = "终战";
                Add(NodeKind.Final, "终战");
                if (chapter == 8 || (playthrough == 3 && !hiddenCleared)) Add(NodeKind.Final, "隐藏首领");
                Add(NodeKind.Hub, "营地");
            }

            int combatRoom = 1;
            if (chapter == 8) combatRoom = 2;
            else if (area != null && chapter > 0) combatRoom = Mathf.Clamp(step + 1, 1, nodes.Count - 1);
            int current = inCamp ? 0 : combatRoom;
            int next = inCamp ? combatRoom : current + 1;
            return new CampaignRoute(title, playthrough, nodes, names, current, next);
        }

        public Node CurrentNode()
        {
            if (restingAtCamp) return new Node { kind = NodeKind.Hub, room = Campaign.HubRoom };
            if (UsesMaze) return MazeNode(Campaign.Chapter(chapter));
            if (chapter >= 1 && chapter <= Campaign.Chapters.Length)
            {
                var c = Campaign.Chapter(chapter);
                var steps = Steps(c);
                var kind = steps[Mathf.Clamp(step, 0, steps.Count - 1)];
                bool hidden = InHiddenArea(c);
                var n = new Node { kind = kind, chapter = c };
                switch (kind)
                {
                    case NodeKind.Normal:
                        n.room = FirstChapterPracticeRoom ? c.roomPractice : hidden ? c.hiddenNormal : c.roomNormal;
                        break;
                    case NodeKind.Elite: n.room = hidden ? c.hiddenElite : c.roomElite; break;
                    case NodeKind.Fun: n.room = c.roomFun; break;
                    case NodeKind.Interlude: n.room = c.roomInterlude; break;
                    case NodeKind.Boss:
                        n.boss = PickBoss(c.bosses);
                        n.room = hidden ? c.hiddenArena : n.boss.arena;
                        break;
                }
                return n;
            }
            if (chapter == 7)
            {
                var f = Campaign.Finals[Mathf.Clamp(playthrough, 1, Campaign.Playthroughs) - 1];
                return new Node { kind = NodeKind.Final, boss = f, room = f.arena };
            }
            if (chapter == 8)
                return new Node { kind = NodeKind.Final, boss = Campaign.Hidden, room = Campaign.Hidden.arena };
            return new Node { kind = NodeKind.Hub, room = Campaign.HubRoom };
        }

        EnemyDef PickBoss(EnemyDef[] pool)
        {
            foreach (var b in pool) if (b.prefix == bossPick) return b;
            var pick = pool[UnityEngine.Random.Range(0, pool.Length)];
            bossPick = pick.prefix;
            Save();
            return pick;
        }

        /// Called when the player walks out through the exit of the current room.
        public bool Advance()
        {
            string start = roomStart; bool won = roomWon;
            ForgetRoomStart();   // the next room has its own start; until it begins, this save is it
            if (Step()) return true;
            roomStart = start; roomWon = won;
            return false;
        }

        bool Step()
        {
            if (restingAtCamp) { restingAtCamp = false; Save(); return true; }
            if (MazeAdvance()) return true;
            if (FirstChapterPracticeRoom)
            {
                // Draw at the exit. The room and its receipt identity share a single checkpoint.
                // A save from the earlier two-door version may already contain its destination.
                var previous = schoolPath;
                if (!ChosenSchoolBranch.HasValue)
                    schoolPath = UnityEngine.Random.Range(0, 2) == 0 ? SchoolPath.Elite : SchoolPath.Laboratory;
                step++;
                if (LanSession.Active || TrySave()) return true; // the host commits the complete voyage
                step--;
                schoolPath = previous;
                return false;
            }
            if (chapter == 0)
            {   // hub -> next chapter (or the final once all six are done)
                chapter = nextChapter <= Campaign.Chapters.Length ? nextChapter : 7;
                step = 0; bossPick = "";
                branchingSchool = chapter == 1;
                schoolPath = SchoolPath.Undecided;
            }
            else if (chapter <= Campaign.Chapters.Length)
            {
                var c = Campaign.Chapter(chapter);
                if (chapter == 1 && step == 0) branchingSchool = true;
                if (++step >= Steps(c).Count)
                {   // boss and interlude behind us: straight on to the next chapter, or the final after the sixth
                    branchingSchool = false;
                    schoolPath = SchoolPath.Undecided;
                    nextChapter = chapter + 1;
                    chapter = nextChapter <= Campaign.Chapters.Length ? nextChapter : 7;
                    step = 0; bossPick = "";
                }
            }
            else if (chapter == 7 && playthrough == 3 && !hiddenCleared) { chapter = 8; step = 0; }
            else
            {   // playthrough done
                if (chapter == 8) hiddenCleared = true;
                if (this == Current) PlayRecorder.Ended("won");
                playthrough++;
                chapter = 0; step = 0; nextChapter = 1; bossPick = "";
                ResetMaze(newRun: true);
            }
            Save();
            return true;
        }
    }
}
