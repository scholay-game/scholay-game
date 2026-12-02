using UnityEngine;

namespace ScholayGame
{
    public sealed partial class RhinoStrikes
    {
        static readonly float[] LotusContacts = { .16f, .39f, .66f, .94f };
        static readonly Color HoofLight = new Color32(255, 232, 173, 230);

        bool ShowMartialMotion()
        {
            int frame;
            switch (move)
            {
                case Move.VaultKick:
                    // The hands reach the floor before the two extended hooves make contact.
                    frame = elapsed < .245f ? Mathf.FloorToInt(4f * elapsed / .245f)
                        : elapsed < .34f ? 4 : Mathf.Min(8, 5 + Mathf.FloorToInt((elapsed - .34f) / .095f));
                    break;
                case Move.DemonHeadbutt:
                    frame = elapsed < .25f ? Mathf.FloorToInt(4f * elapsed / .25f)
                        : elapsed < .65f ? 4 : Mathf.Min(8, 5 + Mathf.FloorToInt((elapsed - .65f) / .093f));
                    break;
                case Move.Lotus:
                    frame = beats == 0 ? 0 : elapsed - LotusContacts[beats - 1] < .105f ? beats * 2 - 1 : beats * 2;
                    break;
                default:
                    return false;
            }
            player.ShowRhinoPose(clip, Mathf.Min(frame, clip.FrameCount - 1));
            return true;
        }

        void VaultKick()
        {
            float facing = player.Facing;
            // Every target in front is pushed away from the planted hands, including near-side targets.
            MartialHit(player, player.X + facing * 1.43f, player.Depth, 1.66f, .96f, 0f, 1.78f,
                43, HitType.Heavy, 23f, facing, true);
            HoofTrail(.87f, .74f, 1.58f, 5f);
            HoofTrail(.96f, .98f, 1.36f, 9f);
            GameAudio.Action(GameAudio.Cue.SwingHeavy, player.X, .88f);
        }

        void AdvanceLotus()
        {
            const float liftOff = .44f, apex = .66f, landing = .94f;
            if (elapsed < liftOff || elapsed >= landing) player.Body.height = 0f;
            else if (elapsed <= apex)
            {
                float t = (elapsed - liftOff) / (apex - liftOff);
                player.Body.height = 1.24f * (1f - (1f - t) * (1f - t));
            }
            else
            {
                float t = (elapsed - apex) / (landing - apex);
                player.Body.height = 1.24f * (1f - t * t);
            }
        }

        void LotusBeat(int beat)
        {
            float facing = player.Facing;
            float x = player.X, lane = player.Depth;
            switch (beat)
            {
                case 0:
                    MartialHit(player, x + facing * .82f, lane, 1.02f, .60f, 0f, .75f, 12, HitType.Light, .30f, facing, false);
                    HoofTrail(.77f, .27f, 1.43f, -8f);
                    GameAudio.Action(GameAudio.Cue.SwingHoof,x,1.17f);
                    break;
                case 1:
                    Shift(Vector2.right * facing,.22f);
                    MartialHit(player, x + facing * .79f, lane, .86f, .65f, 0f, 1.9f, 16, HitType.Launch, .68f, facing, true);
                    HoofTrail(.62f, .79f, 1.23f, 66f);
                    GameAudio.Action(GameAudio.Cue.SwingHeavy,x,1.13f);
                    break;
                case 2:
                    Shift(Vector2.right * facing,.32f);
                    MartialHit(player, x + facing * .32f, lane, 1.48f, .87f, .28f, 2.95f, 19, HitType.Heavy, .7f, facing, false);
                    HoofTrail(.55f, .28f, 2.05f, -12f);
                    GameAudio.Action(GameAudio.Cue.SwingHoof,x,.94f);
                    break;
                case 3:
                    MartialHit(player, x + facing * .49f, lane, 1.72f, 1.05f, 0f, 3.0f, 38, HitType.Down, 7.5f, facing, true);
                    Stamp(x + facing * .55f, lane, 1.75f);
                    GameAudio.Action(GameAudio.Cue.GroundSlam,x,.89f);
                    break;
            }
        }

        void HoofTrail(float ahead, float height, float size, float angle)
        {
            var ground = player.Body.GroundPoint;
            var origin = ground + new Vector3(ahead * player.Facing, player.Body.height + height);
            var wind = Fx.Spawn(SpriteFactory.Kind.FistWave,origin,HoofLight,.18f,size,
                new Vector2(player.Facing * 2.4f,0f),growTo:size * 1.12f,angle:angle * player.Facing,
                order:player.Body.SortingOrder + 10,art:"fx-rhino-fury");
            wind.GetComponent<SpriteRenderer>().flipX = player.Facing < 0f;
            LanVisual.Track(wind);
        }

        internal static void Stamp(float x, float lane, float radius)
        {
            var origin = Floor.Point(x,lane,.06f);
            int order = Floor.Order(lane) + 2;
            // the hoof's shockwave on the floor and a puff of dust either side
            FxClip.Play("stamp-ring",origin,order,width:2.2f * radius,seconds:.35f,share:true);
            for (int side = -1; side <= 1; side += 2)
                FxClip.Play("hop-dust",origin + Vector3.right * side * .48f,order + 2,width:.75f,flip:side < 0,
                    velocity:new Vector2(side * 1.6f,.5f),seconds:.35f,share:true);
        }

        // Horizontal overlap includes the target's body. Vertical limits differ for sweep, knee, spin and stomp.
        internal static void MartialHit(PlayerController owner, float x, float lane, float xRadius, float laneRadius,
            float bottom, float top, int damage, HitType reaction, float knock, float facing, bool accent)
        {
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || enemy.Height > top || enemy.Height + enemy.bodyHeight < bottom) continue;
                float dx = Mathf.Max(0f,Mathf.Abs(enemy.X - x) - enemy.halfWidth) / xRadius;
                float dy = (enemy.Depth - lane) / laneRadius;
                if (dx * dx + dy * dy > 1f) continue;
                float dir = facing != 0f ? facing : enemy.X < x ? -1f : 1f;
                var packet = new DamagePacket {
                    attacker=owner, owner=owner, source=DamageSource.Skill, min=damage, max=damage + 3, procCoef=.48f,
                    reaction=new HitInfo { type=reaction, dirX=dir, knock=knock, point=enemy.Center,
                        meleeStyle=MeleeStyle.Horn, meleeFinisher=accent, shake=accent ? .13f : .045f }
                };
                DamageSystem.Deal(packet,enemy);
            }
        }
    }
}
