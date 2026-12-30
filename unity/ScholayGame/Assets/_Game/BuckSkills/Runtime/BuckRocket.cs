using UnityEngine;

namespace ScholayGame
{
    /// The four rockets of 科学重炮 (order 18, 主创 12-25: the four-tube launcher). To look at only: what flies, whom it meets and what it does is the one
    /// shell's (BuckRangedGrenade). The first is that shell; the others leave a moment later, each out of its own tube, catch up weaving round it and
    /// burst where it burst. Tail of fire and smoke: ShotTrail, by the picture's name, so each co-op guest makes its own.
    internal sealed class BuckRocket : MonoBehaviour
    {
        internal const string Picture = "shot-rocket";
        /// Where the shell is, and whether it has gone off; shared by the four.
        internal sealed class Flight { internal Vector3 at; internal float speed; internal bool over; }

        internal const int Count = 4;
        /// When each leaves, after the shell. The empty tubes of gorilla-quad-fire go by the same clock.
        internal static readonly float[] Leaves = { 0f, .05f, .1f, .15f };
        /// The tubes from the middle of the mouth: near top, far bottom, far top, near bottom.
        static readonly Vector2[] Tubes = { new(-.12f, .13f), new(.04f, -.12f), new(.04f, .12f), new(-.12f, -.12f) };
        /// Its place in the bunch once they fly together.
        static readonly Vector2[] Bunch = { new(0f, 0f), new(-.16f, .1f), new(-.3f, -.07f), new(-.44f, .05f) };
        const float Together = 4.5f;   // so far out they have caught up

        Flight flight;
        SpriteRenderer sr;
        Vector3 from, last;
        float age, catchUp, facing, phase;
        int number;

        internal static void Fly(Flight flight, int number, Vector3 mouth, float facing, int order)
        {
            var r = new GameObject("Buck rocket").AddComponent<BuckRocket>();
            r.flight = flight; r.number = number; r.facing = facing; r.phase = Random.Range(0f, 6.3f);
            r.from = r.last = mouth + new Vector3(Tubes[number].x * facing, Tubes[number].y);
            r.catchUp = Mathf.Max(.12f, Together / Mathf.Max(1f, flight.speed) - Leaves[number]);
            r.transform.position = r.from; r.transform.localScale = new Vector3(facing, 1f, 1f);
            r.sr = r.gameObject.AddComponent<SpriteRenderer>();
            r.sr.sprite = GameSprites.Get(Picture); r.sr.sortingOrder = order - number;
            LanVisual.Track(r);
            ShotTrail.Follow(r.sr);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            age += dt;
            Vector3 at;
            if (flight.over)
            {
                float step = Mathf.Max(16f, flight.speed * 1.3f) * dt, ahead = (flight.at.x - last.x) * facing;
                if (number == 0 || ahead <= step || age > 1.2f) { Burst(); return; }
                at = Vector3.MoveTowards(last, flight.at, step);
            }
            else
            {
                float near = Mathf.Clamp01(age / catchUp);
                var to = flight.at + new Vector3(Bunch[number].x * facing, Bunch[number].y);
                at = new Vector3(number == 0 ? to.x : Mathf.Lerp(from.x, to.x, near), Mathf.Lerp(from.y, to.y, Mathf.SmoothStep(0f, 1f, near)));
                at.y += Mathf.Sin(age * 21f + phase) * .055f * near;
            }
            var way = at - last;
            if (way.x * facing > .001f) transform.rotation = Quaternion.Euler(0f, 0f, facing * Mathf.Clamp(Mathf.Atan2(way.y, way.x * facing) * Mathf.Rad2Deg, -16f, 16f));
            transform.position = last = at;
        }

        void Burst()
        {
            if (number > 0) BuckHeavyFx.Pop(flight.at + new Vector3(Random.Range(-.5f, .5f), Random.Range(-.3f, .45f)), sr.sortingOrder + 2, facing);
            LanVisual.End(this);
            Destroy(gameObject);
        }
    }
}
