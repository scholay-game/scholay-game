using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 主创 12-21「所有按段触发的，每段的动作都要独立有区别，不能用一个动画反复播放多次」: which body motion each segment of a
    /// segmented move plays (Tb's taps of K: ComboStance; Ua's shots of J: FireSupply; any move with SkillMoments.Segment).
    /// The art fills Resources/SegmentMotions.json, one row a move: the skill id and the clip names (GameAssets clips) for
    /// segment 0, 1, 2 ... (the list repeats when the move has more segments than names). A name the game does not have yet is
    /// skipped; with none of a row's names present, the kit's own placeholders take turns (a few different existing motions,
    /// never one motion over and over). The clip and its frame reach co-op guests with the hero's frame as before.
    internal static class SegmentMotions
    {
        [Serializable] sealed class Row { public string skill; public string[] motions; public int per; }
        [Serializable] sealed class Table { public Row[] moves; }

        static Dictionary<string, string[]> table;
        static readonly Dictionary<string, int> per = new();

        /// 主创 12-21 清单二: the fast guns count a burst as one segment, changing pose every few shots (two motions a move),
        /// not every shot. Shots per motion; a row's "per" in the table overrides it.
        static readonly Dictionary<string, int> FastBursts = new()
        {
            ["rhino.ustadi.rapid.ult"] = 10,    // 铁花加特林 40
            ["rhino.ustadi.rapid.b"] = 10,      // 火树银花 20
            ["gorilla.ustadi.rapid.a"] = 5,     // Origin-12 10
            ["gorilla.ustadi.rapid.ult"] = 10,  // 双乌兹 40 beats
        };

        /// Which motion a shot or segment shows: the segment itself, or for a fast burst its block of shots.
        internal static int Block(string skillId, int index)
        {
            _ = Rows;
            int n = skillId != null && per.TryGetValue(skillId, out var p) ? p :
                skillId != null && FastBursts.TryGetValue(skillId, out var f) ? f : 1;
            return n > 1 ? Mathf.Max(0, index) / n : index;
        }

        static Dictionary<string, string[]> Rows
        {
            get
            {
                if (table != null) return table;
                table = new Dictionary<string, string[]>();
                var text = Resources.Load<TextAsset>("SegmentMotions");
                if (!text) return table;
                try
                {
                    var t = JsonUtility.FromJson<Table>(text.text);
                    if (t?.moves != null)
                        foreach (var row in t.moves)
                        {
                            if (string.IsNullOrEmpty(row?.skill)) continue;
                            if (row.motions != null && row.motions.Length > 0) table[row.skill] = row.motions;
                            if (row.per > 0) per[row.skill] = row.per;
                        }
                }
                catch (Exception e) { Debug.LogException(e); }
                return table;
            }
        }

        /// The art's name for this segment, if any (null when the table has no row for the move).
        internal static string Named(string skillId, int index) => NamedAt(skillId, Block(skillId, index));
        static string NamedAt(string skillId, int index) =>
            skillId != null && Rows.TryGetValue(skillId, out var names) ? names[Mod(index, names.Length)] : null;

        /// The clip segment `index` of the move plays: the art's from the table when the game has it, otherwise the kit's
        /// placeholders in turn (index mod their count, skipping missing ones). Null when nothing at all is there.
        internal static LayeredClip Clip(PlayerController p, string skillId, int index, params string[] placeholders)
        {
            index = Block(skillId, index);
            if (!p || !p.assets) return null;
            if (skillId != null && Rows.TryGetValue(skillId, out var names))
            {
                var art = p.assets.Clip(names[Mod(index, names.Length)]);
                if (art) return art;
            }
            return Rotate(p, index, placeholders);
        }

        /// The art's clip for this segment, or null when the table has none the game knows (no placeholders).
        internal static LayeredClip ArtClip(PlayerController p, string skillId, int index)
        {
            if (!p || !p.assets || skillId == null || !Rows.TryGetValue(skillId, out var names)) return null;
            return p.assets.Clip(names[Mod(Block(skillId, index), names.Length)]);
        }

        /// Firing on the move: `clip` is a shot's standing motion; while the hero walks or is in the air this is the art's loop
        /// for it, `<clip>-walk` or `<clip>-air`, or one for the whole skill, without the last word of the name
        /// (zebra-fall-cast-1 → zebra-fall-cast-walk). 元素之门's two share 元素陨落's legs (same hands-out cast). Null while
        /// standing, or when the game has no such clip. The loop runs on its own clock: shots come faster than a step, and the legs must not start over with each.
        internal static LayeredClip Moving(PlayerController p, LayeredClip clip, out int frame, bool? walking = null)
        {
            frame = 0;
            if (!p || !p.assets || !clip) return null;
            string how = p.State == PlayerState.Air ? "-air" : walking ?? p.Moving ? "-walk" : null;
            if (how == null) return null;
            var key = (clip.id, how);
            if (!OnTheMove.TryGetValue(key, out var loop) || (!loop && !ReferenceEquals(loop, null)))
            {
                int cut = clip.id.LastIndexOf('-');
                string all = cut > 0 ? clip.id.Substring(0, cut) : clip.id;
                loop = p.assets.Clip(clip.id + how, all + how, (all == "zebra-gate-push" ? "zebra-fall-cast" : all) + how);
                OnTheMove[key] = loop ? loop : null;
            }
            if (!loop || loop.FrameCount == 0) return null;
            float cycle = ClipPlayer.Cycle(loop);
            float at = cycle > 0f ? Mathf.Repeat(Time.time, cycle) : 0f;
            for (; frame < loop.FrameCount - 1; frame++)
                if ((at -= ClipPlayer.Seconds(loop, frame)) < 0f) break;
            return loop;
        }
        static readonly Dictionary<(string, string), LayeredClip> OnTheMove = new();

        /// Same, for placeholders that are already loaded clips (null entries skipped).
        internal static LayeredClip Clip(PlayerController p, string skillId, int index, LayeredClip[] placeholders)
        {
            index = Block(skillId, index);
            if (p && p.assets && skillId != null && Rows.TryGetValue(skillId, out var names))
            {
                var art = p.assets.Clip(names[Mod(index, names.Length)]);
                if (art) return art;
            }
            if (placeholders == null || placeholders.Length == 0) return null;
            for (int i = 0; i < placeholders.Length; i++)
            {
                var c = placeholders[Mod(index + i, placeholders.Length)];
                if (c) return c;
            }
            return null;
        }

        static LayeredClip Rotate(PlayerController p, int index, string[] placeholders)
        {
            if (placeholders == null || placeholders.Length == 0) return null;
            for (int i = 0; i < placeholders.Length; i++)
            {
                var c = p.assets.Clip(placeholders[Mod(index + i, placeholders.Length)]);
                if (c) return c;
            }
            return null;
        }

        /// For moves whose timing (hit frames, steps, length) is set by one designed clip but whose segment is drawn with
        /// another (a placeholder or the art's): the frame of `shown` at the same share of the way through as `frame` of
        /// `timing` plus `within` (0..1 of the way through that frame). The designed clip keeps the clock; the drawing follows.
        internal static int MapFrame(LayeredClip timing, LayeredClip shown, int frame, float within = 0f)
        {
            if (!shown || shown.FrameCount == 0) return 0;
            if (!timing || shown == timing || timing.FrameCount == 0) return Mathf.Clamp(frame, 0, shown.FrameCount - 1);
            float share = (Mathf.Clamp(frame, 0, timing.FrameCount - 1) + Mathf.Clamp01(within)) / timing.FrameCount;
            return Mathf.Clamp(Mathf.FloorToInt(share * shown.FrameCount), 0, shown.FrameCount - 1);
        }

        static int Mod(int i, int n) => n <= 0 ? 0 : ((i % n) + n) % n;

        /// For tests: forget the loaded table.
        internal static void Reload() { table = null; per.Clear(); }
    }
}
