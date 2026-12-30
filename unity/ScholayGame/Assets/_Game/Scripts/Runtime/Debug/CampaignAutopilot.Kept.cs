using UnityEngine;

namespace ScholayGame
{
    /// 装备和属性不掉 (主创 12-23): walking a run room by room, the hero comes into every room (interludes, boss rooms, the
    /// final and the hidden fight too) with at least the max HP and the three attributes it left the last one with. Until
    /// 12-23 the final took all of it off, and no check looked.
    public partial class CampaignAutopilot
    {
        int keptRun = -1, keptHp;
        GearAttrs kept;
        readonly System.Collections.Generic.HashSet<string> keptFinals = new();

        /// Leaving a room: what the next one has to start with.
        void KeepsNow(LevelDirector d, CampaignState s)
        {
            if (!d || !d.Player || s.chapter < 1) return;
            d.Player.TickGearNow();   // pieces put on this very frame count
            kept = Worn(d.Player);
            keptHp = d.Player.maxHp;
            keptRun = s.gearRun;
        }

        /// In a room: nothing went missing on the way here. `s.chapter`, not CampaignState.CarriesGear: that is what is checked.
        void CheckKept(LevelDirector d, CampaignState s, string tag)
        {
            if (!d || !d.Player || s.chapter < 1) return;
            var p = d.Player;
            var now = Worn(p);
            if (p.Gear == null) Fail($"{tag}: no gear on the hero in chapter {s.chapter}");
            if (d.SoloGrowth != null && !d.SoloGrowth.Occupies) Fail($"{tag}: the moves are not learned from the gear in chapter {s.chapter}");
            if (keptRun == s.gearRun)   // the same run as the last room
            {
                for (int k = 0; k < 3; k++)
                    if (now[k] < kept[k] - .01) Fail($"{tag}: {GearAttrs.Names[k]} {kept[k]:0.#} in the last room, {now[k]:0.#} here");
                if (p.maxHp < keptHp) Fail($"{tag}: max HP {keptHp} in the last room, {p.maxHp} here");
            }
            if (d.Node.kind != NodeKind.Final) return;
            if (now.i + now.t + now.p <= 0) Fail($"{tag}: a final with no attributes at all");
            string line = $"{tag} KEPT {now.i:0}/{now.t:0}/{now.p:0}, max HP {p.maxHp}, {p.Gear?.worn.Count ?? 0} worn (left the last room with {kept.i:0}/{kept.t:0}/{kept.p:0}, {keptHp})";
            if (keptFinals.Add(tag)) log.AppendLine(line);
            Debug.Log("[CampaignAutopilot] " + line);
        }

        /// The hero's attributes without a room's own points (GearBag.roomBoost).
        static GearAttrs Worn(PlayerController p)
        {
            var a = p.GearAttributes;
            if (p.Gear != null) for (int k = 0; k < 3; k++) a[k] -= p.Gear.RoomBoost[k];
            return a;
        }
    }
}
