using System.Collections.Generic;
using UnityEngine;
using Side = ScholayGame.CampaignState.MazeSide;

namespace ScholayGame
{
    /// The doors painted into a maze room's own picture (the lead, 12-19, option B). image2 painted each room once with a door
    /// on every side (outputs/2026-12-19-门型整图/); each door is a patch of that painting with soft edges, laid exactly where
    /// it was painted, so any mix of doors reads as one picture. A patch is cut at the wall's foot: its wall part lies over
    /// the backdrop, its floor part over the room's floor; the shadow along the wall's foot falls over both, as in the painting.
    ///   Sprites/room-{room}-door-{left|right|up|down|none}-{wall|floor}, and …-light for the lamps alone (added as light).
    /// The rooms are painted with a door at the right end already; "none" is that end as a plain wall.
    internal static class DoorPaint
    {
        /// Where each patch was cut: left, top, right, bottom in the room painting's pixels (4800 x 1320, 100 a unit). The
        /// rooms are painted whole with these places left plain, so every room uses the same cuts; only the middle of the
        /// wall and the plain right end differ: chapter 3 was painted round a pillar, the rooms after it have more room there.
        static RectInt CutOf(string room, string door)
        {
            bool c3 = room.StartsWith("c3", System.StringComparison.Ordinal), c2 = room.StartsWith("c2", System.StringComparison.Ordinal);
            // the way in the back wall goes up to the wall's top: what is painted over it (cornice, pipes, a statue) goes with it
            if (door == "up" && room == "c2casino") return Cut(2110, 0, 2760, 900);
            if (door == "up" && room == "c2tavern") return Cut(2050, 0, 2760, 900);
            return door switch
            {
                "left" => Cut(0, 280, 540, 900),
                "right" => Cut(4250, 280, 4800, 900),
                "up" => c3 ? Cut(2030, 240, 2770, 900) : Cut(c2 ? 1985 : 2110, 0, 2760, 900),
                "down" => Cut(2050, 1100, 2750, 1320),
                _ => c3 ? Cut(4390, 330, 4800, 820) : Cut(4250, 280, 4800, 900),   // "none"
            };
        }
        static RectInt Cut(int x0, int y0, int x1, int y1) => new(x0, y0, x1 - x0, y1 - y0);

        /// The middle of the left or right door of `room`, in units from the painting's left edge: measured on each
        /// room's door patch (its axis of symmetry, 12-21); a room not listed has its doors where most rooms do.
        internal static float SideDoorMiddle(string room, bool right) =>
            room != null && SideDoors.TryGetValue(room, out var m) ? (right ? m.right : m.left) : right ? 46.05f : 1.9f;

        static readonly Dictionary<string, (float left, float right)> SideDoors = new()
        {
            ["c1a"] = (1.85f, 46.0f), ["c1b"] = (1.85f, 46.0f), ["c1classroom"] = (2.0f, 46.0f), ["c1field"] = (2.0f, 46.0f),
            ["c1lab"] = (2.0f, 46.0f), ["c2a"] = (1.88f, 46.08f), ["c2b"] = (1.88f, 46.08f), ["c2casino"] = (1.88f, 46.12f),
            ["c2tavern"] = (1.88f, 46.12f), ["c3a"] = (2.15f, 46.12f), ["c3b"] = (2.05f, 45.98f), ["c4a"] = (1.88f, 46.12f),
            ["c4b"] = (1.88f, 46.12f), ["c4boss"] = (2.08f, 46.12f), ["c4h-a"] = (1.88f, 46.12f), ["c4h-b"] = (1.93f, 46.12f),
            ["c4h-boss"] = (1.88f, 46.12f), ["c5a"] = (1.85f, 46.02f), ["c5b"] = (1.93f, 46.05f), ["c5boss"] = (1.8f, 46.05f),
            ["c6a"] = (1.9f, 46.1f), ["c6b"] = (1.9f, 46.1f), ["c6boss"] = (1.9f, 46.1f), ["fdb"] = (1.7f, 46.3f),
            ["fmd"] = (1.9f, 46.1f), ["fsk"] = (1.98f, 46.02f), ["ftb"] = (1.93f, 46.08f), ["ftr"] = (2.0f, 46.0f),
            ["ftu"] = (2.25f, 45.75f),
        };

