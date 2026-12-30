#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    internal sealed partial class FormFilm
    {
        /// 牛犀犀's fists (主创 12-25), by the real keys, on an enemy that is free to be pushed about: 80 推山, all six rounds in one go,
        /// then each round alone with a pause after it, then broken off by walking, a back-hop and a blow; 81 莲华, twice;
        /// 82 掀天 the same way as 推山; 83 万犀, its three rounds in one go against three of them, then each round alone, then broken off;
        /// 84 恶魔头锤, whose rhino is one of 万犀's herd.
        IEnumerator Fists(int part)
        {
            IEnumerator Facing(float ahead) { At(Stand - 3f, 1f); yield return Target(Stand - 3f + ahead); mark = null; }
            IEnumerator Taps(float seconds) { for (float until = Time.time + seconds; Time.time < until;) { yield return Hold(.04f, Key.K); yield return new WaitForSeconds(.04f); } }
            if (part == 81)
            {
                for (int i = 0; i < 2; i++)
                {
                    yield return Facing(i == 0 ? 1.7f : 1.2f);
                    Hero.Kit.PracticeSkill("rhino.tajriba.combo.core").ReadyAt = 0f;
                    Say("K+L"); yield return Hold(.06f, Key.K, Key.L); yield return new WaitForSeconds(2.2f);
                }
                yield break;
            }
            if (part == 84) { yield return Facing(4f); Say("head butt"); Use("rhino.tajriba.technique.ult"); yield return new WaitForSeconds(3.5f); yield break; }
            if (part is 82 or 83)
            {
                string skill = part == 82 ? "rhino.tajriba.combo.b" : "rhino.tajriba.combo.ult"; float wait = part == 82 ? 1.3f : 1.7f;
                IEnumerator Three() { yield return Facing(2f); if (part == 83) foreach (float by in new[] { 2.9f, 4.4f }) level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "shieldmech"), Stand - 3f + by, Depth + (by < 3f ? .5f : -.3f), moves: 1); foreach (var e in Enemy.All) if (e && e.gameObject.activeSelf) e.maxHp = e.hp = 10000000; yield return new WaitForSeconds(.6f); }
                long Left() => Enemy.All.Where(e => e && e.gameObject.activeSelf && e.Alive).Sum(e => (long)e.hp);
                yield return Three(); Use(skill); yield return new WaitForSeconds(wait);
                Say("three in one go"); long had = Left(); yield return Taps(2.3f); yield return new WaitForSeconds(1.6f); Say($"three rounds: {had - Left()} damage");
                yield return Three(); Use(skill); yield return new WaitForSeconds(wait);
                for (int i = 0; i < 3; i++) { int k = 0; foreach (var e in Enemy.All) if (e && e.gameObject.activeSelf && e.Alive) { e.Body.x = Hero.X + 1.6f + .9f * k++; } yield return new WaitForSeconds(.3f); Say("round " + (i + 1)); had = Left(); yield return Hold(.05f, Key.K); yield return new WaitForSeconds(1.8f); Say($"round {i + 1}: {had - Left()} damage"); }
                yield return Three(); Use(skill); yield return new WaitForSeconds(wait);
                Say("broken off: walks"); yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.8f); yield return Hold(.5f, Key.A); yield return Hold(.35f, Key.D);
                Say("broken off: hit"); yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.3f); Blow(false); yield return new WaitForSeconds(1.2f);
                yield break;
            }
            const string push = "rhino.tajriba.combo.a";
            yield return Facing(1.9f);
            Use(push); yield return new WaitForSeconds(1.3f);
            Say("six in one go"); int before = Enemy.All.First(e => e && e.gameObject.activeSelf && e.Alive).hp; yield return Taps(5.1f); yield return new WaitForSeconds(1f);
            Say($"six rounds: {before - Enemy.All.First(e => e && e.gameObject.activeSelf && e.Alive).hp} damage");
            yield return Facing(1.6f); Use(push); yield return new WaitForSeconds(1.3f);
            for (int i = 0; i < 6; i++)
            {
                Say("round " + (i + 1)); yield return Hold(.05f, Key.K); yield return new WaitForSeconds(1.35f);
                var it = Enemy.All.First(e => e && e.gameObject.activeSelf && e.Alive); it.Body.x = Hero.X + 1.6f; it.Body.depth = Depth;
            }
            yield return Facing(1.6f); Use(push); yield return new WaitForSeconds(1.3f);
            Say("broken off: walks"); yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.84f); yield return Hold(.5f, Key.A); yield return Hold(.35f, Key.D);
            Say("broken off: back-hop"); yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.84f); yield return Hold(.06f, Key.L); yield return new WaitForSeconds(.9f);
            Say("broken off: hit"); yield return Hold(.05f, Key.K); yield return new WaitForSeconds(.4f); Blow(false); yield return new WaitForSeconds(1.2f);
        }
    }
}
#endif
