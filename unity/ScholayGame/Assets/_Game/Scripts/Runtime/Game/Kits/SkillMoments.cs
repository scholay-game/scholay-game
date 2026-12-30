using System;
using UnityEngine;

namespace ScholayGame
{
    /// 美术的特效接口 (总台 12-21): the two moments of a move that effects hang on, so the art never touches timing or damage.
    /// 出手时刻 Released: the wind-up is over and the damage begins (a Ta / Ub move's one heavy blow, a Ua move's cast). 每段回调
    /// Segment: each tap of a stance (Tb, mash K: ComboStance) or each shot of a supply (Ua, mash J: FireSupply), index from 0;
    /// last is true on the final one. Both fire where the hero is simulated (solo, the co-op host); effects drawn from them should
    /// go through FxClip / SkillFx share so guests see them. Listen by the move's skill id (skills.json, e.g.
    /// "gorilla.tajriba.technique.a"); `at` is the move's point on the floor (x, depth), facing ±1.
    internal static class SkillMoments
    {
        internal readonly struct Moment
        {
            internal readonly PlayerController hero;
            internal readonly string skillId;
            internal readonly Vector2 at;
            internal readonly float facing;
            internal readonly int index, count;
            internal bool Last => count > 0 && index == count - 1;
            internal Moment(PlayerController hero, string skillId, Vector2 at, float facing, int index, int count)
            { this.hero = hero; this.skillId = skillId; this.at = at; this.facing = facing; this.index = index; this.count = count; }
        }

        /// 出手时刻 of every move (filter by skillId).
        internal static event Action<Moment> Released;
        /// 每段回调 of every stance and supply (filter by skillId).
        internal static event Action<Moment> Segmented;

        internal static void Release(PlayerController hero, string skillId, Vector2? at = null)
        {
            if (!hero || skillId == null || Released == null) return;
            Fire(Released, new Moment(hero, skillId, at ?? new Vector2(hero.X, hero.Depth), hero.Facing, 0, 1));
        }

        internal static void Segment(PlayerController hero, string skillId, int index, int count, Vector2? at = null)
        {
            if (!hero || skillId == null || Segmented == null) return;
            Fire(Segmented, new Moment(hero, skillId, at ?? new Vector2(hero.X, hero.Depth), hero.Facing, index, count));
        }

        static void Fire(Action<Moment> listeners, Moment m)
        {   // an effect that throws must not break the move
            foreach (Action<Moment> listener in listeners.GetInvocationList())
            {
                try { listener(m); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
