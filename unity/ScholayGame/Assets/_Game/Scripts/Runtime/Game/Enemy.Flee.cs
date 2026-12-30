using UnityEngine;

namespace ScholayGame
{
    public partial class Enemy
    {
        // 只会逃跑 (第 5 章奥内齐, MazeOnezi): it never attacks; it runs from the nearest hero along the floor, weaving across
        // the depth. Cornered against a side of the room with a hero close, it breaks past them on the far depth line.
        // When its time is up (MazeOnezi) it runs to its door and into it.

        /// It only runs away (set by MazeOnezi before Init).
        internal bool Fleeing;
        /// Running off the room: -1 left, 1 right, 0 not yet.
        internal int FleeingOut;
        /// Running out by a door at the back wall or down the stairs (MazeOnezi): where that door stands (x, depth), and
        /// the clip he leaves in once there (back turned into the door, or down the steps). FleeGone: he is at the door.
        internal Vector2? FleeDoor;
        internal LayeredClip FleeLeave;
        internal bool FleeGone;
        /// Not running yet: he stands where he was put (奥内齐 before his door) and is no part of the fight (the room's
        /// waves and its win do not wait for him).
        internal bool FleeWaiting;
        /// What he plays while he waits, in place of his idle (Onezi crouches before his door).
        internal LayeredClip FleeWaitClip;
        /// He runs to and fro past this x, FleeRoam either side of it, in sight of it (奥内齐's door; 总台 12-22: 「在门两侧
        /// 来回绕、别贴着屏幕边站着」): he turns at each end and before a hero in his way, and goes round a hero on the
        /// depth line farther from them.
        internal float? FleeHome;
        internal float FleeRoam = 6f;
        int lapDir;
        float lapTurn;
        float breakClock, breakDepth, weaveClock;
        /// Its running clip in place of the walk (an NPC has no "-move" clip of its own).
        internal void RunWith(LayeredClip run) { if (run && run.FrameCount > 0) move = run; }
        const float Cornered = 1.4f, CloseHero = 2.6f, BreakSeconds = .9f;

        void FleeChase(float dt)
        {
            float x = body.x, depth = body.depth;
            float vxNow = 0f, aimDepth = depth;
            if (FleeWaiting) { anim.Play(FleeWaitClip && FleeWaitClip.FrameCount > 0 ? FleeWaitClip : idle); return; }
            if (FleeDoor is Vector2 door)
            {   // to the door, then into it
                if (!FleeGone)
                {
                    body.x = Mathf.MoveTowards(x, door.x, moveSpeed * dt);
                    body.depth = Mathf.MoveTowards(depth, door.y, depthSpeed * 2.2f * dt);
                    if (Mathf.Abs(body.x - x) > .001f) facing = Mathf.Sign(body.x - x);
                    anim.Play(move);
                    FleeGone = Mathf.Abs(body.x - door.x) < .05f && Mathf.Abs(body.depth - door.y) < .05f;
                }
                else anim.Play(FleeLeave ? FleeLeave : move);
                return;
            }
            if (FleeingOut != 0)
            {   // off the room's side: past the edge it is gone
                vxNow = FleeingOut;
                body.x = x + vxNow * moveSpeed * dt;
                facing = FleeingOut;
                anim.Play(move);
                return;
            }
            if (FleeHome is float home)
            {
                float lo = Mathf.Max(minX, home - FleeRoam), hi = Mathf.Min(maxX, home + FleeRoam);
                bool hero = target && target.IsAlive;
                float tx = hero ? target.Body.x : home, td = hero ? target.Body.depth : depth;
                if (lapDir == 0) lapDir = x < tx ? -1 : 1;   // first away from whoever came
                if (x >= hi - .2f) lapDir = -1; else if (x <= lo + .2f) lapDir = 1;
                float mid = (DepthBody.MinDepth + DepthBody.MaxDepth) / 2, half = (DepthBody.MaxDepth - DepthBody.MinDepth) / 2;
                weaveClock += dt; lapTurn -= dt;
                aimDepth = mid + .7f * half * Mathf.Sin(weaveClock * 2.1f + walkOrder);
                float ahead = (tx - x) * lapDir;
                if (hero && ahead > 0f && ahead < CloseHero + 1.2f)
                {   // a hero in his way: round them on the far depth line; right in front of him and on his line, he turns
                    aimDepth = td > mid ? DepthBody.MinDepth + .3f : DepthBody.MaxDepth - .3f;
                    if (lapTurn <= 0f && ahead < 1.5f && Mathf.Abs(td - depth) < 1.2f) { lapDir = -lapDir; lapTurn = 1.2f; }
                }
                body.x = Mathf.Clamp(x + lapDir * moveSpeed * dt, minX, maxX);
                body.depth = Mathf.MoveTowards(depth, Mathf.Clamp(aimDepth, DepthBody.MinDepth, DepthBody.MaxDepth), depthSpeed * 2f * dt);
                facing = lapDir;
                anim.Play(move);
                return;
            }
            if (!target || !target.IsAlive) { anim.Play(idle); return; }
            float dx = x - target.Body.x;
            float away = Mathf.Abs(dx) < .05f ? (x < (minX + maxX) / 2 ? 1f : -1f) : Mathf.Sign(dx);
            bool cornered = (away < 0 && x - minX < Cornered) || (away > 0 && maxX - x < Cornered);
            if (breakClock <= 0f && cornered && Mathf.Abs(dx) < CloseHero)
            {   // break out past the hero on the depth line farthest from them
                breakClock = BreakSeconds;
                breakDepth = target.Body.depth - DepthBody.MinDepth > DepthBody.MaxDepth - target.Body.depth ? DepthBody.MinDepth + .1f : DepthBody.MaxDepth - .1f;
            }
            if (breakClock > 0f)
            {
                breakClock -= dt;
                vxNow = -away;
                aimDepth = breakDepth;
            }
            else
            {
                vxNow = cornered ? 0f : away;
                weaveClock += dt;
                float mid = (DepthBody.MinDepth + DepthBody.MaxDepth) / 2, half = (DepthBody.MaxDepth - DepthBody.MinDepth) / 2;
                aimDepth = mid + .8f * half * Mathf.Sin(weaveClock * 2.1f + walkOrder);
                if (cornered) aimDepth = target.Body.depth < mid ? DepthBody.MaxDepth - .1f : DepthBody.MinDepth + .1f;
            }
            body.x = Mathf.Clamp(x + vxNow * moveSpeed * dt, minX, maxX);
            body.depth = Mathf.MoveTowards(depth, Mathf.Clamp(aimDepth, DepthBody.MinDepth, DepthBody.MaxDepth), depthSpeed * 1.4f * dt);
            if (Mathf.Abs(vxNow) > .01f) facing = Mathf.Sign(vxNow);
            anim.Play(Mathf.Abs(body.x - x) + Mathf.Abs(body.depth - depth) > .01f * dt ? move : idle);
        }
    }
}
