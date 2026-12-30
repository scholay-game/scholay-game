using UnityEngine;

namespace ScholayGame
{
    public partial class PlayerController
    {
        // The third K (the horn butt, 3b; the finisher before). Cell 0 continues the outgoing second K. Both motion and
        // damage use the clip's exposures.
        void TickSchoolbagHorn(LayeredClip drawing, float dt)
        {
            int pose = 0;
            float end = 0f, liftAt = 0f;
            for (int i = 0; i < drawing.FrameCount; i++)
            {
                if (i == drawing.impactFrame) liftAt = end;
                if (timer >= end) pose = i;
                end += drawing.frameSeconds[i];
            }

            float lead = drawing.frameSeconds[0];
            float previous = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lead, liftAt, timer - dt));
            float current = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lead, liftAt, timer));
            float travel = .30f * (current - previous);
            if (travel > 0f)
            {
                foreach (var enemy in Enemy.AttackTargets)
                {
                    if (!enemy || !enemy.Alive || enemy.LetsPast || Mathf.Abs(enemy.Depth - body.depth) > .5f || enemy.Height > 1.5f) continue;
                    float ahead = (enemy.X - body.x) * facing;
                    if (ahead >= 0f) travel = Mathf.Min(travel, Mathf.Max(0f, ahead - enemy.halfWidth - .25f));
                }
                body.x = Mathf.Clamp(body.x + facing * travel, minX, maxX);
            }

            if (!meleeDone && pose >= drawing.impactFrame)
            {
                meleeDone = true;
                Frame(drawing, drawing.impactFrame);
                body.Sync();
                view.Apply();
                // Tip of the ivory horn on the first rising cell, measured from the top-left of the sprite.
                var sprite = drawing.body[drawing.impactFrame];
                Vector2 pixel = new(176f, sprite.rect.height - 79f);
                Vector3 tip = view.transform.TransformPoint((pixel - sprite.pivot) / sprite.pixelsPerUnit);
                StrikeMelee(meleeStage, false, tip);
                return;
            }
            Frame(drawing, pose);
            // a fourth K queued during the butt goes on to the horn flip once the impact pose has shown (3b)
            if (meleeDone && meleeQueued && meleeStage < LastMeleeStage && pose > drawing.impactFrame) BeginMelee(meleeStage + 1);
            else if (timer >= end) State = PlayerState.Free;
        }
    }
}
