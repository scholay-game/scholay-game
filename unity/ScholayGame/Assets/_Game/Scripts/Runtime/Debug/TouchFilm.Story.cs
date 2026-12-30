#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace ScholayGame
{
    /// A scene by one finger (do touch k=story[:<dir>], in a solo room, on glass): a thumb that was down before it began skips
    /// nothing, no button of the fight stands over it, a tap turns one line, a finger held skips the rest.
    sealed partial class TouchFilm
    {
        IEnumerator Tells(string dir)
        {
            var level = LevelHud.Level; var story = level ? level.Story : null;
            var scene = StoryScript.Main ? StoryScript.Main.Scene("1-1") : null;
            if (!story || scene == null) { Debug.LogError("[TouchFilm] FAIL story: no room or no scene"); yield break; }
            showDots = true; failed = 0;
            while (story.Showing) { story.Skip(); yield return null; }
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime) yield return null;

            int thumb = Down("Stick");
            for (float t = 0; t < .4f; t += Time.unscaledDeltaTime) yield return null;
            Say(TouchPad.Fighting, "story: the buttons are there before it");
            story.Play(scene);
            for (float t = 0; t < 3f; t += Time.unscaledDeltaTime) yield return null;
            Say(story.CurrentScene == scene.id && !StoryStage.Log.Contains("!skip " + scene.id), "story: a thumb already on the stick skips nothing");
            Say(!TouchPad.Fighting, "story: the buttons are gone");
            Up(thumb);

            for (int line = 0; line < 3; line++)
            {
                for (float t = 0; t < 40f && !story.Reading; t += Time.unscaledDeltaTime) yield return null;
                for (float t = 0; t < .6f; t += Time.unscaledDeltaTime) yield return null;
                if (dir.Length > 0) { ScreenCapture.CaptureScreenshot($"{dir}/line-{line}.png"); yield return null; yield return null; }
                int before = story.Shown; string was = story.CurrentKey;
                int id = Down(new Vector2(Screen.width * (.2f + .3f * line), Screen.height * .45f));
                for (float t = 0; t < .09f; t += Time.unscaledDeltaTime) yield return null;
                Up(id); yield return null; yield return null;
                Say(story.Shown == before + 1, $"story: a tap turns {was} (+{story.Shown - before})");
            }

            for (float t = 0; t < 40f && !story.Reading; t += Time.unscaledDeltaTime) yield return null;
            int held = Down(new Vector2(Screen.width * .5f, Screen.height * .5f));
            for (float t = 0; t < .9f; t += Time.unscaledDeltaTime) yield return null;
            if (dir.Length > 0) ScreenCapture.CaptureScreenshot($"{dir}/skip.png");
            Say(story.CurrentScene == scene.id, "story: a short hold does not skip yet");
            for (float t = 0; t < .8f; t += Time.unscaledDeltaTime) yield return null;
            Say(story.CurrentScene != scene.id && StoryStage.Log.Contains("!skip " + scene.id), "story: a finger held skips the scene");
            Up(held);
            for (int i = 0; i < 3 && story.Showing; i++)
            {   // its achievement still shows, and a tap puts it away
                for (float t = 0; t < .6f; t += Time.unscaledDeltaTime) yield return null;
                int id = Down(new Vector2(Screen.width * .5f, Screen.height * .5f));
                for (float t = 0; t < .09f; t += Time.unscaledDeltaTime) yield return null;
                Up(id);
            }
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime) yield return null;
            Say(!story.Showing && TouchPad.Fighting, "story: over, and the buttons are back");
            Debug.Log($"[TouchFilm] story {(failed == 0 ? "PASS" : "FAIL " + failed)}");
        }
    }
}
#endif
