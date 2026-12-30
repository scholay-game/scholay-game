using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The four always travel together (planning/主线剧情.md: their friendship is the story's secret), whether one, two,
    /// three or four people play. A hero nobody plays and the solo party left in camp still goes along, as a bystander
    /// who neither fights nor talks: standing in the camp, behind the party as it walks into an interlude or a final
    /// (for their scenes), and, once a room is clear, waiting by the crate or the exit. Alone,
    /// they come down the ladder after the air-drop (主创 12-22, ByLadder); in co-op they still walk in behind the party.
    /// Co-op: only the host places them; guests see them as replicated residents.
    public partial class LevelDirector
    {
        readonly Dictionary<int, GameObject> bystanders = new();

        bool InParty(int character) => Heroes.Exists(h => h && h.isActiveAndEnabled && h.CharIndex == character);

        /// Roster indexes of the heroes not in this room's party, in roster order.
        internal List<int> AbsentHeroes()
        {
            var absent = new List<int>();
            for (int i = 0; i < CharacterDef.Roster.Count; i++)
                if (!InParty(i)) absent.Add(i);
            return absent;
        }

        internal IEnumerable<GameObject> Bystanders => bystanders.Values;
        /// Roster index and body of each hero standing by (BystanderTalk).
        internal IEnumerable<KeyValuePair<int, GameObject>> BystanderPairs => bystanders;

        internal static string NpcPrefixOf(CharacterDef def)
        {
            string idle = def.idleClipId ?? def.id + "-idle";
            return idle.Substring(0, idle.Length - "-idle".Length);
        }

        /// Crate (7g): a cleared room where an air-drop crate fell: beside where it landed, where everyone goes anyway.
        enum Gathering { Camp, Exit, Entrance, Crate }

        /// Where the party's crates fell in this room, when one did (bystanders gather there).
        Vector2? CrateLanding => gearField ? gearField.LandedAt : null;

        /// Where the n-th bystander stands (x, depth).
        Vector2 BystanderSpot(Gathering where, int n)
        {
            switch (where)
            {
                case Gathering.Camp:
                    // right of the meerkats, on the way out of camp
                    return new Vector2(6.0f + n * 1.05f, DepthBody.Stretch(n == 1 ? 1.1f : 2.6f - n * .3f));
                case Gathering.Crate when CrateLanding is Vector2 c:
                    // behind the crate, a step to its side, in a little row: they never stand on it
                    return new Vector2(Mathf.Clamp(c.x + (spoils ? 4.4f : 1.5f) + n * 1.0f, PlayerMinX + .6f, PlayerMaxX - .6f),
                        Mathf.Clamp(c.y + .55f - n * .5f, 0f, DepthBody.MaxDepth));
                case Gathering.Entrance:
                    return new Vector2(PlayerMinX + 1.2f + n * .9f, DepthBody.Stretch(2.5f - n * .45f));
                default:
                    if (CampaignState.Current.FirstChapterPracticeRoom)
                        return new Vector2(ExitX - 1.7f - n * 1.0f, Mathf.Clamp(SchoolExitMinDepth - .5f - n * .35f, 0f, DepthBody.MaxDepth));
                    return new Vector2(ExitX - 1.4f - n * 1.0f, DepthBody.Stretch(2.4f - n * .55f));
            }
        }

        /// Put every absent hero at `where`, and take away those who are in the party now. `walkIn`: a new one comes in
        /// from the room's left edge (behind the party) and walks to the spot; one already standing walks over too.
        void PlaceBystanders(Gathering where, bool walkIn = false)
        {
            if (!CampaignMode || LevelAutopilot.Requested || (lan && !LanSession.IsHost)) return;
            foreach (var key in new List<int>(bystanders.Keys))
                if (InParty(key) || !bystanders[key])
                {
                    if (bystanders[key]) Destroy(bystanders[key]);
                    bystanders.Remove(key);
                }
            var absent = AbsentHeroes();
            bool ladder = walkIn && !lan;
            var riders = new List<SkyLift.Rider>();
            for (int n = 0; n < absent.Count; n++)
            {
                int index = absent[n];
                var spot = where == Gathering.Camp && Camp.Here ? Camp.HomeOf(index) : BystanderSpot(where, n);
                if (ladder) spot = LadderSpot(where, n, spot);
                if (!bystanders.TryGetValue(index, out var npc))
                {
                    var def = CharacterDef.Roster[index];
                    var from = walkIn && !ladder ? new Vector2(PlayerMinX - 1.5f - n * .8f, spot.y) : spot;
                    npc = SpawnNpc(NpcPrefixOf(def), from.x, from.y, Resident.None);
                    if (!npc) continue;
                    npc.name = "Bystander-" + def.id;
                    if (npc.TryGetComponent<NpcIdle>(out var idle))
                        idle.SetWalkClip(assets.Clip(def.walkClipId ?? def.id + "-walk"));
                    bystanders[index] = npc;
                    if (ladder)
                    {
                        float side = where == Gathering.Crate && CrateLanding is Vector2 c && c.x < spot.x ? -1f : 1f;   // towards the crate
                        Face(npc, side);
                        riders.Add(new SkyLift.Rider { npc = idle, climb = PlayerController.LiftClip(assets, def, PlayerController.LadderClimb),
                            land = PlayerController.LiftClip(assets, def, PlayerController.LadderLand) });
                        continue;
                    }
                    if (!walkIn) Face(npc, where == Gathering.Camp ? -1f : 1f);
                }
                if (!walkIn && !npc.TryGetComponent<NpcWalk>(out _)) continue;
                if (!npc.TryGetComponent<NpcWalk>(out var walk)) walk = npc.AddComponent<NpcWalk>();
                walk.Speed = 4.6f + n * .3f;
                walk.Target = () => spot;
            }
            if (riders.Count == 0) return;
            float from0 = Time.time + .5f;   // no crate here: a breath after the clear sound
            bool crate = where == Gathering.Crate;
            companionsDown = SkyLift.DownWith(world, riders, () => crate ? !gearField || gearField.CrateDown : Time.time >= from0);
        }

        /// A ladder needs room of its own (two a step apart look like one wide one): further apart than they stand in co-op,
        /// on the crate's left when its right is too near the room's end, on free floor.
        Vector2 LadderSpot(Gathering where, int n, Vector2 spot)
        {
            const float Apart = 1.4f;
            float Beside = spoils ? 4.8f : 1.7f;   // a 首领宝箱 is twice as wide, and what it holds lands beside it
            if (where == Gathering.Crate && CrateLanding is Vector2 c)
            {
                float side = c.x + Beside + 2f * Apart > PlayerMaxX - .6f ? -1f : 1f;
                spot.x = Mathf.Clamp(c.x + side * (Beside + n * Apart), PlayerMinX + .6f, PlayerMaxX - .6f);
            }
            else spot.x -= n * (Apart - 1f);
            return RoomSpace.Walk != null ? RoomSpace.Walk.Nearest(spot) : spot;
        }

        static void Face(GameObject npc, float side)
        {
            var s = npc.transform.localScale;
            s.x = Mathf.Abs(s.x) * side;
            npc.transform.localScale = s;
        }

        /// The solo party changed in camp (recruited, sent back, hero switched).
        void PartyChangedInCamp() => PlaceBystanders(Gathering.Camp);
    }
}