        /// The painting's row of the wall's foot (PaintedRoom.WallBaseY).
        const int SeamRow = 700;
        /// The same orders as what they lie on (the backdrop and the floor), a little nearer the camera, so they draw right
        /// after it and still under the seam shading and the floor marks; the lamps' light lies over the shading.
        const int WallOrder = -40, FloorOrder = -35, WallLight = -29, FloorLight = -33;
        internal const float Nearer = -.1f;

        internal static bool Has(string room) => !string.IsNullOrEmpty(room) && GameSprites.Get($"room-{room}-door-up-wall");

        /// Door `side` of `room`, with its light layers (renderers named "light"). False when the room has no door patches.
        internal static bool Lay(Transform parent, string room, Side side) => Has(room) && side switch
        {
            Side.Left when SideWay.Painted(room, side) => Whole(parent, SideWay.Whole(room, side), 0) && Lit(parent, SideWay.Whole(room, side), 0),
            Side.Right when SideWay.Painted(room, side) => Whole(parent, SideWay.Whole(room, side), 4800 - WayWidth) && (Lit(parent, SideWay.Whole(room, side), 4800 - WayWidth) || SideWay.ByDark || Lamps(parent, room, "right", SideWay.Whole(room, side))),
            Side.Left => Lay(parent, room, "left"),
            Side.Right => Lay(parent, room, "right"),
            Side.Up when SideWay.Lanterns(room) => Front(parent, room),
            Side.Up => Lay(parent, room, "up"),
            _ => Lay(parent, room, "down"),
        };

        /// A room's end painted anew over its whole height (SideWay.Painted).
        const int WayWidth = 850;
        static bool Whole(Transform parent, string id, int x0) =>
            Stretch(parent, "paint", id + "-wall", x0, 0, x0 + WayWidth, SeamRow, WallOrder, Nearer) & Stretch(parent, "paint", id + "-floor", x0, SeamRow, x0 + WayWidth, 1320, FloorOrder, Nearer);
        /// What lights up there once the room is cleared (scripts/door_lamps.py): the passage behind the side wall's door, or the
        /// board's chevrons. The signpost is drawn once more before the wall (SideWay.PostBefore), so its light lies before that. An older
        /// sample has none of its own (its light layer is only as wide as the door): the painted door's lamps then.
        static bool Lit(Transform parent, string id, int x0)
        {
            var sp = GameSprites.Get(OfChapter(id, "-wall", "-light"));
            var end = GameSprites.Get(id + "-wall");
            if (!sp || !end || !Mathf.Approximately(sp.rect.width, end.rect.width)) return x0 == 0;
            var light = Stretch(parent, "light", OfChapter(id, "-wall", "-light"), x0, 0, x0 + WayWidth, SeamRow, id.EndsWith("-post", System.StringComparison.Ordinal) ? SideWay.PostOrder + 1 : WallLight, Nearer);
            var foot = Stretch(parent, "light", OfChapter(id, "-floor", "-light"), x0, SeamRow, x0 + WayWidth, 1320, FloorLight, Nearer);   // the lit passage's floor, behind the threshold
            foreach (var lit in new[] { light, foot }) if (lit && FxClip.Additive) lit.sharedMaterial = FxClip.Additive;
            return true;
        }
        /// What lies behind a door of a room several chapters share is the chapter's (主创 12-22:「这个门后面是楼梯间还是走廊 取决于这个房间所在的章节」):
        /// such a room has the picture once a chapter, {id}-c{chapter}-{part} (scripts/chapter_doors.py), or only its light where the
        /// opening is dark till then; any other room, and a part all chapters share, has it once.
        static string OfChapter(string id, string part, string suffix = "")
        {
            string own = $"{id}-c{Mathf.Clamp(CampaignState.Current?.chapter ?? 1, 1, 6)}{part}{suffix}";
            return GameSprites.Get(own) ? own : id + part + suffix;
        }
        /// The way in the back wall with a lantern on each pillar in place of the strips.
        static bool Front(Transform parent, string room)
        {
            var cut = CutOf(room, "up"); string id = $"room-{room}-door-up";
            Stretch(parent, "paint", id + "-floor", cut.x, SeamRow, cut.xMax, cut.yMax, FloorOrder, Nearer);   // without the strips' light on it
            return Part(parent, $"room-{room}-way-up-wall", cut.x, cut.yMin, cut.xMax, SeamRow, WallOrder, WallLight);
        }
        /// The door's own lamps over it: the door stands where it stood; the wall's are dark behind the board (`whole`).
        static bool Lamps(Transform parent, string room, string door, string whole)
        {
            var cut = CutOf(room, door);
            foreach (var (part, y0, y1, order) in new[] { ("wall", cut.yMin, SeamRow, WallLight), ("floor", SeamRow, cut.yMax, FloorLight) })
            {
                var light = Stretch(parent, "light", part == "wall" ? whole + "-wall-light" : $"room-{room}-door-{door}-floor-light", cut.xMin, y0, cut.xMax, y1, order, Nearer);
                if (light && FxClip.Additive) light.sharedMaterial = FxClip.Additive;
            }
            return true;
        }

