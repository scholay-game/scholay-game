using UnityEngine;

namespace ScholayGame
{
    public sealed partial class RhinoStrikes
    {
        static readonly float[] LotusContacts = { .16f, .39f, .66f, .94f };
        /// 莲华's drawing (12-25, scripts/rhino_fists.py lotus): when each of its frames comes up; frames 2, 7, 14 and 19 land its blows.
        internal const string LotusClip = "rhino-lotus";
        static readonly float[] LotusStarts = { 0f, .06f, .13f, .23f, .27f, .31f, .35f, .385f, .42f, .46f, .505f, .55f, .59f, .625f, .655f, .76f, .80f, .845f, .89f, .94f, .98f, 1.15f, 1.19f };
        /// He goes .22 forward into the knee and .32 into the spinning kick, there when the blow lands (it was one jump each).
        static readonly (float from, float to, float length)[] LotusPaces = { (.23f, .39f, .22f), (.44f, .66f, .32f) };
        bool lotusOff;

        bool ShowMartialMotion()
        {
            int frame;
            switch (move)
            {
                case Move.DemonHeadbutt:
                    frame = elapsed < .25f ? Mathf.FloorToInt(4f * elapsed / .25f)
                        : elapsed < .65f ? 4 : Mathf.Min(8, 5 + Mathf.FloorToInt((elapsed - .65f) / .093f));
                    break;
                case Move.Lotus:
                    frame = System.Array.FindLastIndex(LotusStarts, t => t <= elapsed);
                    break;
                default:
                    return false;
            }
            player.ShowRhinoPose(clip, Mathf.Min(frame, clip.FrameCount - 1));
            return true;
        }

        void AdvanceLotus()
        {
            float due = 0f;
            foreach (var (from, to, length) in LotusPaces) due += length * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, elapsed));
            if (due > stepDone) { Shift(Vector2.right * player.Facing, due - stepDone); stepDone = due; }
            if (!lotusOff && elapsed >= .44f)
            {
                lotusOff = true;
                FxBurst.Play("fist-step", player.Body.GroundPoint, player.Body.SortingOrder + 2, player.Facing < 0f, share: true);
            }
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
                    MartialHit(player, x + facing * .82f, lane, 1.02f, .60f, 0f, .75f, 12, HitType.Light, .30f, facing, false, strikePower, xiliuId);
                    KickedAir(1, .95f, .2f);
                    GameAudio.Action(GameAudio.Cue.SwingHoof,x,1.17f);
                    break;
                case 1:
                    MartialHit(player, x + facing * .79f, lane, .86f, .65f, 0f, 1.9f, 16, HitType.Launch, .68f, facing, true, strikePower, xiliuId);
                    KickedAir(2, .45f, .75f);
                    GameAudio.Action(GameAudio.Cue.SwingHeavy,x,1.13f);
                    break;
                case 2:
                    MartialHit(player, x + facing * .32f, lane, 1.48f, .87f, .28f, 2.95f, 19, HitType.Heavy, .7f, facing, false, strikePower, xiliuId);
                    KickedAir(3, .85f, .6f);
                    GameAudio.Action(GameAudio.Cue.SwingHoof,x,.94f);
                    break;
                case 3:
                    MartialHit(player, x + facing * .49f, lane, 1.72f, 1.05f, 0f, 3.0f, 38, HitType.Down, 7.5f, facing, true, strikePower, xiliuId);
                    KickedAir(4, .1f, .05f);
                    GameAudio.Action(GameAudio.Cue.GroundSlam,x,.89f);
                    break;
            }
        }

        /// The air a kick of 莲华 throws, and what it raises off the floor (FxCastPrefabs.Fists.cs).
        void KickedAir(int kick, float ahead, float height) =>
            FxBurst.Play("lotus-" + kick, player.Body.GroundPoint + new Vector3(ahead * player.Facing, player.Body.height + height),
                player.Body.SortingOrder + 10, player.Facing < 0f, share: true);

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
            float bottom, float top, int damage, HitType reaction, float knock, float facing, bool accent, float power, string move)
        {
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || enemy.Height > top || enemy.Height + enemy.bodyHeight < bottom) continue;
                float dx = Mathf.Max(0f,Mathf.Abs(enemy.X - x) - enemy.halfWidth) / xRadius;
                float dy = (enemy.Depth - lane) / laneRadius;
                if (dx * dx + dy * dy > 1f) continue;
                float dir = facing != 0f ? facing : enemy.X < x ? -1f : 1f;
                var packet = new DamagePacket {
                    attacker=owner, owner=owner, source=DamageSource.Skill, move=move, min=Mathf.RoundToInt(damage * power), max=Mathf.RoundToInt((damage + 3) * power), procCoef=.48f,
                    reaction=new HitInfo { type=reaction, dirX=dir, knock=knock, point=enemy.Center,
                        meleeStyle=MeleeStyle.Horn, meleeFinisher=accent, shake=accent ? .13f : .045f }
                };
                DamageSystem.Deal(packet,enemy);
            }
        }
    }
}
