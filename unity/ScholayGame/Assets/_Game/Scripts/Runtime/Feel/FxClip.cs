using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Library effect clips: Resources/FxLib/<id>.png, one sheet holding every frame, and <id>.json with the frame
    /// rects, pivot, pace, contact frame, blend and light colour (scripts/build_fxlib.py makes both from
    /// asset-library/vfx). The frames are cut here on first use and named fxlib-<id>-NN, the name a co-op guest
    /// resolves a replicated frame by (LanVisual.Resolve).
    /// Play shows a clip as an FxParticle, so it is placed, sized, tinted and moved like any other effect sprite.
    /// Fx.Spawn plays a clip in place of the still sprite of the same name (art: "fx-hit" and so on).
    public static class FxClip
    {
        public const string Prefix = "fxlib-";

        public sealed class Data
        {
            public string id;
            public Sprite[] frames;
            public float fps;
            public bool loop, additive;
            public int contact;          // the frame where the hit lands
            public Color light;          // the clip's light colour (white when the library gives none)
            public float lightRange;     // the library's light reach in its own units (0 = none given)
            public int spawnFrom;        // Fx.Spawn: the first frame shown,
            public float spawnLife;      // and how many times the still sprite's life the frames take
            public float Seconds => frames.Length / fps;
        }

        [Serializable]
        sealed class Meta
        {
            public int[] rects;          // x, y, width, height per frame, in texture pixels from the bottom-left
            public float[] pivot;
            public float ppu = 100f, fps = 24f, light_range, spawn_life = 1f;
            public bool loop;
            public int contact, spawn_from;
            public string blend;
            public float[] light;
        }

        static readonly Dictionary<string, Data> Cache = new();
        static Material additive;

        /// The clip called id, or null when Resources/FxLib has none. Either answer is remembered.
        public static Data Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            // frames cut at runtime can be destroyed under a kept cache (leaving play mode in the editor): cut them again
            if (Cache.TryGetValue(id, out var data) && (data == null || data.frames[0])) return data;
            return Cache[id] = Load(id);
        }

        static Data Load(string id)
        {
            var json = Resources.Load<TextAsset>("FxLib/" + id);
            if (!json) return null;
            var tex = Resources.Load<Texture2D>("FxLib/" + id);
            var meta = JsonUtility.FromJson<Meta>(json.text);
            if (!tex || meta.rects == null || meta.rects.Length < 4)
            {
                Debug.LogWarning($"[FxClip] {id}: sheet or frame rects missing");
                return null;
            }
            int n = meta.rects.Length / 4;
            var pivot = meta.pivot is { Length: 2 } ? new Vector2(meta.pivot[0], meta.pivot[1]) : new Vector2(.5f, .5f);
            var frames = new Sprite[n];
            for (int i = 0; i < n; i++)
            {
                var r = new Rect(meta.rects[4 * i], meta.rects[4 * i + 1], meta.rects[4 * i + 2], meta.rects[4 * i + 3]);
                frames[i] = Sprite.Create(tex, r, pivot, meta.ppu, 0, SpriteMeshType.FullRect);
                frames[i].name = $"{Prefix}{id}-{i:00}";
            }
            return new Data
            {
                id = id, frames = frames, fps = Mathf.Max(1f, meta.fps), loop = meta.loop, additive = meta.blend == "add",
                contact = Mathf.Clamp(meta.contact, 0, n - 1),
                light = meta.light is { Length: 3 } ? new Color(meta.light[0], meta.light[1], meta.light[2]) : Color.white,
                lightRange = meta.light_range,
                spawnFrom = Mathf.Clamp(meta.spawn_from, 0, n - 1), spawnLife = Mathf.Max(.1f, meta.spawn_life)
            };
        }

        /// A replicated frame by its name, fxlib-<id>-NN; null for any other name.
        public static Sprite Resolve(string name)
        {
            if (string.IsNullOrEmpty(name) || !name.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            int dash = name.LastIndexOf('-');
            if (dash <= Prefix.Length || !int.TryParse(name.Substring(dash + 1), out int i)) return null;
            var clip = Get(name.Substring(Prefix.Length, dash - Prefix.Length));
            return clip != null && i >= 0 && i < clip.frames.Length ? clip.frames[i] : null;
        }

        /// Glow added as light (Resources/SkillFxAdditive.shader), for clips built with blend "add".
        public static Material Additive
        {
            get
            {
                if (additive) return additive;
                var shader = Shader.Find("Scholay/SkillFxAdditive");
                return shader ? additive = new Material(shader) : null;
            }
        }

        /// Plays clip id with its pivot at pos; returns null when there is no such clip.
        /// width: world width of a frame (0 = the clip's own size). seconds: run the frames over this long (0 = the
        /// clip's own pace). loop: repeat until destroyed. first / stopAt: the frames shown (stopAt -1 = the last).
        /// hold keeps the last frame that long, then it fades out over fade seconds (0 = gone at once).
        /// velocity, gravity and grow (end width over start width) move it like any effect sprite; follow parents it
        /// so it rides along at the same world size. duration limits a loop's life. squash flattens it onto the floor (DepthBody.DepthToScreen for a
        /// ring lying on the ground). light > 0 flashes a point light of the clip's colour.
        /// share replicates it to co-op guests (LanVisual.Track); leave it off for effects guests replay themselves,
        /// such as hits.
        public static FxParticle Play(string id, Vector3 pos, int order, float width = 0f, float angle = 0f, bool flip = false,
            Color? tint = null, float seconds = 0f, bool loop = false, int first = 0, int stopAt = -1, float hold = 0f,
            float fade = 0f, Vector2 velocity = default, float gravity = 0f, float grow = 1f, Transform follow = null,
            float light = 0f, float squash = 1f, bool share = false, float duration = 0f)
        {
            var clip = Get(id);
            if (clip == null) return null;
            int a = Mathf.Clamp(first, 0, clip.frames.Length - 1);
            int b = stopAt < 0 ? clip.frames.Length - 1 : Mathf.Clamp(stopAt, a, clip.frames.Length - 1);
            int count = b - a + 1;
            float frameSeconds = seconds > 0f ? seconds / count : 1f / clip.fps;
            float run = count * frameSeconds;
            hold = Mathf.Max(0f, hold);
            fade = Mathf.Max(0f, fade);
            // a loop lives for duration (fading over its last fade seconds), or until destroyed when duration is 0
            float life = loop ? (duration > 0f ? duration : float.PositiveInfinity) : run + hold + fade;

            var go = new GameObject("FxClip " + id);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, 0, angle);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = clip.frames[a];
            sr.color = tint ?? Color.white;
            sr.sortingOrder = order;
            sr.flipX = flip;
            if (clip.additive && Additive) sr.sharedMaterial = Additive;
            var p = go.AddComponent<FxParticle>();
            float w = width > 0f ? width : clip.frames[a].bounds.size.x;
            p.Init(sr, life, w, w * grow, velocity, gravity);
            p.Animate(clip.frames, a, b, frameSeconds, loop, loop ? Mathf.Max(0f, life - fade) : run + hold);
            if (!Mathf.Approximately(squash, 1f)) p.Squash(squash);
            if (follow) p.Follow(follow);
            if (light > 0f) SkillFx.Flash(pos, clip.light, Mathf.Max(1.2f, w * 1.4f), light, Mathf.Clamp(run * .6f, .15f, .8f), share: share);
            if (share) LanVisual.Track(p);
            return p;
        }

        /// World size of one frame of clip id at its own pixels per unit (zero when there is no such clip).
        public static Vector2 Size(string id)
        {
            var clip = Get(id);
            return clip != null ? (Vector2)clip.frames[0].bounds.size : Vector2.zero;
        }

        /// Animates a renderer the caller keeps (a shield bubble, an aura, a target marker) through clip id, looping;
        /// the caller still places, scales and tints it. Returns false, leaving the renderer alone, when there is no
        /// such clip. The frames keep their names, so a tracked renderer replicates.
        public static bool Loop(SpriteRenderer sr, string id, float fps = 0f)
        {
            var clip = Get(id);
            if (clip == null || !sr) return false;
            if (!sr.TryGetComponent(out FxLoop loop)) loop = sr.gameObject.AddComponent<FxLoop>();
            loop.Init(sr, clip.frames, fps > 0f ? fps : clip.fps);
            return true;
        }
    }

    /// Steps a kept renderer's sprite through a clip's frames, looping (FxClip.Loop). Scaled time, so it pauses with
    /// hit-stop like every other effect.
    public sealed class FxLoop : MonoBehaviour
    {
        SpriteRenderer sr;
        Sprite[] frames;
        float fps, age;

        internal void Init(SpriteRenderer renderer, Sprite[] clipFrames, float framesPerSecond)
        {
            sr = renderer; frames = clipFrames; fps = framesPerSecond; age = 0f;
            sr.sprite = frames[0];
        }

        /// Starts part of the way through the round (a share of it), so that several side by side do not move as one.
        internal void Skip(float share)
        {
            age += share * frames.Length / fps;
            sr.sprite = frames[(int)(age * fps) % frames.Length];
        }

        void Update()
        {
            if (!sr || frames == null) return;
            age += Time.deltaTime;
            sr.sprite = frames[(int)(age * fps) % frames.Length];
        }
    }
}
