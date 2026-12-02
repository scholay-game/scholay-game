using UnityEngine;

namespace ScholayGame
{
    // The drawn sweep and impact strips are registered to the actor's feet, including facing.
    public sealed class BuckMeleeEffect : MonoBehaviour
    {
        SpriteRenderer target;
        LayeredClip strip;
        PlayerController owner;
        bool isWave;
        float age;
        Sprite[] library;   // the library animation that replaces the drawn strip (FxClip "buck-" + strip id), if any
        float seconds;

        internal void Play(SpriteRenderer renderer, LayeredClip clip, PlayerController player, bool wave)
        {
            target = renderer;
            strip = clip;
            owner = player;
            isWave = wave;
            var lib = FxClip.Get("buck-" + clip.id);
            if (lib != null)
            {
                library = lib.frames;
                seconds = (wave ? .45f : clip.FrameCount * .055f) * lib.spawnLife;
                // the drawn wave was scaled up to 5.6 times its small ring; the library rings already spread across the whole
                // frame, so a smaller fixed scale ends at about the same size
                if (wave) transform.localScale = Vector3.one * 3.4f;
            }
            ShowFrame(0);
        }

        void Update()
        {
            if (!owner || !owner.IsAlive || owner.Def?.id != "gorilla") { Destroy(gameObject); return; }
            age += Time.deltaTime;
            if (library != null)
            {
                if (age >= seconds) { Destroy(gameObject); return; }
                target.sprite = library[Mathf.Min(library.Length - 1, (int)(age / seconds * library.Length))];
                target.sortingOrder = owner.Body.SortingOrder + 6;
                return;
            }
            int frame = isWave ? (age < .09f ? 0 : age < .18f ? 1 : age < .32f ? 2 : 3) : (int)(age / .055f);
            if (frame >= strip.FrameCount || (isWave && age >= .45f)) { Destroy(gameObject); return; }
            ShowFrame(frame);
        }

        void ShowFrame(int frame)
        {
            if (library != null) { target.sprite = library[0]; target.sortingOrder = owner.Body.SortingOrder + 6; return; }
            target.sprite = strip.body[frame];
            target.sortingOrder = owner.Body.SortingOrder + 6;
            if (isWave) transform.localScale = Vector3.one * (frame == 0 ? .45f : frame == 1 ? 1f : frame == 2 ? 2.5f : 5.6f);
        }
    }
}
