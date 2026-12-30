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
                // 猿骑重铠 and 大圣重铠, drawn anew masked (12-23). The fourth air frame is the landing; down is three frames of
                // falling, two lying, four getting up.
                set.Add(role + "-idle", new Take(8, 1.44f));
                set.Add(role + "-walk", new Take(8, .72f));
                set.Add(role + "-run", new Take(7, .52f));
                set.Add(role + "-air", new Take(4, .48f));
                set.Add(role + "-hop", new Take(8, .40f));
                set.Add(role + "-dodge", new Take(7, .36f));
                set.Add(role + "-hurt", new Take(4, .28f));
                set.Add(role + "-down", new Take(9, 1.5f));
                set.Add(role + "-guard", new Take(7, .42f));
                set.Add(role + "-off", new Take(7, .49f));
                set.Add(role + "-on", new Take(8, .8f));   // the wind-up, stretched over the cast; the last is him standing in it
                set.Add(role + "-climb", new Take(8, .80f));   // on the ladder, seen from behind; its frame goes by the height
                set.Add(role + "-scrap", new Take(5, .35f));
                bool knight = role == "knight";
                // The hero's own K and his moves lend these their time; only the frame the blow lands on counts there.
                set.Add(role + "-strike", new Take(7, .50f, 3, .20f));
                set.Add(role + "-strike2", new Take(8, .50f, knight ? 2 : 3, .16f));
                set.Add(role + "-spin", new Take(7, .50f, 4, .22f));
                set.Add(role + "-slam", new Take(7, .56f, 4, .26f));
                set.Add(role + "-smash", new Take(7, .50f, knight ? 3 : 2, .20f));
                set.Add(role + "-ram", new Take(7, .50f, knight ? 2 : 3, .20f));
                set.Add(role + "-flip", new Take(7, .60f, knight ? 5 : 3, .30f));
                // J and J+L keep their own time
                set.Add(role + "-thrust", new Take(7, .42f, 2, .13f));
                set.Add(role + "-draw", new Take(7, .62f, knight ? 4 : 3, .34f));
            }
            set.Add("golden-blow", new Take(8, .460f, 6, .345f));
            // 猿之重械 (12-23): it cannot dodge or be knocked down, so it has neither; off is him climbing out, scrap its arms
            // sinking where he left them; the fourth air frame is the landing
            set.Add("rig-idle", new Take(8, 1.28f));
            set.Add("rig-walk", new Take(8, .80f));
            set.Add("rig-walkfire", new Take(8, .80f));
            set.Add("rig-punch1", new Take(7, .315f, 2, .135f));
            set.Add("rig-punch2", new Take(7, .315f, 2, .135f));
            set.Add("rig-dive", new Take(4, .22f));
            set.Add("rig-air", new Take(4, .48f));
            set.Add("rig-hurt", new Take(7, .42f));
            set.Add("rig-reload", new Take(6, .6f));   // two pictures of lifting the gun, four of a shell going in
            set.Add("rig-airshot", new Take(4, .46f));
            set.Add("rig-off", new Take(7, .49f));
            set.Add("rig-climb", new Take(8, .80f));
            set.Add("rig-scrap", new Take(5, .35f));
            return set;
        }

        internal static IEnumerable<string> All => takes.Keys;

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

