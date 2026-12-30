#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario hud` (左上的血条和队友栏, 主创 12-20): one fight in which every player gets into every state the faces and the
    // health slabs can show. On each step every machine says what its HUD shows of the others and of its own hero, and the host
    // checks it against what it did to them; with --shots every machine also saves its picture. In order: all whole; seat 1 low,
    // the last seat shielded, the host on fire; seat 1 fallen, then being helped up; the last player leaves the run (three and
    // four players); player 1's process is killed (the script does it) and stays away past the 20 s; the boss' bar.
    public sealed partial class LanPlaytest
    {
        int hudStage, hudLow, hudLast;
        float hudAt;
        bool hudLeft, hudOver, hudHelp;
        string hudAsked, hudWanted;
        readonly Dictionary<int, string> hudSaid = new();

        void HandleHud(int sender, string kind, string payload)
        {
            if (kind == "qa/hud-ask" && sender == 0 && !LanSession.IsHost) hudAsked = payload;
            else if (kind == "qa/hud-saw" && LanSession.IsHost) hudSaid[sender] = payload;
            else if (kind == "qa/hud-leave" && sender == 0 && payload == LanSession.LocalSeat.ToString()) { hudLeft = true; LanMenu.ClimbOutForChecks(); }
            else if (kind == "qa/hud-end" && sender == 0 && !LanSession.IsHost) hudOver = true;
        }

        /// Out of the game: the one who left is done.
        bool HudLobby() { if (hudLeft && !finishing) Pass(); return hudLeft; }

        static string HudShows()
        {
            var hud = FindFirstObjectByType<LevelHud>();
            return hud ? string.Join("; ", Enumerable.Range(0, 4).Select(seat => (seat, shows: hud.TestVital(seat))).Where(v => v.shows != null).Select(v => $"{v.seat + 1}P {v.shows}")) +
                (hud.TestStatuses() is { Length: > 0 } on ? "; on it " + on : "") : "no HUD";
        }

        void HudTick(float now)
        {
            if (hudOver) { Pass(); return; }
            if (!Application.isBatchMode && Screen.width != 1280) Screen.SetResolution(1280, 720, FullScreenMode.Windowed);   // the smallest window we look at; DevMode opens a bigger one
            if (hudAsked != null)
            {
                string name = hudAsked; hudAsked = null;
                if (shots != null) SaveScreen($"{count}p-{name}-seat{LanSession.LocalSeat}.png");
                LanSession.SendHost("qa/hud-saw", name + "|" + HudShows());
            }
            if (ordinal != 0) return;
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level || now - roomAt < 1.5f) return;
            HudHost(now, level, LanProgress.Campaign);
            LanWorld.TestInput(Vector2.zero, help: hudHelp);
        }

        void HudNext(float now, float wait) { hudStage++; hudAt = now + wait; }

        /// Has every machine say what it shows; true once all have and it is what `wanted` says for each seat but its own.
        bool HudSee(float now, string name, params string[] wanted)
        {
            if (hudWanted != name)
            {
                hudWanted = name; hudSaid.Clear(); hudAt = now;
                if (shots != null) SaveScreen($"{count}p-{name}-seat0.png");
                hudSaid[0] = name + "|" + HudShows();
                LanSession.Broadcast("qa/hud-ask", name);
                return false;
            }
            var here = LanSession.Slots.Where(s => s.online).Select(s => s.seat).ToList();
            if (here.Any(seat => !hudSaid.TryGetValue(seat, out var said) || !said.StartsWith(name + "|")))
            {
                if (now - hudAt > 8f) Fail($"hud {name}: only {string.Join(", ", hudSaid.Keys)} of {string.Join(", ", here)} answered");
                return false;
            }
            foreach (int seat in here)
                for (int of = 0; of < count; of++)
                    if (!hudSaid[seat].Contains($"{of + 1}P {wanted[of]}")) { Fail($"hud {name}: seat {seat} shows «{hudSaid[seat]}», not «{of + 1}P {wanted[of]}»"); return false; }
            Debug.Log($"[LanTest] hud: {name}, as {here.Count} machines show it: {hudSaid[0]}");
            return true;
        }

        void HudHost(float now, LevelDirector level, CampaignState s)
        {
            if (now < hudAt) return;
            PlayerController Hero(int seat) => LanWorld.ForSeat(seat);
            string[] All(string each, params (int seat, string shows)[] but)
            {
                var list = Enumerable.Repeat(each, count).ToArray();
                foreach (var (seat, shows) in but) list[seat] = shows;
                return list;
            }
            // the processes join in any order: the seats of player 1 (the one the script kills) and of the last player
            if (hudStage == 0) { hudLow = LanSession.Slots.First(x => x.name == "Test 1").seat; hudLast = LanSession.Slots.First(x => x.name == $"Test {count - 1}").seat; }
            int low = hudLow, last = hudLast;
            switch (hudStage)
            {
                case 0:   // out of camp, the entry, then a fight
                    if (!level.Cleared) { LiftClear(level); return; }
                    if (!LanProgress.CanAdvance) return;
                    if (s.UsesMaze && !Camp.Here) { Dev.SetGod(true); if (QuitTo(s, "战")) HudNext(now, 2f); return; }
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && Hero(slot.seat) is { IsAlive: true } a) LevelDirector.StandAtExit(a);
                    return;
                case 1:
                    if (level.Node.kind != NodeKind.Normal || level.EnemiesAlive == 0) return;
                    Enemy.AiPaused = true;
                    Dev.SetGod(false);
                    HudNext(now, 1.5f);
                    return;
                case 2: if (HudSee(now, "1-whole", All("Here full"))) HudNext(now, 0f); return;
                case 3:
                    Hero(low).ApplyDamage(Mathf.CeilToInt(Hero(low).maxHp * .78f), new HitInfo { tick = true }, null);
                    Hero(0).ApplyDamage(Mathf.CeilToInt(Hero(0).maxHp * .3f), new HitInfo { tick = true }, null);
                    HudNext(now, .3f);
                    return;
                case 4:   // the health just lost is still there, pale
                    if (HudSee(now, "2-struck", All("Here", (low, "Here low")))) HudNext(now, 1.5f);
                    return;
                case 5:
                    Hero(last).GiveShield(Hero(last).maxHp * .4f, 60f, Color.white);
                    Hero(0).Status.Apply(StatusDef.Burn, 3, Hero(low)); Hero(0).Status.Apply(StatusDef.Fury, 1, Hero(0));
                    HudNext(now, .7f);
                    return;
                case 6:
                    if (!HudSee(now, "3-shield", count == 2 ? All("Here", (low, "Here low shield")) : All("Here", (low, "Here low"), (last, "Here full shield")))) return;
                    if (!hudSaid[0].Contains("burn")) { Fail("hud: the host's own fire is not under its panel: " + hudSaid[0]); return; }
                    Hero(last).RemoveShield(null);
                    Hero(low).Status.Apply(StatusDef.Burn, 2, Hero(0));
                    HudNext(now, .7f);
                    return;
                case 7:   // a guest sees what is on its own hero too
                    if (!HudSee(now, "4-guest-burns", All("Here", (low, "Here low")))) return;
                    if (!hudSaid[low].Contains("burn")) { Fail("hud: seat 1 does not see its own fire: " + hudSaid[low]); return; }
                    Hero(low).Teleport(Hero(0).X + .8f, Hero(0).Depth, 1f);
                    Hero(low).ApplyDamage(99999, new HitInfo { tick = true }, null);
                    HudNext(now, 2f);
                    return;
                case 8: if (HudSee(now, "5-fallen", All("Here", (low, "Here down")))) { hudHelp = true; HudNext(now, 1f); } return;
                case 9:
                    if (!HudSee(now, "6-helped", All("Here", (low, "Here down helped")))) return;
                    HudNext(now, 2.5f);
                    return;
                case 10:
                    if (!Hero(low).IsAlive) { Fail("hud: seat 1 was not helped up"); return; }
                    hudHelp = false;
                    if (count > 2) LanSession.Broadcast("qa/hud-leave", last.ToString());
                    HudNext(now, count > 2 ? 2.5f : 0f);
                    return;
                case 11:
                    if (count > 2 && !HudSee(now, "7-left", All("Here", (last, "Left")))) return;
                    Debug.Log("[LanTest] hud: drop player 1 now");
                    HudNext(now, 0f);
                    return;
                case 12:
                    if (QuitOnline(1)) { if (now - hudAt > 30f) Fail("hud: player 1 did not drop"); return; }
                    HudNext(now, 2f);
                    return;
                case 13: if (HudSee(now, "8-dropped", All("Here", (low, "Dropped"), (last, count > 2 ? "Left" : "Dropped")))) HudNext(now, LanWorld.DropGrace); return;
                case 14: if (HudSee(now, "9-away", All("Here", (low, "Away"), (last, count > 2 ? "Left" : "Away")))) HudNext(now, 0f); return;
                case 15:
                    Dev.SetGod(true); Enemy.AiPaused = false;
                    if (!level.Cleared) { LiftClear(level); return; }
                    if (LanProgress.CanAdvance && QuitTo(s, "王")) HudNext(now, 2f);
                    return;
                case 16:
                    var lord = Enemy.All.FirstOrDefault(e => e && e.Alive && e.isBoss);
                    if (!lord) return;
                    Enemy.AiPaused = true; lord.hp = Mathf.RoundToInt(lord.maxHp * .62f);
                    HudNext(now, 2.5f);
                    return;
                case 17: if (HudSee(now, "10-boss", All("Here", (low, "Away"), (last, count > 2 ? "Left" : "Away")))) HudNext(now, 0f); return;
                case 18:
                    Enemy.AiPaused = false;
                    LanSession.Broadcast("qa/hud-end", ""); Pass();
                    return;
            }
        }
    }
}
#endif
