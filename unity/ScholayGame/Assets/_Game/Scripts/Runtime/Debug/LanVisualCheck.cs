#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using UnityEngine;

namespace ScholayGame
{
    /// Co-op guests are sent the name of each picture the host draws apart from the actors (LanVisual.Key) and find
    /// the picture by that name themselves (LanVisual.Resolve); a name that finds nothing is drawn as a white dot.
    /// This goes through the pictures that are sent by a frame's own name and checks that each name finds that same
    /// picture: every body frame of every clip (summons, pets, captured enemies), the frames of 雅美's card forms and
    /// 热烈's spirits, the 收服之灵 her captured pets turn into, the deer's hoof fire, and the strips of 热烈's doors.
    public static class LanVisualCheck
    {
        const int DoorStrips = 16;
        static readonly (string sheet, int frames)[] Sheets =
        {
            ("YamiForms/archerfish", 18), ("YamiForms/deer-hd", 42), ("YamiForms/yak-hd", 41), ("YamiForms/giraffe-hd", 32),
            ("YamiForms/embers", 5), ("Sprites/relie-water-spirit", 18), ("Sprites/relie-stone-golem-hd", 34),
            ("Sprites/relie-lava-beast-hd", 43), ("Sprites/relie-vine-unicorn-hd", 43), ("Sprites/relie-spirit-gate", 4),
            ("Sprites/relie-capture-spirit", 33),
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
            foreach (var (sheet, expected) in Sheets)
            {
                var frames = Resources.LoadAll<Sprite>(sheet);
                if (frames.Length != expected) return $"{sheet} has {frames.Length} frames, not {expected}";
                foreach (var frame in frames)
                {
                    if (LanVisual.Resolve(LanVisual.Key(frame), assets) != frame) return $"{frame.name} of {sheet}";
                    pictures++;
                    if (!sheet.EndsWith("spirit-gate", StringComparison.Ordinal)) continue;
                    float width = frame.rect.width / DoorStrips;
                    for (int strip = 0; strip < DoorStrips; strip++)
                    {
                        string name = $"{frame.name}-strip-{strip:00}";
                        var part = LanVisual.Resolve(name, assets);
                        if (!part || part.name != name || part.texture != frame.texture ||
                            Mathf.Abs(part.rect.x - (frame.rect.x + strip * width)) > .01f || Mathf.Abs(part.rect.width - width) > .01f)
                            return $"{name} of {sheet}";
                        pictures++;
                    }
                }
            }
            return null;
        }
    }
}
#endif
