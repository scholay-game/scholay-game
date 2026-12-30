using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// What the players typed, with what was going on just then (游玩记录, 12-25: a bug said in the chat is a bug noted). The host
    /// writes everybody's words; a guest writes its own as well, for its own frames and delay (the reader puts the two together).
    /// Words said when no run is on go behind the run just played, or into a file of their own before the first.
    public sealed partial class PlayRecorder
    {
        const float LatelySeconds = 10f;
        const int LatelyMost = 60, FoesMost = 8, WordsMost = 300;

        /// Something that just happened. Blows of a kind in a row are one, counted (casts) or added up (health lost).
        sealed class Moment
        {
            internal float at;
            internal string kind, who, what;   // kind: cast, hurt, down, up, error, stuck, lost, back
            internal int n;
        }

        readonly List<Moment> lately = new List<Moment>();
        readonly Dictionary<string, string> lastMove = new Dictionary<string, string>();                // hero → the move in hand
        readonly Dictionary<string, (Enemy foe, float at)> lastFoe = new Dictionary<string, (Enemy, float)>();
        string talkPath, talkVoyage, runVoyage; bool talkSolo;   // where words go while no run is on, and whose co-op save it was
        int fpsFrames; float fpsSum, fpsNow;

        void Lately(string kind, string who, string what, int n = 1)
        {
            float now = Time.unscaledTime;
            for (int i = lately.Count - 1; i >= 0 && now - lately[i].at < 2f; i--)
                if (lately[i].kind == kind && lately[i].who == who && lately[i].what == what)
                {
                    var same = lately[i];
                    same.at = now; same.n += n;
                    lately.RemoveAt(i); lately.Add(same);
                    return;
                }
            if (lately.Count >= LatelyMost) lately.RemoveAt(0);
            lately.Add(new Moment { at = now, kind = kind, who = who ?? "", what = what ?? "", n = n });
        }

        void Move(PlayerController hero, string move)
        {
            lastMove[hero.Def.id] = move;
            Lately("cast", hero.Def.id, move);
        }

        void CountFps(float dt)
        {
            fpsFrames++; fpsSum += dt;
            if (fpsSum < 1f) return;
            fpsNow = fpsFrames / fpsSum; fpsFrames = 0; fpsSum = 0f;
        }

        /// One line of the chat, on every machine that shows it. id: the same on every machine, so that the reader can put the host's
        /// line and the speaker's own together; when: Unix milliseconds it was said; mine: said on this machine; offline: this
        /// machine had no connection just then. The name is not kept: it may still be the computer's (TypedName).
        /// True: it is written down.
        internal static bool Said(string id, int seat, int character, string words, long when, bool mine, bool offline)
        {
            if (!self || broken || !GameSettings.PlayRecords || string.IsNullOrWhiteSpace(words)) return false;
            bool noted = false;
            Safe(() => noted = self.Write(id, seat, character, words.Trim(), when, mine, offline));
            return noted;
        }

        bool Write(string id, int seat, int character, string words, long when, bool mine, bool offline)
        {
            bool solo = run != null ? role == "solo" : !LanSession.Active, all = run != null ? host : solo || LanSession.IsHost;
            if (!all && !mine) return false;
            string to = run != null ? path : TalkFile(solo, all);
            if (to == null) return false;
            if (words.Length > WordsMost) words = words.Substring(0, WordsMost);
            string who = character >= 0 && character < CharacterDef.Roster.Count ? CharacterDef.Roster[character].id : HeroAt(seat);
            var line = Json.Line("said").Add("id", id ?? "").Add("at", when / 1000).Add("seat", seat).Add("who", who).Add("text", words);
            if (Now - when / 1000 > LatelySeconds)
            {   // an old line come in only now (the game was closed and opened again): what goes on here is not what went on then
                RecordFile.Write(to, line.Add("late", true).End());
                return true;
            }
            if (offline) line.Add("off", true);
            float now = Time.unscaledTime;
            bool inRoom = run != null && roomOpen;
            var j = line.Add("where", Where()).Add("room", inRoom ? enteredAt + "-" + visit : "").Add("sec", inRoom ? seconds : 0f).Add("fps", fpsNow);
            float ms = solo || offline ? -1f : Ping();
            if (ms >= 0f) j.Add("ping", ms);
            if (all && level) Situation(j, now);
            j.Open("before", '[');
            foreach (var m in lately)
                if (now - m.at <= LatelySeconds) j.Open('[').Add(now - m.at).Add(m.kind).Add(m.who).Add(m.what).Add(m.n).Close(']');
            RecordFile.Write(to, j.Close(']').End());
            RecordSender.Soon(5f);   // a bug noted reaches us while it is still being played
            return true;
        }

        void Situation(Json j, float now)
        {
            j.Open("heroes", '[');
            foreach (var h in level.Heroes)
            {
                if (!h || h.Def == null) continue;
                string id = h.Def.id;
                j.Open('{').Add("hero", id).Add("hp", h.Hp).Add("max", h.maxHp).Add("x", h.X).Add("y", h.Depth);
                string move = h.TimedForm is ITimedForm form && form.FormGuide != null ? form.FormGuide : lastMove.TryGetValue(id, out var last) ? last : null;
                if (move != null) j.Add("move", move);
                if (lastFoe.TryGetValue(id, out var on) && on.foe && on.foe.Alive && now - on.at <= LatelySeconds) j.Add("foe", on.foe.Name);
                j.Close('}');
            }
            j.Close(']').Open("foes", '[');
            float x = level.Player ? level.Player.X : 0f;
            foreach (var e in Enemy.All.Where(e => e && e.Alive).OrderByDescending(e => e.isBoss).ThenBy(e => Mathf.Abs(e.X - x)).Take(FoesMost))
                j.Open('{').Add("name", e.Name).Add("hp", e.hp).Add("max", e.maxHp).Add("x", e.X).Add("y", e.Depth).Close('}');
            j.Close(']').Add("foesLeft", Enemy.All.Count(e => e && e.Alive));
        }

        string HeroAt(int seat)
        {
            string id = level ? At(level, seat) : "";
            if (id != "" || !LanSession.Active) return id;
            foreach (var slot in LanSession.Slots)
                if (slot != null && slot.seat == seat && slot.character >= 0 && slot.character < CharacterDef.Roster.Count) return CharacterDef.Roster[slot.character].id;
            return "";
        }

        string Where()
        {
            if (!level || string.IsNullOrEmpty(level.CurrentRoom) || CampaignState.Current == null) return "大厅";
            var node = level.Node;
            return (node.chapter != null ? $"第 {node.chapter.number} 章" : "") + KindOf(node, InChapter ? CampaignState.Current.MazeCell : "");
        }

        /// The file for words said outside a run: the last run's, or one of its own. In a co-op save (the camp) every machine makes
        /// up the same number for it; on the room page nobody has the save yet and the host alone writes.
        string TalkFile(bool solo, bool all)
        {
            string voyage = solo ? null : LanProgress.VoyageSlot;
            if (talkPath != null && talkSolo == solo && (string.IsNullOrEmpty(voyage) || voyage == talkVoyage)) return talkPath;
            bool shared = !string.IsNullOrEmpty(voyage);
            if (!all && !shared) return null;
            string of = shared ? $"talk|{voyage}|{Application.version}|{DateTime.UtcNow:yyyyMMdd}" : $"talk|{LanIdentity.Id}|{DateTime.UtcNow.Ticks}";
            using var sha = SHA256.Create();
            string number = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(of)), 0, 8).Replace("-", "").ToLowerInvariant();
            talkPath = System.IO.Path.Combine(RecordFile.Folder, number + (all ? "-h" : "-g" + LanSession.LocalSeat) + ".jsonl");
            talkSolo = solo; talkVoyage = voyage;
            Head(number, talkPath, solo ? "solo" : all ? "host" : "guest");
            return talkPath;
        }

        /// A seat dropped out ("lost") or came back ("back"). left: by its own will; away: seconds it was gone.
        void Seat(string what, int seat, string reason = "", bool left = false, float away = 0f)
        {
            Lately(what, HeroAt(seat), "");
            var j = Event(what).Add("seat", seat);
            if (!string.IsNullOrEmpty(reason)) j.Add("why", Clean(reason));
            if (left) j.Add("left", true);
            if (away > 0f) j.Add("away", away);
            RecordFile.Write(path, j.End());
        }
    }
}
