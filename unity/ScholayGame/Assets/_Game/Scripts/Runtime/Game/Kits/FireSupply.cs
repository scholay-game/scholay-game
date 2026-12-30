using System;
using UnityEngine;

namespace ScholayGame
{
    /// A ranged tap buff (ISkillSupply) for skills that are not Rhino's or Buck's own: the skill loads a number of
    /// units (a volley, an orb, a falling bolt); each tap of J fires one unit, no faster than the cadence (a tap
    /// that comes early waits PlayerController.TapBuffer). Holding J charges the normal shot instead, unless the
    /// player turned on 连点辅助. The cooldown starts when the units or the time run out. While it lasts J fires the supply instead of the normal shot.
    /// Another supply of the same route replaces it (its cooldown starts at once).
    internal sealed class FireSupply : MonoBehaviour, ISkillSupply
    {
        PlayerController p;
        Skill skill;
        string group, unitName;
        int capacity, remaining;
        float expires, cadence, nextUnit, tapUntil = float.NegativeInfinity;
        bool held;
        Action<int> fireUnit;
        Action onEnd;

        public bool SupplyActive => skill != null;
        public int SupplyRemaining => remaining;
        public int SupplyCapacity => capacity;
        public bool SupplyExpiring => skill != null && expires - Time.time <= 3f;
        public string SupplyLabel => $"剩 {remaining} {unitName}";
        internal bool IsUsing(Skill s) => skill != null && s != null && skill.id == s.id;

        /// fireUnit(n) fires the n-th unit (0-based). onEnd runs once when the supply ends for any reason.
        internal static bool Begin(PlayerController p, Skill skill, string group, int units, string unitName,
            float seconds, float cadence, Action<int> fireUnit, Action onEnd = null)
        {
            if (!p || !p.IsAlive || skill == null || skill.CooldownLeft > 0f)
            { Debug.Log($"[FireSupply] {skill?.id} refused: alive {p && p.IsAlive}, cooldown {skill?.CooldownLeft}"); return false; }
            var s = p.GetComponent<FireSupply>() ?? p.gameObject.AddComponent<FireSupply>();
            if (s.skill != null)
            {
                if (s.skill.id == skill.id || s.group != group) return false;   // still loaded: the slot shakes (CommitSkill)
                s.End();
            }
            p.CancelRangedInput();
            s.p = p; s.skill = skill; s.group = group; s.unitName = unitName;
            s.capacity = s.remaining = units;
            s.expires = Time.time + seconds;
            s.cadence = cadence;
            s.nextUnit = 0f;
            s.fireUnit = fireUnit; s.onEnd = onEnd;
            s.held = p.RapidFireHeld;
            s.tapUntil = float.NegativeInfinity;
            skill.ReadyAt = 0f;
            return true;
        }

        /// 牛犀犀's 打铁花速射 (主创 12-21「按住 J = 一直连点」): holding J keeps firing without 连点辅助, and holds no charge.
        internal bool HoldRepeats => group == "rhino.ustadi.rapid";

        /// The J edge while the supply lasts: consumed so the normal shot does not also fire.
        internal bool FireEdge(bool pressed)
        {
            if (skill == null) return false;
            if (pressed && !TryFire()) tapUntil = Time.time + PlayerController.TapBuffer;
            held = pressed;
            return true;
        }

        void Update()
        {
            if (skill == null) return;
            if (!p || !p.IsAlive || Time.time >= expires || remaining <= 0) { End(); return; }
            if (p.State is PlayerState.Hurt or PlayerState.Down) { held = false; return; }
            if ((Time.time <= tapUntil || held && (p.TapAssist || HoldRepeats)) && TryFire()) tapUntil = float.NegativeInfinity;
        }

        bool TryFire()
        {
            if (remaining <= 0 || Time.time < nextUnit || p.State is PlayerState.Hurt or PlayerState.Down) return false;
            int n = capacity - remaining;
            remaining--;
            float pace = p.ActionPace;   // 攻速 shortens the wait between shots (主创 12-24), never their number
            nextUnit = Time.time + cadence / pace;
            if (skill != null) p.MoveNow = skill.id;   // its hits are this move's again (PlayMoves)
            fireUnit?.Invoke(n);
            if (skill != null) SkillMoments.Segment(p, skill.id, n, capacity);   // 每段回调 (美术的特效接口)
            // the art's motion for this shot (SegmentMotions table), where the kit draws none of its own (牛犀犀's does)
            if (skill != null && group != "rhino.ustadi.rapid")
            {
                shotPose = SegmentMotions.ArtClip(p, skill.id, n);
                // the shot leaves now, so the motion starts on its release: taps come faster than the drawing back is long,
                // and from its first frame she would never be seen to loose one. 热烈's first shot is drawn whole (12-25): it is
                // the only one her raised sword is seen in
                shotPoseAt = Time.time - (shotPose && !(n == 0 && group == "zebra.ustadi.rapid") ? ToRelease(shotPose) + .001f : 0f);
                shotAt = Time.time; shotPace = pace;
            }
            if (remaining <= 0) End();
            return true;
        }

        LayeredClip shotPose;
        float shotPoseAt, shotAt, shotPace = 1f;
        const float MovingHold = .35f;   // the walk or the jump with the weapon up lasts this long after a shot: taps come slower than the motion
        static float FrameLength(LayeredClip clip, int i) =>
            i < clip.frameSeconds.Length && clip.frameSeconds[i] > 0f ? clip.frameSeconds[i] : .3f / clip.FrameCount;
        static float ToRelease(LayeredClip clip)
        {
            float t = 0f;
            for (int i = 0; i < Mathf.Min(clip.projectileReleaseFrame, clip.FrameCount - 1); i++) t += FrameLength(clip, i);
            return t;
        }

        /// A motion of the move's own before its first shot (浮空追踪箭's spring into the air), played once from its first frame.
        internal void Show(LayeredClip clip)
        {
            shotPose = clip; shotPoseAt = shotAt = Time.time; shotPace = 1f;
        }

        /// After the controller moved the hero: the shot's motion from the table, played once from its release over its own
        /// frame times (0.3 s when it has none), then the hero's usual animation again. Runs on after the supply ends, to the motion's end.
        internal void AfterMotion()
        {
            if (!shotPose || !p || !p.IsAlive || p.State is not (PlayerState.Free or PlayerState.Air)) return;
            float since = Time.time - shotPoseAt + (shotPace - 1f) * (Time.time - shotAt), length = 0f;
            int frames = shotPose.FrameCount;
            if (frames == 0) { shotPose = null; return; }
            for (int i = 0; i < frames; i++) length += FrameLength(shotPose, i);
            var loop = SegmentMotions.Moving(p, shotPose, out int step);
            if (loop) length = Mathf.Max(length, shotAt - shotPoseAt + MovingHold);
            if (since < 0f || since >= length) { shotPose = null; return; }
            if (loop) { p.ShowSkillPose(loop, step); return; }
            int frame = 0;
            for (float t = 0f; frame < frames - 1; frame++)
            {
                t += FrameLength(shotPose, frame);
                if (since < t) break;
            }
            p.ShowSkillPose(shotPose, frame);
        }

        internal void End()
        {
            if (skill == null) return;
            skill.BeginCooldown();
            skill = null; remaining = 0; held = false;
            var done = onEnd; onEnd = null; fireUnit = null;
            done?.Invoke();
        }

        internal static void Withdraw(PlayerController p)
        {
            if (p && p.TryGetComponent<FireSupply>(out var s)) s.End();
        }

        void OnDisable() => End();
    }
}
