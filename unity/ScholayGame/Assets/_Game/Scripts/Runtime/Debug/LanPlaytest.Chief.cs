#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    // `--scenario chief` (第三张清单第 8 条: 肖莱币 and the old meerkat chief). In camp the host gives itself 500 肖莱币 and
    // sets seat 1's hero beside the chief. That guest's machine gives itself 150 and presses E from a test keyboard: his page
    // opens on its own machine, Enter buys 营地 2 级 for 100; Enter again buys nothing (the focus stays on what was bought);
    // right and Enter: 3 级 costs 200, 150 short. The host's own coins and level must not have moved (each machine buys for
    // its own camp.json).
    public sealed partial class LanPlaytest
    {
        const int ChHost = 500, ChGuest = 150;
        int chStage, chHostLevel = -1;
        float chAt;
        bool chGo, chSent;

        void HandleChief(int sender, string kind, string payload)
        {
            if (kind == "qa/ch-go" && sender == 0 && !LanSession.IsHost) { chGo = true; chAt = Time.unscaledTime; }
            else if (kind == "qa/ch-done" && LanSession.IsHost && sender == 1)
            {
                Debug.Log($"[LanTest] seat {sender}: chief: {payload}");
                if (!payload.StartsWith("ok", System.StringComparison.Ordinal)) { Fail("chief on seat 1: " + payload); return; }
                var level = FindFirstObjectByType<LevelDirector>();
                string hostSaid = CampChief.LastSaid;
                if (ScholayCoins.Balance != ChHost || CampLevels.Level != chHostLevel)
                    Fail($"the guest bought, and the host's own coins or camp moved: {ScholayCoins.Balance} 币, {CampLevels.Level} 级 (were {ChHost}, {chHostLevel})");
                else if (!string.IsNullOrEmpty(hostSaid))
                    Fail($"the host's chief said 「{hostSaid}」 for the guest's purchase");
                else
                {
                    Debug.Log($"[LanTest] chief: the host kept {ScholayCoins.Balance} 币 and its camp at {CampLevels.Level} 级");
                    chStage = 3;
                }
            }
        }

        void ChiefTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) ChiefHost(now, level);
            else ChiefGuest(now, level);
        }

        void ChiefHost(float now, LevelDirector level)
        {
            if (now - roomAt < 2.5f) return;
            var chief = CampChief.Find();
            switch (chStage)
            {
                case 0:
                {
                    if (level.Node.kind != NodeKind.Hub) { Fail($"the test began in {level.Node.kind}, not the camp"); return; }
                    if (!chief) { Fail("no chief stands in the host's camp"); return; }
                    ScholayCoins.Set(ChHost);
                    chHostLevel = CampLevels.Level;
                    var guest = LanWorld.ForSeat(1);
                    if (!guest) { Fail("seat 1 has no hero"); return; }
                    guest.Teleport(chief.Body.x + .9f, chief.Body.depth, -1f);
                    Debug.Log($"[LanTest] chief: he stands at {chief.Body.x:0.0},{chief.Body.depth:0.0}; the host has {ChHost} 币, camp {chHostLevel} 级; seat 1 goes up to him");
                    LanSession.Broadcast("qa/ch-go", "");
                    chAt = now; chStage = 1;
                    return;
                }
                case 1:
                {   // keep seat 1 by him until its machine has bought
                    var guest = LanWorld.ForSeat(1);
                    if (chief && guest) { guest.Body.x = chief.Body.x + .9f; guest.Body.depth = chief.Body.depth; }
                    if (now - chAt > 20f) Fail("seat 1 stood by the chief, but its machine never reported");
                    return;
                }
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        void ChiefGuest(float now, LevelDirector level)
        {
            if (!chGo || chSent) return;
            if (LanSession.LocalSeat != 1) { if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); } return; }
            chSent = true;
            StartCoroutine(ChiefBuy());
        }

        IEnumerator ChiefBuy()
        {
            ScholayCoins.Set(ChGuest);
            int levelBefore = CampLevels.Level;
            Vector2 at = default;
            float until = Time.unscaledTime + 8f;
            while (Time.unscaledTime < until)
            {   // the host's teleport reaches this machine with the next snapshot
                if (LanWorld.TrySeatState(LanSession.LocalSeat, out var p, out _, out _)) at = new Vector2(p.x, p.y);
                if (CampChief.Find() && CampChief.Near(at)) break;
                yield return null;
            }
            string Done(string what) => $"{what} | at {at.x:0.0},{at.y:0.0}, chief {(CampChief.Find() ? "here" : "missing")}, {ScholayCoins.Balance} 币, {CampLevels.Level} 级, said 「{CampChief.LastSaid}」";
            if (!CampChief.Find() || !CampChief.Near(at)) { LanSession.SendHost("qa/ch-done", Done("never stood by the chief")); yield break; }
            string hint = CampChief.Hint;
            yield return new WaitForSecondsRealtime(.5f);
            using (var devices = new TestDevices("chief test"))
            {
                yield return PressE(devices);
                yield return new WaitForSecondsRealtime(.6f);
                if (LanMenu.CampPageOpen != LanMenu.CampPage.Chief) { LanSession.SendHost("qa/ch-done", Done($"E opened {LanMenu.CampPageOpen?.ToString() ?? "nothing"} (hint 「{hint}」)")); yield break; }
                yield return Press(devices, UnityEngine.InputSystem.Key.Enter);
                yield return new WaitForSecondsRealtime(.6f);
                int left = ScholayCoins.Balance, bought = CampLevels.Level, price = CampLevels.PriceOf(levelBefore + 1);
                string first = CampChief.LastSaid;
                if (left != ChGuest - price || bought != levelBefore + 1 || first != $"营地升到 {bought} 级")
                { LanSession.SendHost("qa/ch-done", Done($"Enter bought wrong (hint 「{hint}」, the camp was {levelBefore} 级)")); yield break; }
                yield return Press(devices, UnityEngine.InputSystem.Key.Enter);
                yield return new WaitForSecondsRealtime(.6f);
                if (ScholayCoins.Balance != left || CampLevels.Level != bought || CampChief.LastSaid != first) { LanSession.SendHost("qa/ch-done", Done("Enter again on what was bought did something")); yield break; }
                yield return Press(devices, UnityEngine.InputSystem.Key.RightArrow);
                yield return new WaitForSecondsRealtime(.3f);
                yield return Press(devices, UnityEngine.InputSystem.Key.Enter);
                yield return new WaitForSecondsRealtime(.6f);
                string want = $"肖莱币不够：还差 {CampLevels.PriceOf(bought + 1) - left}";
                if (ScholayCoins.Balance != left || CampLevels.Level != bought || CampChief.LastSaid != want)
                { LanSession.SendHost("qa/ch-done", Done($"the next level: wanted 「{want}」 and nothing spent")); yield break; }
                yield return Press(devices, UnityEngine.InputSystem.Key.Escape);
                LanSession.SendHost("qa/ch-done", $"ok: hint 「{hint}」; spent {price} of its own {ChGuest} (camp {levelBefore}→{bought} 级); once more: nothing; the next with {left}: 「{want}」, nothing spent; page closed: {LanMenu.CampPageOpen == null}");
            }
            if (!sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }

        static IEnumerator PressE(TestDevices devices) => Press(devices, UnityEngine.InputSystem.Key.E);

        static IEnumerator Press(TestDevices devices, UnityEngine.InputSystem.Key key)
        {
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState(key));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            yield return null; yield return null;
        }
    }
}
#endif
