using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// What the script's notes say of a line and its rows cannot carry: a step while speaking, a look away, the camera coming
    /// close on the words that count. A cue plays along with its row and holds nothing up.
    internal sealed partial class StoryTheatre
    {
        /// (scene, row) → orders, one after the other:
        /// "push who zoom seconds", "two who whom zoom seconds" (both in the picture), "step who x depth", "turn who side",
        /// "face who whom", "hold seconds", "badge who" (in his hand), "close picture" (the thing itself, large), "lay" (the badge beside the one who lies there).
        static readonly Dictionary<(string scene, int row), string> Cues = new()
        {
            [("1-1", 49)] = "close story-prop-biscuits-big; hold 2.4",
            [("2-F-1", 6)] = "push gorilla .6 1.2; badge gorilla",
            [("2-F-1", 7)] = "close story-prop-badge-big; hold 2.6",
            [("2-F-1", 8)] = "push apeknight .6 1.8",
            [("2-F-1", 9)] = "two rhino apeknight .78 1; step rhino 1 -1.1",
            [("2-F-1", 10)] = "face zebra gorilla; step zebra .6 -.8",
            [("2-F-1", 11)] = "push gorilla .62 1.4; step gorilla .6 0",
            [("2-F-1", 12)] = "two gorilla apeknight .74 1.4",
            [("2-F-1", 13)] = "face zebra apeknight",
            [("2-F-1", 14)] = "push apeknight .58 2.4",
            [("2-F-1", 15)] = "two rhino apeknight .74 .8; step rhino .8 0",
            [("2-F-1", 16)] = "step apeknight -.7 -.4; face apeknight rhino",
            [("2-F-1", 17)] = "push apeknight .62 1.6",
            [("2-F-1", 21)] = "two giraffe apeknight .7 1.4",
            [("2-F-1", 22)] = "push gorilla .56 2",
            [("2-F-1", 23)] = "two gorilla apeknight .72 1; turn apeknight 1",
            [("2-F-1", 24)] = "push apeknight .56 2.4",
            [("2-F-1", 26)] = "push gorilla .6 1; step gorilla .6 0",
            [("2-F-1", 27)] = "face apeknight gorilla; two gorilla apeknight .64 1.2",
            [("2-F-1", 28)] = "step apeknight .9 0; push apeknight .6 1.8",
            [("2-F-1", 29)] = "push gorilla .52 1",
            [("2-F-1", 30)] = "two gorilla apeknight .78 .6; step zebra -.9 0; step rhino -.9 0; step giraffe -.6 0",
            [("2-F-1", 31)] = "hold 1.3",
            [("2-F-2", 4)] = "push apeknight .66 1.4; lay",
            [("2-F-2", 7)] = "push apeknight .6 2",
            [("2-F-2", 10)] = "push gorilla .58 2.4",
            [("2-F-2", 11)] = "push apeknight .56 2",
            [("2-F-2", 15)] = "two gorilla apeknight .8 2.4",
            [("2-F-2", 21)] = "push gorilla .62 1.4",
            [("1-2", 24)] = "up gorilla guard 2",
            [("1-2", 27)] = "two gorilla guard .8 1",
            [("1-2", 30)] = "see guard 蓝桶 1 1",
            [("3-F-2", 9)] = "front gorilla mandrill",
            [("3-F-1", 6)] = "two zebra mandrill .9 .7",
            [("3-6", 43)] = "step gorilla 1.8 0; see gorilla 讲台 1 1",
            [("3-F-1", 5)] = "step zebra 3 0; step giraffe 3 0; step rhino 3 0; step gorilla 3 0",
            [("3-F-1", 8)] = "see rhino 屏墙 1.08 .8",
            [("3-F-1", 9)] = "see giraffe 屏墙 1.08 .8",
            [("3-F-1", 7)] = "two gorilla mandrill .95 .8",
        };

        void Direct(int row, bool instant)
        {
            if (!Cues.TryGetValue((Scene.id, row), out var orders)) return;
            foreach (var order in orders.Split(';'))
            {
                var w = order.Trim().Split(' ');
                float F(int i) => float.Parse(w[i], System.Globalization.CultureInfo.InvariantCulture);
                var p = w.Length > 1 ? One(w[1]) : null;
                switch (w[0])
                {
                    case "push": if (!instant) Look(w[1], F(2), F(3)); break;
                    case "two": if (!instant) LookBetween(p, One(w[2]), F(3), F(4)); break;
                    case "turn": Turn(p, F(2)); break;
                    case "face": LookAt(p, w[2]); break;
                    case "close": if (!instant) CloseupPicture(w[1]); break;
                    case "hold": if (!instant) Hold(F(1)); break;
                    case "lay": Lay("臂章", "story-prop-badge", new Vector2(One("gorilla").goal.x - 1.05f * Mathf.Sign(One("gorilla").goal.x - One("apeknight").goal.x), One("apeknight").goal.y - .3f)); break;
                    case "up": { var at = One(w[2]).goal; Go(p, Settle(p, Free(at + new Vector2(F(3) * (p.goal.x <= at.x ? -1f : 1f), -.4f))), false, instant, at.x); break; }
                    case "see": if (!instant && Find(w[2], out var thing)) LookBetween(p, () => thing, F(3), F(4)); break;
                    case "front": Front(p, One(w[2]), instant); break;
                    case "badge": if (!instant) StartCoroutine(InHand(p)); break;
                    case "step":
                    {
                        float side = Mathf.Sign(p.go.transform.localScale.x);
                        var to = Settle(p, Free(p.goal + new Vector2(F(2), F(3))));
                        Go(p, to, false, instant, to.x + side * 9f);
                        break;
                    }
                }
            }
        }

        /// This one goes up to the other; the rest of the four stand behind his back.
        void Front(Puppet p, Puppet at, bool instant)
        {
            if (p == null || at == null) return;
            float side = p.goal.x <= at.goal.x ? -1f : 1f;
            Go(p, Free(at.goal + new Vector2(side * (BodyHalf + 1.1f), -.2f)), false, instant, at.goal.x);
            var rest = new List<Puppet>();
            foreach (var q in puppets) if (q != p && IsHero(q.person) && !q.off && !q.seated && !q.fallen) rest.Add(q);
            rest.Sort((a, b) => Mathf.Abs(a.goal.x - at.goal.x).CompareTo(Mathf.Abs(b.goal.x - at.goal.x)));
            for (int k = 0; k < rest.Count; k++)
                Go(rest[k], Settle(rest[k], Free(p.goal + new Vector2(side * (1.9f + 1.5f * k), k % 2 == 0 ? .9f : -.6f))), false, instant, at.goal.x);
        }

        // ------------------------------------------------------------------ a gun held up

        internal Puppet Aiming { get; private set; }
        internal Puppet AimedAt { get; private set; }

        /// Would somebody at `spot` (x, depth) stand before the muzzle, as it is seen on screen?
        internal bool InLine(Puppet p, Vector2 spot, Vector2 from, Vector2 to)
        {
            if (Aiming == null || p == Aiming || p == AimedAt) return false;
            float up = DepthBody.ScreenY(spot.y) - DepthBody.ScreenY(from.y);
            return spot.x > Mathf.Min(from.x, to.x) - .2f && spot.x < Mathf.Max(from.x, to.x) + .2f && up > -1.5f && up < 1.1f;
        }
        bool InLine(Puppet p, Vector2 spot) => Aiming != null && AimedAt != null && InLine(p, spot, Aiming.goal, AimedAt.goal);

        /// He holds the gun on `target`: whoever of the four stands between them steps out of the way.
        void Aim(Puppet p, string target, bool instant)
        {
            Aiming = p; AimedAt = One(target);
            foreach (var q in puppets)
                if (IsHero(q.person) && !q.off && !q.seated && !q.fallen && !Holding(q) && InLine(q, q.goal)) Go(q, Settle(q, q.goal), false, instant, AimedAt.goal.x);
        }

        /// Both of them in the picture.
        void LookBetween(Puppet a, Puppet b, float close, float seconds) { if (b != null) LookBetween(a, () => b.goal, close, seconds); }

        void LookBetween(Puppet a, System.Func<Vector2> b, float close, float seconds)
        {
            if (a == null) return;
            eyeFrom = eye; zoomFrom = zoom;
            eyeTo = () => (a.goal + b()) / 2f;
            zoomTo = close; pushed = speaker != null ? speaker.person : a.person; watch = null;
            panAt = 0f; panFor = seconds;
        }

        /// The badge he picked up on the embankment, held out for a moment.
        System.Collections.IEnumerator InHand(Puppet p)
        {
            yield return new WaitForSecondsRealtime(.3f);
            if (Picture("story-prop-badge") is not { } art || !art) yield break;
            var sr = Thing("手里的臂章", art, p.body.SortingOrder + 4);
            for (float t = 0f; t < 1.1f && sr; t += Time.unscaledDeltaTime)
            {
                float s = DepthBody.Scale(p.body.depth), side = Mathf.Sign(p.go.transform.localScale.x);
                sr.transform.position = p.body.GroundPoint + new Vector3(.78f * side, 1.05f) * s;
                yield return null;
            }
            if (sr) Destroy(sr.gameObject);
        }
    }
}
