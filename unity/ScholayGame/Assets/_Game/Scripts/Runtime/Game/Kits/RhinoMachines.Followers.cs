using UnityEngine;

namespace ScholayGame
{
    // 被动「多一个随从」for the rhino (PlayerController.AddFollower): each one is another 电子寄居蟹 of the summon core, dropping
    // in where the enemy fell. They fight like the summoned one (TickCrab) and fan out around their target (SummonSlots);
    // they go with the room. 主创 12-21: each lives
    // SkillRules.FollowerSeconds under its own FollowerFuse (lit by PlayerController.AddFollower on its Root), which
    // takes it off this list (DropFollower) and destroys it.
    internal sealed partial class RhinoMachines
    {
        const string FollowerId = "rhino.fumbo.summon.core";
        readonly System.Collections.Generic.List<Machine> followers = new();

        internal int FollowerCount { get { Prune(); return followers.Count; } }
        /// The follower AddFollower made last (its Root, where the fuse goes), for RhinoKit.LastFollower.
        internal GameObject LastFollower { get; private set; }

        /// Its fuse ran out: off the list, not disposed (the fuse destroys the object).
        internal void DropFollower(GameObject root)
        {
            followers.RemoveAll(m => !m.Root || m.Root == root);
            if (LastFollower == root) LastFollower = null;
        }

        void Prune() => followers.RemoveAll(m => !m.Root);

        internal static bool AddFollower(PlayerController player, Enemy victim)
        {
            if (!player || !player.IsAlive || player.Def?.id != "rhino" || (LanSession.Active && !LanSession.IsHost)) return false;
            var kit = player.GetComponent<RhinoMachines>();
            if (!kit) kit = player.gameObject.AddComponent<RhinoMachines>();
            var at = kit.Offset(victim ? At(victim) : kit.OwnerPosition, 0f, 0f);
            var crab = kit.NewCrab(FollowerId, at, player.Facing, RunSkillTuning.Power(player, FollowerId));
            crab.Pin();
            crab.Root.AddComponent<SummonEntrance>();
            LanVisual.Track(crab.Root.transform);
            kit.followers.Add(crab);
            kit.LastFollower = crab.Root;
            return true;
        }

        void TickFollowers(float dt)
        {
            Prune();
            int first = partner is { Kind: 0 } ? 1 : 0;   // slot 0 is the summoned one's
            for (int i = 0; i < followers.Count; i++) TickCrab(followers[i], first + i, dt);
        }

        /// The summon and the passive's crabs, off every screen at once.
        internal void SendSummonsAway()
        {
            if (partner != null && partner.Root) LanVisual.End(partner.Root.transform);
            foreach (var m in followers) if (m.Root) LanVisual.End(m.Root.transform);
            partner?.Dispose(); partner = null;
            ClearFollowers();
        }

        internal void ClearFollowers()
        {
            foreach (var m in followers) m.Dispose();
            followers.Clear();
            LastFollower = null;
        }
    }
}
