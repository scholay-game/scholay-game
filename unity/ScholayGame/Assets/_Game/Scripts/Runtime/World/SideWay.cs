using System.Collections.Generic;
using UnityEngine;
using Side = ScholayGame.CampaignState.MazeSide;

namespace ScholayGame
{
    /// A sample for the lead (12-22, 侧门方向 D: 「如果本身就没门的，尝试用黑影+路标，本身有门的，就在门上加显著向外的标志」).
    /// A painted side door gets an arrow board over its lintel that points out of the room; a side with no door painted gets
    /// a soft dark over the room's end, like the mouth of a passage, and a signpost beside it pointing out. The board has one
    /// shape in all six chapters, each in its own material. The game has Painted, every room its own (`Set`); dev action sideway shows the others.
    internal static class SideWay
    {
        internal enum Way { Off, Boards, Dark, Mixed, Painted }
        /// Boards: on the painted doors. Dark: the dark and the post stand in for the painted side doors. Mixed: boards on the
        /// painted doors, the dark only at an end that has none (`Extra`).
        /// Painted (主创 12-22 17:40: 「左侧用侧墙，右侧用路标，上面用正面门，下面用楼梯」): the room's left end is painted with a side
        /// wall and the door in it, its right door has the board painted in (room-…-way-{Board}, scripts/side_ends.py): over the
        /// door (right), on a post before it (post), or hung in it (hang); on the door while that was still shut (front), or on one sealed up (sealed).
        /// Two sets that never mix (主创 12-22:「有路障的时候 代表触点在门上， 没路障的时候有黑影， 触点在边缘，然后门是封死带路标的」):
        /// lean (a signpost beside the doorway, its board turned inward, in perspective, pointing into it: 「可以尝试用微微倾斜的路标 指向开着的门」「不是水平微微倾斜 是向内倾斜」), right, post and hang stand open, road barriers close the way past the door along the room's end (RoadBlock), no dark: one leaves by the door;
        /// front and sealed have no barriers, the end lies in the dark and one leaves by it (`ByDark`).
        internal static Way Now = Way.Painted;   // the game (12-23); the others were samples
        internal static string Board = "right";
        internal static bool ByDark;
        /// How the door in the left side wall lights up (主创 12-22:「只有里面亮  门框不亮吗」): 0 the passage behind it alone, 1 its light comes out over
        /// the frame and the threshold, 2 a lamp over the lintel as well.
        internal static int LeftLook;
        /// How deep the light in the passage behind that door breathes (主创 12-22:「试试光用过道的灯做呼吸效果」), and the lit sign at the right end: 0 steady.
        internal static float LeftBreath = Clear, SignBreath = Slight;
        internal const float Slight = .22f, Clear = .5f;
        internal static bool Shut => Board is "sealed" or "none";

        /// Every room with its own ends (主创 12-22:「一间房固定一种」, the table is the art session's:「房间门绘制听你的」; scripts/room_ends.py): the
        /// right one an open door with a signpost and barriers (lean), a sealed one with the sign on it (sealed) or none and a signpost (none); the
        /// left one with the lamp over its lintel where that is painted, else the passage behind it. An exit that opens or shuts in
        /// the middle of a run is an open door. A room whose ends are not painted yet keeps its old doors.
        internal static bool Set = true;
        static readonly HashSet<string> Sealed = new() { "c1classroom", "c2b", "c2tavern", "c4b", "c4h-a", "c5b", "c6boss", "ftb", "ftr" };
        static readonly HashSet<string> None = new() { "c1field", "c2casino", "c3a", "c3boss", "c4boss", "c4h-boss", "c5boss", "fdb", "fsk" };
        internal static void For(string room)
        {
            if (!Set) return;
            Board = Sealed.Contains(room) ? "sealed" : None.Contains(room) ? "none" : "lean";
            ByDark = Shut && Painted(room, Side.Right);
            LeftLook = room == "c1a" ? 1 : 2;   // Whole falls back to the passage alone
        }
        internal static readonly HashSet<Side> Extra = new();
        /// The dark's reach into the room, and how near its end a hero leaves by it.
        internal const float Reach = 3.2f, Leave = 1.3f;
        const float ArtPerUnit = 20f;

