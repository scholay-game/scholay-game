#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario summons`: the co-op camp with every seat's summons on the far bank of the river (SummonWalkCheck, on the
    // host, which moves them all): the walkers go round by the bridge, the flyers straight over. The host names where they
    // are four times a second; each guest looks for a picture of one there on its own screen.
    public sealed partial class LanPlaytest
    {
        readonly HashSet<int> smSeen = new();
        bool smBegun, smOver;
        float smOverAt;
        int smAsked, smFound;
        string smFirstLost;
        Vector3[] smAt;

        void HandleSummons(int sender, string kind, string payload)
        {
            if (kind == "qa/sm-at" && !LanSession.IsHost)
            {
                // where they were half a step ago: the copies on a guest run behind the host
                if (smAt != null) SummonsLook(smAt);
                var parts = payload.Split('|', StringSplitOptions.RemoveEmptyEntries);
                smAt = new Vector3[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    var xy = parts[i].Split(',');
                    smAt[i] = new Vector3(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture), 0f);
                }
            }
            else if (kind == "qa/sm-end" && !LanSession.IsHost)
            {
                sentProof = true;
                LanSession.SendHost("qa/sm-done", smAsked > 40 && smFound >= smAsked * .9f
                    ? $"ok: saw {smFound} of {smAsked}" : $"saw only {smFound} of {smAsked}, first lost {smFirstLost}");
            }
            else if (kind == "qa/sm-done" && LanSession.IsHost)
            {
                Debug.Log($"[LanTest] summons: seat {sender}: {payload}");
                if (!payload.StartsWith("ok", StringComparison.Ordinal)) Fail($"summons on seat {sender}: {payload}");
                else smSeen.Add(sender);
            }
        }

        static readonly List<(SpriteRenderer sr, string name)> smPictures = new();

        void SummonsLook(Vector3[] at)
        {
            LanWorld.TestSharedSprites(smPictures);
            foreach (var spot in at)
            {
                smAsked++;
                bool there = false;
                foreach (var (sr, _) in smPictures)
                {
                    var p = sr.transform.position;
                    if (Mathf.Abs(p.x - spot.x) < 1.6f && Mathf.Abs(p.y - spot.y) < 2f) { there = true; break; }
                }
                if (there) smFound++; else smFirstLost ??= $"{spot.x:F1},{spot.y:F1}";
            }
        }

        void SummonsTick(float now)
        {
            if (ordinal != 0 || now - roomAt < 2.5f) return;
            if (!smBegun)
            {
                if (!Camp.Here) { Fail("the test did not begin in the painted camp"); return; }
                smBegun = true;
                var heroes = new List<PlayerController>();
                foreach (var slot in LanSession.Slots)
                    if (slot.online && LanWorld.ForSeat(slot.seat) is PlayerController p) heroes.Add(p);
                StartCoroutine(SummonsRun(heroes));
                return;
            }
            if (!smOver || smSeen.Count < count - 1) { if (smOver && now - smOverAt > 15f) Fail("a guest never said what it saw"); return; }
            if (now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        IEnumerator SummonsRun(List<PlayerController> heroes)
        {
            var run = StartCoroutine(SummonsTell(heroes));
            yield return SummonWalkCheck.Run(heroes, (ok, what) =>
            {
                Debug.Log($"[LanTest] summons: {(ok ? "ok" : "FAIL")} {what}");
                if (!ok) Fail("summons: " + what);
            });
            StopCoroutine(run);
            LanSession.Broadcast("qa/sm-end", "");
            smOver = true; smOverAt = Time.unscaledTime;
        }

        IEnumerator SummonsTell(List<PlayerController> heroes)
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(.25f);
                var text = new System.Text.StringBuilder();
                foreach (var p in heroes)
                    foreach (var b in SummonWalkCheck.Of(p))
                    {
                        var at = Floor.Point(b.at.x, b.at.y);
                        text.Append(string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2}|", at.x, at.y));
                    }
                if (text.Length > 0) LanSession.Broadcast("qa/sm-at", text.ToString());
            }
        }
    }
}
#endif
