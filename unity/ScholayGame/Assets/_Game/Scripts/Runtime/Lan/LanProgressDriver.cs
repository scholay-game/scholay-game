using System;
using UnityEngine;

namespace ScholayGame
{
    public sealed class LanProgressDriver : MonoBehaviour
    {
        static LanProgressDriver instance;
        internal static void Ensure()
        {
            if (instance || !Application.isPlaying) return;
            var go = new GameObject("LAN party rewards");
            DontDestroyOnLoad(go); instance = go.AddComponent<LanProgressDriver>();
        }
        void Update()
        {
            if (LanSession.InGame) LanProgress.Tick();
            else LanProgress.RefreshSoloSkills();
        }
        void OnGUI()
        {
            if (LanSession.Active && LanSession.InGame && !LanMenu.BlocksInput)
                LanProgress.DrawRewards();
        }
    }

    public static partial class LanProgress
    {
        [Serializable] sealed class ProgressUpdate { public int epoch; public string voyage; }

        static float nextFlush, nextSaveRetry;
        internal static void Tick()
        {
            if (active == null) return;
            OfferSavedRoll();
            if (!LanSession.IsHost) return;
            float now = Time.unscaledTime;
            if (blocked)
            {
                if (now >= nextSaveRetry) { nextSaveRetry = now + 2f; Commit(); }
                return;
            }
            foreach (var m in Roster)
            {
                if (!Online(m) || m.run == null || !m.run.Player || !m.run.Player.IsAlive) continue;
                var body = m.run.Player.Body;
                if (body.height > .6f) continue;
                var soul = m.run.Dropped;
                if (soul != null && soul.room == NodeKey && Nearby(body, soul.x, soul.depth))
                    m.run.Recover();
            }
            if (dirty && now >= nextFlush)
            {
                nextFlush = now + .15f;
                ImportLocalReceipts();
                PushInventory();
            }
        }

        static void PushInventory()
        {
            try
            {
                LanSession.Broadcast("party-inventory", JsonUtility.ToJson(new ProgressUpdate {
                    epoch=LanSession.RoomEpoch, voyage=MakeSnapshot() }));
                dirty = false;
            }
            catch (Exception e) { dirty = true; Debug.LogWarning("[LAN] inventory sync will retry: " + e.Message); }
        }

        static bool Nearby(DepthBody b,float x,float depth) =>
            Mathf.Abs(b.x-x) < .7f && Mathf.Abs(b.depth-depth) < .45f;

        static void Receive(int seat,string kind,string payload)
        {
            if (kind == "party-study" && LanSession.IsHost)
            {
                if (payload != null && payload.Length <= 4096) StudyRequestFrom(seat, JsonUtility.FromJson<StudyRequest>(payload));
            }
            else if (!LanSession.IsHost && kind == "party-inventory")
            {
                var update = JsonUtility.FromJson<ProgressUpdate>(payload);
                if (update != null && update.epoch == LanSession.RoomEpoch) ApplySnapshot(update.voyage);
            }
        }

        static void WorldLabel(float x,float depth,float height,string text,Color color)
        {
            var cam = Camera.main;
            if (!cam) return;
            var p = cam.WorldToScreenPoint(new Vector3(x,DepthBody.FloorY+depth*DepthBody.DepthToScreen+height,0));
            if (p.z < 0) return;
            var bg = GUI.backgroundColor;
            GUI.backgroundColor = color;
            GUI.Box(new Rect(p.x-54,Screen.height-p.y-21,108,23),text);
            GUI.backgroundColor = bg;
        }

        internal static void DrawRewards()
        {
            var m = LocalMember;
            if (m == null || !Camera.main || !LanWorld.Ready || LanWorld.StoryVisible) return;
            if (!string.IsNullOrEmpty(LastError)) GUI.Box(new Rect(15,120,Mathf.Min(Screen.width-30,480),34),LastError);
            if (m.soul != null && m.soul.room == NodeKey)
                WorldLabel(m.soul.x,m.soul.depth,.35f,"我的魂包 · "+m.soul.amount,Color.yellow);
        }
    }
}
