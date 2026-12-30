using UnityEngine;

namespace ScholayGame
{
    internal static class RunFootfalls
    {
        // Contact frames and planted foot X offsets (sprite pixels) from each in-game run strip.
        static (int a, float ax, int b, float bx) Contacts(LayeredClip clip) => clip.id switch
        {
            "rhino-schoolbag-run" => (1, 14, 6, -12),
            "gorilla-run" => (0, 23, 5, 11),
            "giraffe-run" => (0, 15, 4, 16),
            "zebra-run" => (1, 13, 4, 12),
            "rhino-schoolbag-sprint" => (1, -1, 5, 27),
            "gorilla-sprint" => (0, 2, 4, 23),
            "giraffe-sprint" => (0, 26, 5, 30),
            "zebra-sprint" => (0, 9, 4, 13),
            "gorilla-vajra-run" => (0, -42, 4, 3),
            _ => (0, 8, clip.FrameCount / 2, -8),
        };

        /// The same point of the step in another run strip: how far it is from one footfall to the next stays the same.
        internal static float Carry(LayeredClip from, LayeredClip to, float phase)
        {
            var (a, _, b, _) = Contacts(from);
            var (c, _, d, _) = Contacts(to);
            float half = (b - a) / (float)from.FrameCount, other = (d - c) / (float)to.FrameCount;
            float into = Mathf.Repeat(phase - a / (float)from.FrameCount, 1f);
            float there = into < half ? into / half * other : other + (into - half) / (1f - half) * (1f - other);
            return Mathf.Repeat(c / (float)to.FrameCount + there, 1f);
        }

        internal static void Tick(PlayerController player, LayeredClip clip, int previous, Vector2 travel)
        {
            if (!clip || clip.FrameCount < 2 || travel.sqrMagnitude < .000001f) return;
            int frame = player.View.frame;
            int count = clip.FrameCount;
            // A slow frame can cross a contact or wrap the clip. Emit the latest planted foot only.
            int passed = previous < 0 ? frame + 1 : (frame - previous + count) % count;
            if (passed == 0) return;
            var (a, ax, b, bx) = Contacts(clip);
            int sinceA = (frame - a + count) % count, sinceB = (frame - b + count) % count;
            if (Mathf.Min(sinceA, sinceB) >= passed) return;
            bool alternate = sinceB < sinceA;
            bool heavy = player.Def.id == "gorilla";
            var foot = player.Body.FeetPoint;
            foot.x += (alternate ? bx : ax) / GameConst.PPU * Mathf.Abs(player.transform.lossyScale.x) * player.Facing;
            GameAudio.RunFootstep(foot.x, heavy, alternate);
            KickDust(foot, travel.normalized, player.Body.SortingOrder - 1, heavy, alternate);
        }

        /// 巴克's armours are drawn over his own strips with steps of their own (issue 439): heard on the frames their feet land.
        internal static void Worn(PlayerController player, LayeredClip clip, int previous, int frame, bool runs, float pitch)
        {
            int count = clip.FrameCount;
            if (count < 2 || frame == previous) return;
            int passed = previous < 0 ? frame + 1 : (frame - previous + count) % count;
            int half = runs ? 3 : count / 2;   // the runs are seven pictures: the feet come down on 0 and 3; the walks on 0 and 4
            int sinceA = frame, sinceB = (frame - half + count) % count;
            if (Mathf.Min(sinceA, sinceB) >= passed) return;
            bool alternate = sinceB < sinceA;
            var foot = player.Body.FeetPoint;
            foot.x += (alternate ? 25f : 5f) / GameConst.PPU * Mathf.Abs(player.transform.lossyScale.x) * player.Facing;
            GameAudio.RunFootstep(foot.x, true, alternate, pitch, runs ? 1f : .6f);
            if (runs) KickDust(foot, new Vector2(player.Facing, 0f), player.Body.SortingOrder - 1, true, alternate);
        }

        static void KickDust(Vector3 foot, Vector2 travel, int order, bool heavy, bool alternate)
        {
            // One drawn puff and one soil chip per plant, each alive for less than one step.
            float size = heavy ? .40f : .29f;
            var puff = Fx.Spawn(SpriteFactory.Kind.Circle, foot + Vector3.up * (size * .30f),
                new Color32(255, 234, 203, 213), heavy ? .29f : .24f, size,
                -travel * (heavy ? 1.65f : 1.35f) + Vector2.up * .48f,
                gravity: -.35f, growTo: size * 1.8f, order: order, art: "fx-dust");
            var chip = Fx.Spawn(SpriteFactory.Kind.Square, foot + Vector3.up * .04f,
                new Color32(211, 179, 136, 225), .18f, heavy ? .060f : .045f,
                -travel * (alternate ? 2.0f : 1.75f) + Vector2.up * 1.15f,
                gravity: 9f, growTo: .023f, angle: alternate ? 25f : -18f, order: order + 1);
            LanVisual.Track(puff);
            LanVisual.Track(chip);
        }
    }
}

