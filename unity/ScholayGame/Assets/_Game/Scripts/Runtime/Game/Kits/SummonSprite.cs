using UnityEngine;

namespace ScholayGame
{
    /// The drawn body of a summon (PixelLab summons-v1: clips summon-<name>-idle / move / attack / death, east-facing, feet
    /// on the pivot, 1:1 with the heroes). The owner's code keeps moving and fighting the summon as before and only tells
    /// this component what happened: Place (where it stands this frame), Face, Attack (a strike starts), Die.
    /// Moving between two Place calls plays move, a strike plays attack once, otherwise idle loops. A summon that has an
    /// appear clip (热烈's 收服之灵) plays it once when told to (Appear) before anything else.
    internal sealed class SummonSprite : MonoBehaviour
    {
        LayeredClip idle, move, attack, death, appear;
        SpriteRenderer sr;
        float attackAt = -10f, diedAt = -1f, appearAt = -10f, moveUntil;
        Vector3 last;
        bool placed;

        internal SpriteRenderer Renderer => sr;

        internal static bool Has(GameAssets assets, string name) => assets && assets.Clip("summon-" + name + "-idle");

        internal static SummonSprite Create(Transform parent, GameAssets assets, string name, string label)
        {
            if (!Has(assets, name)) return null;
            return Create(parent, label, assets.Clip("summon-" + name + "-idle"), assets.Clip("summon-" + name + "-move"),
                assets.Clip("summon-" + name + "-attack"), assets.Clip("summon-" + name + "-death"), null);
        }

        /// A summon from clips built at run time (热烈's 收服之灵 is one sheet of frames in Resources). Any clip but idle may
        /// be null.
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
            var now = transform.position;
            if (placed && Time.deltaTime > 0f && (now - last).sqrMagnitude > .00002f) moveUntil = Time.time + .12f;
            placed = true;
            last = now;
            LayeredClip clip; float t; bool loop;
            if (diedAt >= 0f && death) { clip = death; t = Time.time - diedAt; loop = false; }
            else if (appear && Time.time - appearAt < Length(appear)) { clip = appear; t = Time.time - appearAt; loop = false; }
            else if (attack && Time.time - attackAt < Length(attack)) { clip = attack; t = Time.time - attackAt; loop = false; }
            else if (move && Time.time < moveUntil) { clip = move; t = Time.time; loop = true; }
            else { clip = idle; t = Time.time + GetInstanceID() * .37f; loop = true; }   // pack members out of step
            sr.sprite = clip.body[FrameAt(clip, t, loop)];
        }
    }
}
