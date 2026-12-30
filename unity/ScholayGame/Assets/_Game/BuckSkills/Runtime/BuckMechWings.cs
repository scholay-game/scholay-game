using UnityEngine;

namespace ScholayGame
{
    // 机械翅膀 (gorilla.fumbo.ride.core, 空格+L; 0.2.0 M3, replaces 机械护盾). At the jump's peak a pair of mechanical
    // wings springs out of Buck's back and holds him at that height for about a second. He shoots and punches as usual
    // meanwhile (air shots keep their per-jump limit). Then the wings fold away and he drops. Cast on the floor he
    // jumps first and the wings catch him at the top. The overlay (game-assets/gorilla-mech-wings.json) is cut to sit
    // on his body's pivot and is drawn behind it: poses 0-1 spring out, 2-3-4-3 flap, 5-6 fold. It is a shared visual;
    // guests find its frames by name (ResolveSkillSprite).
    public sealed partial class BuckSkillCombat
    {
        internal const string WingsClip = "gorilla-mech-wings";
        internal const float WingSeconds = 1f;
        static readonly int[] WingFlap = { 2, 3, 4, 3 };
        const float WingPose = .07f;   // the clip's 70 ms a pose
        LayeredClip wingsClip;
        SpriteRenderer wings;
        float wingsCast = -1f, wingsHeld = -1f, wingsFolded = -1f, thrusterAt;
        bool evadeWings;   // cast by 空中 L: they hold while L is held (PlayerController.AirEvade), not WingSeconds

        internal bool WingsOut => wingsCast >= 0f;
        internal bool WingsHolding => WingsOut && wingsHeld >= 0f && wingsFolded < 0f;
        /// For tests: how long the wings have held him in the air so far (or held him, once folded).
        internal float WingsHeldSeconds => wingsHeld < 0f ? 0f : (wingsFolded >= 0f ? wingsFolded : Time.time) - wingsHeld;
        internal int WingCasts { get; private set; }
        /// For tests: how long the last pair of wings held him up, once they are gone.
        internal float LastWingHold { get; private set; }
        internal int WingFrame { get; private set; } = -1;

        bool CastWings()
        {
            if (WingsOut) return false;
            wingsClip = wingsClip ? wingsClip : p.assets.Clip(WingsClip);
            if (!wingsClip) return false;
            if (p.State != PlayerState.Air && !p.Jump()) return false;   // from the floor: jump, the wings catch him at the top
            wingsCast = Time.time;
            evadeWings = p.Evading;
            wingsHeld = wingsFolded = -1f;
            thrusterAt = 0f;
            var go = new GameObject("机械翅膀");
            go.transform.SetParent(p.View.transform, false);   // the view's mirror flips the wings with him
            wings = go.AddComponent<SpriteRenderer>();
            ShowWings(0);
            LanVisual.Track(wings);
            GameAudio.Action(GameAudio.Cue.MechWings, p.X);
            WingCasts++;
            return true;
        }

        /// Asked by PlayerController.Air each frame: whether the wings hold him at this height (he keeps rising to the peak).
        internal bool HoldWings(float vz)
        {
            if (!WingsOut || wingsFolded >= 0f) return false;
            if (wingsHeld < 0f)
            {
                if (vz > 0f) return false;
                wingsHeld = Time.time;
            }
            return true;
        }

        void TickWings()
        {
            if (!WingsOut) return;
            bool landed = p.State != PlayerState.Air && Time.time - wingsCast > .05f;
            if (!p.IsAlive || p.State is PlayerState.Hurt or PlayerState.Down || landed || !wings) { EndWings(); return; }
            bool hold = evadeWings ? p.EvadeHeld : wingsHeld < 0f || Time.time - wingsHeld < WingSeconds;
            if (wingsFolded < 0f && (wingsHeld >= 0f && !hold || !evadeWings && Time.time - wingsCast >= WingSeconds + 1.5f))
                wingsFolded = Time.time;
            int frame;
            if (wingsFolded >= 0f)
            {
                int fold = (int)((Time.time - wingsFolded) / WingPose);
                if (fold > 1) { EndWings(); return; }
                frame = 5 + fold;
            }
            else
            {
                int step = (int)((Time.time - wingsCast) / WingPose);
                frame = step < 2 ? step : WingFlap[(step - 2) % WingFlap.Length];
                if (wingsHeld >= 0f && Time.time >= thrusterAt)
                {   // the thrusters under the wings while they hold him up
                    thrusterAt = Time.time + .25f;
                    FxClip.Play("drone-thruster", p.Body.GroundPoint + new Vector3(-p.Facing * .4f, p.Body.height + .5f), p.Body.SortingOrder - 1,
                        width: .8f, seconds: .3f, fade: .1f, follow: p.transform, share: true);
                }
            }
            ShowWings(frame);
        }

        void ShowWings(int frame)
        {
            if (!wings || !wingsClip) return;
            WingFrame = Mathf.Clamp(frame, 0, wingsClip.FrameCount - 1);
            wings.sprite = wingsClip.body[WingFrame];
            wings.sortingOrder = p.Body.SortingOrder - 2;   // behind his body and the far hand
        }

        void EndWings()
        {
            if (wingsHeld >= 0f) LastWingHold = WingsHeldSeconds;
            if (wings) Destroy(wings.gameObject);
            wings = null;
            wingsCast = wingsHeld = wingsFolded = -1f;
            WingFrame = -1;
        }

        static Sprite WingSprite(string name)
        {
            if (!name.StartsWith(WingsClip + "_", System.StringComparison.Ordinal) ||
                !int.TryParse(name.Substring(WingsClip.Length + 1), out int frame)) return null;
            var clip = FindAnyObjectByType<GameAssets>()?.Clip(WingsClip);
            return clip && frame >= 0 && frame < clip.FrameCount ? clip.body[frame] : null;
        }
    }
}
