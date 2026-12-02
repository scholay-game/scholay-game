using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // The same PixelLab frame supplies the body sprite and its gun socket.
    internal static class BuckRecorderArt
    {
        [Serializable]
        sealed class Contract { public int schemaVersion; public Track[] clips; }
        [Serializable]
        internal sealed class Cell
        {
            public int atMs;
            public string sprite, frontSprite;
            public Vector2 grip;
            public float propAngleDeg;
            public bool bagOccludesProp;
        }
        [Serializable]
        internal sealed class Track
        {
            public string id;
            public int ppu, durationMs, handoffT0Ms;
            public Vector2 pivot;
            public Cell[] frames;
            [NonSerialized] public LayeredClip clip;

            internal int At(float seconds)
            {
                int ms = Mathf.RoundToInt(seconds * 1000f);
                for (int i = 1; i < frames.Length; i++)
                    if (frames[i].atMs > ms) return i - 1;
                return frames.Length - 1;
            }

            internal Vector3 Socket(int frame, Vector3 foot, Vector2 scale, float sign)
            {
                Vector2 grip = frames[frame].grip;
                return foot + new Vector3((grip.x - pivot.x) * sign * scale.x / ppu, (pivot.y - grip.y) * scale.y / ppu);
            }
        }

        static readonly Dictionary<string,Track> Tracks = new();
        static readonly Dictionary<string,Sprite> Sprites = new();
        static readonly Dictionary<Sprite,string> ForegroundKeys = new();
        static bool loaded, spin;
        internal static bool SpinActive { get { Load(); return spin; } }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            var json = Resources.Load<TextAsset>("BuckSkills/RecorderRelaySpin/contract");
            spin = json;
            if (!json) json = Resources.Load<TextAsset>("BuckSkills/RecorderRelay/contract");
            if (!json) return;
            var data = JsonUtility.FromJson<Contract>(json.text);
            if (data?.schemaVersion != 1 || data.clips == null) return;
            foreach (var track in data.clips)
            {
                if (track.frames == null || track.frames.Length == 0 || track.ppu <= 0) continue;
                var sprites = Array.ConvertAll(track.frames, f => Resources.Load<Sprite>(f.sprite));
                if (Array.Exists(sprites, s => !s)) continue;
                var clip = ScriptableObject.CreateInstance<LayeredClip>();
                clip.id = "relay-" + track.id;
                clip.name = clip.id;
                clip.body = sprites;
                clip.over = Array.ConvertAll(track.frames, f => string.IsNullOrEmpty(f.frontSprite) ? null : Resources.Load<Sprite>(f.frontSprite));
                track.clip = clip;
                Tracks[track.id] = track;
                foreach (var sprite in sprites) Sprites[sprite.name] = sprite;
                foreach (var front in clip.over)
                {
                    if (!front) continue;
                    string key = "relay-hand-" + front.name;
                    ForegroundKeys[front] = key;
                    Sprites[key] = front;
                }
            }
        }

        internal static Track Get(string id) { Load(); Tracks.TryGetValue(id, out var track); return track; }

        internal static LayeredClip ResolveClip(string id) =>
            id.StartsWith("relay-", StringComparison.Ordinal) ? Get(id.Substring(6))?.clip : null;

        internal static Sprite ResolveSprite(string id)
        {
            if (string.IsNullOrEmpty(id) || !(id.StartsWith("pet-", StringComparison.Ordinal) ||
                id.StartsWith("buck-", StringComparison.Ordinal) || id.StartsWith("relay-hand-", StringComparison.Ordinal))) return null;
            Load();
            return Sprites.TryGetValue(id, out var sprite) ? sprite : null;
        }

        internal static string SpriteKey(Sprite s) => ForegroundKeys.TryGetValue(s, out var key) ? key : s.name;

        internal static Track Buck(float age, out int frame)
        {
            if (SpinActive)
            {
                var pass = Get("buck-throw");
                frame = pass?.At(BuckRecorderSpin.PoseTime(age)) ?? 0;
                return pass;
            }
            var track = Get(age < .08f ? "buck-throw" : "buck-catch");
            frame = track?.At(age + (track.handoffT0Ms / 1000f)) ?? 0;
            return track;
        }

        internal static Track Monkey(float age, float shellProgress, out int frame)
        {
            if (SpinActive && age < BuckRecorderSpin.Finish)
            {
                var pass = Get("pet-offer");
                frame = pass?.At(BuckRecorderSpin.PoseTime(age)) ?? 0;
                return pass;
            }
            bool offering = age < .06f;
            string id = offering ? "pet-offer" : age < .19f ? "pet-catch" : shellProgress >= 0f ? "pet-shell" : "pet-offer";
            var track = Get(id);
            float time = offering ? age + (track?.handoffT0Ms ?? 0) / 1000f :
                age < .19f ? age : shellProgress >= 0f ? shellProgress * (track?.durationMs ?? 0) / 1000f : 0f;
            frame = track?.At(time) ?? 0;
            return track;
        }
    }
}
