using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    // None: a story NPC (interlude rooms, the meerkat children) nobody talks to. Tapir stays in the list for the LAN
    // numbering but no longer lives in the camp. Merchant: the mute tribe trader of a cleared elite room (gestures only).
    internal enum Resident { None, Tapir, Lookout, Scout, Merchant, Chief }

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
        // the piece of gear the prompt is about (GearPlate in place of the plain plate)
        GearCard piece;
        bool pieceLive, piecePaid, pieceKeyed;
        int piecePrice;
        (string id, string q, string hero, GearBag bag, int version) cardOf;
        GearCard card;

        /// GearCard.Of lists everything worn, so it is asked again only for another piece or once a bag has changed.
        void About(GearOwned o, bool live, int price = -1, bool paid = true, bool keyed = true)
        {
            var bag = GearMaze.Mine;
            var now = (o.item.id, o.q, LanMenu.HeroHere, bag, GearBag.Version);
            if (card == null || !cardOf.Equals(now)) { cardOf = now; card = GearCard.Of(o, bag, LanMenu.HeroHere); }
            piece = card; pieceLive = live; piecePrice = price; piecePaid = paid; pieceKeyed = keyed;
        }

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

        /// The piece on the floor this machine's hero stands at (null: none), whether it is its own (another's: look, no key)
        /// and whether its bag has room (full: the key greyed). For the gear plate (GearCard.Of with GearMaze.Mine); the
        /// prompt over the hero is this frame's.
        internal static GearOwned FloorPiece { get; private set; }
        internal static bool FloorPieceMine { get; private set; }
        internal static bool FloorPieceRoom { get; private set; }

        void Update()
        {
            FloorPiece = null;
            bool available = LocalPosition(out var at);
            piece = null;
            interactionHint = available ? (LanSession.InGame ? LanWorld.LocalVehicleHint : RhinoMachines.InteractionHint(level.Player)) : null;
            // co-op: the piece on the floor in this seat's reach, as the host saw it (GearField.HintFor)
            bool lanPiece = GearField.FromHint(interactionHint, out var floorPiece, out bool pieceMine, out bool pieceRoom);
            if (lanPiece) interactionHint = null;
            bool pressed = KeyBinds.Down(GameKey.Interact), ride = KeyBinds.Down(GameKey.Ride);
            if (!string.IsNullOrEmpty(interactionHint))
            {
                Select(null);
                interactionLabelPosition = Floor.Point(at.x, at.y, (LanSession.InGame ? Mathf.Max(2.45f, LanWorld.SeatMeterHeight(LanSession.LocalSeat) + .25f) : 2.45f) + LocalLift());   // above a hero standing in a car, or a mount's head
                if (ride && !LanSession.InGame) RhinoMachines.TryInteract(level.Player);
                return;
            }
            // 空投箱 (主创 12-22): F beside one's own opens it (co-op: F reaches the host, LanWorld); LT takes a piece in reach first
            bool crate = available && !LanSession.InGame && level.GearFloor && level.GearFloor.CanOpen(level.Player);
            if (crate && ride && (!pressed || !level.GearFloor.PieceNear(level.Player, out _, out bool own, out _) || !own))
            {
                Select(null);
                level.GearFloor.OpenAt(level.Player);
                return;
            }
            if (available && (lanPiece || !LanSession.InGame && level.GearFloor && level.GearFloor.PieceNear(level.Player, out floorPiece, out pieceMine, out pieceRoom)))
            {   // 按 E 捡 (主创 12-21): a piece on the floor; the key only for one's own with room in the bag (co-op: E reaches the host, LanWorld)
                Select(null);
                FloorPiece = floorPiece; FloorPieceMine = pieceMine; FloorPieceRoom = pieceRoom;
                interactionHint = GearField.Prompt(floorPiece, pieceMine, pieceRoom);
                About(floorPiece, pieceMine && pieceRoom, keyed: pieceMine);   // another's piece: look only, no key
                interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f);
                if (pressed && !LanSession.InGame) level.GearFloor.TakeAt(level.Player);
                return;
            }
            if (crate)
            {
                Select(null);
                interactionHint = "F";   // the key alone
                interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f);
                return;
            }
            var alarm = available ? FireAlarmTriggers.AlarmSpot() : null;
            if (alarm != null && FireAlarmTriggers.Near(alarm.Value, at))
            {   // 第 1 章火警 (迷宫变换): co-op heroes pull it through their E on the host (LanWorld)
                Select(null);
                interactionHint = "E";   // the key alone: the alarm on the wall says the rest
                interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f);
                if (pressed && !LanSession.InGame) FireAlarmTriggers.Interact(level.Player);
                return;
            }
            string turing = available ? MazeTuring.Hint(at) : null;
            if (turing != null)
            {   // 第 4 章图灵测试房: name a booth the machine (co-op heroes through their E on the host, LanWorld)
                Select(null);
                interactionHint = turing;
                interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f);
                if (pressed && !LanSession.InGame) MazeTuring.Interact(level.Player);
                return;
            }
            string said = null;
            var prop = available ? RoomProp.At(at, LanSession.InGame ? null : level.Player, out said) : null;
            if (prop && prop.Shown(said) == null) prop = null;   // a sign that only told: it says nothing now
            if (prop)
            {   // a room's thing (第 7 阶段房间线: the 挑战房 signs …); co-op heroes' E reaches the host (LanWorld)
                Select(null);
                interactionHint = prop.Shown(said);
                interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f);
                if (pressed && (prop.Local || !LanSession.InGame) && said.StartsWith("E ")) prop.Use(at, level.Player);
                return;
            }
            string stall = available && level.GearStall ? level.GearStall.Hint(at) : null;
            if (stall != null)
            {   // the stall: buy where the shelf stands, no panel
                Select(null);
                interactionHint = stall;
                if (level.GearStall.PieceAt(at, out int price) is { } ware) About(ware, LevelHud.LocalCurrency >= price, price, LevelHud.LocalCurrency >= price, KeyFirst(stall));
                interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f);
                if (pressed) level.GearStall.Use(at, level.Player);
                return;
            }
            if (available && CampChief.Near(at))
            {   // 老狐獴族长: 肖莱币 for the camp's next level
                Select(null);
                interactionHint = CampChief.Hint;
                interactionLabelPosition = Floor.Point(at.x, at.y, 2.45f);
                if (pressed) CampChief.Use();
                return;
            }
            if (available && Merchant.Near(at))
            {   // the trader gestures: one panel to sell and buy resources
                Select(null);
                interactionHint = "E [funds]";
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
                        interactionLabelPosition = Floor.Point(at.x, at.y, Mathf.Max(2.45f, level.Player.MeterHeight + .25f) + level.Player.Body.seatLift);   // over the mount's head, or their own up on it
                        if (ride && !YamiPracticeCombat.TryRide(level.Player)) WizardPractice.TryRide(level.Player);
                        return;
                    }
                }
                return;
            }
            if (pressed)
            {
                // Where a resident and fallen ally overlap, a tap talks and a hold rescues.
                if (LanSession.InGame && LanWorld.DownedAllyNearby(at)) pendingTap = Time.unscaledTime;
                else Advance();
            }
            if (pendingTap >= 0 && !KeyBinds.Held(GameKey.Interact))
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

        void LateUpdate()
        {   // 触屏: the 互动 button stands only where it does something
            if (!TouchPad.Live || LanMenu.BlocksInput) return;
            if (piece != null ? pieceKeyed : target || KeyFirst(interactionHint) || interactionHint == RhinoMachines.QuietHint && interactionHint != null ||
                LanSession.InGame && LocalPosition(out var at) && LanWorld.DownedAllyNearby(at)) TouchPad.Offer();
        }

        void OnGUI()
        {
            bool hasHint = !string.IsNullOrEmpty(interactionHint);
            if (interactionHint == RhinoMachines.QuietHint) return;   // aboard for a while: F works, its cap is put away
            if ((!hasHint && !target) || LanMenu.BlocksInput || !Camera.main || StonePlate.Scale <= 0f) return;
            var foot = Camera.main.WorldToScreenPoint(hasHint ? interactionLabelPosition : target.Body.GroundPoint + Vector3.up * 2.25f);
            if (foot.z <= 0f) return;
            if (piece != null) { GearPlate.Draw(piece, foot, pieceKeyed && !TouchPad.InUse ? KeyName('E') : null, pieceLive, piecePrice, piecePaid); return; }
            // a meerkat: the E key alone to come up, then its sounds and the key under them (no 「逗逗狐獴」「继续」「结束」, 第五张清单)
            if (!TouchPad.InUse || hasHint && !(KeyFirst(interactionHint) && After(interactionHint).Length == 0)) DrawPlate(foot, hasHint ? interactionHint : "E");
            if (!hasHint && line >= 0) StonePlate.Say(foot + Vector3.up * (StonePlate.Height + 4f) * StonePlate.Scale, Words(), 420f, 18);
        }

        // ------------------------------------------------------------------ the stone plate (StonePlate; its art is image2's)
        // The key's cell, then the words: text and icons ([sprite] tokens, PromptArt). A prompt without a leading key
        // (nothing can be done about it now) shows the words alone.
        const int WordSize = 18;

        // the key as it stands on what the player holds (K, the melee key, is Y on a gamepad)
        static string KeyName(char key) => KeyBinds.OfLetter(key) is { } k ? KeyBinds.Name(k, PadInHand.Now) : key.ToString();

        static void DrawPlate(Vector3 foot, string prompt)
        {
            bool keyed = KeyFirst(prompt);
            string words = keyed ? After(prompt) : prompt;
            keyed &= !TouchPad.InUse;   // the button itself has come up
            string key = keyed ? KeyName(prompt[0]) : null;
            var was = GUI.matrix; GUI.matrix = Matrix4x4.identity;
            float lead = keyed ? StonePlate.Edge + StonePlate.KeyWidth(key) : StonePlate.Edge + 4f;
            float width = words.Length == 0 ? lead + StonePlate.Edge : lead + (keyed ? 7f : 0f) + PromptArt.Width(words, WordSize) + StonePlate.Edge + 4f;
            var r = StonePlate.Over(foot, new Vector2(width, StonePlate.Height));
            StonePlate.Prompt(r);
            StonePlate.Plate(r);
            if (keyed) StonePlate.Key(r.x + StonePlate.Edge, r.y + (StonePlate.Height - StonePlate.KeyHeight) / 2f, key);
            PromptArt.Draw(new Rect(r.x + lead + (keyed ? 7f : 0f), r.y, r.width, r.height), words, WordSize, StonePlate.Ink);
            GUI.matrix = was;
        }

        /// The prompt starts with a key: "E ", "F " or "K " (nothing after it is a key alone).
        static bool KeyFirst(string prompt) =>
            prompt != null && prompt.Length >= 1 && (prompt[0] == 'E' || prompt[0] == 'F' || prompt[0] == 'K')
            && (prompt.Length == 1 || prompt[1] == ' ');
        /// what follows the key ("E" alone and "E " both: nothing)
        static string After(string prompt) => prompt.Length > 2 ? prompt.Substring(2) : "";
    }
}
