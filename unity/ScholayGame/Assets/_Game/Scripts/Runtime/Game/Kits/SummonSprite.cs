using UnityEngine;

namespace ScholayGame
{
    /// The drawn body of a summon (PixelLab summons-v1: clips summon-<name>-idle / move / attack / death, east-facing, feet
    /// on the pivot, 1:1 with the heroes). The owner's code keeps moving and fighting the summon as before and only tells
    /// this component what happened: Place (where it stands this frame), Face, Attack (a strike starts), Die.
    /// Moving between two Place calls plays move, a strike plays attack once, otherwise idle loops. A summon that has an
    /// appear clip of its own (雅美's 枯木之手 growing out of the floor) plays it once when told to (Appear) before anything else.
    internal sealed class SummonSprite : MonoBehaviour
    {
        LayeredClip idle, move, run, attack, death, appear;
        SummonStride legs;   // null: its walk goes by the clock
        SpriteRenderer sr;
        float attackAt = -10f, diedAt = -1f, appearAt = -10f, moveUntil;
        Vector3 last;
        bool placed;

        internal SpriteRenderer Renderer => sr;
        /// Where it stands, without what its picture is held back for a foot to stay where it is (SummonStride.Back): what a guest is
        /// told, who works out steps of its own.
        internal Vector3 Stands => transform.position + (legs != null ? new Vector3(legs.Back, 0f) : Vector3.zero);

        internal static bool Has(GameAssets assets, string name) => assets && assets.Clip("summon-" + name + "-idle");

        internal static SummonSprite Create(Transform parent, GameAssets assets, string name, string label)
        {
            if (!Has(assets, name)) return null;
            var s = Create(parent, label, assets.Clip("summon-" + name + "-idle"), assets.Clip("summon-" + name + "-move"),
                assets.Clip("summon-" + name + "-attack"), assets.Clip("summon-" + name + "-death"), null);
            if (!s) return null;
            s.run = assets.Clip("summon-" + name + "-run");
            s.legs = SummonStride.For(name);
            return s;
        }

        /// A summon from clips picked one by one. Any clip but idle may be null.
        internal static SummonSprite Create(Transform parent, string label, LayeredClip idle, LayeredClip move,
            LayeredClip attack, LayeredClip death, LayeredClip appear)
        {
            if (!idle || idle.FrameCount == 0) return null;
            var go = new GameObject(label);
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<SummonSprite>();
            s.sr = go.AddComponent<SpriteRenderer>();
            s.idle = idle; s.move = move; s.attack = attack; s.death = death; s.appear = appear;
            if (ActorLighting.SharedMaterial) s.sr.sharedMaterial = ActorLighting.SharedMaterial;   // stands in the room light
            s.sr.sprite = s.idle.body[0];
            LanVisual.Track(s);
            return s;
        }

        /// How much faster than drawn its walk plays (one without legs of its own: SummonStride).
        internal float MoveRate = 1f;

        /// Seconds from the start of a strike to the blow: the attack's own impact frame, or `frame` when it has none.
        internal float HitSeconds(int frame) => !attack ? 0f : attack.FrameStart(attack.impactFrame >= 0 ? attack.impactFrame : Mathf.Max(0, frame));

        LayeredClip drop;
        float dropAt, shadeWidth, groundX, groundDepth;
        bool landed = true;
        SpriteRenderer shade;

        /// It comes down from above the picture (SummonDrop) `wait` seconds from now, and is not seen before. For a body that
        /// hangs on a parent the owner moves (Ground).
        internal void DropIn(LayeredClip appearing, float wait = 0f)
        {
            if (!appearing || appearing.FrameCount == 0) return;
            drop = appearing; dropAt = Time.time + wait; landed = false;
            sr.enabled = false;
            if (shade) shade.enabled = false;
        }
        internal bool Arriving => drop && Time.time < dropAt + SummonDrop.ArriveSeconds(drop);

        /// A dark patch under its feet, this wide.
        internal void StandOn(float width)
        {
            shadeWidth = width;
            if (!shade) shade = SummonDrop.Shadow(transform);
            LanVisual.Refresh(this);
        }
        internal void Ground(float x, float depth) { groundX = x; groundDepth = depth; grounded = true; }
        bool grounded;

