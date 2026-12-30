#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario crates` (宝箱三段动态, 12-19): in a cleared room the host drops one air-drop crate of each colour and a plate
    // of food; every machine notes the shared pictures on its own screen. The heroes open the crates, then take what lay in
    // them. The host then tells what it showed (each crate's canvas, landing, shut, opening and empty frames, the halos, the
    // shadows, the light inside) and how often it shook; every guest must have shown and felt all of it, and nothing as the
    // plain circle that stands for a name it cannot find. --shots: every machine's picture of each stage, framed alike.
    public sealed partial class LanPlaytest
    {
        const int CrateCount = 4;
        static readonly (float at, string name)[] CrateShots = { (1.9f, "1-fall"), (2.6f, "2-land"), (3.77f, "3-open"), (4.95f, "4-lie"), (5.55f, "5-take") };
        const float CratesOpenAt = 3.4f, CratesTakeAt = 5.35f, CratesEndAt = 7.25f;   // the plane passes first (PlanePass)
        static float CrateX(int i) => LevelDirector.MidX + (i - 1.5f) * 4f;

        float cratesAt = -1f, cratesCleared = -1f;
        int cratesShot, cratesShaken;
        bool cratesOpened, cratesTaken, cratesEnded;
        string cratesWanted;
        GearField cratesField;
        readonly Dictionary<string, float> cratesHeld = new();
        readonly HashSet<string> cratesLost = new();

        void HandleCrates(int sender, string kind, string payload)
        {
            if (kind == "qa/crates-go" && sender == 0 && !LanSession.IsHost) BeginCrates();
            else if (kind == "qa/crates-end" && sender == 0 && !LanSession.IsHost) cratesWanted = payload;
            else if (kind == "qa/crates-ok" && LanSession.IsHost) { proofs.Add(sender); Debug.Log($"[LanTest] crates: seat {sender}: {payload}"); }
        }

        void BeginCrates() { cratesAt = Time.realtimeSinceStartup; cratesShaken = LanWorld.TestShakes; cratesHeld.Clear(); cratesLost.Clear(); }

        // a crate's frames by what they show: single frames are gone in 70 ms, and a guest need not draw every one
        static string CrateName(string name)
        {
            const string chest = "outing-airdrop-chest-";
            if (!name.StartsWith(chest, StringComparison.Ordinal) || !int.TryParse(name.Substring(name.Length - 2), out int frame)) return VisualName(name);
            return name.Substring(chest.Length, name.Length - chest.Length - 3) + " crate " +
                (frame < 2 ? "under its canvas" : frame < 7 ? "landing" : frame == 7 ? "shut" : frame < 13 ? "opening" : "empty");
        }

        void WatchCrates(float now)
        {
            LanWorld.TestSharedSprites(visualShared);
            var circle = SpriteFactory.Get(SpriteFactory.Kind.Circle);
            visualNow.Clear();
            foreach (var (sr, name) in visualShared)
                if (string.IsNullOrEmpty(name)) continue;
                else if (ordinal != 0 && sr.sprite == circle && name != circle.name) cratesLost.Add(name);
                else
                {   // without a block of its own a thing in the room light is drawn solid, whatever its fade (seen 12-19: the flags)
                    if (ordinal != 0 && sr.sharedMaterial == ActorLighting.SharedMaterial && !sr.HasPropertyBlock()) cratesLost.Add(name + " (its fade does not count)");
                    visualNow.Add(CrateName(name));
                }
            foreach (string name in visualNow) cratesHeld[name] = cratesHeld.GetValueOrDefault(name) + Time.unscaledDeltaTime;
            if (shots == null || cratesShot >= CrateShots.Length || now - cratesAt < CrateShots[cratesShot].at) return;
            SaveScreen($"crates{CrateShots[cratesShot].name}-seat{ordinal}.png", LevelDirector.MidX);
            cratesShot++;
        }

        void CratesTick(float now)
        {
            if (ordinal == 0) { CratesHost(now); return; }
            if (cratesAt < 0f || sentProof) return;
            WatchCrates(now);
            if (cratesWanted == null) return;
            string[] fields = cratesWanted.Split('|');
            int shakes = LanWorld.TestShakes - cratesShaken;
            var missing = fields[1].Split(',').Where(name => !cratesHeld.ContainsKey(name)).ToArray();
            if (cratesLost.Count > 0) { Fail("drawn wrong here (no such picture, or no fade): " + string.Join(", ", cratesLost)); return; }
            if (missing.Length > 0) { Fail("the host drew, this machine did not: " + string.Join(", ", missing)); return; }
            if (shakes != int.Parse(fields[0])) { Fail($"felt {shakes} of the host's {fields[0]} shakes"); return; }
            sentProof = true;
            LanSession.SendHost("qa/crates-ok", $"drew all {fields[1].Split(',').Length} of the host's pictures, felt {shakes} shakes");
        }

        static GearOwned CratePiece(int seat, string q) =>
            new(DesignData.Current.gear.items.First(i => i.tier == q && i.type != "affix" && GameSprites.Get(i.icon) && GearBag.Fits(i, LanWorld.ForSeat(seat).Def.id)), "联机检查");

        void CratesHost(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level || now - roomAt < 2.5f) return;
            var s = LanProgress.Campaign;
            if (!s.UsesMaze)
            {   // camp: everyone walks out to the right
                if (!level.Cleared || !LanProgress.CanAdvance) return;
                foreach (int seat in OnlineSeats()) { var a = LanWorld.ForSeat(seat); if (a.IsAlive) LevelDirector.StandAtExit(a); }
                return;
            }
            if (cratesAt < 0f)
            {
                if (!level.Cleared)
                {
                    foreach (var enemy in Enemy.All.ToArray())
                        if (enemy && enemy.Alive)
                            DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                                min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                    cratesCleared = now;
                    return;
                }
                if (now - cratesCleared < 3f) return;   // the room's own crates are down
                foreach (int seat in OnlineSeats()) LanWorld.ForSeat(seat).Teleport(CrateX(seat) - 2f, 1f, 1f);
                cratesField = GearField.Attach(level, level.transform);
                string over = cratesField.TestPile(level.Player ? level.Player.X : CrateX(0), 1f);
                if (over != null) { Fail("crates: " + over); return; }
                LanSession.Broadcast("qa/crates-go", "");
                BeginCrates();
                for (int i = 0; i < CrateCount; i++)
                {
                    int seat = i % count;
                    cratesField.DropCrate(i, new List<GearOwned> { CratePiece(seat, new[] { "common", "elite", "epic", "legend" }[i]) }, 1, 0, CrateX(i), 2.8f,
                        LanWorld.ForSeat(seat).Def.id, seat);
                }
                cratesField.DropFood(1, LevelDirector.MidX, 3.8f);
                return;
            }
            if (cratesEnded)
            {
                if (proofs.Count < count - 1 || now < nextAdvance) { if (finishAcks.Count == count - 1) Pass(); return; }
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                return;
            }
            WatchCrates(now);
            float t = now - cratesAt;
            if (t >= CratesOpenAt && cratesField.CratesLeft > 0)   // two players open two crates each
                foreach (int seat in OnlineSeats())
                    if (cratesField.CratesOf(seat) > 0 && cratesField.NextOf(seat) is { } at) LanWorld.ForSeat(seat).Teleport(at.x - .9f, at.y, 1f);
            if (t >= CratesTakeAt && cratesField.CratesLeft == 0)
                foreach (int seat in OnlineSeats())
                    if (cratesField.NextOf(seat) is { } at) LanWorld.ForSeat(seat).Teleport(at.x, at.y, 1f);
            if (t < CratesEndAt) return;
            if (cratesField.CratesLeft > 0 || cratesField.PiecesLeft > 0) { Fail($"{cratesField.CratesLeft} crates shut and {cratesField.PiecesLeft} pieces lying at the end"); return; }
            var shown = cratesHeld.Where(x => x.Value > .2f).Select(x => x.Key).OrderBy(x => x).ToList();
            foreach (string colour in GearField.Colours)
                foreach (string part in new[] { "under its canvas", "landing", "shut", "opening", "empty" })
                    if (!cratesHeld.ContainsKey($"{colour} crate {part}")) { Fail($"the host never drew the {colour} crate {part}"); return; }
            cratesEnded = true;
            Debug.Log($"[LanTest] crates: the host drew {string.Join(", ", shown)}");
            LanSession.Broadcast("qa/crates-end", $"{LanWorld.TestShakes - cratesShaken}|{string.Join(",", shown)}");
        }
    }
}
#endif
