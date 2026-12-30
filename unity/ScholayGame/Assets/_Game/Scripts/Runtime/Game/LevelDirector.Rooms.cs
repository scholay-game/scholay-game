using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 第 7 阶段房间线 (7e 房间内容, 7f 趣味房): what a maze room holds beyond its fight. The 挑战房: its rule
    /// (ChallengeRoom), the signs by the doors that lead to one (ChallengeSigns), one wave more for 撑过三波 and the crate
    /// one colour lower when the rule was missed. The 宝箱房: its style by the seed (ChestStyles); with a mechanism
    /// (ChestRoom: levers, a balance) the crate waits until it is solved, in a 机关房 (ChestTrap) until a hero crosses to
    /// the lock. The 补给房 (SupplyRoom): three bottles, on every visit, as drunk so far.
    public partial class LevelDirector
    {
        ChallengeRoom challenge;
        internal ChallengeRoom Challenge => challenge;
        ChestRoom chest;
        internal ChestRoom Chest => chest;
        SupplyRoom supply;
        internal SupplyRoom Supply => supply;

        /// The interlude after a boss heals each hero up to this share of max HP (tuning key run.interludeHeal; 主创 12-21
        /// 整局难度 E: 0.6, was 1).
        public static float InterludeHeal = .6f;

        /// The room's own things, on every machine (the one player or the co-op host judges; guests show): Awake on the
        /// host and solo, LoadRemoteRoom on a guest.
        void BeginRoomPlay()
        {
            var s = CampaignState.Current;
            if (!CampaignMode || LanMenu.CampPractice != null || Node.cell == null || !s.UsesMaze) return;
            RestoreFloorGear(s);   // gear left here earlier this chapter (Gear/GearDropping.cs)
            if (Node.kind == NodeKind.Interlude)
            {
                BeginQuay(s);
                // 主创 12-21: after the chapter's boss the interlude (食梦貘) heals everyone up to InterludeHeal of their health
                // (整局难度 E: 60 %, was full; one already above keeps what it has); the one player or the host
                if (!LanSession.Active || LanSession.IsHost)
                {
                    foreach (var hero in Heroes)
                    {
                        if (!hero) continue;
                        hero.HealUpTo(InterludeHeal);
                        int kept = hero.Hp >= hero.maxHp ? -1 : hero.Hp;
                        if (!LanSession.Active) s.runHp = kept;
                        else foreach (var m in LanProgress.Roster) if (m.seat == hero.LanSeat) m.hp = kept;
                    }
                }
            }
            if (Node.kind == NodeKind.Hub || Node.kind == NodeKind.Interlude) return;
            ChallengeSigns.Attach(this);
            BeginFunRoom(s);   // 7f 趣味房 (LevelDirector.Fun)
            if (Node.kind == NodeKind.Elite && !Node.revisit)
                challenge = ChallengeRoom.Attach(this, Node.cell, ChallengeRules.Of(s.mazeSeed, Node.chapter.number, Node.cell));
            if (Node.kind == NodeKind.Chest && !Node.revisit)
            {
                var style = ChestStyles.Of(s.mazeSeed, Node.chapter.number, Node.cell);
                if (style != ChestStyle.Plain)
                    chest = ChestRoom.Attach(this, Node.cell, style, s.mazeSeed, Node.chapter.number);
            }
            if (Node.kind == NodeKind.Supply && Node.chapter != null)   // back in it too: the save keeps who drank what
                supply = SupplyRoom.Attach(this, Node.cell, s.mazeSeed, Node.chapter.number);
            if (Node.kind == NodeKind.Normal && Node.chapter != null)   // back in it too: a whole cage or a waiting animal is still there
                CagedPupilRoom.Attach(this, Node.cell, CagedPupils.CountIn(s, Node.cell));
        }

        /// The room's crate waits for its mechanism (a 宝箱房 with levers, a balance or a trap, not solved yet).
        bool RoomHoldsCrate(string room) => room == "chest" && chest && chest.HoldsCrate;

        /// The mechanism is solved: the crate the room held falls at (x, depth), once (ChestRoom.Solve). Co-op (the host):
        /// every seat's hero gets its own, by its own bag's dice and with its flag, side by side around (x, depth) or where
        /// `spotOf(k, n)` puts the k-th of n (a 机关房: past its goal), as a cleared room gives each seat its own (LanRoomGear).
        internal void ReleaseRoomCrate(float x, float depth, System.Func<int, int, Vector2> spotOf = null)
        {
            ReleasedTo.Clear();
            if (!GearHere || !CampaignMode || Node.chapter == null) return;
            if (!gearField) gearField = GearField.Attach(this, world);
            int ch = Node.chapter.number;
            if (!lan)
            {
                if (!Player) return;
                DropRoomCrate(SoloGearBag, "chest", ch, Player.Def.id, x, depth);
                ReleasedTo.Add(-1);
                CampaignState.Current.Save();
                return;
            }
            var party = new List<PlayerController>();
            foreach (var h in Heroes)
                if (h && h.LanSeat >= 0 && h.Gear != null && h.gameObject.activeInHierarchy) party.Add(h);
            party.Sort((a, b) => a.LanSeat.CompareTo(b.LanSeat));
            float half = (party.Count - 1) * CrateStep * .5f;
            float x0 = Mathf.Clamp(x, PlayerMinX + .6f + half, PlayerMaxX - .6f - half);
            foreach (var h in party)
            {
                int k = ReleasedTo.Count;
                var at = spotOf != null ? spotOf(k, party.Count) : new Vector2(x0 - half + k * CrateStep, depth);
                DropRoomCrate(h.Gear, "chest", ch, h.Def.id, at.x, at.y, h.LanSeat);
                ReleasedTo.Add(h.LanSeat);
            }
            LanProgress.GearChanged();   // one save for the whole party
        }

        /// Co-op crates of one release, apart along the floor.
        const float CrateStep = 1.5f;

        /// The checks (LanPlaytest chest): the seats the last released crate went to, in order (solo: -1).
        internal readonly List<int> ReleasedTo = new();

        /// The waves of a 挑战房: one more for 撑过三波.
        int ChallengeWaves => challenge ? challenge.Waves : 2;

        /// What a missed rule takes off the crate the room drops for `seat` (-1: the one player): one colour, else nothing.
        /// Co-op: each seat by its own result (无伤 missed by one hero lowers only that hero's crate).
        int RoomCrateDown(string room, int seat)
        {
            if (room != "challenge") return 0;
            int down = challenge && challenge.Failed(seat) ? 1 : 0;
            ChallengeCrateDown[Mathf.Clamp(seat, 0, ChallengeCrateDown.Length - 1)] = down;
            return down;
        }

        /// The checks (LanPlaytest rooms): what this 挑战房 took off each seat's crate (-1: no crate yet; solo is seat 0).
        internal readonly int[] ChallengeCrateDown = { -1, -1, -1, -1 };

        /// Developer panel and checks (DevApi challenge, RoomsCheck): this room watched by `rule` from now, as if it had
        /// that one from the start (nothing missed yet).
        internal ChallengeRoom DevChallenge(ChallengeRule rule)
        {
            if (!CampaignMode || Node.cell == null) return null;
            if (challenge) { challenge.enabled = false; Destroy(challenge.gameObject); }   // quiet at once: no word of the old one after
            challenge = ChallengeRoom.Attach(this, Node.cell, rule);
            return challenge;
        }

        /// Developer panel and checks (DevApi chest, RoomsCheck): this room's mechanism from now on, as a 宝箱房 of that
        /// style would have it (its crate held until solved, then a 宝箱房's crate).
        internal ChestRoom DevChest(ChestStyle style)
        {
            if (!CampaignMode || Node.cell == null || Node.chapter == null) return null;
            if (chest) { chest.enabled = false; Destroy(chest.gameObject); }
            chest = ChestRoom.Attach(this, Node.cell, style, CampaignState.Current.mazeSeed, Node.chapter.number);
            return chest;
        }

        /// Developer panel and checks (DevApi supply, RoomsCheck): the 补给房's bottles in this room, all full (what the
        /// save kept for this room is forgotten).
        internal SupplyRoom DevSupply()
        {
            if (!CampaignMode || Node.chapter == null) return null;
            if (supply) { supply.enabled = false; Destroy(supply.gameObject); }
            CampaignState.Current.NoteBottles(Node.cell ?? "", new int[3]);
            supply = SupplyRoom.Attach(this, Node.cell, CampaignState.Current.mazeSeed, Node.chapter.number);
            return supply;
        }
    }
}
