#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // `--scenario gearfx`: the 词条 on the bullets' attribute, in co-op (GearFx.Ammo.cs runs on the host; the guests draw what it sends).
    // In chapter 1's cleared entry room the host puts pieces on seat 1's hero, one step at a time:
    //   hint   导览旗 and two affixes: every guest draws seat 1's triggered lamps as the host has them (a single-shot hero's eight)
    //   floor  纸王冠's chalk stub: every guest draws it by name, not as the stand-in circle
    public sealed partial class LanPlaytest
    {
        int gxStage;
        float gxAt;
        string gxStep, gxWant;
        bool gxDone;
        readonly HashSet<int> gxAcks = new();

        void HandleGearFx(int sender, string kind, string payload)
        {
            if (kind == "qa/gx-ok" && LanSession.IsHost) { gxAcks.Add(sender); Debug.Log($"[LanTest] seat {sender}: gearfx {payload}"); }
            else if (kind == "qa/gx" && sender == 0 && !LanSession.IsHost)
            {
                int i = payload.IndexOf('|');
                gxStep = payload.Substring(0, i); gxWant = payload.Substring(i + 1);
                gxDone = false; gxAt = Time.unscaledTime;
            }
        }

        void GearFxTick(float now)
        {
            var level = FindFirstObjectByType<LevelDirector>();
            if (!level) return;
            if (ordinal == 0) GearFxHost(now, level, LanProgress.Campaign);
            else GearFxGuest(now);
        }

        void GxAsk(string step, string want, float now)
        {
            gxAcks.Clear();
            LanSession.Broadcast("qa/gx", step + "|" + want);
            gxAt = now; gxStage++;
        }

        bool GxAll(float now, string step)
        {
            if (gxAcks.Count >= count - 1) { gxAt = now; gxStage++; return true; }
            if (now - gxAt > 14f) Fail($"{step}: only seats {string.Join(",", gxAcks)} answered");
            return false;
        }

        void GearFxHost(float now, LevelDirector level, CampaignState s)
        {
            if (now - roomAt < 2.5f) return;
            if (!s.UsesMaze)
            {
                if (!level.Cleared || !LanProgress.CanAdvance) return;
                foreach (int seat in OnlineSeats()) { var a = LanWorld.ForSeat(seat); if (a.IsAlive) LevelDirector.StandAtExit(a); }
                return;
            }
            if (!level.Cleared)
            {
                foreach (var enemy in Enemy.All.ToArray())
                    if (enemy && enemy.Alive)
                        DamageSystem.Deal(new DamagePacket { attacker = LanWorld.ForSeat(0), owner = LanWorld.ForSeat(0),
                            min = 99999, max = 99999, noCrit = true, reaction = new HitInfo { tick = true } }, enemy);
                gxAt = now;
                return;
            }
            var hero = LanWorld.ForSeat(1);
            if (!hero) return;
            void Put(params string[] ids)
            {
                hero.Gear.Clear();
                foreach (var id in ids) hero.Gear.Add(DesignData.Current.Item(id), hero.Def.id, "检查");
                hero.TickGearNow();
            }
            switch (gxStage)
            {
                case 0:
                    if (now - gxAt < 2f) return;
                    Put("boss.4.讲解员胸牌");
                    hero.Rounds.Dev.Clear(); hero.Rounds.Dev[AmmoAffix.Fire] = 2; hero.Rounds.Dev[AmmoAffix.Ice] = 1; hero.Rounds.Reset();
                    MagazineHint.FlashSeconds = 60f;
                    hero.Rounds.TriggerNow();
                    gxStage = 1; gxAt = now;
                    return;
                case 1:
                    if (now - gxAt < .6f) return;
                    string code = MagazineHint.Code(hero);
                    int shown = Mathf.Max(0, code.Length - 1);
                    Debug.Log($"[LanTest] gearfx: {hero.Def.displayName}'s lamps {code}");
                    if (shown != (hero.Rounds.SingleShot ? AmmoTuning.RunShots : 2)) { Fail($"导览旗: the host's own hero shows {shown} lamps"); return; }
                    GxAsk("hint", code, now);
                    return;
                case 2: GxAll(now, "hint"); return;
                case 3:
                    Put("boss.1.纸王冠");
                    float x = Mathf.Clamp(hero.Body.x + 3f, LevelDirector.PlayerMinX + 1f, LevelDirector.PlayerMaxX - 1f);
                    GearChalk.Drop(hero, hero.GearFxOf<PaperCrownFx>(), x, hero.Body.depth, 30f);
                    GxAsk("floor", "chalk-stub", now);
                    return;
                case 4: GxAll(now, "floor"); return;
            }
            if (proofs.Count == count - 1 && now >= nextAdvance)
            {
                nextAdvance = now + .4f;
                LanSession.Broadcast("qa/end", $"{LanSession.RoomEpoch}|{LanWorld.RoomId}|{LanProgress.SkillPoints}");
            }
            if (finishAcks.Count == count - 1) Pass();
        }

        static readonly List<(SpriteRenderer sr, string name)> gxSprites = new();

        void GearFxGuest(float now)
        {
            var world = LanWorld.Current;
            if (!world || gxStep == null || gxDone) return;
            string why = null;
            switch (gxStep)
            {
                case "hint":
                    string mine = world.ReplicaMagazine(1);
                    if (mine != gxWant) why = $"hint here {mine}, host {gxWant}";
                    break;
                case "floor":
                    LanWorld.TestInput(Vector2.zero);
                    LanWorld.TestSharedSprites(gxSprites);
                    var circle = SpriteFactory.Get(SpriteFactory.Kind.Circle);
                    var missing = gxWant.Split(',').Where(n => !gxSprites.Any(x => x.name == n && x.sr.sprite != circle)).ToList();
                    if (missing.Count > 0) why = "not drawn: " + string.Join(" ", missing);
                    break;
            }
            if (why != null) { if (now - gxAt > 10f) { Fail($"{gxStep}: {why}"); gxDone = true; } return; }
            gxDone = true;
            LanSession.SendHost("qa/gx-ok", $"{gxStep}: {gxWant}");
            if (gxStep == "floor" && !sentProof) { sentProof = true; LanSession.SendHost("qa/proof", ""); }
        }
    }
}
#endif
