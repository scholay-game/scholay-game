using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 表现和首领宝箱 (the lead, 12-29; outputs/2026-12-29-领主宝箱和表现/方案.md). The boss is down and its scene over: a 首领宝箱
    /// for every hero comes down where it fell, with the hero's flag, purple, or orange for a fast chapter with few blows and
    /// downs; after a fast one the ornithopter brings up to three crates from the rooms nobody fought; when all of it has
    /// landed, the ladder falls (WayUp). Solo and the co-op host judge and drop; guests see the crates through LanVisual.
    /// No score, no clock on the screen: the colour says it. The thresholds are design data (economy.json perf.*).
    public partial class LevelDirector
    {
        const float SaveEvery = 20f, Breath = .5f, AfterTheFall = 1.4f;
        float clockSaved, spoilsCalm;
        bool spoils, clockDirty, spoilsPlaced;
        readonly bool[] wasDown = new bool[ChapterRun.Seats];

        static float Perf(string key, double fallback) => (float)DesignData.Current.economy.Perf(key, fallback);

        /// The bot's comparison (CampaignAutopilot -campaign-bring): 0 no crates are brought along, 1 always, whatever the time; -1 as played.
        internal static int BringForChecks = -1;
        /// The films and checks: the chests' colours, seat by seat, whatever was played; null: as played.
        internal static int[] ColoursForChecks;

        /// A chapter's boss room gives its 首领宝箱 here.
        bool BossChests => GearHere && Node.kind == NodeKind.Boss && Node.chapter != null && LanMenu.CampPractice == null;
        /// Won, and not everything has come down yet: nobody leaves.
        internal bool SpoilsComing => spoils;

        /// The seconds a fast party needs at most.
        internal static float FastSeconds(ChapterRun r) =>
            (r.rooms + Perf("perf.extraRooms", 2)) * Perf("perf.roomSeconds", 60) + Perf("perf.bossSeconds", 90);
        /// The blows an orange chest forgives.
        internal static float BlowsAllowed(ChapterRun r) =>
            (r.rooms + Perf("perf.extraRooms", 2)) * Perf("perf.roomBlows", 4) + Perf("perf.bossBlows", 8);

        // ---------------------------------------------------------------- the clock and the counting

        void BeginPerformance()
        {
            CombatEvents.Hurt -= CountBlow; CombatEvents.Hit -= CountDamage;
            if (!CampaignMode || lan && !LanSession.IsHost) return;
            CombatEvents.Hurt += CountBlow; CombatEvents.Hit += CountDamage;
        }

        void EndPerformance() { CombatEvents.Hurt -= CountBlow; CombatEvents.Hit -= CountDamage; }

        /// This room belongs to the chapter's record, and the boss still stands.
        ChapterRun Counting()
        {
            if (!CampaignMode || Node.chapter == null || LanMenu.CampPractice != null || Node.kind is NodeKind.Hub or NodeKind.Interlude or NodeKind.Final) return null;
            var s = CampaignState.Current;
            if (!s.UsesMaze) return null;
            var r = s.Performance;
            return r.judged ? null : r;
        }

        bool Plays(ICombatant who, out int seat)
        {
            seat = 0;
            if (who is not PlayerController hero) return false;
            if (!lan) return hero == Player;
            seat = hero.LanSeat;
            return seat >= 0 && seat < ChapterRun.Seats;
        }

        void CountBlow(HurtEvent e)
        {
            if (e.tick || e.damage <= 0 || !Plays(e.victim, out int seat) || Counting() is not { fell: false } r) return;
            r.blows[seat]++;
        }

        void CountDamage(HitEvent e)
        {
            if (e.damage <= 0 || e.target is not Enemy || !Plays(e.owner, out int seat) || Counting() is not { fell: false } r) return;
            r.dealt[seat] += e.damage;
        }

        /// Co-op: `seat` has helped a teammate up (LanWorld.Rescue).
        internal void CountHelp(int seat) { if (Counting() is { } r) r.helps[ChapterRun.Seat(seat)]++; }

        /// The clock stands in the shop, the 趣味房, the 剧情房, while a story, a loading screen or a ladder has the party, and while
        /// a page is open: solo any page pauses the game; in co-op the host's, once nobody is left to fight.
        bool ClockRuns()
        {
            if (Node.kind is NodeKind.Shop or NodeKind.Curio or NodeKind.Fun or NodeKind.Story) return false;
            if (Story && Story.Showing || stroll && !stroll.Over || LoadingScreen.Dark || Completed) return false;
            if (lan) return !(LanMenu.BlocksInput && EnemiesAlive == 0) && Heroes.Exists(h => LanWorld.Available(h) && !SkyLift.Holding(h));
            return !SkyLift.Holding(Player);
        }

        void TickPerformance()
        {
            if (Counting() is not { } r) return;
            if (CampaignBoss && CampaignBoss.Alive) { r.seen = true; r.fell = false; r.bossX = CampaignBoss.X; r.bossDepth = CampaignBoss.Depth; }
            else if (r.seen && Node.kind == NodeKind.Boss) r.fell = true;
            foreach (var h in Heroes)
            {
                if (!h || !Plays(h, out int seat)) continue;
                bool down = !h.IsAlive && (!lan || LanWorld.Online(seat));
                if (down && !wasDown[seat] && !r.fell) r.downs[seat]++;
                wasDown[seat] = down;
            }
            if (r.fell || !ClockRuns()) { SavePerformance(); return; }
            r.seconds += Time.deltaTime; clockDirty = true;
            if (Mathf.Floor(r.seconds / SaveEvery) is var n && n != clockSaved) { clockSaved = n; SavePerformance(); }
        }

        /// Also as the solo game pauses (the way out of a run is behind that page): leaving a room takes nothing off the clock.
        void SavePerformance()
        {
            if (!clockDirty) return;
            clockDirty = false;
            if (lan) LanProgress.SavePerformance(); else CampaignState.Current.Save();
        }

        // ---------------------------------------------------------------- the judgement

        /// The boss room is won (OpenExit, before anything is saved): the colours are settled, once.
        void JudgePerformance()
        {
            if (!BossChests) return;
            var r = CampaignState.Current.Performance;
            if (r.judged) return;
            r.judged = r.fell = true;
            r.fast = BringForChecks < 0 ? r.seconds <= FastSeconds(r) : BringForChecks > 0;
            float all = 0f; int party = 0;
            foreach (var h in Heroes)
                if (h && h.gameObject.activeInHierarchy && Plays(h, out int seat)) { all += r.dealt[seat]; party++; }
            for (int seat = 0; seat < ChapterRun.Seats; seat++)
            {
                bool orange = r.seconds <= FastSeconds(r) && r.NetDowns(seat) <= Perf("perf.downs", 1) && r.blows[seat] <= BlowsAllowed(r) &&
                    (party < 2 || r.dealt[seat] >= all / party * Perf("perf.idleShare", .2));
                r.colour[seat] = ColoursForChecks != null && seat < ColoursForChecks.Length ? ColoursForChecks[seat] : orange ? 3 : 2;
            }
            Debug.Log($"[Performance] chapter {r.chapter}: {r.seconds:0} s of {FastSeconds(r):0} ({r.rooms} rooms to the boss), fast {r.fast}, blows {string.Join("/", r.blows)} of {BlowsAllowed(r):0}, " +
                $"downs {string.Join("/", r.downs)}, helped {string.Join("/", r.helps)}, dealt {string.Join("/", r.dealt.Select(v => v.ToString("0")))}, chests {string.Join("/", r.colour)}");
        }

        // ---------------------------------------------------------------- what comes down

        /// Every hero in the room whose seat is still owed something.
        List<PlayerController> Owed(int had)
        {
            var list = new List<PlayerController>();
            foreach (var h in Heroes)
                if (h && h.gameObject.activeInHierarchy && h.Gear != null && Plays(h, out int seat) && (had & 1 << seat) == 0) list.Add(h);
            list.Sort((a, b) => a.LanSeat.CompareTo(b.LanSeat));
            return list;
        }

        /// The scene that belongs to this room is still going on. A walk-and-talk ends for this when a hero is where it
        /// ends, and does not hold anything up while it waits for somebody to walk on: chapter 6's in the second journey stood still for ever.
        bool SceneGoesOn => Story && Story.Showing || LoadingScreen.Dark || stroll && !stroll.AtEnd && !stroll.Waits;

        void TickSpoils(float dt)
        {
            if (!BossChests || !Cleared || Completed) return;
            var r = CampaignState.Current.Performance;
            if (!r.judged) return;
            if (SceneGoesOn || gearField && gearField.CrateFalling) { spoilsCalm = 0f; return; }
            if ((spoilsCalm += dt) < (r.chests == 0 ? AfterTheFall : Breath)) return;   // the boss's last light is out first
            var owed = Owed(r.chests);
            if (owed.Count > 0) { DropBossChests(r, owed); spoilsCalm = 0f; return; }
            if (!spoilsPlaced) { spoilsPlaced = true; PlaceBystanders(Gathering.Entrance, walkIn: true); }
            owed = Owed(r.crates);
            if (owed.Count > 0) { BringCrates(r, owed); spoilsCalm = 0f; return; }
            spoils = false;
        }

        /// The boss room is won: the colours are settled before anything is saved, and the way out waits for what comes down.
        void BeginSpoils() { JudgePerformance(); spoils = BossChests; }

        /// A scene is to be told in this room now that its boss is down (ClearedStory).
        bool BossSceneToTell
        {
            get
            {
                var s = CampaignState.Current;
                return StoryRun(s) && (s.playthrough == 2 && Node.chapter.number == 6 && ToTell("2-6") != null || s.playthrough == 3 && Node.chapter.number == 4 && ToTell("3-4") != null);
            }
        }

        void DropBossChests(ChapterRun r, List<PlayerController> party)
        {
            var s = CampaignState.Current;
            var g = DesignData.Current.gear;
            var field = GearFloorNow();
            int ch = Node.chapter.number;
            float x0 = r.seen ? r.bossX : MidX, depth = r.seen ? r.bossDepth : 2f;
            for (int k = 0; k < party.Count; k++)
            {
                var hero = party[k]; var bag = hero.Gear;
                Plays(hero, out int seat);
                var d = bag.Dropper(hero.Def.id, s.playthrough, GearSeed(s, seat));
                var box = d.OpenBox(ch, "boss", RoomFrom("boss"), colour: r.colour[seat]);
                bag.Keep(d);
                // the boss's own piece, once a run, lies in it as well
                var own = g.items.FirstOrDefault(it => it.source == "boss" && !it.Withheld && Node.boss != null && it.boss == Node.boss.name && GearBag.Fits(it, hero.Def.id));
                if (own != null && !bag.given.Contains("boss:" + own.id))
                {
                    bag.given.Add("boss:" + own.id);
                    box.got.Insert(0, new GearOwned(own, RoomFrom("boss"))); box.picks++;
                    if (!s.gearUnlocked.Contains(own.id)) s.gearUnlocked.Add(own.id);
                }
                field.DropBossChest(box.q, box.got, box.picks, box.funds, x0 + (k - (party.Count - 1) * .5f) * GearField.BossChestStep, depth, hero.Def.id, lan ? seat : -1, k * .22f);
                r.chests |= 1 << seat;
                PlayRecorder.Chest(hero.Def.id, r, seat, BlowsAllowed(r), FastSeconds(r));
            }
            KeepSpoils();
            if (!spoilsPlaced) { spoilsPlaced = true; PlaceBystanders(Gathering.Crate, walkIn: true); }   // whoever is not here yet comes down beside them
        }

        /// The rooms of this chapter nobody fought whose crates can be brought along: 战斗房 and 宝箱房, the best for `seat` first.
        internal static List<(string cell, string room, int colour)> Unfought(CampaignState s, int seat)
        {
            var list = new List<(string cell, string room, int colour)>();
            foreach (var t in s.Dealt.types)
            {
                string room = t.Value switch { "战" => "battle", "宝" => "chest", _ => null };
                if (room == null || s.MazeIsCleared(t.Key) || t.Key == s.MazeCell) continue;
                list.Add((t.Key, room, CampLevels.RoomCrate(s, t.Key, room, seat)));
            }
            list.Sort((a, b) => a.colour != b.colour ? b.colour.CompareTo(a.colour) : a.room != b.room ? (a.room == "chest" ? -1 : 1) : string.CompareOrdinal(a.cell, b.cell));
            return list;
        }

        void BringCrates(ChapterRun r, List<PlayerController> party)
        {
            var s = CampaignState.Current;
            var field = GearFloorNow();
            int ch = Node.chapter.number, most = r.fast ? Mathf.RoundToInt(Perf("perf.bring", 3)) : 0;
            var drops = new List<(PlayerController hero, int seat, GearDropper.Box box)>();
            foreach (var hero in party)
            {
                Plays(hero, out int seat);
                var bag = hero.Gear;
                var d = bag.Dropper(hero.Def.id, s.playthrough, GearSeed(s, seat));
                foreach (var one in Unfought(s, lan ? seat : -1).Take(most))
                {
                    drops.Add((hero, seat, d.OpenBox(ch, one.room, RoomFrom(one.room), BattleSets(one.room), 0, Mathf.Max(0, one.colour))));
                    r.brought[seat]++;
                }
                bag.Keep(d);
                r.crates |= 1 << seat;
                PlayRecorder.Brought(hero.Def.id, r.brought[seat]);
            }
            float x0 = r.seen ? r.bossX : MidX, depth = r.seen ? r.bossDepth : 2f, half = (drops.Count - 1) * .5f * BringStep;
            x0 = Mathf.Clamp(x0, PlayerMinX + 1f + half, Mathf.Max(PlayerMinX + 1f + half, PlayerMaxX - 1f - half));
            for (int k = 0; k < drops.Count; k++)
                field.DropCrate(drops[k].box.q, drops[k].box.got, drops[k].box.picks, drops[k].box.funds, x0 - half + k * BringStep, depth, drops[k].hero.Def.id, lan ? drops[k].seat : -1);
            KeepSpoils();
        }

        const float BringStep = 2.2f;

        static uint GearSeed(CampaignState s, int seat) => s.mazeSeed * 2654435761u + 0x9E37u + (uint)Mathf.Max(0, seat) * 0x9E3779B9u;
        static System.Func<GearItem, bool> BattleSets(string room) => room == "battle" ? it => it.type == "set" && it.source == "battle" : null;

        /// What has come down, was opened or taken in the won boss room is what the save comes back to: nothing comes twice.
        internal void KeepSpoils()
        {
            var s = CampaignState.Current;
            KeepFloorGear(s);
            if (lan) LanProgress.MarkWonRoomAgain(); else s.MarkRoom(won: true);
        }
        internal bool KeepsSpoils => BossChests && Cleared && !Completed && CampaignState.Current.roomWon && CampaignState.Current.Performance.chests != 0;
    }
}
