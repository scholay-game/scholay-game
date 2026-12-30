using UnityEngine;

namespace ScholayGame
{
    /// 特效第 0 批 (12-21): the ways every middle and ultimate move lays out its own pieces, so each move only names its
    /// clips (outputs/2026-12-21-技能特效计划/计划.md, 第 0 批). Visual only: when a move fires, what it hits and for how
    /// long stay in the move; it calls these at its moments (the cast, each stage, the release) and they draw around
    /// them. Every piece goes to LAN guests through FxClip / SkillFx.Flash (share), except the ultimate veil (below).
    ///   Windup   the move's own set-up clip, squeezed to end exactly when the move fires, with a light and a sound lead
    ///   Line     a beam, burn, debris and lights laid along a straight line (电磁火炮, 魔剑, 岩浆线, 火带)
    ///   Ring     clips, burn, debris and lights laid round a point on the floor (地火, 磁暴, 审判)
    ///   Stage    one stage of a staged move: its flash varies stage by stage and the last is the heaviest
    ///            (主创 12-21: 「每段的动作都要独立 有区别」, and the effects with them)
    ///   Ultimate the ultimate's signal: the room dims and the route's colour flashes on the caster
    internal static class SkillFxKit
    {
        /// Something that crossed `at` this tick (from before to now), so a moment starts once without state.
        internal static bool Crossed(float before, float now, float at) =>
            now >= at && (before < at || before <= 0f && at <= 0f);

        // ---- set-up --------------------------------------------------------------------------------------------

        /// Call every tick while the move sets up. The clip starts `lead` seconds before fireAt and is played at the
        /// speed that ends it at fireAt; the light grows with it; the sound starts soundLead before fireAt (the time
        /// its loudest moment is into the clip). Clip, light and sound are skipped when null / no colour / no cue.
        internal static void Windup(Vector3 at, int order, float facing, float elapsed, float dt, float fireAt,
            string clip, float width, float lead = .5f, Color? light = null, float lightRadius = 2.2f,
            GameAudio.Cue? cue = null, float soundLead = .25f, float soundX = float.NaN)
        {
            float before = elapsed - dt;
            float glowAt = Mathf.Max(0f, fireAt - lead);
            if (Crossed(before, elapsed, glowAt))
            {
                float left = Mathf.Max(.1f, fireAt - elapsed);
                if (clip != null) FxClip.Play(clip, at, order, width: width, flip: facing < 0f, seconds: left, share: true);
                if (light is Color c) SkillFx.Flash(at, c, lightRadius, 1.1f, left + .05f, share: true, peakAt: .95f);
            }
            if (cue is GameAudio.Cue sound && Crossed(before, elapsed, Mathf.Max(0f, fireAt - soundLead)))
                GameAudio.Action(sound, float.IsNaN(soundX) ? at.x : soundX);
        }

        // ---- along a line --------------------------------------------------------------------------------------

        /// What Line lays down; leave a clip null to skip that layer.
        internal struct LineLook
        {
            public string body;        // the beam, a loop tiled along the line
            public float tile;         // its world width per tile
            public float bodySeconds;  // how long the loop burns
            public string bodyOpen;    // played once on every tile over the loop (sparks at its birth)
            public int bodyOpenFirst;
            public string flash;       // at the start and the end of the line
            public float flashWidth;
            public string burn;        // floor decal under the line, tiled
            public float burnHold;
            public string debris;      // pixel debris strewn along it, every other one on the floor
            public float debrisEvery;
            public Color startLight, lineLight;
        }

