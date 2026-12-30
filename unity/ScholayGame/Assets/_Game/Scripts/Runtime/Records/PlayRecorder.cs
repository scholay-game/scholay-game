using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ScholayGame
{
    /// 游玩记录 (主创 12-25): what a run was like, for the reports: how long each room and boss took, who fell where and to whom,
    /// what each move dealt, what was learned, worn and sold, and where the frames or the connection dropped. The host (or the solo
    /// player) records the whole party; a guest records its own frames, connection and errors under the same run number.
    /// Fights are added up per room, never written blow by blow. It only listens: nothing here changes play, and an error in it
    /// switches it off for the session instead of reaching the game.
    /// No picture, no sound, no account name, path or address goes in; of names only the one its player typed in the game, and
    /// what the players typed in the chat (PlayRecorder.Talk.cs).
    [DefaultExecutionOrder(2000)]
    public sealed partial class PlayRecorder : MonoBehaviour
    {
        const float LookEvery = .25f, SnapshotEvery = 20f, SettleSeconds = 1.5f;
        const int MaxErrors = 20;

        static PlayRecorder self;
        const int MostTrips = 5;
        static bool broken;
        static int trips;
        static bool seatsTold;             // the connection itself tells who dropped out and came back: no need to look

        /// A run is being recorded right now.
        internal static bool On => self && self.run != null && !broken;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            broken = false; trips = 0;
            if (self) return;
            var go = new GameObject("Play records");
            DontDestroyOnLoad(go);
            self = go.AddComponent<PlayRecorder>();
        }

        /// One hero in the room now.
        sealed class Share
        {
            internal readonly Dictionary<string, long[]> moves = new Dictionary<string, long[]>();   // move → casts, hits, damage, kills
            internal readonly Dictionary<string, long[]> hurt = new Dictionary<string, long[]>();    // who and with what → blows, damage
            internal int downs, ups, earned, spent;
            internal string lastBy;
            internal float hpLow = 1f;
        }

        /// What this hero had when last looked at.
        sealed class Kept
        {
            internal bool alive = true;
            internal int[] levels;
            internal int bagVersion = -1;
            internal Dictionary<string, int> pieces, worn;
        }

        string run, path, role;            // null: nothing is recorded
        bool host;
        int visit;
        readonly Dictionary<string, Share> shares = new Dictionary<string, Share>();
        readonly Dictionary<string, Kept> kept = new Dictionary<string, Kept>();
        readonly HashSet<string> named = new HashSet<string>(), errors = new HashSet<string>();
        readonly Dictionary<int, bool> online = new Dictionary<int, bool>();
        readonly List<(float ms, float at)> worst = new List<(float, float)>();

        LevelDirector level;
        string place;                      // the room being recorded: level, chapter and cell
        string roomLine;                   // its unchanging part
        long enteredAt;
        float seenLevel, seconds, fightFrom, clearedAt, loadedAt, nextLook, nextSnapshot, nextPing;
        string boss; float bossHp;
        int hooks = -1, frames, slow, stuck, pings, party;
        double frameSum; float pingSum, pingTop;
        bool wasOnline, roomOpen;

        static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // ---------------------------------------------------------------- the run

        /// The run's number: the same on every machine of the party, and again when the run is continued. Nothing can be read back from it.
        static string RunNumber()
        {
            if (!GameSettings.PlayRecords || LanMenu.CampPractice != null) return null;
            var s = CampaignState.Current;
            if (s == null || s.chapter <= 0 || s.mazeSeed == 0) return null;
            string of = LanSession.Active ? "coop|" + LanProgress.VoyageSlot : "solo|" + LanIdentity.Id;
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes($"{of}|{s.mazeSeed}|{s.playthrough}"));
            return BitConverter.ToString(hash, 0, 8).Replace("-", "").ToLowerInvariant();
        }

        void Follow(LevelDirector now)
        {
            if (now) seenLevel = Time.unscaledTime;
            if (run != null && GameSettings.PlayRecords && (!now || role != "solo" && !LanSession.Active))
            {   // between two rooms there is no level for a moment, and a lost connection may come back: the run goes on
                if (Time.unscaledTime - seenLevel < 10f) return;
                Finish("left");
                return;
            }
            string number = now && now.CampaignMode && (!LanSession.Active || LanSession.InGame) ? RunNumber() : null;
            if (number == run) return;
            if (run != null) Finish("left");
            if (number == null) return;
            run = number;
            host = !LanSession.Active || LanSession.IsHost;
            role = !LanSession.Active ? "solo" : host ? "host" : "guest";
            runVoyage = LanProgress.VoyageSlot;
            path = System.IO.Path.Combine(RecordFile.Folder, run + (host ? "-h" : "-g" + LanSession.LocalSeat) + ".jsonl");
            visit = 0; place = null; party = 0;
            kept.Clear(); named.Clear(); errors.Clear(); online.Clear();
            Head(run, path, role);
        }

        void Head(string run, string path, string role)
        {
            var s = CampaignState.Current;
            var j = Json.Line("head").Add("v", 1).Add("run", run).Add("role", role).Add("at", Now)
                .Add("game", Application.version).Add("build", BuildInfo.Number).Add("commit", BuildInfo.Commit)
                .Add("seat", LanSession.Active ? LanSession.LocalSeat : 0).Add("seed", s?.mazeSeed ?? 0).Add("cycle", s?.playthrough ?? 1)
                .Add("os", Device(Application.platform))
                .Add("screen", Screen.width + "×" + Screen.height).Add("editor", Application.isEditor).Add("me", TypedName());
            RecordFile.Write(path, j.End());
            if (role != "guest") Catalogue(path);
        }

        internal static string Device(RuntimePlatform on) => on switch
        {
            RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsEditor => "Windows",
            RuntimePlatform.Android => "Android",
            RuntimePlatform.IPhonePlayer => "iPhone",
            _ => "Mac",
        };

        /// The name its player typed. The game fills the computer's account name in until then, and that stays here.
        static string TypedName()
        {
            string name = (PlayerPrefs.GetString("lan.nickname", "") ?? "").Trim();
            return name.Length == 0 || string.Equals(name, Environment.UserName, StringComparison.OrdinalIgnoreCase) ? "" : name;
        }

        /// The Chinese names of every move and piece of this version, so that the report can say what nobody used.
        void Catalogue(string path)
        {
            var j = Json.Line("names").Open("heroes", '{');
            foreach (var def in CharacterDef.Roster) j.Add(def.id, def.displayName);
            j.Close('}').Open("moves", '{');
            foreach (var def in CharacterDef.Roster)
            {
                foreach (string plain in new[] { ".j", ".air", ".k" }) j.Add(def.id + plain, PlayMoves.Name(def.id + plain));
                for (int route = 0; route < RunSkillGrowth.Routes; route++)
                    for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
                    { string id = PracticeSkillBook.GuideId(def.id, route, stage); j.Add(id, PlayMoves.Name(id)); }
            }
            foreach (string id in new[] { PlayMoves.Status, PlayMoves.Gear, PlayMoves.Other }) j.Add(id, PlayMoves.Name(id));
            j.Close('}').Open("gear", '{');
            foreach (var item in DesignData.Current.gear.items) if (!item.hold) j.Add(item.id, item.name);
            RecordFile.Write(path, j.Close('}').End());
        }

        void Fell(PlayerController hero, string id, Share share, Kept k)
        {
            if (hero.IsAlive == k.alive) return;
            k.alive = hero.IsAlive;
            if (!hero.IsAlive) { share.downs++; Lately("down", id, share.lastBy); RecordFile.Write(path, Event("down", id).Add("by", share.lastBy ?? "").End()); }
            else { share.ups++; Lately("up", id, ""); RecordFile.Write(path, Event("up", id).End()); }
        }

        /// The run is over: "won", "fell", "gave-up", or "left" (back to the title; it may go on later).
        void Finish(string how)
        {
            if (run == null) return;
            CloseRoom();
            RecordFile.Write(path, Json.Line("end").Add("at", Now).Add("how", how).End());
            talkPath = path; talkSolo = role == "solo"; talkVoyage = runVoyage;
            run = null; place = null; lastMove.Clear(); lastFoe.Clear();
            RecordSender.Soon();
        }

        // ---------------------------------------------------------------- every frame

        void OnEnable() { Application.logMessageReceived += Logged; Application.quitting += Quitting; }
        void OnDisable() { Application.logMessageReceived -= Logged; Application.quitting -= Quitting; }
        void Start() => RecordSender.Soon(6f);

        void Quitting() => Safe(() => { Finish("quit"); RecordFile.Settle(800); });

        /// An error in here must never reach the game.
        static void Safe(Action act)
        {
            if (broken) return;
            try { act(); }
            catch (Exception e) { Trip(e); }
        }

        /// One odd moment costs five seconds of the record, not the rest of the evening's; the fifth switches it off.
        static void Trip(Exception e)
        {
            broken = ++trips >= MostTrips;
            if (self) { self.nextLook = Time.unscaledTime + 5f; self.place = null; }
            Debug.LogWarning((broken ? "[Records] switched off: " : "[Records] tripped: ") + e);
        }

        void Update()
        {
            if (broken) return;
            RecordSender.Tick();
            try { Frame(); }
            catch (Exception e) { Trip(e); }
        }

        int awayUntil;
        /// Alone the game stands still in the background, and the first frame back lasts as long as the player was away
        /// (issue 442: 273 s once): that is no slow frame.
        void OnApplicationFocus(bool focused) => awayUntil = Time.frameCount + 3;
        void OnApplicationPause(bool paused)
        {
            awayUntil = Time.frameCount + 3;
            if (!Application.isMobilePlatform) return;
            // nobody quits a game on a phone, it is only put away: what there is goes out now, and again when it is taken out
            // (by then the phone may be back in the office; its Wi-Fi needs a few seconds)
            Safe(() => { if (paused) RecordSender.Now(); else RecordSender.Soon(8f); });
        }

        void Frame()
        {
            float dt = Time.unscaledDeltaTime;
            bool back = Time.frameCount <= awayUntil;
            if (!back) CountFps(dt);
            if (run != null && roomOpen && Time.timeScale > 0f)
            {
                seconds += Mathf.Min(dt, .5f);
                if (!back && Time.unscaledTime - dt - loadedAt > SettleSeconds && (Application.isFocused || Application.isBatchMode))
                {   // the frames of play, not of loading (a frame that began in the loading is part of it)
                    frames++; frameSum += dt;
                    float ms = dt * 1000f;
                    if (ms > 34f) slow++;
                    if (ms > 100f) { stuck++; Lately("stuck", "", "", (int)ms); }
                    if (ms > 50f && (worst.Count < 3 || ms > worst[worst.Count - 1].ms))
                    {
                        worst.Add((ms, seconds));
                        worst.Sort((a, b) => b.ms.CompareTo(a.ms));
                        if (worst.Count > 3) worst.RemoveAt(3);
                    }
                }
            }
            if (Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + LookEvery;
            if (!level) level = FindFirstObjectByType<LevelDirector>();
            Follow(level);
            if (run == null) return;
            if (hooks != CombatEvents.Clears) Hook();
            Room();
            Party();
            Connection();
            if (roomOpen && Time.unscaledTime >= nextSnapshot) { nextSnapshot = Time.unscaledTime + SnapshotEvery; WriteRoom(true); }
        }

        // ---------------------------------------------------------------- the room

        void Room()
        {
            if (!InChapter) return;
            CampaignState.Node node = level ? level.Node : default;
            string cell = CampaignState.Current.MazeCell;
            string here = !level || string.IsNullOrEmpty(level.CurrentRoom) ? null
                : level.GetInstanceID() + "|" + node.kind + "|" + cell + "|" + level.CurrentRoom + "|" + LanSession.RoomEpoch;
            if (here == null) return;
            if (here != place)
            {
                CloseRoom();
                place = here; visit++;
                enteredAt = Now; seconds = 0f; fightFrom = clearedAt = -1f; loadedAt = Time.unscaledTime;
                nextSnapshot = Time.unscaledTime + SnapshotEvery;
                boss = null; bossHp = 0f;
                frames = slow = stuck = pings = 0; frameSum = 0; pingSum = pingTop = 0f; worst.Clear();
                shares.Clear();
                var j = new Json().Open('{').Add("t", "room").Add("id", enteredAt + "-" + visit).Add("at", enteredAt)
                    .Add("ch", node.chapter != null ? node.chapter.number : 0).Add("chapter", node.chapter != null ? node.chapter.name : "")
                    .Add("kind", KindOf(node, cell)).Add("cell", cell ?? "").Add("room", level.CurrentRoom).Add("again", node.revisit);
                roomLine = j.End();
                roomLine = roomLine.Substring(0, roomLine.Length - 1);   // WriteRoom goes on from here
                roomOpen = true;
            }
            if (!host) return;
            if (level.Cleared && clearedAt < 0f) clearedAt = seconds;
            var lead = level.CampaignBoss;
            if (lead) { boss = lead.Name; bossHp = lead.Alive ? lead.hp / (float)Mathf.Max(1, lead.maxHp) : 0f; }
        }

        /// On the way home the level still stands while the save is gone already: asked for its maze then, an empty save would deal one.
        static bool InChapter => CampaignState.Current is { chapter: > 0 } s && s.mazeSeed != 0 && s.UsesMaze;

        string KindOf(CampaignState.Node node, string cell)
        {
            var fun = level.GetComponent<FunPlay>();
            if (fun) return FunRooms.Name(fun.Kind, node.chapter != null ? node.chapter.number : 1);
            switch (node.kind)
            {
                case NodeKind.Boss: return "首领房";
                case NodeKind.Final: return "终战";
                case NodeKind.Hub: return "营地";
                case NodeKind.Interlude: return "过渡";
                case NodeKind.Elite: return "挑战房";
                case NodeKind.Normal: return InChapter && CampaignState.Current.MazeCode(cell) == "入" ? "入口房" : "战斗房";
                default: return LevelDirector.KindName(node.kind);
            }
        }

        void CloseRoom()
        {
            if (!roomOpen) return;
            WriteRoom(false);
            roomOpen = false;
        }

        /// The room so far: the reader takes the last line of each id. `open`: the party was still in it.
        void WriteRoom(bool open)
        {
            var j = new Json().Open('{').Add("open", open).Add("sec", seconds).Add("fight", fightFrom).Add("clear", clearedAt);
            if (host)
            {
                if (boss != null) j.Add("boss", boss).Add("bossHp", bossHp);
                j.Open("party", '{');
                foreach (var pair in shares)
                {
                    var s = pair.Value;
                    j.Open(pair.Key, '{').Add("downs", s.downs).Add("ups", s.ups).Add("in", s.earned).Add("out", s.spent).Add("low", s.hpLow);
                    if (s.lastBy != null) j.Add("by", s.lastBy);
                    Table(j, "moves", s.moves); Table(j, "hurt", s.hurt);
                    if (kept.TryGetValue(pair.Key, out var k))
                    {
                        if (k.levels != null)
                        {
                            j.Open("learned", '{');
                            for (int n = 0; n < k.levels.Length; n++) if (k.levels[n] > 0) j.Add(MoveOf(pair.Key, n), k.levels[n]);
                            j.Close('}');
                        }
                        if (k.worn != null)
                        {
                            j.Open("worn", '[');
                            foreach (string id in k.worn.Keys) j.Add(id);
                            j.Close(']');
                        }
                    }
                    j.Close('}');
                }
                j.Close('}');
            }
            j.Open("frames", '{').Add("n", frames).Add("fps", frameSum > 0 ? (float)(frames / frameSum) : 0f).Add("slow", slow).Add("stuck", stuck).Open("worst", '[');
            foreach (var w in worst) j.Open('[').Add(w.ms).Add(w.at).Close(']');
            j.Close(']').Close('}');
            if (pings > 0) j.Open("ping", '{').Add("avg", pingSum / pings).Add("top", pingTop).Close('}');
            RecordFile.Write(path, roomLine + "," + j.End().Substring(1));
        }

        static void Table(Json j, string name, Dictionary<string, long[]> table)
        {
            j.Open(name, '{');
            foreach (var row in table) { j.Open(row.Key, '['); foreach (long n in row.Value) j.Add(n); j.Close(']'); }
            j.Close('}');
        }

        static string MoveOf(string hero, int node) => PracticeSkillBook.GuideId(hero, node / RunSkillGrowth.Stages, node % RunSkillGrowth.Stages);

        // ---------------------------------------------------------------- the party

        Share Of(PlayerController hero)
        {
            string id = hero.Def.id;
            if (!shares.TryGetValue(id, out var share)) shares[id] = share = new Share();
            return share;
        }

        Json Event(string what, string who = null)
        {
            var j = Json.Line("ev").Add("at", Now).Add("sec", seconds).Add("room", enteredAt + "-" + visit).Add("k", what);
            return who == null ? j : j.Add("who", who);
        }

        void Party()
        {
            if (!host || !level) return;
            var heroes = level.Heroes;
            if (heroes.Count != party || !named.Contains("party"))
            {
                party = heroes.Count; named.Add("party");
                var j = Json.Line("party").Add("at", Now).Open("heroes", '[');
                foreach (var h in heroes) if (h && h.Def != null)
                    j.Open('{').Add("hero", h.Def.id).Add("seat", h.LanSeat >= 0 ? h.LanSeat : level.Player == h ? 0 : -1).Add("player", LanSession.Active || level.Player == h).Close('}');
                RecordFile.Write(path, j.Close(']').End());
            }
            foreach (var hero in heroes)
            {
                if (!hero || hero.Def == null) continue;
                string id = hero.Def.id;
                var share = Of(hero);
                if (!kept.TryGetValue(id, out var k)) kept[id] = k = new Kept { alive = hero.IsAlive };
                share.hpLow = Mathf.Min(share.hpLow, hero.Hp / (float)Mathf.Max(1, hero.maxHp));
                Fell(hero, id, share, k);
                if (hero.Companion != null) continue;
                Learned(id, k, hero.RunGrowth);
                Carried(id, k, hero.Gear);
            }
        }

        void Learned(string id, Kept k, RunSkillGrowth growth)
        {
            if (growth == null || growth.levels == null || growth.heroId != id) return;
            if (k.levels == null || k.levels.Length != growth.levels.Length) { k.levels = (int[])growth.levels.Clone(); return; }
            for (int n = 0; n < k.levels.Length; n++)
            {
                if (k.levels[n] == growth.levels[n]) continue;
                k.levels[n] = growth.levels[n];
                RecordFile.Write(path, Event("learn", id).Add("move", MoveOf(id, n)).Add("level", growth.levels[n]).End());
            }
        }

        void Carried(string id, Kept k, GearBag bag)
        {
            if (bag == null || k.bagVersion == GearBag.Version) return;
            k.bagVersion = GearBag.Version;
            var worn = Count(bag.worn);
            var all = Count(bag.worn, bag.spare, bag.pack);
            if (k.pieces != null)
            {
                foreach (var p in all) if (p.Value > Had(k.pieces, p.Key)) Piece("pick", id, p.Key);
                foreach (var p in k.pieces) if (p.Value > Had(all, p.Key)) Piece("gone", id, p.Key);
                foreach (var p in worn) if (p.Value > Had(k.worn, p.Key)) Piece("wear", id, p.Key);
            }
            k.pieces = all; k.worn = worn;
        }

        void Piece(string what, string who, string gear) => RecordFile.Write(path, Event(what, who).Add("gear", gear).End());
        static int Had(Dictionary<string, int> of, string id) => of != null && of.TryGetValue(id, out int n) ? n : 0;
        static Dictionary<string, int> Count(params List<GearPiece>[] lists)
        {
            var all = new Dictionary<string, int>();
            foreach (var list in lists) if (list != null)
                foreach (var p in list) if (p != null && !string.IsNullOrEmpty(p.id)) all[p.id] = Had(all, p.id) + 1;
            return all;
        }

        // ---------------------------------------------------------------- the fight

        void Hook()
        {
            hooks = CombatEvents.Clears;
            CombatEvents.Hit -= Struck; CombatEvents.Hurt -= Hurt; CombatEvents.Attacked -= Swung;
            CombatEvents.Hit += Struck; CombatEvents.Hurt += Hurt; CombatEvents.Attacked += Swung;
        }

        long[] Row(PlayerController hero, string move)
        {
            var moves = Of(hero).moves;
            if (!moves.TryGetValue(move, out var row)) moves[move] = row = new long[4];
            return row;
        }

        bool Counting => run != null && !broken && host && roomOpen;

        void Struck(HitEvent e)
        {
            if (!Counting || !(e.owner is PlayerController hero) || !hero || !(e.target is Enemy enemy) || !enemy) return;
            Safe(() =>
            {
                if (fightFrom < 0f) fightFrom = seconds;
                lastFoe[hero.Def.id] = (enemy, Time.unscaledTime);
                var row = Row(hero, e.move ?? PlayMoves.Of(hero, e.source, e.chargePower));
                // what it really lost: a blow past the last of its health counts only that last
                row[1]++; row[2] += Mathf.Clamp(e.damage + Mathf.Min(0, enemy.hp), 0, e.damage); if (e.killed) row[3]++;
            });
        }

        void Swung(AttackEvent e)
        {
            if (!Counting || e.source != DamageSource.Weapon && e.source != DamageSource.Melee && e.source != DamageSource.AirShot
                || !(e.owner is PlayerController hero) || !hero) return;
            Safe(() =>
            {
                string move = PlayMoves.Of(hero, e.source, e.source == DamageSource.Weapon ? hero.LastRangedPower : 1f);
                Row(hero, move)[0]++;
                Move(hero, move);
            });
        }

        /// A skill was cast (PlayerController.CommitSkill).
        internal static void Cast(PlayerController hero, string move)
        {
            if (!On || !self.Counting || move == null) return;
            Safe(() => { self.Row(hero, move)[0]++; self.Move(hero, move); });
        }

        void Hurt(HurtEvent e)
        {
            if (!Counting || e.damage <= 0 || !(e.victim is PlayerController hero) || !hero) return;
            Safe(() =>
            {
                if (fightFrom < 0f && e.attacker is Enemy) fightFrom = seconds;
                string by = e.attacker is Enemy enemy ? string.IsNullOrEmpty(enemy.CurrentMoveName) ? enemy.Name : enemy.Name + "·" + enemy.CurrentMoveName
                    : e.tick ? "灼烧、毒水等" : "机关和地面";
                var share = Of(hero);
                share.lastBy = by;
                if (!share.hurt.TryGetValue(by, out var row)) share.hurt[by] = row = new long[2];
                row[0]++; row[1] += e.damage;
                Lately("hurt", hero.Def.id, by, e.damage);
            });
        }

        // ---------------------------------------------------------------- what the other systems tell

        /// 经费 in (n above 0) or out, whatever for.
        internal static void Funds(RunState purse, int n)
        {
            if (!On || !self.Counting || n == 0 || purse == null || !self.level) return;
            Safe(() =>
            {
                foreach (var hero in self.level.Heroes)
                    if (hero && hero.Def != null && hero.Companion == null && RunState.For(hero) == purse)
                    {
                        if (n > 0) self.Of(hero).earned += n; else self.Of(hero).spent -= n;
                        return;
                    }
            });
        }

        /// A deal at the merchant's: "buy", "sell", "swap", "food", "hookah"; gear: the piece.
        internal static void Deal(PlayerController hero, string what, string gear)
        {
            if (!On || !self.Counting || !hero) return;
            Safe(() => RecordFile.Write(self.path, self.Event(what, hero.Def.id).Add("gear", gear ?? "").End()));
        }

        /// A fun room's word to a seat (FunPlay.Outcome).
        internal static void Fun(LevelDirector of, int seat, string game, string outcome, int n)
        {
            if (!On || !self.Counting) return;
            Safe(() => RecordFile.Write(self.path, self.Event("fun", self.At(of, seat)).Add("game", game).Add("came", outcome).Add("n", n).End()));
        }

        /// One cast of the rod came to an end.
        internal static void Fish(LevelDirector of, int seat, string fish, string size, string how)
        {
            if (!On || !self.Counting) return;
            Safe(() => RecordFile.Write(self.path, self.Event("fish", self.At(of, seat)).Add("fish", fish).Add("size", size).Add("came", how).End()));
        }

        string At(LevelDirector of, int seat)
        {
            if (!of) return "";
            if (!LanSession.Active) return of.Player && of.Player.Def != null ? of.Player.Def.id : "";
            foreach (var h in of.Heroes) if (h && h.LanSeat == seat) return h.Def.id;
            return "";
        }

        /// The run ends here (CampaignState). The first word counts: giving up also falls.
        internal static void Ended(string how)
        {
            if (!On || !self.host) return;
            Safe(() =>
            {   // the fall that ends a run ends it before the next look at the party
                if (self.level) foreach (var hero in self.level.Heroes)
                    if (hero && hero.Def != null && self.kept.TryGetValue(hero.Def.id, out var k)) self.Fell(hero, hero.Def.id, self.Of(hero), k);
                self.Finish(how);
            });
        }

        // ---------------------------------------------------------------- connection and errors

        void Connection()
        {
            if (Time.unscaledTime < nextPing) return;
            nextPing = Time.unscaledTime + 1f;
            if (role == "solo") return;
            bool now = LanSession.Active;
            if (!seatsTold && now != wasOnline)
            {
                wasOnline = now;
                if (named.Contains("on") || !now) Seat(now ? "back" : "lost", LanSession.LocalSeat);
                named.Add("on");
            }
            if (host && !seatsTold)
                foreach (var slot in LanSession.Slots)
                {
                    if (slot == null) continue;
                    if (online.TryGetValue(slot.seat, out bool was) && was != slot.online)
                        Seat(slot.online ? "back" : "lost", slot.seat);
                    online[slot.seat] = slot.online;
                }
            float ms = LanSession.Active ? Ping() : -1f;
            if (ms >= 0f) { pings++; pingSum += ms; pingTop = Mathf.Max(pingTop, ms); }
        }

        /// The round trip in ms: a guest's to the host, the host's to its slowest guest. -1: none.
        static float Ping()
        {
            var net = Unity.Netcode.NetworkManager.Singleton;
            if (!net || !net.IsListening || !(net.NetworkConfig?.NetworkTransport is Unity.Netcode.Transports.UTP.UnityTransport wire)) return -1f;
            if (!net.IsServer) return wire.GetCurrentRtt(Unity.Netcode.NetworkManager.ServerClientId);
            float top = -1f;
            foreach (ulong id in net.ConnectedClientsIds)
                if (id != Unity.Netcode.NetworkManager.ServerClientId) top = Mathf.Max(top, wire.GetCurrentRtt(id));
            return top;
        }

        static readonly Regex Paths = new Regex(@"(?:[A-Za-z]:)?(?:[\\/][^\\/:*?""<>|\r\n()]+){2,}|\b\d{1,3}(?:\.\d{1,3}){3}\b", RegexOptions.Compiled);
        static readonly Regex Frame1 = new Regex(@"^(?<m>[\w.`<>+]+[:.][\w.<>|]+) ?\(", RegexOptions.Compiled | RegexOptions.Multiline);

        /// An error, once a kind, with the methods it went through and without any path or address.
        internal static string Clean(string text)
        {
            int end = text.IndexOf('\n');
            text = Paths.Replace(end < 0 ? text : text.Substring(0, end), "…");
            if (Environment.UserName.Length > 1) text = text.Replace(Environment.UserName, "…");
            return text.Length > 300 ? text.Substring(0, 300) : text;
        }

        void Logged(string message, string stack, LogType type)
        {
            if (broken || type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            try
            {
                string text = Clean(message ?? "");
                Lately("error", "", text);
                if (run == null || errors.Count >= MaxErrors || !errors.Add(text)) return;
                var at = Frame1.Matches(stack ?? "").Cast<Match>().Select(m => m.Groups["m"].Value).Where(m => !m.StartsWith("UnityEngine.")).Take(4);
                RecordFile.Write(path, Event("error").Add("text", text).Add("at2", string.Join(" ← ", at)).End());
            }
            catch (Exception) { broken = true; }
        }
    }
}
