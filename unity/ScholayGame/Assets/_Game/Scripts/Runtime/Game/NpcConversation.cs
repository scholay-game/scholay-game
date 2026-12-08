using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    // None: a story NPC (interlude rooms, the meerkat children) nobody talks to. Tapir stays in the list for the LAN
    // numbering but no longer lives in the camp. Merchant: the mute tribe trader of a cleared elite room (gestures only).
    internal enum Resident { None, Tapir, Lookout, Scout, Merchant }

    // One local interaction prompt: E talks and trades, F gets on and off vehicles and mounts (lead, 2026-12-05); a
    // gamepad's LT does whichever is shown. Vehicles in LAN are operated by the host.
    internal sealed class NpcConversation : MonoBehaviour
    {
        LevelDirector level;
        NpcIdle target;
        int line = -1, chatterSeed;
        float pendingTap = -1;
        string interactionHint;
        Vector3 interactionLabelPosition;
        GUIStyle bubble;
        void Awake() => level = GetComponent<LevelDirector>();

        bool LocalPosition(out Vector2 position)
        {
            position = default;
            if (LanMenu.BlocksInput || (level.Story && level.Story.Showing)) return false;
            if (LanSession.InGame)
            {
                if (LanWorld.StoryVisible || !LanWorld.TrySeatState(LanSession.LocalSeat, out var at, out var hp, out _) ||
                    hp <= 0 || at.z > .25f) return false;
                position = new Vector2(at.x, at.y);
                return true;
            }
            var player = level.Player;
            if (!player || !player.IsAlive || player.Body.height > .25f) return false;
            position = new Vector2(player.X, player.Depth);
            return true;
        }

        internal static NpcIdle Nearest(Vector2 position)
        {
            NpcIdle closest = null;
            float best = 1f;
            foreach (var npc in NpcIdle.Residents)
            {
                if (npc.Role != Resident.Lookout && npc.Role != Resident.Scout) continue;
                float dx = (npc.Body.x - position.x) / 1.85f;
                float dy = (npc.Body.depth - position.y) / 1.2f;
                float distance = dx * dx + dy * dy;
                if (distance <= best) { best = distance; closest = npc; }
            }
            return closest;
        }

        void Update()
        {
            bool available = LocalPosition(out var at);
            interactionHint = available ? (LanSession.InGame ? LanWorld.LocalVehicleHint : RhinoMachines.InteractionHint(level.Player)) : null;
            var key = Keyboard.current?.eKey;
            var pad = Gamepad.current?.leftTrigger;
            bool pressed = key?.wasPressedThisFrame == true || pad?.wasPressedThisFrame == true;
            bool ride = Keyboard.current?.fKey.wasPressedThisFrame == true || pad?.wasPressedThisFrame == true;
            if (!string.IsNullOrEmpty(interactionHint))
            {
                Select(null);
                interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f + LocalLift());   // above a hero standing in a car
                if (ride && !LanSession.InGame) RhinoMachines.TryInteract(level.Player);
                return;
            }
            if (available && Merchant.Near(at))
            {   // the trader gestures: one panel to sell and buy resources
                Select(null);
                interactionHint = "E 交易";
                interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f);
                if (pressed) LanMenu.OpenMerchant(level);
                return;
            }
            var near = available ? Nearest(at) : null;
            if (near != target) Select(near);
            if (!target)
            {
                if (available && !LanSession.InGame)
                {
                    interactionHint = OnF(YamiPracticeCombat.RideHint(level.Player) ?? WizardPractice.RideHint(level.Player));
                    if (!string.IsNullOrEmpty(interactionHint))
                    {
                        interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f);
                        if (ride && !YamiPracticeCombat.TryRide(level.Player)) WizardPractice.TryRide(level.Player);
                        return;
                    }
                }
                if (available && CampTrainingRange.InHeroSwitchZone(level.Player))
                {
                    interactionHint = "E 切换试炼角色";
                    interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f);
                    if (pressed) LanMenu.OpenPracticeHeroPicker(level);
                }
                return;
            }
            if (pressed)
            {
                // Where a resident and fallen ally overlap, a tap talks and a hold rescues.
                if (LanSession.InGame && LanWorld.DownedAllyNearby(at)) pendingTap = Time.unscaledTime;
                else Advance();
            }
            if (pendingTap >= 0 && (key?.wasReleasedThisFrame == true || pad?.wasReleasedThisFrame == true))
            {
                if (Time.unscaledTime - pendingTap < .35f) Advance();
                pendingTap = -1;
            }
        }

        // The practice mounts (YamiPracticeSpirits, WizardPractice.Forms) still write their prompts with E; mounts are on F.
        static string OnF(string hint) => hint != null && hint.StartsWith("E ") ? "F" + hint.Substring(1) : hint;

        float LocalLift() => LanSession.InGame ? LanWorld.SeatLift(LanSession.LocalSeat) : level.Player ? level.Player.Body.seatLift : 0f;

        void Select(NpcIdle resident)
        {
            if (target) target.SetTalking(false);
            target = resident;
            line = -1;
            pendingTap = -1;
        }

        void OnDisable() => Select(null);

        void Advance()
        {
            line = line < 1 ? line + 1 : -1;
            chatterSeed = Random.Range(0, 997);
            target.SetTalking(line >= 0);
            if (line == 0 && !LanSession.InGame) level.Player.InteractPose();
            GameAudio.Play(GameAudio.Cue.Click);
        }

        // The meerkats do not speak: their bubbles hold sounds only and no name (planning/剧情脚本.md, 营地).
        string Words() => LevelDirector.MeerkatWords(target.Role, line, chatterSeed);

        void OnGUI()
        {
            bool hasHint = !string.IsNullOrEmpty(interactionHint);
            if ((!hasHint && !target) || LanMenu.BlocksInput || !Camera.main) return;
            if (bubble == null)
            {
                bubble = new GUIStyle(GUI.skin.box) {
                    font = LanWorld.HudFont, fontSize = 18, alignment = TextAnchor.MiddleCenter,
                    wordWrap = true, padding = new RectOffset(12, 12, 6, 6)
                };
            }
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            if (scale <= 0) return;
            var head = Camera.main.WorldToScreenPoint(hasHint ? interactionLabelPosition : target.Body.GroundPoint + Vector3.up * 2.25f);
            if (head.z <= 0) return;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = line < 0 ? 235 : 420;
            float height = line < 0 ? 38 : 102;
            float x = Mathf.Clamp(head.x / scale - width / 2, 8, Screen.width / scale - width - 8);
            float y = Mathf.Clamp((Screen.height - head.y) / scale - height, 8, Screen.height / scale - height - 8);
            string pad = Gamepad.current != null ? " / LT" : "", hint = "E" + pad;
            string message = hasHint ? KeyLabel(interactionHint, pad) : line < 0 ? $"{hint}  逗逗狐獴" :
                $"{Words()}\n{hint}  {(line == 0 ? "继续" : "结束")}";
            GUI.Box(new Rect(x, y, width, height), message, bubble);
            GUI.matrix = old;
        }

        // "F 上车" -> "F / LT  上车"
        static string KeyLabel(string prompt, string pad) =>
            prompt.Length > 2 && prompt[1] == ' ' && (prompt[0] == 'E' || prompt[0] == 'F') ? prompt[0] + pad + "  " + prompt.Substring(2) : prompt;
    }
}
