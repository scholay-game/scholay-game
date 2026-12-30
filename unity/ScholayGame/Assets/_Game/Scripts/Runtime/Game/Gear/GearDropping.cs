using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 丢弃 (主创 12-21): a backpack piece thrown away lands one step in front of the hero and is anyone's (seat -1): the
    /// one who dropped it can take it back, a teammate can take it. Worn pieces come off first (the backpack page only
    /// throws backpack pieces); the camp and the lobby have no floor (LanMenu.CanDiscardHere, the backpack page's).
    /// Gear on the floor stays in its room for the rest of the chapter (主创 12-21: 「离开房间也不消失，但是通关就没了」),
    /// the dropped and the never-taken alike: leaving a room keeps what lies there (CampaignState.mazeFloorGear), coming
    /// back lays it again where it lay, with its seat (a crate nobody opened too, closed: 主创 12-22); the chapter's end (StartMaze) and a fall clear it.
    /// Co-op: the host decides and lays it as any drop; guests see it through LanVisual. No new message.
    public partial class LevelDirector
    {
        /// How far in front of the hero a thrown-away piece lands.
        internal const float DropAhead = 1.2f;

        /// There is a floor to throw a piece onto here: a maze room of a run, on the one player's machine or the host.
        internal bool CanDropGearHere => CampaignMode && LanMenu.CampPractice == null && Node.cell != null &&
            CampaignState.Current.UsesMaze && (!lan || LanSession.IsHost);

        /// Throw backpack piece `packIndex` of `hero`'s bag onto the floor in front of it. False: nothing happened.
        internal static bool DropFromPack(PlayerController hero, GearBag bag, int packIndex)
        {
            var level = hero ? hero.Level : null;
            if (!level || bag == null || !level.CanDropGearHere || !hero.IsAlive) return false;
            var o = bag.PullFromPack(packIndex);
            if (o == null) return false;
            float x = hero.Body.x + (hero.Facing >= 0f ? 1f : -1f) * DropAhead;
            level.GearFloorNow().Toss(o, hero.Body.x, x, hero.Body.depth);
            return true;
        }

        /// Leaving this room: what lies on its floor stays with it (the one player's machine or the host).
        internal void KeepFloorGear(CampaignState s)
        {
            if (s == null || Node.cell == null || (lan && !LanSession.IsHost)) return;
            s.KeepFloorGear(Node.cell, gearField ? gearField.Keep() : new List<MazeFloorGear>());
        }

        /// Back in a room: what was left on its floor this chapter lies there again.
        void RestoreFloorGear(CampaignState s)
        {
            if (s == null || Node.cell == null || (lan && !LanSession.IsHost)) return;
            var kept = s.FloorGearOf(Node.cell);
            if (kept.Count > 0) GearFloorNow().Restore(kept);
        }
    }

    public sealed partial class GearField
    {
        /// A piece thrown from `fromX` to `x` (丢弃): anyone's, in an arc.
        internal void Toss(GearOwned o, float fromX, float x, float depth)
        {
            AddPiece(o, x, depth, nextGroup++, 0, -1, fromX, 0f);
            GameAudio.Action(GameAudio.Cue.CrateOpen, x, 1.4f);
            Remember();
        }

        /// What lies here now (and what is still flying out of a crate, where it will land), for keeping with the room.
        internal List<MazeFloorGear> Keep()
        {
            var list = new List<MazeFloorGear>();
            foreach (var p in pieces)
            {
                int left = p.groupPicks;
                if (left > 0) left -= takenByGroup.GetValueOrDefault(p.group);
                if (p.groupPicks > 0 && left <= 0) continue;
                list.Add(new MazeFloorGear { x = p.x, depth = p.depth, seat = p.seat, group = p.group, picks = Mathf.Max(0, left), piece = GearBag.Save(p.owned, "") });
            }
            foreach (var c in crates)   // closed: it waits here for its hero
                list.Add(new MazeFloorGear { x = c.x, depth = c.depth, seat = c.seat, picks = c.picks, crate = c.colour + 1, boss = c.boss, funds = c.funds, hero = c.hero,
                    inside = c.inside.ConvertAll(o => GearBag.Save(o, "")) });
            return list;
        }

        /// Lay kept pieces where they lay (a 2 选 1 crate's still share their group).
        internal void Restore(List<MazeFloorGear> kept)
        {
            var groups = new Dictionary<int, int>();
            foreach (var k in kept)
            {
                if (k.crate > 0) { StandCrate(k); continue; }
                var o = GearBag.Own(k.piece);
                if (o == null) continue;
                if (!groups.TryGetValue(k.group, out int g)) groups[k.group] = g = nextGroup++;
                AddPiece(o, k.x, k.depth, g, k.picks, k.seat);
            }
        }

        /// The room's floor changed: what is kept for it follows (saved with the next save: Saved, or the caller's).
        void Remember()
        {
            if (level) level.KeepFloorGear(CampaignState.Current);
        }
    }
}
