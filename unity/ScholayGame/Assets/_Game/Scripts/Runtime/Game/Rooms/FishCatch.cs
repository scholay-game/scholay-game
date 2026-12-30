using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// What the anglers landed (主创 12-20「吊出来后在地上扑腾，捡起来就直接兑换奖励」): pulled out of the water over the hero's
    /// head, then flopping on the floor until its own angler walks over it (FunFishing.Take). The judge's list, the same on
    /// every machine; it goes with the room, as every drop does. The fish are the clips fish-<white|green|purple|orange>-hang and -flop, a king's
    /// with its own name (fish.json art; game-assets/fish-pixellab); a 宝物 is the chest of the slider.
    internal sealed class FishCatch : MonoBehaviour
    {
        internal const int Box = 5, RoomBox = 6;
        internal const float FlySeconds = .75f;
        /// The -flop clips: 18 frames at 13 a second, the belly slaps the floor on the fifth.
        const float SlapAt = 4f / 13f, FlopLoop = 18f / 13f;

        /// One catch on the floor. kind: 0–4 the fish's size (FishTier), 5 a 宝物, 6 the one with the room's own piece.
        [Serializable]
        internal sealed class Lying
        {
            public int id, seat, kind, funds, track;
            /// Where it lies; where it left the water; the angler's place; when it leaves the water and when it is let go over the
            /// angler's head (seconds after it was landed).
            public float x, depth, fromX, overX, overY, leave, over;
            [NonSerialized] internal float age;
        }

        sealed class View { internal Transform root; internal FloorShade shadow; internal SpriteRenderer back; internal string art; internal float length = 1.3f; internal bool outside, down, fish; internal float slapIn; internal Vector3 top; }

        internal FunFishing owner;
        readonly Dictionary<int, View> views = new();
        readonly HashSet<int> seen = new();
        readonly List<int> gone = new();

        View Make(Lying c)
        {
            var go = new GameObject("Catch " + c.id);
            go.transform.SetParent(transform);
            var v = new View { root = go.transform, fish = c.kind < Box };
            if (c.kind >= Box)
            {
                v.back = new GameObject("Body").AddComponent<SpriteRenderer>();
                v.back.transform.SetParent(v.root, false);
                v.back.sprite = Resources.Load<Sprite>("Sprites/fishing-chest");   // the one seen in the slider
                v.back.transform.localScale = Vector3.one * .52f / v.back.sprite.bounds.size.x;
                if (ActorLighting.SharedMaterial) v.back.sharedMaterial = ActorLighting.SharedMaterial;
            }
            else
            {
                var track = FunFishing.Tracks[Mathf.Clamp(c.track, 0, FunFishing.Tracks.Length - 1)];
                bool king = c.kind == (int)FishTier.King && !string.IsNullOrEmpty(track.art);
                v.art = king ? track.art : c.kind switch { 0 => "white", 1 => "green", 2 => "purple", _ => "orange" };
                if (king) v.length = track.length;
                v.back = new GameObject("Body").AddComponent<SpriteRenderer>();
                v.back.transform.SetParent(v.root, false);
                if (ActorLighting.SharedMaterial) v.back.sharedMaterial = ActorLighting.SharedMaterial;   // in the room's light
            }
            if (Leftward(c)) v.back.transform.localScale = new Vector3(-1f, 1f, 1f);   // the lit material does not know flipX
            v.back.enabled = false;
            v.shadow = FloorShade.New(transform, "Catch shadow");   // every machine draws the catch itself, and its shadow with it
            v.shadow.Parts.Add(v.back);
            return v;
        }

        /// Thrown to the angler's left its tail swings to the left, so it lies the other way round.
        static bool Leftward(Lying c) => c.kind < Box && c.x < c.overX;

        /// Where the line holds what this seat is pulling out right now; null when nothing hangs on it.
        internal Vector3? Mouth(int seat)
        {
            foreach (var c in owner.lying)
                if (c.seat == seat && c.kind < Box && c.age < c.over) return c.age < c.leave || !views.TryGetValue(c.id, out var v) ? owner.Water(c.fromX) : v.root.position;
            return null;
        }

        void LateUpdate()
        {
            if (!owner) return;
            seen.Clear();
            foreach (var c in owner.lying)
            {
                seen.Add(c.id);
                if (!views.TryGetValue(c.id, out var v)) views[c.id] = v = Make(c);
                c.age += Time.deltaTime;
                float near = DepthBody.Scale(c.depth), ground = DepthBody.ScreenY(c.depth);
                v.shadow.gameObject.SetActive(c.age > c.over);
                if (c.age < c.leave) continue;
                bool fish = c.kind < Box, huge = c.kind == (int)FishTier.King;
                var w = owner.Water(c.fromX);
                if (!v.outside)
                {   // out of the water: only now is it seen what it is; 怪鱼 and 鱼王 with a bigger splash and a heavier sound
                    v.outside = true; v.back.enabled = true;
                    if (fish) FxClip.Loop(v.back, $"fish-{v.art}-hang", huge ? 14f : 18f);
                    v.top = w;
                    bool rare = c.kind is (int)FishTier.Odd or (int)FishTier.King;
                    if (fish && c.age < c.leave + .5f)
                    {
                        FxClip.Play("water-splash", w, FunFishing.WaterOrder + 4, width: rare ? 2f : 1.1f);
                        GameAudio.At(GameAudio.Cue.FishOut, c.fromX, rare ? .7f : 1f);
                    }
                }
                float f = Mathf.Clamp01((c.age - c.over) / FlySeconds), turn = 0f, size = 1f;
                Vector3 at;
                if (c.age < c.over)
                {   // on the line: its tail just out of the water at first, then up over the head
                    float k = (c.age - c.leave) / Mathf.Max(.01f, c.over - c.leave), far = DepthBody.Scale(owner.EdgeSpot.y);
                    v.top = at = Vector3.Lerp(w + Vector3.up * (fish ? v.length * far : .2f), new Vector3(c.overX + .1f, c.overY + Mathf.Max(2.6f, v.length + .2f), 0f), k);
                    size *= Mathf.Lerp(far, near, k);
                }
                else if (f < 1f)
                {   // let go: the mouth leads, the tail swings round, flat by the time it lands
                    // and lies where it is going to flop: the mouth half a length off the spot, half a body off the ground
                    float side = Leftward(c) ? -1f : 1f;
                    var end = fish ? new Vector3(c.x - side * v.length * near / 2f, ground + v.length * .12f, 0f) : new Vector3(c.x, ground, 0f);
                    at = Vector3.Lerp(v.top, end, f) + Vector3.up * Mathf.Sin(f * Mathf.PI) * .8f;
                    turn = (c.x < c.overX ? -86f : 86f) * f;
                    size *= near;
                }
                else
                {
                    if (!v.down)
                    {
                        v.down = true;
                        if (fish) FxClip.Loop(v.back, $"fish-{v.art}-flop");
                        if (fish) GameAudio.At(GameAudio.Cue.FishFlop, c.x, huge ? .8f : 1f);
                        else GameAudio.At(GameAudio.Cue.Land, c.x, 1.15f, 0f, .7f);
                        v.slapIn = SlapAt;
                        FxClip.Play("hop-dust", new Vector3(c.x, ground, 0f), DepthBody.Order(c.depth) - 1, width: (fish ? v.length : 1.3f) * .9f, tint: new Color(.6f, .7f, .68f, .6f));
                    }
                    else if (fish && (v.slapIn -= Time.deltaTime) <= 0f) { v.slapIn += FlopLoop; GameAudio.At(GameAudio.Cue.FishFlop, c.x, huge ? .8f : 1f, 0f, .45f); }
                    at = new Vector3(c.x, ground + (fish ? 0f : .22f), 0f);
                    size *= near;
                }
                v.root.SetPositionAndRotation(at, Quaternion.Euler(0f, 0f, turn));
                v.root.localScale = Vector3.one * size;
                float wide = (fish ? v.length * .8f : .5f) * near;
                if (c.age > c.over) v.shadow.Say(new Vector2(c.x, ground), Mathf.Max(0f, at.y - ground - (fish ? 0f : .22f)), wide * FloorShadow.Wide, FloorShadow.Flat, wide);
                v.back.sortingOrder = f < 1f ? RoomArt.Order(DepthBody.MinDepth) + 40 : DepthBody.Order(c.depth);
            }
            if (views.Count == seen.Count) return;
            gone.Clear();
            foreach (int id in views.Keys) if (!seen.Contains(id)) gone.Add(id);
            foreach (int id in gone)
            {
                var v = views[id];
                if (v.fish && v.down) GameAudio.At(GameAudio.Cue.FishPick, v.root.position.x);
                if (v.shadow) Destroy(v.shadow.gameObject);
                Destroy(v.root.gameObject);
                views.Remove(id);
            }
        }
    }
}
