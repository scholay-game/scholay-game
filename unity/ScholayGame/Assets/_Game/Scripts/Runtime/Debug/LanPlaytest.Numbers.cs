#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario numbers` (主创 12-25, 伤害数字): every seat's hero deals its own damage to one crowd, shots, critical hits and a burn.
    // Each machine must add up exactly its own hero's, never a friend's, and nothing at all where the setting is off (the last seat).
    // A round with the numbers off everywhere comes first, and each machine tells its frame time in both.
    public sealed partial class LanPlaytest
    {
        const float NumbersRun = 6f;
        const int NumbersFoes = 5;
        int numbersRound = -1, numbersStruck;
        float numbersAt, numbersPlain;
        readonly List<float> numbersMs = new(8192);   // every frame of this round, the frame rate let go
        long numbersFrom;
        readonly long[] numbersDealt = new long[4];
        long[] numbersTold;
        bool numbersCounting, numbersSent;

        void HandleNumbers(int sender, string kind, string payload)
        {
            if (LanSession.IsHost && kind == "qa/numbers-seen") Debug.Log($"[LanTest] seat {sender} numbers: {payload}");
            if (sender != 0) return;
            if (kind == "qa/numbers-round" && int.TryParse(payload, out int round))
            {
                if (numbersRound == 0) numbersPlain = NumbersMiddle();
                Application.targetFrameRate = -1;
                numbersRound = round; numbersAt = Time.realtimeSinceStartup; numbersMs.Clear();
                GameSettings.ShowNumbersOnce(round == 1 && LanSession.LocalSeat != count - 1);
                numbersFrom = DamageNumbers.Told;
            }
            if (kind == "qa/numbers-dealt") { numbersTold = payload.Split('|').Select(long.Parse).ToArray(); numbersAt = Time.realtimeSinceStartup; }
        }

        void NumbersTick(float now)
        {
            if (numbersRound >= 0 && numbersTold == null && now - numbersAt is > .8f and < NumbersRun - .7f) numbersMs.Add(Time.unscaledDeltaTime * 1000f);
            if (LanSession.IsHost) NumbersHost(now);
            if (numbersTold == null || numbersSent || now - numbersAt < .8f) return;
            numbersSent = true; Application.targetFrameRate = 35;
            int seat = LanSession.LocalSeat; bool on = seat != count - 1;
            long said = DamageNumbers.Told - numbersFrom, own = numbersTold[seat];
            string seen = $"says {said}, its hero dealt {own}, all {numbersTold.Sum()}, setting {(on ? "on" : "off")}, most up {DamageNumbers.Peak}, made {DamageNumbers.Made}, " +
                          $"{numbersPlain:0.00} ms a frame without, {NumbersMiddle():0.00} with";
            Debug.Log("[LanTest] numbers: " + seen);
            if (own <= 0 || said != (on ? own : 0)) Fail("damage numbers: " + seen);
            else if (DamageNumbers.Peak > DamageNumbers.Most) Fail("too many numbers: " + seen);
            else if (!LanSession.IsHost) { LanSession.SendHost("qa/numbers-seen", seen); sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }

        float NumbersMiddle() { numbersMs.Sort(); return numbersMs.Count > 0 ? numbersMs[numbersMs.Count / 2] : 0f; }

        void NumbersHost(float now)
        {
            if (numbersTold != null)
            {
                if (numbersSent && proofs.Count == count - 1 && now >= nextAdvance)
                {
                    nextAdvance = now + .3f;
                    LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
                }
                if (numbersSent && finishAcks.Count == count - 1) Pass();
                return;
            }
            var level = FindAnyObjectByType<LevelDirector>();
            if (numbersRound < 0 || now - numbersAt > NumbersRun + 4f)   // the last burn is out by then
            {
                for (int seat = 0; seat < count; seat++) if (!LanWorld.ForSeat(seat) || !LanWorld.ForSeat(seat).IsAlive) return;
                if (numbersRound == 1)
                {
                    LanSession.Broadcast("qa/numbers-dealt", string.Join("|", numbersDealt));
                    HandleNumbers(0, "qa/numbers-dealt", string.Join("|", numbersDealt));
                    return;
                }
                Enemy.AiPaused = true;
                level.ClearEnemies();
                if (!numbersCounting) { numbersCounting = true; CombatEvents.Hit += NumbersCount; }
                System.Array.Clear(numbersDealt, 0, 4); numbersStruck = 0;
                float x = LevelDirector.PlayerMinX + 6f;
                for (int seat = 0; seat < count; seat++) LanWorld.ForSeat(seat).Teleport(x, 1.2f + seat * .8f, 1f);
                for (int i = 0; i < NumbersFoes; i++)
                {
                    var e = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "shieldmech"), x + 2.5f + i, 1.2f + i * .6f, moves: 1);
                    e.maxHp = e.hp = 10000000;
                }
                int round = numbersRound + 1;
                LanSession.Broadcast("qa/numbers-round", round.ToString());
                HandleNumbers(0, "qa/numbers-round", round.ToString());
                return;
            }
            float t = now - numbersAt - .8f;
            if (t < 0f || t > NumbersRun - 1.5f) return;
            for (; numbersStruck < t * 40f; numbersStruck++)
            {   // forty blows a second among them all
                int seat = numbersStruck % count, n = numbersStruck / count;
                var hero = LanWorld.ForSeat(seat);
                var foe = Enemy.All.Where(e => e && e.Alive).ElementAtOrDefault((n / 3 + seat) % NumbersFoes);
                if (!foe) continue;
                if (n % 12 == 5) { foe.Status.Apply(StatusDef.Burn, 1, hero); continue; }
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = hero, owner = hero, source = DamageSource.Weapon, min = 11 + seat, max = 11 + seat, rolledCrit = n % 6 == 0,
                    reaction = new HitInfo { type = HitType.Light, dirX = 1f, point = foe.Center, big = n % 9 == 2 },
                }, foe);
            }
        }

        void NumbersCount(HitEvent hit)
        {
            if (hit.owner is PlayerController hero && hero.LanSeat >= 0 && hit.target is Enemy e) numbersDealt[hero.LanSeat] += e.ShownDamage;
        }
    }
}
#endif
