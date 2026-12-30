#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    /// do fishact[&k=t3][&v=<catches>]: the hero's fishing acts in a row with the line, the float and the fish, to look at
    /// (art and sound check only: no keys, no rewards). It turns to the water once, has a false bite and an empty pull, then catches
    /// one fish after another (white, green, purple, orange, the eel king; v = only the last v of them), which lie flopping
    /// on the ground behind it. Without k at chapter 3's painted energy pool, whose two pieces (room-fish-c3b-*) are laid
    /// over the room the hero stands in: show c3b first (do roomart k=c3b). t3 (after roomart k=t3): on the ground at the
    /// quay's back edge, in the gap of its railing, the second of the four places there.
    internal sealed class FishingRehearsal : MonoBehaviour
    {
        struct Spot
        {
            internal float x, footY;                       // the hero: world x and the ground's y there
            internal float waterLeft, waterRight, waterY;  // where the float may lie
            internal float castX, far;                     // how far out it is cast, and how small things look out there
            internal bool pool;
            internal Color splash;
        }
        static readonly Spot Pool3 = new() { x = 3.7f, footY = -2.85f, waterLeft = 3f, waterRight = 6.5f, waterY = -1.5f, castX = 1.5f, far = 1f,
            pool = true, splash = new Color(.55f, 1f, .8f) };
        static readonly Spot Quay = new() { x = 26.9f, footY = -1.9f, waterLeft = 27.4f, waterRight = 28.3f, waterY = -.15f, castX = 1.15f,
            far = .75f, splash = new Color(.6f, .8f, .85f, .8f) };
        static readonly string[] Kinds = { "white", "green", "purple", "orange", "eel" };
        static readonly Vector2[] Beds = { new(-1.5f, -.7f), new(1.5f, -.9f), new(3.3f, -.75f), new(2.7f, -1.7f), new(-3.4f, -1.7f) };  // where each lands, from the hero's feet
        Spot spot;
        PlayerController hero;
        FishLine line;
        SpriteRenderer bob;
        Vector3 end, rest;
        int catches;
        System.Action<float> hang;
        float at;

        internal static bool Begin(PlayerController p, string where, int catches)
        {
            if (!p) return false;
            foreach (var old in FindObjectsByType<FishingRehearsal>(FindObjectsSortMode.None)) DestroyImmediate(old.gameObject);
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))   // the companions stand in the fish's way
                if (other != p) other.Teleport(-8.5f, other.Depth, 1f);
            p.EndFishing();
            var spot = where != null && where.StartsWith("t3") ? Quay : Pool3;
            p.Teleport(spot.x, DepthBody.DepthAt(spot.footY), 1f);
            var show = new GameObject("Fishing rehearsal").AddComponent<FishingRehearsal>();
            show.hero = p; show.spot = spot; show.catches = catches > 0 ? Mathf.Min(catches, Kinds.Length) : Kinds.Length;
            show.Build();
            if (!p.BeginFishing()) return false;
            show.StartCoroutine(show.Play());
            return true;
        }

        void Build()
        {
            if (spot.pool) Patch("room-fish-c3b-wall", 1059, 300, 1902, 699, -29);
            if (spot.pool) Patch("room-fish-c3b-floor", 1059, 699, 1902, 900, -28);
            line = FishLine.Make(transform);
            bob = Small("room-bobber", 1.1f * spot.far);
        }

        void Patch(string id, float x0, float y0, float x1, float y1, int order)
        {
            var sp = Resources.Load<Sprite>("Sprites/" + id);
            if (!sp) { Debug.LogWarning("[Fishing] no picture " + id); return; }
            var sr = new GameObject(id).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform);
            sr.sprite = sp; sr.sortingOrder = order;
            var size = new Vector2((x1 - x0) / 100f, (y1 - y0) / 100f);
            sr.transform.localScale = new Vector3(size.x / sp.bounds.size.x, size.y / sp.bounds.size.y, 1f);
            sr.transform.position = new Vector3(-9.6f + (x0 + x1) / 200f, 5.4f - (y0 + y1) / 200f, 0f)
                - Vector3.Scale(sp.bounds.center, sr.transform.localScale);
        }

        SpriteRenderer Small(string id, float size)
        {
            float w = RoomArt.Width(id, hero.Depth) * size;
            var sr = WorldUtil.Rect(transform, id, Vector3.zero, new Vector2(w, w), Color.white, hero.View.sortingOrder - 1);
            GameSprites.Use(sr, id, w);
            sr.enabled = false;
            return sr;
        }

        IEnumerator Act(FishAct act, float seconds, System.Action<float> each)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                hero.FishPose(act, t);
                at = t; hang = each;
                yield return null;
            }
            hang = null;
        }

        /// The line last, from the tip of the frame this frame draws.
        void LateUpdate() => hang?.Invoke(at);

        void Line(float slack) => line.Show(hero.FishTip, end, slack, hero.View.sortingOrder + 1);

        IEnumerator Play()
        {
            yield return new WaitForSeconds(.8f);
            rest = new Vector3(spot.x + spot.castX, spot.waterY, 0f);
            yield return Act(FishAct.Turn, hero.FishSeconds(FishAct.Turn), null);
            yield return Throw();
            yield return Act(FishAct.Wait, 1.6f, Float);
            Splash(.4f); Sound(GameAudio.Cue.FishNibble);
            yield return Act(FishAct.Nibble, hero.FishSeconds(FishAct.Nibble), t =>
            {
                end = rest + Vector3.down * (.05f * Mathf.Sin(Mathf.Clamp01(t / .35f) * Mathf.PI));
                bob.transform.position = end;
                Line(.06f);
            });
            yield return Act(FishAct.Wait, .9f, Float);
            Sound(GameAudio.Cue.FishGone);
            yield return Act(FishAct.Miss, hero.FishSeconds(FishAct.Miss), t =>
            {   // nothing on the hook: the float comes up out of the water and swings to the rod
                end = Vector3.Lerp(rest, hero.FishTip + Vector3.down * .55f, Mathf.SmoothStep(0f, 1f, t / .45f));
                bob.transform.position = end;
                Line(0f);
            });
            for (int i = Kinds.Length - catches; i < Kinds.Length; i++) yield return Catch(Kinds[i], Beds[i]);
            yield return Act(FishAct.Wait, .6f, null);
            yield return Act(FishAct.ReelIn, hero.FishSeconds(FishAct.ReelIn), null);
            hero.EndFishing();
            foreach (var sr in GetComponentsInChildren<SpriteRenderer>())
                if (sr.name.StartsWith("Fish ") && sr.name != "Fish shadow")
                {   // picked up one after another
                    lying.Remove(sr);
                    sr.enabled = false;
                    FxClip.Play("summon-poof", sr.transform.position + Vector3.up * .3f, sr.sortingOrder + 1, width: 1.2f);
                    Sound(GameAudio.Cue.FishPick);
                    yield return new WaitForSeconds(.8f);
                }
            Done = true;
        }

        internal bool Done { get; private set; }
        readonly System.Collections.Generic.List<SpriteRenderer> lying = new();
        float slap;
        void Sound(GameAudio.Cue cue, float pitch = 1f, float louder = 1f) => GameAudio.At(cue, end.x, pitch, 0f, louder);

        void Update()
        {   // the fish on the ground go on slapping it
            if (lying.Count == 0 || (slap -= Time.deltaTime) > 0f) return;
            slap = SlapSeconds;
            GameAudio.At(GameAudio.Cue.FishFlop, lying[^1].transform.position.x, 1f, 0f, .5f);
        }
        const float SlapSeconds = .9f;

        void Float(float t)
        {
            end = rest + Vector3.up * Mathf.Sin(t * 2.6f) * .02f;
            bob.transform.position = end;
            Line(.1f);
        }

        IEnumerator Throw()
        {
            float release = hero.FishMoment(FishAct.Throw, PlayerController.FishReleaseFrame);
            bob.enabled = false; bob.color = Color.white; line.Hide();
            bool cast = false;
            yield return Act(FishAct.Throw, hero.FishSeconds(FishAct.Throw) + .05f, t =>
            {
                if (!cast && t >= release - .18f) { cast = true; Sound(GameAudio.Cue.FishCast); }
                if (t < release) return;
                float k = Mathf.Clamp01((t - release) / .26f);
                end = Vector3.Lerp(hero.FishTip, rest, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * .4f;
                bob.enabled = true; bob.transform.position = end;
                Line(.1f * k);
            });
            Splash(.5f); Sound(GameAudio.Cue.FishFloat);
        }

        IEnumerator Catch(string kind, Vector2 bed)
        {
            bool king = kind == "eel";
            float x = rest.x;
            yield return Throw();
            yield return Act(FishAct.Wait, king ? 1.4f : .8f, Float);
            Splash(king ? 1.3f : .8f); Sound(GameAudio.Cue.FishBite);
            yield return Act(FishAct.Bite, king ? 1.3f : .9f, t =>
            {
                end = rest + new Vector3(Mathf.Sin(t * 21f) * .04f, -.06f + Mathf.Sin(t * 17f) * .03f, 0f);
                bob.transform.position = end;
                bob.color = new Color(1f, 1f, 1f, .75f);
                Line(0f);
            });
            bob.enabled = false;
            Sound(GameAudio.Cue.FishStrike);
            yield return Act(FishAct.Lift, hero.FishSeconds(FishAct.Lift), _ => Line(0f));
            float splash = 0f, creak = 0f;
            yield return Act(FishAct.Fight, hero.FishSeconds(FishAct.Fight) * (king ? 2f : 1f), t =>
            {
                float pull = Mathf.PerlinNoise(t * 1.1f, 3f) - .5f;
                end = new Vector3(Mathf.Clamp(x + .35f + pull * 1.5f, spot.waterLeft, spot.waterRight), spot.waterY - .03f, 0f);
                if (t >= creak) { creak = t + 1.3f; Sound(GameAudio.Cue.FishFight); }
                if (t > splash) { splash = t + .45f; Splash(king ? .8f : .45f); }
                Line(0f);
            });

            // out of the water on the line, over the hero's head, and down behind it
            var fish = new GameObject("Fish " + kind).AddComponent<SpriteRenderer>();
            fish.transform.SetParent(transform);
            if (ActorLighting.SharedMaterial) fish.sharedMaterial = ActorLighting.SharedMaterial;   // it lies in the room's light
            float footY = spot.footY + bed.y, depth = DepthBody.DepthAt(footY), near = DepthBody.Scale(depth), flight = king ? .75f : .55f, length = king ? 4.4f : 1.3f;
            float leave = hero.FishMoment(FishAct.Land, PlayerController.FishOutFrame), over = hero.FishMoment(FishAct.Land, PlayerController.FishOverFrame);
            var down = new Vector3(spot.x + bed.x, footY, 0f);
            Vector3 from = end, top = default;
            bool wet = true, lies = false;
            fish.enabled = false;
            yield return Act(FishAct.Land, Mathf.Max(hero.FishSeconds(FishAct.Land), over + flight), t =>
            {
                if (t < leave) { Line(0f); return; }
                if (wet)
                {
                    wet = false; fish.enabled = true;
                    Splash(king ? 2f : 1.1f); Sound(GameAudio.Cue.FishOut, king ? .8f : 1f, king ? 1.2f : 1f);
                    FxClip.Loop(fish, $"fish-{kind}-hang", king ? 14f : 18f);
                    fish.sortingOrder = hero.View.sortingOrder + 2;
                }
                if (t < over)
                {
                    float k = (t - leave) / (over - leave);
                    // its tail just out of the water at first, then up over the head
                    top = end = Vector3.Lerp(from + Vector3.up * length * spot.far, new Vector3(spot.x + .1f, spot.footY + (king ? 4.6f : 2.6f), 0f), k);
                    fish.transform.localScale = Vector3.one * Mathf.Lerp(spot.far, near, k);
                    fish.transform.position = end;
                    Line(0f);
                    return;
                }
                if (lies) return;
                float f = Mathf.Clamp01((t - over) / flight);
                if (f < 1f)
                {   // the mouth leads up, the tail swings round: flat by the time it lands
                    end = Vector3.Lerp(top, down, f) + Vector3.up * Mathf.Sin(f * Mathf.PI) * .8f;
                    fish.transform.SetPositionAndRotation(end, Quaternion.Euler(0f, 0f, 80f * f));
                    line.Hide();   // it is off the hook as soon as it is over the head
                    return;
                }
                lies = true; lying.Add(fish); slap = SlapSeconds;
                GameAudio.At(GameAudio.Cue.FishFlop, down.x, king ? .85f : 1f);
                line.Hide();
                fish.transform.SetPositionAndRotation(down, Quaternion.identity);
                fish.transform.localScale = Vector3.one * near;
                fish.sortingOrder = DepthBody.Order(depth);
                FxClip.Loop(fish, $"fish-{kind}-flop");
                FxClip.Play("hop-dust", down, fish.sortingOrder - 1, width: king ? 3.4f : 1.5f, tint: new Color(.6f, .7f, .68f, .7f));
                var shade = new GameObject("Fish shadow").AddComponent<SpriteRenderer>();
                shade.transform.SetParent(transform);
                shade.sprite = SceneAmbience.Soft;
                shade.color = new Color(.015f, .025f, .022f, ContactShadow.Dark);
                shade.sortingOrder = fish.sortingOrder - 2;
                shade.transform.position = down;
                shade.transform.localScale = new Vector3((king ? 5.6f : 1.9f) * near / shade.sprite.bounds.size.x, (king ? .55f : .3f) * near / shade.sprite.bounds.size.y, 1f);
            });
        }

        void Splash(float width) => FxClip.Play("water-splash", end, hero.View.sortingOrder - 1, width: width * spot.far, tint: spot.splash);

        void OnDestroy() { if (hero) { hero.EndFishing(); } }
    }
}
#endif
