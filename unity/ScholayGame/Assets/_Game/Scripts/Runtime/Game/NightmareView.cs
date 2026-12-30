using UnityEngine;

namespace ScholayGame
{
    /// 食梦貘's nightmare as every machine shows it by itself: the picture turned over left to right once (the picture only: the
    /// keys keep their directions, the panels stay readable), and every sound drawn out. It ends by its own clock whatever
    /// becomes of the boss, so nobody is left in it.
    [DefaultExecutionOrder(200)]
    internal sealed class NightmareView : MonoBehaviour
    {
        const string Wire = "world.nightmare";
        const float Drag = .66f;   // how slow the sounds are
        [System.Serializable] struct Frame { public int epoch; public float seconds; }

        static NightmareView showing;
        float left; Camera cam; Transform panels; float panelsX;
        internal static bool On => showing && showing.left > 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Listen() { showing = null; LanSession.Message -= Heard; LanSession.Message += Heard; }
        static void Heard(int sender, string kind, string json)
        {
            if (kind != Wire || LanSession.IsHost || sender != 0 || !LanSession.InGame) return;
            var f = JsonUtility.FromJson<Frame>(json);
            if (f.epoch == LanSession.RoomEpoch) Show(Mathf.Clamp(f.seconds, 0f, 8f));
        }

        /// 0: over at once.
        internal static void Begin(float seconds)
        {
            Show(seconds);
            if (LanWorld.HostWorld) LanSession.Broadcast(Wire, JsonUtility.ToJson(new Frame { epoch = LanSession.RoomEpoch, seconds = seconds }));
        }
        static void Show(float seconds)
        {
            var main = Camera.main;
            if (seconds <= 0f) { if (showing) showing.Over(); return; }
            if (!main) return;
            if (!showing) showing = main.gameObject.AddComponent<NightmareView>();
            showing.cam = main; showing.left = seconds; showing.enabled = true; GameAudio.Drawl = Drag;
        }

        void LateUpdate()
        {
            if ((left -= Time.deltaTime) <= 0f) { Over(); return; }
            cam.ResetProjectionMatrix();
            var flip = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));
            cam.projectionMatrix = flip * cam.projectionMatrix;
            if (!panels) { var fit = FindFirstObjectByType<HudFit>(); if (fit) panels = fit.transform; }
            if (panels) { var s = panels.localScale; panelsX = Mathf.Abs(s.x); panels.localScale = new Vector3(-panelsX, s.y, s.z); }
        }
        void Over()
        {
            left = 0f; GameAudio.Drawl = 1f; enabled = false;
            if (cam) cam.ResetProjectionMatrix();
            if (panels) { var s = panels.localScale; panels.localScale = new Vector3(Mathf.Abs(s.x), s.y, s.z); }
        }
        void OnDestroy() { GameAudio.Drawl = 1f; if (showing == this) showing = null; }
    }
}
