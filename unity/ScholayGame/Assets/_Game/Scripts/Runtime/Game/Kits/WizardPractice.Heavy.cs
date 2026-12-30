using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 热烈's Ub, 乌斯塔 II (主创 12-21, 「长一档，按草案」): low frequency, one big hit. A short wind-up (HeaveSeconds, she raises
    // the sword and stands still), no charging, no holding, nothing aimed, no homing: a straight line along her facing or a
    // ring round herself. Cooldowns 8 s / 14 s (SkillRules.Cooldown, route 3). Damage at skill level 1, times the level power
    // taken once at the cast (PowerOf).
    //   天外之力 (zebra.ustadi.charge.a): a rain of meteors (主创 12-25: the range and the order of DNF's 空投支援). Slantwise from behind
    //     her, one every MeteorEvery, three lanes in turn, from just ahead of her out to MeteorLength along her facing; the last and
    //     biggest one lands at the far end and knocks down. The first lands as the wind-up ends. An enemy standing in it takes four to
    //     six: some 300 in all.
    //   地火 (zebra.ustadi.charge.b): the floor round her cracks in a ring (GeyserRadius across, GeyserDepth deep) as the
    //     wind-up starts; when it ends lava bursts up out of the ring: 360 and a stack of burn to everyone inside, thrown up.
    //   火焰之门 (zebra.ustadi.charge.ult) lives in WizardPractice.Gates.cs: the gate pushes forward 7 s laying fire strips;
    //     about 720 to an enemy standing in its path.
    // A hit that hurts or knocks her down in the wind-up loses the move: nothing goes off (AimInput); the cooldown was spent.
    // Effect hooks (SkillMoments): Release when the damage begins (the meteor lands, the lava bursts, the gate's first strip);
    // Segment per hit stage: the first meteor's landing (0) and the last one's (1); the ring cracking (0) and bursting (1); each
    // of the gate's 14 strips.
    internal sealed partial class WizardPractice
    {
        internal const float HeaveSeconds = .5f;
        internal const int MeteorCount = 20, MeteorDamage = 60, MeteorLastDamage = 120, GeyserDamage = 360;
        // 9 ahead is as far as the picture goes with her in the middle; three lanes MeteorLane apart in depth
        internal const float MeteorFrom = 1.3f, MeteorLength = 9f, MeteorEvery = .09f, MeteorLane = .95f, MeteorReach = 1.05f, MeteorDeep = 1f;
        const float MeteorFall = .42f, MeteorLastWait = .16f, MeteorBehind = 3.2f, MeteorTop = 6.6f, MeteorHeight = .3f, FirePathSeconds = 1.6f;
        internal const float GeyserRadius = 3f, GeyserDepth = 2f;
        const int GeyserBursts = 10;

        bool heaving;
        float heaveStart;
        LayeredClip heaveClip;   // the move's own body motion; null = the old shared zebra-cast
        internal const string MeteorCallClip = "zebra-meteor-call";
        /// For tests: how many the last 天外之力 and the last 地火 struck.
        internal int MeteorHits { get; private set; }
        /// ... how many of its rocks came down, and how many blows they dealt.
        internal int MeteorRocks { get; private set; }
        internal int MeteorBlows { get; private set; }
        internal int GeyserHits { get; private set; }

        /// The wind-up: she stands in the cast pose (AimInput) with a fire glow at the sword's tip.
        void BeginHeave(string clipId = null)
        {
            heaving = true; heaveStart = Time.time;
            heaveClip = clipId != null ? hero.assets.Clip(clipId) : null;
            var hand = hero.View.MuzzleWorld() ?? (hero.Body.GroundPoint + new Vector3(hero.Facing * .6f, .9f));
            if (heaveClip && heaveClip.HasBakedWeapon)   // where the sword will be, not where it hangs now
                hand = hero.View.transform.TransformPoint(heaveClip.bakedMuzzle[heaveClip.impactFrame - 1]);
            FxClip.Play("charge-fire", hand, hero.Body.SortingOrder + 8, width: 1f, seconds: HeaveSeconds, share: true);
            GameAudio.Action(GameAudio.Cue.Magic, hero.X, .75f);
        }

        /// The wind-up's body: the clip up to its impact frame over HeaveSeconds (these moves cannot be cast in the air).
        void ShowHeave(float progress)
        {
            if (heaveClip) hero.PracticeFrame(heaveClip, Mathf.Min(heaveClip.FrameAt(progress * heaveClip.FrameStart(heaveClip.impactFrame)), heaveClip.impactFrame - 1));
            else hero.ShowWizardToss(progress);
        }

        /// The rest of the clip from the moment the move lands. Only a picture: she is free already, and a step, a jump, a blow, another
        /// skill or a hit ends it at once.
        /// `over`: anything else that ends it.
        IEnumerator HeaveSettle(LayeredClip clip, System.Func<bool> over = null)
        {
            if (!clip) yield break;
            for (float t = clip.FrameStart(clip.impactFrame), end = clip.FrameStart(clip.FrameCount); t < end; t += Time.deltaTime)
            {
                if (!Active || OccupiesControls || flicking || palming || fisting || releasing || hero.State != PlayerState.Free || hero.Moving ||
                    hero.CastingSkill != null || hero.Body.height > .05f || over != null && over()) yield break;
                hero.PracticeFrame(clip, clip.FrameAt(t));
                yield return null;
            }
        }

        // ---- 天外之力
        /// One rock of the rain: when it lands, where, how wide it is drawn; its picture while it is in the air.
        sealed class Meteor { internal float lands, size; internal Vector2 at; internal bool last; internal GameObject root; internal SpriteRenderer art; }

        IEnumerator MeteorRain(float power)
        {
            const WizardSpell spell = WizardSpell.Meteor;
            string id = IdOf(spell);
            BeginHeave(MeteorCallClip);
            MeteorHits = MeteorRocks = MeteorBlows = 0;
            float facing = hero.Facing, began = Time.time;
            var from = At;
            var struck = new HashSet<Enemy>();
            // near to far, three lanes in turn: her own, the far one, the near one; no two rocks in line or in step
            var falling = new List<Meteor>();
            for (int i = 0; i < MeteorCount; i++)
            {
                bool last = i == MeteorCount - 1;
                float along = Mathf.Lerp(MeteorFrom, MeteorLength, i / (MeteorCount - 1f)) + (last ? 0f : Random.Range(-.2f, .2f));
                float lane = last ? 0f : (i % 3 == 1 ? 1f : i % 3 == 2 ? -1f : 0f) * MeteorLane + Random.Range(-.18f, .18f);
                falling.Add(new Meteor
                {
                    lands = HeaveSeconds + i * MeteorEvery + (i == 0 || last ? 0f : Random.Range(-.03f, .03f)) + (last ? MeteorLastWait : 0f),
                    at = Clamp(from + new Vector2(facing * along, lane)), size = last ? 1.5f : Random.Range(.66f, .98f), last = last,
                });
            }

            GameAudio.Action(GameAudio.Cue.MeteorRoll, hero.X + facing * 2f, delay: Mathf.Max(0f, HeaveSeconds - .5f));
            while (falling.Count > 0)
            {
                // struck in the wind-up: the ones on their way are gone with it. Once the first has landed the rain goes on by itself
                if (!Active || Time.time - began < HeaveSeconds && !heaving) { heaving = false; Drop(); yield break; }
                float now = Time.time - began;
                for (int i = 0; i < falling.Count; i++)
                {
                    var m = falling[i];
                    float u = 1f - (m.lands - now) / MeteorFall;
                    if (u < 0f) continue;
                    if (u >= 1f) { falling.RemoveAt(i--); Land(m); continue; }
                    // slantwise from behind her, the way the first one always came
                    var sky = new Vector2(m.at.x - facing * MeteorBehind, m.at.y);
                    if (!m.art)
                    {
                        m.root = NewVisual("天外之力");
                        m.art = DrawLoop(m.root.transform, "陨石", "meteor-loop", "relie-meteor", Color.white, m.size, SpriteFactory.Kind.Star);
                        if (m.art.TryGetComponent(out FxLoop loop)) loop.Skip(Random.value * .6f);
                        var way = Floor.Point(m.at.x, m.at.y, MeteorHeight) - Floor.Point(sky.x, sky.y, MeteorTop);
                        m.art.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg + 90f);   // the clip's head points down
                        Place(m.art, sky, MeteorTop, 12);
                        LanVisual.Track(m.root.transform);
                    }
                    float ease = Mathf.Pow(u, 1.35f);
                    Place(m.art, Vector2.Lerp(sky, m.at, ease), Mathf.Lerp(MeteorTop, MeteorHeight, ease), 12);
                }
                yield return null;
            }

            void Drop() { foreach (var m in falling) if (m.root) RemoveVisual(m.root); falling.Clear(); }

            void Land(Meteor m)
            {
                if (m.root) RemoveVisual(m.root);
                if (MeteorRocks++ == 0)
                {   // 出手时刻
                    heaving = false;
                    StartCoroutine(HeaveSettle(heaveClip));
                    SkillMoments.Release(hero, id, m.at);
                    SkillMoments.Segment(hero, id, 0, 2, m.at);
                }
                if (m.last) SkillMoments.Segment(hero, id, 1, 2, m.at);
                FxClip.Play(m.last ? "lava-burst" : "bomb-blast", Floor.Point(m.at.x, m.at.y), Floor.Order(m.at.y) + 12, width: m.last ? 2.6f : m.size * 2.3f, share: true);
                if (m.last) Flash(m.at, Ember, 2f, .1f);
                if (m.last || MeteorRocks % 3 == 1)   // the floor goes on burning here and there
                    FxClip.Play("ground-fire", Floor.Point(m.at.x, m.at.y, .04f), Floor.Order(m.at.y) + 2, width: m.last ? 1.7f : m.size * 1.25f, loop: true,
                        duration: FirePathSeconds, fade: .5f, share: true);
                GameAudio.Action(GameAudio.Cue.GroundSlam, m.at.x, m.last ? .8f : Random.Range(.95f, 1.2f));
                GameFeel.Shake(m.last ? .22f : .08f, m.last ? .18f : .1f);
                float reach = m.last ? MeteorReach * 1.4f : MeteorReach, deep = m.last ? MeteorLane + .4f : MeteorDeep;
                int damage = Mathf.RoundToInt((m.last ? MeteorLastDamage : MeteorDamage) * power);
                foreach (var e in Enemy.AttackTargets.ToArray())
                {
                    if (!e || !e.Alive || e.Height > 1.2f) continue;
                    if (Mathf.Abs(e.X - m.at.x) > reach + e.halfWidth || Mathf.Abs(e.Depth - m.at.y) > deep) continue;
                    if (struck.Add(e)) MeteorHits++;
                    MeteorBlows++;
                    Hit(e, damage, Element.Fire, m.last ? HitType.Down : HitType.Light, knock: .35f,
                        contact: Floor.Point(Mathf.Clamp(m.at.x, e.X - e.halfWidth, e.X + e.halfWidth), e.Depth, MeteorHeight), move: id);
                }
            }
        }

        // ---- 地火
        IEnumerator GroundFire(float power)
        {
            const WizardSpell spell = WizardSpell.Geyser;
            string id = IdOf(spell);
            BeginHeave(GroundFireClip);
            GeyserHits = 0;
            var at = At;
            int damage = Mathf.RoundToInt(GeyserDamage * power);
            var root = NewVisual("地火");
            var ringObj = new GameObject("裂地一圈"); ringObj.transform.SetParent(root.transform, false);
            var ring = ringObj.AddComponent<SpriteRenderer>();
            FloorDecal.Target(ring, at.x, at.y, GeyserRadius, new Color(Ember.r, Ember.g, Ember.b, .35f), GeyserDepth);
            ring.sortingOrder = Floor.Order(at.y) + 1;
            LanVisual.Track(root.transform);

            // the crack: the ring shows at once and glows hotter over the wind-up
            SkillMoments.Segment(hero, id, 0, 2, at);
            GameAudio.Action(GameAudio.Cue.GroundSlam, at.x, 1.15f);
            GameFeel.Shake(.06f, .3f);
            for (float t = 0f; t < HeaveSeconds; t += Time.deltaTime)
            {
                if (!Active || !heaving) { heaving = false; RemoveVisual(root); yield break; }
                ring.color = new Color(Ember.r, Ember.g, Ember.b, Mathf.Lerp(.35f, .95f, t / HeaveSeconds));
                yield return null;
            }
            heaving = false;
            if (!Active) { RemoveVisual(root); yield break; }

            // the burst: 出手时刻. She throws both arms up with it
            Settle(GroundFireClip);
            SkillMoments.Release(hero, id, at);
            SkillMoments.Segment(hero, id, 1, 2, at);
            for (int i = 0; i < GeyserBursts; i++)
            {
                float angle = (i + .5f) * Mathf.PI * 2f / GeyserBursts;
                var point = Clamp(at + new Vector2(Mathf.Cos(angle) * GeyserRadius * .85f, Mathf.Sin(angle) * GeyserDepth * .85f));
                FxClip.Play("lava-burst", Floor.Point(point.x, point.y), Floor.Order(point.y) + 6, width: 1.4f, share: true);
            }
            Flash(at, Ember, GeyserRadius * 2f, .1f);
            GameAudio.Action(GameAudio.Cue.StatusBurst, at.x, .8f);
            GameFeel.Shake(.24f, .2f);
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e || !e.Alive || e.Height > 1.2f) continue;
                float dx = Mathf.Max(0f, Mathf.Abs(e.X - at.x) - e.halfWidth) / GeyserRadius, dd = (e.Depth - at.y) / GeyserDepth;
                if (dx * dx + dd * dd > 1f) continue;
                GeyserHits++;
                Hit(e, damage, Element.Fire, HitType.Launch, StatusDef.Burn);
            }
            for (float t = 0f; t < .45f && Active; t += Time.deltaTime)
            {
                ring.color = new Color(Ember.r, Ember.g, Ember.b, Mathf.Lerp(.95f, 0f, t / .45f));
                yield return null;
            }
            RemoveVisual(root);
        }
    }
}
