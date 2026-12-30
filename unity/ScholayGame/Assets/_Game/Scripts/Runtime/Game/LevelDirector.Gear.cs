using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// Gear in the solo maze run (地牢计划第 3 阶段): what a room gives once it is cleared. The dice are the design
    /// desk's (GearDropper, matched seed for seed by GearSimCheck); this file only says which room rolls what and where
    /// it lands. 战斗房 / 挑战房 / 宝箱房 : an air-drop crate by the room's odds. 首领房: a 首领宝箱 (LevelDirector.Performance), with the
    /// beaten boss's own piece in it, which joins the pool for later runs. 剧情房: the chapter's story pieces, once. Interlude (食梦貘):
    /// the chapter's gift. Co-op (the host): every seat gets its own of all that, by its own bag's dice, with its flag
    /// on the crate (LanProgress.GearForSeat); food from kills is anyone's. The merchant's stall is still solo only.
    public partial class LevelDirector
    {
        GearField gearField;
        internal GearField GearFloor => gearField;
        /// The room's gear floor, laid now if the room has none yet.
        internal GearField GearFloorNow() => gearField ? gearField : gearField = GearField.Attach(this, world);

        GearBag SoloGearBag => !lan && LanMenu.CampPractice == null && Player ? Player.Gear : null;
        /// This machine hands out gear in this room: a maze room, solo or the co-op host. The finals after the maze have no
        /// chapter's pieces to give; the gear is only worn there.
        bool GearHere => CampaignMode && CampaignState.Current.UsesMaze && (lan ? LanSession.IsHost : SoloGearBag != null);

        void SoloRoomGear()
        {
            if (Player) RoomGear(Player, SoloGearBag, -1);
        }

        /// Co-op host, the room cleared: each seat's hero gets its own crate, pieces and plate.
        void LanRoomGear()
        {
            if (!GearHere) return;
            foreach (var h in Heroes)
                if (h && h.LanSeat >= 0 && h.gameObject.activeInHierarchy) RoomGear(h, h.Gear, h.LanSeat);
            LanProgress.GearChanged();   // one save for the whole party
        }

        /// What the cleared room gives `player` (its bag; seat -1 in solo), laid beside it.
        void RoomGear(PlayerController player, GearBag bag, int seat)
        {
            if (bag == null || !player || !CampaignMode || Node.revisit || Node.chapter == null) return;   // camp has no chapter and nothing to win
            var s = CampaignState.Current;
            var g = DesignData.Current?.gear;
            if (g == null || g.items == null) return;
            int ch = Node.chapter.number;
            string hero = player.Def.id;
            string room = Node.kind switch
            {
                NodeKind.Normal => "battle",
                NodeKind.Elite => "challenge",
                NodeKind.Chest => "chest",
                                _ => null,
            };
            if (Node.kind is NodeKind.Boss or NodeKind.Final) return;   // 首领宝箱: LevelDirector.Performance
            var fixedPieces = new List<GearOwned>();
            List<GearItem> Sig(string source, string key) =>
                g.items.Where(it => it.chapter == ch && it.source == source && !it.Withheld && GearBag.Fits(it, hero) &&
                    (it.minCycle == 0 || it.minCycle <= s.playthrough) && !bag.given.Contains(key + it.id)).ToList();
            void Give(List<GearItem> items, string key, string from)
            {
                foreach (var it in items) { bag.given.Add(key + it.id); fixedPieces.Add(new GearOwned(it, from)); }
            }
            if (Node.kind == NodeKind.Story) Give(Sig("story", "story:"), "story:", "剧情房");
            if (Node.kind == NodeKind.Interlude) Give(Sig("transition", "gift:"), "gift:", "食梦貘");

            if (!gearField) gearField = GearField.Attach(this, world);
            var body = player.Body;
            float x = Mathf.Clamp(body.x + player.Facing * 2.2f, PlayerMinX + .6f, PlayerMaxX - .6f);
            x = CagedPupilRoom.ClearOf(x, body.depth, player.Facing);   // not on top of a cage still standing
            if (fixedPieces.Count > 0) gearField.Lay(fixedPieces, x, body.depth, seat);
            if (room != null && !RoomHoldsCrate(room)) DropRoomCrate(bag, room, ch, hero, x + (fixedPieces.Count > 0 ? 1.6f : 0f), body.depth, seat);   // a 宝箱房's mechanism holds it (ReleaseRoomCrate)
            if ((room == "battle" || room == "challenge") && UnityEngine.Random.value < Food("food.clearChance", .25))
                gearField.DropFood(UnityEngine.Random.value < Food("food.clearMid", .2) ? 1 : 0, x - player.Facing * 1.4f, body.depth, seat);
            if (!lan) s.Save();
        }

        /// Once a run, beside the hero in chapter 1's first room: solo 营地 4 级 「第 1 章开局先落一个绿色空投箱」, 紫色 from level 6;
        /// co-op one for everybody, its colour by chance (CampLevels.LanStartCrate).
        void DropStartCrate()
        {
            var s = CampaignState.Current;
            if (!GearHere || Node.chapter == null || Node.chapter.number != 1 || Node.revisit || !s.UsesMaze || Node.cell != s.MazeEntry) return;
            if (!lan)
            {
                StartCrate(SoloGearBag, Player, CampLevels.StartCrate(CampLevels.Level), -1);
                s.Save();
                return;
            }
            foreach (var h in Heroes)
                if (h && h.LanSeat >= 0 && h.gameObject.activeInHierarchy) StartCrate(h.Gear, h, CampLevels.LanStartCrate(s.mazeSeed, h.LanSeat), h.LanSeat);
            LanProgress.GearChanged();
        }

        void StartCrate(GearBag bag, PlayerController player, int colour, int seat)
        {
            if (colour < 0 || bag == null || bag.given.Contains("camp:start")) return;
            var s = CampaignState.Current;
            bag.given.Add("camp:start");
            var d = bag.Dropper(player.Def.id, s.playthrough, GearSeed(s, seat));
            var box = d.OpenBox(1, "battle", "营地", colour: colour);
            bag.Keep(d);
            if (!gearField) gearField = GearField.Attach(this, world);
            var at = player.Body;
            gearField.DropCrate(box.q, box.got, box.picks, box.funds, Mathf.Clamp(at.x + 2.6f, PlayerMinX + .6f, PlayerMaxX - .6f), at.depth, player.Def.id, seat);
        }

        void DropRoomCrate(GearBag bag, string room, int ch, string hero, float x, float depth, int seat = -1, bool dev = false)
        {
            var s = CampaignState.Current;
            // each co-op seat its own dice (seat 0, the host, and solo as before)
            var d = bag.Dropper(hero, s.playthrough, GearSeed(s, seat));
            int down = RoomCrateDown(room, seat);   // 挑战房: missed, one colour lower (each seat by its own result)
            int colour = dev ? -1 : CampLevels.RoomCrate(s, Node.cell, room, seat);   // the one the scope showed (营地 3 级)
            var box = d.OpenBox(ch, room, RoomFrom(room), BattleSets(room),
                                down, colour < 0 ? -1 : Mathf.Max(0, colour - down));
            bag.Keep(d);
            gearField.DropCrate(box.q, box.got, box.picks, box.funds, x, depth, hero, seat, exact: room == "chest" && chest && chest.Trap != null);
        }

        /// Developer panel (DevApi gearcrate): a crate as `room` (battle / challenge / chest / boss) would drop, beside the hero.
        internal bool DevGearCrate(string room)
        {
            var bag = SoloGearBag;
            if (bag == null || !CampaignMode || Node.chapter == null) return false;
            if (!gearField) gearField = GearField.Attach(this, world);
            DropRoomCrate(bag, room, Node.chapter.number, Player.Def.id, Mathf.Clamp(Player.Body.x + Player.Facing * 2.2f, PlayerMinX + .6f, PlayerMaxX - .6f), Player.Body.depth, dev: true);
            CampaignState.Current.Save();
            return true;
        }

        static float Food(string key, double fallback) => (float)DesignData.Current.economy.Food(key, fallback);

        void BeginGearKills()
        {
            CombatEvents.Killed -= GearKill;
            if (!lan || LanSession.IsHost) CombatEvents.Killed += GearKill;
        }

        void EndGearKills() => CombatEvents.Killed -= GearKill;

        // 回血: a chance of food from each enemy (food.mob / food.elite / food.boss), in the maze; co-op: anyone's plate.
        void GearKill(HitEvent e)
        {
            if (!GearHere || !CampaignMode || e.target is not Enemy enemy) return;
            int tier;
            if (enemy.isBoss) { if (UnityEngine.Random.value >= Food("food.boss", 1)) return; tier = 2; }
            else if (enemy.isElite) { if (UnityEngine.Random.value >= Food("food.elite", .3)) return; tier = UnityEngine.Random.value < .5f ? 1 : 0; }
            else { if (UnityEngine.Random.value >= Food("food.mob", .03)) return; tier = 0; }
            if (!gearField) gearField = GearField.Attach(this, world);
            float aside = tier == 2 && BossChests ? (enemy.Body.x > MidX ? -2.6f : 2.6f) : 0f;   // where it fell its 首领宝箱 comes down
            gearField.DropFood(tier, enemy.Body.x + aside, enemy.Body.depth);
        }

        GearStall gearStall;
        bool devStall;

        /// Developer panel (DevApi stall): the merchant room's stall in this room.
        internal bool DevGearStall()
        {
            if (gearStall || SoloGearBag == null) return gearStall;
            devStall = true;
            BeginGearStall();
            return gearStall;
        }
        /// This machine's player's stall (null while it walks alone in another room).
        internal GearStall GearStall => lan && LanWorld.Away(LanSession.LocalSeat) ? null : gearStall;
        internal bool StallHere => gearStall;

        /// A merchant room in the maze: the meerkat behind its stall (the old resource-trading panel stays out). Co-op: the
        /// host lays out every seat's own shelves and draws its own player's; the guests draw theirs (TickGuestStall).
        void BeginGearStall()
        {
            if (!GearHere || (Node.kind != NodeKind.Shop && !devStall)) return;
            var bag = SoloGearBag;
            if (lan) LanProgress.OpenStalls(Node.chapter.number);
            else if (StallTrade.Open(bag, StallTrade.RoomKey(CampaignState.Current), Player.Def.id, Node.chapter.number, CampLevels.Level, -1)) CampaignState.Current.Save();
            gearStall = GearStall.Build(this, world, bag, Node.chapter.number);
            var npc = SpawnNpc(Merchant.Prefix, GearStall.CounterX - 1.9f, GearStall.CounterDepth - .2f, Resident.None);   // beside the counter: behind it the meerkat is hidden
            if (npc) npc.name = "Npc-merchant-stall";
        }

        /// A guest's stall stands once its bag came with this room's shelves; the meerkat itself is the host's.
        internal void TickGuestStall()
        {
            if (gearStall || !world || !CampaignMode || Node.chapter == null) return;
            var bag = LanProgress.LocalGear;
            if (bag?.stall == null || bag.stall.Count == 0 || bag.stallRoom != StallTrade.RoomKey(CampaignState.Current)) return;
            gearStall = GearStall.Build(this, world, null, Node.chapter.number);
        }

        static string RoomFrom(string room) => room switch
        {
            "battle" => "战斗房", "challenge" => "挑战房", "chest" => "宝箱房", "boss" => "领主", _ => room,
        };
    }
}
