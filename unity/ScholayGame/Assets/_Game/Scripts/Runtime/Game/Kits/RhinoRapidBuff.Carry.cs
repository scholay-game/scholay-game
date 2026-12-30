using UnityEngine;

namespace ScholayGame
{
    /// 火流星's chain and the 铁花加特林 in his hands (12-25): taken out of the bag when the shots are loaded, held until they are spent
    /// (standing, walking, in the air), then put back and the bat drawn again. Pictures only: J fires from the first moment, and anything
    /// else he does (a hit, a melee, a roll, another cast) goes before them.
    internal sealed partial class RhinoRapidBuff
    {
        LayeredClip takeOut, putAway, held;
        float armedAt = float.NegativeInfinity, spentAt = float.NegativeInfinity;
        bool stowing;

        static string Drawn(Move m) => m switch { Move.Meteor => "rhino-meteor-", Move.Gatling => "rhino-gatling-", _ => null };

        void TakeOut()
        {
            stowing = false;
            armedAt = Time.time;
            string id = Drawn(move);
            takeOut = id == null ? null : p.assets.Clip(id + "draw");
            putAway = id == null ? null : p.assets.Clip(id + "stow");
            held = id == null ? null : SegmentMotions.ArtClip(p, skill.id, 0);
        }

        void PutAway()
        {
            stowing = putAway && held;
            spentAt = stowAt = Time.time;
            walkOff = move == Move.Meteor ? .5f : 2f;
        }

        /// Loaded and not firing.
        void Carrying()
        {
            if (!takeOut || !p.PlainPose) return;
            if (held && SegmentMotions.Moving(p, held, out int step) is LayeredClip loop) { p.ShowRhinoPose(loop, step); return; }
            float t = Time.time - armedAt;
            if (lastShot < armedAt && t < ClipPlayer.Cycle(takeOut)) { p.ShowRhinoPose(takeOut, takeOut.FrameAt(t)); return; }
            // ready: the cage swings a little on its chain; the gun breathes with him
            if (move == Move.Meteor) p.ShowRhinoPose(takeOut, takeOut.FrameCount - 1 - (int)(Time.time / .28f) % 2);
            else if (held) p.ShowRhinoPose(held, (int)(Time.time / .5f) % 2 * (held.FrameCount - 1));
        }

        /// Spent: the last shot's pose to its end, then what he holds goes back into the bag. Walking off he carries it a little and puts it away when he stops.
        void Stowing()
        {
            if (!stowing) return;
            bool firing = Time.time - lastShot <= hold;
            if (!p.IsAlive || p.State is not (PlayerState.Free or PlayerState.Air) || !firing && !p.PlainPose) { stowing = false; return; }
            if (SegmentMotions.Moving(p, held, out int step) is LayeredClip loop)
            {
                if (!firing && Time.time - spentAt > walkOff) { stowing = false; return; }
                p.ShowRhinoPose(loop, step);
            }
            else if (firing && shotClip) p.ShowRhinoPose(shotClip, Swing(shotClip, Mathf.Clamp01((Time.time - lastShot) / hold)));
            else
            {
                float t = Time.time - stowAt;
                if (t >= ClipPlayer.Cycle(putAway)) { stowing = false; return; }
                p.ShowRhinoPose(putAway, putAway.FrameAt(t));
                return;
            }
            stowAt = Time.time;
        }
        float stowAt, walkOff;
    }

    public partial class PlayerController
    {
        /// What the controller shows of its own accord: standing, walking, running, up in the air.
        internal bool PlainPose => anim.Clip && (anim.Clip == c.idle || anim.Clip == c.armedIdle || anim.Clip == c.walk || anim.Clip == c.armedWalk ||
            anim.Clip == c.run || anim.Clip == c.sprint || anim.Clip == c.jump || anim.Clip == c.armedAir || anim.Clip == c.unarmedAir);
    }
}
