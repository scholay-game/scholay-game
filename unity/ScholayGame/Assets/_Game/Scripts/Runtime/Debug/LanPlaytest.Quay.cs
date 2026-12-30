#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario quay` (钓鱼 at chapter 3's 过场, 主创 12-20): the party is put on the quay as after the boss. Nobody fishes
    // while 食梦貘 talks; then all fish at once, each at one of the four stands and at the stone edge, two casts each. With
    // its line out player 1's process is killed (the script): its line is gone, nobody else's, its catch waits; it comes back,
    // sees the catches where the host has them, gets its own one and casts again. Then, its line out once more, it leaves by its
    // own choice from the pause page, and the host fishes on and walks out with its own line out.
    public sealed partial class LanPlaytest
    {
        int quayStage, quaySeat, quayPurse, quayLay;
        float quayAt;
        bool quayLeft;

        void HandleQuay(int sender, string kind, string payload)
        {
            HandleFun(sender, kind, payload);
            if (kind == "qa/quay-leave" && sender == 0 && payload == ordinal.ToString())
            {
                quayLeft = true;
                Debug.Log($"[LanTest] quay: leaving with the line out ({(FunPlay.Current as FunFishing)?.StanceOf(LanSession.LocalSeat)})");
                LanMenu.ClimbOutForChecks(); LanMenu.ClimbOutForChecks();
            }
            else if (kind == "qa/quay-end" && sender == 0 && !LanSession.IsHost) Pass();
        }

        void QuayTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) QuayHost(now, level, LanProgress.Campaign);
            else FunGuest(now, level);
        }

        void QuayHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;
            if (Waiting(now) || Pressing(now)) return;
            if (quayStage == 0)
            {
                if (!level.Cleared) { if (s.UsesMaze) KillAll(); return; }
                if (!LanProgress.CanAdvance) return;
                if (!s.UsesMaze)
                {
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } a) LevelDirector.StandAtExit(a);
                    return;
                }
                foreach (var m in LanProgress.Roster) m.run.AddCurrency(100);
                if (!LanWorld.Current.TestEnterInterlude(3)) { Fail("quay: could not put the party on the quay"); return; }
                quayStage = 1;
                return;
            }
            var f = level.Fun as FunFishing;
            if (!f || !f.Quay) { if (now - roomAt > 15f) Fail($"quay: no fishing in {level.Node.kind} {level.CurrentRoom}"); return; }
            int one = 1;   // the seat of player 1 (Test 1), as seated at the start
            switch (quayStage)
            {
                case 1:
                    FunFishing.DevNext.Clear();
                    for (int k = 0; k < count * 2; k++) FunFishing.DevNext.Enqueue(new FunFishing.Forced { track = "small.a" });
                    Ask("angler", "1"); quaySeat = 1; quayStage = 2;
                    return;
                case 2:
                    if (quaySeat < count) { int seat = quaySeat++; Press(seat, f.EdgeSpot, "a cast at the quay", () => f.StanceOf(seat) != FunFishing.Stance.Off); return; }
                    LanWorld.ForSeat(0).Teleport(f.EdgeSpot.x, f.EdgeSpot.y, 1f);
                    OwnAngler(1);
                    if (!RoomProp.Interact(LanWorld.ForSeat(0))) { Fail("quay: the host's own E did not cast"); return; }
                    quayStage = 3;
                    return;
                case 3:
                {
                    for (int k = 0; k < count; k++) if (f.StanceOf(k) == FunFishing.Stance.Off) { Fail($"quay: seat {k} no longer fishes (cast {f.casts[k]}, last {(FunFishing.Word)f.last[k]})"); return; }
                    for (int k = 0; k < count; k++) if (f.casts[k] < 2 || f.StanceOf(k) != FunFishing.Stance.Ready) return;
                    var xs = Enumerable.Range(0, count).Select(k => LanWorld.ForSeat(k)).OrderBy(p => p.X).ToArray();
                    for (int k = 0; k < count; k++)
                        if (k > 0 && xs[k].X - xs[k - 1].X < 1.4f || xs[k].X < 25.2f || xs[k].X > 30.2f || Mathf.Abs(xs[k].Depth - DepthBody.MaxDepth) > .05f)
                        { Fail("quay: they stand at " + string.Join(" ", xs.Select(p => $"{p.X:0.00},{p.Depth:0.00}"))); return; }
                    for (int k = 0; k < count; k++) if (!f.lying.Any(c => c.seat == k)) { Fail($"quay: seat {k} landed nothing"); return; }
                    Debug.Log($"[LanTest] quay: {count} fished side by side at {string.Join(" ", xs.Select(p => p.X.ToString("0.00")))}, {f.lying.Count} on the stones");
                    Ask("lying", Lying(f)); quayStage = 4;
                    return;
                }
                case 4: OwnAngler(-1); Ask("leave", ""); quayStage = 5; return;
                case 5:
                    for (int k = 0; k < count; k++) if (f.StanceOf(k) != FunFishing.Stance.Off || LanWorld.ForSeat(k).Fishing) return;
                    for (int k = 0; k < count * 2; k++) FunFishing.DevNext.Enqueue(new FunFishing.Forced { track = "small.a", bite = new FishBite { bite = 90f, window = .6f, nibbles = new float[0] } });
                    LanWorld.ForSeat(0).Teleport(f.EdgeSpot.x, f.EdgeSpot.y, 1f);
                    RoomProp.Interact(LanWorld.ForSeat(0));
                    Press(one, f.EdgeSpot, "a cast to drop", () => f.StanceOf(one) == FunFishing.Stance.Out);
                    quayStage = 6;
                    return;
                case 6:
                    if (f.StanceOf(0) != FunFishing.Stance.Out) { Fail("quay: the host's line is not out"); return; }
                    quayPurse = Purse(one); quayLay = f.lying.Count(c => c.seat == one); quayAt = now;
                    Debug.Log($"[LanTest] quay: drop player 1 now (its line out, {quayPurse} 经费, {quayLay} of its catches lie there)");
                    quayStage = 7;
                    return;
                case 7:
                    if (QuitOnline(1)) { if (now - quayAt > 30f) Fail("quay: player 1 did not drop"); return; }
                    if (f.StanceOf(one) != FunFishing.Stance.Off) { if (now - quayAt > 40f) Fail("quay: the dropped player's line is still out"); return; }
                    if (f.StanceOf(0) != FunFishing.Stance.Out || f.lying.Count(c => c.seat == one) != quayLay) { Fail($"quay: the drop touched the others: host {f.StanceOf(0)}, {f.lying.Count(c => c.seat == one)} catches"); return; }
                    Debug.Log("[LanTest] quay: dropped: its line is gone, its catches wait, the host fishes on");
                    Debug.Log("[LanTest] quay: bring player 1 back");
                    quayAt = now; quayStage = 8;
                    return;
                case 8:
                    if (!QuitOnline(1)) { if (now - quayAt > 60f) Fail("quay: player 1 did not come back"); roomsAskAt = now; return; }
                    if (now - roomsAskAt < 6f) return;
                    if (Purse(one) != quayPurse) { Fail($"quay: player 1 came back with {Purse(one)} 经费, not {quayPurse}"); return; }
                    Ask("lying", Lying(f)); quayStage = 9;
                    return;
                case 9:
                {
                    var c = f.lying.First(x => x.seat == one);
                    quayPurse = Purse(one) + c.funds; quayLay = c.id;
                    LanWorld.ForSeat(one).Teleport(c.x, c.depth, 1f);
                    quayAt = now; quayStage = 10;
                    return;
                }
                case 10:
                    if (f.lying.Any(x => x.id == quayLay)) { if (now - quayAt > 4f) Fail("quay: back, player 1 does not get its own fish"); return; }
                    if (Purse(one) < quayPurse) { Fail($"quay: its fish made {Purse(one)} 经费, not {quayPurse}"); return; }
                    Debug.Log("[LanTest] quay: back with its purse, sees the catches, got its own");
                    Press(one, f.EdgeSpot, "a cast after coming back", () => f.StanceOf(one) == FunFishing.Stance.Out);
                    quayStage = 11;
                    return;
                case 11:
                    Debug.Log("[LanTest] quay: player 1 casts again; now it leaves with the line out");
                    LanSession.Broadcast("qa/quay-leave", "1");
                    quayAt = now; quayStage = 12;
                    return;
                case 12:
                    if (QuitOnline(1) || f.StanceOf(one) != FunFishing.Stance.Off) { if (now - quayAt > 12f) Fail($"quay: player 1 left and is still here ({f.StanceOf(one)})"); return; }
                    if (f.StanceOf(0) != FunFishing.Stance.Out) { Fail("quay: the host's line went with it"); return; }
                    if (!LanProgress.HasLeft(one)) { Fail("quay: player 1 left by choice and is not counted as gone"); return; }
                    Debug.Log("[LanTest] quay: player 1 left; the host fishes on");
                    LanWorld.ForSeat(0).ApplyDamage(99999, new HitInfo { tick = true }, null);
                    quayAt = now; quayStage = 13;
                    return;
                case 13:
                    if (now - quayAt < 1.5f) return;
                    if (f.StanceOf(0) != FunFishing.Stance.Off) { Fail("quay: down, and still fishing"); return; }
                    LanSession.Broadcast("qa/quay-end", ""); Pass();
                    return;
            }
        }
    }
}
#endif
