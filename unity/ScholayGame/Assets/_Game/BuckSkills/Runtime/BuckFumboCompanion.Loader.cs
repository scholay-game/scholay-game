using UnityEngine;

namespace ScholayGame
{
    // 装弹手 (12-24): he stands where he is and loads while 巴克 moves about within a couple of steps, runs to his back when 巴克 has gone
    // or has turned round for good, and changes guns with him from hand to hand or through the air (BuckGunExchange). His feet
    // follow the ground he covers, not the clock: every picture is shown for as far as the planted foot moves back in it.
    internal sealed partial class BuckFumboCompanion
    {
        /// How far behind Buck he stands: there each one's gun meets the other's hand.
        const float RelayReach = 1.86f;
        const float AtHandSlack = .28f;
        const float Slack = 1.4f;          // while he loads, Buck can walk about this far from there before he comes after him
        const float CloseSlack = .3f;      // with a full gun ready he keeps closer: it is wanted any moment
        const float TurnedFor = .4f;       // Buck has to face the other way this long before he runs round to his new back
        const float Trot = 3f, Sprint = 6f, Pick = 1.4f;   // how fast he goes

        bool tossing;         // the last gun went through the air
        float tossExtra;      // his hands stay up that much longer than in the clip: the guns come from further off
        LayeredClip GiveClip => tossing && drawnToss ? drawnToss : drawnAttack;
        float GiveSeconds => GiveClip ? ClipSeconds(GiveClip) + tossExtra : 0f;
        bool Giving => Time.time - attackedAt < GiveSeconds;
        internal float Facing => facing;
        internal bool HandsFree => !Arriving && !Giving;

        /// Behind Buck and near enough to put the gun into his hand: he makes up half a step forward while he holds it out
        /// (StepLoader), and the last few centimetres back go with the reach.
        internal bool AtHand
        {
            get
            {
                float off = (owner.X - x) * owner.Facing - Reached;
                return !NoRoomBehind && off > -AtHandSlack && off < .5f && Mathf.Abs(owner.Depth - .12f - depth) < .25f;
            }
        }
        float Reached => RelayReach * DepthBody.Scale(depth);

        /// Buck stands with his back to the end of the room: he has to stay in front, and throws.
        internal bool NoRoomBehind
        {
            get { float back = owner.X - owner.Facing * RelayReach; return back < owner.minX || back > owner.maxX; }
        }

        /// He gives the full gun away, `delay` from now, and has the empty one when the clip says so (`extra` later).
        internal void Give(bool toss, float delay, float extra)
        {
            tossing = toss;
            tossExtra = extra;
            attackedAt = Time.time + delay;
            facing = owner.X >= x ? 1f : -1f;
            if (toss) running = false;
        }

        bool running;
        float backOf, turnedAt = float.NegativeInfinity;   // the way Buck has been facing, and since when he faces the other way
        float ownerWasX = float.NaN, ownerPace;

        void StepLoader(float dt)
        {
            if (dt <= 0f) return;
            float ownerMoved = float.IsNaN(ownerWasX) ? 0f : (owner.X - ownerWasX) / dt;
            ownerWasX = owner.X;
            ownerPace = Mathf.Lerp(ownerPace, Mathf.Abs(ownerMoved) < 20f ? Mathf.Abs(ownerMoved) : 0f, 1f - Mathf.Exp(-dt * 14f));
            if (backOf == 0f) backOf = owner.Facing;
            if (owner.Facing == backOf) turnedAt = Time.time;
            else if (Time.time - turnedAt >= TurnedFor) { backOf = owner.Facing; turnedAt = Time.time; }

            bool handing = Giving && !tossing;
            // at Buck's back, out of his line of fire, and a little nearer, so that the gun he holds out is seen; in front only
            // where there is no room behind
            float back = owner.X - RelayReach * backOf;
            float side = back < owner.minX || back > owner.maxX ? -backOf : backOf;
            var master = new Vector2(owner.X, owner.Depth);
            var spot = new Vector2(Mathf.Clamp(owner.X - side * Reached, owner.minX, owner.maxX), owner.Depth - .12f);
            var at = new Vector2(x, depth);
            var goal = legs.Follow(master, spot);
            float gap = Mathf.Abs(goal.x - x), aside = Mathf.Abs(goal.y - depth);
            // Buck stands and fires: every shot kicks him back a little, and the loader gives way (or closes up) by as much
            if (ownerPace > .3f) ownerMovedAt = Time.time;
            settling = !Giving && owner.Facing == backOf && Time.time - ownerMovedAt > .12f && gap < Slack && aside < .8f && gap > (settling ? .02f : .1f);
            if (settling) { Settle(goal, dt); return; }
            if (Giving && tossing) running = false;   // he throws standing still
            else if (handing) running = Behind() ? ownerPace > .3f && Stepping : ownerPace > .3f || gap > .03f;   // and hands it over keeping step with Buck
            else if (running) running = owner.Facing == backOf && (gap > .05f || aside > .06f || ownerPace > .3f);
            else running = owner.Facing == backOf && (gap > (combat.RelayReady ? CloseSlack : Slack) || aside > .8f);

            // he never walks backwards: a spot a little behind him is left for Buck to pull away from
            bool Behind() => (goal.x - x) * (owner.X >= x ? 1f : -1f) < 0f && gap < (handing ? 1f : AtHandSlack);
            if (Behind()) { goal.x = x; if (aside < .06f && !handing) running = false; }
            if (running)
            {
                var aim = legs.Aim(ref at, goal, master);
                float far = Mathf.Max(gap, aside * 1.4f);
                float pace = Mathf.Min(Mathf.Max(Sprint, ownerPace + .8f), Mathf.Max(handing ? 0f : ownerPace > .3f ? ownerPace : Trot, ownerPace + far * (handing ? 12f : 4f)));
                at = SummonLegs.Hold(at, new Vector2(Mathf.MoveTowards(at.x, aim.x, dt * pace), Mathf.MoveTowards(at.y, aim.y, dt * Mathf.Min(3.3f, pace))));
                float along = at.x - x, across = at.y - depth;
                if (!handing && at.x != x) facing = Mathf.Sign(at.x - x);
                else if (Mathf.Abs(owner.X - at.x) > .1f) facing = owner.X >= at.x ? 1f : -1f;
                Stride(along, across, dt);
                x = at.x; depth = at.y;
            }
            else
            {
                if (Mathf.Abs(owner.X - x) > .5f) facing = owner.X >= x ? 1f : -1f;   // a hero walking over him does not spin him round
                stride.Stand();
            }
        }

