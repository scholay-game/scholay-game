#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    // Load a supplied campaign.json through the lobby, rest in camp, resume via the real door,
    // and check that the save resolves to the expected room and stable reward identity.
    internal sealed class SchoolCheckpointPlaytest : MonoBehaviour
    {
        string expected;
        int receipt;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-school-checkpoint");
            if (i < 0 || i + 2 >= args.Length || FindAnyObjectByType<SchoolCheckpointPlaytest>()) return;
            if (Array.IndexOf(args, "-scholayDataPath") < 0 || !File.Exists(CampaignState.SavePath))
            { Debug.LogError("[SchoolCheckpoint] needs an isolated campaign fixture"); Application.Quit(1); return; }
            var probe = new GameObject("School checkpoint playtest").AddComponent<SchoolCheckpointPlaytest>();
            DontDestroyOnLoad(probe.gameObject);
            probe.expected = args[i + 1];
            probe.receipt = int.Parse(args[i + 2]);
        }

        void Require(bool condition, string label)
        {
            if (condition) return;
            Debug.LogError("[SchoolCheckpoint] FAIL " + label);
            Application.Quit(1);
            throw new InvalidOperationException(label);
        }

        void CheckRandomRoom(CampaignState state)
        {
            var previous = state.ChosenSchoolBranch;
            var route = state.Route();
            Require(route.Rooms[route.Next] == (previous ?? NodeKind.RandomRoom), "map preserves the checkpoint before entry");
            // The player is running on an isolated fixture. Block only its atomic writer's temp file,
            // keeping the campaign itself readable. A failed crossing must leave the same checkpoint.
            string writePath = CampaignState.SavePath + ".tmp";
            Directory.CreateDirectory(writePath);
            try
            {
                Require(!state.Advance() && state.step == 1 && state.ChosenSchoolBranch == previous, "failed save rolls back the room draw");
            }
            finally { Directory.Delete(writePath); }

            Require(state.Advance() && state.step == 2, "entering the exit advances to the encounter");
            var actual = state.CurrentNode();
            Require(actual.kind == NodeKind.Elite || actual.kind == NodeKind.Fun, "random destination belongs to the school pool");
            if (previous.HasValue) Require(previous.Value == actual.kind, "pre-update destination kept");
            var onDisk = JsonUtility.FromJson<CampaignState>(File.ReadAllText(CampaignState.SavePath));
            Require(onDisk.step == 2 && onDisk.CurrentNode().room == actual.room && onDisk.ChosenSchoolBranch == actual.kind,
                "reopened checkpoint keeps the room actually entered");
            var revealed = onDisk.Route();
            Require(revealed.Rooms[revealed.Current] == actual.kind && revealed.Rooms[revealed.Next] == NodeKind.Boss,
                "revealed room leads directly to the boss");
            Debug.Log($"[SchoolCheckpoint] upper exit saved {actual.room}; old destination={previous}; failed save retried");
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            yield return null;
            LanMenu.StartSolo(0);
            yield return PlaytestReadiness.Room(Campaign.HubRoom);
            var camp = FindAnyObjectByType<LevelDirector>();
            var state = CampaignState.Current;
            Require(state.restingAtCamp, "existing checkpoint retained on lobby entry");
            camp.Player.Teleport(LevelDirector.ExitX, 1.2f, 1f);
            yield return PlaytestReadiness.Room(expected, camp);
            var room = FindAnyObjectByType<LevelDirector>();
            Require(state.RewardStep == receipt, $"reward key {state.RewardStep}, expected {receipt}");
            Require(!state.restingAtCamp && state.Route().Rooms[state.Route().Current] == room.Node.kind,
                "map identifies the loaded room");
            if (state.FirstChapterPracticeRoom) CheckRandomRoom(state);
            Debug.Log($"[SchoolCheckpoint] PASS {expected} reward={receipt} loaded={room.Node.kind}");
            Application.Quit(0);
        }
    }
}
#endif
