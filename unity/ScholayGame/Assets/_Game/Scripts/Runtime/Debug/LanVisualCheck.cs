#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using UnityEngine;

namespace ScholayGame
{
    /// Co-op guests are sent the name of each picture the host draws apart from the actors (LanVisual.Key) and find
    /// the picture by that name themselves (LanVisual.Resolve); a name that finds nothing is drawn as a white dot.
    /// This goes through the pictures that are sent by a frame's own name and checks that each name finds that same
    /// picture: every body frame of every clip (summons, pets, captured enemies), the frames of 雅美's card forms and
    /// 热烈's spirits, the 收服之灵 her captured pets turn into, 热烈's doors of light, and the parts of
    /// 牛犀犀's vehicles. A form's frame must also be known to RoomStand, or a guest's copy is not shaded as the host's.
    public static class LanVisualCheck
    {
        static readonly (string sheet, int frames)[] Sheets =
        {
            ("YamiForms/archerfish", 15), ("YamiForms/giraffe-hd", 23), ("YamiForms/giraffe-low", 31), ("YamiForms/giraffe-rein", 8),
            ("YamiForms/giraffe-more", 22), ("YamiForms/giraffe-cast", 7), ("YamiForms/giraffe-run", 16), ("YamiForms/giraffe-swing", 18), ("Sprites/relie-stone-golem-more", 56),
            ("YamiForms/yami-crane-dodge", 13), ("YamiForms/yami-crane-down", 17), ("YamiForms/yami-crane-draw", 9), ("YamiForms/yami-crane-hold", 9), ("YamiForms/yami-crane-hurt", 9), ("YamiForms/yami-crane-idle", 9), ("YamiForms/yami-crane-jump", 13), ("YamiForms/yami-crane-kick", 21), ("YamiForms/yami-crane-release", 17), ("YamiForms/yami-crane-run", 13), ("YamiForms/yami-crane-throw", 17), ("YamiForms/yami-darts", 16), ("YamiForms/yami-mantis-cut", 21), ("YamiForms/yami-mantis-dash", 13), ("YamiForms/yami-mantis-flip", 17), ("YamiForms/yami-mantis-ready", 9), ("YamiForms/yami-mantis-down", 17), ("YamiForms/yami-mantis-fist", 21), ("YamiForms/yami-mantis-hold", 9), ("YamiForms/yami-mantis-hurt", 9), ("YamiForms/yami-mantis-idle", 9), ("YamiForms/yami-mantis-jump", 13), ("YamiForms/yami-mantis-run", 13),
            ("Sprites/relie-lava-beast-more", 48), ("Sprites/relie-stone-throw", 6), ("Sprites/relie-lava-spit", 8), ("Sprites/relie-vine-lash", 6), ("Sprites/relie-vine-unicorn-more", 47),
            ("Sprites/relie-water-spirit", 17), ("Sprites/relie-stone-golem-hd", 34),
            ("Sprites/relie-lava-beast-hd", 43), ("Sprites/relie-vine-unicorn-hd", 43),
            ("Sprites/relie-capture-spirit", 33), ("Sprites/relie-talisman-light-gate", 36), ("Sprites/relie-talisman-light-gate-floor", 36),
            ("Sprites/relie-recall-light-gate", 48), ("Sprites/relie-recall-light-gate-floor", 48),
            ("Sprites/relie-wood-light-gate", 60), ("Sprites/relie-wood-light-gate-floor", 60), ("Sprites/relie-fire-light-gate", 48), ("Sprites/relie-fire-light-gate-floor", 48),
            ("Sprites/relie-element-light-gate", 80), ("Sprites/relie-element-light-gate-floor", 80), ("Sprites/relie-trigram-light-gate", 84),
            ("Sprites/relie-trigram-light-gate-floor", 84), ("Sprites/relie-trigram-light-gate-dark", 84), ("Sprites/relie-trigram-sign", 8),
            ("Sprites/relie-knight-lance", 34), ("Sprites/relie-knight-blade", 38), ("Sprites/relie-knight-slash", 11), ("Sprites/relie-knight-slam", 12), ("Sprites/relie-knight-dust", 8),
        };

        static bool Same(Sprite found, Sprite sent) =>
            found && (found == sent || (found.name == sent.name && found.texture == sent.texture && found.rect == sent.rect));

        /// The first picture its name does not find, or null. clips and pictures count what was checked.
        public static string Broken(GameAssets assets, out int clips, out int pictures)
        {
            clips = pictures = 0;
            if (!assets) return "no GameAssets to look the clips up in";
            foreach (var clip in assets.clips)
            {
                if (!clip) continue;
                clips++;
                for (int i = 0; i < clip.body.Length; i++)
                {
                    var frame = clip.body[i];
                    if (!frame) continue;
                    if (!Same(LanVisual.Resolve(LanVisual.Key(frame), assets), frame)) return $"{frame.name} (frame {i} of clip {clip.id})";
                    pictures++;
                }
            }
            foreach (string take in BuckFumboMotion.All)
            {   // Buck's armours and summons, a picture a frame: the clip by its name, each picture by its own
                var clip = BuckFumboMotion.Clip(take);
                if (!clip) return $"a picture of {take} is missing";
                if (BuckFumboMotion.ResolveClip(clip.id) != clip) return $"clip {clip.id}";
                clips++;
                foreach (var frame in clip.body)
                {
                    if (!Same(LanVisual.Resolve(LanVisual.Key(frame), assets), frame)) return $"{frame.name} of {take}";
                    pictures++;
                }
            }
            foreach (var (sheet, expected) in Sheets)
            {
                var frames = Resources.LoadAll<Sprite>(sheet);
                if (frames.Length != expected) return $"{sheet} has {frames.Length} frames, not {expected}";
                foreach (var frame in frames)
                {
                    if (LanVisual.Resolve(LanVisual.Key(frame), assets) != frame) return $"{frame.name} of {sheet}";
                    if (sheet.StartsWith("YamiForms/", StringComparison.Ordinal) && sheet is not "YamiForms/giraffe-rein" and not "YamiForms/yami-darts" && !RoomStand.Knows(frame.name))
                        return $"{frame.name} of {sheet}, which RoomStand does not know";
                    pictures++;
                }
            }
            foreach (var part in RhinoRigArt.All)
            {
                var frames = RhinoRigArt.Frames(part);
                if (frames.Length == 0) return $"no pictures of {part}";
                foreach (var frame in frames)
                {
                    if (LanVisual.Resolve(LanVisual.Key(frame), assets) != frame) return $"{frame.name} of 牛犀犀's vehicles";
                    pictures++;
                }
            }
            return null;
        }
    }
}
#endif
