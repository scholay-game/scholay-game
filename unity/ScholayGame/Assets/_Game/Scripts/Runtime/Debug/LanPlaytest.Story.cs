#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario story` (剧情在局内演): the opening in the camp (1-0) over the real LAN session. A line stays until everyone has
    // read it; it goes on when the one who has not read it drops out; player 1, killed by the script and started again,
    // finds the scene at the line the others are at; every guest shows the host's line all along; one player asking to skip skips nothing,
    // everyone asking ends the scene, and the camp is theirs on every machine.
    public sealed partial class LanPlaytest
    {
        int storyStep, storyLines;
        float storyAt;
        string storyWas, storyTold;
        readonly string[] storyShown = new string[4];   // the host: the line each guest says it shows

        static string StoryNow(LevelDirector level) => !LanWorld.StoryVisible || !level.Story ? "" : LanSession.IsHost ? level.Story.CurrentKey ?? "" : level.Story.RemoteKey;

        void HandleStory(int sender, string kind, string payload)
        {
            if (kind == "qa/story-at" && LanSession.IsHost) storyShown[sender] = payload;
            else if (kind == "qa/story-read" && sender == 0 && !LanSession.IsHost && !payload.StartsWith(LanSession.LocalSeat + "|")) LanWorld.TestConfirmStory();
            else if (kind == "qa/story-skip" && sender == 0 && !LanSession.IsHost) LanWorld.SkipStory();
            else if (kind == "qa/story-done" && sender == 0 && !LanSession.IsHost) Pass();
        }

        void StoryStep(int step, float now, string words)
        {
            storyStep = step; storyAt = now;
            Debug.Log("[LanTest] story: " + words);
        }

        /// From the first picture of the camp on, scene or not.
        void StoryWatch(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level || !level.Story || !LanWorld.Ready) return;
            string key = StoryNow(level);
            if (!LanSession.IsHost)
            {
                if (key == storyTold && now < storyAt + 1f) return;
                storyTold = key; storyAt = now;
                LanSession.SendHost("qa/story-at", key);
                return;
            }
            var story = level.Story;
            bool alike = LanSession.Slots.All(s => !s.online || s.seat == 0 || storyShown[s.seat] == key);
            int one = QuitSeat(1);
            switch (storyStep)
            {
                case 0:   // the first line, read by the host only
                    if (!story.Reading || !alike) { if (now - storyAt > 60f && storyAt > 0f) Fail($"story: no line on every machine: {key} / {string.Join(" ", storyShown)}"); if (storyAt == 0f) storyAt = now; return; }
                    storyWas = key; LanWorld.TestConfirmStory();
                    StoryStep(1, now, "only the host has read " + key);
                    return;
                case 1:
                    if (key != storyWas) { Fail($"story: {storyWas} went on to {key} before everyone had read it"); return; }
                    if (now - storyAt < 2f) return;
                    LanSession.Broadcast("qa/story-read", "");
                    StoryStep(2, now, "now the guests have too");
                    return;
                case 2:   // the next line: everyone but player 1
                    if (key == storyWas) { if (now - storyAt > 4f) Fail("story: everyone has read " + key + " and it stays"); return; }
                    if (!story.Reading || !alike) { if (now - storyAt > 30f) Fail($"story: no second line on every machine: {key} / {string.Join(" ", storyShown)}"); return; }
                    storyWas = key; LanWorld.TestConfirmStory(); LanSession.Broadcast("qa/story-read", one + "|");
                    StoryStep(3, now, "all but player 1 have read " + key);
                    return;
                case 3:
                    if (key != storyWas) { Fail($"story: {storyWas} went on without player 1"); return; }
                    if (now - storyAt < 2f) return;
                    StoryStep(4, now, "drop player 1 now");
                    return;
                case 4:
                    if (QuitOnline(1)) { if (now - storyAt > 40f) Fail("story: player 1 did not drop"); storyLines = 0; return; }
                    if (storyLines == 0) { storyLines = 1; storyAt = now; storyShown[one] = null; }
                    if (key == storyWas) { if (now - storyAt > 4f) Fail("story: player 1 is gone and " + key + " still waits for it"); return; }
                    StoryStep(5, now, "went on without it");
                    Debug.Log("[LanTest] story: bring player 1 back");
                    return;
                case 5:   // back, at the line the others are at
                    if (!QuitOnline(1) || !story.Reading || !alike) { if (now - storyAt > 90f) Fail($"story: player 1 is back at {(one < 0 ? "?" : storyShown[one])}, the host at {key}"); return; }
                    storyLines = 0; storyWas = null;
                    StoryStep(6, now, "player 1 is back at " + key);
                    return;
                case 6:   // a few lines together
                    if (key == storyWas || !story.Reading || !alike) { if (now - storyAt > 30f) Fail($"story: stuck after {storyWas}: {key} / {string.Join(" ", storyShown)}"); return; }
                    if (storyLines == 4)
                    {
                        if (!story.Skippable) { if (now - storyAt > 30f) Fail("story: the scene cannot be skipped"); return; }
                        storyWas = key; LanWorld.SkipStory();
                        StoryStep(7, now, "only the host wants to skip at " + key);
                        return;
                    }
                    storyLines++; storyWas = key; storyAt = now;
                    LanWorld.TestConfirmStory(); LanSession.Broadcast("qa/story-read", "");
                    return;
                case 7:
                    if (key != storyWas) { Fail($"story: one player skipped {storyWas} for everyone (now {key})"); return; }
                    if (now - storyAt < 2f) return;
                    LanSession.Broadcast("qa/story-skip", "");
                    StoryStep(8, now, "now everyone does");
                    return;
                case 8:
                    if (key != "" || !alike) { if (now - storyAt > 15f) Fail($"story: skipped, and still shown: {key} / {string.Join(" ", storyShown)}"); return; }
                    if (now - storyAt < 3f) return;   // (nothing comes after it)
                    if (!LanProgress.Campaign.Seen("1-0")) { Fail("story: the skipped scene is not kept as seen"); return; }
                    if (!level.Player || level.Player.IsAlive == false) { Fail("story: the host has no hero in the camp"); return; }
                    StoryStep(9, now, "the camp is everyone's");
                    LanSession.Broadcast("qa/story-done", "");
                    Pass();
                    return;
            }
        }
    }
}
#endif