        /// Where the board stands over each room's side door: the painting's row of the lintel's top (measured).
        static readonly Dictionary<string, int> Lintels = new() { ["c1a"] = 333, ["c2a"] = 478, ["c2b"] = 483, ["c3a"] = 336 };

        internal static bool Replaces(Side side) => Now == Way.Dark && side is (Side.Left or Side.Right) || Now == Way.Painted && ByDark && side == Side.Right;

        /// The dark at the right end: most of it on the painting, under the door's lamps, and a little over who walks into it.
        static void EdgeDark(Transform world)
        {
            var dark = GameSprites.Get("side-dark");
            if (!dark) return;
            foreach (var (order, share) in new[] { (-34, .95f), (3000, .5f) })
            {
                var sr = Renderer(world, "Side dark", dark, order, true);
                float k = DarkReach / dark.bounds.size.x, high = 3.2f / dark.bounds.size.x;
                sr.color = new Color(1f, 1f, 1f, share);
                sr.transform.localScale = new Vector3(k, high, 1f);
                sr.transform.position = new Vector3(LevelDirector.RoomMaxX - DarkReach / 2f, PaintedRoom.RoomTop - dark.bounds.max.y * high, 0f);
            }
        }
        const float DarkReach = 3.2f;
        internal static bool Barred => Board is "right" or "post" or "hang" or "lean";

        /// The signpost once more, cut out, at its foot's depth: who goes in by the door goes behind it.
        static void PostBefore(Transform world, string room)
        {
            if (Board == "post") Cut(world, "Signpost", $"room-{room}-way-post-cut", PostOrder);
        }
        /// A piece of the painted right end once more, cut out, before those who stand behind it.
        internal static bool Cut(Transform world, string name, string id, int order)
        {
            var post = GameSprites.Get(id);
            if (!post) return false;
            float w = 170 * .05f, k = w / post.bounds.size.x;
            var sr = Renderer(world, name, post, order, false);
            sr.transform.localScale = new Vector3(k, k, 1f);
            sr.transform.position = new Vector3(LevelDirector.RoomMaxX - w / 2f, PaintedRoom.RoomTop - post.bounds.max.y * k, 0f);
            return true;
        }
        const int PostFoot = 755;   // the painting's row of its foot
        internal static int PostOrder => OrderAt(PostFoot);
        internal static int OrderAt(int row) => DepthBody.Order(DepthBody.DepthAt(PaintedRoom.RoomTop - row / 100f));
        /// Round lanterns by the front door too: turned down (主创 12-22:「立柱灯不变」), its pillars keep their own lamps. Kept, off.
        internal static bool Round = false;
        internal static bool Lanterns(string room) => Round && Now == Way.Painted && GameSprites.Get($"room-{room}-way-up-wall");

        internal static void Lay(Transform world, string room, int chapter, Side side, bool door)
        {
            if (Now == Way.Off || side is not (Side.Left or Side.Right)) return;
            if (Now == Way.Painted)
            {
                if (door && Painted(room, side)) ClearHanging(world.parent, side == Side.Left ? LevelDirector.RoomMinX - 1f : LevelDirector.RoomMaxX - 4.4f, side == Side.Left ? LevelDirector.RoomMinX + 4.2f : LevelDirector.RoomMaxX + 1f);
                if (door && side == Side.Right && Painted(room, side)) { if (Barred) { PostBefore(world, room); RoadBlock.Lay(world); } else EdgeDark(world); }
                return;
            }
            bool right = side == Side.Right;
            float end = right ? LevelDirector.RoomMaxX : LevelDirector.RoomMinX, inward = right ? -1f : 1f;
            chapter = Mathf.Clamp(chapter, 1, 6);
            if (door && Now != Way.Dark)
            {
                int row = room != null && Lintels.TryGetValue(room, out int r) ? r : 336;
                Piece(world, $"sideway-c{chapter}-board", LevelDirector.SideDoorX(side) - inward * .55f, PaintedRoom.RoomTop - row / 100f - .12f, -28, right, 1f);
                // what hangs from the ceiling before it is left out, as the foreground before a front door's steps is
                var over = new Rect(LevelDirector.SideDoorX(side) - inward * .55f - 1.1f, PaintedRoom.RoomTop - row / 100f - .1f, 2.2f, 1.5f);
                foreach (var piece in world.parent.GetComponentsInChildren<ParallaxPiece>())
                    if (piece.hangsFromTop && piece.TryGetComponent<SpriteRenderer>(out var hangs) && hangs.bounds.min.x < over.xMax && hangs.bounds.max.x > over.xMin && hangs.bounds.min.y < over.yMax) hangs.enabled = false;
                return;
            }
            var dark = GameSprites.Get("sideway-dark");
            if (dark)
            {
                var sr = Renderer(world, "Side dark", dark, 3000, right);
                float k = Reach / dark.bounds.size.x;
                sr.transform.localScale = new Vector3(k, k, 1f);
                sr.transform.position = new Vector3(end + inward * Reach / 2f, PaintedRoom.RoomTop - dark.bounds.max.y * k, 0f);
            }
            float d = DepthBody.MaxDepth - .3f;
            Piece(world, $"sideway-c{chapter}-post", end + inward * 1.95f, DepthBody.ScreenY(d), DepthBody.Order(d), right, DepthBody.Scale(d));
        }

