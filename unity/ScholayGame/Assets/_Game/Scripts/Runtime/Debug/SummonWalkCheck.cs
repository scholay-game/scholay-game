#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Summons in the painted camp (the lead 12-20): what walks goes round the river by the bridge, what flies goes straight
    /// over. One hero at a time: its summons are called on the far bank, first after a dummy in the yard, then after the hero.
    /// Alone: tools/unity do summonwalk, then the console: [Summons] PASS or FAIL. In co-op: --scenario summons.
    internal static class SummonWalkCheck
    {
        internal readonly struct Body
        {
            internal readonly object key; internal readonly string name; internal readonly bool flies, follows; internal readonly Vector2 at;
            internal Body(object key, string name, bool flies, bool follows, Vector2 at) { this.key = key; this.name = name; this.flies = flies; this.follows = follows; this.at = at; }
        }

        sealed class Track { internal Body now; internal Vector2 start; internal bool offGround, crossed, jumped; internal float crossedAt; }

        const float River = 6380f;   // its middle between the yard and the range, in the painting's pixels
        static float Pixel(float x) => (x - RoomSpace.StandardMinX) * 100f;

        static int Rounds(PlayerController p) => p.Kit is RhinoKit ? 2 : 1;

        static void Call(PlayerController p, Enemy target, int round)
        {
            switch (p.Kit)
            {
                case RhinoKit:
                    if (!p.TryGetComponent<RhinoMachines>(out var machines)) machines = p.gameObject.AddComponent<RhinoMachines>();
                    machines.QaSummon(round); break;
                case BuckKit buck: buck.Combat.QaSummon(); break;
                case YamiKit yami: yami.TestSkill("giraffe.fumbo.summon.a"); yami.Practice.QaSummon(target); break;
                case WizardKit wizard: wizard.PracticeSkill(RunSkillTuning.Cats); wizard.Practice.QaSummon(); break;
            }
        }

        static void Dismiss(PlayerController p)
        {
            switch (p.Kit)
            {
                case RhinoKit: p.GetComponent<RhinoMachines>().QaDismiss(); break;
                case BuckKit buck: buck.Combat.QaDismiss(); break;
                case YamiKit yami: yami.Practice.QaDismiss(); break;
                case WizardKit wizard: wizard.Practice.QaDismiss(); break;
            }
        }

        internal static IEnumerable<Body> Of(PlayerController p) => p.Kit switch
        {
            RhinoKit => p.TryGetComponent<RhinoMachines>(out var m) ? m.QaSummons() : Array.Empty<Body>(),
            BuckKit buck => buck.Combat.QaSummons(),
            YamiKit yami => yami.Practice ? yami.Practice.QaSummons() : Array.Empty<Body>(),
            WizardKit wizard => wizard.Practice ? wizard.Practice.QaSummons() : Array.Empty<Body>(),
            _ => Array.Empty<Body>(),
        };

        internal static IEnumerator Run(IReadOnlyList<PlayerController> heroes, Action<bool, string> check)
        {
            var off = new List<GameObject>();
            foreach (var e in Enemy.AttackTargets) if (e.PracticeDummy) off.Add(e.gameObject);
            foreach (var go in off) go.SetActive(false);
            var post = Camp.At(5650, 1120);
            var dummy = CampTrainingDummy.Spawn(heroes[0].transform.parent, "qa", post.x, post.y);
            var bank = Camp.At(6720, 1120);
            foreach (var p in heroes)
            for (int round = 0; round < Rounds(p); round++)
            {
                dummy.gameObject.SetActive(true);
                yield return null;
                p.Teleport(bank.x, bank.y, -1f);
                yield return new WaitForSeconds(.3f);
                Call(p, dummy.GetComponent<Enemy>(), round);
                yield return Cross(p, toYard: true, followers: false, check);
                if (p.Kit is RhinoKit || p.Kit is BuckKit || p.Kit is YamiKit && !LanSession.Active)   // her owls are not in co-op runs
                {
                    dummy.gameObject.SetActive(false);
                    yield return new WaitForSeconds(.2f);
                    // into the yard after the hero, then back over the river after the hero
                    var yard = Camp.At(5900, 1120);
                    p.Teleport(yard.x, yard.y, -1f);
                    yield return Cross(p, toYard: true, followers: true, check);
                    yield return new WaitForSeconds(1f);
                    p.Teleport(bank.x, bank.y, 1f);
                    yield return Cross(p, toYard: false, followers: true, check);
                }
                Dismiss(p);
                yield return new WaitForSeconds(.3f);
            }
            UnityEngine.Object.Destroy(dummy.gameObject);
            foreach (var go in off) if (go) go.SetActive(true);
        }

        static IEnumerator Cross(PlayerController p, bool toYard, bool followers, Action<bool, string> check)
        {
            var seen = new Dictionary<object, Track>();
            float began = Time.time;
            while (Time.time < began + 30f)
            {
                yield return new WaitForEndOfFrame();
                bool all = true;
                foreach (var b in Of(p))
                {
                    if (followers ? !b.follows : b.name is "pet-recorder" or "owl") continue;   // these two keep to the hero whatever there is to fight
                    if (!seen.TryGetValue(b.key, out var t)) seen[b.key] = t = new Track { start = b.at, now = b };
                    if ((b.at - t.now.at).magnitude > 1.5f && b.name != "yami-withered-hand") t.jumped = true;   // 枯木之手 goes under and comes up elsewhere
                    t.now = b;
                    if (!RoomSpace.Walk.Free(b.at.x, b.at.y)) t.offGround = true;
                    if (!t.crossed && (toYard ? Pixel(b.at.x) < River - 60f : Pixel(b.at.x) > River + 60f)) { t.crossed = true; t.crossedAt = Time.time - began; }
                    all &= t.crossed;
                }
                if (seen.Count > 0 && all && Time.time > began + 1f) break;
            }
            string who = p.Def.id;
            check(seen.Count > 0, $"{who}: {seen.Count} summons out");
            foreach (var t in seen.Values)
                check(t.crossed && !t.jumped && t.offGround == t.now.flies,
                    $"{who}: {t.now.name} {(t.now.flies ? "flies over" : "walks round")} the river {(followers ? "after the hero" : "to the dummy")}" +
                    $" ({Pixel(t.start.x):F0} -> {Pixel(t.now.at.x):F0} in {t.crossedAt:F1} s, {(t.offGround ? "over water" : "on the ground all the way")}{(t.jumped ? ", JUMPED" : "")})");
        }

        internal static void Begin(LevelDirector level) =>
            new GameObject("SummonWalkCheck").AddComponent<Host>().StartCoroutine(Solo(level));

        sealed class Host : MonoBehaviour { }

        static IEnumerator Solo(LevelDirector level)
        {
            int failed = 0;
            void Check(bool ok, string what) { if (!ok) failed++; Debug.Log($"[Summons] {(ok ? "ok" : "FAIL")} {what}"); }
            var p = level.Player;
            yield return Run(new[] { p }, Check);
            if (p.Kit is RhinoKit)
            {   // no way left: the bridge is shut behind them, and they are beside their master again
                foreach (var e in Enemy.AttackTargets.ToArray()) if (e.PracticeDummy) e.gameObject.SetActive(false);   // nothing to fight
                var bank = Camp.At(6720, 1120);
                p.Teleport(bank.x, bank.y, -1f);
                Call(p, null, 0);
                yield return new WaitForSeconds(.5f);
                Vector2 a = Camp.At(6330, 1600), b = Camp.At(6420, 900);
                RoomSpace.Walk.Close(a.x, b.x, a.y, b.y);
                var yard = Camp.At(6000, 1120);
                p.Teleport(yard.x, yard.y, 1f);
                yield return new WaitForSeconds(4f);
                foreach (var s in Of(p))
                    Check((s.at - new Vector2(p.X, p.Depth)).magnitude < 3f, $"no way round: {s.name} is back beside the hero ({Pixel(s.at.x):F0})");
            }
            Debug.Log($"[Summons] {p.Def.id} {(failed == 0 ? "PASS" : $"{failed} FAILED")}");
        }
    }

    internal sealed partial class RhinoMachines
    {
        /// round 0: 蛙腿发动机 with a follower 寄居蟹; round 1: 撞角披毛犀.
        internal void QaSummon(int round)
        {
            if (partner != null) { partner.Dispose(); partner = null; }
            UsePartner("rhino.fumbo.summon." + (round == 0 ? "a" : "ult"), round == 0 ? 1 : 3);
            if (round == 0) AddFollower(owner, null);
        }
        internal void QaDismiss() { if (partner != null) { partner.Dispose(); partner = null; } ClearFollowers(); }
        internal IEnumerable<SummonWalkCheck.Body> QaSummons()
        {
            if (partner != null) yield return new(partner, partner.Id, partner.Frog != null, true, partner.Position);   // 蛙腿发动机 leaps at what it sees, water or not
            foreach (var m in followers) yield return new(m, "follower 寄居蟹", false, true, m.Position);
        }
    }

    public sealed partial class BuckSkillCombat
    {
        internal void QaSummon()
        {
            foreach (var id in new[] { "leaf-flute", "golden-hair", "recorder" }) SummonTroop(id);
            AddFollower(null);
        }
        internal void QaDismiss()
        {
            foreach (var pet in troop) if (pet) Destroy(pet.gameObject);
            troop.Clear();
        }
        internal IEnumerable<SummonWalkCheck.Body> QaSummons()
        {
            // the loader has no target of its own: it keeps to 巴克's back, so it crosses only after him
            foreach (var pet in troop) if (pet) yield return new(pet, pet.Name, false, true, new Vector2(pet.X, pet.Depth));
        }
    }

    internal sealed partial class YamiPracticeCombat
    {
        readonly List<Summon> qaOwls = new();
        internal void QaSummon(Enemy target)
        {
            for (int type = 0; type < 4; type++) SummonPet(type);
            arrowMark = target;
            if (!LanSession.Active) qaOwls.Add(Summon.Spawn(p, YamiKit.Flock, 0));
        }
        internal void QaDismiss()
        {
            foreach (var pet in pets) { LanVisual.End(pet.visual.transform); Destroy(pet.visual); }
            pets.Clear(); arrowMark = null;
            foreach (var owl in qaOwls) if (owl) owl.Despawn();
            qaOwls.Clear();
        }
        internal IEnumerable<SummonWalkCheck.Body> QaSummons()
        {
            foreach (var pet in pets) yield return new(pet, PetArt[pet.type], pet.type == 1, false, pet.position);
            foreach (var owl in qaOwls) if (owl) yield return new(owl, "owl", true, true, new Vector2(owl.X, owl.Depth));
        }
    }

    internal sealed partial class WizardPractice
    {
        internal void QaSummon() { SummonFamily(true); SummonFamily(false); AddFollower(null); }
        internal void QaDismiss() { foreach (var pet in pets) RemoveVisual(pet.root); pets.Clear(); }
        internal IEnumerable<SummonWalkCheck.Body> QaSummons()
        {
            foreach (var pet in pets) yield return new(pet, pet.name, false, true, pet.at);
        }
    }
}
#endif
