using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public static partial class LanProgress
    {
        internal enum GrowthAction { Study, Drop, Sell, Buy, Arrange, Command, Place, Forget }

        // One request per click or drag. The host checks it against its own copy, saves, then publishes the inventory.
        [Serializable] sealed class GrowthRequest
        {
            public int epoch, character, action, value;
            // Study: the move is (route, value). Drop, Sell, Buy: value is the resource. Arrange: number keys value and
            // other trade their moves.
            public int route, other;
            // What the sender saw (the move's level, the resource count, the move on key `value`): a repeated request
            // (no reply yet) is then a no-op.
            public int expect;
        }

        static int Expected(RunSkillGrowth growth, GrowthAction action, int value, int route) => action switch
        {
            GrowthAction.Study or GrowthAction.Forget => growth.Level(route, value),
            GrowthAction.Arrange or GrowthAction.Place => growth.KeyNode(value),
            GrowthAction.Command => SkillCommandCatalog.Code(growth.SlotCommand(value)),
            _ => growth.Held(value),
        };

        static RunSkillGrowth PrepareGrowth(Member member)
        {
            member.growth ??= new RunSkillGrowth();
            member.growth.Ensure(CharacterDef.Roster[member.character].id, Campaign.playthrough);
            member.growth.bag = LearnBag(member);
            return member.growth;
        }

        internal static RunSkillGrowth GrowthForSeat(int seat) => MemberAt(seat)?.growth;

        /// This machine's floor drops in the current room: its own and the ones anyone may take.
        internal static IEnumerable<ResourceDrop> VisibleDrops()
        {
            if (active?.drops == null) yield break;
            string room = NodeKey;
            int seat = LanSession.LocalSeat;
            foreach (var d in active.drops)
                if (d != null && d.room == room && (d.owner < 0 || d.owner == seat)) yield return d;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// LAN acceptance driver (host): the piles in this room that only `seat` can take.
        internal static List<ResourceDrop> TestDropsFor(int seat)
        {
            var own = new List<ResourceDrop>();
            if (active?.drops == null) return own;
            string room = NodeKey;
            foreach (var d in active.drops) if (d != null && d.room == room && d.owner == seat) own.Add(d);
            return own;
        }

        /// LAN acceptance driver (host): resources drop too slowly for a short run to afford a study, so top the seat's
        /// backpack up to its next core level. Goes through the normal commit, so every peer sees it in the next snapshot.
        internal static bool TestTopUpCore(int seat)
        {
            var m = MemberAt(seat);
            if (!LanSession.IsHost || m == null || DeveloperSkillAccess.LocalStudy) return false;
            var growth = PrepareGrowth(m);
            string hero = CharacterDef.Roster[m.character].id;
            int main = SkillLoadout.OpenRoute(hero);
            if (growth.Occupies)
            {   // learning takes the gear's attributes: lend the seat's bag what the next core level needs (授权's room boost)
                var take = SkillOccupancy.Step(growth.order, main, 0, growth.Level(main, 0) + 1, out int needAttr, out double needN);
                var boost = growth.bag.RoomBoost;
                var have = growth.bag.Attrs();
                var used = growth.Used;
                for (int k = 0; k < 3; k++)
                {
                    double want = used[k] + take[k];
                    if (k == needAttr) want = Math.Max(want, needN);
                    if (want > have[k]) boost[k] += want - have[k];
                }
                growth.bag.RoomBoost = boost;
                GearBag.Version++;
                return growth.StudyBlock(hero, main, 0) == null && Commit();
            }
            var cost = growth.NextRecipe(main, 0);
            for (int r = 0; r < StudyResource.Count; r++)
                if (growth.Held(r) < cost[r]) growth.Add(r, cost[r] - growth.Held(r));
            return growth.StudyBlock(hero, main, 0) == null && Commit();
        }
#endif

        /// Study: `value` is the stage of `route`. Arrange: number keys `value` and `other` (0-2) trade their moves.
        internal static bool TryLocalGrowth(GrowthAction action, int value, int route = 0, int other = 0)
        {
            var m = LocalMember;
            if (!LanSession.InGame || DeveloperSkillAccess.LocalStudy || m?.growth == null) return false;
            var request = new GrowthRequest { epoch = LanSession.RoomEpoch, character = m.character, action = (int)action, value = value,
                route = route, other = other, expect = Expected(m.growth, action, value, route) };
            if (LanSession.IsHost) return ApplyGrowth(m.seat, request);
            LanSession.SendHost("party-growth", JsonUtility.ToJson(request));
            return true;
        }

        static void ReceiveGrowthRequest(int seat, string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > 256) return;
            GrowthRequest request;
            try { request = JsonUtility.FromJson<GrowthRequest>(json); }
            catch (ArgumentException) { return; }
            ApplyGrowth(seat, request);
        }

        static bool ApplyGrowth(int seat, GrowthRequest request)
        {
            if (!LanSession.IsHost || !LanSession.InGame || DeveloperSkillAccess.LocalStudy || blocked ||
                request == null || request.epoch != LanSession.RoomEpoch) return false;
            var m = MemberAt(seat);
            if (m?.growth == null || !Online(m) || m.character != request.character) return false;
            var actor = m.run?.Player ? m.run.Player : LanWorld.ForSeat(seat);
            string hero = CharacterDef.Roster[m.character].id;
            if (Expected(m.growth, (GrowthAction)request.action, request.value, request.route) != request.expect) return false;
            // Change copies so a failed disk write leaves the backpack, the purse and the floor as they were.
            var previous = m.growth;
            var updated = JsonUtility.FromJson<RunSkillGrowth>(JsonUtility.ToJson(previous));
            updated.bag = LearnBag(m);
            bool resources = (GrowthAction)request.action is GrowthAction.Drop or GrowthAction.Sell or GrowthAction.Buy;
            if (resources && updated.Occupies) return false;   // no 文献 / 数据 / 样本 in a maze run
            int currency = m.run?.Currency ?? m.currency;
            ResourceDrop dropped = null;
            switch ((GrowthAction)request.action)
            {
                case GrowthAction.Study:
                    if ((actor && !actor.IsAlive) || !updated.Study(hero, request.route, request.value)) return false;
                    break;
                case GrowthAction.Forget:   // coop101
                    if (!OutfitSwapOpen() || actor && actor.MoveStillOn(request.route, request.value) || !updated.Forget(request.route, request.value)) return false;
                    break;
                case GrowthAction.Arrange:   // allowed mid-fight, like the solo drag
                    if (!updated.SwapKeys(request.value, request.other)) return false;
                    break;
                case GrowthAction.Place:   // the 技能板: learned move `other` (a node) onto number key `value`
                    if (!updated.PlaceKey(request.value, request.other)) return false;
                    break;
                case GrowthAction.Command:   // the 技能板: quick slot `value` takes the 搓招 `other` stands for (SkillCommandCatalog.Code; coop100)
                    if (!updated.SetCommand(request.value, SkillCommandCatalog.Decode(request.other))) return false;
                    break;
                case GrowthAction.Drop:
                    if (!actor || !updated.Take(request.value, 1)) return false;
                    dropped = AddDrop(request.value, 1, actor.Body.x, actor.Body.depth, -1, seat);
                    break;
                case GrowthAction.Sell:
                case GrowthAction.Buy:
                    if (!actor || m.run == null || LanWorld.Away(m.seat) || !Merchant.Near(new Vector2(actor.Body.x, actor.Body.depth))) return false;
                    if ((GrowthAction)request.action == GrowthAction.Buy)
                    {
                        if (!StudyResource.Valid(request.value) || !m.run.Spend(Merchant.BuyPrice)) return false;
                        updated.Add(request.value, 1);
                    }
                    else
                    {
                        if (!updated.Take(request.value, 1)) return false;
                        m.run.AddCurrency(Merchant.SellPrice);
                    }
                    break;
                default: return false;
            }
            m.growth = updated;
            if (!Commit())
            {
                m.growth = previous;
                if (m.run != null && m.run.Currency != currency) m.run.AddCurrency(currency - m.run.Currency);
                if (dropped != null) active.drops.Remove(dropped);
                return false;
            }
            SkillRebind.Ask(actor, updated);
            return true;
        }

        static ResourceDrop AddDrop(int resource, int amount, float x, float depth, int owner, int lockSeat = -1)
        {
            if (active == null || !StudyResource.Valid(resource) || amount <= 0) return null;
            active.drops ??= new List<ResourceDrop>();
            var drop = new ResourceDrop { id = active.nextDrop++, resource = resource, amount = amount, x = x, depth = depth,
                owner = owner, lockSeat = lockSeat, room = NodeKey };
            active.drops.Add(drop);
            dirty = true;
            return drop;
        }

        // Each kill fills every online player's own meter; whatever comes out lands where the enemy fell, for that player only.
        static void DropForKill(Enemy enemy)
        {
            if (DeveloperSkillAccess.LocalStudy || Occupies || enemy.studyWorth <= 0f) return;
            int resource = StudyDrops.ResourceOf(enemy.clipPrefix);
            foreach (var m in Roster)
            {
                if (!Online(m)) continue;
                int n = PrepareGrowth(m).Meter(resource, enemy.studyWorth);
                for (int i = 0; i < n; i++)
                    AddDrop(resource, 1, enemy.Body.x + (i - (n - 1) * .5f) * .45f, enemy.Body.depth, m.seat);
            }
        }

        static void DropForClear(NodeKind kind)
        {
            if (DeveloperSkillAccess.LocalStudy || Occupies || !StudyDrops.ClearPaysTexts(kind)) return;
            foreach (var m in Roster)
            {
                var actor = !Online(m) ? null : m.run?.Player ? m.run.Player : LanWorld.ForSeat(m.seat);
                if (!actor) continue;
                PrepareGrowth(m);
                AddDrop(StudyResource.Texts, StudyDrops.ClearTexts, actor.Body.x + actor.Facing * 1.2f, actor.Body.depth, m.seat);
            }
        }

        // Host: walking over a pile puts it in that player's backpack. A pile someone just dropped waits until they step away.
        static void CollectDrops()
        {
            if (active?.drops == null || active.drops.Count == 0 || DeveloperSkillAccess.LocalStudy) return;
            string room = NodeKey;
            bool changed = false;
            foreach (var m in Roster)
            {
                if (!Online(m) || m.growth == null || m.run == null || !m.run.Player || !m.run.Player.IsAlive || LanWorld.Away(m.seat)) continue;
                var body = m.run.Player.Body;
                for (int i = active.drops.Count - 1; i >= 0; i--)
                {
                    var d = active.drops[i];
                    if (d == null || d.room != room || (d.owner >= 0 && d.owner != m.seat)) continue;
                    bool near = StudyDrops.Near(body, d.x, d.depth);
                    if (d.lockSeat == m.seat) { if (!near) { d.lockSeat = -1; dirty = true; } continue; }
                    if (!near) continue;
                    m.growth.Add(d.resource, d.amount);
                    active.drops.RemoveAt(i);
                    m.run.Player.Signal('r', d.resource);   // the seat's backpack counter bumps (LevelHud), no words
                    GameAudio.Pickup(m.run.Player);
                    changed = true;
                }
            }
            if (changed) Commit();
        }
    }
}
