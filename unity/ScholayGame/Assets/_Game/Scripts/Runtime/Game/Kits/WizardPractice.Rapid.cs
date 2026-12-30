using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 热烈's Ua, 乌斯塔 I (主创 12-21, 「就按这版」): rapid fire, high frequency. Both middles and the ult are FireSupply
    // supplies: cast, get N shots, mash J; while it lasts J is the move; it ends when the shots or 15 s run out, then the
    // cooldown (5 s / 10 s, BaseCooldown) starts. No homing, no picked area: a ring round herself or a row in front.
    // Damage is at skill level 1, times the level power taken once at the cast.
    //   元素陨落 (a): 20 shots; each drops one bolt from the sky on a random point within 3 of her; fire, ice, shock in
    //     turn, each one stack of its status; 12 each, about 240.
    //   元素狂涌 (b): 8 shots; each fans a row of 5 bolts out ahead (the old 元素倾泻's feel); 6 each, about 240.
    //   元素之门 (ult): the gate stands in front of her and slowly pushes forward; 30 shots; each sends a string of three
    //     bolts (fire, ice, shock) out of the gate; the 30th bursts the gate in a ring of the three; 30×3×4 + 3×40 = 480.
    // Effect hooks: SkillMoments.Release at each cast (the gate's at its middle), Segment per shot through FireSupply; the
    // gate burst is the ult's Moment.Last.
    internal sealed partial class WizardPractice
    {
        const float UaSeconds = 15f;
        const int FallShots = 20, FallDamage = 12;
        const float FallRing = 3f, FallCadence = .3f;
        const int SurgeShots = 8, SurgeBolts = 5, SurgeDamage = 6;
        const float SurgeCadence = .4f;
        const int GateShots = 30, GateBoltDamage = 4, GateBurstDamage = 40;
        const float GateCadence = .2f, GateSpeed = .45f;
        static readonly float[] SurgeFan = { 0f, -.8f, .8f, -1.6f, 1.6f };   // depth drift over the bolt's flight, centre out

        /// Fire, ice, shock in turn (index % 3).
        static Element ElementOf(int i) => (i % 3) switch { 0 => Element.Fire, 1 => Element.Ice, _ => Element.Shock };
        static StatusDef StatusOf(int i) => (i % 3) switch { 0 => StatusDef.Burn, 1 => StatusDef.Chill, _ => StatusDef.Shock };
        static Color ColourOf(int i) => (i % 3) switch
        {
            0 => new Color32(255, 128, 64, 255), 1 => new Color32(140, 210, 255, 255), _ => new Color32(255, 230, 96, 255),
        };

        bool BeginFalling()
        {
            var skill = skills[WizardSpell.Falling];
            float power = PowerOf(WizardSpell.Falling);
            if (!FireSupply.Begin(hero, skill, "zebra.ustadi.rapid", hero.GearRapid(FallShots), "发", UaSeconds, FallCadence, n => DropBolt(n, power)))
                return false;
            SkillMoments.Release(hero, skill.id);   // 出手时刻
            return true;
        }

        void DropBolt(int n, float power)
        {
            if (!Active) return;
            float angle = Random.Range(0f, Mathf.PI * 2f), r = Mathf.Lerp(.6f, FallRing, Mathf.Sqrt(Random.value));
            var point = Clamp(At + new Vector2(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r / 1.5f));   // depth counts 1.5× (Distance)
            StartCoroutine(FallAt(point, Mathf.RoundToInt(FallDamage * power), .9f, n, hero.NextSkillRound()));
        }

        IEnumerator FallAt(Vector2 at, int damage, float radius, int element, AmmoRound round = null)
        {
            var color = ColourOf(element);
            var obj = NewVisual("坠落的法弹");
            var art = DrawLoop(obj.transform, "弹体", "orb-loop", "shot-orb", color, .48f, SpriteFactory.Kind.Circle);
            float t = 0;
            while (Active && t < .42f) { t += Time.deltaTime; Place(art, at, Mathf.Lerp(4.9f, .16f, t / .42f)); yield return null; }
            if (Active)
            {
                Flash(at, color, radius * 1.6f);
                var under = new List<Enemy>();
                if (round != null) foreach (var e in Enemy.AttackTargets)
                    if (e && e.Alive && Mathf.Abs(e.X - at.x) <= radius && Mathf.Abs(e.Depth - at.y) <= radius * .55f) under.Add(e);
                Floor.HitArea(hero, at.x, at.y, radius, radius * .55f, damage, damage, HitType.Light, 1.6f, .45f,
                    StatusOf(element), 1, ElementOf(element), move: PlayMoves.Relie(WizardSpell.Falling));
                RoundLands(round, under, at, damage);
                GameAudio.Action(ElementOf(element) switch { Element.Ice => GameAudio.Cue.LandIce, Element.Shock => GameAudio.Cue.LandShock, _ => GameAudio.Cue.LandFire }, at.x);
            }
            RemoveVisual(obj);
        }

        /// The bullet attribute on the enemies one falling bolt struck: its element sticks besides the bolt's own, 爆炸 goes off
        /// once where it came down. 穿透, 追踪, 反弹 and 分裂 have nothing to do on it.
        void RoundLands(AmmoRound round, List<Enemy> under, Vector2 at, int damage)
        {
            if (round == null || under.Count == 0) return;
            var stuck = new HashSet<Enemy>();
            foreach (var e in under) round.Stick(e, hero, stuck);
            if (round.Level(AmmoAffix.Explode) is int blast && blast > 0)
                Shot.Blast(hero, hero, DamageSource.Skill, Element.None, Floor.Point(at.x, at.y, .5f), at.y, blast, damage, damage, under[0], Floor.Order(at.y) + 8, PlayMoves.Relie(WizardSpell.Falling));
        }

        bool BeginSurge()
        {
            var skill = skills[WizardSpell.Waves];
            float power = PowerOf(WizardSpell.Waves);
            if (!FireSupply.Begin(hero, skill, "zebra.ustadi.rapid", hero.GearRapid(SurgeShots), "排", UaSeconds, SurgeCadence,
                    n => { if (Active) StartCoroutine(SurgeRow(n, power, hero.NextSkillRound())); }))
                return false;
            SkillMoments.Release(hero, skill.id);   // 出手时刻
            return true;
        }

        IEnumerator SurgeRow(int n, float power, AmmoRound round)
        {
            var stuck = new HashSet<Enemy>();
            float facing = hero.Facing, depth = hero.Depth;
            var muzzle = hero.View.MuzzleWorld() ?? (hero.Body.GroundPoint + new Vector3(facing * .8f, .8f));
            float height = muzzle.y - hero.Body.GroundPoint.y;
            var step = new WaitForSeconds(.04f);
            for (int i = 0; i < SurgeBolts && Active; i++)
            {
                int element = n + i;
                bool airborne = hero.Body.height > .05f;
                // 主创 12-25「改成从手上出」: in the air a bolt leaves her palm and comes down to the height it flew at before.
                // Only seen: a level bolt hits by the lanes, not by its height (Shot.Update).
                var from = airborne ? AirPalm(facing) : muzzle;
                float start = airborne ? hero.X + facing * .8f : muzzle.x;   // as far on as from the ground, so it reaches as far
                var bolt = Bolt(new Vector2(start, depth), airborne ? SurgeLevel : height, facing, SurgeFan[i], element, SurgeDamage * power, round, stuck, WizardSpell.Waves);
                if (airborne)
                {
                    float rise = from.y - hero.Body.GroundPoint.y;
                    bolt.From(from.x, rise, -Mathf.Max(0f, rise - SurgeLevel) / hero.DropAhead(from.x, facing, SurgeDrop), SurgeLevel);
                }
                FxClip.Play("magic-cast", from, hero.Body.SortingOrder + 8, width: .7f, tint: ColourOf(element), seconds: .25f, share: true);
                if (i < SurgeBolts - 1) yield return step;
            }
            GameAudio.Action(GameAudio.Cue.Magic, muzzle.x, .95f);
        }

        const float SurgeLevel = .8f, SurgeDrop = 3.2f;   // height of a bolt over the floor; with nobody ahead it is down there this far on

        /// Her front palm in zebra-surge-air, from the drawing.
        Vector3 AirPalm(float facing) =>
            hero.Body.GroundPoint + new Vector3(facing * .7f, .6f) * DepthBody.Scale(hero.Depth) + Vector3.up * hero.Body.height;

        /// One tri-colour bolt: the hero's own shot (it flies, pierces and hits like hers) with this element, one stack of
        /// its status and `damage` on average. ScaleDamage leaves the shot its size.
        Shot Bolt(Vector2 from, float height, float facing, float drift, int element, float damage, AmmoRound round, HashSet<Enemy> stuck, WizardSpell spell)
        {
            var def = hero.Def;
            float mean = Mathf.Max(1f, (def.dmgMin + def.dmgMax) * .5f);
            var shot = Shot.Spawn(def, from.x, from.y, height, facing, drift, false, PlayerController.DepthTolerance,
                owner: hero, source: DamageSource.Skill, element: ElementOf(element), status: StatusOf(element), statusStacks: 1,
                tint: ColourOf(element), move: PlayMoves.Relie(spell));
            shot.ScaleDamage(damage / mean);
            shot.AlsoCarry(round, stuck);
            return shot;
        }

        bool OpenElementGate()
        {
            const WizardSpell spell = WizardSpell.ElementGate;
            var skill = skills[spell];
            float power = PowerOf(spell);
            var g = new GateState(At, hero.Facing);
            bool shot = false;
            int shots = hero.GearRapid(GateShots);
            if (!FireSupply.Begin(hero, skill, "zebra.ustadi.rapid", shots, "发", UaSeconds, GateCadence,
                    n => { shot = true; GateVolley(g, n == shots - 1, n, power); },
                    () => { if (gates.TryGetValue(spell, out var open) && open == g) gates.Remove(spell); }))
                return false;
            gates[spell] = g;
            SkillMoments.Release(hero, skill.id, g.at);   // 出手时刻: the gate stands
            StartCoroutine(ElementGateWalk(g));
            Settle(ElementGateClip, () => shot);
            return true;
        }

        IEnumerator ElementGateWalk(GateState g)
        {
            const WizardSpell spell = WizardSpell.ElementGate;
            var door = NewVisual(spell + " · 移动的门");
            var art = ElementDoor.View(door.transform, g);
            LanVisual.Track(door.transform);   // co-op guests draw the door too; its pictures found by name (ResolveSprite)
            GameAudio.Action(GameAudio.Cue.LightGateOpen, g.at.x);
            float time = 0f;
            while (Active && gates.TryGetValue(spell, out var current) && current == g)
            {
                float dt = Time.deltaTime; time += dt;
                g.at.x = Mathf.Clamp(g.at.x + g.facing * GateSpeed * dt, hero.minX + GateState.Skew * .5f, hero.maxX - GateState.Skew * .5f);
                door.transform.position = Floor.Point(g.at.x, g.at.y);
                art.SetPose(ElementDoor.Pose(time));
                yield return null;
            }
            if (gates.TryGetValue(spell, out var last) && last == g) gates.Remove(spell);
            if (hero && hero.TryGetComponent<FireSupply>(out var supply) && supply.IsUsing(skills[spell])) supply.End();
            if (Active && !g.bursts) GameAudio.Action(GameAudio.Cue.LightGateMelt, g.at.x);   // torn outward, GateBurst is heard
            foreach (int pose in ElementDoor.End(time, g.bursts))
            {
                if (!Active) break;
                art.SetPose(pose);
                yield return null;
            }
            RemoveVisual(door);
        }

        void GateVolley(GateState g, bool last, int n, float power)
        {
            if (!Active) return;
            StartCoroutine(GateString(g.Exit(n), g.facing, power, hero.NextSkillRound()));
            if (!last) return;
            g.bursts = true;
            StartCoroutine(GateBurst(g.at, power));
        }

        IEnumerator GateString(Vector2 from, float facing, float power, AmmoRound round)
        {
            var stuck = new HashSet<Enemy>();
            var step = new WaitForSeconds(.05f);
            for (int i = 0; i < 3 && Active; i++)
            {
                Bolt(from, .85f, facing, 0f, i, GateBoltDamage * power, round, stuck, WizardSpell.ElementGate);
                if (i < 2) yield return step;
            }
            GameAudio.Action(GameAudio.Cue.Magic, from.x, .93f);
        }

        /// The last shot (the 30th): the gate bursts in a ring of fire, ice and shock, one after another.
        IEnumerator GateBurst(Vector2 at, float power)
        {
            int damage = Mathf.RoundToInt(GateBurstDamage * power);
            GameFeel.Shake(.22f, .2f);
            FxClip.Play("arcane-burst", Floor.Point(at.x, at.y, .6f), Floor.Order(at.y) + 12, width: 5f, seconds: .5f, share: true);
            var step = new WaitForSeconds(.1f);
            for (int i = 0; i < 3 && Active; i++)
            {
                Flash(at, ColourOf(i), 3.4f + 1.1f * i, .3f);
                Floor.HitArea(hero, at.x, at.y, 2.6f, 1.4f, damage, damage, i == 2 ? HitType.Launch : HitType.Light, 1.6f, .45f,
                    StatusOf(i), 1, ElementOf(i), move: PlayMoves.Relie(WizardSpell.ElementGate));
                GameAudio.Action(GameAudio.Cue.Magic, at.x, .8f + .08f * i);
                if (i < 2) yield return step;
            }
        }
    }
}
