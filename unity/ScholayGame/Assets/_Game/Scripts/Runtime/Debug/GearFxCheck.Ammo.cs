#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// The pieces and rules on the bullets' attribute (GearFx.Ammo.cs), with 热烈 (a run of shots) and 巴克 (one shot of all).
    public sealed partial class GearFxCheck
    {
        void Rounds(params AmmoAffix[] affixes)
        {
            Hero.Rounds.Dev.Clear();
            foreach (var a in affixes) Hero.Rounds.Dev[a] = 1;
            Hero.Rounds.Reset();
        }

        static (float, float) steps;
        /// Every shot's chance: 0 never, 1 always; -1 the tuned one back.
        static void Odds(float k)
        {
            if (steps == default) steps = (AmmoTuning.StepSingle, AmmoTuning.StepSpread);
            (AmmoTuning.StepSingle, AmmoTuning.StepSpread) = k < 0f ? steps : (k * 10f, k * 10f);
        }

        IEnumerator AmmoChecks()
        {
            int was = Hero.CharIndex;
            yield return As(3);   // 热烈: one bullet a shot
            float middle = (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
            Hero.Body.x = middle - 3f;

            // 导览旗: 热烈 triggers half again as soon, the run stays six (the same piece for all four)
            Rounds(AmmoAffix.Fire);
            Odds(-1f);
            float single = Hero.Rounds.Chance(0);
            Wear("boss.4.讲解员胸牌");
            float flagged = Hero.Rounds.Chance(0);
            Hero.Rounds.Reset(); Odds(1f); Hero.Rounds.TriggerNow();
            Check(Mathf.Abs(flagged / single - 1.5f) < .01f && Hero.Rounds.RunSize == AmmoTuning.RunShots,
                $"导览旗：热烈的触发机会 {single:P0} → {flagged:P0}，连发还是 {Hero.Rounds.RunSize} 发");
            Odds(-1f);

            // 纸王冠: a kill leaves a chalk stub; walked over, the next trigger is three shots nearer
            Clean(); Rounds(AmmoAffix.Fire); Wear("boss.1.纸王冠");
            SetFx("boss.1.纸王冠", "chance", 100);
            var foe = Spawn("shieldmech", 3f);
            yield return Frames(3);
            Strike(foe, 99999);
            yield return Frames(3);
            var chalk = FindAnyObjectByType<GearChalk>();
            bool lay = chalk;
            int before = Hero.Rounds.Tries;
            if (chalk) { Hero.Body.x = chalk.At.x; Hero.Body.depth = chalk.At.y; }
            yield return Frames(4);
            Check(lay && Hero.Rounds.Tries == before + 3, $"纸王冠：掉了粉笔头（{lay}），捡起后离触发近了 {Hero.Rounds.Tries - before} 枪");
            SetFx("boss.1.纸王冠", "chance", 20);
            Hero.Body.x = middle - 3f;

            // 巴克: a trigger is one shot of every affix, harder, and the next starts over
            yield return As(1);
            bool endless = Dev.InfiniteAmmo;
            Dev.InfiniteAmmo = true;   // no reload between the shots below
            Hero.Body.x = middle - 3f;
            Rounds(AmmoAffix.Fire, AmmoAffix.Pierce);
            Odds(1f);
            yield return Fire();
            var pellets = Hero.LastPellets;
            bool all = pellets != null && pellets.Any(r => r.Main == AmmoAffix.Fire) && pellets.Any(r => r.Main == AmmoAffix.Pierce);
            int level = pellets != null ? pellets[0].parts[0].level : 0;
            Odds(0f);
            yield return Fire();
            Check(all && level == 1 && Hero.LastRound == null && Hero.LastPellets == null, $"巴克：触发的一枪弹丸里两种都有（{all}），1 级就按 {level} 级打（和别人一样）；下一枪回到普通弹");
            Check(pellets != null && pellets.All(r => Mathf.Approximately(r.Hit, AmmoTuning.SpreadHit(Hero.Def))) && AmmoTuning.SpreadHit(Hero.Def) > 1f,
                $"触发：那一枪的每颗都加重（×{AmmoTuning.SpreadHit(Hero.Def):0.0}）");
            Dev.InfiniteAmmo = endless;
            Odds(-1f);
            float chance = Hero.Rounds.Chance(0);
            Wear("boss.4.讲解员胸牌");
            Check(Mathf.Abs(Hero.Rounds.Chance(0) / chance - 1.5f) < .01f, $"导览旗：巴克的触发机会 {chance:P0} → {Hero.Rounds.Chance(0):P0}");

            // the odds themselves, as the lead set them: at levels of 3 the single shots come after 4.8 on average, the spread after 3.3
            Clean();
            foreach (var (who, want) in new[] { (3, 4.8f), (1, 3.3f) })
            {
                yield return As(who);
                Hero.Rounds.Dev.Clear(); Hero.Rounds.Dev[AmmoAffix.Fire] = 2; Hero.Rounds.Dev[AmmoAffix.Ice] = 1;
                Hero.Rounds.Reset();
                int shots = 0, fire = 0;
                const int Times = 4000;
                for (int i = 0; i < Times; i++)
                {
                    AmmoRound r; AmmoSpread s;
                    do { Hero.Rounds.Next(false, out r, out s); shots++; } while (r == null && s == null);
                    if (r != null) { if (r.Main == AmmoAffix.Fire) fire++; while (Hero.Rounds.Left > 0) Hero.Rounds.Next(false, out _, out _); }
                }
                float mean = shots / (float)Times;
                Check(Mathf.Abs(mean - want) < .2f && (who != 3 || Mathf.Abs(fire / (float)Times - 2f / 3f) < .04f),
                    $"触发：总等级 3，{Hero.Def.displayName}平均第 {mean:0.00} 枪（应约 {want}）" + (who == 3 ? $"，火 2 冰 1 时抽到火 {fire * 100 / Times}%" : ""));
            }

            Rounds();
            yield return As(was);
            Clean();
        }
    }
}
#endif