        /// From `from` (at the actor's floor depth) `reach` world units towards facing.
        internal static void Line(Vector3 from, float depth, float facing, float reach, int order, LineLook look)
        {
            bool flip = facing < 0f;
            float tileW = look.tile > 0f ? look.tile : 2.4f;
            int tiles = Mathf.Max(1, Mathf.CeilToInt(reach / tileW));
            float tile = reach / tiles;   // tiles meet exactly at the line's end
            for (int i = 0; i < tiles; i++)
            {
                var at = from + new Vector3(facing * tile * (i + .5f), 0f, 0f);
                if (look.body != null)
                    FxClip.Play(look.body, at, order, width: tile * 1.02f, flip: flip, loop: true,
                        duration: look.bodySeconds > 0f ? look.bodySeconds : .42f, fade: .2f, share: true);
                if (look.bodyOpen != null)
                    FxClip.Play(look.bodyOpen, at, order + 1, width: tile * 1.02f, flip: flip, first: look.bodyOpenFirst, share: true);
                if (look.burn != null)
                    FxClip.Play(look.burn, Floor.Point(from.x + facing * tile * (i + .5f), depth), -16, width: tile * 1.02f,
                        flip: flip, hold: look.burnHold > 0f ? look.burnHold : 1f, fade: .5f, share: true);
            }
            var end = from + new Vector3(facing * reach, 0f, 0f);
            if (look.flash != null)
            {
                float w = look.flashWidth > 0f ? look.flashWidth : 1.9f;
                FxClip.Play(look.flash, from, order + 2, width: w, flip: flip, seconds: .3f, share: true);
                FxClip.Play(look.flash, end, order + 2, width: w * .8f, flip: flip, seconds: .36f, fade: .15f, share: true);
            }
            if (look.debris != null)
            {
                int bursts = Mathf.Max(1, Mathf.CeilToInt(reach / (look.debrisEvery > 0f ? look.debrisEvery : 1.1f)));
                for (int i = 0; i < bursts; i++)
                {
                    float x = from.x + facing * (reach * (i + Random.Range(.2f, .8f)) / bursts);
                    bool low = (i & 1) == 0;
                    var at = low ? Floor.Point(x, depth, .05f) : new Vector3(x, from.y + Random.Range(-.08f, .08f), 0f);
                    FxClip.Play(look.debris, at, low ? Floor.Order(depth) + 1 : order + 1, width: Random.Range(.5f, .75f),
                        flip: Random.value < .5f, share: true);
                }
            }
            if (look.startLight.a > 0f) SkillFx.Flash(from, look.startLight, 2.6f, 1.6f, .35f, share: true, peakAt: .05f);
            if (look.lineLight.a > 0f)
            {
                for (float d = 1.5f; d < reach; d += 3f)
                    SkillFx.Flash(from + new Vector3(facing * d, 0f, 0f), look.lineLight, 3.6f, 2f, .55f, share: true, peakAt: .06f);
                SkillFx.Flash(end, look.lineLight, 2.6f, 1.5f, .45f, share: true, peakAt: .08f);
            }
        }

        // ---- round a point -------------------------------------------------------------------------------------

        /// What Ring lays down; leave a clip null to skip that layer.
        internal struct RingLook
        {
            public string body;        // the whole ring, one clip standing on the floor at the centre
            public float bodyWidth;
            public bool bodyLoop;
            public float bodySeconds;  // the loop's life, or the one-shot's length (0: the clip's own)
            public string burn;        // floor decal at the centre, flattened onto the floor
            public float burnWidth, burnHold;
            public string debris;      // pixel debris thrown up round the rim
            public int debrisCount;
            public Color light;
        }

        /// Round (x, depth) on the floor, `radius` world units wide each side.
        internal static void Ring(float x, float depth, float radius, int order, RingLook look)
        {
            var centre = Floor.Point(x, depth);
            if (look.burn != null)
                FxClip.Play(look.burn, centre, -16, width: look.burnWidth > 0f ? look.burnWidth : radius * 2f,
                    hold: look.burnHold > 0f ? look.burnHold : 1.2f, fade: .6f, share: true);
            if (look.body != null)
                FxClip.Play(look.body, centre, order, width: look.bodyWidth > 0f ? look.bodyWidth : radius * 2.2f,
                    loop: look.bodyLoop, duration: look.bodyLoop ? look.bodySeconds : 0f,
                    seconds: look.bodyLoop ? 0f : look.bodySeconds, fade: .2f, share: true);
            if (look.debris != null)
            {
                int n = look.debrisCount > 0 ? look.debrisCount : 8;
                for (int i = 0; i < n; i++)
                {
                    float a = (i + Random.Range(-.3f, .3f)) / n * Mathf.PI * 2f;
                    float dx = Mathf.Cos(a) * radius, dd = Mathf.Sin(a) * radius * .45f;   // the floor seen from the side
                    FxClip.Play(look.debris, Floor.Point(x + dx, depth + dd, .05f), Floor.Order(depth + dd) + 1,
                        width: Random.Range(.5f, .75f), flip: dx < 0f, share: true);
                }
            }
            if (look.light.a > 0f)
            {
                SkillFx.Flash(centre + Vector3.up * .4f, look.light, radius * 1.8f, 1.8f, .5f, share: true, peakAt: .08f);
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * .5f + Mathf.PI * .25f;
                    SkillFx.Flash(Floor.Point(x + Mathf.Cos(a) * radius, depth + Mathf.Sin(a) * radius * .45f, .3f),
                        look.light, radius, 1.2f, .45f, share: true, peakAt: .1f);
                }
            }
        }

