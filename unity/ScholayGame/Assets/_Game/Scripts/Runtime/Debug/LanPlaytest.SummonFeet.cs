#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario summonfeet` (12-24, 主创「都补上」), four players: 巴克's, 雅美's and 热烈's summons run after their heroes to one side of
    // the room and back, three rounds of them. On every machine a foot on the floor must come down where it stood, each time the
    // picture changes (SummonStride.Miss): the host sends its pictures and places apart, so a guest works out the steps itself.
    public sealed partial class LanPlaytest
    {
        static readonly int[][] FeetStages = { new[] { 3, 2, 1 }, new[] { 1, 3, 2 }, new[] { 2, 2, 1 } };   // 巴克, 雅美, 热烈: what each calls in a round
        const float FeetOut = 2f, FeetRun = 3f;
        const float FeetMost = 5f;   // px of a 1080p picture
        int feetRound = -1;
        bool feetByStep;   // `guard`: told apart by how he goes, walking or running, forwards or backwards
        float feetAt = -1f;
        bool feetSent, feetEnded;
        readonly Dictionary<int, (string name, float x, float face)> feetLast = new();
        readonly Dictionary<string, List<float>> feetMissed = new();
        readonly Dictionary<int, Queue<string>> feetFrames = new();   // the last frames of each, told when a step is off
        readonly Dictionary<int, (Vector3 at, float along, float across)> feetWay = new();   // how far it has gone since its picture changed

        void HandleSummonFeet(int sender, string kind, string payload)
        {
            if (LanSession.IsHost && kind == "qa/feet") Debug.Log($"[LanTest] seat {sender} feet: {payload}");
            if (sender != 0 || kind != "qa/feet-round" || !int.TryParse(payload, out int round)) return;
            feetRound = round;
            feetAt = Time.realtimeSinceStartup;
        }

        void SummonFeetTick(float now)
        {
            if (!TryGetComponent<SummonFeetProbe>(out _)) gameObject.AddComponent<SummonFeetProbe>().check = this;
            if (LanSession.IsHost) SummonFeetHost(now);
            if (feetRound < 0) return;
            float t = now - feetAt;
            LanWorld.TestInput(new Vector2(t < FeetOut ? 0f : t < FeetOut + FeetRun ? 1f : t < FeetOut + 2f * FeetRun ? -1f : 0f, 0f));
            if (feetRound < FeetStages.Length || feetSent) return;
            feetSent = true;
            string wrong = null, seen = "";
            foreach (var (name, all) in feetMissed.OrderBy(m => m.Key))
            {
                all.Sort();
                float middle = all[all.Count / 2], most = all[(int)(all.Count * .95f)];
                seen += $"{(seen == "" ? "" : "; ")}{name} {all.Count} steps, middle {middle:0.0}, 95% within {most:0.0}, most {all[^1]:0.0}";
                if (most > FeetMost) wrong = name;
            }
            Debug.Log("[LanTest] feet: " + seen);
            if (feetMissed.Count < 9) Fail($"only {feetMissed.Count} kinds of summon ran here: {seen}");
            else if (wrong != null) Fail($"{wrong}'s feet slide here: {seen}");
            else if (!LanSession.IsHost) { LanSession.SendHost("qa/feet", seen); sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }

        void SummonFeetHost(float now)
        {
            if (feetRound >= FeetStages.Length)
            {
                if (feetSent && proofs.Count == count - 1 && now >= nextAdvance)
                {
                    nextAdvance = now + .3f;
                    LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                }
                if (feetSent && finishAcks.Count == count - 1) Pass();
                return;
            }
            if (feetRound >= 0 && now - feetAt < FeetOut + 2f * FeetRun + 1f) return;
            var level = FindAnyObjectByType<LevelDirector>();
            for (int seat = 0; seat < 4; seat++) if (!LanWorld.ForSeat(seat) || !LanWorld.ForSeat(seat).IsAlive) return;
            Enemy.AiPaused = true;
            level.ClearEnemies();
            int round = feetRound + 1;
            for (int seat = 1; seat < 4 && round < FeetStages.Length; seat++)
            {
                var hero = LanWorld.ForSeat(seat);
                hero.Teleport(LevelDirector.PlayerMinX + 4f, 1.2f + seat, 1f);
                string id = PracticeSkillBook.GuideId(hero.Def.id, PlayerController.SummonSlot, FeetStages[round][seat - 1]);
                if (!CastForm(hero, id)) { Fail($"{hero.Def.id} could not cast {id} (state {hero.State})"); return; }
                if (seat == 1 && round > 0) hero.AddFollower(null);   // 拆件猴
            }
            feetRound = round;
            feetAt = now;
            LanSession.Broadcast("qa/feet-round", round.ToString());
        }

        /// After everything is drawn: every summon whose feet are measured, against the picture it showed before.
        [DefaultExecutionOrder(9000)]
        sealed class SummonFeetProbe : MonoBehaviour
        {
            internal LanPlaytest check;
            void LateUpdate() { if (check && LanWorld.Ready) check.SampleSummonFeet(); }
        }

        static string Short(string picture)
        {
            if (string.IsNullOrEmpty(picture)) return "-";
            var parts = picture.Replace("-body_", "-").Split('-');
            return parts.Length < 2 ? picture : parts[^2] + parts[^1];
        }

        void SampleSummonFeet()
        {
            if (!feetByStep && (feetRound < 0 || feetRound >= FeetStages.Length)) return;
            foreach (var r in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.sprite || !r.sprite.name.StartsWith("summon-", System.StringComparison.Ordinal)) continue;
                if (r.GetComponentInParent<Silhouette>()) continue;   // its shadow, in the same pictures
                var id = r.GetInstanceID();
                string name = r.sprite.name;
                float x = r.transform.position.x, face = (r.flipX ? -1f : 1f) * Mathf.Sign(r.transform.lossyScale.x);
                if (!feetFrames.TryGetValue(id, out var frames)) feetFrames[id] = frames = new();
                var at = r.transform.position;
                if (!feetWay.TryGetValue(id, out var way)) way.at = at;
                float dx = at.x - way.at.x, dy = (at.y - way.at.y) / DepthBody.ScreenPerDepth(DepthBody.DepthAt(at.y));
                feetWay[id] = way = (at, way.along + Mathf.Abs(dx), way.across + Mathf.Abs(dy));
                var told = LanWorld.Current && !LanSession.IsHost ? LanWorld.Current.TestReplica(r) : default;
                frames.Enqueue(System.FormattableString.Invariant($"{Time.unscaledDeltaTime * 1000f:0}ms {dx:+0.00;-0.00} {dy:+0.00;-0.00} {Short(name)} past {told.past * 1000f:0} sent {Short(told.sent)}"));
                if (frames.Count > 9) frames.Dequeue();
                if (feetLast.TryGetValue(id, out var was) && was.name == name && was.face == face) continue;
                string who = null;
                float miss = was.name == null ? float.NaN : SummonStride.Miss(was.name, name, x - was.x, face, Mathf.Abs(r.transform.lossyScale.x), out who);
                if (float.IsPositiveInfinity(miss) && was.face == face) continue;
                feetLast[id] = (name, x, face);
                feetWay[id] = (at, 0f, 0f);
                if (way.along <= way.across * .6f) continue;   // walking in depth its feet are not measured (SummonStride.Move)
                if (was.face == face && float.IsFinite(miss) && Mathf.Abs(miss) > FeetMost)
                    Debug.Log(System.FormattableString.Invariant($"[LanTest] a step off by {miss:0.0}: round {feetRound} {Time.realtimeSinceStartup - feetAt:0.00} s, {was.name} to {name}, {x - was.x:0.00} along, scale {r.transform.lossyScale.x:0.00} | {string.Join(" | ", frames)}"));
                if (was.face != face || !float.IsFinite(miss)) continue;
                if (feetByStep)
                {
                    bool ran = was.name.Contains("-run"), runs = name.Contains("-run");
                    who += (ran == runs ? runs ? " run" : " walk" : runs ? " walk to run" : " run to walk") + ((x - was.x) * face < 0f ? ", backwards" : "");
                }
                if (!feetMissed.TryGetValue(who, out var all)) feetMissed[who] = all = new();
                all.Add(Mathf.Abs(miss));
            }
        }
    }
}
#endif
