using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    /// 中途退出和续玩, one player: each time the game is left from the 游戏菜单 page, everything in memory is dropped (as if the
    /// game had been closed or killed) and 单人游戏 › 继续游戏 reads the file again.
    public partial class SoloSaveProbe
    {
        LevelDirector room;
        int Exceptions;
        void CountExceptions(string text, string trace, LogType type)
        {
            if (type != LogType.Exception) return;
            if (++Exceptions <= 8) log.AppendLine("  " + text + " | " + trace.Split('\n')[0]);
        }

        static void ForgetMemory()
        {
            typeof(CampaignState).GetField("current", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null);
            RunData.NewRun();
        }

        IEnumerator Until(System.Func<bool> ok, string what, float seconds = 30)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!ok() && Time.realtimeSinceStartup < until) yield return null;
            if (!ok()) Check(false, $"in time: {what} (scene {SceneManager.GetActiveScene().name}, room {room && room.Player}, story {room && room.Story}, " +
                $"showing {room && room.Story && room.Story.Showing} {(room && room.Story ? room.Story.CurrentKey : "")}, cleared {room && room.Cleared}, time {Time.timeScale})");
        }

        IEnumerator InRoom(string what)
        {
            yield return Until(() => SceneManager.GetActiveScene().name == LanMenu.GameScene &&
                (room = FindFirstObjectByType<LevelDirector>()) && room.Player && room.Story != null, what);
            for (int i = 0; i < 20; i++) yield return null;
            menu = FindFirstObjectByType<LanMenu>();
        }

        /// Out by the pause page (the second press skips the ladder), then back by the save page.
        IEnumerator LeaveAndComeBack(string what, bool atOnce = false)
        {
            yield return new WaitForSecondsRealtime(3f);   // no scene change while delayed Destroys of the kills wait
            LanMenu.ClimbOutForChecks(); yield return null; LanMenu.ClimbOutForChecks();
            yield return Until(() => SceneManager.GetActiveScene().name != LanMenu.GameScene && (menu = FindFirstObjectByType<LanMenu>()) && Page == "Home", "the lobby after " + what);
            if (atOnce) Check(LoadingScreen.Showing, "the loading screen is still up");
            else yield return new WaitForSecondsRealtime(.5f);
            ForgetMemory();
            yield return Press("单人游戏");
            Check(Page == "SoloSave", what + ": the unfinished run waits");
            yield return Press("继续游戏");
            yield return InRoom(what);
        }

        static string Bag() { var g = CampaignState.Current.RunGear; return g == null ? "-" : JsonUtility.ToJson(g); }
        static string Carried() => $"{RunData.Current.Currency} 经费, gear {Bag().GetHashCode():x}, pack {CampaignState.Current.RunGear?.pack.Count}, hp {CampaignState.Current.runHp}";

        /// What the gear gives the hero in this room.
        string Dressed() => $"{room.Player.GearAttributes.i:0}/{room.Player.GearAttributes.t:0}/{room.Player.GearAttributes.p:0}, max HP {room.Player.maxHp}";

        IEnumerator ClearFight()
        {
            float until = Time.realtimeSinceStartup + 40;
            while (!room.Cleared && Time.realtimeSinceStartup < until)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = room.Player, owner = room.Player, min = 99999, max = 99999,
                            noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                yield return new WaitForSecondsRealtime(.2f);
            }
            Check(room.Cleared, "the room is won");
            yield return null;
        }

        static void StandIn(string cell)
        {
            var s = CampaignState.Current;
            s.ForgetRoomStart();
            s.mazeCell = cell; s.mazeEnteredBy = -1; s.CurrentNode(); s.Save();
        }

        IEnumerator ResumeChecks()
        {
            StoryStage.AutoAdvanceSeconds = .05f;
            Dev.SetGod(true);
            Application.logMessageReceived += CountExceptions;

            // a save from before: no roomStart, no wallet
            var s = CampaignState.Current;
            s.soloCharacter = 1;
            CampaignState.JumpTo(1);
            s.seenBeats.Clear();
            string old = File.ReadAllText(CampaignState.SavePath);
            old = System.Text.RegularExpressions.Regex.Replace(old, "\"(roomStart|roomWon)\":\\s*(\"\"|false),?\\s*", "");
            old = System.Text.RegularExpressions.Regex.Replace(old, "\"wallet\":\\s*\\{[^}]*\\},?\\s*", "");
            old = System.Text.RegularExpressions.Regex.Replace(old, ",(\\s*\\})", "$1");
            Check(!old.Contains("roomStart") && !old.Contains("wallet"), "the test's old save has none of the new fields");
            File.WriteAllText(CampaignState.SavePath, old);
            ForgetMemory();
            Check(CampaignState.Current.HasRun && CampaignState.Current.MazeCell == s.MazeCell, $"an older save reads: {CampaignState.Current.Summary()} at {s.MazeCell}");
            yield return Press("单人游戏");
            yield return Press("继续游戏");
            yield return InRoom("the older save's room");
            s = CampaignState.Current;
            Check(room.Node.kind != NodeKind.Hub && room.Player.Def.id == CharacterDef.Roster[1].id, $"继续游戏 goes straight to the room with its hero ({room.Node.kind}, {room.Player.Def.id})");

            // into a fight, with something to lose
            string fight = s.Dealt.types.First(t => t.Value == "战" && t.Key != s.MazeCell).Key;
            StandIn(fight);
            RunData.Current.Currency = 37;
            s.RunGear.Add(DesignData.Current.gear.items.First(i => string.IsNullOrEmpty(i.hero)), s.SoloHeroId, "");
            yield return null; yield return null;
            s.runHp = Mathf.Max(2, room.Player.maxHp / 2); s.TrySave();
            SceneManager.LoadScene(LanMenu.GameScene);
            yield return null;
            yield return InRoom("a fight");
            yield return Until(() => room.EnemiesAlive > 0, "enemies");
            string before = Carried(); int foes = room.EnemiesAlive;
            log.AppendLine($"  fight {fight}: {foes} enemies, {before}");
            // in the fight: everything changes and is saved as it goes
            RunData.Current.Currency += 500; s.RunGear.Add(DesignData.Current.gear.items.Last(i => string.IsNullOrEmpty(i.hero)), s.SoloHeroId, "");
            room.Player.CarryHealth(1); yield return null; yield return null; s.Save();
            Check(Carried() != before, "the fight changes what is carried: " + Carried());
            yield return LeaveAndComeBack("left in the fight");
            s = CampaignState.Current;
            yield return Until(() => room.EnemiesAlive > 0, "the fight again");
            Check(s.MazeCell == fight && !room.Cleared && room.EnemiesAlive == foes, $"the fight starts over ({room.EnemiesAlive} of {foes} enemies)");
            Check(Carried() == before, $"as carried at the door: {Carried()}");

            // won: the room stays won and gives its prizes again
            yield return ClearFight();
            yield return new WaitForSecondsRealtime(1f);
            int purse = RunData.Current.Currency;
            string crates = string.Join(",", s.RunGear.given);
            log.AppendLine($"  won: {Carried()}, given [{crates}]");
            yield return LeaveAndComeBack("left the won room", atOnce: true);
            s = CampaignState.Current;
            yield return new WaitForSecondsRealtime(1f);
            Check(s.MazeCell == fight && room.Cleared && room.EnemiesAlive == 0, "the won room stays won");
            Check(RunData.Current.Currency == purse && string.Join(",", s.RunGear.given) == crates, $"with the same purse and prizes ({RunData.Current.Currency} of {purse}, [{string.Join(",", s.RunGear.given)}])");
            var doors = s.MazeOpenDoors();
            s.MazeMove(doors[0].side);
            Check(s.MazeIsCleared(fight) && s.roomStart == "", "walking on: the fight is cleared on the map");

            // a challenge room whose rule was missed: still missed after coming back to it won
            string dare = s.Dealt.types.First(t => t.Value == "挑").Key;
            StandIn(dare);
            yield return new WaitForSecondsRealtime(3f);
            SceneManager.LoadScene(LanMenu.GameScene);
            yield return null;
            yield return InRoom("a challenge room");
            yield return Until(() => room.EnemiesAlive > 0, "its enemies");
            Check(ChallengeRoom.Current && !ChallengeRoom.Current.Failed(0), "its rule stands at first");
            typeof(ChallengeRoom).GetMethod("FailParty", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ChallengeRoom.Current, new object[] { "检查" });
            yield return LeaveAndComeBack("left the challenge");
            yield return Until(() => room.EnemiesAlive > 0, "its enemies again");
            Check(!ChallengeRoom.Current.Failed(0), "left in the fight: the rule stands again");
            typeof(ChallengeRoom).GetMethod("FailParty", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ChallengeRoom.Current, new object[] { "检查" });
            yield return ClearFight();
            yield return LeaveAndComeBack("left the won challenge");
            s = CampaignState.Current;
            Check(room.Cleared && ChallengeRoom.Current && ChallengeRoom.Current.Failed(0), "won, then left: the rule stays missed, the crate stays lower");

            // the boss
            string boss = s.Dealt.types.First(t => t.Value == "王").Key;
            StandIn(boss);
            yield return new WaitForSecondsRealtime(3f);
            SceneManager.LoadScene(LanMenu.GameScene);
            yield return null;
            yield return InRoom("the boss");
            yield return Until(() => Enemy.All.Any(e => e && e.isBoss), "a boss");
            var lord = Enemy.All.First(e => e && e.isBoss); string who = s.bossPick;
            lord.hp /= 3;
            yield return LeaveAndComeBack("left the boss");
            s = CampaignState.Current;
            yield return Until(() => Enemy.All.Any(e => e && e.isBoss), "the boss again");
            lord = Enemy.All.First(e => e && e.isBoss);
            Check(s.bossPick == who && lord.hp == lord.maxHp, $"the same boss ({s.bossPick}) at full health ({lord.hp}/{lord.maxHp})");
            yield return ClearFight();
            yield return LeaveAndComeBack("left the won boss room");
            s = CampaignState.Current;
            Check(room.Node.kind == NodeKind.Boss && room.Cleared && Enemy.All.Count(e => e && e.isBoss) == 0, "the boss stays beaten");

            // the interlude after it
            yield return new WaitForSecondsRealtime(3f);
            Check(s.Advance(), "on to the interlude");
            SceneManager.LoadScene(LanMenu.GameScene);
            yield return null;
            yield return InRoom("the interlude");
            Check(room.Node.kind == NodeKind.Interlude, "the interlude");
            yield return LeaveAndComeBack("left the interlude");
            s = CampaignState.Current;
            Check(room.Node.kind == NodeKind.Interlude, "back in the interlude");
            yield return Until(() => room.Cleared && !room.Story.Showing, "the interlude's way on");
            Check(room.Cleared, "its way on opens");

#if UNITY_EDITOR || DEVELOPMENT_BUILD   // the forced bites and the angler by rule are not in a release build
            // the quay after chapter 3, left with the line out and a fish on the stones: back at its start, the purse as at the door
            yield return new WaitForSecondsRealtime(3f);
            CampaignState.JumpTo(3, 1);
            s = CampaignState.Current; s.mazeInterlude = true;
            RunData.Current.Currency = 60; s.Save();
            SceneManager.LoadScene(LanMenu.GameScene);
            yield return null;
            yield return InRoom("the quay");
            before = Carried();
            for (int round = 0; round < 2; round++)
            {
                yield return Until(() => room.Cleared && !room.Story.Showing && room.Fun is FunFishing { Quay: true } && !SkyLift.Holding(room.Player) && room.Player.State == PlayerState.Free, "the quay's fishing");
                var f = room.Fun as FunFishing;
                if (!f) break;
                Check(f.StanceOf(0) == FunFishing.Stance.Off && f.lying.Count == 0 && f.casts[0] == 0 && Carried() == before, $"the quay from its start: {Carried()}, no line out, nothing on the stones");
                room.Player.Teleport(f.EdgeSpot.x, f.EdgeSpot.y, 1f);
                yield return null;
                FunFishing.DevNext.Clear();
                FunFishing.DevNext.Enqueue(new FunFishing.Forced { track = "small.a", bite = new FishBite { bite = 1f, window = .6f, nibbles = new float[0] } });
                FunFishing.DevNext.Enqueue(new FunFishing.Forced { track = "small.a", bite = new FishBite { bite = 60f, window = .6f, nibbles = new float[0] } });
                var auto = new GameObject("fish auto").AddComponent<FishAuto>();
                auto.sharp = .4f; auto.again = 1;
                Check(RoomProp.Interact(room.Player), "E casts");
                yield return Until(() => f.casts[0] == 2 && f.StanceOf(0) == FunFishing.Stance.Out, "the second cast");
                Check(f.lying.Count == 1 && Carried() != before, $"a fish on the stones, the second line out: {Carried()}");
                Destroy(auto.gameObject);
                FunFishing.DevNext.Clear();
                if (round == 0) yield return LeaveAndComeBack("left with the line out");
                s = CampaignState.Current;
            }
#endif

            // every chapter, the final and the hidden fight: left and come back to, and an older save resting at camp in it
            string dressed = "";
            for (int c = 1; c <= 8; c++)
            {
                yield return new WaitForSecondsRealtime(3f);
                CampaignState.JumpTo(c, c == 8 ? 3 : 1);
                s = CampaignState.Current;
                // worn before the first room (a way back is to the moment a room was entered) and from there on (主创 12-23:
                // 装备和属性到终局也不掉): every stage and every way back has them
                if (c == 1)
                {
                    foreach (var it in DesignData.Current.gear.items) if (it.type == "stat") s.RunGear.Add(it, s.SoloHeroId, "");
                    s.Save();
                }
                SceneManager.LoadScene(LanMenu.GameScene);
                yield return null;
                yield return InRoom("chapter " + c);
                if (c == 1)
                {
                    yield return null; yield return null;
                    dressed = Dressed();
                    Check(room.Player.maxHp > 100, $"dressed for the run: {dressed}");
                }
                else Check(Dressed() == dressed, $"chapter {c} with the run's gear on ({Dressed()})");
                string stood = $"{s.chapter}/{s.step}/{s.MazeCell}/{room.Node.kind}/{room.Node.room}";
                yield return LeaveAndComeBack("left chapter " + c);
                s = CampaignState.Current;
                Check($"{s.chapter}/{s.step}/{s.MazeCell}/{room.Node.kind}/{room.Node.room}" == stood && Exceptions == 0, $"chapter {c} goes on where it was left ({stood}, {Exceptions} exceptions)");
                Check(Dressed() == dressed, $"and with the same gear on ({Dressed()})");
                yield return new WaitForSecondsRealtime(3f);
                s.RestAtCamp(); s.Save();
                SceneManager.LoadScene(LanMenu.GameScene);
                yield return null;
                yield return InRoom("camp in chapter " + c);
                Check(room.Node.kind == NodeKind.Hub && room.Cleared && Exceptions == 0, $"resting at camp in chapter {c}: the camp opens ({Exceptions} exceptions)");
            }
            yield return new WaitForSecondsRealtime(3f);
            CampaignState.JumpTo(2, 1);
            SceneManager.LoadScene(LanMenu.GameScene);
            yield return null;
            yield return InRoom("chapter 2 again");
            s = CampaignState.Current;

            // and 重新开始 from there
            yield return new WaitForSecondsRealtime(3f);
            LanMenu.ClimbOutForChecks(); yield return null; LanMenu.ClimbOutForChecks();
            yield return Until(() => SceneManager.GetActiveScene().name != LanMenu.GameScene && (menu = FindFirstObjectByType<LanMenu>()) && Page == "Home", "the lobby");
            yield return new WaitForSecondsRealtime(.5f);
            ForgetMemory();
            int coins = ScholayCoins.Balance;
            yield return Press("单人游戏"); yield return Press("重新开始"); yield return Press("重新开始");
            yield return Press("出发");
            yield return InRoom("camp");
            s = CampaignState.Current;
            Check(room.Node.kind == NodeKind.Hub && !s.HasRun && RunData.Current.Currency == 0 && s.RunGear?.pack.Count is null or 0,
                $"重新开始: camp, nothing carried ({room.Node.kind}, {RunData.Current.Currency} 经费)");
            Check(ScholayCoins.Balance == coins && coins > 0, $"肖莱币 kept ({coins})");
            Check(Exceptions == 0, $"no exceptions on the way ({Exceptions})");
            Application.logMessageReceived -= CountExceptions;
            Dev.SetGod(false);
        }
    }
}