        /// The painted end of `room` has a picture of its door shut (scripts/room_ends.py): a door that opens or shuts in the middle of a run.
        internal static bool HasShut(string room, Side side) => ShutArt(room, side) != null;
        /// An end without an open door (the sign on a sealed one, a signpost and none) looks the same shut, but its sign is out and the dark is not there.
        static string ShutArt(string room, Side side)
        {
            if (!SideWay.Painted(room, side)) return null;
            string id = SideWay.Whole(room, side);
            return GameSprites.Get(id + "-shut-wall") ? id + "-shut" : side == Side.Right && SideWay.Shut ? id : null;
        }
        /// That picture, over the open door's; its lamps are out.
        internal static Transform LayShut(Transform world, string room, Side side)
        {
            var root = new GameObject("MazeDoorShut-" + side).transform;
            root.SetParent(world, false);
            string id = ShutArt(room, side);
            int x0 = side == Side.Left ? 0 : 4800 - WayWidth;
            Stretch(root, "paint", id + "-wall", x0, 0, x0 + WayWidth, SeamRow, WallOrder, Nearer - .05f);
            Stretch(root, "paint", id + "-floor", x0, SeamRow, x0 + WayWidth, 1320, FloorOrder, Nearer - .05f);
            return root;
        }

        /// The right end as a plain wall, over the door every room is painted with. Null when the room has no door patches.
        internal static Transform LayNoDoor(Transform world, string room)
        {
            if (!Has(room)) return null;
            var root = new GameObject("MazeNoDoor-Right").transform;
            root.SetParent(world, false);
            Lay(root, room, "none");
            return root;
        }

        /// Make room for the doors. With a front door, the foreground pieces that would stand before its steps
        /// while the camera looks at them are left out (the others stay). With a back door, the pillar laid over the seam of
        /// the two backdrop halves is left out (the door's patch has it, cut short above the way through).
        internal static void ClearFor(Transform world, string room, System.Predicate<Side> has)
        {
            if (!Has(room)) return;
            bool backDoor = has(Side.Up), frontDoor = has(Side.Down);
            float Mid = (LevelDirector.RoomMinX + LevelDirector.RoomMaxX) / 2f;
            float half = CutOf(room, "down").width / 200f - .3f;
            foreach (var sr in world.GetComponentsInChildren<SpriteRenderer>())
                if (sr.name.StartsWith("Overlay", System.StringComparison.Ordinal) && Mathf.Abs(sr.bounds.center.x - Mid) < CutOf(room, "up").width / 200f) sr.enabled = !backDoor;
            foreach (var piece in world.GetComponentsInChildren<ParallaxPiece>())
            {
                var sr = piece.GetComponent<SpriteRenderer>();
                if (!sr || !sr.sprite) continue;
                float x = piece.anchorX + (piece.anchorX - Mid) * (piece.factor - 1f);
                if (piece.hangsFromTop)   // cables across the way through the back wall (c3boss)
                {
                    if (backDoor && Mathf.Abs(x - Mid) < 1.2f + sr.bounds.extents.x && sr.bounds.min.y < PaintedRoom.RoomTop - 3.6f) sr.enabled = false;
                    continue;
                }
                sr.enabled = !frontDoor || Mathf.Abs(x - Mid) >= half + sr.sprite.bounds.extents.x;
            }
            // a lamp a door's patch has painted away gives no light
            foreach (var (side, door) in new[] { (Side.Left, "left"), (Side.Up, "up"), (Side.Right, "right") })
                RoomLamps.Show(world, Inside(CutOf(room, door)), !has(side));
        }

