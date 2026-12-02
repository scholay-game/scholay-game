using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// Weapon-lab player on the DNF-style depth floor: walk left/right and up/down (depth),
    /// fire horizontally along the current depth line (hold to auto-fire), reload.
    /// Keyboard: WASD / arrows move, J fires, R reloads.  Gamepad: left stick, West (X/□) or RT fires, North (Y/△) reloads.
    [RequireComponent(typeof(LayeredCharacterView), typeof(DepthBody))]
    public class LabShooterController : MonoBehaviour
    {
        public WeaponFeel feel = new WeaponFeel();
        public float moveSpeed = 3.2f;
        [Tooltip("Depth units per second when walking up/down (DNF: slower than sideways).")]
        public float depthSpeed = 1.8f;
        [Range(0, 1)] public float speedWhileFiring = 0.45f;
        public float minX = -8.5f, maxX = 8.5f;
        [Tooltip("Hold fire without input (used by the automated playtest).")]
        public bool autoFire;
        [Tooltip("Move without input (used by the automated playtest). x = sideways, y = depth.")]
        public Vector2 autoMove;

        public int Ammo { get; private set; }
        public bool Reloading => reloadLeft > 0;
        public float ReloadProgress => feel.reloadSeconds > 0 ? 1f - reloadLeft / feel.reloadSeconds : 1f;
        public int ShotsFired { get; private set; }
        public DepthBody Body => body;

        LayeredCharacterView view;
        DepthBody body;
        float cooldown, reloadLeft, kick, seqTime;
        int seqIndex = -1;
        float facing = 1f;

        void Awake()
        {
            view = GetComponent<LayeredCharacterView>();
            body = GetComponent<DepthBody>();
            Ammo = feel.ammo;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return; // frozen by hit-stop

            ReadInput(out var move, out bool fireHeld, out bool reloadPressed);

            // movement: x sideways, y = depth (up on the stick walks into the screen)
            float slow = seqIndex >= 0 ? speedWhileFiring : 1f;
            if (Mathf.Abs(move.x) > 0.2f) facing = Mathf.Sign(move.x);
            body.x = Mathf.Clamp(body.x + move.x * moveSpeed * slow * dt, minX, maxX);
            body.depth = Mathf.Clamp(body.depth + move.y * depthSpeed * slow * dt, DepthBody.MinDepth, DepthBody.MaxDepth);
            var s = transform.localScale;
            s.x = Mathf.Abs(s.x) * facing;
            transform.localScale = s;
            body.Sync();
            view.sortingOrder = body.SortingOrder;

            // timers
            cooldown -= dt;
            if (reloadLeft > 0)
            {
                reloadLeft -= dt;
                if (reloadLeft <= 0) Ammo = feel.ammo;
            }
            if (reloadPressed) StartReload();
            if (fireHeld || autoFire) TryFire();

            // fire animation sequence
            if (seqIndex >= 0)
            {
                seqTime += dt * 1000f;
                if (seqTime >= feel.fireFrameMs[seqIndex])
                {
                    seqTime = 0;
                    seqIndex++;
                    if (seqIndex >= feel.fireFrames.Length) seqIndex = -1;
                }
            }
            view.frame = seqIndex >= 0 ? feel.fireFrames[seqIndex] : 0;

            // weapon recoil decays back; during reload the weapon is tipped up as feedback
            kick *= Mathf.Pow(0.0004f, dt);
            view.kickNear = view.kickFar = Reloading ? 35f * Mathf.Sin(ReloadProgress * Mathf.PI) : kick;
            view.Apply();
        }

        void ReadInput(out Vector2 move, out bool fire, out bool reload)
        {
            move = autoMove; fire = false; reload = false;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1;
                fire |= kb.jKey.isPressed;
                reload |= kb.rKey.wasPressedThisFrame;
            }
            var gp = Gamepad.current;
            if (gp != null)
            {
                move += gp.leftStick.ReadValue();
                fire |= gp.buttonWest.isPressed || gp.rightTrigger.isPressed;
                reload |= gp.buttonNorth.wasPressedThisFrame;
            }
            move = Vector2.ClampMagnitude(move, 1f);
        }

        public void StartReload()
        {
            if (Reloading || Ammo >= feel.ammo) return;
            reloadLeft = feel.reloadSeconds;
        }

        public bool TryFire()
        {
            if (Reloading || cooldown > 0) return false;
            if (Ammo <= 0) { StartReload(); return false; }

            Ammo--;
            ShotsFired++;
            cooldown = feel.fireInterval;

            // Locked rule: horizontal shooting along the current depth line. The muzzle kick is
            // visual; the shot leaves from the resting muzzle position and flies straight ahead.
            body.Sync();
            view.frame = 0;
            view.kickNear = view.kickFar = 0;
            view.Apply();
            var muzzle = view.MuzzleWorld();
            if (muzzle.HasValue)
            {
                Bullet.Spawn(muzzle.Value, facing, body.depth, feel);
                Fx.MuzzleFlash(muzzle.Value, facing > 0 ? 0f : 180f, body.SortingOrder + 8);
            }

            seqIndex = 0;
            seqTime = 0;
            view.frame = feel.fireFrames[0];
            kick = feel.recoilKickDegrees;
            view.kickNear = kick;
            view.Apply();

            GameFeel.Shake(feel.shakeOnFire, feel.shakeTime);
            body.x = Mathf.Clamp(body.x - facing * feel.bodyPushback, minX, maxX);
            return true;
        }
    }
}