        // ---- one stage of a staged move ------------------------------------------------------------------------

        /// Stage `index` (0-based) of `count`: the stage's own flash (flashes[index] when the move drew one per stage,
        /// else the move's flashes taken in turn, mirrored and tilted stage by stage so no two in a row look alike),
        /// growing towards the last, which is the heaviest: bigger, longer, brighter, with a shake.
        /// 主创 12-21: 「每段的动作都要独立 有区别」; the body's own clip per stage is the move's, this is the light.
        internal static void Stage(int index, int count, Vector3 at, int order, float facing, string[] flashes,
            float width, Color light)
        {
            if (flashes == null || flashes.Length == 0) return;
            bool last = index >= count - 1;
            float t = count > 1 ? Mathf.Clamp01(index / (float)(count - 1)) : 1f;
            string clip = flashes[index % flashes.Length];
            bool mirror = flashes.Length < count && (index / flashes.Length) % 2 == 1;   // the same clip again: the other way
            float tilt = flashes.Length >= count ? 0f : ((index * 37) % 5 - 2) * 6f;      // and a few degrees off
            float scale = last ? 1.6f : Mathf.Lerp(.8f, 1.15f, t);
            FxClip.Play(clip, at, order, width: width * scale, angle: tilt, flip: (facing < 0f) != mirror,
                seconds: last ? .42f : .22f, share: true);
            SkillFx.Flash(at, light, (last ? 3.2f : 1.8f) * Mathf.Lerp(.85f, 1f, t), last ? 2.2f : 1.2f,
                last ? .4f : .2f, share: true, peakAt: .05f);
            if (last) GameFeel.Shake(.14f, .12f);
        }

        // ---- the ultimate's signal ------------------------------------------------------------------------------

        /// The room dims for `seconds` and the route's colour flashes on the caster. The dim is drawn on this screen
        /// only: a guest sees the caster's flash (shared) but not the dim, until a compatibility number carries it.
        internal static void Ultimate(Vector3 caster, Color route, float seconds = .5f)
        {
            SkillFx.Flash(caster, route, 4f, 2.4f, seconds, share: true, peakAt: .1f);
            UltimateVeil.Show(seconds, route);
        }
    }

    /// The dimmed room of SkillFxKit.Ultimate: a dark wash over the screen with a faint edge of the route's colour,
    /// in at once, out over its time. One at a time; a new ultimate restarts it.
    internal sealed class UltimateVeil : MonoBehaviour
    {
        static UltimateVeil inst;
        float left, total;
        Color route;

        internal static void Show(float seconds, Color route)
        {
            if (!inst) inst = new GameObject("UltimateVeil").AddComponent<UltimateVeil>();
            inst.left = inst.total = Mathf.Max(.05f, seconds);
            inst.route = route;
        }

        void Update()
        {
            left -= Time.unscaledDeltaTime;
            if (left <= 0f) { inst = null; Destroy(gameObject); }
        }

        void OnGUI()
        {
            if (left <= 0f) return;
            float k = Mathf.Clamp01(left / total);   // 1 at the start, fading to 0
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, .45f * k);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            float edge = Screen.height * .08f;
            GUI.color = new Color(route.r, route.g, route.b, .25f * k);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, edge), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, Screen.height - edge, Screen.width, edge), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
