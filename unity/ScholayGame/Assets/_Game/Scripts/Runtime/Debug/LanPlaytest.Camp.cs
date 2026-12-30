#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    // `--scenario camp` (整张营地, 12-20): the painted camp with everyone in it. The host sends the heroes to far corners of
    // the camp; every machine checks that its own camera goes with its own hero, stays inside the painting and shows the
    // hero, and that a key held toward the river does not take a guest's hero across it, on its screen or the host's. Then
    // each machine presses E for itself on a landing: one of them steps off again (that must take its boarding back), nobody
    // leaves before the countdown has read through, and the whole party arrives in the next room together.
    public sealed partial class LanPlaytest
    {
        static readonly (float x, float y)[] CampCorners = { (900, 2060), (6120, 1120), (1060, 715), (7100, 1200) };   // seat 1 by the river
        readonly HashSet<int> cpSeen = new();
        int cpStage;
        float cpAt, cpVoteAt;
        bool cpSawVote, cpOff;

        void HandleCamp(int sender, string kind, string payload)
        {
            if (kind == "qa/camp-look" && !LanSession.IsHost) StartCoroutine(CampLook());
            else if (kind == "qa/camp-board" && !LanSession.IsHost) StartCoroutine(CampBoard());
            else if (kind == "qa/camp-done" && LanSession.IsHost)
            {
                Debug.Log($"[LanTest] camp: seat {sender}: {payload}");
                if (!payload.StartsWith("ok", StringComparison.Ordinal)) Fail($"camp on seat {sender}: {payload}");
                else cpSeen.Add(sender);
            }
        }

        void CampTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal != 0)
            {
                if (rooms == 1 && level.ShownVote != null && level.ShownVote.SlotOf(CampPad.Target) >= 0) cpSawVote = true;
                if (rooms == 2 && !sentProof)
                {
                    if (!cpSawVote) { Fail("this guest never saw the boarding count down"); return; }
                    sentProof = true; LanSession.SendHost("qa/proof", "");
                }
                return;
            }
            if (now - roomAt < 2.5f) return;
            switch (cpStage)
            {
                case 0:
                    if (!Camp.Here) { Fail("the test did not begin in the painted camp"); return; }
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && LanWorld.ForSeat(slot.seat) is PlayerController p)
                        {
                            var at = RoomSpace.Walk.Nearest(Camp.At(CampCorners[slot.seat].x, CampCorners[slot.seat].y));
                            p.Teleport(at.x, at.y, 1f);
                        }
                    cpAt = now; cpStage = 1;
                    return;
                case 1:
                    if (now - cpAt < 2.5f) return;
                    LanSession.Broadcast("qa/camp-look", "");
                    StartCoroutine(CampLook());
                    cpStage = 2; cpAt = now;
                    return;
                case 2:
                    if (cpSeen.Count < count) { if (now - cpAt > 25f) Fail("a machine never reported its view of the camp"); return; }
                    foreach (var slot in LanSession.Slots)
                        if (slot.online && LanWorld.ForSeat(slot.seat) is PlayerController p) CampPad.TestBoard(p, press: false);
                    cpSeen.Clear(); cpStage = 3; cpAt = now;
                    return;
                case 3:
                    if (now - cpAt < 2f) return;
                    if (level.Completed || rooms != 1) { Fail("standing on the landings took the party away without E"); return; }
                    LanSession.Broadcast("qa/camp-board", "");
                    StartCoroutine(CampBoard());
                    cpStage = 4; cpAt = now;
                    return;
                case 4:
                    if (rooms == 1)
                    {
                        if (now - cpAt > 30f) { Fail("the party never left the camp"); return; }
                        int aboard = 0;
                        foreach (var slot in LanSession.Slots)
                            if (slot.online && LanWorld.ForSeat(slot.seat) is PlayerController p && CampPad.Aboard(p)) aboard++;
                        if (aboard == count && cpVoteAt == 0f) { cpVoteAt = now; Debug.Log($"[LanTest] camp: all {count} aboard {now - cpAt:F1} s after the word"); }
                        if (cpVoteAt > 0f && !cpOff && aboard == count - 1)
                        {
                            cpOff = true;
                            Debug.Log($"[LanTest] camp: the last one walked off the landing: {aboard} aboard");
                        }
                        return;
                    }
                    if (!cpOff) { Fail("walking off the landing did not take the boarding back"); return; }
                    if (cpVoteAt == 0f) { Fail("the party left before everyone was aboard"); return; }
                    Debug.Log($"[LanTest] camp: everyone is in {LanWorld.RoomId}, {roomAt - cpVoteAt:F1} s after the last one boarded");
                    cpStage = 5;
                    return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                sentProof = true;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        void CampReport(string what)
        {
            if (LanSession.IsHost) HandleCamp(0, "qa/camp-done", what); else LanSession.SendHost("qa/camp-done", what);
        }

        /// This machine's hero as it knows it, in the painting's pixels.
        static Vector2 CampPixels(out Vector2 at)
        {
            LanWorld.TrySeatState(LanSession.LocalSeat, out var p, out _, out _);
            at = new Vector2(p.x, p.y);
            return new Vector2((at.x - RoomSpace.StandardMinX) * 100f, (RoomSpace.StandardTop - DepthBody.ScreenY(at.y)) * 100f);
        }

        IEnumerator CampLook()
        {
            int seat = LanSession.LocalSeat;
            var cam = Camera.main;
            var px = CampPixels(out var at);
            float h = cam.orthographicSize, w = h * cam.aspect;
            var c = cam.transform.position;
            bool near = Vector2.Distance(px, new Vector2(CampCorners[seat].x, CampCorners[seat].y)) < 200f;
            bool inside = c.x - w >= RoomSpace.MinX - .05f && c.x + w <= RoomSpace.MaxX + .05f && c.y - h >= RoomSpace.Bottom - .05f && c.y + h <= RoomSpace.Top + .05f;
            bool shown = Mathf.Abs(at.x - c.x) < w - .5f && Mathf.Abs(DepthBody.ScreenY(at.y) + .8f - c.y) < h - .5f;
            string look = $"hero at {px.x:F0},{px.y:F0}, camera {c.x:F1},{c.y:F1}";
            if (shots != null) SaveScreen($"camp-corner-seat{seat}.png");
            if (!near || !inside || !shown) { CampReport($"wrong view: {look} (near {near}, inside {inside}, shown {shown})"); yield break; }
            if (seat == 1)
            {   // held toward the river: both this copy and the host's hero stay on the bank
                using var devices = new TestDevices("camp river");
                float far = px.x;
                for (float until = Time.unscaledTime + 2.5f; Time.unscaledTime < until;)
                {
                    InputSystem.QueueStateEvent(devices.kb, new KeyboardState(UnityEngine.InputSystem.Key.D));
                    far = Mathf.Max(far, CampPixels(out _).x);
                    far = Mathf.Max(far, (LanCampHeroX() - RoomSpace.StandardMinX) * 100f);
                    yield return null;
                }
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
                yield return null; yield return null;
                if (far > 6330f) { CampReport($"the river let seat 1 through to {far:F0}"); yield break; }
                look += $", the river held it at {far:F0}";
            }
            CampReport("ok: " + look);
        }

        /// Where this machine draws its own hero (it walks ahead of the host's word).
        static float LanCampHeroX()
        {
            var lan = FindFirstObjectByType<LanWorld>();
            return lan ? lan.ViewX : RoomSpace.StandardMinX;
        }

        IEnumerator CampBoard()
        {
            int seat = LanSession.LocalSeat;
            yield return new WaitForSecondsRealtime(.3f + seat * .5f);
            if (shots != null) SaveScreen($"camp-pad-seat{seat}.png");
            using var devices = new TestDevices("camp board");
            yield return PressE(devices);
            if (seat != count - 1) yield break;
            // the last one walks off the landing again, and comes back when the others have waited a moment
            yield return new WaitForSecondsRealtime(.4f);
            for (float until = Time.unscaledTime + .9f; Time.unscaledTime < until;)
            {
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState(UnityEngine.InputSystem.Key.S)); yield return null;
            }
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return new WaitForSecondsRealtime(.6f);
            for (float until = Time.unscaledTime + 1.5f; Time.unscaledTime < until && CampPixels(out _).y > 925f;)
            {
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState(UnityEngine.InputSystem.Key.W)); yield return null;
            }
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return new WaitForSecondsRealtime(.2f);
            yield return PressE(devices);
        }
    }
}
#endif
