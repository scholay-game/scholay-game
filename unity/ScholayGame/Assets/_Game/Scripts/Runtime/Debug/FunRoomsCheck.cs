#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    /// Checks of the 趣味房 (第 7 阶段 7f). Two parts, as RoomsCheck:
    /// - Run (tools/unity exec ScholayGame.FunRoomsCheck.Run, no play mode): which 「趣」 cell holds which room over 1000
    ///   runs: two a chapter (three in chapter 6), from the chapter's pool, no chapter with one twice, chapter 6's trolley
    ///   every time, the same on a second look, a cell a maze change made 「趣」 another of the pool; each of the pool about
    ///   as often; the physics lab only in chapter 1. The table's star under each card about a third of the time.
    /// - Play (DevApi ?a=funcheck, a solo maze run): the 「趣」 room as dealt, then played as 钓鱼, 斯金纳箱, 三门牌桌,
    ///   孟德尔锻台, D.B. 柜台 and 电车难题: the prompts, every rule of each (too early, too late, walking off, three casts;
    ///   K in a booth, each booth's schedule, no 经费 no go, the good payout's crate; the bet, the dealer's blank, keeping
    ///   or changing, changing wins when the first card was blank, one round a hero, walking off keeps the card; the
    ///   clamps' pieces, no 经费 no cross, the child's slot, attribute and quality 1:2:1; paying HP, locking max HP at
    ///   1 HP and its cap, five tiers, signing, a refusal; the countdown, the lever, what each track's run leaves), what
    ///   each pays, and no room on a revisit. Lines start [FunRoomsCheck], then STATUS.
    public sealed class FunRoomsCheck : MonoBehaviour
    {
        // ================================================================ data
        public static void Run()
        {
            var sb = new StringBuilder();
            int fails = 0;
            void Check(bool ok, string what) { if (!ok) { fails++; if (fails <= 30) sb.AppendLine("FAIL " + what); } }
            const int Runs = 1000;
            var counts = new Dictionary<(int, FunKind), int>();
            for (uint i = 0; i < Runs; i++)
            {
                uint seed = 0x2468ACE1u + i * 7919u;
                var cells = ChallengeRules.DealtCells(seed, "趣");
                for (int ch = 1; ch <= 6; ch++)
                {
                    var list = cells.TryGetValue(ch, out var l) ? l : new List<string>();
                    Check(list.Count == (ch == 6 ? 3 : 2), $"seed {seed} chapter {ch}: {list.Count} 「趣」 cells");
                    var pool = FunRooms.Pool(ch);
                    var seen = new HashSet<FunKind>();
                    foreach (var cell in list)
                    {
                        var k = FunRooms.Of(seed, ch, cell);
                        Check(pool.Contains(k), $"seed {seed} {ch}:{cell}: {k} is not in the chapter's pool");
                        Check(seen.Add(k), $"seed {seed} chapter {ch}: two {FunRooms.Name(k, ch)}");
                        Check(FunRooms.Of(seed, ch, cell) == k, $"seed {seed} {ch}:{cell}: a second look gives another room");
                        Check(k != FunKind.Lab || ch == 1, $"seed {seed} chapter {ch}: a physics lab");
                        counts[(ch, k)] = counts.TryGetValue((ch, k), out int n) ? n + 1 : 1;
                    }
                    if (ch == 6) Check(seen.Contains(FunKind.Trolley), $"seed {seed}: chapter 6 without the trolley");
                    // a cell a maze change made 「趣」: another of the pool while one is left
                    var now = new List<string>(list) { "99,99" };
                    var grown = FunRooms.Of(seed, ch, "99,99", now);
                    Check(pool.Contains(grown) && (seen.Count >= pool.Length || !seen.Contains(grown)), $"seed {seed} chapter {ch}: a grown 「趣」 cell holds {grown} again");
                    Check(FunRooms.Of(seed, ch, "99,99", now) == grown, $"seed {seed} chapter {ch}: a grown cell gives another room on a second look");
                }
            }
            for (int ch = 1; ch <= 6; ch++)
            {
                var line = new List<string>();
                foreach (var k in FunRooms.Pool(ch))
                {
                    float share = (counts.TryGetValue((ch, k), out int n) ? n : 0) / (float)Runs;
                    line.Add($"{FunRooms.Name(k, ch)} {share:P0}");
                    bool must = ch == 6 && k == FunKind.Trolley;
                    float want = must ? 1f : ch == 6 ? 2f / 3f : .5f;
                    Check(Mathf.Abs(share - want) < .07f, $"chapter {ch} {FunRooms.Name(k, ch)}: {share:P0} of the runs (want about {want:P0})");
                }
                sb.AppendLine($"chapter {ch}: " + string.Join(", ", line));
            }
            // the table: the star under each card about as often
            var stars = new int[3];
            for (uint i = 0; i < 3000; i++) stars[FunRooms.Mix(0x51u + i * 31u + ":2:1,1:table:" + (i % 4) + ":" + (1 + i % 3)) % 3u]++;
            foreach (int c in stars) Check(c > 900 && c < 1100, $"the table's star: {string.Join("/", stars)} over 3000 rounds");
            sb.AppendLine($"the table's star over 3000 rounds: {string.Join(" / ", stars)}");
            // 斯金纳箱's 变比 booth: 1 in 4 by the dice
            int pays = 0;
            for (uint i = 0; i < 4000; i++) if (FunRooms.Mix((0x77u + i / 40u) + ":2,3:booth" + (i % 5) + ":" + (1 + i % 40)) % (uint)FunSkinner.Ratio == 0) pays++;
            Check(pays > 880 && pays < 1120, $"斯金纳箱 变比: {pays} of 4000 goes pay");
            sb.AppendLine($"斯金纳箱 变比: {pays} of 4000 goes pay");
            // the rooms' gear lines (gear.json funRooms): every room of a chapter's pool has its line, every line is a room
            // of its chapter's pool, and every piece's room is one of them
            var gear = DesignData.Current?.gear;
            Check(gear?.funRooms != null && gear.items != null, "gear.json's fun rooms are there");
            if (gear?.funRooms != null && gear.items != null)
            {
                for (int ch = 1; ch <= 6; ch++)
                {
                    var pool = FunRooms.Pool(ch);
                    var lines = gear.funRooms.Where(r => r.chapter == ch).ToList();
                    sb.AppendLine($"gear lines chapter {ch}: " + string.Join(", ", pool.Select(k => $"{FunRooms.Key(k)} {FunRooms.GearId(ch, k) ?? "-"}")));
                    Check(pool.All(k => FunRooms.GearId(ch, k) == $"c{ch}.{FunRooms.Key(k)}"), $"chapter {ch}: every room of the pool has its gear line");
                    Check(lines.Count == pool.Length && lines.All(r => r.id == $"c{ch}.{r.kind}" && FunRooms.Parse(r.kind) is FunKind k && pool.Contains(k)),
                        $"chapter {ch}: every gear line is a room of the pool ({string.Join(", ", lines.Select(r => r.id))})");
                }
                var ids = new HashSet<string>(gear.funRooms.Select(r => r.id));
                var stray = gear.items.Where(it => !string.IsNullOrEmpty(it.room) && !ids.Contains(it.room)).Select(it => it.id + " → " + it.room).ToList();
                Check(stray.Count == 0, $"every piece's room is a fun room{(stray.Count > 0 ? " (not: " + string.Join(", ", stray) + ")" : "")}");
            }
            sb.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Debug.Log("[FunRoomsCheck]\n" + sb);
        }

        // ================================================================ play
        public static bool Running { get; private set; }
        int pass, fail;
        readonly StringBuilder fails = new();

        internal static bool Start(LevelDirector level)
        {
            if (Running || !level || !level.CampaignMode || LanSession.Active || !CampaignState.Current.UsesMaze) return false;
            var go = new GameObject("FunRoomsCheck");
            DontDestroyOnLoad(go);
            go.AddComponent<FunRoomsCheck>().StartCoroutine(go.GetComponent<FunRoomsCheck>().Play());
            return true;
        }

        void Check(bool ok, string what)
        {
            if (ok) pass++; else { fail++; fails.Append(" · ").Append(what); }
            Debug.Log($"[FunRoomsCheck] {(ok ? "PASS" : "FAIL")} {what}");
        }

        static LevelDirector Level => FindFirstObjectByType<LevelDirector>();

        static IEnumerator WaitFor(System.Func<bool> ready, float seconds)
        {
            float t = 0f;
            while (!ready() && t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
        }

        IEnumerator Reload(string cell, bool fresh = true)
        {
            var s = CampaignState.Current;
            if (fresh) s.mazeCleared.Remove(cell);
            s.mazeCell = cell;
            s.mazeEnteredBy = -1;
            s.Save();
            var before = Level;
            yield return new WaitForSecondsRealtime(3f);   // the editor locks up when a scene loads while timed Destroys are still to come
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            yield return WaitFor(() => Level && Level != before && Level.Player && Level.Node.cell == cell, 20f);
            yield return new WaitForSecondsRealtime(3.5f);   // the ladder lets the party down
        }

        static string Said(PlayerController p, Vector2 at)
        {
            RoomProp.At(at, p, out string hint);
            return hint;
        }

        IEnumerator Stand(PlayerController p, Vector2 at)
        {
            p.Teleport(at.x, at.y, 1f);
            yield return null;
        }

        IEnumerator Play()
        {
            Running = true;
            bool god = Dev.God;
            Dev.SetGod(true);
            Random.InitState(20261218);
            try
            {
                var s = CampaignState.Current;
                string cell = null;
                var cells = s.Dealt.types.Where(kv => kv.Value == "趣").Select(kv => kv.Key).ToList();
                cells.Sort(ChallengeRules.CellOrder);
                foreach (var c in cells)
                    if (!(s.chapter == MazeTuring.Chapter && c == MazeTuring.Cell(s))) { cell = c; break; }
                Check(cell != null, $"chapter {s.chapter} has a 「趣」 room ({string.Join(" ", cells)})");
                if (cell == null) yield break;

                // chapter 4's Turing test stands in its own room
                if (s.chapter == MazeTuring.Chapter)
                {
                    yield return Reload(MazeTuring.Cell(s));
                    Check(Level && Level.CurrentRoom == MazeTuring.Room && MazeTuring.Current && !Level.Fun, $"{MazeTuring.Cell(s)} holds the Turing test in its painted room ({(Level ? Level.CurrentRoom : "none")}, {MazeTuring.Describe()})");
                }

                // as dealt
                FunRooms.DevForce = null;
                yield return Reload(cell);
                var level = Level;
                var dealt = FunRooms.Of(s, s.chapter, cell);
                if (dealt == FunKind.Lab)
                    Check(level.Node.kind == NodeKind.Fun && !level.Fun, $"{cell} as dealt: the physics lab, a fight ({level.Node.kind})");
                else
                    Check(level.Node.kind == NodeKind.Curio && (FunRooms.Built(dealt) ? level.Fun && level.Fun.Kind == dealt : !level.Fun),
                        $"{cell} as dealt: {FunRooms.Name(dealt, s.chapter)} ({level.Node.kind}, {(level.Fun ? FunRooms.Key(level.Fun.Kind) : "no play")})");

                foreach (var kind in new[] { FunKind.Fish, FunKind.Skinner, FunKind.Table, FunKind.Mendel, FunKind.Counter, FunKind.Trolley })
                {
                    FunRooms.DevForce = kind;
                    yield return Reload(cell);
                    level = Level;
                    Check(level && level.Node.kind == NodeKind.Curio && level.Fun && level.Fun.Kind == kind,
                        $"{cell} played as {FunRooms.Name(kind, s.chapter)} ({(level && level.Fun ? FunRooms.Key(level.Fun.Kind) : "none")})");
                    Check(level && level.CurrentRoom == FunRooms.RoomOf(kind, s.chapter), $"in its own painted room ({(level ? level.CurrentRoom : "none")})");
                    if (!level || !level.Fun || level.Fun.Kind != kind) continue;
                    RunState.For(level.Player)?.AddCurrency(300);
                    if (kind == FunKind.Fish) yield return Fishing(level, (FunFishing)level.Fun);
                    else if (kind == FunKind.Skinner) yield return Skinner(level, (FunSkinner)level.Fun);
                    else if (kind == FunKind.Table) yield return Table(level, (FunTable)level.Fun);
                    else if (kind == FunKind.Mendel) yield return Mendel(level, (FunMendel)level.Fun);
                    else if (kind == FunKind.Counter) yield return Counter(level, (FunCounter)level.Fun);
                    else yield return Trolley(level, (FunTrolley)level.Fun);
                }

                if (s.chapter == 3) yield return Quay(s);

                // back in it (left by a door, so cleared): played, nothing there
                if (!s.mazeCleared.Contains(cell)) s.mazeCleared.Add(cell);
                yield return Reload(cell, fresh: false);
                level = Level;
                Check(level && level.Node.revisit && !level.Fun, $"back in {cell}: a cleared room, no play ({(level && level.Fun ? "a play" : "none")})");
            }
            finally
            {
                FunRooms.DevForce = null;
                Dev.SetGod(god);
                Time.timeScale = 1f;
                Debug.Log($"[FunRoomsCheck] {pass} passed, {fail} failed{fails}");
                Debug.Log(fail == 0 ? "[FunRoomsCheck] STATUS OK" : $"[FunRoomsCheck] STATUS FAILED ({fail})");
                Running = false;
                Destroy(gameObject);
            }
        }

        /// Chapter 3's 过场 after its boss: the quay, an opening in the railing, four stands (主创 12-20).
        IEnumerator Quay(CampaignState s)
        {
            string cell = s.mazeCell;
            s.mazeInterlude = true;
            yield return Reload(cell);
            var level = Level;
            var f = level ? level.Fun as FunFishing : null;
            Check(f && f.Quay && level.CurrentRoom == FunFishing.QuayRoom, $"the quay has fishing ({(level ? level.CurrentRoom : "none")})");
            if (f)
            {
                var p = level.Player;
                if (level.Story && level.Story.Showing)
                {
                    yield return Stand(p, f.EdgeSpot);
                    Check(Said(p, f.EdgeSpot) == null && !RoomProp.Interact(p), "while 食梦貘 talks nobody fishes");
                }
                while (level.Story && level.Story.Showing) { level.Story.Skip(); yield return null; }
                yield return WaitFor(() => level.Cleared, 10f);
                RunState.For(p).AddCurrency(100);
                FishAuto auto = new GameObject("fish auto").AddComponent<FishAuto>();
                foreach (float x in new[] { 25f, 27.2f, 28.3f, 30.5f })
                {
                    yield return Stand(p, new Vector2(x, f.EdgeSpot.y - .6f));
                    auto.sharp = .4f; auto.again = 0;
                    FunFishing.DevNext.Enqueue(new FunFishing.Forced { track = "small.a", bite = new FishBite { bite = 1f, window = .6f, nibbles = new float[0] } });
                    Check(RoomProp.Interact(p), $"E casts at {x:0.0}");
                    yield return WaitFor(() => f.StanceOf(0) == FunFishing.Stance.Ready, 20f);
                    float stand = x < 26f ? 25.35f : x < 28f ? 26.9f : x < 29f ? 28.45f : 30f;
                    Check(Mathf.Abs(p.X - stand) < .02f && Mathf.Abs(p.Depth - DepthBody.MaxDepth) < .02f && Mathf.Abs(f.floatX[0] - stand - 1f) < .02f,
                        $"stands in the opening ({p.X:0.00},{p.Depth:0.00}), the float at {f.floatX[0]:0.00}");
                    f.Hear(0, f.casts[0], FunFishing.Word.Leave, false, false);
                    yield return null;
                    Check(p.Fishing && Said(p, new Vector2(p.X, p.Depth)) == null, "no E while the rod is put away");
                    yield return WaitFor(() => !p.Fishing, 3f);
                }
                Destroy(auto.gameObject);
                FunFishing.DevNext.Clear();
                Check(FunFishing.Tracks.Any(t => t.place == 7 && t.Tier == FishTier.King), "the sea has its own 鱼王");
                Check(f.lying.Count > 0 && f.lying.All(c => c.depth < f.EdgeSpot.y - .5f && c.x > LevelDirector.RoomMinX && c.x < LevelDirector.RoomMaxX), $"{f.lying.Count} catches lie on the stones");
                foreach (var c in f.lying.ToArray()) { yield return Stand(p, new Vector2(c.x, c.depth)); yield return null; yield return null; }
                Check(f.lying.Count == 0, "each picked up");
            }
            s.mazeInterlude = false;
        }

        // ---------------------------------------------------------------- 钓鱼
        IEnumerator Fishing(LevelDirector level, FunFishing fr)
        {
            var p = level.Player;
            var run = RunState.For(p);
            var floor = level.GearFloorNow();
            var edge = fr.EdgeSpot;
            FishAuto auto = null;
            static FishBite Bite(float at, params float[] nibbles) => new() { bite = at, window = .6f, nibbles = nibbles };
            void Next(string track, FishBite bite, bool chest = false) => FunFishing.DevNext.Enqueue(new FunFishing.Forced { track = track, bite = bite, chest = chest });
            bool Ready() => fr.StanceOf(0) == FunFishing.Stance.Ready;
            var heard = new HashSet<GameAudio.Cue>();
            void Hears(GameAudio.Cue cue, float volume) { if (volume > 0f) heard.Add(cue); }
            GameAudio.Played += Hears;
            try
            {
                FunFishing.DevNext.Clear();
                run.AddCurrency(100);
                yield return Stand(p, edge);
                Check(Said(p, edge) == "E " + PromptArt.FundsIcon + FunFishing.Price, $"at the water's edge: the E key and the price (「{Said(p, edge)}」)");
                Check(Said(p, edge + new Vector2(0f, -2.5f)) == null, "two steps off the water nothing is said");
                yield return Stand(p, new Vector2(edge.x, DepthBody.MaxDepth));
                yield return null;
                Check(FunFishing.OffBasin(new Vector2(p.X, p.Depth)) == new Vector2(p.X, p.Depth) && (fr.Chapter != 3 || p.Depth < DepthBody.MaxDepth - .5f),
                    $"nobody stands on the basin (walked to the wall, stands at {p.Depth:0.00})");
                yield return Stand(p, edge);

                // E casts and pays at once; a 虚惊 struck at wastes it
                auto = new GameObject("fish auto").AddComponent<FishAuto>();
                auto.strike = FishAuto.Strike.Nibble;
                int money = run.Currency;
                Next("small.a", Bite(2.5f, .8f));
                Check(RoomProp.Interact(p) && fr.StanceOf(0) == FunFishing.Stance.Out && run.Currency == money - FunFishing.Price, $"E casts: the float is out, {money - run.Currency} 经费 paid");
                Check(FunFishing.Holds(p) && Said(p, edge) == null && !RoomProp.Interact(p), "with the line out: no prompt, E does nothing");
                yield return WaitFor(Ready, 5f);
                Check(Ready() && fr.last[0] == (int)FunFishing.Word.Early && run.Currency == money - FunFishing.Price && fr.lying.Count == 0, $"K at a 虚惊: the cast is gone ({(FunFishing.Word)fr.last[0]})");
                Check(Said(p, edge) == "K " + PromptArt.FundsIcon + fr.PriceFor(0), $"still at the water: the K key and the price (「{Said(p, edge)}」)");

                // a bite let pass
                auto.strike = FishAuto.Strike.Never; auto.again = 1;
                Next("small.a", Bite(1f));
                yield return WaitFor(() => fr.casts[0] == 2, 3f);
                yield return WaitFor(Ready, 5f);
                Check(fr.casts[0] == 2 && fr.last[0] == (int)FunFishing.Word.Late && fr.lying.Count == 0, $"K casts again; a bite let pass is gone too (cast {fr.casts[0]}, {(FunFishing.Word)fr.last[0]})");

                // three in a row lie on the floor, nothing paid yet; the price goes up every third cast
                auto.strike = FishAuto.Strike.Bite; auto.again = 3;
                money = run.Currency;
                foreach (string id in new[] { "small.a", "small.b", "small.c" }) Next(id, Bite(.8f), id == "small.b");
                yield return WaitFor(() => fr.casts[0] == 5 && Ready(), 60f);
                int landed = fr.lying.Count(c => c.kind < FishCatch.Box), boxes = fr.lying.Count - landed;
                int paid = FunFishing.Price + (FunFishing.Price + FunFishing.PriceStep) * 2;
                Check(landed >= 2 && run.Currency == money - paid, $"{landed} of three fish and {boxes} 宝物 lie on the floor, nothing paid for them yet (three casts {money - run.Currency})");
                bool apart = true;
                foreach (var a in fr.lying) foreach (var b in fr.lying) if (a != b && Vector2.Distance(new Vector2(a.x, a.depth), new Vector2(b.x, b.depth)) < .6f) apart = false;
                Check(apart && fr.lying.All(c => c.depth < edge.y - .9f && !level.MazeDoorAt(c.x, c.depth).HasValue), "they lie apart, off the water and the doors");

                // walking away ends it; each is paid as it is walked over
                FishAngler.AutoHeld = false;
                fr.Hear(0, fr.casts[0], FunFishing.Word.Leave, false, false);
                Check(!FunFishing.Holds(p), "let go of the rod");
                yield return new WaitForSeconds(1.2f);
                money = run.Currency;
                int owed = fr.lying.Sum(c => c.funds), pieces = floor.PiecesLeft, worn = fr.lying.Count;
                foreach (var c in fr.lying.ToArray()) { yield return Stand(p, new Vector2(c.x, c.depth)); yield return null; yield return null; }
                Check(worn > 0 && fr.lying.Count == 0 && run.Currency >= money + owed, $"walked over each: all {worn} gone, +{run.Currency - money} 经费 ({owed} owed)");

                var own = new[] { GameAudio.Cue.FishCast, GameAudio.Cue.FishFloat, GameAudio.Cue.FishNibble, GameAudio.Cue.FishBite, GameAudio.Cue.FishStrike,
                    GameAudio.Cue.FishFight, GameAudio.Cue.FishOut, GameAudio.Cue.FishFlop, GameAudio.Cue.FishPick, GameAudio.Cue.FishGone };
                Check(own.All(heard.Contains), $"its ten sounds were heard (not: {string.Join(", ", own.Where(c => !heard.Contains(c)))})");

                // each king is seen as itself and gives its own prize
                var has = p.Gear;
                for (int i = 0; i < FunFishing.Tracks.Length; i++)
                {
                    var k = FunFishing.Tracks[i];
                    if (k.Tier != FishTier.King) continue;
                    var spot = new Vector2(edge.x, edge.y - 2f);
                    yield return Stand(p, spot + new Vector2(0f, -2f));
                    bool drawn = FxClip.Get($"fish-{k.art}-hang") != null && FxClip.Get($"fish-{k.art}-flop") is { frames: { Length: 18 } };
                    bool had = !string.IsNullOrEmpty(k.piece) && (has.worn.Exists(g => g.id == k.piece) || has.pack.Exists(g => g.id == k.piece));
                    var before = floor.Lying.ToList();
                    fr.lying.Add(new FishCatch.Lying { id = 9000 + i, seat = 0, kind = (int)FishTier.King, funds = 150, x = spot.x, depth = spot.y, fromX = edge.x, track = i, overX = spot.x + 1f, overY = 0f });
                    yield return new WaitForSeconds(1.1f);
                    var seen = fr.Field.transform.Find("Catch " + (9000 + i))?.GetComponentInChildren<SpriteRenderer>();
                    Check(drawn && seen && seen.sprite && seen.sprite.name.StartsWith($"fxlib-fish-{k.art}-flop") && seen.transform.lossyScale.x < 0f, $"{k.name}: its own picture on the floor, thrown to the left it lies head to the right ({(seen && seen.sprite ? seen.sprite.name : "none")})");
                    money = run.Currency;
                    yield return Stand(p, spot); yield return null; yield return null;
                    var gave = floor.Lying.Where(o => !before.Contains(o)).ToList();
                    string[] want = !string.IsNullOrEmpty(k.piece) ? new[] { "epic" } : k.prizes.Select(t => t == 2 ? "elite" : t == 3 ? "epic" : "legend").ToArray();
                    Check(run.Currency >= money + 150 && gave.Select(o => o.q).SequenceEqual(want) && gave.Select(o => o.item.id).Distinct().Count() == gave.Count && (string.IsNullOrEmpty(k.piece) || had || gave[0].item.id == k.piece),
                        $"{k.name}: +{run.Currency - money} 经费, {string.Join(", ", gave.Select(o => $"{o.item.name}/{o.q}"))}{(had ? " (had its piece)" : "")}");
                }
                has.Add(DesignData.Current.Item("mod.ember"), p.Def.id, "check");
                Check(!level.FunNamed(p, "mod.ember", "epic", "check", p.X, p.Depth), "a hero that has 火种 gets another purple piece instead");

                // an empty purse
                yield return Stand(p, edge);
                run.Spend(run.Currency);
                Check(!RoomProp.Interact(p) || fr.StanceOf(0) == FunFishing.Stance.Off, "an empty purse: E does not cast");
                Check(fr.SaidTo(0) == FunPlay.Outcome.Broke, $"and shows it ({fr.SaidTo(0)})");
            }
            finally
            {
                GameAudio.Played -= Hears;
                FunFishing.DevNext.Clear();
                if (auto) Destroy(auto.gameObject);
            }
        }

        // ---------------------------------------------------------------- 斯金纳箱
        IEnumerator Skinner(LevelDirector level, FunSkinner fr)
        {
            // the cap (ten payouts a hero) and the every-go booth's junk are checked on a 连续 booth, and the dice give a room
            // only four of the six plans: a room without one is dealt again here, the same room with other seeds, until it
            // has one. The campaign's seed is another only while DevFun deals, so the maze and the save keep the real one
            bool EveryGo(FunSkinner r) => r && Enumerable.Range(0, r.Count).Any(i => r.PlanOf(i) == FunSkinner.Plan.Continuous);
            var cs = CampaignState.Current;
            uint mazeSeed = cs.mazeSeed;
            int dealtAgain = 0;
            while (fr && !EveryGo(fr) && dealtAgain < 40)
            {
                dealtAgain++;
                cs.mazeSeed = mazeSeed + 2u * (uint)dealtAgain;
                try { fr = level.DevFun(FunKind.Skinner) as FunSkinner; }
                finally { cs.mazeSeed = mazeSeed; }
                yield return null;   // the room dealt before goes at the end of the frame
            }
            Check(EveryGo(fr), $"a 连续 booth, so the cap gets checked (dealt again {dealtAgain}×: " +
                $"{(fr ? string.Join(", ", Enumerable.Range(0, fr.Count).Select(i => FunSkinner.PlanName(fr.PlanOf(i)))) : "no room")})");
            if (!fr) yield break;
            float good = FunSkinner.GoodChance, junk = FunSkinner.JunkPiece;
            int payMax = FunSkinner.PayMax;
            FunSkinner.GoodChance = 0f; FunSkinner.JunkPiece = 0f; FunSkinner.PayMax = 99;   // the cap has its own check at the end
            Time.timeScale = 4f;   // the booths spin and show in game time
            try
            {
                var p = level.Player;
                var run = RunState.For(p);
                var floor = level.GearFloorNow();
                Check(fr.Count == 4, $"{fr.Count} booths");
                var plans = new HashSet<FunSkinner.Plan>();
                for (int i = 0; i < fr.Count; i++) plans.Add(fr.PlanOf(i));
                Check(plans.Count == fr.Count, $"no two booths alike ({string.Join(", ", plans.Select(FunSkinner.PlanName))})");

                // the prompts: in front, inside; E does nothing
                var inside = fr.InsideSpot(0);
                Check(Said(p, inside + new Vector2(.4f, -1.2f)) == null, $"in front of a booth no prompt (K only inside): 「{Said(p, inside + new Vector2(.4f, -1.2f))}」");
                yield return Stand(p, inside);
                Check(fr.Inside(new Vector2(p.X, p.Depth)) == 0, "standing in the booth's door is inside it");
                Check(Said(p, inside) == "K " + PromptArt.FundsIcon + FunSkinner.Cost, $"inside: the K key, the funds icon and {FunSkinner.Cost} (「{Said(p, inside)}」)");
                Check(!RoomProp.Interact(p), "E inside does nothing (K is the go)");

                // K inside: one go; a shot does nothing
                int pulls = fr.PullsOf(0), money = run.Currency;
                CombatEvents.Attack(p, p, DamageSource.Weapon);
                Check(fr.PullsOf(0) == pulls, "a shot inside is no go");
                CombatEvents.Attack(p, p, DamageSource.Melee);   // what a K swing raises
                Check(fr.PullsOf(0) == pulls + 1 && run.Currency == money - FunSkinner.Cost, $"K inside: one go, {FunSkinner.Cost} 经费 ({fr.PullsOf(0) - pulls}, {run.Currency - money})");
                CombatEvents.Attack(p, p, DamageSource.Melee);
                Check(fr.PullsOf(0) == pulls + 1, "K again while it spins: no second go");
                yield return WaitFor(() => fr.StateOf(0) == FunSkinner.Ready, 4f);
                yield return Stand(p, inside + new Vector2(0f, -1.5f));
                CombatEvents.Attack(p, p, DamageSource.Melee);
                Check(fr.PullsOf(0) == pulls + 1, "K in front of the booth: no go");

                // each booth's schedule
                for (int i = 0; i < fr.Count; i++) yield return Schedule(fr, p, run, i);

                // no 经费, no go
                int all = run.Currency;
                run.Spend(all);
                pulls = fr.PullsOf(0);
                Check(!fr.Pull(p, 0) && fr.PullsOf(0) == pulls, "without 经费 no go");
                run.AddCurrency(all);

                // the good payout: a 挑战房's crate (chapter 1: the 扭蛋机's line first, a general piece); never from the
                // every-go booth
                yield return Stand(p, inside);   // off the spot where the crates land
                int g = 0;
                while (g < fr.Count && fr.PlanOf(g) == FunSkinner.Plan.Continuous) g++;
                FunSkinner.GoodChance = 1f;
                int crates = floor.CratesLeft, pieces = floor.PiecesLeft;
                fr.DevPay(g);
                Check(fr.Pull(p, g), "a go that pays");
                yield return WaitFor(() => fr.StateOf(g) == FunSkinner.Won, 4f);
                Check(floor.CratesLeft > crates || floor.PiecesLeft > pieces, $"the good one: a crate or the room's piece ({floor.CratesLeft - crates} crates, {floor.PiecesLeft - pieces} pieces)");
                yield return WaitFor(() => fr.StateOf(g) == FunSkinner.Ready, 4f);
                crates = floor.CratesLeft;
                fr.DevPay(g);
                fr.Pull(p, g);
                yield return WaitFor(() => fr.StateOf(g) == FunSkinner.Won, 4f);
                Check(floor.CratesLeft == crates + 1, $"the next good one: a 挑战房's crate ({floor.CratesLeft - crates})");
                yield return WaitFor(() => fr.StateOf(g) == FunSkinner.Ready, 4f);
                int every = -1;
                for (int i = 0; i < fr.Count; i++) if (fr.PlanOf(i) == FunSkinner.Plan.Continuous) every = i;
                if (every >= 0)
                {
                    crates = floor.CratesLeft; pieces = floor.PiecesLeft;
                    fr.Pull(p, every);
                    yield return WaitFor(() => fr.StateOf(every) == FunSkinner.Won, 4f);
                    Check(floor.CratesLeft == crates && floor.PiecesLeft == pieces, "the every-go booth pays only junk");
                    yield return WaitFor(() => fr.StateOf(every) == FunSkinner.Ready, 4f);
                }

                // junk: a white piece now and then
                FunSkinner.GoodChance = 0f; FunSkinner.JunkPiece = 1f;
                pieces = floor.PiecesLeft;
                fr.DevPay(g);
                fr.Pull(p, g);
                yield return WaitFor(() => fr.StateOf(g) == FunSkinner.Won, 4f);
                var last = floor.Lying.LastOrDefault();
                Check(floor.PiecesLeft == pieces + 1 && last != null && last.item.type == "filler", $"junk: a white piece ({(last != null ? last.item.type + " " + last.item.name : "none")})");
                yield return WaitFor(() => fr.StateOf(g) == FunSkinner.Ready, 4f);
                FunSkinner.JunkPiece = 0f;

                // ten payouts a hero, then nothing
                int timed = -1;
                for (int i = 0; i < fr.Count; i++) if (fr.PlanOf(i) == FunSkinner.Plan.FixedInterval || fr.PlanOf(i) == FunSkinner.Plan.Continuous) timed = i;
                if (timed >= 0)
                {
                    int max = FunSkinner.PayMax;
                    FunSkinner.PayMax = fr.PaidTo(0);
                    int paid = fr.PaidOf(timed);
                    fr.DevClock(timed, 99f, 99f);
                    fr.Pull(p, timed);
                    yield return WaitFor(() => fr.StateOf(timed) == FunSkinner.Lost || fr.StateOf(timed) == FunSkinner.Won, 4f);
                    Check(fr.PaidOf(timed) == paid, $"after {FunSkinner.PayMax} payouts the hero gets nothing more ({fr.PaidOf(timed) - paid})");
                    yield return WaitFor(() => fr.StateOf(timed) == FunSkinner.Ready, 4f);
                    FunSkinner.PayMax = max;
                    fr.DevClock(timed, 99f, 99f);
                    fr.Pull(p, timed);
                    yield return WaitFor(() => fr.StateOf(timed) == FunSkinner.Lost || fr.StateOf(timed) == FunSkinner.Won, 4f);
                    Check(fr.PaidOf(timed) == paid + 1, "below the cap it pays again");
                    yield return WaitFor(() => fr.StateOf(timed) == FunSkinner.Ready, 4f);
                }
            }
            finally
            {
                FunSkinner.GoodChance = good; FunSkinner.JunkPiece = junk; FunSkinner.PayMax = payMax;
                Time.timeScale = 1f;
            }
        }

        /// Booth `i` by its plan: which goes pay.
        IEnumerator Schedule(FunSkinner fr, PlayerController p, RunState run, int i)
        {
            var plan = fr.PlanOf(i);
            var paid = new List<bool>();
            IEnumerator Go()
            {
                int before = fr.PaidOf(i), money = run.Currency;
                bool went = fr.Pull(p, i);
                yield return WaitFor(() => fr.StateOf(i) == FunSkinner.Won || fr.StateOf(i) == FunSkinner.Lost, 4f);
                bool pays = fr.PaidOf(i) > before;
                int net = run.Currency - money;
                Check(went && (pays ? net >= FunSkinner.JunkFundsMin - FunSkinner.Cost && net <= FunSkinner.JunkFundsMax - FunSkinner.Cost : net == -FunSkinner.Cost),
                    $"booth {i} ({FunSkinner.PlanName(plan)}) go {fr.PullsOf(i)}: {(pays ? "pays" : "nothing")}, {net:+0;-0} 经费");
                paid.Add(pays);
                yield return WaitFor(() => fr.StateOf(i) == FunSkinner.Ready, 4f);
            }
            switch (plan)
            {
                case FunSkinner.Plan.Continuous:
                    for (int k = 0; k < 3; k++) yield return Go();
                    Check(paid.All(x => x), $"连续: every go pays ({string.Join("", paid.Select(x => x ? 1 : 0))})");
                    break;
                case FunSkinner.Plan.FixedRatio:
                    {
                        int from = fr.PullsOf(i);
                        for (int k = 0; k < 5; k++) yield return Go();
                        bool right = true;
                        for (int k = 0; k < paid.Count; k++) right &= paid[k] == ((from + k + 1) % FunSkinner.Ratio == 0);
                        Check(right, $"定比: every {FunSkinner.Ratio}th go pays ({string.Join("", paid.Select(x => x ? 1 : 0))} from go {from + 1})");
                        break;
                    }
                case FunSkinner.Plan.VariableRatio:   // 1 in 4 by the dice (the data check counts it over many goes)
                    for (int k = 0; k < 8; k++) yield return Go();
                    Check(paid.Count(x => x) <= 6, $"变比: now and then ({string.Join("", paid.Select(x => x ? 1 : 0))})");
                    break;
                case FunSkinner.Plan.FixedInterval:
                    fr.DevClock(i, 0f, 99f);
                    yield return Go();
                    fr.DevClock(i, FunSkinner.FixedSeconds + 1f, 99f);
                    yield return Go();
                    yield return Go();
                    Check(paid.SequenceEqual(new[] { false, true, false }), $"定时: only {FunSkinner.FixedSeconds:0} s after the last payout ({string.Join("", paid.Select(x => x ? 1 : 0))})");
                    break;
                case FunSkinner.Plan.VariableInterval:
                    fr.DevClock(i, 0f, 5f);
                    yield return Go();
                    fr.DevClock(i, 0f, -.01f);
                    yield return Go();
                    yield return Go();
                    Check(paid.SequenceEqual(new[] { false, true, false }), $"变时: once its time is up ({string.Join("", paid.Select(x => x ? 1 : 0))})");
                    break;
                default:
                    {
                        int before = fr.PaidOf(i);
                        for (int k = 0; k < 4; k++) yield return Go();
                        int want = Mathf.Max(0, FunSkinner.ExtinctAfter - before);
                        Check(paid.Count(x => x) == want && paid.Take(want).All(x => x), $"消退: twice, then never ({string.Join("", paid.Select(x => x ? 1 : 0))})");
                        break;
                    }
            }
        }

        // ---------------------------------------------------------------- 三门牌桌
        IEnumerator Table(LevelDirector level, FunTable fr)
        {
            float left = FunTable.LeftSeconds;
            try
            {
                var p = level.Player;
                var run = RunState.For(p);
                var floor = level.GearFloorNow();
                var spot = fr.CardSpot(0);
                yield return Stand(p, spot);
                Check(Said(p, spot) == "E " + PromptArt.FundsIcon + FunTable.Bet, $"at a card: the E key, the funds icon and {FunTable.Bet} (「{Said(p, spot)}」)");

                // without the bet, nothing
                int all = run.Currency;
                run.Spend(all);
                Check(!RoomProp.Interact(p) && fr.State == FunTable.Open, "without the bet no round");
                run.AddCurrency(all);

                // bet, the dealer's blank, change
                int money = run.Currency;
                Check(RoomProp.Interact(p) && fr.State == FunTable.Turning && fr.Pick == 0 && run.Currency == money - FunTable.Bet,
                    $"E bets {FunTable.Bet} on the card ({run.Currency - money})");
                yield return WaitFor(() => fr.State == FunTable.Choosing, 3f);
                int star = fr.DevStar, turned = fr.Turned, other = 3 - fr.Pick - fr.Turned;
                Check(turned >= 0 && turned != fr.Pick && turned != star, $"the dealer turns a blank, not the card held (turned {turned}, star {star})");
                Check(Said(p, spot) == "E " && Said(p, fr.CardSpot(other)) == "E ", $"at the card held and the other: the E key alone (「{Said(p, spot)}」, 「{Said(p, fr.CardSpot(other))}」)");
                Check(Said(p, fr.CardSpot(turned)) == null, $"the turned card is no choice (「{Said(p, fr.CardSpot(turned))}」)");
                int pieces = floor.PiecesLeft, crates = floor.CratesLeft;
                yield return Stand(p, fr.CardSpot(other));
                Check(RoomProp.Interact(p) && fr.State == FunTable.Shown && fr.Final == other, "E at the other card changes to it");
                bool won = other == star;
                Check(won == (star != 0), $"changing wins exactly when the first card was blank (first 0, star {star}, {(won ? "won" : "lost")})");
                Check(!won || floor.PiecesLeft > pieces || floor.CratesLeft > crates, $"a win lays something for the hero ({floor.PiecesLeft - pieces} pieces)");
                yield return WaitFor(() => fr.State == FunTable.Open, 5f);
                Check(Said(p, spot) == null && !RoomProp.Interact(p), $"one round a hero: no prompt after it (「{Said(p, spot)}」)");

                // a win, keeping the card: what the table gives
                fr.DevAgain();
                yield return Stand(p, spot);
                RoomProp.Interact(p);
                yield return WaitFor(() => fr.State == FunTable.Choosing, 3f);
                star = fr.DevStar;
                pieces = floor.PiecesLeft;
                yield return Stand(p, fr.CardSpot(star));
                RoomProp.Interact(p);
                Check(fr.State == FunTable.Shown && fr.Final == star, $"choosing the star's card wins ({fr.Final}, star {star})");
                var gearId = FunRooms.GearId(fr.Chapter, FunKind.Table);
                Check(floor.PiecesLeft > pieces, $"the win lays {(gearId != null ? gearId + "'s pieces" : "a general piece")} ({floor.PiecesLeft - pieces})");
                yield return WaitFor(() => fr.State == FunTable.Open, 5f);

                // walking off keeps the card held
                FunTable.LeftSeconds = .5f;
                fr.DevAgain();
                yield return Stand(p, spot);
                RoomProp.Interact(p);
                yield return WaitFor(() => fr.State == FunTable.Choosing, 3f);
                yield return Stand(p, spot + new Vector2(8f, -2f));
                yield return WaitFor(() => fr.State == FunTable.Shown, 3f);
                Check(fr.State == FunTable.Shown && fr.Final == 0, $"walking off keeps the card held ({fr.Final})");
                yield return WaitFor(() => fr.State == FunTable.Open, 5f);
            }
            finally { FunTable.LeftSeconds = left; }
        }

        // ---------------------------------------------------------------- 孟德尔锻台
        IEnumerator Mendel(LevelDirector level, FunMendel fr)
        {
            var p = level.Player;
            var bag = p.Gear;
            var run = RunState.For(p);
            var floor = level.GearFloorNow();
            var items = DesignData.Current.gear.items;
            bool Mine(GearItem it) => string.IsNullOrEmpty(it.hero) || it.hero == p.Def.id;
            var a = items.FirstOrDefault(it => FunMendel.Fits(it) && it.type == "set" && it.general && Mine(it) && !bag.IsWorn(it.id));
            var b = a == null ? null : items.FirstOrDefault(it => FunMendel.Fits(it) && it.type == "set" && it.general && Mine(it) && !bag.IsWorn(it.id) && it.slot != a.slot && it.attr != a.attr);
            var solo = items.FirstOrDefault(it => it.type == "solo" && Mine(it));
            var raised = a == null || b == null ? null : items.FirstOrDefault(it => FunMendel.Fits(it) && it.type == "set" && it.general && Mine(it) && !bag.IsWorn(it.id) && it.id != a.id && it.id != b.id);
            Check(a != null && b != null && solo != null && raised != null, $"two pieces to cross ({a?.id}, {b?.id}), a 专属 and a 圣堂 / 堕落 one that stay off ({solo?.id}, {raised?.id})");
            if (a == null || b == null || solo == null || raised == null) yield break;
            var keep = new List<GearPiece>(bag.pack);
            try
            {
                bag.pack.Clear();
                bag.pack.Add(new GearPiece { id = solo.id, q = solo.tier, slot = solo.slot, from = "检查" });
                bag.pack.Add(new GearPiece { id = raised.id, q = "holy", slot = raised.slot, from = "检查" });
                bag.pack.Add(new GearPiece { id = raised.id, q = "fallen", slot = raised.slot, from = "检查" });
                bag.pack.Add(new GearPiece { id = raised.id, q = "legend", slot = raised.slot, from = "检查" });
                bag.pack.Add(new GearPiece { id = a.id, q = "epic", slot = a.slot, from = "检查" });
                bag.pack.Add(new GearPiece { id = b.id, q = "elite", slot = b.slot, from = "检查" });
                GearBag.Version++;
                Check(level.FunForge(p, 1, 4, p.X, p.Depth) == null && level.FunForge(p, 2, 5, p.X, p.Depth) == null && level.FunForge(p, 3, 4, p.X, p.Depth) == null && bag.pack.Count == 6,
                    "an orange, 圣堂 or 堕落 piece is no parent");

                // the clamps: the next piece that fits, past the last empty again
                var clampA = fr.Spot(1); var clampB = fr.Spot(2); var furnace = fr.Spot(0);
                yield return Stand(p, clampA);
                Check(Said(p, clampA) == "E ", $"at the left clamp: the E key alone (「{Said(p, clampA)}」)");
                Check(Said(p, furnace) == null, $"at the furnace with empty clamps nothing is offered (「{Said(p, furnace)}」)");
                Check(RoomProp.Interact(p) && fr.OnClamp(0, 0) == a.id, $"E at the left clamp: the first piece that fits, not the 专属, orange, 圣堂 or 堕落 ones ({fr.OnClamp(0, 0)})");
                Check(Said(p, clampA) == "E ", $"with a piece on it: still the E key alone, the piece shows as its icon (「{Said(p, clampA)}」)");
                yield return Stand(p, furnace);
                Check(Said(p, furnace) == null && !RoomProp.Interact(p), $"one clamp: no prompt, no cross (「{Said(p, furnace)}」)");
                yield return Stand(p, clampB);
                Check(RoomProp.Interact(p) && fr.OnClamp(0, 1) == b.id, $"E at the right clamp: the other piece ({fr.OnClamp(0, 1)})");
                Check(RoomProp.Interact(p) && fr.OnClamp(0, 1) == null, "E again: none left, the clamp is empty");
                RoomProp.Interact(p);
                Check(fr.OnClamp(0, 1) == b.id, "E again: the piece again");

                // the furnace: no 经费, no cross; with it both are gone and the child lies by the bench
                yield return Stand(p, furnace);
                Check(Said(p, furnace) == "E " + PromptArt.FundsIcon + FunMendel.Cost, $"both clamps: the E key, the funds icon and {FunMendel.Cost} (「{Said(p, furnace)}」)");
                int all = run.Currency;
                run.Spend(all);
                Check(!RoomProp.Interact(p) && bag.pack.Count == 6, "without 经费 no cross");
                run.AddCurrency(all);
                int money = run.Currency, pieces = floor.PiecesLeft;
                Check(RoomProp.Interact(p), "E at the furnace crosses");
                var child = floor.Lying.LastOrDefault();
                Check(run.Currency == money - FunMendel.Cost && floor.PiecesLeft == pieces + 1 && bag.pack.Count == 4 && bag.pack[0].id == solo.id && bag.pack.TrueForAll(x => x.id != a.id && x.id != b.id),
                    $"{FunMendel.Cost} 经费, both parents gone, the child by the bench ({money - run.Currency}, {floor.PiecesLeft - pieces}, pack {bag.pack.Count})");
                Check(child != null && (child.item.slot == a.slot || child.item.slot == b.slot) && (child.q == "epic" || child.q == "elite"),
                    $"the child: a parent's slot, epic or elite ({child?.item.id} {child?.item.slot} {child?.item.attr} {child?.q})");
                Check(fr.OnClamp(0, 0) == null && fr.OnClamp(0, 1) == null, "the clamps are empty after");

                // many crosses: one parent's slot with the other's attribute, quality 1:2:1 (common × elite: elite+1, elite, common)
                var qn = new Dictionary<string, int>();
                int mixed = 0, n = 120;
                for (int i = 0; i < n; i++)
                {
                    bag.pack.Clear();
                    bag.pack.Add(new GearPiece { id = a.id, q = "common", slot = a.slot, from = "检查" });
                    bag.pack.Add(new GearPiece { id = b.id, q = "elite", slot = b.slot, from = "检查" });
                    var c = level.FunForge(p, 0, 1, fr.Spot(0).x, fr.Spot(0).y - 1f);
                    if (c == null) continue;
                    qn[c.q] = qn.TryGetValue(c.q, out int k) ? k + 1 : 1;
                    if ((c.item.slot == a.slot && c.item.attr == b.attr) || (c.item.slot == b.slot && c.item.attr == a.attr)) mixed++;
                }
                int Q(string q) => qn.TryGetValue(q, out int k) ? k : 0;
                Check(Q("epic") > n * .13f && Q("epic") < n * .37f && Q("elite") > n * .37f && Q("elite") < n * .63f && Q("common") > n * .13f && Q("common") < n * .37f,
                    $"1:2:1 over {n} crosses of white and green: purple {Q("epic")}, green {Q("elite")}, white {Q("common")}");
                Check(mixed >= n * .8f, $"{mixed} of {n} children have one parent's slot and the other's attribute");
            }
            finally
            {
                bag.pack.Clear();
                bag.pack.AddRange(keep);
                GearBag.Version++;
            }
        }

        // ---------------------------------------------------------------- D.B. 柜台
        IEnumerator Counter(LevelDirector level, FunCounter fr)
        {
            var p = level.Player;
            var bag = p.Gear;
            var floor = level.GearFloorNow();
            string gid = FunRooms.GearId(fr.Chapter, FunKind.Counter);
            // a run that met this counter before (a save played by hand): as new, then the room again
            bag.given.RemoveAll(g => g == GearFun.Key + gid || g == GearFun.Refused + gid || g == FunCounter.MetKey + gid);
            bag.SetRunNum(FunCounter.LockKey, 0f);
            GearBag.Version++;
            fr = level.DevFun(FunKind.Counter) as FunCounter;
            Dev.SetGod(false);   // HP is the price here
            try
            {
                Check(gid != null && bag.given.Contains(FunCounter.MetKey + gid), $"in the room the hero is marked as not having paid ({gid})");
                yield return Stand(p, fr.SignSpot);
                Check(Said(p, fr.SignSpot) == null && !RoomProp.Interact(p), $"the contract before paying: no prompt 「{Said(p, fr.SignSpot)}」");

                // a payment: 5% of max HP out of HP
                yield return Stand(p, fr.PaySpot);
                p.CarryHealth(p.maxHp);
                int max = p.maxHp, hp = p.Hp, cost = Mathf.Max(1, Mathf.CeilToInt(max * FunCounter.PayShare));
                Check(Said(p, fr.PaySpot) == "E " && Said(p, fr.SignSpot) == null, $"at the vial the E key alone, nothing at the contract before paying (「{Said(p, fr.PaySpot)}」, 「{Said(p, fr.SignSpot)}」)");
                Check(RoomProp.Interact(p) && fr.TierOf(0) == 1 && p.Hp == hp - cost, $"E pays {cost} HP, tier 1 ({hp - p.Hp}, tier {fr.TierOf(0)})");
                Check(!bag.given.Contains(FunCounter.MetKey + gid), "paid: no refusal to settle");

                // at 1 HP it locks max HP instead
                p.CarryHealth(1);
                float locked = bag.RunNum(FunCounter.LockKey);
                Check(Said(p, fr.PaySpot) == "E ", $"at 1 HP the vial still takes E, max HP now (「{Said(p, fr.PaySpot)}」)");
                RoomProp.Interact(p);
                yield return null; yield return null;
                Check(fr.TierOf(0) == 2 && Mathf.Abs(bag.RunNum(FunCounter.LockKey) - locked - FunCounter.PayShare) < .001f && p.maxHp < max && p.Hp >= 1,
                    $"at 1 HP: {FunCounter.PayShare:P0} of max HP locked, tier 2 (max HP {max} → {p.maxHp}, locked {bag.RunNum(FunCounter.LockKey):0.00})");

                // up to tier 5, no further
                p.CarryHealth(p.maxHp);
                for (int i = 0; i < 3; i++) RoomProp.Interact(p);
                Check(fr.TierOf(0) == FunCounter.TopTier && Said(p, fr.PaySpot) == null && !RoomProp.Interact(p), $"five tiers at most, the vial offers no more ({fr.TierOf(0)})");

                // signing at 5: the chapter's devil piece (orange when it has none); once
                yield return Stand(p, fr.SignSpot);
                string says = Said(p, fr.SignSpot);
                Check(says == "E " && fr.TierOf(0) == 5, $"at the contract: the E key alone, tier 5 on the cabinet (「{says}」, tier {fr.TierOf(0)})");
                int pieces = floor.PiecesLeft;
                Check(RoomProp.Interact(p) && floor.PiecesLeft == pieces + 1, $"E signs: one piece by the counter ({floor.PiecesLeft - pieces})");
                var got = floor.Lying.LastOrDefault();
                bool devil = DesignData.Current.gear.items.Any(it => it.room == gid && it.devil && !it.Withheld);
                Check(got != null && (devil ? got.item.devil : got.q == "legend"), $"tier 5: {(devil ? "the devil's piece" : "an orange piece")} ({got?.item.name} {got?.q})");
                Check(GearFun.Played(bag, gid) && Said(p, fr.SignSpot) == null && !RoomProp.Interact(p), "signed once, no more (no prompt)");

                // a fresh counter (a run that has not signed here): tiers 1–4 give white, green, purple, orange, never the
                // counter's own pieces; tier 4 its own piece where it has one (chapter 5: 红头文件), orange too
                var own = DesignData.Current.gear.items.Where(it => it.room == gid && !it.devil).Select(it => it.id).ToList();
                // a piece the hero wears already is not given again (GearFun): then tier 4 is the counter's orange prize
                bool ownLeft = own.Any(id => !bag.IsWorn(id));
                for (int t = 1; t <= 4; t++)
                {
                    bag.given.RemoveAll(g => g == GearFun.Key + gid);
                    var c = level.DevFun(FunKind.Counter) as FunCounter;
                    yield return Stand(p, c.PaySpot);
                    for (int i = 0; i < t; i++) { p.CarryHealth(p.maxHp); RoomProp.Interact(p); }
                    yield return Stand(p, c.SignSpot);
                    pieces = floor.PiecesLeft;
                    RoomProp.Interact(p);
                    got = floor.Lying.LastOrDefault();
                    string want = t == 1 ? "common" : t == 2 ? "elite" : t == 3 ? "epic" : "legend";
                    bool right = t == 4 && ownLeft ? got != null && own.Contains(got.item.id) && got.q == "legend"
                        : got != null && got.q == want && (t == 1 ? got.item.type == "filler" : got.item.type != "filler") && !own.Contains(got.item.id);
                    Check(floor.PiecesLeft == pieces + 1 && right, $"tier {t}: {(t == 4 && ownLeft ? "the counter's own piece, orange" : t == 4 && own.Count > 0 ? "worn already, so an orange prize" : want)} ({got?.item.name} {got?.q})");
                }

                // the lock stops at its cap
                var last = level.DevFun(FunKind.Counter) as FunCounter;
                bag.SetRunNum(FunCounter.LockKey, FunCounter.LockMax);
                GearBag.Version++;
                yield return Stand(p, last.PaySpot);
                p.CarryHealth(1);
                Check(Said(p, last.PaySpot) == null && !RoomProp.Interact(p) && last.TierOf(0) == 0, $"max HP locked up to {FunCounter.LockMax:P0} a run: 「{Said(p, last.PaySpot)}」");

                // leaving a counter without paying: refused once the hero is in another room; this room's own mark stays
                var other = DesignData.Current.gear.funRooms.Select(r => r.id).FirstOrDefault(id => id.EndsWith(".db") && id != gid && !GearFun.Played(bag, id));
                Check(other != null, $"another chapter's counter to leave ({other})");
                if (other != null)
                {
                    int refused = GearFun.Refusals(bag);
                    bag.given.Add(FunCounter.MetKey + other);
                    FunCounter.Settle(other);
                    Check(bag.given.Contains(FunCounter.MetKey + other) && GearFun.Refusals(bag) == refused, "in that counter's room its mark stays");
                    FunCounter.Settle(null);
                    Check(!bag.given.Contains(FunCounter.MetKey + other) && GearFun.Refusals(bag) == refused + 1 && GearFun.Played(bag, other),
                        $"in another room: refused ({GearFun.Refusals(bag) - refused})");
                    bag.given.Remove(GearFun.Key + other); bag.given.Remove(GearFun.Refused + other);
                }
            }
            finally
            {
                bag.SetRunNum(FunCounter.LockKey, 0f);
                GearBag.Version++;
                Dev.SetGod(true);
            }
            yield return null;
            p.CarryHealth(p.maxHp);
        }

        // ---------------------------------------------------------------- 电车难题
        IEnumerator Trolley(LevelDirector level, FunTrolley fr)
        {
            var p = level.Player;
            var run = RunState.For(p);
            var floor = level.GearFloorNow();
            string gid = FunRooms.GearId(fr.Chapter, FunKind.Trolley);
            if (gid != null && p.Gear != null) p.Gear.given.RemoveAll(g => g == GearFun.Key + gid || g == GearFun.Spared + gid);   // a run played by hand before
            // straight on gives the room's own piece (誓约戒指), or another one when the hero wears it already or it is held back for now (hold)
            bool ringWorn = gid != null && p.Gear != null && DesignData.Current.gear.items.Where(it => it.room == gid).All(it => it.hold || p.Gear.IsWorn(it.id));

            // far from the lever it waits; near, the countdown starts
            yield return Stand(p, fr.LeverSpot + new Vector2(20f, -1f));
            yield return new WaitForSeconds(.3f);
            Check(fr.Phase == FunTrolley.Waiting, $"far from the lever the trolley waits ({fr.Phase})");
            yield return Stand(p, fr.LeverSpot);
            yield return null;
            Check(fr.Phase == FunTrolley.Counting, $"near the lever the countdown starts ({fr.Phase})");
            Check(Said(p, fr.LeverSpot) == "E ", $"at the lever: the E key alone (「{Said(p, fr.LeverSpot)}」)");
            Check(RoomProp.Interact(p) && fr.Lever == FunTrolley.Branch && Said(p, fr.LeverSpot) == "E ", "E throws it to the branch");
            Check(RoomProp.Interact(p) && fr.Lever == FunTrolley.Straight, "E again: straight on");

            // left straight on: the five on the straight track run over, the piece on the branch the hero's
            fr.DevLeave();
            yield return null;
            Check(fr.Phase == FunTrolley.Running && fr.Route == FunTrolley.Straight, $"it leaves straight on ({fr.Phase}, {fr.Route})");
            Check(Said(p, fr.LeverSpot) == null && !RoomProp.Interact(p) && fr.Lever == FunTrolley.Straight, "once it left the lever stays");
            int pieces = floor.PiecesLeft, foods = floor.FoodLeft, money = run.Currency;
            fr.DevPast();
            yield return null; yield return null;
            int five = (1 << FunTrolley.ThingCount) - 1, piece = 1 << 5;
            Check(fr.Given && (fr.Crushed & five) == five && (fr.Crushed & piece) == 0, $"straight on: the five run over, the piece spared (crushed {fr.Crushed})");
            Check(floor.PiecesLeft == pieces + 1 && floor.FoodLeft == foods && run.Currency == money, $"the hero gets the piece only ({floor.PiecesLeft - pieces} pieces, {floor.FoodLeft - foods} food, {run.Currency - money} 经费)");
            var got = floor.Lying.LastOrDefault();
            if (gid != null) Check(got != null && (ringWorn ? got.item.room != gid : got.item.room == gid) && GearFun.Played(p.Gear, gid),
                ringWorn ? $"worn already or held back, so another piece ({got?.item.name})" : $"the piece is the room's own ({got?.item.name})");
            yield return WaitFor(() => fr.Phase == FunTrolley.Done, 3f);
            Check(fr.Phase == FunTrolley.Done, "the trolley is gone");

            // thrown to the branch: the piece run over, the five small things the hero's. The first trolley marked the room
            // played; cleared, so this run too goes through the room's outcome (GearFun "branch")
            if (gid != null && p.Gear != null) p.Gear.given.RemoveAll(g => g == GearFun.Key + gid || g == GearFun.Spared + gid);
            var again = level.DevFun(FunKind.Trolley) as FunTrolley;
            yield return Stand(p, again.LeverSpot);
            yield return null;
            RoomProp.Interact(p);
            again.DevLeave();
            yield return null;
            Check(again.Route == FunTrolley.Branch, $"thrown, it leaves on the branch ({again.Route})");
            pieces = floor.PiecesLeft; foods = floor.FoodLeft; money = run.Currency;
            again.DevPast();
            yield return null; yield return null;
            Check(again.Given && (again.Crushed & piece) != 0 && (again.Crushed & five) == 0, $"on the branch: the piece run over, the five spared (crushed {again.Crushed})");
            Check(floor.PiecesLeft == pieces && floor.FoodLeft == foods + FunTrolley.Plates && run.Currency == money + FunTrolley.CoinPiles * FunTrolley.Funds,
                $"the hero gets the five: +{run.Currency - money} 经费, {floor.FoodLeft - foods} plates, {floor.PiecesLeft - pieces} pieces");
            if (gid != null) Check(GearFun.Played(p.Gear, gid) && p.Gear.given.Contains(GearFun.Spared + gid),
                "the branch went through the room's outcome: played, the five spared counted (trolley:spared)");
        }
    }
}
#endif
