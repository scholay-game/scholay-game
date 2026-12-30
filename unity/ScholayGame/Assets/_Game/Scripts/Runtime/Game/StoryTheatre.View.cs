using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The scene's camera, light and sounds.
    internal sealed partial class StoryTheatre
    {
        // ------------------------------------------------------------------ camera

        Vector2 eye, eyeFrom;            // what the camera looks at: x and depth on the floor
        Func<Vector2> eyeTo;
        float panAt, panFor, zoom = 1f, zoomFrom = 1f, zoomTo = 1f, fullSize, lastSize;
        Puppet watch, speaker;
        string pushed;
        Camera cam;

        /// How close the camera stands while people talk and act: they are larger, and lowered so the card does not hide them.
        const float Talking = .8f, BigTall = 3.9f;

        void FirstLook()
        {
            foreach (var r in Scene.rows)
                if (r.type == "shot" && Find(r.target, out _)) { Look(r.target, 1f, 0f); return; }
                else if (r.type == "shot" && !string.IsNullOrEmpty(r.place) && r.place != place.name) break;
            Look("gorilla", 1f, 0f);
        }

        void Look(string target, float close, float seconds)
        {
            if (Scene.id == "1-1" && target == "病床") target = "student";   // who lies in the beds, not the empty ones
            if (!Find(target, out var at)) at = eye;
            var p = One(target);
            eyeFrom = eye; zoomFrom = zoom;
            eyeTo = () => p != null && !p.off ? p.At : at;
            if (target == "玻璃舱" && close < 1f) eyeTo = () => new Vector2(at.x, DepthBody.MaxDepth);   // the row of tanks, not the floor before it
            zoomTo = close; pushed = close < 1f ? target : null; watch = null;
            panAt = 0f; panFor = seconds;
            if (seconds <= 0f) { eye = eyeTo(); zoom = close; eyeTo = null; }
        }

        /// Keep this one in the picture from now on.
        void Watch(Puppet p) { if (eyeTo == null || pushed == null) watch = p; }

        void Speaker(string who)
        {
            if (speaker != null) { speaker.npc.SetTalking(false); speaker = null; }
            if (who == null) return;
            speaker = One(who);
            if (speaker == null || speaker.off) { speaker = null; return; }
            speaker.npc.SetTalking(true);
            watch = speaker;
            float gap = Mathf.Abs(speaker.At.x - (eyeTo != null ? eyeTo().x : eye.x));
            if (!Strolling && gap > HalfWidth * zoom * .9f)
            {   // nobody is heard for long before they are seen
                eyeFrom = eye; zoomFrom = zoom; zoomTo = Talking; pushed = null;
                var p = speaker; eyeTo = () => p.At; panAt = 0f; panFor = .6f;
            }
        }

        internal string Speaking => speaker?.person;
        /// Which side of the card this one's portrait is on. Near the middle of the picture, or speaking on, it stays where it was.
        internal bool SpeakerOnLeft
        {
            get
            {
                if (speaker == null) return true;
                bool left = speaker.At.x <= eye.x;
                if (sides.TryGetValue(speaker.person, out bool was) && (speaker.person == lastSpoke || Mathf.Abs(speaker.At.x - eye.x) < 1.6f)) left = was;
                sides[speaker.person] = left; lastSpoke = speaker.person;
                return left;
            }
        }
        readonly Dictionary<string, bool> sides = new();
        string lastSpoke;

        void TickLook(float dt)
        {
            if (Strolling) return;
            if (eyeTo != null)
            {
                panAt += dt;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(panAt / Mathf.Max(.01f, panFor)));
                eye = Vector2.Lerp(eyeFrom, eyeTo(), k);
                zoom = Mathf.Lerp(zoomFrom, zoomTo, k);
                if (panAt >= panFor) eyeTo = null;
                return;
            }
            if (watch == null || watch.off) return;
            float half = HalfWidth * .4f;
            var at = watch.At;
            float off = at.x - eye.x;
            // out of a close picture's frame: the camera draws back as it turns to whoever acts now
            if (pushed != null && watch.person != pushed && Mathf.Abs(off) > half * zoom) pushed = null;
            if (pushed == null) zoom = Mathf.MoveTowards(zoom, Talking, dt * .35f);
            var want = eye;
            if (Mathf.Abs(off) > half * zoom) want.x = at.x - Mathf.Sign(off) * half * zoom * .8f;
            if (Mathf.Abs(at.y - eye.y) > 1.2f) want.y = at.y;
            eye = Vector2.Lerp(eye, want, 1f - Mathf.Exp(-3.2f * dt));
        }

        float HalfWidth => cam ? Mathf.Min(9.6f, (fullSize > 0f ? fullSize : cam.orthographicSize) * cam.aspect) : 9.6f;

        /// Where the camera rig stands for this frame; sets how close it is.
        internal bool Frame(out Vector2 rig)
        {
            rig = default;
            if (Strolling) return false;
            if (!cam) cam = Camera.main;
            if (!cam) return false;
            if (!Mathf.Approximately(cam.orthographicSize, lastSize)) fullSize = cam.orthographicSize;   // the window was fitted anew (CameraFit)
            cam.orthographicSize = lastSize = fullSize * zoom;
            float half = HalfWidth * zoom, lo = LevelDirector.RoomMinX + half, hi = LevelDirector.RoomMaxX - half;
            float y = LevelDirector.CameraY(eye.y) - fullSize * (1f - zoom) * (eye.y > DepthBody.MaxDepth * .8f ? 0f : .9f);
            float size = cam.orthographicSize, bar = size * 2f * StoryStage.BarShare;   // the picture may end under the black bar, never above it
            foreach (var p in puppets)   // a close picture never cuts a head off
                if (p.drawn && !p.off && !p.fallen && !p.seated && (p == speaker || p == watch || p.person == pushed || p.big && Mathf.Abs(p.At.x - eye.x) < half * .9f))
                    y = Mathf.Max(y, DepthBody.ScreenY(p.At.y) + (p.big ? BigTall : 2.3f) * DepthBody.Scale(p.At.y) - size * .8f);
            y = Mathf.Max(y, PaintedRoom.RoomBottom + size - bar);
            y = Mathf.Lerp(y, WallY, Mathf.Clamp01((eye.y - DepthBody.MaxDepth) / 2f));   // the screens on the wall
            rig = new Vector2(lo < hi ? Mathf.Clamp(eye.x, lo, hi) : (lo + hi) / 2f, y);
            return true;
        }

        void OnDisable() { if (cam && fullSize > 0f && Mathf.Approximately(cam.orthographicSize, lastSize)) cam.orthographicSize = fullSize; }

        // ------------------------------------------------------------------ light

        const int Strips = 8;
        static Material tintMaterial;
        TintSheet tint;   // one picture over the whole view: side by side, two strips tinted the column where they met twice
        SpriteRenderer haze;
        readonly Color[] stripFrom = new Color[Strips];
        Color tintTo = Color.white, hazeFrom, hazeTo = Color.clear, flash;
        float tintAt = 9f, tintFor = .01f, flashAt = 9f, flashFor = .1f;
        bool rows;            // the lamps go out one row after the other

        static (Color light, Color haze) FilterOf(string name) => name switch
        {
            "dawn" => (new Color(.84f, .89f, .97f), new Color(.78f, .83f, .9f, .07f)),
            "clear" => (new Color(1f, 1f, .97f), Color.clear),
            "cool" => (new Color(.9f, .95f, 1f), Color.clear),
            "warm" => (new Color(1f, .9f, .74f), Color.clear),
            "white" => (Color.white, new Color(1f, 1f, 1f, .78f)),
            "red" => (new Color(1f, .46f, .42f), Color.clear),
            "dark" => (new Color(.42f, .46f, .56f), Color.clear),
            "pale" => (new Color(.92f, .97f, 1f), Color.clear),
            "neon" => (new Color(.86f, .7f, 1f), Color.clear),
            "slate" => (new Color(.68f, .76f, .86f), Color.clear),
            "blue" => (new Color(.66f, .81f, .96f), Color.clear),
            "candle" => (new Color(1f, .82f, .62f), Color.clear),
            "green" => (new Color(.66f, .88f, .72f), Color.clear),
            _ => (Color.white, Color.clear),
        };

        void Tint(string filter, float seconds)
        {
            BuildTint();
            var (light, mist) = FilterOf(filter);
            // a place only leans to its colour, so everybody keeps their own; the lamps out and the alarm are the full step
            tintTo = filter is "dark" or "red" ? light : Color.Lerp(Color.white, light, .5f);
            if (tint) System.Array.Copy(tint.lit, stripFrom, Strips);
            hazeFrom = haze ? haze.color : Color.clear; hazeTo = mist;
            rows = filter == "dark" && seconds > 0f;
            tintAt = 0f; tintFor = Mathf.Max(.01f, seconds);
            TickTint(0f);
        }

        void Flash(string filter, float seconds)
        {
            flash = filter == "white" ? new Color(1f, 1f, 1f, .9f) : new Color(.9f, .08f, .05f, .16f);
            flashAt = 0f; flashFor = Mathf.Max(.12f, seconds);
        }

        void BuildTint()
        {
            var view = Camera.main;
            if (haze || !view) return;
            if (!tintMaterial && Resources.Load<Shader>("StoryTint") is { } shader) tintMaterial = new Material(shader);
            const float wide = 21f, high = 12f;
            if (tintMaterial)
            {
                var r = WorldUtil.Rect(view.transform, "剧情光", Vector3.zero, new Vector2(wide, high), Color.white, 4900);
                r.transform.localPosition = new Vector3(0f, 0f, 10f);
                r.sharedMaterial = tintMaterial;
                tint = r.gameObject.AddComponent<TintSheet>();
                tint.Lay(r, wide, high);
            }
            haze = WorldUtil.Rect(view.transform, "剧情白", Vector3.zero, new Vector2(wide, high), Color.clear, 4901);
            haze.transform.localPosition = new Vector3(0f, 0f, 10f);
        }

        void TickTint(float dt)
        {
            if (!haze) return;
            tintAt += dt; flashAt += dt;
            for (int i = 0; i < Strips; i++)
            {
                float k = rows ? Mathf.Clamp01((tintAt - i * .22f) / .12f) : Mathf.Clamp01(tintAt / tintFor);
                if (tint) tint.lit[i] = Color.Lerp(stripFrom[i], tintTo, k);
            }
            if (tint) tint.Show();
            var mist = Color.Lerp(hazeFrom, hazeTo, Mathf.Clamp01(tintAt / tintFor));
            if (flashAt < flashFor + .5f)
            {
                float f = flashAt < flashFor ? 1f : 1f - (flashAt - flashFor) / .5f;
                if (flash.a < .5f) f *= .55f + .45f * Mathf.Sin(flashAt * 21f);   // an alarm lamp turning
                mist = Color.Lerp(mist, flash, f);
            }
            haze.color = mist;
        }

        void DropTint()
        {
            if (tint) tint.away = true;
            if (haze) haze.gameObject.AddComponent<TintAway>().to = Color.clear;
        }

        /// The light over the view: a colour for each of the strips the lamps go out by, left to right, in one picture.
        sealed class TintSheet : MonoBehaviour
        {
            internal readonly Color[] lit = new Color[Strips];
            internal bool away;   // the room's own light comes back
            Texture2D colours;
            Sprite picture;
            float left = 1f;

            internal void Lay(SpriteRenderer r, float wide, float high)
            {
                System.Array.Fill(lit, Color.white);
                colours = new Texture2D(Strips, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                picture = Sprite.Create(colours, new Rect(0, 0, Strips, 1), new Vector2(.5f, .5f), 1f, 0, SpriteMeshType.FullRect);
                r.sprite = picture;
                r.transform.localScale = new Vector3(wide / Strips, high, 1f);
                Show();
            }

            internal void Show() { colours.SetPixels(lit); colours.Apply(false); }

            void Update()
            {
                if (!away) return;
                for (int i = 0; i < Strips; i++) lit[i] = Color.Lerp(lit[i], Color.white, Mathf.Clamp01(Time.unscaledDeltaTime * 4f));
                Show();
                if ((left -= Time.unscaledDeltaTime) <= 0f) Destroy(gameObject);
            }

            void OnDestroy() { Destroy(picture); Destroy(colours); }
        }

        /// The white over it goes.
        sealed class TintAway : MonoBehaviour
        {
            internal Color to;
            float left = 1f;
            void Update()
            {
                var r = GetComponent<SpriteRenderer>();
                r.color = Color.Lerp(r.color, to, Mathf.Clamp01(Time.unscaledDeltaTime * 4f));
                if ((left -= Time.unscaledDeltaTime) <= 0f) Destroy(gameObject);
            }
        }

        // ------------------------------------------------------------------ sound

        readonly Dictionary<string, AudioSource> beds = new();

        void Sound(string names, bool instant)
        {
            foreach (var raw in names.Split(','))
            {
                bool bed = raw.EndsWith("*");
                string name = raw.TrimEnd('*');
                if (name == "ladder" && !names.Contains("land")) HangLadder();   // the one they came down goes up again behind them
                if (name.StartsWith("-"))
                {   // left behind
                    if (beds.TryGetValue(name.Substring(1), out var past) && past) Destroy(past.gameObject);
                    beds.Remove(name.Substring(1));
                    continue;
                }
                if (bed)
                {
                    if (beds.ContainsKey(name)) continue;
                    var source = GameAudio.StoryBed(name);
                    if (source) { source.volume = .7f * GameAudio.EffectsGain; beds[name] = source; }
                    continue;
                }
                if (name == "power-down")
                {   // what hums here stops
                    DropScreens();
                    foreach (var b in beds.Values) if (b) Destroy(b.gameObject);
                    beds.Clear();
                }
                if (name == "screen-off") DropScreens();
                if (name == "breaker") StartCoroutine(OldTownDark(instant));
                if (instant || GameAudio.Story(name)) continue;
                switch (name)
                {   // the game had these already
                    case "gunshot": GameAudio.Play(GameAudio.Cue.Shot); break;
                    case "cannon": GameAudio.Play(GameAudio.Cue.Heavy); break;
                    case "break": GameAudio.Play(GameAudio.Cue.BossBreak); break;
                    case "wings": GameAudio.Play(GameAudio.Cue.PlanePass); break;
                    case "takeoff": GameAudio.Play(GameAudio.Cue.PlaneTakeoff); break;
                    case "scope": case "prompt": GameAudio.Play(GameAudio.Cue.ScopeBeepConfirm); break;
                    case "mech": for (int i = 0; i < 4; i++) GameAudio.At(GameAudio.Cue.MechStep, eye.x, .8f, i * .55f); break;
                    case "charge": GameAudio.Play(GameAudio.Cue.BossWarn); break;
                    case "alarm": GameAudio.Play(GameAudio.Cue.FloodAlarm); break;
                }
            }
        }
    }
}
