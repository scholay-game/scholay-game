#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario gearmaze`: the pieces on the maze and the sets' rules in co-op, worn by seat 1. In chapter 1's cleared entry room:
    //   show    three pieces of 超频: seat 1's own page counts its points and its set as the host does
    //   cheque  空白支票: seat 1 writes a change, the host notes it and keeps the cheque spent
    //   light   架挡 loaded by a caught blow: the full charge's light waits on seat 1's hero on every machine; a tap of J then leaves
    //           fully charged and the light goes
    public sealed partial class LanPlaytest
    {
        int gmStage;
        float gmAt;
        int gmShots;
        string gmStep, gmWant;
        bool gmDone;
        readonly HashSet<int> gmAcks = new();

        void HandleGearMaze(int sender, string kind, string payload)
        {
            if (kind == "qa/gm-ok" && LanSession.IsHost) { gmAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: gearmaze {payload}"); }
            else if (kind == "qa/gm" && sender == 0 && !LanSession.IsHost)
            {
                int i = payload.IndexOf('|');
                gmStep = payload.Substring(0, i); gmWant = payload.Substring(i + 1);
                gmDone = false; gmAt = Time.unscaledTime;
            }
        }

        void GearMazeTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) GearMazeHost(now, level, LanProgress.Campaign);
            else GearMazeGuest(now, level);
        }

        void GmAsk(string step, string want, float now)
        {
            gmAcks.Clear();
            LanSession.Broadcast("qa/gm", step + "|" + want);
            gmAt = now; gmStage++;
        }

        void GmNext(float now, string said) { Debug.Log("[LanTest] gearmaze: " + said); gmStage++; gmAt = now; }

        void GearMazeHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;
            if (!s.UsesMaze)
            {
                if (!level.Cleared || !LanProgress.CanAdvance) return;
                foreach (int seat in OnlineSeats()) { var a = LanWorld.ForSeat(seat); if (a.IsAlive) LevelDirector.StandAtExit(a); }
                return;
            }
            if (!level.Cleared)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                            min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                gmAt = now;
                return;
            }
            var hero = LanWorld.ForSeat(1);
            if (!hero) return;
            void Put(params string[] ids)
            {
                hero.Gear.Clear();
                foreach (var id in ids) hero.Gear.Add(DesignData.Current.Item(id), hero.Def.id, "检查");
                hero.TickGearNow();
                LanProgress.GearChanged();
            }
            string[] Set(int set, int n) => DesignData.Current.gear.items.Where(i => i.type == "set" && i.chapter == set).Take(n).Select(i => i.id).ToArray();
            void Forget() { s.Layout.pending = ""; s.Layout.pendingCell = ""; }
            bool Late(string what) { if (now - gmAt > 14f) { Fail(what); return true; } return false; }
            switch (gmStage)
            {
                case 0:
                {
                    if (now - gmAt < 2f) return;
                    Forget();
                    Put(Set(4, 3));
                    if (!hero.Gear.Rules().Contains(4)) { Fail("three pieces of set 4 did not light 超频"); return; }
                    GmAsk("show", $"{hero.GearAttributes.t:0}", now);
                    return;
                }
                case 1:
                    if (gmAcks.Count > 0) { Forget(); Put(GearMaze.Cheque); GmAsk("cheque", "", now); }
                    else Late("seat 1's page did not answer");
                    return;
                case 2:
                    // written in the cleared room, so its door opens at once: the cheque is spent and the room has one more door
                    if (hero.Gear.RunNum("devil.5.chapter") >= s.chapter && s.Layout.lastKind == MazeShifts.Open && s.Layout.lastOpened.Count == 1)
                    {
                        GmNext(now, $"seat 1's cheque opened {s.Layout.lastOpened[0]}, spent in chapter {hero.Gear.RunNum("devil.5.chapter")}");
                        Forget();
                        Put(Set(5, 3));
                    }
                    else Late("seat 1's cheque did not arrive");
                    return;
                case 3:
                {
                    if (now - gmAt < .5f) return;
                    var brace = hero.GearFxOf<BraceRuleFx>();
                    if (brace == null) { Fail("three pieces of set 5 did not light 架挡"); return; }
                    if (brace.Loaded) { Fail("架挡 is loaded before a blow was caught"); return; }
                    brace.Caught(true);
                    GmAsk("light", "on", now);
                    return;
                }
                case 4:
                    if (gmAcks.Count < count - 1) { Late("not every guest drew 架挡's light"); return; }
                    gmShots = hero.ShotsFired;
                    hero.QueueRangedEdge(true); hero.QueueRangedEdge(false);
                    GmNext(now, "every guest drew 架挡's light; seat 1 taps J");
                    return;
                case 5:
                    if (hero.BracedShots == 0 || hero.ShotsFired == gmShots) { Late("the loaded shot did not leave"); return; }
                    if (hero.BraceLoaded || hero.LastRangedPower <= 1f) { Fail($"the loaded shot left at power {hero.LastRangedPower:0.00}, still loaded {hero.BraceLoaded}"); return; }
                    GmAsk("light", "off", now);
                    return;
                case 6:
                    if (gmAcks.Count < count - 1) { Late("架挡's light stayed on a guest's screen after the shot"); return; }
                    GmNext(now, $"one tap left fully charged (power {hero.LastRangedPower:0.00}) and the light went out on every machine");
                    GmAsk("end", "", now);
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        /// Seat 1 raises the scope in the party's cleared room and writes the cheque with the key drawn beside it, as a player
        /// would. The room may be voted for as well (J): the cheque must not cast that vote.
        System.Collections.IEnumerator GmCheque(MazeMiniMap map)
        {
            using var devices = new TestDevices("gearmaze");
            if (!map.Full) map.Toggle();
            for (float t = 0; t < 3f && !MazeMiniMap.Steering; t += Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(.3f);
            var keys = map.KeysShown;
            Debug.Log($"[LanTest] gearmaze: seat 1's raised scope picks a room: {MazeMiniMap.Steering}, keys beside it: {string.Join(" ", keys)}");
            int at = keys.IndexOf("@" + GearMaze.Cheque);
            if (!MazeMiniMap.Steering || at < 0) { Fail("cheque: 空白支票 is not on offer on the raised scope"); yield break; }
            if (!System.Enum.TryParse<UnityEngine.InputSystem.Key>(keys[at + 1], out var key) || keys.FindAll(k => k == keys[at + 1]).Count != 1)
            { Fail("cheque: no key of its own beside 空白支票"); yield break; }
            yield return Press(devices, key);
            yield return new WaitForSecondsRealtime(.3f);
            if (LanWorld.ScopeVote != null) { Fail("cheque: its key cast a vote for " + LanWorld.ScopeVote); yield break; }
            Debug.Log($"[LanTest] gearmaze: seat 1 wrote the cheque with {key}, no vote cast");
            if (map.Full) map.Toggle();
        }

        void GearMazeGuest(float now, LevelDirector level)
        {
            if (!LanWorld.Current || gmStep == null || gmDone) return;
            bool mine = LanSession.LocalSeat == 1;
            var s = CampaignState.Current;
            var map = MazeMiniMap.Shown;
            string why = null, ok = null;
            switch (gmStep)
            {
                case "show":
                {
                    if (!mine) { gmDone = true; return; }
                    var mineBag = LanProgress.LocalMember?.gear;
                    string points = mineBag == null ? "no bag" : mineBag.Attrs().t.ToString("0");
                    int lit = mineBag != null && mineBag.RuleTiers().TryGetValue(4, out int t4) ? t4 : 0;
                    if (points != gmWant) why = $"技艺 {points} here, {gmWant} on the host";
                    else if (lit != 2) why = $"超频 at tier {lit} here";
                    else ok = $"show: 技艺 {points}, 超频 3/5";
                    break;
                }
                case "cheque":
                    if (!mine) { gmDone = true; return; }
                    if (!GearMaze.CanWrite(s) || !map || !level.Cleared) why = "no cheque to write here";
                    else { gmDone = true; StartCoroutine(GmCheque(map)); }
                    break;
                case "light":
                {
                    LanWorld.TestInput(Vector2.zero);
                    bool drawn = FindObjectsByType<ChargeFeedback>(FindObjectsSortMode.None).Any(c => c.Waiting);
                    if (drawn == (gmWant == "on")) ok = $"light {gmWant}: drawn {drawn}"; else why = $"the light is {(drawn ? "still drawn" : "not drawn")}";
                    break;
                }
                case "end":
                    LanWorld.TestInput(Vector2.zero);
                    gmDone = true;
                    if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
                    return;
            }
            if (ok != null) { gmDone = true; LanSession.SendHost("qa/gm-ok", ok); }
            else if (why != null && now - gmAt > 10f) { gmDone = true; Fail($"{gmStep}: {why}"); }
        }
    }
}
#endif
