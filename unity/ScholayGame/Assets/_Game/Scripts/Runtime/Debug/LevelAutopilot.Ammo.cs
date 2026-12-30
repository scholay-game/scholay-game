using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class LevelAutopilot
    {
        // 3b bullets by attribute (策划稿 十 acceptance; triggers since 12-20): a run of six, the lamps count it down, the
        // pellets split by the ratio, the finisher spends one shot and takes its colour, every affix shows on ranged and on melee, the
        // owls carry one each, and split bullets stop at the cap.
        IEnumerator AmmoChecks()
        {
            string hinted4 = "";
            bool paused = Enemy.AiPaused;
            Enemy.AiPaused = true;
            d.ClearEnemies();
            yield return Until(() => p.State == PlayerState.Free, 2f);

            // ---- 热烈: nothing until it triggers, then six shots of one affix
            p.SwitchTo(3); Check(p.CharIndex == 3, "ammo: 热烈");
            var ammo = p.Rounds;
            float single = AmmoTuning.StepSingle, shared = AmmoTuning.StepSpread;
            void Odds(float k) { AmmoTuning.StepSingle = AmmoTuning.StepSpread = k; }
            // what the bar over the head really draws in its attribute row
            string Drawn() => DamageNumbers.AmmoLampsShown(p.MeterSeat) is { } lit
                ? string.Concat(System.Array.ConvertAll(lit, l => l switch { MeterLamp.Red => "火", MeterLamp.Cyan => "冰", MeterLamp.Gold => "电", MeterLamp.Off => "灰", _ => "?" }))
                : "";
            Odds(0f);
            SetAffixes((AmmoAffix.Fire, 2));
            p.Teleport(0f, 1.2f, 1f);
            d.SnapCamera();
            d.SpawnEnemy(p.X + 3f, p.Depth, 99999);
            yield return Wait(.2f);
            yield return FireOne();
            var hint = p.GetComponent<MagazineHint>();
            Check(p.LastRound == null && hint.Blocks == "" && Drawn() == "", $"ammo: before it triggers a shot is plain and no lamp shows ({p.LastRound}, {hint.Blocks}, {Drawn()})");
            Odds(10f);
            yield return FireOne();
            Odds(0f);
            var fired = new List<AmmoRound> { p.LastRound };
            yield return null; yield return null;
            string after1 = Drawn();
            for (int i = 0; i < 6; i++) { yield return FireOne(); fired.Add(p.LastRound); if (i == 2) { yield return null; yield return null; hinted4 = Drawn(); } }
            bool six = true;
            for (int i = 0; i < 7; i++) six &= i < 6 ? fired[i] != null && fired[i].Main == AmmoAffix.Fire : fired[i] == null;
            Check(six, $"ammo: a trigger is six shots of one affix, then plain ones ({string.Join(" ", fired)})");
            Check(after1 == "火火火火火灰" && hinted4 == "火火灰灰灰灰", $"ammo: a lamp goes out with every shot ({after1}, after four {hinted4})");
            SetAffixes((AmmoAffix.Pierce, 2));
            ammo.TriggerNow();
            yield return null; yield return null;
            Check(hint.Blocks == "" && Drawn() == "", $"ammo: a run without 冰火电 draws no row ({hint.Blocks}, {Drawn()})");
            Check(MagazineHint.BlockOf(new AmmoRound((AmmoAffix.Pierce, 1), (AmmoAffix.Ice, 1))) == AmmoAffix.Ice &&
                  MagazineHint.BlockOf(new AmmoRound((AmmoAffix.Pierce, 1), (AmmoAffix.Split, 1))) == null,
                "ammo: a bullet with several affixes shows its 冰火电 even when it is not the first one");

            // ---- charged in a run: the shots left as one stronger bullet
            SetAffixes((AmmoAffix.Fire, 2));
            ammo.TriggerNow();
            ammo.Next(false, out _, out _);
            ammo.Next(true, out var merged, out _);
            Check(merged != null && merged.Merged && merged.Level(AmmoAffix.Fire) == 6 && ammo.Left == 0, $"ammo: a charged shot uses up the five left as one 火 6 ({merged}, left {ammo.Left})");
            Odds(10f);

            // ---- 热烈: every affix on a bullet
            yield return RangedAffix(AmmoAffix.Pierce, () =>
            {
                var a = d.SpawnEnemy(p.X + 3f, p.Depth, 99999); var b = d.SpawnEnemy(p.X + 4.6f, p.Depth, 99999);
                return () => a.hitsTaken > 0 && b.hitsTaken > 0;
            });
            yield return RangedAffix(AmmoAffix.Homing, () =>
            {
                int h0 = Shot.Homed; var a = d.SpawnEnemy(p.X + 5f, p.Depth + .9f, 99999);
                homingNote = () => $"turned {Shot.Homed - h0} frames, hits {a.hitsTaken}, enemy depth {a.Depth - p.Depth:0.00} off";
                return () => Shot.Homed > h0 && a.hitsTaken > 0;
            });
            yield return RangedAffix(AmmoAffix.Bounce, () =>
            {
                int b0 = Shot.Bounced; d.SpawnEnemy(p.X + 3f, p.Depth, 99999); var b = d.SpawnEnemy(p.X + 3.4f, p.Depth + 1.1f, 99999);
                return () => Shot.Bounced > b0 && b.hitsTaken > 0;
            });
            yield return RangedAffix(AmmoAffix.Split, () =>
            {
                int s0 = Shot.SplitOff; d.SpawnEnemy(p.X + 3f, p.Depth, 99999);
                return () => Shot.SplitOff >= s0 + 2;
            });
            yield return RangedAffix(AmmoAffix.Explode, () =>
            {
                int x0 = Shot.Exploded; d.SpawnEnemy(p.X + 3f, p.Depth, 99999); var b = d.SpawnEnemy(p.X + 3.2f, p.Depth + .5f, 99999);
                return () => Shot.Exploded > x0 && b.hitsTaken > 0;
            });
            foreach (var element in new[] { AmmoAffix.Fire, AmmoAffix.Ice, AmmoAffix.Shock })
            {
                var st = AmmoAffixes.StatusOf(element);
                yield return RangedAffix(element, () =>
                {
                    var a = d.SpawnEnemy(p.X + 3f, p.Depth, 99999);
                    return () => a.Status && a.Status.Has(st);
                });
            }

            // ---- 热烈: the finisher spends one round, its colour and its effect
            foreach (var affix in AmmoAffixes.All)
                yield return MeleeAffix(affix);

            // ---- 巴克: the pellets split by the ratio
            d.ClearEnemies();
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(1); Check(p.CharIndex == 1, "ammo: 巴克");
            SetAffixes((AmmoAffix.Pierce, 2), (AmmoAffix.Fire, 1), (AmmoAffix.Explode, 1));
            MagazineHint.FlashSeconds = 5f;
            var want = AmmoSpread.Ratio(new List<int> { 2, 1, 1 }, p.Def.pellets);
            yield return FireOne();
            var pellets = p.LastPellets;
            var got = new int[3];
            if (pellets != null)
                foreach (var r in pellets)
                    got[r.Main == AmmoAffix.Pierce ? 0 : r.Main == AmmoAffix.Fire ? 1 : 2]++;
            Check(pellets != null && pellets.Length == p.Def.pellets && got[0] == want[0] && got[1] == want[1] && got[2] == want[2] && got[1] >= 1 && got[2] >= 1,
                $"ammo: 巴克's {p.Def.pellets} pellets split 穿透 {got[0]} 火 {got[1]} 爆炸 {got[2]} (ratio 2:1:1 gives {want[0]}/{want[1]}/{want[2]})");

            // the lamps over 巴克: the shot's affixes flash
            SetAffixes((AmmoAffix.Fire, 2), (AmmoAffix.Pierce, 1));
            yield return FireOne();
            Check(p.GetComponent<MagazineHint>().Blocks == "火灰" && Drawn() == "火灰", $"ammo: 巴克's triggered shot flashes its affixes ({p.GetComponent<MagazineHint>().Blocks}, drawn {Drawn()})");
            MagazineHint.FlashSeconds = .6f;
            yield return Wait(.7f);
            Check(Drawn() == "", $"ammo: and they are gone again ({Drawn()})");

            // ---- the cap: split pellets into a crowd never pass it
            SetAffixes((AmmoAffix.Split, 3));
            for (int i = 0; i < 8; i++) d.SpawnEnemy(p.X + 2.5f + i * .4f, p.Depth + (i % 3 - 1) * .5f, 99999);
            yield return Wait(.2f);
            int most = 0;
            for (int i = 0; i < 6; i++)
            {
                yield return FireOne();
                most = Mathf.Max(most, Shot.Alive);
            }
            Check(most <= Shot.AliveCap, $"ammo: bullets on screen stay under the cap (at most {most} of {Shot.AliveCap})");

            // ---- 雅美: each owl carries one affix, handed out in turn
            d.ClearEnemies();
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(2); Check(p.CharIndex == 2, "ammo: 雅美");
            SetAffixes((AmmoAffix.Fire, 2), (AmmoAffix.Bounce, 1));
            yield return Wait(.3f);
            // the developer skill set has no owls out (YamiKit binds the combat skills instead): call two for the check
            var called = new List<Summon>();
            bool any = false;
            foreach (var s in Summon.All) any |= s && s.Owner == p;
            if (!any) for (int i = 0; i < 2; i++) called.Add(Summon.Spawn(p, YamiKit.Flock, i));
            yield return Wait(.2f);
            var owls = new List<string>();
            foreach (var s in Summon.All) if (s && s.Owner == p) owls.Add($"{s.Slot}:{s.Round}");
            bool owlsRight = owls.Count > 0;
            foreach (var s in Summon.All)
                if (s && s.Owner == p) owlsRight &= s.Round != null && s.Round.Main == (s.Slot % 2 == 0 ? AmmoAffix.Fire : AmmoAffix.Bounce);
            Check(owlsRight, $"ammo: 雅美's owls carry 火 and 反弹 in turn ({string.Join(", ", owls)})");
            foreach (var s in called) if (s) s.Despawn();

            ammo.Dev.Clear(); ammo.Reset();
            d.ClearEnemies();
            Enemy.AiPaused = paused;
            p.SwitchTo(0);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            // 牛犀犀: the triggered swing's element goes before his chamber's own
            p.Teleport(0f, 1.2f, 1f); p.Face(1f); d.SnapCamera();
            SetAffixes((AmmoAffix.Ice, 2));
            var iced = d.SpawnEnemy(p.X + 3f, p.Depth, 99999);
            yield return Wait(.2f);
            bool cold = false;
            for (int i = 0; i < 4 && !cold; i++) { yield return FireOne(); for (float w = 0; w < .6f; w += Time.deltaTime) { cold |= iced.Status.Has(StatusDef.Chill) || iced.Status.Has(StatusDef.Frozen); yield return null; } }
            Check(cold, $"ammo: 牛犀犀's triggered sparks chill ({p.LastRound})");
            d.ClearEnemies();
            AmmoTuning.StepSingle = single; AmmoTuning.StepSpread = shared;
            ammo.Dev.Clear(); ammo.Reset();
        }

        System.Func<string> homingNote;

        void SetAffixes(params (AmmoAffix affix, int level)[] list)
        {
            var ammo = p.Rounds;
            ammo.Dev.Clear();
            foreach (var (affix, level) in list) ammo.Dev[affix] = level;
            ammo.Reset();
        }

        IEnumerator FireOne()
        {
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SetAmmo(p.Def.ammo);
            int n = p.ShotsFired;
            p.TryAttack();
            yield return Until(() => p.ShotsFired > n, 1.5f);
            yield return Until(() => p.State == PlayerState.Free, 2f);
            yield return Wait(.15f);
        }

        /// One affix alone on 热烈: `setup` places the enemies and says when the effect has shown.
        IEnumerator RangedAffix(AmmoAffix affix, System.Func<System.Func<bool>> setup)
        {
            d.ClearEnemies();
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.Teleport(0f, 1.2f, 1f);
            p.Face(1f);
            d.SnapCamera();
            SetAffixes((affix, 1));
            var shown = setup();
            yield return Wait(.2f);
            for (int i = 0; i < 3 && !shown(); i++)
            {
                yield return FireOne();
                yield return Wait(.6f);
            }
            Check(shown(), $"ammo: {AmmoAffixes.NameOf(affix)} shows on 热烈's talisman" + (affix == AmmoAffix.Homing && homingNote != null ? $" ({homingNote()})" : ""));
        }

        IEnumerator MeleeAffix(AmmoAffix affix)
        {
            d.ClearEnemies();
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.Teleport(0f, 1.2f, 1f);
            p.Face(1f);
            d.SnapCamera();
            SetAffixes((affix, 1));
            var e = d.SpawnEnemy(p.X + 1.1f, p.Depth, 99999);
            var near = d.SpawnEnemy(p.X + 1.4f, p.Depth + .4f, 99999);
            var far = d.SpawnEnemy(p.X + 4.5f, p.Depth, 99999);
            yield return Wait(.2f);
            int taken = p.Rounds.Carried, blasts = AmmoMelee.Blasts, waves = AmmoMelee.Waves;
            MeleeFx.LastSwingTint = Color.white;
            p.Melee();
            float until = Time.unscaledTime + 3f;
            int last = -1;
            while (Time.unscaledTime < until)
            {
                if (p.State == PlayerState.Melee) last = Mathf.Max(last, p.ActiveMeleeStage);
                else if (last >= 0 && p.State == PlayerState.Free) break;
                p.Melee();
                yield return null;
            }
            yield return Wait(.6f);
            var st = AmmoAffixes.StatusOf(affix);
            bool effect = affix switch
            {
                AmmoAffix.Pierce => AmmoMelee.Waves > waves && far.hitsTaken > 0,
                AmmoAffix.Explode => AmmoMelee.Blasts > blasts && near.hitsTaken > 0,
                AmmoAffix.Fire or AmmoAffix.Ice or AmmoAffix.Shock => e.Status && e.Status.Has(st),
                _ => true,
            };
            bool tinted = MeleeFx.LastSwingTint == AmmoAffixes.ColorOf(affix);
            Check(p.Rounds.Carried - taken == 1 && tinted && effect,
                $"ammo: 热烈's finisher triggers {AmmoAffixes.NameOf(affix)} (shots {p.Rounds.Carried - taken}, swing colour {tinted}, effect {effect})");
        }
    }
}