        /// The middle of a cut in world units, without its soft edges (what shows there is the room's own painting) and without
        /// the wall's top, where the lamps that hang from the ceiling stay lit over a door.
        static Rect Inside(RectInt cut)
        {
            cut.yMin = Mathf.Max(cut.yMin, 70);
            const int Edge = 50;
            return Rect.MinMaxRect(LevelDirector.RoomMinX + (cut.xMin + Edge) / 100f, PaintedRoom.RoomTop - (cut.yMax - Edge) / 100f,
                                   LevelDirector.RoomMinX + (cut.xMax - Edge) / 100f, PaintedRoom.RoomTop - (cut.yMin + Edge) / 100f);
        }

        static bool Lay(Transform parent, string room, string door)
        {
            var cut = CutOf(room, door);
            string id = $"room-{room}-door-{door}";
            bool wall = Part(parent, OfChapter(id, "-wall"), cut.x, cut.yMin, cut.xMax, Mathf.Min(cut.yMax, SeamRow), WallOrder, WallLight);
            bool floor = Part(parent, id + "-floor", cut.x, Mathf.Max(cut.yMin, SeamRow), cut.xMax, cut.yMax, FloorOrder, FloorLight);
            return wall || floor;
        }

        static bool Part(Transform parent, string id, int x0, int y0, int x1, int y1, int order, int lightOrder)
        {
            if (y1 <= y0 || !Stretch(parent, "paint", id, x0, y0, x1, y1, order, Nearer)) return false;
            var light = Stretch(parent, "light", id + "-light", x0, y0, x1, y1, lightOrder, Nearer);
            if (light && FxClip.Additive) light.sharedMaterial = FxClip.Additive;
            return true;
        }

        /// The box a picture really covers. The boxes are written down for blocks of 5 x 5 pixels; a room cut anew in blocks of 3
        /// (scripts/room_grain.py) has them on the grid of 3, outward, and wall and floor part at row 699 instead of 700.
        internal static (int x0, int y0, int x1, int y1) OnGrid(Sprite sp, int x0, int y0, int x1, int y1)
        {
            const int Fine = 3;
            if (Mathf.RoundToInt((x1 - x0) / sp.rect.width) != Fine) return (x0, y0, x1, y1);
            static int Down(int v) => v - v % Fine;
            static int Up(int v) => v == SeamRow ? Down(v) : Down(v + Fine - 1);
            return (Down(x0), Down(y0), Up(x1), Up(y1));
        }

        /// Picture `id` over the box (x0, y0)-(x1, y1) of the room painting, in its pixels: a piece cut out of the painting
        /// itself goes back exactly where it was (FunCounter's too).
        internal static SpriteRenderer Stretch(Transform parent, string name, string id, int x0, int y0, int x1, int y1, int order, float z)
        {
            var sp = GameSprites.Get(id);
            if (!sp) return null;
            (x0, y0, x1, y1) = OnGrid(sp, x0, y0, x1, y1);
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            sr.sprite = sp;
            sr.sortingOrder = order;
            float w = (x1 - x0) / 100f, h = (y1 - y0) / 100f;
            var b = sp.bounds;
            var k = new Vector3(w / b.size.x, h / b.size.y, 1f);
            sr.transform.localScale = k;
            float left = LevelDirector.RoomMinX + x0 / 100f, bottom = PaintedRoom.RoomTop - y1 / 100f;
            sr.transform.position = new Vector3(left - b.min.x * k.x, bottom - b.min.y * k.y, z);
            return sr;
        }
    }
}
