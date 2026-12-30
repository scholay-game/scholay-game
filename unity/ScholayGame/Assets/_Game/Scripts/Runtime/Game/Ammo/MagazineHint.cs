using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The lamps over the hero's head while a bullet attribute is triggered (AmmoLoadout; 主创 12-20: nothing beforehand).
    /// 雅美 and 热烈: one lamp a shot of the run, going out one by one. 牛犀犀 and 巴克: the one shot's affixes flash. 火 red,
    /// 冰 cyan, 电 gold, any other affix an unlit lamp; with none of the three there is no row (HideWithoutElement, list 4
    /// item 33). While 灌铅骰子 turns, and until the shot it named, the one element. This works the lamps out and hands them
    /// to the bar over the head (DamageNumbers.Meter); it draws nothing itself.
    [DefaultExecutionOrder(200)]
    internal sealed class MagazineHint : MonoBehaviour
    {
        internal static bool HideWithoutElement = true;
        /// How long a spread hero's shot stays on the lamps, and how long the full run stands before its first lamp goes out.
        internal static float FlashSeconds = .6f, FullSeconds = .2f;
        const char Spent = '-';
        PlayerController hero;

        /// For the checks: the lamps handed to the bar, front first: 火 冰 电, 灰 for an unlit one ("" when hidden).
        internal string Blocks { get; private set; } = "";

        /// The element a round's lamp shows: the first 冰火电 among its affixes, or null.
        internal static AmmoAffix? BlockOf(AmmoRound r)
        {
            if (r == null) return null;
            foreach (var (affix, _) in r.parts) if (AmmoAffixes.ElementOf(affix) != Element.None) return affix;
            return null;
        }

        // ---- a guest's copy of a hero (3b 联机): what the host sent (Code), where the head is, which way it faces
        string remote;
        float remoteFacing = 1f;
        int remoteSeat = -2;

        /// What a guest's copy of `seat`'s hero shows: `code` from the host's snapshot (Code).
        internal static void Remote(GameObject copy, string code, int seat)
        {
            var hint = copy.GetComponent<MagazineHint>();
            if (!hint) { if (string.IsNullOrEmpty(code)) return; hint = copy.AddComponent<MagazineHint>(); }
            hint.remote = string.IsNullOrEmpty(code) ? "" : code.Substring(1);
            hint.remoteFacing = !string.IsNullOrEmpty(code) && code[0] == 'L' ? -1f : 1f;
            hint.remoteSeat = seat;
        }

        /// The host's snapshot of a hero's lamps (ActorFrame.mag): 'L' or 'R' for the facing, then a lamp each, front first:
        /// the affix as a digit, '-' for a spent shot; empty when nothing shows.
        internal static string Code(PlayerController hero)
        {
            string lamps = Lamps(hero);
            return lamps.Length == 0 ? "" : (hero.Facing < 0 ? "L" : "R") + lamps;
        }

        /// For the checks: the lamps a guest's copy shows as the host coded them ("" when hidden).
        internal string RemoteShown => remote ?? "";

        static string Lamps(PlayerController hero)
        {
            if (!hero || !hero.IsAlive || LanWorld.StoryVisible) return "";
            var r = hero.Rounds;
            if (r.SingleShot)
            {
                if (r.Run == null) return "";
                int lit = Time.time < r.TriggeredAt + FullSeconds ? r.RunSize : r.Left;
                return new string(Digit(BlockOf(r.Run) ?? r.Run.Main)[0], lit) + new string(Spent, r.RunSize - lit);
            }
            if (r.Flash == null || Time.time > r.TriggeredAt + FlashSeconds) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var (affix, _) in r.Flash.parts) sb.Append(Digit(affix));
            return sb.ToString();
        }

        static string Digit(AmmoAffix a) => ((int)a).ToString();

        internal static MagazineHint For(PlayerController hero)
        {
            var hint = hero.GetComponent<MagazineHint>();
            if (!hint) { hint = hero.gameObject.AddComponent<MagazineHint>(); hint.hero = hero; }
            return hint;
        }

        void LateUpdate()
        {
            if (!hero) hero = GetComponent<PlayerController>();
            string code = hero && remote == null ? Lamps(hero) : remote ?? "";
            var lamps = new List<MeterLamp>();
            bool any = false;
            var sb = new System.Text.StringBuilder();
            foreach (char c in code)
            {
                var affix = c == Spent ? (AmmoAffix?)null : (AmmoAffix)(c - '0');
                var lamp = LampOf(affix);
                any |= lamp != MeterLamp.Off;
                lamps.Add(lamp);
                sb.Append(lamp == MeterLamp.Off ? "灰" : AmmoAffixes.NameOf(affix.Value));
            }
            bool draw = lamps.Count > 0 && (any || !HideWithoutElement);
            Blocks = draw ? sb.ToString() : "";
            int seat = Seat;
            if (seat >= -1) DamageNumbers.AmmoRow(seat, draw ? lamps.ToArray() : null, hero ? hero.Facing : remoteFacing);
        }

        int Seat => hero ? hero.MeterSeat : remoteSeat;

        /// The lamp an affix lights: 火 red, 冰 cyan, 电 gold, any other (or none) an unlit lamp.
        internal static MeterLamp LampOf(AmmoAffix? affix) => affix switch
        {
            AmmoAffix.Fire => MeterLamp.Red,
            AmmoAffix.Ice => MeterLamp.Cyan,
            AmmoAffix.Shock => MeterLamp.Gold,
            _ => MeterLamp.Off,
        };

        void OnDisable()
        {
            if (Seat >= -1) DamageNumbers.AmmoRow(Seat, null, 1f);
        }
    }
}
