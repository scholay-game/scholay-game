using System.Collections.Generic;
using UnityEngine;
using Side = ScholayGame.CampaignState.MazeSide;

namespace ScholayGame
{
    /// The signs by the doors that lead to a 挑战房 not cleared yet (「门口立一块告示牌写条件，进门前能反悔」): the rule's
    /// symbol on the board (image2, no words), the rule in words over a hero who stands at the sign or on the door's mat.
    /// Every co-op machine places its own from the maze it knows (the seed, the cells, the doors), and looks again twice
    /// a second, so a door a change opens or shuts mid-room gets or loses its sign.
    public sealed class ChallengeSigns : MonoBehaviour
    {
        LevelDirector level;
        float lookIn;
        readonly Dictionary<Side, ChallengeSign> signs = new();

        internal static ChallengeSigns Attach(LevelDirector level)
        {
            var s = new GameObject("Challenge signs").AddComponent<ChallengeSigns>();
            s.level = level;
            s.Refresh();
            return s;
        }

        void Update()
        {
            if ((lookIn -= Time.unscaledDeltaTime) > 0f) return;
            lookIn = .5f;
            Refresh();
        }

        void Refresh()
        {
            var s = CampaignState.Current;
            if (!level || level.Node.cell == null || !s.UsesMaze) return;
            var n = level.Node;
            var want = new Dictionary<Side, (string to, ChallengeRule rule)>();
            foreach (var d in s.MazeDoors(n.cell))
                if (s.MazeCodeIn(s.Layout, d.to) == "挑" && !s.MazeIsCleared(d.to))
                    want[d.side] = (d.to, ChallengeRules.Of(s.mazeSeed, s.chapter, d.to));
            foreach (var side in new List<Side>(signs.Keys))
                if (!want.TryGetValue(side, out var w) || w.to != signs[side].to || w.rule != signs[side].rule)
                {
                    if (signs[side]) Destroy(signs[side].gameObject);
                    signs.Remove(side);
                }
            foreach (var (side, w) in want)
                if (!signs.ContainsKey(side)) signs[side] = ChallengeSign.Build(transform, side, w.to, w.rule);
        }

        /// The checks: the sign beside the door on `side`, or null.
        internal static ChallengeSign SignAt(Side side)
        {
            foreach (var s in FindObjectsByType<ChallengeSign>(FindObjectsSortMode.None)) if (s.side == side) return s;
            return null;
        }
    }

    /// One sign (ChallengeSigns): it only tells, E does nothing at it.
    public sealed class ChallengeSign : RoomProp
    {
        internal override bool Wordless => true;   // the key cap, or nothing (no text in play)
        internal Side side;
        internal string to;
        internal ChallengeRule rule;
        SpriteRenderer art;
        Vector2 door;

        const float Width = 1.15f;   // at the front edge: the board at a hero's shoulder

        internal static ChallengeSign Build(Transform parent, Side side, string to, ChallengeRule rule)
        {
            var go = new GameObject("Challenge sign " + side);
            go.transform.SetParent(parent);
            var sign = go.AddComponent<ChallengeSign>();
            sign.side = side; sign.to = to; sign.rule = rule;
            sign.door = LevelDirector.MazeDoorSpot(side);
            var at = Spot(side);
            sign.x = at.x; sign.depth = at.y;
            sign.reachX = 1.3f; sign.reachDepth = .9f;
            go.transform.position = new Vector3(at.x, DepthBody.ScreenY(at.y), 0);
            sign.art = WorldUtil.Rect(go.transform, "art", Vector3.zero, new Vector2(.6f, 1f), Color.white, 0);
            GameSprites.Use(sign.art, ChallengeRules.SignSprite(rule), Width * DepthBody.Scale(at.y));
            sign.art.transform.localPosition = Vector3.zero;   // the art stands on its bottom edge
            sign.art.sortingOrder = DepthBody.Order(at.y);
            return sign;
        }

        /// Beside the door, out of the way of the mat: in the back corner by a side door, to the right of a back or front one.
        internal static Vector2 Spot(Side side)
        {
            var d = LevelDirector.MazeDoorSpot(side);
            string room = LevelDirector.SideDoorRoom;
            return side switch
            {
                Side.Left when SideWay.Painted(room, side) => new Vector2(LevelDirector.RoomMinX + 4.7f, DepthBody.MaxDepth - 1.5f),   // clear of the door in the side wall
                Side.Right when SideWay.Painted(room, side) => new Vector2(d.x - 2.3f, DepthBody.MaxDepth - .8f),   // clear of its frame
                Side.Left => new Vector2(d.x + 1.3f, DepthBody.MaxDepth - .8f),
                Side.Right => new Vector2(d.x - 1.3f, DepthBody.MaxDepth - .8f),
                Side.Up => new Vector2(d.x + 2.1f, DepthBody.MaxDepth - .5f),
                _ => new Vector2(d.x - 2.1f, DepthBody.MinDepth + .5f),   // left of the floor door: the fire alarm's lamps stand right of it
            };
        }

        /// At the sign, or on the door's mat (a side door's mat runs the room's whole depth).
        internal override bool InReach(Vector2 at)
        {
            if (base.InReach(at)) return true;
            if (side == Side.Left || side == Side.Right) return Mathf.Abs(at.x - door.x) <= 1.2f;
            return Mathf.Abs(at.x - door.x) <= 1.6f && Mathf.Abs(at.y - door.y) <= .8f;
        }

        internal override string Hint(Vector2 at, PlayerController hero) => ChallengeRules.SignWords(rule);
    }
}
