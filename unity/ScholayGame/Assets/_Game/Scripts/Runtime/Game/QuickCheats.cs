using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// Two hidden test keys for the playtest kits (主创 12-21: 「连续按5下触发」, then 「F2 和 F3吧」 so F1 keeps the panel).
    /// Unlike DevMode they are compiled into release builds, so a playtest kit has them too; Enabled is the one switch that
    /// takes them out again.
    ///   F2 five times within 1.5 s: lock this player's health (no damage, no knockdown); five more unlock it.
    ///   F3 five times within 1.5 s: +500 经费 for this player.
    /// Other keys pressed in between don't break the count; F2 and F3 count apart. On a Mac laptop hold fn for the F keys.
    /// In the editor and Development Builds DevMode still reads each press (F2 hit boxes, F3 speed); after the fifth the
    /// hit boxes and the speed go back to what they were before the first press of the five.
    /// Feedback without words: a short sound, the health bar flashes and turns amber while locked, the 经费 counter bumps.
    /// In co-op each player only changes their own hero: a guest asks the host (world.cheat), the host locks that seat
    /// and pays it like any other 经费 for that seat; the seat's HUD row carries the lock back (SeatHud.locked).
    [DefaultExecutionOrder(-1100)]   // before DevMode (-1000), which reads the same keys one press at a time
    public sealed class QuickCheats : MonoBehaviour
    {
        /// The switch: false before a public release and the keys do nothing anywhere (a host also refuses guests).
        public const bool Enabled = true;
        public const int Presses = 5, Funds = 500;
        public const float Window = 1.5f;

        /// Locked health: solo, and each co-op seat as the host keeps it.
        internal static bool SoloLock;
        internal static readonly bool[] SeatLock = new bool[4];

        readonly float[][] pressed = { new float[Presses], new float[Presses] };
        readonly int[] count = new int[2];
        bool guestLockShown;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        bool hitboxesBefore; float speedBefore = 1f; int restore = -1;   // DevMode's single-press effects to put back
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Enabled || Application.isBatchMode) return;
            var go = new GameObject("QuickCheats");
            DontDestroyOnLoad(go);
            go.AddComponent<QuickCheats>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { SoloLock = false; Array.Clear(SeatLock, 0, SeatLock.Length); }

        /// Does the hero take no damage? (PlayerController.TakeHit / ApplyDamage)
        internal static bool Locked(PlayerController p) =>
            Enabled && p && (p.LanSeat >= 0 ? p.LanSeat < SeatLock.Length && SeatLock[p.LanSeat] : SoloLock);

        /// Is this machine's own hero locked, as its HUD should show it?
        internal static bool LocalLocked => Enabled && (LanSession.InGame ? LanWorld.LocalSeatHud?.locked ?? false : SoloLock);

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f2Key.wasPressedThisFrame && Counted(0)) Fire(0);
            if (kb.f3Key.wasPressedThisFrame && Counted(1)) Fire(1);
            // a guest hears and sees the lock once the host has taken it
            if (LanSession.InGame && !LanSession.IsHost)
            {
                bool now = LanWorld.LocalSeatHud?.locked ?? false;
                if (now != guestLockShown) { guestLockShown = now; LockFeedback(now); }
            }
            else guestLockShown = false;
        }

        /// Records a press; true on the fifth within the window.
        bool Counted(int key)
        {
            float t = Time.unscaledTime;
            var times = pressed[key];
            int n = count[key];
            if (n > 0 && t - times[0] > Window)
            {   // drop the presses that fell out of the window
                int keep = 0;
                for (int i = 0; i < n; i++) if (t - times[i] <= Window) times[keep++] = times[i];
                n = keep;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (n == 0) { if (key == 0) hitboxesBefore = Dev.ShowHitboxes; else speedBefore = Dev.TimeScale; }   // DevMode hasn't read it yet
#endif
            times[n++] = t;
            if (n < Presses) { count[key] = n; return false; }
            count[key] = 0;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            restore = key;   // after DevMode's Update this frame
#endif
            return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void LateUpdate()
        {
            if (restore == 0) Dev.ShowHitboxes = hitboxesBefore;
            else if (restore == 1 && DevMode.Instance) DevMode.SetSpeed(speedBefore);
            restore = -1;
        }
#endif

        internal static void Fire(int key)   // also the checks' way in (batch players have no keyboard)
        {
            string what = key == 0 ? "lock" : "funds";
            if (LanSession.InGame)
            {
                if (LanSession.IsHost) Apply(0, what);
                else
                {
                    LanSession.SendHost("world.cheat", JsonUtility.ToJson(new Ask { what = what }));
                    if (key == 1) FundsFeedback();   // the lock waits for the host (Update)
                }
                return;
            }
            var hero = RunState.Current?.Player;
            if (!hero) return;   // not in a run (title, lobby)
            if (key == 0) { SoloLock = !SoloLock; LockFeedback(SoloLock); }
            else { RunState.Current.AddCurrency(Funds); FundsFeedback(); }
        }

        [Serializable] sealed class Ask { public string what; }

        /// The host: a guest's world.cheat (LanWorld.Receive).
        internal static void Receive(int seat, string json)
        {
            if (!Enabled) return;
            var a = JsonUtility.FromJson<Ask>(json);
            if (a != null) Apply(seat, a.what);
        }

        static void Apply(int seat, string what)
        {
            if (seat < 0 || seat >= SeatLock.Length) return;
            if (what == "lock")
            {
                SeatLock[seat] = !SeatLock[seat];
                if (seat == 0) LockFeedback(SeatLock[0]);
            }
            else if (what == "funds")
            {
                var hero = LanWorld.ForSeat(seat);
                var run = hero ? RunState.For(hero) : null;
                if (run == null) return;
                run.AddCurrency(Funds);   // the seat's own 经费, as a pickup would pay it
                if (seat == 0) FundsFeedback();
            }
        }

        static void LockFeedback(bool on)
        {
            GameAudio.Play(on ? GameAudio.Cue.ShieldAbsorb : GameAudio.Cue.UiBack);
            LevelHud.FlashHealth();
        }

        static void FundsFeedback()
        {
            GameAudio.Play(GameAudio.Cue.Bounty);
            LevelHud.BumpFunds();
        }
    }
}