        internal void Place(Vector3 position, int order)
        {
            transform.position = position;
            sr.sortingOrder = order;
        }

        internal void Face(float dir) { if (Mathf.Abs(dir) > .01f) sr.flipX = dir < 0f; }
        internal void Attack() => attackAt = Time.time;
        internal void Appear() => appearAt = Time.time;
        internal float AppearSeconds => Length(appear);
        internal void Die() { if (diedAt < 0f) diedAt = Time.time; }
        internal float DeathSeconds => Length(death);
        /// Up again after Die: its appear clip from the start (枯木之手 goes under and comes up elsewhere).
        internal void Rise() { diedAt = -1f; Appear(); }
        internal float AttackSeconds => Length(attack);
        internal bool DeathDone => diedAt >= 0f && (!death || Time.time - diedAt >= Length(death) + .4f);

        static float Length(LayeredClip c)
        {
            if (!c) return 0f;
            float t = 0f;
            foreach (var s in c.frameSeconds) t += s;
            return t;
        }

        static int FrameAt(LayeredClip c, float t, bool loop)
        {
            int n = c.FrameCount;
            float total = Length(c);
            if (total <= 0f) return 0;
            if (loop) t = Mathf.Repeat(t, total);
            else if (t >= total) return n - 1;
            for (int i = 0; i < n; i++) { t -= c.frameSeconds[i]; if (t < 0f) return i; }
            return n - 1;
        }

        void LateUpdate()
        {
            // moving is read off the summon's own position, whoever moves it (it may ride on a parent)
            bool steps = legs != null && grounded;
            var now = steps ? new Vector3(groundX, groundDepth) : transform.position;
            var gone = placed ? now - last : Vector3.zero;
            if (Time.deltaTime > 0f && gone.sqrMagnitude > (steps ? .000001f : .00002f)) moveUntil = Time.time + (steps ? .05f : .12f);
            placed = true;
            last = now;
            float height = 0f;
            if (drop)
            {
                float since = Time.time - dropAt;
                if (since < 0f) return;
                sr.enabled = true;
                if (shade) shade.enabled = true;
                if (!landed && since >= SummonDrop.FallSeconds)
                {
                    landed = true;
                    SummonDrop.Dust(groundX, groundDepth, shadeWidth * 1.5f);
                    GameAudio.Action(GameAudio.Cue.Land, groundX, .9f);
                }
                if (Arriving) sr.sprite = SummonDrop.Arriving(drop, since, out height);
                else drop = null;
                transform.localPosition = Vector3.up * height;
            }
            if (shade) SummonDrop.Shade(shade, groundX, groundDepth, shadeWidth, height, sr);
            if (drop) return;
            LayeredClip clip; float t; bool loop;
            if (steps)
            {
                bool going = diedAt < 0f && Time.time < moveUntil && !(attack && Time.time - attackAt < Length(attack)) && gone.sqrMagnitude < 2.25f;
                if (going) legs.Move(gone.x, gone.y, Time.deltaTime, sr.flipX ? -1f : 1f, Mathf.Abs(transform.lossyScale.x)); else legs.Stand();
                var over = transform.parent ? transform.parent.lossyScale.x : 1f;
                transform.localPosition = new Vector3(-legs.Back / (over == 0f ? 1f : over), 0f);
                if (going) { sr.sprite = (legs.Walking || !run ? move : run).body[legs.Picture]; return; }
            }
            if (diedAt >= 0f && death) { clip = death; t = Time.time - diedAt; loop = false; }
            else if (appear && Time.time - appearAt < Length(appear)) { clip = appear; t = Time.time - appearAt; loop = false; }
            else if (attack && Time.time - attackAt < Length(attack)) { clip = attack; t = Time.time - attackAt; loop = false; }
            else if (move && Time.time < moveUntil) { clip = move; t = Time.time * MoveRate; loop = true; }
            else { clip = idle; t = Time.time + GetInstanceID() * .37f; loop = true; }   // pack members out of step
            sr.sprite = clip.body[FrameAt(clip, t, loop)];
        }
    }
}
