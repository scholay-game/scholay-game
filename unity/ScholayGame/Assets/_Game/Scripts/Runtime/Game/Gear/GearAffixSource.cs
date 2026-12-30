using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The 词条件 a hero wears load its bullets (3b): each worn affix mod adds its affix at the piece's level (再拿到同一件
    /// 合成升级, GearBag.AffixLevel). The numbers per level are the bullets' own (AmmoTuning, tuning keys ammo.*); at most
    /// AmmoLoadout.Slots affixes are live.
    public sealed class GearAffixSource : IAmmoAffixSource
    {
        /// gear.json's affix id → the bullets' affix.
        static readonly (string id, AmmoAffix affix)[] Map =
        {
            ("pierce", AmmoAffix.Pierce), ("home", AmmoAffix.Homing), ("bounce", AmmoAffix.Bounce), ("split", AmmoAffix.Split),
            ("blast", AmmoAffix.Explode), ("fire", AmmoAffix.Fire), ("ice", AmmoAffix.Ice), ("shock", AmmoAffix.Shock),
        };

        internal static bool TryAffix(string id, out AmmoAffix affix)
        {
            foreach (var (key, a) in Map) if (key == id) { affix = a; return true; }
            affix = default;
            return false;
        }

        public void Collect(PlayerController hero, Dictionary<AmmoAffix, int> levels)
        {
            var bag = hero ? hero.Gear : null;
            if (bag == null) return;
            foreach (var (id, affix) in Map)
            {
                int lv = bag.AffixLevel(id);
                // 挂钩: any of the eight brings its affix (鱼鳍尾翼 is 穿透 and 追踪 by itself, 主创 12-23)
                lv += Mathf.Max(0, Mathf.RoundToInt(hero.GearHook(id)) + hero.GearFxAffix(id));
                if (lv > 0) levels[affix] = (levels.TryGetValue(affix, out int n) ? n : 0) + lv;
            }
        }

        // Registered once per play session (the editor may keep statics between play sessions).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            AmmoLoadout.Sources.RemoveAll(s => s is GearAffixSource);
            AmmoLoadout.Sources.Add(new GearAffixSource());
        }
    }
}
