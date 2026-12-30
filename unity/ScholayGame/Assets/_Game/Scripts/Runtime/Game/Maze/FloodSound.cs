using UnityEngine;

namespace ScholayGame
{
    /// 第 3 章水位的声音: the water coming in sounds quietly from the first of it and louder as it rises (flood-rise, a
    /// loop), and once as it reaches the line (flood-line). Follows MazeFlood on every machine, as World/FloodWater does
    /// for the picture; nothing of it travels.
    sealed class FloodSound : MonoBehaviour
    {
        bool atLine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            var go = new GameObject("Flood sound") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<FloodSound>();
        }

        void Update()
        {
            bool rising = MazeFlood.Now == MazeFlood.Phase.Rising;
            float p = rising ? MazeFlood.Progress : 0f;
            GameAudio.Bed(GameAudio.Cue.FloodRise, rising && p > .02f && p < 1f ? Mathf.Lerp(.3f, 1f, p) : 0f);
            if (rising && p >= 1f) { if (!atLine) { atLine = true; GameAudio.Play(GameAudio.Cue.FloodLine); } }
            else if (!rising || p < .9f) atLine = false;
        }
    }
}
