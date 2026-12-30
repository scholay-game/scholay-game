using UnityEngine;

namespace ScholayGame
{
    /// 麻醉针's sleep over the enemy's head as a picture, not 「Zz」 (the lead 12-18, 清点 装22): the bubble swells and shrinks
    /// (sleep-bubble-0 → 1 → 2 → 1, 0.35 s a frame) and follows the head until the enemy wakes, falls or dies.
    internal sealed class SleepBubble : MonoBehaviour
    {
        static readonly int[] Loop = { 0, 1, 2, 1 };
        const float Frame = .35f, Width = .42f;
        static Sprite[] frames;
        Enemy foe;
        SpriteRenderer sr;
        float left, age;

        internal static int Shown { get; private set; }   // for the checks

        internal static void Over(Enemy foe, float seconds)
        {
            frames ??= new[] { GameSprites.Get("sleep-bubble-0"), GameSprites.Get("sleep-bubble-1"), GameSprites.Get("sleep-bubble-2") };
            if (!foe || !frames[0]) return;
            var go = new GameObject("SleepBubble");
            var b = go.AddComponent<SleepBubble>();
            b.foe = foe; b.left = seconds;
            b.sr = go.AddComponent<SpriteRenderer>();
            b.sr.sprite = frames[0];
            b.sr.sortingOrder = 4000;
            go.transform.localScale = Vector3.one * (Width / Mathf.Max(.01f, frames[0].bounds.size.x));
            b.Place();
            Shown++;
        }

        void Place() => transform.position = foe.Center + new Vector3(.25f * foe.visualScale, foe.bodyHeight * foe.visualScale * .62f + .3f, 0f);

        void Update()
        {
            left -= Time.deltaTime; age += Time.deltaTime;
            if (!foe || !foe.Alive || left <= 0f || foe.State != EnemyState.Stun) { Destroy(gameObject); return; }
            Place();
            sr.sprite = frames[Loop[(int)(age / Frame) % Loop.Length]] ?? frames[0];
        }
    }
}
