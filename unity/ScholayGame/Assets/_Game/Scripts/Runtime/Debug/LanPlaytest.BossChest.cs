#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario bosschest` (首领宝箱, 主创 12-29): the party wins chapter 1's boss room; the host's hero earns an orange chest,
    // the others purple ones. Each comes down with its hero's flag, then every hero's crates of rooms nobody fought, then the
    // ladder. Player 1's process is killed with everything still shut and started again: nothing comes down twice, its own is
    // still there. Each opens its own chest with F from its own machine; a hero at another's chest opens nothing. What the
    // voyage would come back to must hold the same. With -lanTestBossStory it is chapter 4 of the third journey, where a scene (3-4)
    // is told over the fallen boss: read by everyone to its end, and only then the chests, the crates and the ladder.
    //  With --shots each machine films it instead, without the drop-out.
    public sealed partial class LanPlaytest
    {
        int bossChestStage, bossChestCrates, bossChestWatchers;
        float bossChestAt, bossChestFrom;
        static bool BossStory => System.Array.IndexOf(LaunchArgs.Get(), "-lanTestBossStory") >= 0;
        float bossStoryEnd = -1f;
        bool bossChestTold, bossChestFilming, bossChestBeside;
        Vector3? bossChestGo; bool bossChestPressed;
        readonly HashSet<string> bossChestDrawn = new();
        readonly Dictionary<int, string> bossChestSaid = new();

        void HandleBossChest(int sender, string kind, string payload)
        {
            if (kind == "qa/bosschest-film" && sender == 0 && !LanSession.IsHost) BossChestFilm();
            else if (kind == "qa/bosschest-cut" && sender == 0 && !LanSession.IsHost) { WindupFilm.Current?.End(); bossChestFilming = false; bossChestWatchers = 1; }
            else if (kind == "qa/bosschest-look" && sender == 0 && !LanSession.IsHost)
            {
                LanSession.SendHost("qa/bosschest-saw", string.Join(",", bossChestDrawn.OrderBy(x => x)));
                sentProof = true;
            }
            else if (kind == "qa/bosschest-saw" && LanSession.IsHost) { bossChestSaid[sender] = payload; Debug.Log($"[LanTest] bosschest: seat {sender} draws {payload}"); }
            else if (kind == "qa/bosschest-go" && sender == 0 && !LanSession.IsHost) { bossChestGo = JsonUtility.FromJson<Vector3>(payload); bossChestPressed = false; bossChestAt = Time.realtimeSinceStartup; }
        }

        void BossChestFilm()
        {
            if (shots == null || bossChestFilming) return;
            bossChestFilming = true; bossChestFrom = Time.realtimeSinceStartup;
            // windowless, the screen is 4:3 to the camera and the HUD until it draws into a picture of the film's shape
            if (Application.isBatchMode && Camera.main) Camera.main.targetTexture = new RenderTexture(1920, 1080, 24);
            WindupFilm.Begin(System.IO.Path.Combine(shots, "seat" + ordinal), 1920, 1080);
        }

        void BossChestDraws()
        {
            LanWorld.TestSharedSprites(visualShared);
            foreach (var (sr, name) in visualShared)
                if (!string.IsNullOrEmpty(name) && sr.enabled && sr.color.a > .5f && (name.StartsWith("boss-chest-") || name.StartsWith("outing-airdrop-flag-"))) bossChestDrawn.Add(name);
        }

        /// This machine's hero walks to z: (x, depth) and presses F there.
        void BossChestWalk()
        {
            if (bossChestGo is not { } to || bossChestPressed) return;
            var at = Vector3.zero;
            if (LanSession.IsHost) { var own = LanWorld.ForSeat(LanSession.LocalSeat); at = new Vector3(own.X, own.Depth, 0f); }
            else if (!LanWorld.TryShownPlace(LanSession.LocalSeat, out at)) return;
            float dx = to.x - at.x, dd = to.y - at.y;
            if ((Mathf.Abs(dx) > .35f || Mathf.Abs(dd) > .3f) && Time.realtimeSinceStartup - bossChestAt < 9f)
            {
                LanWorld.TestInput(new Vector2(Mathf.Abs(dx) > .35f ? Mathf.Sign(dx) : 0f, Mathf.Abs(dd) > .3f ? Mathf.Sign(dd) : 0f));
                return;
            }
            bossChestPressed = true;
            Debug.Log($"[LanTest] bosschest: seat {LanSession.LocalSeat} stands at {at.x:0.0}, {at.y:0.0}, goes for {to.x:0.0}, {to.y:0.0}: F");
            LanWorld.TestInput(Vector2.zero);
            StartCoroutine(BossChestPress());
        }

        System.Collections.IEnumerator BossChestPress()
        {
            yield return new WaitForSecondsRealtime(.25f);
            LanWorld.TestInput(Vector2.zero, ride: true);   // F, as this machine sends it
            yield return new WaitForSecondsRealtime(.15f);
            LanWorld.TestInput(Vector2.zero);
        }

        void ChestSend(int seat, float x, float depth)
        {
            var at = new Vector3(x, depth, 0f);
            if (seat == LanSession.LocalSeat) { bossChestGo = at; bossChestPressed = false; bossChestAt = Time.realtimeSinceStartup; }
            else LanSession.SendSeat(seat, "qa/bosschest-go", JsonUtility.ToJson(at));
        }

        /// The host, while a scene is on: nothing may come down yet.
        void BossChestStory(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (ordinal != 0 || bossChestStage is < 1 or > 2 || !level || !level.Cleared || level.Node.kind != NodeKind.Boss) return;   // (1: the scene begins as the boss falls)
            bossChestAt = bossStoryEnd = now;
            if (level.GearFloor && level.GearFloor.CratesLeft > 0) Fail("bosschest: a chest came down in the middle of the scene");
        }

        void BossChestTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            GearField.WalkOverTakes = false;   // the real key opens them here
            BossChestWalk();
            // in the film both shoot at the boss for a while
            if (bossChestFilming && !bossChestGo.HasValue && !level.Cleared && level.Node.kind == NodeKind.Boss)
                LanWorld.TestInput(Time.realtimeSinceStartup - bossChestFrom < .9f + .5f * ordinal ? Vector2.right : Vector2.zero, fireTap: Time.realtimeSinceStartup - bossChestFrom > 1.6f && Mathf.Repeat(Time.realtimeSinceStartup, .5f) < .1f);
            else if (bossChestFilming && !bossChestGo.HasValue && level.Cleared) LanWorld.TestInput(Vector2.zero);
            BossChestDraws();
            if (ordinal == 0) BossChestHost(now, level, LanProgress.Campaign);
            else if (bossChestWatchers == 1 && WindupFilm.Current == null) { bossChestWatchers = 2; LanSession.SendHost("qa/bosschest-saw", "cut"); }
        }

        void BossChestHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;
            var field = level.GearFloor;
            var r = s.Performance;
            switch (bossChestStage)
            {
                case 0:
                    if (!level.Cleared) { LiftClear(level); return; }
                    if (!LanProgress.CanAdvance || OnLift()) return;
                    if (s.UsesMaze && !Camp.Here)
                    {
                        LevelDirector.ColoursForChecks = new[] { 3, 2, 2, 2 }; LevelDirector.BringForChecks = 1;
                        if (BossStory) { s.chapter = 4; s.StartMaze(4); }
                        if (!LanWorld.Current.TestEnterCell(s.Dealt.types.First(t => t.Value == "王").Key)) { Fail("bosschest: no way into the boss room"); return; }
                        bossChestStage = 1; return;
                    }
                    foreach (int seat in OnlineSeats()) LevelDirector.StandAtExit(LanWorld.ForSeat(seat));
                    return;
                case 1:
                    if (level.Node.kind != NodeKind.Boss) { if (now - roomAt > 20f) Fail("bosschest: not in the boss room"); return; }
                    if (shots != null && !bossChestFilming) { BossChestFilm(); LanSession.Broadcast("qa/bosschest-film", ""); bossChestAt = now; return; }
                    if (shots != null && now - bossChestAt < 6f) return;
                    if (!level.Cleared) { LiftClear(level); return; }
                    bossChestAt = now; bossChestStage = 2;
                    return;
                case 2:   // everything down, then the ladder
                    if (level.WayUpHanging && BossStory && (bossStoryEnd < 0f || !s.Seen("3-4"))) { Fail("bosschest: the ladder hangs and the scene was not told"); return; }
                    if (level.WayUpHanging && (level.SpoilsComing || field.CrateFalling)) { Fail("bosschest: the ladder came first"); return; }
                    if (!level.WayUpHanging) { if (now - bossChestAt > 45f) Fail("bosschest: no ladder"); return; }
                    for (int seat = 0; seat < count; seat++)
                        if (!field.BossChestOf(seat, out int colour, out _) || colour != (seat == 0 ? 3 : 2)) { Fail($"bosschest: seat {seat} has no chest of its own, or the wrong colour"); return; }
                    bossChestCrates = field.CratesLeft;
                    int due = Enumerable.Range(0, count).Sum(seat => 1 + Mathf.Min(3, LevelDirector.Unfought(s, seat).Count));
                    if (bossChestCrates != due || r.chests != (1 << count) - 1 || r.crates != r.chests) { Fail($"bosschest: {bossChestCrates} crates of {due}, given {r.chests}/{r.crates}"); return; }
                    string over = field.TestCratesOver();
                    if (over != null) { Fail("bosschest: " + over); return; }
                    Debug.Log($"[LanTest] bosschest: {count} chests and {bossChestCrates - count} crates down, the ladder {now - bossChestAt:0.0} s after {(BossStory ? "the scene 3-4" : "the win")}; saved: {LanProgress.TestComeBack()}");
                    bossChestSaid.Clear(); LanSession.Broadcast("qa/bosschest-look", "");
                    bossChestAt = now; bossChestStage = shots != null ? 6 : 3;
                    return;
                case 3:
                    if (bossChestSaid.Count < count - 1) { if (now - bossChestAt > 8f) Fail("bosschest: the guests do not say what they draw"); return; }
                    if (!ChestsSeen()) return;
                    if (LanProgress.TestComeBack() != $"{bossChestCrates} shut, given {r.chests}/{r.crates}") { Fail("bosschest: the voyage would come back to " + LanProgress.TestComeBack()); return; }
                    Debug.Log("[LanTest] bosschest: drop player 1 now");
                    bossChestAt = now; bossChestStage = 4;
                    return;
                case 4:
                    if (QuitOnline(1)) { if (now - bossChestAt > 30f) Fail("bosschest: player 1 did not drop"); return; }
                    Debug.Log("[LanTest] bosschest: bring player 1 back");
                    bossChestAt = now; bossChestStage = 5; bossChestTold = false;
                    return;
                case 5:
                    if (!QuitOnline(1) || !LanWorld.Available(LanWorld.ForSeat(QuitSeat(1)))) { if (now - bossChestAt > 60f) Fail("bosschest: player 1 did not come back"); bossChestTold = false; return; }
                    if (!bossChestTold) { bossChestTold = true; bossChestAt = now; return; }
                    if (now - bossChestAt < 4f) return;
                    if (field.CratesLeft != bossChestCrates) { Fail($"bosschest: {field.CratesLeft} crates after player 1 came back, {bossChestCrates} before"); return; }
                    bossChestSaid.Clear(); LanSession.Broadcast("qa/bosschest-look", "");
                    bossChestAt = now; bossChestStage = 6;
                    return;
                case 6:   // the host's hero at the first guest's chest: F does nothing (not in the film)
                    if (bossChestSaid.Count < count - 1) { if (now - bossChestAt > 8f) Fail("bosschest: the guests do not say what they draw"); return; }
                    if (!ChestsSeen()) return;
                    if (shots == null)
                    {
                        field.BossChestOf(1, out _, out var other);
                        LanWorld.ForSeat(0).Teleport(other.x, other.y, 1f);
                        ChestSend(0, other.x, other.y);
                    }
                    bossChestAt = now; bossChestStage = 7;
                    return;
                case 7:
                    if (now - bossChestAt < 1.6f) return;
                    if (field.CratesLeft != bossChestCrates) { Fail(bossChestBeside ? "bosschest: a chest opened without a key" : "bosschest: a hero opened another's chest"); return; }
                    if (shots == null && !bossChestBeside)
                    {   // beside its own chest without a key: it stays shut
                        bossChestBeside = true; bossChestAt = now;
                        for (int seat = 0; seat < count; seat++) { field.BossChestOf(seat, out _, out var there); LanWorld.ForSeat(seat).Teleport(there.x + .3f, there.y, 1f); }
                        return;
                    }
                    for (int seat = 0; seat < count; seat++)
                    {
                        field.BossChestOf(seat, out _, out var own);
                        float side = shots != null ? -1.7f : .3f;
                        if (shots == null) LanWorld.ForSeat(seat).Teleport(own.x + side, own.y, 1f);
                        ChestSend(seat, own.x + side, own.y);
                    }
                    bossChestAt = now; bossChestStage = 8;
                    return;
                case 8:
                    if (now - bossChestAt < (shots != null ? 11f : 5f)) return;
                    for (int seat = 0; seat < count; seat++)
                        if (field.BossChestOf(seat, out _, out _)) { Fail($"bosschest: seat {seat} pressed F at its own chest and it stays shut"); return; }
                    string saved = LanProgress.TestComeBack();
                    if (saved != $"{field.CratesLeft} shut, given {r.chests}/{r.crates}") { Fail($"bosschest: {field.CratesLeft} shut here, the voyage would come back to {saved}"); return; }
                    Debug.Log($"[LanTest] bosschest: every chest opened by its own hero; {field.CratesLeft} crates shut, {field.PiecesLeft} pieces lying");
                    bossChestSaid.Clear();
                    if (shots != null) { WindupFilm.Current?.End(); LanSession.Broadcast("qa/bosschest-cut", ""); }
                    else for (int seat = 1; seat < count; seat++) bossChestSaid[seat] = "";
                    bossChestStage = 9;
                    return;
                default:
                    if (WindupFilm.Current != null || bossChestSaid.Count < count - 1) return;
                    if (finishAcks.Count == count - 1) { Pass(); return; }
                    if (now < nextAdvance) return;
                    nextAdvance = now + .4f;
                    LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                    return;
            }
        }

        /// Every guest has drawn both colours and every hero's flag.
        bool ChestsSeen()
        {
            foreach (var (seat, saw) in bossChestSaid)
            {
                var need = new List<string> { "boss-chest-orange-00", "boss-chest-purple-00" };
                for (int i = 0; i < count; i++) need.Add("outing-airdrop-flag-" + LanWorld.ForSeat(i).Def.id);
                var missing = need.Where(n => !saw.Split(',').Any(x => x.StartsWith(n))).ToArray();
                if (missing.Length > 0) { Fail($"bosschest: seat {seat} did not draw {string.Join(", ", missing)}"); return false; }
            }
            return true;
        }
    }
}
#endif
