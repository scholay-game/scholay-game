using UnityEngine;

namespace ScholayGame
{
    /// The fire, the lightning and the smoke of 巴克's heavy weapons (order 18): Unity particles and grain-by-grain bolts (EditorTools.FxCastPrefabs.BuildHeavy,
    /// PixelBolt), nothing drawn onto him. Visual only. Every piece is an FxBurst or a SkillFx.Flash and goes to co-op guests by the messages they
    /// already have; each machine rolls its own.
    internal static class BuckHeavyFx
    {
        static readonly Color Glow = new(1f, .58f, .24f), Cyan = new(.37f, .82f, 1f);
        static int Front(PlayerController p) => p.Body.SortingOrder + 8;
        static bool Every(float t, float dt, float beat) => Mathf.FloorToInt(t / beat) != Mathf.FloorToInt((t - dt) / beat);

        // ---- the iron crocodile --------------------------------------------------------------------------------

        /// Its throat glows once the jaws are open.
        internal static void Throat(PlayerController p, Vector3 mouth, float facing, float elapsed, float dt)
        {
            if (elapsed < .36f || !(elapsed - dt < .36f || Every(elapsed, dt, .12f))) return;
            FxBurst.Play("croc-throat", mouth, Front(p), left: facing < 0f, share: true);
        }

        /// One tick of the stream, FlameTick long; the next begins as it ends.
        internal static void Pour(PlayerController p, Vector3 mouth, float facing, float reach, bool first)
        {
            bool left = facing < 0f; float floor = Floor.Point(p.X, p.Depth).y;
            if (first) FxBurst.Play("croc-light", mouth, Front(p) + 1, left: left, share: true);
            FxBurst.Play("croc-fire", mouth, Front(p), left: left, share: true, floor: Mathf.Min(floor - .1f, mouth.y - .2f));
            SkillFx.Flash(mouth + new Vector3(facing * Random.Range(1.2f, 2.4f), 0f), Glow, Random.Range(2.8f, 3.5f), Random.Range(.7f, 1f), .32f, share: true, peakAt: .4f);
            float wall = facing > 0f ? RoomSpace.MaxX : RoomSpace.MinX;
            if ((wall - mouth.x) * facing < reach - .4f && (wall - mouth.x) * facing > .3f)
                FxBurst.Play("croc-wall", new Vector3(wall, mouth.y + Random.Range(-.2f, .3f)), Front(p) + 1, left: left, share: true);
        }

        internal static void Shut(PlayerController p, Vector3 mouth, float facing) => FxBurst.Play("croc-shut", mouth, Front(p), left: facing < 0f, share: true);

        /// A second of the fire left on the floor.
        internal static void Embers(Vector2 at) => FxBurst.Play("croc-floor", Floor.Point(at.x, at.y), Floor.Order(at.y) - 1, left: Random.value < .5f, share: true);

        // ---- the twin rails ------------------------------------------------------------------------------------

        /// RailCannon's clip is loudest (the crack) this long after it starts.
        const float SoundLead = .25f;

        /// It crawls between the rails, quicker and quicker, from `gap` (by the coils) outwards.
        internal static void Charge(PlayerController p, Vector3 gap, float facing, float elapsed, float dt, float fireAt)
        {
            float before = elapsed - dt, left = fireAt - elapsed;
            if (SkillFxKit.Crossed(before, elapsed, fireAt - SoundLead)) GameAudio.Action(GameAudio.Cue.RailCannon, p.X);
            if (SkillFxKit.Crossed(before, elapsed, fireAt - .3f)) SkillFx.Flash(gap + new Vector3(facing * .35f, 0f), Cyan, 1.7f, .8f, .32f, share: true, peakAt: .95f);
            if (left > .3f || left <= 0f || !Every(elapsed, dt, left > .16f ? .08f : .05f)) return;
            FxBurst.Play("rail-crawl", gap + new Vector3(0f, Random.Range(-.03f, .03f)), Front(p) + 1, left: facing < 0f, share: true);
        }

