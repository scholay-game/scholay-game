using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The vehicle route played for real (-campaign-rides, tools/unity check campaign real,hero=0,rides; 主创's list 7, section 10):
    /// 牛犀犀 calls his 扑翼机, 酸液飞弹车 and 公交车 in turn, walks up and gets in, fights from it, gets out and in again half-way,
    /// and rides it until it falls apart. This run checks the vehicles, not the difficulty: he is healed before he would fall
    /// (counted in the report), so that every room is fought. Off by default: the ledger's runs never see any of this.
    internal sealed partial class CampaignBot
    {
        internal static bool Rides;
        internal static readonly string[] RideIds = { "rhino.fumbo.ride.a", "rhino.fumbo.ride.b", "rhino.fumbo.ride.ult" };
        internal static readonly string[] RideNames = { "扑翼机", "飞弹车", "公交车" };
        /// What has happened with each of the three so far, for the report (CampaignAutopilot.Rides).
        internal static readonly int[] Called = new int[3], Boarded = new int[3], GotOff = new int[3], FellAboard = new int[3], FellEmpty = new int[3], InBoss = new int[3], NotReached = new int[3];
        internal static readonly float[] Aboard = new float[3];
        static int turn;
        internal static int Healed;

        int riding = -1;
        float nextRide, calledAt, boardedAt, fPressed;
        bool wasOn, steppedOut, walkedOff, last;

        internal static void ClearRides()
        {
            foreach (var row in new[] { Called, Boarded, GotOff, FellAboard, FellEmpty, InBoss, NotReached }) System.Array.Clear(row, 0, 3);
            System.Array.Clear(Aboard, 0, 3); turn = 0; Healed = 0;
        }

        static RhinoMachines Machines(PlayerController p) => p.TryGetComponent<RhinoMachines>(out var kit) ? kit : null;
        internal static int RideOut(PlayerController p) => Machines(p) is { } kit ? System.Array.IndexOf(RideIds, kit.VehicleId) : -1;

        /// Its row slot pressed, as a player does; false while it cools down.
        internal static bool Call(PlayerController p, int ride)
        {
            var skills = p.Skills;
            for (int i = 0; skills != null && i < skills.Count; i++)
                if (skills[i] != null && skills[i].id == RideIds[ride]) return skills[i].CooldownLeft <= 0f && p.UseSkill(i);
            return false;
        }

        /// True: the vehicle (or the way to it) had this tick.
        bool Ride()
        {
            if (p.Hp < p.maxHp * .4f && p.IsAlive) { p.Heal(); Healed++; }
            p.autoHolds = 0;
            int now = RideOut(p);
            bool on = now >= 0 && RhinoMachines.OnVehicle(p);
            if (riding >= 0 && now < 0) { if (last) FellAboard[riding]++; else FellEmpty[riding]++; riding = -1; wasOn = false; nextRide = Time.time + 1f; }
            if (now < 0)
            {
                if (p.CastingSkill != null) { Doing = "call"; return true; }   // the wind-up: he stands still for it
                if (Time.time < nextRide || p.State != PlayerState.Free || !Nearest()) return false;
                nextRide = Time.time + .5f;
                for (int k = 0; k < 3; k++)
                {
                    int ride = (turn + k) % 3;
                    if (!Call(p, ride)) continue;
                    SkillsUsed++;
                    nextRide = Time.time + 2.5f;   // the wind-up of the cast
                    Doing = "call"; return true;
                }
                return false;
            }
            var kit = Machines(p);
            if (riding != now)
            {
                riding = now; turn = now + 1; Called[now]++; calledAt = Time.time; boardedAt = 0f; steppedOut = walkedOff = wasOn = last = false;
                if (p.Level.CampaignBoss) InBoss[now]++;
            }
            if (on && !wasOn) { Boarded[now]++; boardedAt = Time.time; }
            else if (!on && wasOn && now == 2 && steppedOut && !walkedOff) { walkedOff = true; GotOff[2]++; }
            wasOn = on;
            bool over = kit.VehicleSecondsLeft <= .05f;
            if (!over) last = on;
            if (over) return false;
            if (on) Aboard[now] += Time.deltaTime;

            Collect();
            if (!on)
            {
                if (Evade()) { Doing = "evade"; return true; }
                if (Time.time - calledAt > 9f && Boarded[now] == 0 || kit.VehicleSecondsLeft < 4f) { if (boardedAt <= 0f && calledAt > 0f) { NotReached[now]++; calledAt = -1f; } return false; }
                fleeing = false; Doing = "board";
                if (p.State != PlayerState.Free) return true;
                if (RhinoMachines.InteractionHint(p) != null) { if (Time.time > fPressed + .6f && RhinoMachines.TryInteract(p)) fPressed = Time.time; }
                else p.autoMove = Safe(Toward(kit.VehiclePosition.x - p.X, kit.VehiclePosition.y - .15f - p.Depth));
                return true;
            }
            Doing = "ride";
            var foe = Nearest();
            var way = Vector2.zero;
            bool shoots = foe;
            if (!steppedOut && boardedAt > 0f && Time.time - boardedAt > (now == 1 ? 2.5f : 11f) &&   // he is knocked out of the truck long before
                 !(kit.ThopterNow is { height: > 0f }))
            {   // out of it and in again, once a ride
                if (now == 2 && !(kit.BusNow is { driven: true })) steppedOut = true;   // on the deck F takes the wheel; he walks off it below
                else if (Time.time > fPressed + .6f && RhinoMachines.TryInteract(p)) { fPressed = Time.time; steppedOut = true; if (now != 2) GotOff[now]++; return true; }
            }
            if (foe)
            {
                float dx = foe.X - p.X, side = dx > 0f ? 1f : -1f, far = Mathf.Abs(dx);
                float dy = foe.Depth - (now == 2 ? kit.VehiclePosition.y : p.Depth);
                float deep = Mathf.Abs(dy) > .25f ? Mathf.Sign(dy) : 0f;
                if (now == 0)
                {
                    if (kit.ThopterNow is { aloft: false }) p.autoHolds = 1 << RhinoMachines.JumpControl;
                    float reach = foe.isBoss ? 4f : 3f;
                    way = new Vector2(p.Facing != side || far > reach + .4f ? side : far < reach - .8f ? -side : 0f, deep);
                }
                else if (now == 1) way = new Vector2(p.Facing != side || far > 5.5f ? side : 0f, deep);
                else if (kit.BusNow is { } bus)
                {
                    float off = foe.X - bus.at.x;
                    if (bus.driven) { shoots = false; way = new Vector2(Mathf.Abs(off) > 1.2f ? Mathf.Sign(off) : 0f, deep); }
                    else if (steppedOut)
                    {   // half its time on the deck, shooting; then off the near edge and up again
                        if (!walkedOff && Time.time - boardedAt > 17f) way = new Vector2(0f, -1f);
                        else way = new Vector2(p.Facing != side || far > 3f && bus.spot.x * side < 2.6f ? side : 0f, 0f);
                    }
                    else if (Mathf.Abs(bus.spot.x) < 2.4f) { way = new Vector2(1f, 0f); shoots = false; }
                    else if (Time.time > fPressed + .6f && RhinoMachines.TryInteract(p)) fPressed = Time.time;
                }
            }
            p.autoMove = way;
            if (shoots && Time.time >= nextAttack) { nextAttack = Time.time + .12f; p.autoFirePress = true; attackPressed = Time.time; }
            return true;
        }
    }
}
