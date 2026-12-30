using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// -campaign-rides (with -campaign-real, hero 0): 牛犀犀 knows his three vehicles from the first room on, CampaignBot fights from
    /// them, and he leaves every cleared maze room aboard one if it gets him to the door. In the next room he must stand on the
    /// floor, drawn and free, with nothing left of the vehicle. The report counts what happened with each; the run fails if one of
    /// them was never called, boarded, left, ridden to its end, taken through a door or into a boss's room, and on any error logged.
    public partial class CampaignAutopilot
    {
        bool rides;
        int throughDoor = -1;
        readonly int[] throughDoors = new int[3], doorMissed = new int[3];
        readonly Dictionary<string, int> logged = new();

        void BeginRides()
        {
            rides = CampaignBot.Rides = real && hero == 0 && Option(Rides, "-campaign-rides");
            if (!rides) return;
            CampaignBot.ClearRides();
            Application.logMessageReceived += NoteError;
        }

        /// Each chapter's boss is fought once from the vehicles, however many defeats the way there cost.
        readonly HashSet<int> bossRidden = new();
        bool FirstRideAtBoss(LevelDirector d) => d.CampaignBoss && bossRidden.Add(CampaignState.Current.chapter);

        void NoteError(string text, string stack, LogType type)
        {
            if (type is not (LogType.Exception or LogType.Error or LogType.Assert)) return;
            string line = text.Split('\n')[0] + (string.IsNullOrEmpty(stack) ? "" : " @ " + stack.Split('\n')[0]);
            logged.TryGetValue(line, out int n); logged[line] = n + 1;
        }

        void LearnRides(LevelDirector d, string tag)
        {
            var growth = d.SoloGrowth;
            if (growth == null) { Fail($"{tag}: no solo growth (developer skills are on)"); return; }
            bool any = false;
            for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
                if (growth.levels[RunSkillGrowth.Node(0, stage)] <= 0) { growth.levels[RunSkillGrowth.Node(0, stage)] = 1; any = true; }
            for (int stage = 1; stage < RunSkillGrowth.Stages; stage++) any |= growth.PlaceKey(stage - 1, RunSkillGrowth.Node(0, stage));   // on keys 1-3
            if (any) d.Player.BindRunSkills(growth);
            foreach (var id in CampaignBot.RideIds)
            {
                bool there = false;
                if (d.Player.Skills != null) foreach (var skill in d.Player.Skills) there |= skill != null && skill.id == id;
                if (!there) { Fail($"{tag}: {id} is not on the skill row"); return; }
            }
        }

        /// Into whichever of them is out or ready, and to the door in it; on foot if it cannot get there.
        IEnumerator RideThroughDoor(LevelDirector d, Vector2 spot, string tag)
        {
            var p = d.Player;
            RhinoMachines.LeaveSeat(p);
            p.Teleport(LevelDirector.MidX, DepthBody.MaxDepth * .45f, 1f);   // clear of the door he came in by
            int ride = CampaignBot.RideOut(p);
            for (int k = 0; ride < 0 && k < 3; k++)
            {
                int next = (System.Array.IndexOf(throughDoors, Mathf.Min(throughDoors)) + k) % 3;   // the one that has gone through the fewest doors
                if (!CampaignBot.Call(p, next)) continue;
                for (float t = 0f; t < 3f && d && CampaignBot.RideOut(p) < 0; t += Time.deltaTime) yield return null;
                ride = CampaignBot.RideOut(p);
            }
            if (!d || d.Completed || ride < 0 || !p.TryGetComponent<RhinoMachines>(out var kit)) yield break;
            CampaignBot.Called[ride]++;
            float pressed = -9f;
            for (float t = 0f; t < 14f && d && !d.Completed && p && kit && CampaignBot.RideOut(p) == ride && kit.VehicleSecondsLeft > .1f; t += Time.deltaTime)
            {
                p.autoMove = Vector2.zero; p.autoHolds = 0;
                if (!RhinoMachines.OnVehicle(p))
                {
                    if (Time.time > pressed + .6f && p.State == PlayerState.Free)
                    {
                        if (RhinoMachines.InteractionHint(p) == null) p.Teleport(kit.VehiclePosition.x, Mathf.Max(DepthBody.MinDepth, kit.VehiclePosition.y - .2f), 1f);
                        if (RhinoMachines.TryInteract(p)) { pressed = Time.time; CampaignBot.Boarded[ride]++; }
                    }
                }
                else
                {
                    bool steers = true;
                    if (kit.ThopterNow is { aloft: false }) p.autoHolds = 1 << RhinoMachines.JumpControl;
                    if (kit.BusNow is { driven: false } bus)
                    {
                        steers = false;
                        float end = spot.x < bus.at.x ? -1f : 1f;
                        if (bus.spot.x * end < 2.4f) p.autoMove = new Vector2(end, 0f);
                        else if (Time.time > pressed + .6f && RhinoMachines.TryInteract(p)) pressed = Time.time;
                    }
                    float dx = Mathf.Abs(spot.x - LevelDirector.MidX) > 2f ? Mathf.Sign(spot.x - LevelDirector.MidX) : spot.x - p.X, dy = (Mathf.Abs(spot.x - LevelDirector.MidX) > 2f || Mathf.Abs(dx) > 1f ? DepthBody.MaxDepth * .45f : spot.y) - p.Depth;   // clear of the other doors on the way
                    if (steers) p.autoMove = new Vector2(Mathf.Abs(dx) > .12f ? Mathf.Clamp(dx, -1f, 1f) : 0f, Mathf.Abs(dy) > .08f ? Mathf.Clamp(dy * 2f, -1f, 1f) : 0f);
                }
                yield return null;
            }
            if (p) { p.autoMove = Vector2.zero; p.autoHolds = 0; }
            bool gone = !d || d.Completed;
            if (gone) { throughDoors[ride]++; throughDoor = ride; }
            else { doorMissed[ride]++; if (p) RhinoMachines.LeaveSeat(p); }
            Debug.Log($"[CampaignRides] {tag}: {CampaignBot.RideNames[ride]} {(gone ? "through the door" : $"did not get to the door at {spot.x:0.0},{spot.y:0.0}: he is at {(p ? p.X : 0f):0.0},{(p ? p.Depth : 0f):0.0}")}");
        }

        void CheckRideArrival(LevelDirector d, string tag)
        {
            int ride = throughDoor; throughDoor = -1;
            if (ride < 0) return;
            var p = d.Player;
            string wrong = "";
            if (RhinoMachines.OnVehicle(p)) wrong += " still aboard";
            if (CampaignBot.RideOut(p) >= 0) wrong += " the vehicle came along";
            if (p.Body.seatLift != 0f || p.Body.deckLift != 0f) wrong += $" lifted {p.Body.seatLift:0.00}/{p.Body.deckLift:0.00}";
            foreach (var sr in p.View.GetComponentsInChildren<SpriteRenderer>(true)) if (sr.forceRenderingOff) { wrong += " hidden"; break; }
            foreach (var skill in p.Skills) if (skill != null && skill.id == CampaignBot.RideIds[ride] && skill.WaitingForEnd) wrong += " its skill still waits for it";
            if (wrong != "") Fail($"{tag}: after riding in with the {CampaignBot.RideNames[ride]}:{wrong}");
        }

        void ReportRides()
        {
            Application.logMessageReceived -= NoteError;
            CampaignBot.Rides = false;
            for (int i = 0; i < 3; i++)
            {
                log.AppendLine($"RIDE {CampaignBot.RideNames[i]}: called {CampaignBot.Called[i]}, boarded {CampaignBot.Boarded[i]}, got off half-way {CampaignBot.GotOff[i]}, " +
                               $"fell apart under him {CampaignBot.FellAboard[i]} / empty or left behind {CampaignBot.FellEmpty[i]}, through a door {throughDoors[i]} (not reached {doorMissed[i]}), " +
                               $"in a boss's room {CampaignBot.InBoss[i]}, never got to it {CampaignBot.NotReached[i]}, {CampaignBot.Aboard[i]:0} s aboard in fights");
                if (CampaignBot.Boarded[i] == 0 || CampaignBot.GotOff[i] == 0 || CampaignBot.FellAboard[i] == 0 || throughDoors[i] == 0 || CampaignBot.InBoss[i] == 0)
                    Fail($"the {CampaignBot.RideNames[i]} was not boarded, left, ridden to its end, through a door and in a boss's room");
            }
            log.AppendLine($"RIDE healed {CampaignBot.Healed} times instead of falling");
            foreach (var pair in logged) log.AppendLine($"LOGGED x{pair.Value} {pair.Key}");
        }
    }
}
