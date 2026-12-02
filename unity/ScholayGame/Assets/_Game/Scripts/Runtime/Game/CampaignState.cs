using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    /// Where the player is in the campaign, saved to campaign.json in the persistent data folder.
    /// Flow: camp -> chapter 1 rooms (normal, elite, [fun], boss, interlude) -> chapter 2 ... -> chapter 6 (no interlude)
    /// -> the playthrough final (third playthrough: then the hidden fight) -> camp of the next playthrough.
    /// The camp comes back only at a playthrough's start and after a defeat (restingAtCamp keeps the checkpoint).
    [Serializable]
    public class CampaignState
    {
        public int playthrough = 1;    // 1..3; 4+ = loop mode
        public int soloCharacter;
        public int recruitedHeroes;
        public bool IsRecruited(int character) => character >= 0 && character < CharacterDef.Roster.Count &&
            (recruitedHeroes & (1 << character)) != 0;
        public int chapter;            // 0 = in the hub, 1..6 = chapter, 7 = playthrough final, 8 = hidden fight
        public int step;               // index into the chapter's room list
        // A rest visit changes the loaded room, while chapter, step and bossPick retain the combat checkpoint.
        public bool restingAtCamp;
        public string bossPick = "";   // the boss drawn for the current chapter (kept across deaths)
        /// Story already played, by StoryScript scene id ("1-0", "1-C3", "1-T2") or scene/segment ("1-F/pre").
        public List<string> seenBeats = new List<string>();
        public int nextChapter = 1;    // which chapter the hub sends the player to
        public bool hiddenCleared;

        public struct Node
        {
            public NodeKind kind;
            public string room;
            public ChapterDef chapter;
            public EnemyDef boss;      // Boss / Final nodes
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
                return current;
            }
        }

        public void Save()
        {
            if (LanSession.Active || LanMenu.CampPractice != null) return;
            try { Directory.CreateDirectory(LanProgress.DataPath); File.WriteAllText(SavePath, JsonUtility.ToJson(this, true)); }
            catch (Exception e) { Debug.LogWarning($"[Campaign] save failed: {e.Message}"); }
        }

        public static void Reset() { if (LanSession.Active || LanMenu.CampPractice != null) return; current = new CampaignState(); current.Save(); }

        /// Dev helper: jump straight to a chapter (1..6), the final (7) or the hidden fight (8).
        public static void JumpTo(int chapter, int playthrough = 0)
        {
            var s = Current;
            if (playthrough > 0) s.playthrough = playthrough;
            s.chapter = chapter; s.step = 0; s.bossPick = ""; s.restingAtCamp = false;
            s.nextChapter = Mathf.Clamp(chapter, 1, 6);
            s.Save();
        }

        // ------------------------------------------------------------ story
        public bool Seen(string key) => seenBeats.Contains(key);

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
            }
            foreach (var key in add) if (!seenBeats.Contains(key)) seenBeats.Add(key);
        }

        // ------------------------------------------------------------ flow
        public void RestAtCamp() => restingAtCamp = chapter > 0;

        /// Third playthrough: chapter 4 is the hidden area behind the computing centre's wall.
        public bool InHiddenArea(ChapterDef c) => c != null && !string.IsNullOrEmpty(c.hiddenNormal) && playthrough == 3;

        /// The rooms of a chapter in order.
        List<NodeKind> Steps(ChapterDef c)
        {
            var l = new List<NodeKind> { NodeKind.Normal, NodeKind.Elite };
            if (!string.IsNullOrEmpty(c.roomFun) && playthrough == 1) l.Add(NodeKind.Fun);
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
                foreach (var kind in Steps(area))
                    Add(kind, kind switch
                    {
                        NodeKind.Normal => "战斗", NodeKind.Elite => "精英", NodeKind.Fun => "事件",
                        NodeKind.Boss => "首领", NodeKind.Interlude => "过渡", _ => ""
                    });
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
            if (chapter >= 1 && chapter <= Campaign.Chapters.Length)
            {
                var c = Campaign.Chapter(chapter);
                var steps = Steps(c);
                var kind = steps[Mathf.Clamp(step, 0, steps.Count - 1)];
                bool hidden = InHiddenArea(c);
                var n = new Node { kind = kind, chapter = c };
                switch (kind)
                {
                    case NodeKind.Normal: n.room = hidden ? c.hiddenNormal : c.roomNormal; break;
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
        public void Advance()
        {
            if (restingAtCamp) { restingAtCamp = false; Save(); return; }
            if (chapter == 0)
            {   // hub -> next chapter (or the final once all six are done)
                chapter = nextChapter <= Campaign.Chapters.Length ? nextChapter : 7;
                step = 0; bossPick = "";
            }
            else if (chapter <= Campaign.Chapters.Length)
            {
                var c = Campaign.Chapter(chapter);
                if (++step >= Steps(c).Count)
                {   // boss and interlude behind us: straight on to the next chapter, or the final after the sixth
                    nextChapter = chapter + 1;
                    chapter = nextChapter <= Campaign.Chapters.Length ? nextChapter : 7;
                    step = 0; bossPick = "";
                }
            }
            else if (chapter == 7 && playthrough == 3 && !hiddenCleared) { chapter = 8; step = 0; }
            else
            {   // playthrough done
                if (chapter == 8) hiddenCleared = true;
                playthrough++;
                chapter = 0; step = 0; nextChapter = 1; bossPick = "";
            }
            Save();
        }
    }
}