        /// The shot: one crooked bolt, thick at the rails and frayed where it ends; sparks there, and here and there a burnt spot of floor under it.
        internal static void Shot(PlayerController p, Vector3 muzzle, float facing, float reach)
        {
            bool left = facing < 0f; int front = Front(p) + 1;
            FxBurst.Play("rail-bolt", muzzle, front, left: left, share: true);
            FxBurst.Play("rail-muzzle", muzzle, front + 1, left: left, share: true);
            FxBurst.Play("rail-end", muzzle + new Vector3(facing * reach * .97f, 0f), front + 1, left: left, share: true);
            for (float d = Random.Range(.8f, 1.6f); d < reach; d += Random.Range(1.5f, 3.1f))
            {
                float x = p.X + facing * (d + .8f), depth = p.Depth + Random.Range(-.12f, .12f);
                FxBurst.Play("rail-floor", Floor.Point(x, depth, .02f), Floor.Order(depth) - 1, left: Random.value < .5f, share: true);
            }
            SkillFx.Flash(muzzle, Cyan, 2.4f, 1.1f, .3f, share: true, peakAt: .06f);
            for (float d = 2.5f; d < reach; d += 4f)
                SkillFx.Flash(muzzle + new Vector3(facing * d, 0f), Cyan, 3.4f, 1f, .34f, share: true, peakAt: .08f);
        }

        internal static void Through(PlayerController p, Enemy target, float facing) =>
            FxBurst.Play("rail-hit", new Vector3(target.Center.x, target.Center.y), Front(p) + 3, left: facing < 0f, share: true);

        /// White steam off the coils once it has gone.
        internal static void Cool(PlayerController p, Vector3 gap, float facing, float since, float dt)
        {
            if (SkillFxKit.Crossed(since - dt, since, .07f)) FxBurst.Play("rail-steam", gap + new Vector3(facing * .22f, .1f), Front(p) + 1, left: facing < 0f, share: true);
        }

        // ---- the four-tube launcher ----------------------------------------------------------------------------

        /// One rocket gone: a spit of fire at the mouth, and behind him the long one, fire and grey smoke out of the nozzles.
        internal static void Away(PlayerController p, Vector3 mouth, Vector3 back, float facing, int number)
        {
            bool left = facing < 0f;
            FxBurst.Play("quad-mouth", mouth, Front(p) + 1, left: left, share: true);
            FxBurst.Play("quad-back", back + new Vector3(0f, number % 2 == 0 ? .08f : -.08f), Front(p) - 1, left: !left, share: true, floor: Floor.Point(p.X, p.Depth).y);
            if (number % 2 == 0) SkillFx.Flash(back - new Vector3(facing * .4f, 0f), Glow, 2.6f, .9f, .2f, share: true, peakAt: .1f);
            GameFeel.Shake(number == 0 ? .1f : .05f, .08f);
        }

        /// The four empty tubes smoke, thinner and thinner.
        internal static void Tubes(PlayerController p, Vector3 mouth, float facing, float since, float dt)
        {
            if (since > .24f && Every(since, dt, .12f)) FxBurst.Play("quad-smoke", mouth, Front(p) + 1, left: facing < 0f, share: true);
        }

        /// The first of them goes off, the ground under it with it; the other three into the same fire a moment later (Pop).
        internal static void Blast(Vector3 at, Vector3 ground, int order, int floorOrder, float facing)
        {
            bool left = facing < 0f;
            FxBurst.Play("quad-blast", at, order, left: left, share: true, floor: ground.y);
            FxBurst.Play("quad-floor", ground, floorOrder, left: left, share: true);
            SkillFx.Flash(at, Glow, 5.2f, 1.3f, .42f, share: true, peakAt: .08f);
        }

        internal static void Pop(Vector3 at, int order, float facing)
        {
            FxBurst.Play("quad-pop", at, order, left: facing < 0f, share: true);
            SkillFx.Flash(at, Glow, 2.8f, .8f, .26f, share: true, peakAt: .1f);
        }
    }
}
