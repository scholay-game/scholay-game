#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario bystanders` (7g: 没入队的主角站在空投箱旁说一两句). Fewer than four play, so the rest stand by. The host clears
    // chapter 1's entry room; the heroes nobody plays walk in and stand (by the crate when one fell, else by the exit).
    // The host sets seat 1's hero beside the first of them; that guest's machine must say the line the host's table
    // gives for the hero it heard (the nearest standing), this chapter and this room (BystanderTalk.Line).
    public sealed partial class LanPlaytest
    {
        int byStage;
        float byAt;
        int byHero = -1;
        bool byLook, bySent;

        void HandleBystanders(int sender, string kind, string payload)
        {
            if (kind == "qa/by-look" && sender == 0 && !LanSession.IsHost) { byLook = true; byAt = Time.unscaledTime; }
            else if (kind == "qa/by-said" && LanSession.IsHost)
            {
                var parts = payload.Split('|');
                Debug.Log($"[LanTest] seat {sender}: heard {CharacterDef.Roster[int.Parse(parts[0])].displayName} say 「{parts[1]}」");
                var s = LanProgress.Campaign;
                int heard = int.Parse(parts[0]);
                string want = BystanderTalk.Line(s.chapter, heard, s.Layout.roomsEntered);
                var level = FindFirstObjectByType<LevelDirector>();
                if (!level || !level.BystanderPairs.Any(p => p.Key == heard && p.Value))
                    Fail($"seat {sender} heard {heard} speak, who does not stand by on the host");
                else if (parts[1] != want)
                    Fail($"seat {sender} heard hero {heard} say 「{parts[1]}」, the host's table gives 「{want}」");
                else byStage = 3;
            }
        }

        void BystandersTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) BystandersHost(now, level, LanProgress.Campaign);
            else BystandersGuest(now);
        }

        void BystandersHost(float now, LevelDirector level, CampaignState s)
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
            if (!level.Cleared)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                            min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                byAt = now;
                return;
            }
            switch (byStage)
            {
                case 0:
                {   // they walk in and stand; then seat 1 beside the first of them
                    if (now - byAt < 4f) return;
                    var first = level.BystanderPairs.Where(p => p.Value).OrderBy(p => p.Key).FirstOrDefault();
                    if (!first.Value) { Fail($"no hero stands by after the room is clear ({count} play)"); return; }
                    byHero = first.Key;
                    var b = first.Value.GetComponent<DepthBody>();
                    var guest = LanWorld.ForSeat(1);
                    if (!guest) { Fail("seat 1 has no hero"); return; }
                    guest.Teleport(b.x - 1f, b.depth, 1f);
                    Debug.Log($"[LanTest] bystanders: {level.BystanderPairs.Count(p => p.Value)} stand by; seat 1 goes up to {CharacterDef.Roster[byHero].displayName}");
                    LanSession.Broadcast("qa/by-look", "");
                    byAt = now; byStage = 1;
                    return;
                }
                case 1:
                case 2:
                {   // keep seat 1 there (its own walking would take it back) until its machine has said the line
                    var b = level.BystanderPairs.FirstOrDefault(p => p.Key == byHero).Value;
                    var guest = LanWorld.ForSeat(1);
                    if (b && guest) { var bb = b.GetComponent<DepthBody>(); guest.Body.x = bb.x - 1f; guest.Body.depth = bb.depth; }
                    if (now - byAt > 12f) Fail("seat 1 stood by a hero, but its machine said nothing");
                    return;
                }
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        void BystandersGuest(float now)
        {
            if (!byLook || bySent) return;
            if (LanSession.LocalSeat != 1) { if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); } return; }
            if (BystanderTalk.LastHero < 0 || string.IsNullOrEmpty(BystanderTalk.LastSaid))
            {
                if (now - byAt > 12f)
                {
                    LanWorld.TrySeatState(LanSession.LocalSeat, out var at, out _, out _);
                    var lvl = FindFirstObjectByType<LevelDirector>();
                    string mine = string.Join(" ", LanWorld.Current.BystanderReplicas(lvl).Select(r => $"{r.Item1}@{r.Item2.x:0.0},{r.Item2.depth:0.0}"));
                    Fail($"this guest stood by a hero and heard nothing: at {at}, node {lvl?.Node.kind} maze {LanProgress.Campaign.UsesMaze}, bystanders [{mine}], replicas {LanWorld.Current.DescribeReplicas()}");
                }
                return;
            }
            bySent = true;
            LanSession.SendHost("qa/by-said", $"{BystanderTalk.LastHero}|{BystanderTalk.LastSaid}");
            if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
