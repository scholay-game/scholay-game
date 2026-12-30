#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    /// Checks of 笼中小动物 (CagedPupils, CagedPupilRoom), in two parts as FunRoomsCheck:
    /// - Run (tools/unity exec ScholayGame.CagedPupilsCheck.Run, no play mode): over 1000 runs, which rooms have a cage
    ///   (RoomsMin to RoomsMax a chapter, 战斗房 only, the same on a second look), where it stands, and what is given.
    /// - Play (DevApi ?a=pupilcheck, a solo maze run): an enemy's blow, a status tick and a hero's blow on the cage, the
    ///   flight from the enemies, nothing to say before the room is clear, the talk and its one piece, what a reload keeps,
    ///   a cage broken after the fight. Lines start [CagedPupilsCheck], then STATUS.
    public sealed class CagedPupilsCheck : MonoBehaviour
    {
        // ================================================================ data
        public static void Run()
        {
            var sb = new StringBuilder();
            int fails = 0;
            void Check(bool ok, string what) { if (!ok && ++fails <= 30) sb.AppendLine("FAIL " + what); }
            const int Runs = 1000;
            var looks = new Dictionary<string, int>();
            for (int ch = 1; ch <= 6; ch++)
            {
                var counts = new Dictionary<int, int>();
                for (uint seed = 1; seed <= Runs; seed++)
                {
                    uint s = seed * 2654435761u | 1u;
                    var rooms = new HashSet<string>(CagedPupils.Dealt(s, ch));
                    var fights = ChallengeRules.DealtCells(s, "战").TryGetValue(ch, out var f) ? f : new List<string>();
                    Check(rooms.All(fights.Contains), $"chapter {ch}, seed {s}: {string.Join(" ", rooms)} are fight rooms");
                    Check(rooms.Count >= Mathf.Min(CagedPupils.RoomsMin, fights.Count) && rooms.Count <= CagedPupils.RoomsMax, $"chapter {ch}, seed {s}: {rooms.Count} rooms");
                    CagedPupils.Dealt(s + 2, ch);
                    Check(rooms.SetEquals(CagedPupils.Dealt(s, ch)), $"chapter {ch}, seed {s}: the same on a second look");
                    counts[rooms.Count] = counts.TryGetValue(rooms.Count, out int n) ? n + 1 : 1;
                    foreach (string cell in rooms)
                    {
                        var a = CagedPupilRoom.Spot(s, ch, cell, 0); var b = CagedPupilRoom.Spot(s, ch, cell, 1);
                        float off = Mathf.Abs(a.x - LevelDirector.MidX);
                        Check(off >= 9f && off <= 12.01f && a.x > LevelDirector.PlayerMinX + 2f && a.x < LevelDirector.PlayerMaxX - 2f && a.y >= 3.4f && a.y <= 4.61f,
                            $"chapter {ch}: a cage at {a}");
                        looks[CagedPupils.CageOf(s, ch, cell, 0)] = looks.GetValueOrDefault(CagedPupils.CageOf(s, ch, cell, 0)) + 1;
                        looks[CagedPupils.Animal(s, ch, cell, 0)] = looks.GetValueOrDefault(CagedPupils.Animal(s, ch, cell, 0)) + 1;
                        Check((a.x - LevelDirector.MidX) * (b.x - LevelDirector.MidX) < 0, "two cages stand on two sides");
                    }
                }
                sb.AppendLine($"chapter {ch}: rooms with a cage a run " + string.Join(", ", counts.OrderBy(k => k.Key).Select(k => $"{k.Key}: {k.Value / 10f:0.#}%")));
            }
            sb.AppendLine("looks: " + string.Join(", ", looks.Select(k => $"{k.Key} {k.Value}")));
            float cages = CagedPupils.Cages.Sum(k => looks.GetValueOrDefault(k));
            Check(CagedPupils.Cages.All(k => Mathf.Abs(looks.GetValueOrDefault(k) / cages - 1f / 2) < .04f) &&
                CagedPupils.Animals.All(k => Mathf.Abs(looks.GetValueOrDefault(k) / cages - 1f / 3) < .04f), "both cages and all three animals come about as often");
            foreach (var hero in CharacterDef.Roster)
                for (int ch = 1; ch <= 6; ch++)
                {
                    var bag = new GearBag();
                    var q = new int[4]; var what = new HashSet<string>(); int none = 0;
                    for (uint seed = 1; seed <= Runs; seed++)
                    {
                        var g = CagedPupils.Draw(bag, hero.id, seed * 7919u | 1u, ch, 1, "2,3", 0);
                        if (g == null) { none++; continue; }
                        int k = System.Array.IndexOf(CagedPupils.Qualities, g.q), tier = System.Array.IndexOf(CagedPupils.Qualities, g.item.tier);
                        Check(k >= 0 && tier >= 0 && tier <= k, $"{g.item.id} ({g.item.tier}) given {g.q}");
                        Check(GearBag.Fits(g.item, hero.id) && g.item.type != "affix", $"{hero.id} is given {g.item.id}");
                        if (k >= 0) q[k]++;
                        what.Add(g.item.id);
                    }
                    Check(none == 0, $"{hero.id}, chapter {ch}: {none} of {Runs} gave nothing");
                    float all = CagedPupils.Common + CagedPupils.Elite + CagedPupils.Epic + CagedPupils.Legend;
                    Check(Mathf.Abs(q[0] / (float)Runs - CagedPupils.Common / all) < .06f && Mathf.Abs(q[3] / (float)Runs - CagedPupils.Legend / all) < .03f,
                        $"{hero.id}, chapter {ch}: qualities {string.Join("/", q)}");
                    sb.AppendLine($"{hero.id}, chapter {ch}: white/green/purple/orange {string.Join("/", q)}, {what.Count} different pieces");
                }
            sb.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Debug.Log("[CagedPupilsCheck]\n" + sb);
        }

        // ================================================================ play
        public static bool Running { get; private set; }
        int pass, fail;
        readonly StringBuilder fails = new();

        internal static bool Start(LevelDirector level)
        {
            if (Running || !level || !level.CampaignMode || LanSession.Active || !CampaignState.Current.UsesMaze) return false;
            var go = new GameObject("CagedPupilsCheck");
            DontDestroyOnLoad(go);
            var c = go.AddComponent<CagedPupilsCheck>();
            c.StartCoroutine(c.Play());
            return true;
        }

        void Check(bool ok, string what)
        {
            if (ok) pass++; else { fail++; fails.Append(" · ").Append(what); }
            Debug.Log($"[CagedPupilsCheck] {(ok ? "PASS" : "FAIL")} {what}");
        }

        static LevelDirector Level => FindFirstObjectByType<LevelDirector>();
        static CagedPupil Pupil => CagedPupilRoom.Current ? CagedPupilRoom.Current.pupils.Find(x => x && x.index == 0) : null;
        static Enemy Cage => Enemy.AttackTargets.Find(e => e && e.Blows is CagedPupil);

        static IEnumerator WaitFor(System.Func<bool> ready, float seconds)
        {
            float t = 0f;
            while (!ready() && t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
        }

        IEnumerator Reload(string cell, bool fresh)
        {
            var s = CampaignState.Current;
            if (fresh) { s.mazeCleared.Remove(cell); s.mazePupils.Clear(); }
            s.mazeCell = cell; s.mazeEnteredBy = -1;
            s.Save();
            var before = Level;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            yield return WaitFor(() => Level && Level != before && Level.Player && Level.Node.cell == cell, 20f);
            yield return new WaitForSecondsRealtime(3.5f);   // the ladder lets the party down
        }

        static void KillAll()
        {
            foreach (var e in Enemy.All.ToArray())
                if (e && e.Alive)
                    DamageSystem.Deal(new DamagePacket { attacker = Level.Player, owner = Level.Player, min = 99999, max = 99999, noCrit = true,
                        reaction = new HitInfo { tick = true } }, e);
        }

        IEnumerator Clear()
        {
            float t = 0f;
            while (Level && !Level.Cleared && t < 40f) { KillAll(); t += .3f; yield return new WaitForSecondsRealtime(.3f); }
        }

        /// The hero's own K beside the cage, until it breaks; how many it took.
        IEnumerator Smash(System.Action<int> swings)
        {
            var p = Level.Player;
            var cage = Cage;
            int n = 0;
            while (cage && Pupil && Pupil.state == CagedPupils.Caged && n < 12)
            {
                float x = cage.X - 1.1f;
                p.Teleport(x, cage.Depth, 1f);
                yield return null;
                if (p.Melee()) n++;
                yield return new WaitForSeconds(.7f);
            }
            swings(n);
        }

        static int Pieces(PlayerController p) => p.Gear.worn.Count + p.Gear.pack.Count;

        IEnumerator Play()
        {
            Running = true;
            bool god = Dev.God;
            Dev.SetGod(true);
            int hits = 0;
            void OnHit(HitEvent h) { if (h.target is Enemy e && e.Blows is CagedPupil) hits++; }
            CombatEvents.Hit += OnHit;
            try
            {
                var s = CampaignState.Current;
                var dealt = CagedPupils.Dealt(s.mazeSeed, s.chapter).ToList();
                dealt.Sort(ChallengeRules.CellOrder);
                Check(dealt.Count >= CagedPupils.RoomsMin, $"chapter {s.chapter} has cages in {string.Join(" ", dealt)}");
                if (dealt.Count == 0) yield break;
                string cell = dealt[0];

                yield return Reload(cell, true);
                var level = Level; var p = level.Player;
                Check(CagedPupils.CellsLeft(s).Contains(cell), "the list has the room");
                Check(Pupil && Pupil.state == CagedPupils.Caged && Pupil.HasCage && Pupil.BarsShow == Pupil.Look && Pupil.BackShows == Pupil.Look + "-back" && Pupil.Body,
                    $"a whole cage with its animal ({(Pupil ? Pupil.BarsShow : "none")})");
                if (!Pupil) yield break;
                Check(Pupil.BetweenBars, $"the animal between the far bars and the near ones ({Pupil.Look})");
                yield return WaitFor(() => level.EnemiesAlive > 0, 10f);
                var cage = Cage;
                Check(cage && !Enemy.All.Contains(cage), "the cage can be hit and is no enemy of the room");
                var foe = Enemy.All.Find(e => e && e.Alive);
                var blow = new HitInfo { damage = 500, type = HitType.Heavy, dirX = 1f, point = cage.Center };
                DamageSystem.Deal(new DamagePacket { attacker = foe, owner = foe, min = 500, max = 500, noCrit = true, reaction = blow }, cage);
                Check(Pupil.HitsLeft == CagedPupils.Hits, $"an enemy's blow does nothing ({Pupil.HitsLeft} left)");
                var tick = blow; tick.tick = true;
                DamageSystem.Deal(new DamagePacket { attacker = p, owner = p, min = 500, max = 500, noCrit = true, reaction = tick }, cage);
                Check(Pupil.HitsLeft == CagedPupils.Hits, "a status tick does nothing");
                cage.TakeHit(blow);
                Check(Pupil.HitsLeft == CagedPupils.Hits && cage.hp > 0, "a raw hit does nothing");

                // whoever stands at the cage is wholly before it or behind it
                int between = 0; string where = "";
                for (float off = -.3f; off <= .3f; off += .02f)
                {
                    p.Teleport(Pupil.x - .5f, Pupil.depth + off, 1f);
                    yield return null; yield return null;
                    int o = p.View.sortingOrder, cageAt = DepthBody.Order(Pupil.depth);
                    bool front = o - 1 > cageAt + 5, behind = o + 5 < cageAt - 3;
                    if (!front && !behind || (Mathf.Abs(off) > .015f && front != off < 0f)) { between++; where += $" {off:0.00}"; }
                }
                Check(between == 0, $"a hero at the cage is before it or behind it, never between its bars ({between}{where})");

                // the hero's own blows
                int swings = 0;
                yield return Smash(n => swings = n);
                yield return null; yield return null;
                var pupil = Pupil;
                Check(pupil.state == CagedPupils.Loose && pupil.BarsShow.StartsWith(pupil.Look + "-break-") && pupil.BackShows == "-", $"K broke it in {swings} swings ({pupil.BarsShow})");
                Check(!Cage && !Enemy.AttackTargets.Exists(e => e && e.Blows is CagedPupil), "nothing left to hit");
                Check(hits == 0, $"the blows on the cage feed no gear, no meter ({hits} hit events)");
                Check(s.PupilAt(cell, 0).state == CagedPupils.Loose, "the save knows it is loose");
                Check(pupil.seat == 0, $"the rescuer: seat {pupil.seat}");
                Check(pupil.Hint(new Vector2(pupil.x, pupil.depth), p) == null, "nothing to say during the fight");

                // the flight: enemies set on it from one side after another
                yield return WaitFor(() => level.EnemiesAlive > 0, 8f);
                float run = 0f, near = 99f, sum = 0f, t = 0f; int seen = 0;
                var last = new Vector2(pupil.x, pupil.depth);
                foreach (var e in Enemy.All) if (e && e.Alive) { e.Body.x = pupil.x + 2.2f; e.Body.depth = pupil.depth; break; }
                while (t < 8f)
                {
                    var at = new Vector2(pupil.x, pupil.depth);
                    run += (at - last).magnitude; last = at;
                    float d = 99f;
                    foreach (var e in Enemy.All) if (e && e.Living) d = Mathf.Min(d, Vector2.Distance(new Vector2(e.X, e.Depth), at));
                    if (d < 90f && t > 1f) { near = Mathf.Min(near, d); sum += d; seen++; }
                    t += Time.deltaTime;
                    yield return null;
                }
                int last1 = 1; while (GameSprites.Get($"{pupil.Look}-break-{last1 + 1}")) last1++;
                Check(pupil.BarsShow == $"{pupil.Look}-break-{last1}", $"its wreck stays ({pupil.BarsShow})");
                Check(run > 1.5f, $"it runs ({run:0.0} units in 8 s)");
                Check(seen == 0 || sum / seen > 2.5f, $"it keeps away from the enemies (nearest {near:0.0}, on average {(seen > 0 ? sum / seen : 0):0.0})");
                Check(pupil.x >= LevelDirector.PlayerMinX && pupil.x <= LevelDirector.PlayerMaxX && pupil.depth >= 0f && pupil.depth <= DepthBody.MaxDepth, $"inside the room ({pupil.x:0.0},{pupil.depth:0.0})");

                // a reload in the middle keeps it loose
                yield return Reload(cell, false);
                level = Level; p = level.Player; pupil = Pupil;
                Check(pupil && pupil.state == CagedPupils.Loose && !pupil.HasCage && !Cage, "after a reload: loose, no cage");

                yield return Clear();
                Check(level.Cleared, "the room is clear");
                yield return WaitFor(() => pupil.Open, 12f);
                Check(pupil.Open && Mathf.Abs(pupil.x - p.X) <= pupil.reachX, $"it comes to its rescuer ({Mathf.Abs(pupil.x - p.X):0.0} away)");
                // a hero who stands still gets the E wherever it was, and keeps it when the two stand on each other
                foreach (float off in new[] { -1.5f, 1.5f, -3f, 0f })
                {
                    float tx = Mathf.Clamp(pupil.x + off, LevelDirector.PlayerMinX + 1f, LevelDirector.PlayerMaxX - 1f);
                    p.Teleport(tx, pupil.depth, 1f);
                    yield return new WaitForSeconds(1.2f);
                    int without = 0;
                    for (float w = 0f; w < .8f; w += Time.deltaTime)
                    {
                        if (RoomProp.At(new Vector2(p.X, p.Depth), p, out _) != pupil) without++;
                        yield return null;
                    }
                    Check(without == 0, $"a hero {Mathf.Abs(off):0.0} away who waits has the E ({Mathf.Abs(pupil.x - p.X):0.00} apart, {without} frames without)");
                }
                var by = new Vector2(p.X, p.Depth);
                p.Teleport(pupil.x - .8f, pupil.depth, 1f);
                yield return null;
                by = new Vector2(p.X, p.Depth);
                Check(pupil.Hint(by, p) != null && RoomProp.At(by, p, out _) == pupil, "E at its side");
                int had = Pieces(p);
                CagedPupil.LastGiven = null;
                Check(RoomProp.Interact(p) && pupil.Words == CagedPupils.Line(s.chapter, 0) && Pieces(p) == had, $"E: 「{pupil.Words}」");
                yield return new WaitForSeconds(.6f);
                Check(RoomProp.Interact(p) && pupil.Words == CagedPupils.Line(s.chapter, 1), $"E again: 「{pupil.Words}」");
                var got = CagedPupil.LastGiven;
                var lies = got != null && level.GearFloor ? level.GearFloor.Where(got) : null;
                Check(got != null && Pieces(p) == had && lies != null, $"one piece, on the floor by the cage: {got?.item.name} {got?.q}");
                if (lies != null) p.Teleport(lies.Value.x, lies.Value.y, 1f);
                yield return null; yield return null;
                Check(level.GearFloor && level.GearFloor.TakeAt(p) && Pieces(p) == had + 1, "E at it: in the bag");
                Check(got != null && got.q == CagedPupils.Draw(p.Gear, p.Def.id, s.mazeSeed, s.chapter, s.playthrough, cell, 0)?.q, "its quality is the seed's");
                yield return new WaitForSeconds(.6f);
                Check(!RoomProp.Interact(p) && Pieces(p) == had + 1, "only once");
                Check(!CagedPupils.CellsLeft(s).Contains(cell), "the list lets the room go");
                yield return new WaitForSeconds(5f);
                Check(!pupil.Body, "it ran off");
                yield return Reload(cell, false);
                Check(!Pupil && !Cage, "gone on the next visit");

                // left whole in the fight: broken in the quiet room, it talks at once
                s.mazePupils.Clear();
                if (!s.mazeCleared.Contains(cell)) s.mazeCleared.Add(cell);   // as after walking out of it
                yield return Reload(cell, false);
                level = Level; p = level.Player; pupil = Pupil;
                Check(level.Cleared && pupil && pupil.HasCage, "a cage left whole is still there in the cleared room");
                if (!pupil) yield break;
                yield return Smash(n => swings = n);
                Check(pupil.state == CagedPupils.Loose, $"broken after the fight ({swings} swings)");
                yield return WaitFor(() => pupil.Open, 3f);
                yield return new WaitForSeconds(1f);   // the hero's swing ends
                p.Teleport(pupil.x - .8f, pupil.depth, 1f);
                yield return null;
                had = Pieces(p);
                RoomProp.Interact(p);
                yield return new WaitForSeconds(.6f);
                RoomProp.Interact(p);
                var gift = CagedPupil.LastGiven;
                var giftAt = gift != null && level.GearFloor ? level.GearFloor.Where(gift) : null;
                if (giftAt != null) { p.Teleport(giftAt.Value.x, giftAt.Value.y, 1f); yield return null; yield return null; level.GearFloor.TakeAt(p); }
                Check(Pieces(p) == had + 1, "and gives its piece (on the floor, E takes it)");
            }
            finally
            {
                CombatEvents.Hit -= OnHit;
                Dev.SetGod(god);
                Running = false;
                Debug.Log($"[CagedPupilsCheck] STATUS {(fail == 0 && pass > 0 ? "OK" : "FAILED")}: {pass} passed, {fail} failed{fails}");
                Destroy(gameObject);
            }
        }
    }
}
#endif
