using UnityEngine;

namespace ScholayGame
{
    // 被动「多一个随从」for the rhino (PlayerController.AddFollower): each one is another 电子牛 of the summon core, standing
    // where the enemy fell. They fight like the summoned one (light butts, 13 damage) and fan out around their target
    // (SummonSlots); they do not count down the 30 s, never drive the car, and go with the room.
    internal sealed partial class RhinoMachines
    {
        const string FollowerId = "rhino.fumbo.summon.core";
        const int FollowerKind = 0;
        readonly System.Collections.Generic.List<Machine> followers = new();

        internal int FollowerCount => followers.Count;

        internal static bool AddFollower(PlayerController player, Enemy victim)
        {
            if (!player || !player.IsAlive || player.Def?.id != "rhino" || (LanSession.Active && !LanSession.IsHost)) return false;
            var kit = player.GetComponent<RhinoMachines>();
            if (!kit) kit = player.gameObject.AddComponent<RhinoMachines>();
            var at = kit.Offset(victim ? At(victim) : kit.OwnerPosition, 0f, 0f);
            var cow = new Machine(FollowerId, "summon", FollowerKind, PetWidths[FollowerKind], at, player.Facing) { Cooldown = .2f };
            LanVisual.Track(cow.Root.transform);
            kit.followers.Add(cow);
            Pulse(at, Chem, 1.2f);
            return true;
        }

        void TickFollowers(float dt)
        {
            for (int i = 0; i < followers.Count; i++)
            {
                var m = followers[i];
                Enemy target = Closest(m.Position, 12f);
                Vector2 previous = m.Position;
                float reach = m.Width * .5f + .62f;
                if (target)
                {
                    // slot 0 is the summoned 电子牛's side; the followers take the next ones
                    var spot = SummonSlots.Around(target, i + 1, m.Position.x, reach);
                    if ((m.Position - spot).sqrMagnitude > .0025f) m.MoveTo(spot, 4.3f, dt, owner);
                    float dx = target.X - m.Position.x;
                    if (Mathf.Abs(dx) > .04f) m.Face = Mathf.Sign(dx);
                    if ((m.Cooldown -= dt) <= 0f && Vector2.Distance(m.Position, At(target)) < reach)
                    {
                        var point = Offset(m.Position, m.Face * m.Width * .30f, 0f);
                        Strike(point, .92f, .48f, 13, HitType.Light, Element.None, true);
                        m.Kick();
                        m.Cooldown = .64f;
                        GameAudio.Action(GameAudio.Cue.FamiliarSwipe, point.x);
                    }
                }
                else
                {
                    var spot = Offset(SummonSlots.Follow(owner.X, owner.Depth, owner.Facing, i + 1), 0f, 0f);
                    if (Vector2.Distance(m.Position, spot) > .35f) m.MoveTo(spot, 3.8f, dt, owner);
                }
                m.StrikeIn = target && Vector2.Distance(m.Position, At(target)) < reach ? Mathf.Max(0f, m.Cooldown) : -1f;
                m.Place(m.Position, m.Face, (m.Position - previous).sqrMagnitude > .00001f);
            }
        }

        internal void ClearFollowers()
        {
            foreach (var m in followers) m.Dispose();
            followers.Clear();
        }
    }
}
