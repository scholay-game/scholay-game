#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario quit` (中途退出和续玩, 主创 12-20), in two runs of the same co-op save.
    // First run: in a fight the last player leaves from its own pause page (three and four players): its run is lost, it may
    // not come back in, and the enemies standing there go down to the smaller party's numbers with their health as full as it
    // was. Then the script kills player 1's process: for 20 s nothing changes, then the fight gets easier; player 1 comes back
    // and the fight stays as it is, its purse and gear kept; the next room counts it again. There, in the middle of the boss,
    // player 1 leaves by its own choice, and the host closes the room.
    // Second run (-lanTestPhase 2): the host opens the save again: the boss room from its start, the boss whole, for as many as
    // are there; player 1 is refused until the party has fallen and stands in camp.
    public sealed partial class LanPlaytest
    {
        int quitStage;
        float quitAt, quitOffline;
        bool quitLeft, quitRefused, quitClosing, quitOver;
        string quitSaid = "";
        readonly Dictionary<Enemy, (int max, int hp, int poiseMax, int poise)> quitFoes = new();
        int quitParty;

        static bool QuitSecondRun => Arg("-lanTestPhase") == "2";
        /// Second run: the players who never left are there from the start.
        int QuitExpected => QuitSecondRun ? (count == 4 ? 2 : 1) : count;

        void HandleQuit(int sender, string kind, string payload)
        {
            if (kind == "qa/quit-leave" && sender == 0 && payload == ordinal.ToString())
            {
                quitLeft = true; quitAt = Time.realtimeSinceStartup;
                LanMenu.ClimbOutForChecks();
            }
            else if (kind == "qa/quit-close" && sender == 0 && !LanSession.IsHost) quitClosing = true;
            else if (kind == "qa/quit-end" && sender == 0 && !LanSession.IsHost) Pass();
            else if (kind == "qa/quit-boss" && LanSession.IsHost) quitSaid = payload;
        }

        static int QuitSeat(int player) => LanSession.Slots.FirstOrDefault(s => s.name == "Test " + player)?.seat ?? -1;
        static bool QuitOnline(int player) => LanSession.Slots.Any(s => s.name == "Test " + player && s.online);

        /// Not in a game: the one who left tries to come back in and must be refused; the others' game was closed by the host.
        /// True = handled here.
        bool QuitLobby(float now)
        {
            if (quitClosing) { Debug.Log("[LanTest] quit: the host closed the room: " + LanSession.Status); Pass(); return true; }
            bool mustWait = quitLeft || QuitSecondRun && ordinal == 1;
            if (!mustWait) return false;
            if (LanSession.Connecting || LanSession.Active || now < nextLobby) return true;
            if ((LanSession.Status ?? "").Contains("这一局已退出"))
            {
                if (!quitRefused) Debug.Log("[LanTest] quit: refused: " + LanSession.Status);
                quitRefused = true;
                if (!QuitSecondRun) { Pass(); return true; }
            }
            else if (quitRefused && quitClosing) { Pass(); return true; }
            nextLobby = now + 1.5f;
            LanSession.Join(address, "Test " + ordinal, port);
            return true;
        }

        void QuitNote()
        {
            quitFoes.Clear();
            foreach (var e in Enemy.All) if (e && e.Alive) quitFoes[e] = (e.maxHp, e.hp, e.poiseMax, e.Poise);
            quitParty = LanWorld.Current.PartySize;
        }

        /// Null when every enemy noted lives on with the meters of a party of `players`, as full as they were.
        string QuitWrong(int players)
        {
            if (LanWorld.Current.PartySize != players) return $"the room counts {LanWorld.Current.PartySize}, not {players}";
            foreach (var (e, was) in quitFoes)
            {
                if (!e || !e.Alive) return "an enemy died of it";
                int max = Mathf.RoundToInt(was.max * CoopScaling.Health(e.coopTier, players) / CoopScaling.Health(e.coopTier, quitParty));
                if (Mathf.Abs(e.maxHp - max) > 1) return $"{e.clipPrefix} has {e.maxHp} health, not {max} (it had {was.max} for {quitParty})";
                if (Mathf.Abs(e.hp / (float)e.maxHp - was.hp / (float)was.max) > .01f) return $"{e.clipPrefix} is at {e.hp}/{e.maxHp}, it was at {was.hp}/{was.max}";
                if (!e.isBoss) continue;
                int poise = Mathf.RoundToInt(was.poiseMax * CoopScaling.BossPoise(players) / CoopScaling.BossPoise(quitParty));
                if (Mathf.Abs(e.poiseMax - poise) > 1) return $"the boss has {e.poiseMax} poise, not {poise}";
            }
            return null;
        }
        string QuitFoes() => string.Join(", ", Enemy.All.Where(e => e && e.Alive).Select(e => $"{e.hp}/{e.maxHp}"));

        static string QuitCarried(int seat)
        {
            var m = LanProgress.Roster.First(x => x.seat == seat); m.Capture();
            return $"{m.currency} 经费, {(m.gear == null ? 0 : m.gear.worn.Count + m.gear.pack.Count)} pieces";
        }

        void QuitTick(float now)
        {
            if (ordinal != 0)
            {
                if (QuitSecondRun && ordinal == 1 && !quitOver)
                {
                    quitOver = true;
                    if (!quitRefused) { Fail("quit: let in without being refused first"); return; }
                    if (!Camp.Here) { Fail("quit: back in, but not at camp"); return; }
                    Debug.Log("[LanTest] quit: let in again, at camp");
                }
                string boss = LanWorld.ReplicaBoss(out _, out int hp, out int maxHp, out _, out _, out _, out _) ? $"{hp}/{maxHp}" : null;
                if (boss != null && now > nextAdvance) { nextAdvance = now + .3f; LanSession.SendHost("qa/quit-boss", boss); }
                return;
            }
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level || now - roomAt < 1.5f) return;
            if (QuitSecondRun) QuitReopened(now, level, LanProgress.Campaign);
            else QuitHost(now, level, LanProgress.Campaign);
        }

        bool QuitTo(CampaignState s, string code)
        {
            string cell = s.Dealt.types.First(t => t.Value == code && t.Key != s.MazeCell).Key;
            if (LanWorld.Current.TestEnterCell(cell)) return true;
            Fail($"quit: could not put the party in {cell} ({code})"); return false;
        }

        void QuitHost(float now, LevelDirector level, CampaignState s)
        {
            string wrong;
            switch (quitStage)
            {
                case 0:   // out of camp, the entry, then a fight
                    if (!level.Cleared) { LiftClear(level); return; }
                    if (!LanProgress.CanAdvance) return;
                    if (s.UsesMaze && !Camp.Here)
                    {
                        Dev.SetGod(true);
                        foreach (var m in LanProgress.Roster)
                        {
                            m.run.AddCurrency(30);
                            LanProgress.GearForSeat(m.seat).Add(DesignData.Current.gear.items.First(i => string.IsNullOrEmpty(i.hero)), CharacterDef.Roster[m.character].id, "");
                        }
                        if (QuitTo(s, "战")) quitStage = 1;
                        return;
                    }
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } a) LevelDirector.StandAtExit(a);
                    return;
                case 1:
                    if (level.Node.kind != NodeKind.Normal || level.EnemiesAlive == 0) { if (now - roomAt > 15f) Fail("quit: no fight in " + level.Node.kind); return; }
                    if (LanWorld.Current.PartySize != count) { Fail($"quit: the fight counts {LanWorld.Current.PartySize} of {count}"); return; }
                    Enemy.AiPaused = true;
                    int k = 0;
                    foreach (var e in Enemy.All) if (e && e.Alive) e.hp = Mathf.Max(1, Mathf.RoundToInt(e.maxHp * (k++ % 3 == 0 ? .01f : k % 3 == 1 ? .45f : 1f)));
                    Debug.Log($"[LanTest] quit: {count} in a fight with {QuitFoes()}; each carries {QuitCarried(0)}");
                    QuitNote();
                    if (count == 2) { quitStage = 3; return; }
                    LanSession.Broadcast("qa/quit-leave", (count - 1).ToString());
                    quitStage = 2; quitAt = now;
                    return;
                case 2:   // the last player leaves by its own choice
                    if (QuitOnline(count - 1)) { if (now - quitAt > 10f) Fail("quit: the player that left is still here"); return; }
                    if (quitOffline == 0f) { quitOffline = now; return; }
                    if (now - quitOffline < .5f) return;
                    wrong = QuitWrong(count - 1);
                    if (wrong != null) { Fail("quit: someone left: " + wrong); return; }
                    if (!LanProgress.HasLeft(QuitSeat(count - 1)) || QuitCarried(QuitSeat(count - 1)) != "0 经费, 0 pieces")
                    { Fail("quit: whoever left still carries " + QuitCarried(QuitSeat(count - 1))); return; }
                    if (QuitCarried(0) == "0 经费, 0 pieces") { Fail("quit: the host lost its run too"); return; }
                    Debug.Log($"[LanTest] quit: player {count - 1} left and carries nothing; {count - 1} fight on at once with {QuitFoes()}");
                    QuitNote();
                    quitStage = 3; quitAt = now + 2f;
                    return;
                case 3:   // player 1's connection drops
                    if (now < quitAt) return;
                    Debug.Log("[LanTest] quit: drop player 1 now");
                    quitOffline = 0f; quitAt = now; quitStage = 4;
                    return;
                case 4:
                    if (quitOffline == 0f) { if (!QuitOnline(1)) quitOffline = now; else if (now - quitAt > 30f) Fail("quit: player 1 did not drop"); return; }
                    float gone = now - quitOffline;
                    if (LanWorld.Current.PartySize == quitParty)
                    {
                        if (gone > LanWorld.DropGrace + 1.5f) Fail($"quit: {gone:0} s without player 1 and the fight is still for {quitParty}");
                        else if ((wrong = QuitWrong(quitParty)) != null) Fail("quit: changed before its time: " + wrong);
                        return;
                    }
                    if (gone < LanWorld.DropGrace - 1.5f) { Fail($"quit: easier after only {gone:0.0} s"); return; }
                    if ((wrong = QuitWrong(quitParty - 1)) != null) { Fail("quit: dropped: " + wrong); return; }
                    if (LanProgress.HasLeft(QuitSeat(1)) || QuitCarried(QuitSeat(1)) != QuitCarried(0)) { Fail("quit: a dropped player lost its run: " + QuitCarried(QuitSeat(1))); return; }
                    Debug.Log($"[LanTest] quit: {gone:0.0} s after the drop the fight is for {quitParty - 1}: {QuitFoes()}");
                    Debug.Log("[LanTest] quit: bring player 1 back");
                    QuitNote(); quitAt = now; quitStage = 5;
                    return;
                case 5:
                    if (!QuitOnline(1)) { if (now - quitAt > 60f) Fail("quit: player 1 did not come back"); quitOffline = now; return; }
                    if (now - quitOffline < 4f) return;
                    if ((wrong = QuitWrong(quitParty)) != null) { Fail("quit: player 1 is back: " + wrong); return; }
                    if (QuitCarried(QuitSeat(1)) != QuitCarried(0)) { Fail("quit: player 1 came back with " + QuitCarried(QuitSeat(1))); return; }
                    Debug.Log($"[LanTest] quit: player 1 is back with {QuitCarried(QuitSeat(1))}; the fight stays for {quitParty}");
                    Enemy.AiPaused = false;
                    quitStage = 6;
                    return;
                case 6:
                    if (!level.Cleared) { LiftClear(level); return; }
                    if (!LanProgress.CanAdvance) return;
                    if (QuitTo(s, "王")) quitStage = 7;
                    return;
                case 7:   // the boss, counted for whoever is here now
                    var lord = Enemy.All.FirstOrDefault(e => e && e.Alive && e.isBoss);
                    if (level.Node.kind != NodeKind.Boss || !lord) { if (now - roomAt > 20f) Fail("quit: no boss in " + level.Node.kind); return; }
                    int here = LanSession.Slots.Count(x => x.online);
                    if (LanWorld.Current.PartySize != here || here != (count == 2 ? 2 : count - 1)) { Fail($"quit: the boss counts {LanWorld.Current.PartySize}, {here} are here"); return; }
                    Enemy.AiPaused = true;
                    lord.hp = Mathf.RoundToInt(lord.maxHp * .4f);
                    Debug.Log($"[LanTest] quit: the boss for {here}: {lord.hp}/{lord.maxHp}, poise {lord.Poise}/{lord.poiseMax}");
                    QuitNote();
                    LanSession.Broadcast("qa/quit-leave", "1");
                    quitOffline = 0f; quitAt = now; quitStage = 8;
                    return;
                case 8:
                    if (QuitOnline(1)) { if (now - quitAt > 10f) Fail("quit: player 1 pressed the way out and is still here"); return; }
                    if (quitOffline == 0f) { quitOffline = now; return; }
                    if (now - quitOffline < 1.5f) return;
                    if ((wrong = QuitWrong(quitParty - 1)) != null) { Fail("quit: left the boss: " + wrong); return; }
                    lord = Enemy.All.First(e => e && e.Alive && e.isBoss);
                    if (count == 4 && quitSaid != $"{lord.hp}/{lord.maxHp}") { if (now - quitOffline > 5f) Fail($"quit: the guest shows the boss at {quitSaid}, it is {lord.hp}/{lord.maxHp}"); return; }
                    Debug.Log($"[LanTest] quit: player 1 left; the boss for {quitParty - 1}: {lord.hp}/{lord.maxHp}, poise {lord.Poise}/{lord.poiseMax}" +
                        (count == 4 ? ", the same on the guest's bar" : ""));
                    LanProgress.Roster.First(m => m.seat == 0).run.AddCurrency(500);   // picked up in the room: it does not count
                    LanSession.Broadcast("qa/quit-close", "");
                    quitClosing = true; quitAt = now + 1f; quitStage = 9;
                    return;
                case 9:   // the host closes the room (the second press does not wait for the ladder)
                    if (now < quitAt) return;
                    Enemy.AiPaused = false;
                    quitStage = 10;
                    LanMenu.ClimbOutForChecks(); LanMenu.ClimbOutForChecks();
                    return;
            }
        }

        void QuitReopened(float now, LevelDirector level, CampaignState s)
        {
            switch (quitStage)
            {
                case 0:
                    var lord = Enemy.All.FirstOrDefault(e => e && e.Alive && e.isBoss);
                    if (level.Node.kind != NodeKind.Boss || rooms != 1) { Fail($"quit: reopened in {level.Node.kind}, room {rooms}"); return; }
                    if (!lord) { if (now - roomAt > 20f) Fail("quit: reopened without the boss"); return; }
                    if (lord.hp != lord.maxHp || LanWorld.Current.PartySize != QuitExpected) { Fail($"quit: the boss at {lord.hp}/{lord.maxHp} for {LanWorld.Current.PartySize}"); return; }
                    var mine = LanProgress.Roster.First(m => m.seat == 0); mine.Capture();
                    if (mine.currency < 30 || mine.currency >= 500 || QuitCarried(QuitSeatSaved(1)) != "0 经费, 0 pieces" || !LanProgress.HasLeft(QuitSeatSaved(1)))
                    { Fail($"quit: reopened with {QuitCarried(0)}, and {QuitCarried(QuitSeatSaved(1))} for the one who left"); return; }
                    Debug.Log($"[LanTest] quit: reopened at the boss for {QuitExpected}, whole ({lord.hp}/{lord.maxHp}); the host carries {QuitCarried(0)} as at the door, player 1 {QuitCarried(QuitSeatSaved(1))}");
                    Enemy.AiPaused = true;
                    quitAt = now + 8f; quitStage = 1;
                    return;
                case 1:   // player 1 knocks meanwhile; then the party falls
                    if (QuitOnline(1)) { Fail("quit: player 1 was let into the run it had left"); return; }
                    if (now < quitAt) return;
                    Dev.SetGod(false);
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } a) a.ApplyDamage(99999, new HitInfo { tick = true }, null);
                    quitStage = 2; quitAt = now;
                    return;
                case 2:
                    if (!Camp.Here) { if (now - quitAt > 25f) Fail("quit: the party fell and is not at camp"); return; }
                    if (!QuitOnline(1)) { if (now - quitAt > 50f) Fail("quit: player 1 does not get in at camp"); return; }
                    if (LanProgress.HasLeft(QuitSeat(1))) { Fail("quit: player 1 is in and still counted as gone"); return; }
                    Debug.Log("[LanTest] quit: the party fell; at camp player 1 is back in");
                    Enemy.AiPaused = false;
                    quitStage = 3; quitAt = now + 3f;
                    return;
                case 3:
                    if (now < quitAt) return;
                    LanSession.Broadcast("qa/quit-end", ""); Pass();
                    return;
            }
        }
        static int QuitSeatSaved(int player) => LanProgress.Roster.First(m => m.name == "Test " + player).seat;
    }
}
#endif
