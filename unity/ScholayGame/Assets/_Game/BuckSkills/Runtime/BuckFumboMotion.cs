using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Individual sprites use one foot pivot and are registered by the same keys on the host and guest.
    internal static class BuckFumboMotion
    {
        const string Folder = "BuckSkills/FumboMotion/";
        internal const string Prefix = "fmb-";
        internal const float PetWindup = .16f;
        internal const float PetRecovery = .24f;

        readonly struct Take
        {
            internal readonly int frames, contact;
            internal readonly float seconds, windup;
            internal Take(int frames, float seconds, int contact = -1, float windup = 0f)
            { this.frames = frames; this.seconds = seconds; this.contact = contact; this.windup = windup; }
        }

        static readonly Dictionary<string, Take> takes = MakeTakes();
        static readonly Dictionary<string, LayeredClip> loaded = new();

        static Dictionary<string, Take> MakeTakes()
        {
            var set = new Dictionary<string, Take>();
            foreach (string role in new[] { "knight", "king" })
            {
                set.Add(role + "-idle", new Take(4, .96f));
                set.Add(role + "-walk", new Take(8, .64f));
                set.Add(role + "-air", new Take(3, .36f));
                set.Add(role + "-hurt", new Take(4, .28f));
                set.Add(role + "-down", new Take(4, 1f));
            }
            // Original strike windows: sword .325/.560 s, extending staff .290/.535 s.
            set.Add("knight-strike", new Take(8, .560f, 4, .325f));
            set.Add("king-strike", new Take(8, .535f, 4, .290f));
            set.Add("golden-blow", new Take(8, .460f, 6, .345f));
            foreach (string role in new[] { "sage", "retinue" })
            {
                set.Add(role + "-enter", new Take(6, .36f));
                set.Add(role + "-idle", new Take(4, .88f));
                set.Add(role + "-run", new Take(6, .48f));
                set.Add(role + "-strike", new Take(8, PetWindup + PetRecovery, 4, PetWindup));
            }
            return set;
        }

        internal static LayeredClip Clip(string take)
        {
            if (take == null || !takes.TryGetValue(take, out var spec)) return null;
            if (loaded.TryGetValue(take, out var existing)) return existing;
            var body = new Sprite[spec.frames];
            for (int i = 0; i < body.Length; i++)
            {
                body[i] = Resources.Load<Sprite>(Folder + take + "_" + i.ToString("D2"));
                if (!body[i]) { loaded[take] = null; return null; }
            }
            var clip = ScriptableObject.CreateInstance<LayeredClip>();
            clip.name = clip.id = Prefix + take;
            clip.body = body;
            clip.frameSeconds = new float[body.Length];
            for (int i = 0; i < body.Length; i++)
                clip.frameSeconds[i] = spec.contact < 0 ? spec.seconds / body.Length :
                    i < spec.contact ? spec.windup / spec.contact : (spec.seconds - spec.windup) / (body.Length - spec.contact);
            if (take == "golden-blow") clip.projectileReleaseFrame = spec.contact;
            else clip.impactFrame = spec.contact;
            return loaded[take] = clip;
        }

        internal static LayeredClip ResolveClip(string id) =>
            id.StartsWith(Prefix, StringComparison.Ordinal) ? Clip(id.Substring(Prefix.Length)) : null;

        internal static Sprite ResolveSprite(string name)
        {
            int split = name.LastIndexOf('_');
            if (split <= 0 || split + 3 != name.Length || !int.TryParse(name.Substring(split + 1), out var frame)) return null;
            var clip = Clip(name.Substring(0, split));
            return clip && frame >= 0 && frame < clip.FrameCount ? clip.body[frame] : null;
        }

        internal static int At(LayeredClip clip, float age, bool loop)
        {
            if (loop) age = Mathf.Repeat(age, BuckSkillCombat.FrameTime(clip, clip.FrameCount));
            return BuckSkillCombat.FumboFrame(clip, age);
        }
    }
}

