using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    public sealed partial class RhinoStrikes
    {
        int punchFrame, punchContact;
        float punchAge, punchCarry;

        void StartPunchClock()
        {
            punchFrame = punchContact = 0;
            punchAge = punchCarry = 0f;
        }

        void TickPunch(RhinoPunchClip drawing, float dt)
        {
            punchCarry += dt;
            player.ShowRhinoPose(drawing, punchFrame);
            while (punchCarry > 0f)
            {
                float exposure = drawing.frameSeconds[punchFrame];
                float remaining = exposure - punchAge;
                float slice = Mathf.Min(punchCarry, remaining);
                AdvancePunchStep(drawing.step[punchFrame] * slice / exposure);
                punchAge += slice;
                punchCarry -= slice;
                if (slice < remaining) return;

                punchAge = 0f;
                if (++punchFrame == drawing.FrameCount)
                {
                    Finish(true);
                    return;
                }
                player.ShowRhinoPose(drawing, punchFrame);
                if (punchContact < drawing.contacts.Length && drawing.contacts[punchContact].frame == punchFrame)
                {
                    player.Body.Sync();
                    player.View.Apply();
                    Punch(drawing, punchContact++);
                    // Even after a hitch, present this contact for a rendered frame. Carry the unused time.
                    return;
                }
            }
        }

        void AdvancePunchStep(float distance)
        {
            if (distance <= 0f) return;
            float facing = player.Facing;
            foreach (var enemy in Enemy.AttackTargets)
            {
                if (!enemy || !enemy.Alive || enemy.Height > 1.8f || Mathf.Abs(enemy.Depth - player.Depth) > .48f) continue;
                float ahead = (enemy.X - player.X) * facing;
                if (ahead >= 0f)
                    distance = Mathf.Min(distance, Mathf.Max(0f, ahead - enemy.halfWidth - .41f));
            }
            Shift(Vector2.right * facing, distance);
        }

        void Punch(RhinoPunchClip drawing, int index)
        {
            var contact = drawing.contacts[index];
            var sprite = drawing.body[contact.frame];
            Vector2 fromBottom = new(contact.fistPixel.x, sprite.rect.height - contact.fistPixel.y);
            Vector3 fist = player.View.transform.TransformPoint((fromBottom - sprite.pivot) / sprite.pixelsPerUnit);
            bool last = index == drawing.contacts.Length - 1;
            var (element, status, damage, cue, wind) = move switch
            {
                Move.Shock => (Element.Shock, StatusDef.Shock, 12, GameAudio.Cue.RhinoJab, "fx-tajriba-jab"),
                Move.Flame => (Element.Fire, StatusDef.Burn, 24, GameAudio.Cue.RhinoEmber, "fx-tajriba-ember"),
                _ => (Element.None, (StatusDef)null, 19, GameAudio.Cue.RhinoRake, "fx-tajriba-rake")
            };
            bool landed = false;
            float facing = player.Facing;
            float radians = contact.angle * Mathf.Deg2Rad;
            Vector2 direction = new(facing * Mathf.Cos(radians), Mathf.Sin(radians));
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || Mathf.Abs(enemy.Depth - player.Depth) > .48f ||
                    (enemy.X - player.X) * facing < 0f) continue;

                // Include the last few pixels the knuckles sweep, especially on the rising uppercut.
                Vector2 top = new(enemy.X + enemy.halfWidth, enemy.Body.GroundPoint.y + enemy.Height + enemy.bodyHeight);
                Vector2 bottom = new(enemy.X - enemy.halfWidth, enemy.Body.GroundPoint.y + enemy.Height);
                Vector2 point = new(Mathf.Clamp(fist.x, bottom.x, top.x), Mathf.Clamp(fist.y, bottom.y, top.y));
                Vector2 offset = (Vector2)fist - point;
                float along = Mathf.Clamp(Vector2.Dot(offset, direction), 0f, .23f);
                if ((offset - direction * along).sqrMagnitude > .16f * .16f) continue;

                int power = last ? damage * 2 : damage;
                var hit = DamageSystem.Deal(new DamagePacket
                {
                    attacker = player, owner = player, source = DamageSource.Skill, element = element,
                    status = status, statusStacks = status == null ? 0 : 1, min = power, max = power + 3, procCoef = .4f,
                    reaction = new HitInfo {
                        type = last ? (move == Move.Fury ? HitType.Down : HitType.Launch) : HitType.Light,
                        dirX = facing, knock = last ? 5f : .65f, shake = last ? .12f : .038f,
                        point = point, meleeStyle = MeleeStyle.Fist, meleeFinisher = last
                    }
                }, enemy);
                landed |= hit.damage > 0;
            }

            float size = (move == Move.Shock ? .51f : move == Move.Flame ? .65f : .68f) * (last ? 1.12f : 1f);
            var trail = Fx.Spawn(SpriteFactory.Kind.FistWave, fist, Color.white, last ? .14f : .095f, size,
                direction * .26f, growTo: size * 1.08f, angle: contact.angle * facing,
                order: player.Body.SortingOrder + 3, art: wind);
            trail.GetComponent<SpriteRenderer>().flipX = facing < 0f;
            LanVisual.Track(trail);
            if (last) FinishPunchAccent(fist, facing);
            if (move == Move.Flame && index == 0)
            {
                var cinder = Fx.Spawn(SpriteFactory.Kind.FistWave, Floor.Point(fist.x, player.Depth, .13f),
                    Color.white, .26f, .54f, new Vector2(facing * .85f, .05f), growTo: .35f,
                    order: player.Body.SortingOrder + 1, art: "fx-tajriba-cinder");
                cinder.GetComponent<SpriteRenderer>().flipX = facing < 0f;
                LanVisual.Track(cinder);
            }
            GameAudio.Action(landed ? cue : GameAudio.Cue.SwingHoof, fist.x,
                last ? .86f : (index & 1) == 0 ? 1.07f : .98f);
        }

        void FinishPunchAccent(Vector3 fist, float facing)
        {
            var (art, life, width, velocity) = move switch
            {
                Move.Shock => ("fx-tajriba-seal-", .16f, .93f, new Vector2(facing * .32f, .04f)),
                Move.Flame => ("fx-tajriba-flare-", .24f, 1.10f, new Vector2(facing * .76f, 1.08f)),
                _ => ("fx-tajriba-violet-", .26f, 1.15f, new Vector2(facing * 1.27f, -.11f))
            };
            // a library clip named after the sequence (fx-tajriba-seal and so on) plays the whole animation through Fx.Spawn;
            // otherwise the three drawn frames are swapped by hand
            string clip = art.TrimEnd('-');
            bool animated = FxClip.Get(clip) != null;
            var effect = Fx.Spawn(SpriteFactory.Kind.FistWave, fist, Color.white, life, width, velocity,
                growTo: width * 1.1f, order: player.Body.SortingOrder + 5, art: animated ? clip : art + "0");
            var renderer = effect.GetComponent<SpriteRenderer>();
            renderer.flipX = facing < 0f;
            LanVisual.Track(effect);
            if (!animated) effect.StartCoroutine(ReleaseAccent(renderer, art, life));
        }

        static IEnumerator ReleaseAccent(SpriteRenderer renderer, string art, float life)
        {
            float start = Time.time;
            yield return new WaitUntil(() => Time.time - start >= life * .23f);
            renderer.sprite = GameSprites.Get(art + "1");
            yield return new WaitUntil(() => Time.time - start >= life * .62f);
            renderer.sprite = GameSprites.Get(art + "2");
        }
    }
}
