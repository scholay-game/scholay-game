using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class LevelAutopilot
    {
        // The four-hit K combo (3b, 12-18): mashing K on a grunt plays all four hits, each with its own clip, and the
        // table's knock-down or launch happens (牛犀犀 hit 3 down and 4 launch, 巴克 and 雅美 hit 4 down, 热烈 hit 3 launch
        // and 4 down).
        static readonly Dictionary<string, string[]> ComboClips = new()
        {
            ["rhino"] = new[] { "rhino-schoolbag-melee-1", "rhino-schoolbag-melee-2", "rhino-schoolbag-horn-butt", "rhino-schoolbag-horn-flip" },
            ["gorilla"] = new[] { "gorilla-shotgun-basic-melee-1", "gorilla-shotgun-basic-melee-2", "gorilla-shotgun-basic-melee-3", "gorilla-shotgun-basic-melee" },
            ["giraffe"] = new[] { "giraffe-bow-leaf-melee-1", "giraffe-bow-leaf-melee-2", "giraffe-bow-leaf-melee-3", "giraffe-bow-leaf-melee" },
            ["zebra"] = new[] { "zebra-sword-peach-melee-1", "zebra-sword-peach-melee-2", "zebra-sword-peach-melee-3", "zebra-sword-peach-melee" },
        };

        IEnumerator ComboChecks()
        {
            bool paused = Enemy.AiPaused;
            Enemy.AiPaused = true;
            for (int hero = 0; hero < CharacterDef.Roster.Count; hero++)
            {
                d.ClearEnemies();
                yield return Until(() => p.State == PlayerState.Free, 2f);
                Check(p.SwitchTo(hero), $"combo: switched to {CharacterDef.Roster[hero].displayName}");
                yield return Until(() => p.State == PlayerState.Free, 2f);
                p.Teleport(0f, 1.2f, 1f);
                d.SnapCamera();
                var e = d.SpawnEnemy(p.X + 1.1f, p.Depth, 99999);
                yield return Wait(.2f);
                var def = p.Def;
                var want = ComboClips[def.id];
                var seen = new string[4];
                var hits = new HitType[4];
                int h0 = e.hitsTaken, m0 = p.MeleeCount, last = -1;
                bool launched = false;
                p.Melee();
                float until = Time.unscaledTime + 3f;
                while (Time.unscaledTime < until)
                {
                    if (p.State == PlayerState.Melee)
                    {
                        int stage = p.ActiveMeleeStage;
                        // the view takes the new stage's clip a frame after the stage starts: keep the last one shown in each stage
                        if (stage < 4 && p.View.clip) { seen[stage] = p.View.clip.id; hits[stage] = p.MeleeHitType(stage, false); }
                        last = Mathf.Max(last, stage);
                    }
                    else if (last >= 0 && p.State == PlayerState.Free) break;
                    launched |= e.State == EnemyState.Air && last >= 2;
                    p.Melee();
                    yield return null;
                }
                Check(p.LastMeleeStage == 3 && last == 3 && p.MeleeCount - m0 == 4,
                    $"combo: {def.displayName} mashing K plays four hits ({p.MeleeCount - m0} swings, last stage {last + 1})");
                bool clipsRight = true;
                for (int i = 0; i < 4; i++) clipsRight &= seen[i] == want[i];
                Check(clipsRight, $"combo: {def.displayName} hits 1–4 play {string.Join(", ", seen)}");
                Check(Same(hits, def.comboHits), $"combo: {def.displayName} hits are {string.Join(", ", hits)}");
                Check(e.hitsTaken - h0 >= 3 && launched,
                    $"combo: {def.displayName}'s combo knocked the grunt off its feet ({e.hitsTaken - h0} hits, airborne {launched})");
                yield return Wait(1.5f);
            }
            d.ClearEnemies();
            Enemy.AiPaused = paused;
            p.SwitchTo(0);
            yield return Until(() => p.State == PlayerState.Free, 2f);
        }

        static bool Same(HitType[] a, HitType[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
