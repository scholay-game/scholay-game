#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario pupils` (笼中小动物, 主创 12-20): a cage stands in chapter 1's entry room (CagedPupils.TestEveryRoom). Every
    // guest must show the whole cage and its animal. The host sets seat 1's hero beside it; that guest swings its K from its
    // own machine until the cage breaks, so the host must note seat 1 as the rescuer, and every guest must show the wreck and
    // the animal running. The host clears the room; the animal goes to seat 1. The host's own hero, set at the animal's
    // side, gets no E; nor does any guest but seat 1. Seat 1 presses E twice on its machine: every guest reads both lines
    // over the animal, seat 1 alone gets one piece, and the animal is gone everywhere.
    public sealed partial class LanPlaytest
    {
        int puStage, puGuestStage;
        float puAt, puPressAt, puNext;
        string puDo = "";
        readonly System.Collections.Generic.HashSet<int> puAcks = new();
        int[] puHad;
        bool puLine1, puLine2, puWrongHint, puHint;

        void HandlePupils(int sender, string kind, string payload)
        {
            if (kind == "qa/pu" && sender == 0 && !LanSession.IsHost) { puDo = payload; puAt = puPressAt = Time.unscaledTime; puGuestStage = 0; }
            else if (kind == "qa/pu-ok" && LanSession.IsHost) { puAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: pupils {payload}"); }
        }

        void PuAsk(string what, float now) { puAcks.Clear(); LanSession.Broadcast("qa/pu", what); puAt = now; puStage++; }

        bool PuAll(float now, string what)
        {
            if (puAcks.Count >= count - 1) return true;
            if (now - puAt > 25f) Fail($"pupils: not every guest {what} ({puAcks.Count} of {count - 1})");
            return false;
        }

        static int[] PuPieces() => LanSession.Slots.Select(x => LanWorld.ForSeat(x.seat) is { } h && h ? h.Gear.worn.Count + h.Gear.pack.Count : -1).ToArray();

        void PupilsTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) PupilsHost(now, level, LanProgress.Campaign);
            else PupilsGuest(now);
        }

        void PupilsHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;
            if (!s.UsesMaze)
            {
                if (!level.Cleared || !LanProgress.CanAdvance) return;
                foreach (var slot in LanSession.Slots)
                {
                    var actor = LanWorld.ForSeat(slot.seat);
                    if (slot.online && actor && actor.IsAlive) LevelDirector.StandAtExit(actor);
                }
                return;
            }
            var pupil = CagedPupilRoom.Current ? CagedPupilRoom.Current.pupils.FirstOrDefault() : null;
            var guest = LanWorld.ForSeat(1);
            if (!pupil || !guest) { Fail("pupils: no cage in the entry room, or no seat 1"); return; }
            Dev.SetGod(true);
            switch (puStage)
            {
                case 0: PuAsk("whole", now); return;
                case 1:
                    if (!PuAll(now, "shows the whole cage")) return;
                    Debug.Log("[LanTest] pupils: every guest shows the whole cage and its animal");
                    PuAsk("smash", now); return;
                case 2:
                    if (pupil.state == CagedPupils.Caged)
                    {   // keep seat 1 beside the cage while its K comes in
                        guest.Body.x = pupil.x - 1.1f; guest.Body.depth = pupil.depth; guest.Face(1f);
                        if (now - puAt > 40f) Fail($"pupils: seat 1's K did not break the cage ({pupil.HitsLeft} blows left)");
                        return;
                    }
                    if (pupil.seat != 1) { Fail($"pupils: seat 1 broke the cage, the host notes seat {pupil.seat}"); return; }
                    Debug.Log("[LanTest] pupils: seat 1 broke the cage from its own machine and is its rescuer");
                    PuAsk("wreck", now); return;
                case 3:
                    if (!PuAll(now, "shows the wreck and the animal loose")) return;
                    Debug.Log("[LanTest] pupils: every guest shows the wreck and the animal loose");
                    puHad = PuPieces(); puAt = now; puStage++; return;
                case 4:
                    if (!level.Cleared)
                    {
                        if (pupil.Open) { Fail("pupils: it waits for a talk before the room is clear"); return; }
                        foreach (var enemy in Enemy.All.ToArray())
                            if (enemy && enemy.Alive)
                                DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                                    min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                        puAt = now;
                        return;
                    }
                    if (!pupil.Open)
                    {
                        if (now - puAt > 20f) Fail("pupils: the animal did not come to seat 1");
                        return;
                    }
                    if (Mathf.Abs(pupil.x - guest.X) > 1.6f) { Fail($"pupils: it stands {Mathf.Abs(pupil.x - guest.X):0.0} from seat 1"); return; }
                    // everyone to its side: the E is seat 1's alone
                    foreach (var h in level.Heroes) if (h) { h.Body.x = pupil.x + (h.LanSeat == 1 ? -.7f : .5f); h.Body.depth = pupil.depth; }
                    if (pupil.Hint(new Vector2(pupil.x, pupil.depth), LanWorld.ForSeat(0)) != null || RoomProp.Interact(LanWorld.ForSeat(0)))
                    { Fail("pupils: the host's hero can talk to seat 1's animal"); return; }
                    if (PuPieces().Zip(puHad, (a, b) => a != b).Any(x => x)) { puHad = PuPieces(); }   // what the fight's crate gave meanwhile
                    PuAsk("talk", now); return;
                case 5:
                    if (pupil.state != CagedPupils.Gone)
                    {
                        if (now - puAt > 30f) Fail($"pupils: seat 1 pressed E, {pupil.said} lines said, open {pupil.Open}, {Mathf.Abs(pupil.x - guest.X):0.00} apart");
                        return;
                    }
                    var have = PuPieces();
                    for (int i = 0; i < have.Length; i++)
                        if (have[i] - puHad[i] != (i == 1 ? 1 : 0))
                        {   // its gift lies by the cage until seat 1's hero, standing there, takes it (walked over: GearField.WalkOverTakes)
                            if (now - puAt > 30f) Fail($"pupils: pieces {string.Join(",", puHad)} → {string.Join(",", have)}, only seat 1 gets one");
                            return;
                        }
                    Debug.Log($"[LanTest] pupils: seat 1 alone got its piece ({CagedPupil.LastGiven?.item.id} {CagedPupil.LastGiven?.q}); pieces {string.Join(",", puHad)} → {string.Join(",", have)}");
                    if (s.PupilAt(s.MazeCell, 0).state != CagedPupils.Gone) { Fail("pupils: the save does not know it is gone"); return; }
                    puStage++; return;
                case 6:
                    if (!PuAll(now, "read both lines and saw it leave")) return;
                    if (!level.Cleared || proofs.Count < count - 1) return;
                    if (now >= nextAdvance)
                    {
                        nextAdvance = now + .4f;
                        LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                    }
                    if (finishAcks.Count == count - 1) Pass();
                    return;
            }
        }

        void PupilsGuest(float now)
        {
            if (puDo == "") return;
            var sprites = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
            bool Shows(string name) => sprites.Any(sr => LanWorld.Seen(sr) && sr.sprite.name.StartsWith("pupil-cage") && (name == "break" ? sr.sprite.name.Contains("-break-") : name == "back" ? sr.sprite.name.EndsWith("-back") : !sr.sprite.name.EndsWith("-back") && !sr.sprite.name.Contains("-break-")));
            var pupil = CagedPupilRoom.Current ? CagedPupilRoom.Current.pupils.FirstOrDefault() : null;
            float since = Time.unscaledTime - puAt;
            switch (puDo)
            {
                case "whole":
                    if (pupil && pupil.state == CagedPupils.Caged && AnimalNear(pupil, .6f) && Shows("front") && Shows("back") && !BehindBars(sprites))
                    { if (since > 20f) Fail("pupils: the animal is not between the cage's bars here"); return; }
                    if (Shows("front") && Shows("back") && pupil && pupil.state == CagedPupils.Caged && AnimalNear(pupil, .6f)) { SaveShot("pupils-whole"); PuOk("the whole cage and its animal"); }
                    else if (since > 20f) Fail($"pupils: this guest shows cage {Shows("front")} {Shows("back")}, note {(pupil ? pupil.state : -1)}, animal {pupil && AnimalNear(pupil, .6f)}");
                    return;
                case "smash":
                    if (LanSession.LocalSeat == 1)
                    {   // K tapped twice a second
                        float beat = since % .8f;
                        LanWorld.TestInput(Vector2.zero, melee: beat < .1f);
                    }
                    return;
                case "wreck":
                    LanWorld.TestInput(Vector2.zero);
                    if (Shows("break") && !Shows("front") && !Shows("back") && pupil && pupil.state == CagedPupils.Loose && pupil.seat == 1 && AnimalNear(pupil, 2.5f))
                    { SaveShot("pupils-wreck"); PuOk("the wreck and the animal loose"); }
                    else if (since > 20f) Fail($"pupils: wreck {Shows("break")}, note {(pupil ? pupil.state + " of seat " + pupil.seat : "none")}");
                    return;
                case "talk":
                    if (!pupil) { Fail("pupils: no animal in the guest's room"); return; }
                    if (pupil.state == CagedPupils.Loose && pupil.Open)
                    {
                        bool hint = pupil.Hint(new Vector2(pupil.x, pupil.depth), null) != null;
                        if (LanSession.LocalSeat == 1) puHint |= hint; else puWrongHint |= hint;
                    }
                    if (LanSession.LocalSeat == 1)   // E pressed from this machine, then again
                        LanWorld.TestInput(Vector2.zero, help: (since > 1f && since < 1.4f) || (since > 3f && since < 3.4f));
                    int ch = LanProgress.Campaign.chapter;
                    puLine1 |= pupil.Words != null && pupil.Words == CagedPupils.Line(ch, 0);
                    if (!puLine2 && pupil.Words != null && pupil.Words == CagedPupils.Line(ch, 1)) { puLine2 = true; SaveShot("pupils-gift"); }
                    if (pupil.state == CagedPupils.Gone && puLine1 && puLine2 && !AnimalNear(pupil, 6f))
                    {
                        if (puWrongHint) { Fail("pupils: this guest, not the rescuer, gets the E"); return; }
                        if (LanSession.LocalSeat == 1 && !puHint) { Fail("pupils: the rescuer's machine shows no E"); return; }
                        LanWorld.TestInput(Vector2.zero);
                        PuOk(LanSession.LocalSeat == 1 ? "E, both lines, and it left" : "no E, both lines, and it left");
                        if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
                    }
                    else if (since > 34f) Fail($"pupils: lines {puLine1} {puLine2}, state {pupil.state}, animal still here {AnimalNear(pupil, 6f)}");
                    return;
            }
        }

        void SaveShot(string name) { if (shots != null) { SaveScreen($"{name}-seat{LanSession.LocalSeat}.png"); WriteShots(); } }

        void PuOk(string what) { puDo = ""; LanSession.SendHost("qa/pu-ok", what); }

        /// This machine draws the animal in front of the far bars and behind the near ones.
        static bool BehindBars(SpriteRenderer[] sprites)
        {
            var front = sprites.FirstOrDefault(s => LanWorld.Seen(s) && CagedPupils.Cages.Contains(s.sprite.name));
            var back = sprites.FirstOrDefault(s => LanWorld.Seen(s) && CagedPupils.Cages.Any(c => s.sprite.name == c + "-back"));
            return front && back && FindObjectsByType<LayeredCharacterView>(FindObjectsSortMode.None).Any(v => v.isActiveAndEnabled && v.clip &&
                v.clip.id.StartsWith("pupil") && v.sortingOrder - 1 > back.sortingOrder && v.sortingOrder + 3 < front.sortingOrder);
        }

        /// This machine draws one of the animals near where the note says it is.
        static bool AnimalNear(CagedPupil p, float within)
        {
            foreach (var v in FindObjectsByType<LayeredCharacterView>(FindObjectsSortMode.None))
                if (v.isActiveAndEnabled && v.clip && v.clip.id.StartsWith("pupil") && v.tint.a > .02f &&
                    Mathf.Abs(v.transform.position.x - p.x) < within) return true;
            return false;
        }
    }
}
#endif