        bool settling;
        float ownerMovedAt = float.NegativeInfinity;

        /// A small step to the right place, forwards or backwards, his face to Buck.
        void Settle(Vector2 goal, float dt)
        {
            running = false;
            var at = new Vector2(x, depth);
            at = SummonLegs.Hold(at, Vector2.MoveTowards(at, goal, dt * Pick));
            facing = owner.X >= at.x ? 1f : -1f;
            Stride(at.x - x, at.y - depth, dt);
            x = at.x; depth = at.y;
        }

        // ---- his legs
        LayeredClip[] runLoad, runGive;   // the running legs under each picture of "load" and of "attack"

        void BindRun(string drawn)
        {
            LayeredClip[] Under(string part, LayeredClip upper)
            {
                var clips = new LayeredClip[upper ? upper.FrameCount : 0];
                for (int i = 0; i < clips.Length; i++) clips[i] = SummonDrop.Clip(owner.assets, drawn, part + "-" + i);
                return clips;
            }
            runLoad = Under("run-load", drawnLoad);
            runGive = Under("run-give", drawnAttack);
        }

        // every picture of it is shown for as far as the planted foot goes back in it (SummonStride); a loaded gun and a slow pace: he walks
        internal bool Stepping => stride != null && stride.On;
        SummonStride stride;

        void Stride(float along, float across, float dt) =>
            stride?.Move(along, across, dt, facing, DepthBody.Scale(depth), role != "pet-recorder" || combat.RelayReady && !Giving ? null : false);

        float loadHeard = float.NaN;

        Sprite LoaderFrame()
        {
            float since = Time.time - attackedAt;
            bool runs = Stepping && drawnRun;
            if (GiveClip && since < GiveSeconds)
            {   // thrown from far off, the empty gun is longer on its way: his hands stay up that much longer
                if (tossing && since > .2f) since = Mathf.Max(.2f, since - tossExtra);
                return runs && !tossing ? Under(runGive, drawnAttack, since) : At(GiveClip, since, false);
            }
            if (drawnLoad && !combat.RelayReady)
            {   // the same moment of it standing and running
                if (loadHeard != attackedAt) { loadHeard = attackedAt; GameAudio.Action(GameAudio.Cue.AmmoLoad, x, 1f, 0f, .7f); }   // once a gun
                float t = Mathf.InverseLerp(attackedAt + GiveSeconds, combat.RelayReadyAt, Time.time) * ClipSeconds(drawnLoad);
                return runs ? Under(runLoad, drawnLoad, t) : At(drawnLoad, t, false);
            }
            if (runs) return (stride.Walking && drawnMove ? drawnMove : drawnRun).body[stride.Picture];
            return At(drawnIdle, Time.time + index * .37f, true);
        }

        Sprite Under(LayeredClip[] legs, LayeredClip upper, float t)
        {
            int k = 0;
            while (k < upper.FrameCount - 1 && t >= upper.frameSeconds[k]) t -= upper.frameSeconds[k++];
            return k < legs.Length && legs[k] ? legs[k].body[stride.Picture] : drawnRun.body[stride.Picture];
        }
    }
}