        internal static bool Painted(string room, Side side) =>
            Now == Way.Painted && side is (Side.Left or Side.Right) && GameSprites.Get(Whole(room, side) + "-wall");
        internal static string Whole(string room, Side side) => side == Side.Right ? $"room-{room}-way-{Board}" : LeftLook > 0 && GameSprites.Get($"room-{room}-way-left{LeftLook}-wall") ? $"room-{room}-way-left{LeftLook}" : $"room-{room}-way-left";

        /// This side door is left sideways and not with the back to the camera.
        internal static bool Sideways(string room, Side side) => Now == Way.Painted ? (side == Side.Left || ByDark) && Painted(room, side) : DoorWalk.Sideways;

        /// The doorway in the painted side wall, where a hero goes out of sight, and how near it takes one.
        internal static Vector2 Doorway => new(LevelDirector.RoomMinX + 1.9f, DepthBody.MaxDepth - 1.15f);
        internal static bool AtDoorway(float x, float depth) => x <= Doorway.x + 1f && Mathf.Abs(depth - Doorway.y) <= 1f;

        /// What hangs from the ceiling before a door painted so is left out.
        static void ClearHanging(Transform world, float x0, float x1)
        {
            foreach (var piece in world.GetComponentsInChildren<ParallaxPiece>())
            {
                if (!piece.hangsFromTop || !piece.TryGetComponent<SpriteRenderer>(out var hangs)) continue;
                // it slides against the wall as the camera goes: where it hangs while this end of the room fills the picture
                float half = Camera.main ? Camera.main.orthographicSize * Camera.main.aspect : 9.6f, wide = hangs.bounds.extents.x;
                float near = x0 < LevelDirector.RoomMinX + 1f ? LevelDirector.RoomMinX + half : LevelDirector.RoomMaxX - half, inner = near + (near < (x0 + x1) / 2f ? -3f : 3f);
                float a = piece.anchorX + (piece.anchorX - near) * (piece.factor - 1f), b = piece.anchorX + (piece.anchorX - inner) * (piece.factor - 1f);
                if (Mathf.Min(a, b) - wide < x1 && Mathf.Max(a, b) + wide > x0) { hangs.enabled = false; LampFollow.Out(world, piece.transform); }
            }
        }

        static void Piece(Transform world, string id, float x, float footY, int order, bool right, float scale)
        {
            var sp = GameSprites.Get(id);
            if (!sp) return;
            var sr = Renderer(world, id, sp, order, right);
            float k = sp.rect.width / ArtPerUnit * scale / sp.bounds.size.x;
            sr.transform.localScale = new Vector3(k, k, 1f);
            sr.transform.position = new Vector3(x, footY - sp.bounds.min.y * k, 0f);
            if (id.EndsWith("post", System.StringComparison.Ordinal)) WorldUtil.Shadow(sr.transform, sp.bounds.size.x * .45f, furniture: true).position = new Vector3(x, footY + .02f, 0f);
        }

        /// Drawn pointing left.
        static SpriteRenderer Renderer(Transform world, string name, Sprite sp, int order, bool right)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(world, false);
            (sr.sprite, sr.sortingOrder, sr.flipX) = (sp, order, right);
            return sr;
        }
    }
}
