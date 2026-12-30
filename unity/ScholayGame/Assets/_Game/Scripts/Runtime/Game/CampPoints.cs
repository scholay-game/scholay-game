using UnityEngine;

namespace ScholayGame
{
    /// The camp's places that open a page (camp.json areas I, C, N): the merchant's counter (gear this player has seen and
    /// what has entered the drop pool), the archive tent (story and achievement cards seen, the chapters done), the
    /// hexagram in the stone circle (every hero's six routes, what each move needs and takes). A page belongs to the
    /// player who opens it: it opens on that machine only, also in co-op.
    internal sealed class CampPoint : RoomProp
    {
        internal enum Kind { Market, Archive, Compass }
        Kind kind;

        internal override bool Local => true;

        internal static void Build(Transform world)
        {
            Place(world, Kind.Market, 1965, 1570, 1.75f, .9f);
            Place(world, Kind.Archive, 2080, 900, 2.1f, 1f);
            Place(world, Kind.Compass, 5085, 2160, 2.2f, 1f);
        }

        static void Place(Transform world, Kind kind, float px, float py, float reachX, float reachDepth)
        {
            var p = new GameObject("营地 " + kind).AddComponent<CampPoint>();
            p.transform.SetParent(world, false);
            p.kind = kind;
            var at = Camp.At(px, py);
            p.x = at.x; p.depth = at.y; p.reachX = reachX; p.reachDepth = reachDepth;
        }

        bool Open => kind switch { Kind.Market => CampLevels.Open("I"), Kind.Archive => CampLevels.Open("C"), _ => CampLevels.Open("N") };

        internal override string Hint(Vector2 at, PlayerController hero) => Open ? "E " : null;   // the key alone: the place says the rest
        internal override bool Use(Vector2 at, PlayerController hero) => Open && LanMenu.OpenCampPage(kind);
    }
}
