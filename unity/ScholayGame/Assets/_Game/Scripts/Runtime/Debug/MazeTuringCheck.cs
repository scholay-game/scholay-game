#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// 第 4 章图灵房「答过」on data only: the answer is kept with the run, so a party that leaves the game and comes
    /// back is not asked again (it could be paid the reward again, 12-22). Checks, for 50 seeds:
    /// 1. a fresh chapter 4 is not answered, and has a room for the test;
    /// 2. once noted, the answer is there after the save's round trip (JSON out and in), and the layout's other marks
    ///    and doors come back the same;
    /// 3. it is noted once only (the reward is paid on the first note);
    /// 4. the mark is not taken for a trigger room's or Onezi's;
    /// 5. the next chapter's maze starts unanswered.
    /// Run: tools/unity exec ScholayGame.MazeTuringCheck.Run   (prints STATUS OK / STATUS FAILED)
    public static class MazeTuringCheck
    {
        public static string Report { get; private set; } = "";

        public static void Run()
        {
            var sb = new StringBuilder();
            int fails = 0, rooms = 0;
            void Fail(string s) { if (fails++ < 20) sb.AppendLine("FAIL " + s); }
            DesignData.Reload();
            for (uint i = 1; i <= 50; i++)
            {
                uint seed = i * 2654435761u | 1u;
                var s = new CampaignState { chapter = MazeTuring.Chapter, mazeSeed = seed };
                s.StartMaze(MazeTuring.Chapter);
                if (MazeTuring.Answered(s)) Fail($"seed {seed}: a fresh chapter is answered already");
                string cell = MazeTuring.Cell(s);
                if (cell != null) rooms++;
                s.Layout.used.Add("t@" + (cell ?? "0,0"));
                if (!MazeTuring.NoteAnswered(s)) Fail($"seed {seed}: the first answer was not noted");
                if (MazeTuring.NoteAnswered(s)) Fail($"seed {seed}: the answer was noted twice (the reward would be paid twice)");
                string json = JsonUtility.ToJson(s);
                var back = JsonUtility.FromJson<CampaignState>(json);
                if (!MazeTuring.Answered(back)) Fail($"seed {seed}: the answer is gone after the save's round trip");
                if (MazeTuring.NoteAnswered(back)) Fail($"seed {seed}: after the round trip the answer can be noted (and paid) again");
                if (JsonUtility.ToJson(back.Layout) != JsonUtility.ToJson(s.Layout)) Fail($"seed {seed}: the layout came back changed");
                if (MazeTriggerRoom.Ended(back, MazeTuring.Mark) || back.Layout.used.FindAll(u => u.StartsWith("t@", System.StringComparison.Ordinal)).Count != 1
                    || back.Layout.used.Exists(u => u.StartsWith(MazeOnezi.Mark, System.StringComparison.Ordinal)))
                    Fail($"seed {seed}: the mark reads as another trigger's ({string.Join(" ", back.Layout.used)})");
                back.ResetMaze(newRun: false);
                if (MazeTuring.Answered(back)) Fail($"seed {seed}: the next chapter's maze starts answered");
            }
            sb.AppendLine($"turing: 50 runs, {rooms} with a room for the test");
            if (rooms == 0) Fail("no run has a room for the test");
            sb.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAILED ({fails})");
            Report = sb.ToString();
            Debug.Log("[MazeTuringCheck]\n" + Report);
        }
    }
}
#endif
