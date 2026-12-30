using UnityEngine;
using UnityEngine.Audio;

namespace ScholayGame
{
    /// Unity's own mixer (主创 12-22): Resources/GameAudio/GameMixer.mixer. Master holds Music, Effects, Voice and UI; a voice
    /// pushes the music down by itself (a Send on Voice into Duck Volume on Music, set in the mixer window, nothing here).
    /// A sound finds its group by its file's name, so that a new cue needs nothing but its row in GameAudio.
    internal static class GameMixer
    {
        internal enum Group { Master, Music, Effects, Voice, UI }
        static readonly string[] Volumes = { "MasterVolume", "MusicVolume", "EffectsVolume", "VoiceVolume", "UiVolume" };
        static AudioMixer mixer;
        static AudioMixerGroup[] groups;

        static bool Load()
        {
            if (mixer) return true;
            mixer = Resources.Load<AudioMixer>("GameAudio/GameMixer");
            if (!mixer) { Debug.LogError("Missing game mixer"); return false; }
            groups = new AudioMixerGroup[Volumes.Length];
            foreach (var g in mixer.FindMatchingGroups("Master")) groups[(int)System.Enum.Parse<Group>(g.name)] = g;
            return true;
        }

        /// 迦翌 and the heroes' voices; clicks, pages and the 示波器's beeps; everything else.
        internal static Group Of(string sound) =>
            sound.StartsWith("voice-", System.StringComparison.Ordinal) ? Group.Voice :
            sound == "click" || sound.StartsWith("ui-", System.StringComparison.Ordinal) || sound.StartsWith("scope-", System.StringComparison.Ordinal) ? Group.UI :
            Group.Effects;

        internal static void Route(AudioSource source, Group group) { if (Load()) source.outputAudioMixerGroup = groups[(int)group]; }

        /// 0 to 1, as the sliders have it. Not before the first Start of a run: the mixer's own start would undo it.
        internal static void SetVolume(Group group, float gain)
        {
            if (Load()) mixer.SetFloat(Volumes[(int)group], gain > .0001f ? 20f * Mathf.Log10(gain) : -80f);
        }
    }
}
