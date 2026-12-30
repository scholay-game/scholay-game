#if DEVELOPMENT_BUILD || UNITY_EDITOR
using UnityEngine;

namespace ScholayGame
{
    // `--scenario campaign` (整局测试, 2026-12-21): the party plays one whole playthrough, from the camp through the six
    // maze chapters, their bosses and interludes, and the final, until the save stands in the second playthrough's camp.
    // The host clears every room at once (as the other scenarios do) and walks the party towards each chapter's boss:
    // through a door into a room nobody has opened by the door vote, and back through rooms already cleared together,
    // each hero on its own (that is how the maze lets a player into an open room: LanWorld.WalkAlone). At the end the
    // host and every guest must stand in the same room of the same epoch with the same skill points (qa/end), and the
    // script compares the rooms each machine entered, in order.
    // Until 12-21 this scenario walked all three playthroughs on the old five-room school route, and stopped at the first
    // challenge room of the maze, whose only door leads back into a cleared room.
    public sealed partial class LanPlaytest
    {
        string campaignDoorAt;
        float campaignDoorSince;
        int campaignChapterLogged = -1;

        /// Host, a cleared maze room: one step on the way to the chapter's boss room.
        void CampaignMazeDoor(CampaignState s)
        {
            if (OnLift()) return;
            string here = LanWorld.Current ? LanWorld.Current.LocalCell : null;   // the host's own room
            if (string.IsNullOrEmpty(here)) here = s.MazeCell;
            string key = LanSession.RoomEpoch + "|" + here;
            // once a room; again if nothing came of it (a hero just come in by a ladder is still held)
            if (campaignDoorAt == key && Time.unscaledTime - campaignDoorSince < 6f) return;
            var adj = s.MazeAdjacency();
            string boss = null;
            foreach (var cell in adj.Keys) if (s.MazeCode(cell) == "王") { boss = cell; break; }
            if (boss == null) { Fail("no boss room in the maze of chapter " + s.chapter); return; }
            var dist = MazeDeal.Distances(adj, boss);
            var doors = s.MazeDoors(here);
            if (doors.Count == 0) { Fail("no door out of " + here); return; }
            int Far((CampaignState.MazeSide side, string to) d) => dist.TryGetValue(d.to, out var v) ? v : 999;
            doors.Sort((x, y) => Far(x).CompareTo(Far(y)));
            var door = doors[0];
            var spot = LevelDirector.MazeDoorSpot(door.side);
            bool open = s.MazeCanWalkInto(door.to);
            if (rides && RideToDoor(spot, open)) return;
            if (open)
            {   // an open room: everybody walks in, each on its own
                foreach (var slot in LanSession.Slots)
                {
                    var actor = LanWorld.ForSeat(slot.seat);
                    if (slot.online && actor && actor.IsAlive) actor.Teleport(spot.x, spot.y, 1f);
                }
            }
            else
            {
                Gather();
                LanWorld.ForSeat(0).Teleport(spot.x, spot.y, 1f);
            }
            campaignDoorAt = key; campaignDoorSince = Time.unscaledTime;
            Debug.Log($"[LanTest] campaign: chapter {s.chapter} door {here} → {door.to} ({s.MazeCode(door.to)}, {(open ? "together on foot" : "a vote")}), boss at {boss}");
        }

        /// Host, every room: the chapter the party has reached, once a chapter.
        void CampaignNote(CampaignState s)
        {
            int at = s.playthrough * 10 + s.chapter;
            if (at == campaignChapterLogged) return;
            campaignChapterLogged = at;
            Debug.Log($"[LanTest] campaign: playthrough {s.playthrough} chapter {s.chapter} room {LanWorld.RoomId} at {Time.realtimeSinceStartup:0} s");
        }

        int gearRunGiven = -1, keptEpoch = -1, keptRun = -1, keptHp;
        string keptAttrs, beforeGear;
        GearAttrs keptPoints;

        /// 装备和属性不掉 (主创 12-23), scenarios campaign and reconnect. The host dresses every seat in the run's first room;
        /// from then on every machine finds its own seat's attributes and max HP no lower in every room of the run, the final
        /// too (qa: the script wants a line for the final from each). Higher is a piece found on the way: a battle room's drop
        /// puts itself into an empty slot (12-24: 液氮, 智力 +5).
        void GearKeptTick(float now)
        {
            var s = LanProgress.Campaign;
            if (s == null || s.chapter < 1) return;
            if (ordinal == 0 && gearRunGiven != s.gearRun && now - roomAt > .4f)
            {
                gearRunGiven = s.gearRun;
                foreach (var m in LanProgress.Roster)
                {
                    var bag = LanProgress.GearForSeat(m.seat);
                    if (bag == null) { Fail($"seat {m.seat} has no gear in chapter {s.chapter}"); return; }
                    foreach (var it in DesignData.Current.gear.items)
                        if (it.type == "stat") bag.Add(it, CharacterDef.Roster[m.character].id, "LanTest");
                }
                LanProgress.GearChanged();
                return;
            }
            if (keptEpoch == LanSession.RoomEpoch || now - roomAt < 1f) return;
            if (!LanWorld.SeatStatus(LanSession.LocalSeat, out var seat) || seat.maxHp <= 0) return;
            var mine = LanProgress.LocalGear;
            string attrs = mine == null ? "none" : mine.Attrs().ToString();
            if (keptRun != s.gearRun)
            {   // a guest: the host's gift comes with the next snapshot
                if (mine == null || mine.worn.Count == 0 || seat.maxHp <= 100)
                {
                    if (now - roomAt > 8f) Fail($"the run's gear never showed in chapter {s.chapter}: {attrs}, max HP {seat.maxHp}");
                    return;
                }
                keptRun = s.gearRun; keptAttrs = attrs; keptHp = seat.maxHp; keptPoints = mine?.Attrs() ?? default;
            }
            keptEpoch = LanSession.RoomEpoch;
            var points = mine?.Attrs() ?? default;
            bool lower = seat.maxHp < keptHp;
            for (int k = 0; k < 3; k++) lower |= points[k] < keptPoints[k] - .01;
            if (lower)
            { Fail($"gear lost in chapter {s.chapter} {LanWorld.RoomId}: {keptAttrs}, max HP {keptHp} before, {attrs}, max HP {seat.maxHp} here"); return; }
            if (!LanProgress.Occupies) { Fail($"chapter {s.chapter}: moves are not learned from the gear"); return; }
            Debug.Log($"[LanTest] gear kept in chapter {s.chapter} {LanWorld.RoomId}: {attrs}, max HP {seat.maxHp}{(attrs == keptAttrs && seat.maxHp == keptHp ? "" : $", more than before ({keptAttrs}, {keptHp})")}");
            keptAttrs = attrs; keptHp = seat.maxHp; keptPoints = points;
        }
    }
}
#endif
