#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario windup` (two players; 待定清单 5 第 15、16、22–26 条): in the first maze room the host has each kind of
    // enemy wind up in turn (WindupFilm.Stage); both machines film what they show and play (--shots <dir>: seat0, seat1)
    // and the guest's flashes by colour, rifts and wind-up sounds must be the host's.
    public sealed partial class LanPlaytest
    {
        WindupFilm windupFilm;
        bool windupStaged, windupEnded;
        string windupGuest;

        void HandleWindup(int sender, string kind, string payload)
        {
            if (LanSession.IsHost) { if (kind == "qa/windup-seen") windupGuest = payload; return; }
            if (sender != 0) return;
            if (kind == "qa/windup-step")
            {
                windupFilm ??= WindupFilm.Begin(System.IO.Path.Combine(shots, "seat" + ordinal));
                windupFilm.Step(payload);
            }
            if (kind == "qa/windup-end" && windupFilm)
            {
                if (scenario == "prince" && ringsAroundMe == 0) Fail("prince: no ring began around this machine's hero");
                string seen = scenario == "prince" ? PrinceSeen() : windupFilm.Report();
                windupFilm.End();
                LanSession.SendHost("qa/windup-seen", seen);
                sentProof = true;
                LanSession.SendHost("qa/proof", "");
            }
        }

        void WindupTick(float now)
        {
            LanWorld.TestInput(scenario == "prince" ? PrinceInput() : Vector2.zero);
            if (ordinal != 0) return;
            var level = FindAnyObjectByType<LevelDirector>();
            if (!level || now - roomAt < 2.5f) return;
            if (!windupStaged)
            {
                if (!LanProgress.Campaign.UsesMaze)
                {   // camp: everyone walks out to the right
                    if (!level.Cleared || !LanProgress.CanAdvance) return;
                    foreach (var slot in LanSession.Slots)
                    {
                        var actor = LanWorld.ForSeat(slot.seat);
                        if (slot.online && actor && actor.IsAlive) LevelDirector.StandAtExit(actor);
                    }
                    return;
                }
                if (!level.Cleared) { DevMode.KillAll(); return; }   // the room's own waves would walk into the film
                windupStaged = true;
                deadline = now + 260f;
                windupFilm = WindupFilm.Begin(System.IO.Path.Combine(shots, "seat0"));
                StartCoroutine(scenario == "prince" ? StagePrince(level) : StageWindups(level));
            }
            if (windupGuest == null || proofs.Count < count - 1 || now < nextAdvance) { if (finishAcks.Count == count - 1) Pass(); return; }
            if (!windupEnded)
            {
                windupEnded = true;
                if (scenario == "prince")
                {
                    bool same = windupGuest == princeHost;
                    Debug.Log($"[LanTest] prince: host {princeHost}; guest {windupGuest}");
                    if (!same) { Fail("the guest did not see his marks and lights as the host did"); return; }
                    nextAdvance = now; return;
                }
                var host = windupHost.Split(';'); var guest = windupGuest.Split(';');
                if (hitFault != null) { Fail("struck, on the host: " + hitFault); return; }
                int differ = 0;
                for (int i = 0; i < host.Length; i++)
                {
                    bool same = i < guest.Length && guest[i] == host[i];
                    if (!same) differ++;
                    Debug.Log($"[LanTest] windup: {(same ? "seen and heard as on the host" : "NOT AS ON THE HOST")}: {host[i]}{(same ? "" : "  guest " + (i < guest.Length ? guest[i] : "nothing"))}");
                }
                if (differ > 0) { Fail($"{differ} wind-ups differ on the guest"); return; }
            }
            nextAdvance = now + .3f;
            LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
        }

        string windupHost, hitFault;

        IEnumerator StageWindups(LevelDirector level)
        {
            System.Action<string> say = name =>
            {
                windupFilm.Step(name);
                LanSession.Broadcast("qa/windup-step", name);
            };
            yield return WindupFilm.StageHits(level, say);   // 挨打不泛白
            hitFault = windupFilm.HitFault();
            yield return WindupFilm.Stage(level, say);
            windupHost = windupFilm.Report();
            windupFilm.End();
            LanSession.Broadcast("qa/windup-end", "");
        }
    }
}
#endif
