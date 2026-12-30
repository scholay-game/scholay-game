#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario walkout` (总台 12-24 「谁离开房间，谁的随从当场退场，召唤技能马上能再用」): the party goes into chapter 1's second
    // maze room by a vote; there each seat in turn calls all its summons and a follower, the seat after it calls one too, and
    // the first walks back through the door alone. Its own are off every screen at once, the other's stay, its summon moves are
    // ready; it walks back to the party and calls again, and every machine sees it. The host judges the summons themselves,
    // each machine what its own screen shows (by the pictures' names). With --shots, every machine saves each moment.
    public sealed partial class LanPlaytest
    {
        const float WoGone = .7f;   // a guest's copy may take a moment on the way (the snapshots run a little behind)
        bool woBegun, woOver;
        int woReports;
        readonly List<(SpriteRenderer sr, string name)> woPictures = new();

        static string WoArt(string hero) => "summon-" + hero switch { "gorilla" => "buck", "giraffe" => "yami", "zebra" => "relie", _ => hero } + "-";
        int WoSeen(string hero) { LanWorld.TestSharedSprites(woPictures); string art = WoArt(hero); return woPictures.Count(p => p.name.StartsWith(art, StringComparison.Ordinal)); }

        void HandleWalkOut(int sender, string kind, string payload)
        {
            if (kind == "qa/wo-look" && !LanSession.IsHost) StartCoroutine(WoLook(payload));
            else if (kind == "qa/wo-saw" && LanSession.IsHost)
            {
                Debug.Log($"[LanTest] walkout: seat {sender}: {payload}");
                if (payload.StartsWith("ok", StringComparison.Ordinal)) woReports++; else Fail($"walkout on seat {sender}: {payload}");
            }
        }

        /// "moment|walker's hero|the other's hero|walker's seat"
        IEnumerator WoLook(string what)
        {
            var part = what.Split('|');
            string moment = part[0], hero = part[1], mate = part[2];
            bool walker = LanSession.LocalSeat == int.Parse(part[3]);
            string verdict = null;
            if (moment == "left")
            {
                yield return new WaitForSecondsRealtime(WoGone);
                int most = 0, others = 0;
                for (float until = Time.realtimeSinceStartup + 1.2f; Time.realtimeSinceStartup < until;)
                {
                    most = Mathf.Max(most, WoSeen(hero)); others = Mathf.Max(others, WoSeen(mate));
                    yield return null;
                }
                if (most > 0) verdict = $"{most} of {hero}'s summons still on this screen after it left";
                else if (!walker && others == 0) verdict = $"{mate}'s summon went too";
                else if (walker && others > 0) verdict = $"{mate}'s summon shows in the other room";
            }
            else
            {   // both on screen (before it goes), or its own again (after it came back)
                bool both = false;
                for (float until = Time.realtimeSinceStartup + 3f; !both && Time.realtimeSinceStartup < until;)
                {
                    both = WoSeen(hero) > 0 && (moment == "again" || WoSeen(mate) > 0);
                    yield return null;
                }
                if (!both) verdict = $"{hero}: {WoSeen(hero)}, {mate}: {WoSeen(mate)} pictures of summons, one of them missing";
            }
            if (shots != null) { SaveScreen($"walkout-{hero}-{moment}-seat{LanSession.LocalSeat}.png"); WriteShots(); }
            string said = $"{(verdict == null ? "ok" : "WRONG")} {hero} {moment} (walker's screen: {walker}) {verdict}";
            if (LanSession.IsHost) { Debug.Log("[LanTest] walkout: host: " + said); if (verdict == null) woReports++; else Fail("walkout on the host: " + said); }
            else LanSession.SendHost("qa/wo-saw", said);
        }

        /// Every machine looks; back once all of them have said what they saw.
        IEnumerator WoAll(string moment, PlayerController hero, PlayerController mate)
        {
            string what = $"{moment}|{hero.Def.id}|{mate.Def.id}|{hero.LanSeat}";
            woReports = 0;
            LanSession.Broadcast("qa/wo-look", what);
            StartCoroutine(WoLook(what));
            float until = Time.realtimeSinceStartup + 9f;
            while (woReports < count) { if (Time.realtimeSinceStartup > until) { Fail($"walkout {moment}: only {woReports} of {count} machines answered"); yield break; } yield return null; }
        }

        void WalkOutTick(float now)
        {
            if (LanSession.LocalSeat != 0) { sentProof = woOver = true; return; }
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (woOver)
            {
                if (now >= nextAdvance) { nextAdvance = now + .4f; LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}"); }
                if (finishAcks.Count == count - 1) Pass();
                return;
            }
            if (woBegun) return;
            var s = LanProgress.Campaign;
            if (mazeStage < 2 || !level.Cleared || !LanProgress.CanAdvance || now - roomAt < 2.5f) { MazeHost(now, level, s); return; }   // into room B, and its fight won
            if (OnLift()) return;
            woBegun = true;
            StartCoroutine(WalkOutRun(level, s));
        }

        static Skill WoSkill(PlayerController p, int stage)
        {
            string id = PracticeSkillBook.GuideId(p.Def.id, PlayerController.SummonSlot, stage);
            return p.Kit is YamiKit yami ? yami.TestSkill(id) : p.Kit.PracticeSkill(id);
        }

        IEnumerator WoCast(PlayerController p, int stage)
        {
            var skill = WoSkill(p, stage);
            for (float t = 0f; t < 6f && p.State != PlayerState.Free; t += Time.deltaTime) yield return null;
            if (skill == null || !p.UseSkillForTest(skill)) { Fail($"walkout: {p.Def.id}'s summon {stage} was refused (ready in {(skill == null ? -1f : skill.CooldownLeft):0.0}, waiting {skill?.WaitingForEnd})"); yield break; }
            for (float t = 0f; t < 4f && (p.CastingSkill != null || p.State != PlayerState.Free); t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(.25f);
        }

        IEnumerator WalkOutRun(LevelDirector level, CampaignState s)
        {
            var back = (CampaignState.MazeSide)s.mazeEnteredBy;
            for (int seat = 0; seat < count; seat++)
            {
                Gather();
                var p = LanWorld.ForSeat(seat); var mate = LanWorld.ForSeat((seat + 1) % count);
                if (!p || !mate) { Fail("walkout: a seat without a hero"); yield break; }
                foreach (var hero in new[] { p, mate }) hero.Kit.LeaveRoom();   // the turn before left its own
                // 牛犀犀 has one out at a time; 召唤之门 takes the pack back in, so 热烈 leaves with the lion and the dogs
                foreach (int stage in p.Kit is RhinoKit ? new[] { 2 } : p.Kit is WizardKit ? new[] { 1, 2 } : new[] { 1, 2, 3 }) yield return WoCast(p, stage);
                p.Kit.AddFollower(null);
                yield return WoCast(mate, 2);
                int had = SummonWalkCheck.Of(p).Count(), followers = p.Kit.Followers;
                if (had == 0 || followers == 0 || !SummonWalkCheck.Of(mate).Any()) { Fail($"walkout: {p.Def.id} has {had} summons and {followers} followers before it goes"); yield break; }
                yield return WoAll("before", p, mate);
                if (finishing) yield break;

                var door = LevelDirector.MazeDoorSpot(back);
                p.Teleport(door.x, door.y, 1f);
                for (float t = 0f; !LanWorld.Away(seat); t += Time.unscaledDeltaTime) { if (t > 6f) { Fail($"walkout: seat {seat} did not walk out"); yield break; } yield return null; }
                int left = SummonWalkCheck.Of(p).Count(), kept = SummonWalkCheck.Of(mate).Count();
                string waits = string.Join(" ", Enumerable.Range(0, 4).Select(i => WoSkill(p, i)).Where(k => k != null && !k.passive && (k.WaitingForEnd || k.CooldownLeft > 0f)).Select(k => $"{k.id} {k.CooldownLeft:0.0}"));
                Debug.Log($"[LanTest] walkout: {p.Def.id} had {had} summons and {followers} followers; the frame it left {left}, {mate.Def.id}'s {kept}, not ready: {(waits == "" ? "none" : waits)}");
                if (left > 0 || p.Kit.Followers > 0 || kept == 0 || waits != "") { Fail($"walkout: {p.Def.id} left with {left} summons and {p.Kit.Followers} followers behind, {mate.Def.id} kept {kept}, not ready: {waits}"); yield break; }
                yield return WoAll("left", p, mate);
                if (finishing) yield break;
                if (SummonWalkCheck.Of(p).Any()) { Fail($"walkout: something of {p.Def.id}'s came out after it had left"); yield break; }

                for (float t = 0f; SkyLift.Holding(p) && t < 8f; t += Time.unscaledDeltaTime) yield return null;
                var home = LevelDirector.MazeDoorSpot(CampaignState.Opposite(back));
                p.Teleport(home.x, home.y, 1f);
                for (float t = 0f; LanWorld.Away(seat); t += Time.unscaledDeltaTime) { if (t > 6f) { Fail($"walkout: seat {seat} did not come back"); yield break; } yield return null; }
                yield return null;
                for (float t = 0f; SkyLift.Holding(p) && t < 8f; t += Time.unscaledDeltaTime) yield return null;
                Gather();
                yield return new WaitForSeconds(.3f);
                yield return WoCast(p, p.Kit is WizardKit ? 1 : 3);
                for (float t = 0f; !SummonWalkCheck.Of(p).Any() && t < 4f; t += Time.deltaTime) yield return null;   // 巴克 blows first
                if (!SummonWalkCheck.Of(p).Any()) { Fail($"walkout: back with the party {p.Def.id}'s summon did not come"); yield break; }
                yield return WoAll("again", p, mate);
                if (finishing) yield break;
            }
            woOver = true;
        }
    }
}
#endif
