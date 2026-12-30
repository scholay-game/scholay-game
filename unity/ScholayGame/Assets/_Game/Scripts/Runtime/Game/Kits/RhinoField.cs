using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 乌斯塔 II (Ub) middle moves (主创 12-21, outputs/2026-12-21-技能排查/Ub-四人.md): one cast is one big hit after a short
    /// wind-up (RhinoStrikes, about 0.5 s). Nothing is aimed: a ring round his feet or a line along his facing.
    ///   磁暴陷阱 (rhino.ustadi.charge.a): slammed down at his feet. An electric ring of MagnetRadius (its depth flattened to
    ///            RingFlatten of its width, like the game's other rings) arms for MagnetArm s, then zaps Zaps times ZapGap
    ///            apart, ZapDamage to everyone in it each time, with shock. Level 1: 3 × 150 = 450.
    ///   岩浆反射仪 (rhino.ustadi.charge.b): planted just in front of him. Lava sprays out along his facing, LavaLength long
    ///            and LavaHalfDepth either side of his lane, and burns LavaSeconds: LavaTicks hits of LavaTickDamage with burn
    ///            to everyone on the line. Level 1: 6 × 75 = 450.
    /// Damage is times the move's level power, read once at the cast (RhinoStrikes.strikePower). Hits run where the hero is
    /// simulated (the co-op host); the device, its rings and the effect layers are LanVisuals / shared SkillFx, so guests
    /// see them. The skill's cooldown starts when the device is spent (RhinoKit: skill.Lasting(Live)).
    /// Art hooks (SkillMoments): Release when the device goes down; Segment on each zap and on each lava tick.
    public sealed class RhinoField : MonoBehaviour
    {
        internal const string TrapId = "rhino.ustadi.charge.a", MagmaId = "rhino.ustadi.charge.b";
        /// A ring's depth radius over its width radius (the storm's too, RhinoStorm).
        internal const float RingFlatten = .45f;
        internal const float MagnetRadius = 3f, MagnetArm = .5f, ZapGap = .3f;
        internal const int Zaps = 3, ZapDamage = 150;
        internal const float LavaLength = 7f, LavaHalfDepth = .55f, LavaSeconds = 3f, LavaSpread = .04f,
            LavaFirstTick = .3f, LavaTickGap = .5f, ReflectorAhead = .6f;
        internal const int LavaTicks = 6, LavaTickDamage = 75;
        internal static readonly Vector2 MagnetArea = new(MagnetRadius, MagnetRadius * RingFlatten);
        /// The lava line is drawn as Segments overlapping rings (LavaArea each) one after another along the facing.
        internal const int Segments = 7;
        internal static readonly Vector2 LavaArea = new(LavaLength / Segments * .75f, LavaHalfDepth);
        internal static float SegmentX(float start, float facing, int i, float min, float max) =>
            Mathf.Clamp(start + facing * (i + .5f) * (LavaLength / Segments), min, max);

        PlayerController owner;
        Vector2 at;   // the trap's centre, or where the lava line starts (x, depth)
        float age, facing, nextHit;
        float level = 1f;   // the move's level power (RunSkillTuning.Power via RhinoStrikes.strikePower), on every hit
        bool lava;
        int hits, erupted;
        SpriteRenderer device, shadow;
        RhinoFieldFootprint footprint;
        static readonly List<RhinoField> live = new();
        static readonly Color Magnet = new Color32(108, 224, 255, 255);
        static readonly Color LavaLight = new(1f, .48f, .18f);

        /// For tests: zaps (lava: ticks) dealt so far.
        internal int Hits => hits;
        /// The trap's centre, or where the lava line starts (x, depth).
        internal Vector2 At => at;
        internal static RhinoField Of(PlayerController owner, bool lava)
        {
            foreach (var f in live) if (f && f.owner == owner && f.lava == lava) return f;
            return null;
        }
        /// This rhino's trap (lava: magma reflector) is still out; its skill's cooldown waits (RhinoKit.MakeSkill).
        internal static bool Live(PlayerController owner, bool lava) => Of(owner, lava) != null;
        void OnDestroy() => live.Remove(this);

        /// The wind-up is over: the trap goes down at his feet (lava: the reflector just in front of him).
        internal static RhinoField Plant(PlayerController owner, bool lava, float level = 1f)
        {
            var field = new GameObject(lava ? "岩浆反射仪" : "磁暴陷阱").AddComponent<RhinoField>();
            field.owner = owner; field.lava = lava; field.level = level; field.facing = owner.Facing;
            field.at = new Vector2(lava ? Mathf.Clamp(owner.X + owner.Facing * ReflectorAhead, owner.minX, owner.maxX) : owner.X,
                owner.Depth);
            field.nextHit = lava ? LavaFirstTick : MagnetArm;
            live.Add(field);
            field.shadow = WorldUtil.Rect(field.transform, "影", Vector3.zero, new Vector2(.5f, .13f),
                new Color(0, 0, 0, .38f), 0, SpriteFactory.Kind.Circle);
            field.device = WorldUtil.Rect(field.transform, "机关", Vector3.zero, new Vector2(.7f, .7f), Color.white, 0);
            var sprite = GameSprites.Get(lava ? "rhino-magma-disc" : "rhino-magnet-trap");
            if (sprite)
            {
                field.device.sprite = sprite;
                field.device.transform.localScale = Vector3.one * (.74f / sprite.bounds.size.x);
            }
            field.shadow.transform.position = Floor.Point(field.at.x, field.at.y, .025f);
            field.shadow.sortingOrder = Floor.Order(field.at.y) + 1;
            field.device.transform.position = Floor.Point(field.at.x, field.at.y, .19f);
            field.device.sortingOrder = Floor.Order(field.at.y) + 6;
            LanVisual.Track(field);   // the device and its shadow; the footprint tracks its own rings
            field.footprint = RhinoFieldFootprint.Create(field.transform, lava);
            field.footprint.Place(field.at, field.facing, owner.minX, owner.maxX, lava ? 0 : 1, .6f);
            FxClip.Play("ground-slam", Floor.Point(field.at.x, field.at.y), Floor.Order(field.at.y) + 3, width: 1.6f,
                squash: DepthBody.DepthToScreen, share: true);
            GameAudio.Action(GameAudio.Cue.GroundSlam, field.at.x, lava ? .78f : 1.13f);
            GameFeel.Shake(.07f, .1f);
            SkillMoments.Release(owner, lava ? MagmaId : TrapId, field.at);   // 出手时刻 (美术的特效接口)
            return field;
        }

        void Update()
        {
            if (!owner || !owner.IsAlive || owner.Def.id != "rhino") { Destroy(gameObject); return; }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            age += dt;
            if (lava) TickLava(); else TickMagnet();
        }

        // ---- 磁暴陷阱

        void TickMagnet()
        {
            // Preserve the number of zaps across a slow frame.
            while (hits < Zaps && age >= nextHit)
            {
                Discharge(hits);
                hits++;
                nextHit += ZapGap;
            }
            bool armed = hits == 0;
            device.color = armed ? Color.Lerp(Color.white, Magnet, .5f + .5f * Mathf.Sin(age * 18f)) : Magnet;
            footprint.Place(at, facing, owner.minX, owner.maxX, 1, armed ? .6f + .25f * age / MagnetArm : .92f);
            if (hits >= Zaps && age >= nextHit) Destroy(gameObject);   // one gap after the last zap
        }

        void Discharge(int zap)
        {
            int order = Floor.Order(at.y) + 10;
            var pos = Floor.Point(at.x, at.y, .16f);
            bool last = zap == Zaps - 1;
            RhinoFieldFx.Play(RhinoFieldFx.Burst, pos, 2f * MagnetArea.x, last ? 3.1f : zap == 0 ? 2.85f : 2.4f, order, (zap & 1) != 0);
            SkillFx.Flash(Floor.Point(at.x, at.y, .8f), Magnet, 4f, last ? 2.4f : 1.6f, .35f, share: true);
            SkillMoments.Segment(owner, TrapId, zap, Zaps, at);   // 每段回调 (美术的特效接口)
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!InRing(enemy)) continue;
                var result = DamageSystem.Deal(new DamagePacket {
                    attacker = owner, owner = owner, source = DamageSource.Skill, element = Element.Shock,
                    min = Mathf.RoundToInt(ZapDamage * level), max = Mathf.RoundToInt((ZapDamage + 8) * level), procCoef = .3f, move = TrapId,
                    status = StatusDef.Shock, statusStacks = 1,
                    reaction = new HitInfo { type = last ? HitType.Heavy : HitType.Light, knock = last ? 1f : .2f,
                        shake = .1f, dirX = enemy.X >= at.x ? 1f : -1f, point = enemy.Center }
                }, enemy);
                if (result.damage > 0 && enemy) RhinoFieldFx.Electrify(pos, enemy);
            }
            GameAudio.Action(GameAudio.Cue.TrapZap, at.x, last ? .85f : 1f + .05f * zap, gain: last ? 1.3f : 1f);
            if (last) GameFeel.Shake(.12f, .16f);
        }

        bool InRing(Enemy enemy)
        {
            if (!enemy || !enemy.Alive || enemy.Height > 2.2f) return false;
            float dx = (enemy.X - at.x) / MagnetArea.x, dz = (enemy.Depth - at.y) / MagnetArea.y;
            return dx * dx + dz * dz <= 1f;
        }

        // ---- 岩浆反射仪

        SoundLoop boiling;
        void TickLava()
        {
            // the spray runs out along the line, one segment every LavaSpread
            while (erupted < Segments && age >= erupted * LavaSpread) Erupt(erupted++);
            while (hits < LavaTicks && age >= nextHit)
            {
                Burn(hits);
                hits++;
                nextHit += LavaTickGap;
            }
            float fade = Mathf.Clamp01((LavaSeconds - age) / .35f);
            device.color = Color.Lerp(Color.white, LavaLight, .35f + .25f * Mathf.Sin(age * 9f));
            footprint.Place(at, facing, owner.minX, owner.maxX, erupted, .92f * fade);
            if (age < LavaSeconds - 1.2f) boiling.Tick(GameAudio.Cue.LavaLoop, at.x + facing * LavaLength * .5f);
            if (age >= LavaSeconds && hits >= LavaTicks) Destroy(gameObject);
        }

        // The spray's layers (planning/特效制作规范.md, the magma reflector sample): on the first segment the scorched ground
        // and the fissure glow open and stay for the burn; every segment adds smoke, basalt spikes, a lava spurt and sparks
        // at its own point (mirrored every other one); a lava light at the start, the middle and the end, and a shake at the end.
        void Erupt(int segment)
        {
            bool flip = facing < 0f;
            float depth = at.y, x = SegmentX(at.x, facing, segment, owner.minX, owner.maxX);
            int order = Floor.Order(depth);
            if (segment == 0)
            {
                float first = SegmentX(at.x, facing, 0, owner.minX, owner.maxX);
                float last = SegmentX(at.x, facing, Segments - 1, owner.minX, owner.maxX);
                SkillFx.Play("magma-scorch", Floor.Point((first + last) * .5f, depth), -16, flip, hold: LavaSeconds - .8f, fade: .6f);
                SkillFx.Play("magma-fissure-glow", Floor.Point(at.x, depth, .01f), -15, flip,
                    frameSeconds: .09f, hold: LavaSeconds - 1f, fade: .7f, brightness: .8f, stopAt: 4);   // held at its brightest, then fades
            }
            bool turn = flip ^ ((segment & 1) != 0);
            var foot = Floor.Point(x, depth);
            bool end = segment == Segments - 1;
            SkillFx.Play("magma-smoke", foot, order + 3, turn, fade: .3f, brightness: .55f);   // soot, not steam
            SkillFx.Play("magma-spikes", foot, order + 4 + segment, turn, fade: .25f);
            SkillFx.Play("magma-spurt", foot, order + 6 + segment, turn, brightness: end ? 1.25f : 1f);
            SkillFx.Play("magma-sparks", foot, order + 8 + segment, !turn);
            if (segment == 0 || segment == Segments / 2 || end)
                SkillFx.Flash(Floor.Point(x, depth, .6f), LavaLight, end ? 3.2f : 2.5f, end ? 2.4f : 1.5f, end ? .6f : .4f, share: true);
            if (segment == 0 || end) GameAudio.Action(GameAudio.Cue.GroundSlam, x, end ? .8f : 1.05f);
            if (end) GameFeel.Shake(.2f, .26f);
        }

        void Burn(int tick)
        {
            float far = SegmentX(at.x, facing, Segments - 1, owner.minX, owner.maxX);
            SkillMoments.Segment(owner, MagmaId, tick, LavaTicks, new Vector2((at.x + far) * .5f, at.y));   // 每段回调 (美术的特效接口)
            // the line keeps boiling: a spurt at a couple of points along it each tick
            for (int k = 0; k < 2; k++)
            {
                int segment = (tick * 3 + k * 4 + 1) % Segments;
                var foot = Floor.Point(SegmentX(at.x, facing, segment, owner.minX, owner.maxX), at.y);
                SkillFx.Play("magma-spurt", foot, Floor.Order(at.y) + 6, ((tick + k) & 1) != 0, brightness: .8f);
            }
            float lo = Mathf.Min(at.x, at.x + facing * LavaLength), hi = Mathf.Max(at.x, at.x + facing * LavaLength);
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || enemy.Height > 1.2f) continue;
                if (enemy.X + enemy.halfWidth < lo || enemy.X - enemy.halfWidth > hi) continue;
                if (Mathf.Abs(enemy.Depth - at.y) > LavaHalfDepth) continue;
                DamageSystem.Deal(new DamagePacket {
                    attacker = owner, owner = owner, source = DamageSource.Skill, element = Element.Fire,
                    min = Mathf.RoundToInt(LavaTickDamage * level), max = Mathf.RoundToInt((LavaTickDamage + 5) * level), procCoef = .35f, move = MagmaId,
                    status = StatusDef.Burn, statusStacks = 1,
                    reaction = new HitInfo { tick = true, type = HitType.Light, dirX = facing, point = enemy.Center }
                }, enemy);
            }
        }
    }
}
