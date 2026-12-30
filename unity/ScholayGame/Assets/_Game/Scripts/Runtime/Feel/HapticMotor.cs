using System;
using System.Collections.Generic;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using UnityEngine;

namespace ScholayGame
{
    /// The motor itself, by the system's own fine haptics: Core Haptics (Plugins/iOS/ScholayHaptics.mm) and Android's VibrationEffect.
    /// A phone that has neither stays still. The system's own switch for vibration stands over both.
    internal static class HapticMotor
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int ScholayHapticsAble();
        [DllImport("__Internal")] static extern void ScholayHapticsPlay(int kind, float[] beats, int count, float power);
        [DllImport("__Internal")] static extern void ScholayHapticsStop();
        static bool? able;
        static readonly Dictionary<Buzz, float[]> packed = new();
        internal static bool Able => able ??= ScholayHapticsAble() == 1;
        internal static void Play(Haptics.Feel feel, float power)
        {
            if (!Able) return;
            if (!packed.TryGetValue(feel.kind, out var data))
            {
                data = new float[feel.beats.Length * 4];
                for (int i = 0; i < feel.beats.Length; i++)
                { var b = feel.beats[i]; data[i * 4] = b.at; data[i * 4 + 1] = b.length; data[i * 4 + 2] = b.strength; data[i * 4 + 3] = b.sharp; }
                packed[feel.kind] = data;
            }
            ScholayHapticsPlay((int)feel.kind, data, feel.beats.Length, power);
        }
        internal static void Stop() { if (able == true) ScholayHapticsStop(); }
#elif UNITY_ANDROID && !UNITY_EDITOR
        static bool looked, fine, taps;
        static AndroidJavaObject motor, use;
        static AndroidJavaClass effects;
        static readonly Dictionary<int, AndroidJavaObject> made = new();

        internal static bool Able { get { if (!looked) Look(); return motor != null; } }

        static void Look()
        {
            looked = true;
            try
            {
                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                int api = version.GetStatic<int>("SDK_INT");
                if (api < 26) return;
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                var found = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                if (found == null || !found.Call<bool>("hasVibrator")) return;
                fine = found.Call<bool>("hasAmplitudeControl");
                taps = api >= 31 && found.Call<bool>("areAllPrimitivesSupported", new[] { Click, Thud, Light });
                effects = new AndroidJavaClass("android.os.VibrationEffect");
                if (api >= 33)
                {
                    using var kinds = new AndroidJavaClass("android.os.VibrationAttributes");
                    use = kinds.CallStatic<AndroidJavaObject>("createForUsage", 19);   // USAGE_MEDIA: games and films, under the system's own slider
                }
                else
                {
                    using var builder = new AndroidJavaObject("android.media.AudioAttributes$Builder");
                    using var game = builder.Call<AndroidJavaObject>("setUsage", 14);   // USAGE_GAME
                    use = game.Call<AndroidJavaObject>("build");
                }
                motor = found;
            }
            catch (Exception e) { motor = null; Debug.LogWarning("[haptics] " + e.Message); }
        }

        const int Click = 1, Thud = 2, Light = 7;   // VibrationEffect.Composition.PRIMITIVE_*

        internal static void Play(Haptics.Feel feel, float power)
        {
            if (!Able) return;
            try
            {
                int step = Mathf.Clamp(Mathf.CeilToInt(power * 8f), 1, 8), key = (int)feel.kind * 16 + step;
                if (!made.TryGetValue(key, out var effect)) made[key] = effect = Make(feel, step / 8f);
                motor.Call("vibrate", effect, use);
            }
            catch (Exception e) { motor = null; Debug.LogWarning("[haptics] " + e.Message); }
        }

        static AndroidJavaObject Make(Haptics.Feel feel, float power)
        {
            if (taps && Array.TrueForAll(feel.beats, b => b.length <= 0f))
            {   // taps alone: the maker's own, crisper than a timed pulse
                var row = effects.CallStatic<AndroidJavaObject>("startComposition"); float at = 0f;
                foreach (var b in feel.beats)
                {
                    using var same = row.Call<AndroidJavaObject>("addPrimitive", b.sharp < .2f ? Thud : b.strength < .45f ? Light : Click,
                        Mathf.Clamp01(b.strength * power * (b.strength < .45f ? 2f : 1f)), Mathf.Max(0, Mathf.RoundToInt((b.at - at) * 1000f)));
                    at = b.at + .02f;
                }
                return row.Call<AndroidJavaObject>("compose");
            }
            // ten milliseconds a step: how hard the motor goes in each
            var level = new int[Mathf.CeilToInt(feel.Length * 100f) + 1];
            foreach (var b in feel.beats)
            {
                int from = Mathf.RoundToInt(b.at * 100f), count = b.length > 0f ? Mathf.RoundToInt(b.length * 100f) : b.sharp > .6f ? 1 : 2;
                if (!fine && b.length > 0f) count = Mathf.Max(2, Mathf.RoundToInt(count * power * .5f));   // on or off only: shorter instead of softer
                for (int i = 0; i < count && from + i < level.Length; i++)
                    level[from + i] = Mathf.Max(level[from + i], Mathf.Clamp(Mathf.RoundToInt(255f * b.strength * power * (b.length > 0f ? 1f - .8f * i / count : 1f)), 1, 255));
            }
            var times = new long[level.Length]; Array.Fill(times, 10L);
            if (!fine) for (int i = 0; i < level.Length; i++) if (level[i] > 0) level[i] = 255;
            return effects.CallStatic<AndroidJavaObject>("createWaveform", times, level, -1);
        }

        internal static void Stop() { try { motor?.Call("cancel"); } catch (Exception) { } }
#else
        internal static bool Able => false;
        internal static void Play(Haptics.Feel feel, float power) { }
        internal static void Stop() { }
#endif
    }
}
