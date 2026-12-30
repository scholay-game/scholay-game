#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScholayGame
{
    // `--scenario rejoin` (断线重连和战斗中研习, 主创 2026-12-25). All of it in one fight with its enemies standing there:
    // 1. host and guest each learn a move while the enemies live, with the board open on the guest; the guest falls and its board shuts;
    // 2. the host's cable is pulled for 13 s: the guest keeps its picture under the sign and gets back by itself;
    // 3. pulled for 45 s: the tries run out, the sign says so and offers its two buttons, 再试一次 gets back in;
    // 4. the script kills the guest's process and starts it again: 「回到刚才那局」 on the home page brings it back;
    // 5. the host closes the room: the guest's sign says it was the host, 回主页 goes home.
    // With -lanTestShots <dir> each sign is kept as a picture. With -lanTestFilm as well it is filmed instead, in a fight that goes on: the guest opens the board and learns, then the
    // cable is out for 13 s (seat<N>/ in the folder; the log has the frame of each step).
    public sealed partial class LanPlaytest
    {
        int backStage, backLevel, backDrops, backReturns, backNotes;
        float backAt, backGone;
        bool backSign, backHooked, backSaidOver, backHome, backLearned, backPageOpen, backFell;
        string backCarried;

        static bool SignSays(string text) => FindObjectsByType<Text>(FindObjectsSortMode.None).Any(t => t.isActiveAndEnabled && t.text == text);
        static Button SignButton(string label) => FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.isActiveAndEnabled && b.name == label);
        static bool BoardOpen => FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Any(r => r.name == "研习" && r.Find("关闭"));

        bool BackFilming => shots != null && System.Array.IndexOf(LaunchArgs.Get(), "-lanTestFilm") >= 0;
        readonly System.Collections.Generic.HashSet<string> backShot = new();
        readonly System.Collections.Generic.Dictionary<string, float> backShotAt = new();
        /// One picture of this moment, half a second after it came up (its page has faded in by then).
        void BackPicture(string name)
        {
            if (shots == null || BackFilming || backShot.Contains(name)) return;
            float now = Time.realtimeSinceStartup;
            if (!backShotAt.TryGetValue(name, out float from)) { backShotAt[name] = now; return; }
            if (now - from < .5f) return;
            backShot.Add(name); SaveScreen(name + $"-seat{ordinal}.png"); WriteShots();
        }
        void BackFilm()
        {
            WindupFilm.Begin(System.IO.Path.Combine(shots, "seat" + ordinal), 1280, 720);
            if (WindupFilm.Current) DontDestroyOnLoad(WindupFilm.Current.gameObject);   // it goes on while the guest loads the room again
        }

        /// Without a window only what the camera draws gets on film: the menu and the loading screen are put before it.
        RenderTexture backWide;
        void BackCanvases()
        {
            if (shots == null || !Application.isBatchMode || !Camera.main) return;
            if (!backWide) backWide = new RenderTexture(1280, 720, 24);
            if (!Camera.main.targetTexture) Camera.main.targetTexture = backWide;   // a windowless game lays its pages out for 4:3 otherwise
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace || canvas.worldCamera == Camera.main) continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                Camera.main.cullingMask |= 1 << canvas.gameObject.layer;   // the lobby's own camera draws nothing
                canvas.worldCamera = Camera.main; canvas.planeDistance = Camera.main.nearClipPlane + .5f;
                canvas.sortingLayerID = SortingLayer.layers[^1].id;   // in front of the room's own foreground
                if (canvas.sortingOrder < 20000) canvas.sortingOrder += 20000;
            }
        }

        /// Both heroes keep shooting for the film while nothing holds them.
        void BackShoot(float now)
        {
            if (backWalk == 0f) backWalk = now + (ordinal == 0 ? 2.6f : 2.1f);
            LanWorld.TestInput(now < backWalk ? Vector2.right : Vector2.zero, fireTap: now > backWalk && !BoardOpen && Mathf.Repeat(now, .6f) < .1f);
        }
        float backWalk;

        void BackHook()
        {
            if (backHooked) return;
            backHooked = true;
            LanSession.SeatJoined += n => Debug.Log($"[LanTest] rejoin: note joined seat={n.seat} from={n.address}");
            LanSession.SeatDropped += n => { backDrops++; Debug.Log($"[LanTest] rejoin: note dropped seat={n.seat} left={n.left} why={n.reason}"); };
            LanSession.SeatReturned += n => { backReturns++; Debug.Log($"[LanTest] rejoin: note returned seat={n.seat} away={n.away:0.0} times={n.times} from={n.address}"); };
        }

        void HandleBack(int sender, string kind, string payload)
        {
            if (kind == "qa/back-learned" && LanSession.IsHost) backLearned = true;
            else if (kind == "qa/back-page" && LanSession.IsHost) backPageOpen = payload == "open";
            else if (kind == "qa/back-learn" && !LanSession.IsHost)
            {
                backStage = 1; backAt = Time.realtimeSinceStartup;
                if (BackFilming) BackFilm();
            }
            else if (kind == "qa/back-film" && !LanSession.IsHost) { WindupFilm.Current?.End(); Pass(); }
            else if (kind == "qa/back-here" && LanSession.IsHost) backNotes = int.Parse(payload);
        }

        /// The guest's own watch, whatever the connection is doing. True = nothing else is to be looked at this frame.
        bool BackWatch(float now)
        {
            BackHook();
            BackCanvases();
            if (ordinal == 0) return false;
            if (rejoining && !LanSession.InGame && !LanSession.Rejoining && !backHome)
            {   // the game was closed and opened again: the home page has its button
                if (LanSession.Active) return true;
                var button = SignButton("回到刚才那局");
                if (!button) { if (now > 25f) Fail("rejoin: no 回到刚才那局 on the home page"); return true; }
                if (!SignSays("Test 0 的房间还在")) { if (now > 25f) Fail("rejoin: the home page does not see the room"); return true; }
                BackPicture("home");
                if (now < nextLobby || shots != null && !backShot.Contains("home")) return true;
                nextLobby = now + 3f;
                Debug.Log($"[LanTest] rejoin: home offers the last room, host {LanSession.LastHostName}, seen={LanSession.LastRoomNow != null}");
                button.onClick.Invoke();
                return true;
            }
            if (LanSession.Quiet > 3.5f) BackPicture("sign-quiet");
            if (LanSession.Rejoining)
            {
                if (backSign) BackPicture(LanSession.RejoinOver ? LanSession.RejoinWhy == "房主关掉了房间" ? "sign-closed" : "sign-over" : LanSession.HostSilent ? "sign-host-silent" : "sign");
                bool inGame = SceneManager.GetActiveScene().name == LanMenu.GameScene;
                if (!backSign)
                {
                    if (!SignSays(inGame ? "连接断了，正在重连" : "正在回到刚才那局") && !LanSession.RejoinOver) return true;   // drawn by the next frame
                    backSign = true; backGone = now;
                    Debug.Log($"[LanTest] rejoin: the sign is up, over the game={inGame}, clock={Time.timeScale}");
                    if (inGame && Time.timeScale != 0f) Fail("rejoin: the picture is not held");
                }
                if (LanSession.RejoinOver && !backSaidOver)
                {
                    if (!SignButton("再试一次") || !SignButton("回主页")) { if (now - backGone > 90f) Fail("rejoin: no two buttons"); return true; }
                    backSaidOver = true;
                    Debug.Log($"[LanTest] rejoin: given up after {now - backGone:0} s: {LanSession.RejoinWhy}");
                    var chosen = UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject;
                    if (!chosen || chosen.name != "再试一次") { Fail("rejoin: the focus is on " + (chosen ? chosen.name : "nothing")); return true; }
                    if (LanSession.RejoinWhy == "房主关掉了房间") { backHome = true; backAt = now + 1.5f; return true; }
                    backAt = now + 6f;   // the host plugs in meanwhile
                }
                if (backHome && now > backAt) { backAt = now + 40f; SignButton("回主页")?.onClick.Invoke(); }
                if (backSaidOver && !backHome && LanSession.RejoinOver && now > backAt) { backAt = now + 40f; SignButton("再试一次")?.onClick.Invoke(); }
                return true;
            }
            if (backHome)
            {
                if (shots != null && SignButton("单人游戏") && !backShot.Contains("home-after")) { BackPicture("home-after"); return true; }
                if (SceneManager.GetActiveScene().name == LanMenu.LobbyScene && SignButton("单人游戏") && !LanSession.InGame) { Debug.Log("[LanTest] rejoin: home"); Pass(); }
                return true;
            }
            if (LanSession.InGame && backSign && LanWorld.Ready)
            {
                if (Time.timeScale != 1f || LanMenu.BlocksInput) { if (now - backGone > 120f) Fail("rejoin: back, but the game is still held"); return true; }
                Debug.Log($"[LanTest] rejoin: back in {LanWorld.RoomId} after {now - backGone:0.0} s under the sign");
                backSign = backSaidOver = false;
                LanSession.SendHost("qa/back-here", (++backNotes).ToString());
            }
            return false;
        }

        static string BackCarried(int seat)
        {
            var m = LanProgress.Roster.First(x => x.seat == seat); m.Capture();
            return $"{m.currency}/{JsonUtility.ToJson(m.gear)}/{string.Join(",", m.growth.levels)}";
        }

        int BackLevel(int seat)
        {
            var m = LanProgress.Roster.First(x => x.seat == seat);
            return m.growth.Level(SkillLoadout.OpenRoute(CharacterDef.Roster[m.character].id), 0);
        }

        void BackTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) BackHost(now, level, LanProgress.Campaign);
            else BackGuest(now, level);
        }

        void BackGuest(float now, LevelDirector level)
        {
            int seat = LanSession.LocalSeat;
            if (BackFilming && backStage > 0) BackShoot(now);
            float slow = BackFilming ? 2.5f : 0f;   // time to see it
            switch (backStage)
            {
                case 1:   // the host lent the attributes: open the board in the fight and learn on it
                    if (now - backAt < 1f + slow) return;
                    if (level.EnemiesAlive == 0) { Fail("rejoin: no enemies on the guest"); return; }
                    if (!BoardOpen) { if (now - backAt > 6f + slow) { Fail("rejoin: the guest's board does not open in the fight"); return; } WindupFilm.Current?.Step("board"); LanMenu.OpenStudyFromHud(); return; }
                    var mine = LanProgress.LocalMember;
                    int main = SkillLoadout.OpenRoute(CharacterDef.Roster[mine.character].id);
                    backLevel = mine.growth.Level(main, 0);
                    LanSession.SendHost("qa/back-page", "open");
                    if (now - backAt < 3f + slow) return;
                    if (!LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Study, 0, main)) { if (now - backAt > 9f + slow) Fail("rejoin: the guest cannot learn in the fight"); return; }
                    backStage = 2; backAt = now;
                    return;
                case 2:
                    mine = LanProgress.LocalMember; main = SkillLoadout.OpenRoute(CharacterDef.Roster[mine.character].id);
                    if (mine.growth.Level(main, 0) != backLevel + 1) { if (now - backAt > 6f) Fail("rejoin: the host did not take the guest's learning"); return; }
                    if (level.EnemiesAlive == 0 || !BoardOpen) { Fail("rejoin: the board shut, or the enemies went"); return; }
                    Debug.Log($"[LanTest] rejoin: the guest learned Lv{backLevel + 1} with {level.EnemiesAlive} enemies up");
                    LanSession.SendHost("qa/back-learned", "");
                    backStage = 3; backAt = now;
                    return;
                case 3 when BackFilming:
                    if (now - backAt < 2f || !BoardOpen) return;
                    WindupFilm.Current?.Step("shut");
                    SignButton("关闭")?.onClick.Invoke(); LanSession.SendHost("qa/back-page", "shut");
                    backStage = 4;
                    return;
                case 3:   // the host lets this hero fall: the board shuts by itself
                    if (LanWorld.TrySeatState(seat, out _, out int hp, out _) && hp > 0) { if (now - backAt > 15f) Fail("rejoin: the guest did not fall"); return; }
                    if (!backFell) { backFell = true; backAt = now; return; }
                    if (now - backAt < .4f) return;
                    if (BoardOpen) { Fail("rejoin: the board stays open over a fallen hero"); return; }
                    Debug.Log("[LanTest] rejoin: the guest fell and its board shut");
                    LanSession.SendHost("qa/back-page", "shut");
                    backStage = 4;
                    return;
            }
        }

        void BackHost(float now, LevelDirector level, CampaignState s)
        {
            if (backStage == 0 && now - roomAt < 1.5f) return;
            bool here = LanSession.Slots.Count(x => x.online) == count;
            if (BackFilming && backStage > 1) BackShoot(now);
            switch (backStage)
            {
                case 0:   // out of camp, the entry, then a fight
                    if (!level.Cleared) { LiftClear(level); return; }
                    if (!LanProgress.CanAdvance) return;
                    if (s.UsesMaze && !Camp.Here)
                    {
                        foreach (var m in LanProgress.Roster)
                        {
                            m.run.AddCurrency(30);
                            LanProgress.GearForSeat(m.seat).Add(DesignData.Current.gear.items.First(i => string.IsNullOrEmpty(i.hero)), CharacterDef.Roster[m.character].id, "");
                        }
                        if (QuitTo(s, "战")) backStage = 1;
                        return;
                    }
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && LanWorld.ForSeat(slot.seat) is { IsAlive: true } a) LevelDirector.StandAtExit(a);
                    return;
                case 1:
                    if (level.Node.kind != NodeKind.Normal || level.EnemiesAlive == 0 || now - roomAt < 2f) { if (now - roomAt > 15f) Fail("rejoin: no fight in " + level.Node.kind); return; }
                    Enemy.AiPaused = true;
                    if (BackFilming)
                    {
                        BackFilm();
                        Enemy.AiPaused = false; Dev.SetGod(true);
                        foreach (var e in Enemy.All) if (e && e.Alive) e.maxHp = e.hp = e.hp * 30;
                    }
                    if (!level.StudyOpen) { Fail("rejoin: study is shut in the fight"); return; }
                    foreach (var m in LanProgress.Roster) if (!LanProgress.TestTopUpCore(m.seat)) { Fail("rejoin: could not lend seat " + m.seat + " its attributes"); return; }
                    backLevel = BackLevel(0);
                    if (!LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Study, 0, SkillLoadout.OpenRoute(CharacterDef.Roster[LanProgress.Roster.First(m => m.seat == 0).character].id))
                        || BackLevel(0) != backLevel + 1) { Fail("rejoin: the host cannot learn in the fight"); return; }
                    Debug.Log($"[LanTest] rejoin: the host learned Lv{backLevel + 1} with {level.EnemiesAlive} enemies up");
                    LanSession.Broadcast("qa/back-learn", "");
                    backStage = 2; backAt = now;
                    return;
                case 2:
                    if (!backLearned) { if (now - backAt > 20f) Fail("rejoin: the guest did not learn"); return; }
                    if (level.EnemiesAlive == 0) { Fail("rejoin: the enemies are gone"); return; }
                    if (!BackFilming) LanWorld.ForSeat(1).ApplyDamage(99999, new HitInfo { tick = true }, null);
                    backStage = 3; backAt = now;
                    return;
                case 3:
                    if (backPageOpen) { if (now - backAt > 10f) Fail("rejoin: the guest's board is still open"); return; }
                    if (!BackFilming) LanWorld.ForSeat(1).Revive();
                    backCarried = BackCarried(1);
                    backStage = 4; backAt = now + 2f;
                    return;
                case 4:   // the cable, for less than the guest's thirty seconds
                case 6:   // and for longer
                    if (now < backAt) return;
                    Debug.Log($"[LanTest] rejoin: cable out for {(backStage == 4 ? 13 : 45)} s");
                    HostSockets.TestUnplugged = true; WindupFilm.Current?.Step("cable out");
                    backAt = now + (backStage == 4 ? 13f : 45f); backStage++;
                    return;
                case 5:
                case 7:
                    if (HostSockets.TestUnplugged)
                    {
                        if (!here) BackPicture("mate-dropped");
                        if (now < backAt) return;
                        if (here) { Fail("rejoin: the host never noticed"); return; }
                        HostSockets.TestUnplugged = false; backAt = now; WindupFilm.Current?.Step("cable in");
                        Debug.Log("[LanTest] rejoin: cable in");
                        return;
                    }
                    if (!here || backNotes != (backStage == 5 ? 1 : 2)) { if (now - backAt > 60f) Fail("rejoin: the guest did not get back"); return; }
                    if (!BackFilming && BackCarried(1) != backCarried) { Fail($"rejoin: back with {BackCarried(1)}, had {backCarried}"); return; }
                    if (level.EnemiesAlive == 0 || backReturns != backNotes) { Fail($"rejoin: {level.EnemiesAlive} enemies, {backReturns} returns noted"); return; }
                    Debug.Log($"[LanTest] rejoin: back the {backNotes}. time with what it carried, into the same fight");
                    backAt = now + (BackFilming ? 5f : 3f); backStage = BackFilming ? 20 : backStage + 1;
                    return;
                case 8:
                    if (now < backAt) return;
                    Debug.Log("[LanTest] rejoin: kill player 1 and start it again");
                    backStage = 9; backAt = now; backNotes = 0;
                    return;
                case 9:
                    if (backNotes == 0) { if (now - backAt > 90f) Fail("rejoin: the restarted game did not get back"); return; }
                    if (BackCarried(1) != backCarried || backReturns != 3) { Fail($"rejoin: restarted with {BackCarried(1)}, had {backCarried}; {backReturns} returns"); return; }
                    Debug.Log("[LanTest] rejoin: the restarted game is back with what it carried");
                    backStage = 10; backAt = now + 3f;
                    return;
                case 10:
                    if (now < backAt) return;
                    if (shots != null && !backShot.Contains("ask-host"))
                    {   // the question before the room is closed
                        if (!SignButton("取消")) { LanMenu.AskToLeaveForChecks(); return; }
                        BackPicture("ask-host");
                        return;
                    }
                    backStage = 11;
                    Debug.Log($"[LanTest] rejoin: {backDrops} drops noted; the host closes the room");
                    quayLeft = true;   // not in a game any more: this machine is done
                    LanMenu.ClimbOutForChecks(); LanMenu.ClimbOutForChecks();
                    return;
                case 20:
                    if (now < backAt) return;
                    WindupFilm.Current?.End();
                    LanSession.Broadcast("qa/back-film", "");
                    backStage = 21; Pass();
                    return;
            }
        }
    }
}
#endif
