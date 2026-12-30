using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// A thing in a maze room a hero walks up to (第 7 阶段房间线, 7e / 7f): the challenge rooms' signs now; the levers,
    /// mirrors, booths and counters of the rooms after them. One entry point for the prompt over the hero
    /// (NpcConversation) and for a co-op hero's E on the host (LanWorld), so each room only writes what it says and what
    /// E does there. A prompt that starts with "E " draws the key; one without only tells (the signs).
    public abstract class RoomProp : MonoBehaviour
    {
        static readonly List<RoomProp> all = new();

        /// Where it stands (x, depth), and how near a hero has to be.
        internal float x, depth, reachX = 1.1f, reachDepth = .7f;

        protected virtual void OnEnable() => all.Add(this);
        protected virtual void OnDisable() => all.Remove(this);

        /// What the prompt says to a hero at `at` (`hero` is null on a co-op guest, who only reads), or null: nothing here now.
        internal abstract string Hint(Vector2 at, PlayerController hero);

        /// No words over the hero (the lead, 12-18: no text in play): an "E …" prompt shows the key cap alone, any other
        /// says nothing. Hint keeps its words for the checks and for what E does.
        internal virtual bool Wordless => false;

        /// It opens a page for the player at this machine and nobody else (the camp's counter, tent and stone circle): E works
        /// here on every machine, and a guest's E does nothing on the host.
        internal virtual bool Local => false;

        /// What the prompt over the hero shows for `said` (Hint's words): the key cap alone for a wordless prop.
        internal string Shown(string said) => !Wordless || string.IsNullOrEmpty(said) ? said : said.StartsWith("E ") ? "E " : null;

        /// `hero` pressed E at it (solo, or the co-op host for any seat). True when it did something.
        internal virtual bool Use(Vector2 at, PlayerController hero) => false;

        internal virtual bool InReach(Vector2 at) => Mathf.Abs(at.x - x) <= reachX && Mathf.Abs(at.y - depth) <= reachDepth;

        /// A prop stands that near to `at`.
        internal static bool StandsWithin(Vector2 at, float across, float deep)
        {
            foreach (var p in all) if (p && p.isActiveAndEnabled && Mathf.Abs(p.x - at.x) < across && Mathf.Abs(p.depth - at.y) < deep) return true;
            return false;
        }

        /// The nearest prop with something to say to a hero at `at`, and what it says.
        internal static RoomProp At(Vector2 at, PlayerController hero, out string hint)
        {
            hint = null;
            RoomProp best = null;
            float bestDistance = float.MaxValue;
            foreach (var p in all)
            {
                if (!p || !p.isActiveAndEnabled || !p.InReach(at)) continue;
                string said = p.Hint(at, hero);
                if (string.IsNullOrEmpty(said)) continue;
                float d = Mathf.Abs(at.x - p.x) + Mathf.Abs(at.y - p.depth);
                if (d < bestDistance) { bestDistance = d; best = p; hint = said; }
            }
            return best;
        }

        /// A hero pressed E (the co-op host, for a guest's seat; NpcConversation for the one player): the prop it stands
        /// at, if that one takes E. True when it did something.
        internal static bool Interact(PlayerController p)
        {
            if (!p) return false;
            var at = new Vector2(p.X, p.Depth);
            var prop = At(at, p, out string hint);
            return prop && !prop.Local && hint.StartsWith("E ") && prop.Use(at, p);
        }
    }
}
