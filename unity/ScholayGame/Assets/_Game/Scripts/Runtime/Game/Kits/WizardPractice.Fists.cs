using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Tb, grown out of 两仪掌法 (K+L), rebuilt 12-21 (主创「Ta Tb 就按这版」): the middle moves and the ultimate are
    // ComboStance stances. The cast gives N segments; each tap of K plays one (a tap that reaches no one still spends it),
    // 15 seconds to use them, and the cooldown (5 s, 10 s) starts when they or the time run out. Every fist strikes
    // straight ahead on her depth line (-.2 to 1.6 in front, .55 deep); nothing is aimed.
    //   少阳拳 (zebra.tajriba.combo.a): black, black, black, white. A black fist deals 25 and lays one 阴 (YinMark, the
    //      same 阴 as 两仪掌法's K); the white fist sets the 阴 off: 45 + 40 for each (8 at most). 240 with the three.
    //   少阴拳 (zebra.tajriba.combo.b): black, white, white, white. The black fist deals 30 and lays one 阴; each white
    //      fist sets off the same batch of 阴 again (taken at the first white, cleared after the third): 30 + 40 for each,
    //      three times. 240 with the one 阴.
    //   八卦阵 (zebra.tajriba.combo.ult): the gate stands up in front of her and stays while the stance lasts; 8
    //      segments, each K sends one trigram flying out of the gate along her depth line (up to 7): it strikes the first
    //      enemy it meets for 30 and sticks there (or hangs where it ran out). Once the 8th is out, all eight go off together,
    //      30 each around them. 480 when all eight find the same one. Should the 15 s run out first, what is out goes off.
    // The segments show as the stance's lamps over her head; the white fists (and the last trigram) are its finisher lamps.
    // Damage at skill level 1, times RunSkillTuning.Power taken when the stance is cast.
    internal sealed partial class WizardPractice
    {
        internal const string FistGroup = "zebra.tajriba.combo";
        internal const int ShaoyangBlack = 25, ShaoyangWhite = 45, ShaoyangPerYin = 40,
            ShaoyinBlack = 30, ShaoyinWhite = 30, ShaoyinPerYin = 40, TrigramHit = 30, TrigramBlast = 30, TrigramCount = 8;
        internal const float FistReach = 1.6f, FistDepth = .55f, TrigramReach = 7f, TrigramSpeed = 12f;
        const float FistStep = .3f, WhiteStep = .5f;
        // 主创 12-21「每段的动作都要独立有区别」: each segment's pose comes from SegmentMotions (the art's clip for the segment,
        // else these stand-ins by segment: three different black fists, and three different white ones so 少阴拳's three
        // whites in a row differ). The strike frame and the length are the chosen clip's own.
        static readonly string[] BlackClips = { "zebra-sword-peach-melee-1", "zebra-sword-peach-melee-2", "zebra-sword-peach-melee-3" };
        static readonly string[] WhiteClips = { YangPalmClip, "zebra-sword-peach-melee", "zebra-sword-peach-staff-flick" };

        bool fisting;
        int fistSegment;
        float fistPower = 1f;
        readonly Dictionary<Enemy, int> yinSnapshot = new();

        /// For tests: the enemies the last fist reached, the 阴 its white fist set off, and the trigrams' last blast.
        internal int FistHits { get; private set; }
        internal int FistLayers { get; private set; }
        internal int TrigramBlastHits { get; private set; }

        /// The stance's rounds: 4 for the fists, 8 for 八卦阵; the white fists (and the last trigram) are its finishers.
        bool BeginFists(WizardSpell spell)
        {
            if (!skills.TryGetValue(spell, out var skill)) return false;
            bool gate = spell == WizardSpell.TrigramGate;
            int rounds = gate ? TrigramCount : 4;
            int finishers = spell switch { WizardSpell.Yang => 1 << 3, WizardSpell.Yin => 0b1110, _ => 1 << (TrigramCount - 1) };
            float power = PowerOf(spell);
            if (!ComboStance.Begin(hero, skill, FistGroup, rounds, 15f, () => FistRound(spell), () => fisting, finishers)) return false;
            fistSegment = 0;
            fistPower = power;
            yinSnapshot.Clear();
            if (gate) StartCoroutine(TrigramGateStand(skill));
            return true;
        }

        static bool WhiteFist(WizardSpell spell, int segment) => spell switch
        {
            WizardSpell.Yang => segment == 3,
            WizardSpell.Yin => segment > 0,
            _ => segment == TrigramCount - 1,
        };

        /// One segment: false (not spent) while she cannot strike.
        bool FistRound(WizardSpell spell)
        {
            if (!Active || fisting || flicking || palming || hero.State != PlayerState.Free || hero.Body.height > .05f) return false;
            int segment = fistSegment;
            bool white = WhiteFist(spell, segment);
            string id = skills.TryGetValue(spell, out var skill) ? skill.id : null;
            var clip = SegmentMotions.Clip(hero, id, segment, white ? WhiteClips : BlackClips);
            if (!clip) return false;
            fistSegment++;
            StartCoroutine(FistMove(spell, segment, white, clip));
            return true;
        }

        IEnumerator FistMove(WizardSpell spell, int segment, bool white, LayeredClip clip)
        {
            fisting = true;
            hero.CancelRangedInput();
            GameAudio.Swing(hero, white ? 3 : segment % 2);
            float face = hero.Facing, end = clip.FrameStart(clip.FrameCount);
            float strike = clip.FrameStart(Mathf.Clamp(clip.impactFrame > 0 ? clip.impactFrame : 3, 1, clip.FrameCount - 1));
            float step = spell == WizardSpell.TrigramGate ? 0f : white ? WhiteStep : FistStep, slid = 0f;
            bool struck = false;
            for (float t = 0f; t < end; t += Time.deltaTime)
            {
                if (!Active || hero.State is PlayerState.Hurt or PlayerState.Down) { fisting = false; yield break; }
                float want = step * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, strike, t)) - slid;
                if (want > 0f) { slid += want; Slide(face, want); }
                hero.PracticePose(clip, t / end);
                if (!struck && t >= strike)
                {
                    struck = true;
                    if (spell == WizardSpell.TrigramGate) StartCoroutine(TrigramFlight(segment));
                    else FistLands(spell, segment, white, face);
                }
                yield return null;
            }
            fisting = false;
        }

        void FistLands(WizardSpell spell, int segment, bool white, float face)
        {
            var at = At;
            var point = Floor.Point(at.x + face * .9f, at.y, .95f + hero.Body.height);
            if (white) FxClip.Play("blast-wind", point, hero.Body.SortingOrder + 10, width: 1.7f, flip: face < 0f, tint: Bone, share: true);
            else FxClip.Play("punch-flash", point, hero.Body.SortingOrder + 10, width: 1.1f, flip: face < 0f, tint: Violet, share: true);
            GameAudio.Action(white ? GameAudio.Cue.SwingHeavy : GameAudio.Cue.Hit, hero.X, white ? 1.1f : 1.2f);
            bool yang = spell == WizardSpell.Yang;
            FistHits = FistLayers = 0;
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e || !e.Alive || e.Height > 1.6f || Mathf.Abs(e.Depth - at.y) > FistDepth) continue;
                float ahead = (e.X - at.x) * face;
                if (ahead + e.halfWidth < -.2f || ahead - e.halfWidth > FistReach) continue;
                FistHits++;
                if (!white)
                {   // a black fist: one 阴, and a light blow
                    if (e.Status) e.Status.Apply(YinMark, 1, hero);
                    Hit(e, Mathf.RoundToInt((yang ? ShaoyangBlack : ShaoyinBlack) * fistPower), move: PlayMoves.Relie(spell));
                    continue;
                }
                int layers = Mathf.Min(YinLayers, YinOn(e));
                if (!yang)
                {   // 少阴拳: the same batch goes off three times (the count taken at the first white fist that reaches it)
                    if (!yinSnapshot.TryGetValue(e, out int saved)) yinSnapshot[e] = saved = layers;
                    layers = saved;
                }
                if (yang || segment == 3) { if (e.Status) e.Status.Clear(YinMark); }
                FistLayers += layers;
                int damage = yang ? ShaoyangWhite + ShaoyangPerYin * layers : ShaoyinWhite + ShaoyinPerYin * layers;
                Hit(e, Mathf.RoundToInt(damage * fistPower), Element.None, HitType.Heavy, move: PlayMoves.Relie(spell));
                if (layers > 0) Flash(AtEnemy(e), Bone, .6f + .1f * layers, .8f);   // the 阴 going off, bigger the more there were
            }
            if (white && FistLayers > 0)
            {
                GameAudio.Action(GameAudio.Cue.StatusBurst, hero.X, 1.2f);
                GameFeel.Shake(.06f + .01f * Mathf.Min(FistLayers, 12), .12f);
            }
            if (!yang && segment == 3) yinSnapshot.Clear();
        }

        // ---- 八卦阵
        sealed class Trigram
        {
            internal GameObject obj;
            internal Vector2 at;
            internal float height;
            internal Enemy on;
            internal float offset;
        }
        const string TrigramSign = "trigram-sign";   // scripts/trigram_signs.py
        readonly List<Trigram> trigrams = new();
        int trigramsFlying;
        bool trigramsLanded;   // the 8th is out and has stopped: all of them go off

        IEnumerator TrigramGateStand(Skill skill)
        {
            const WizardSpell spell = WizardSpell.TrigramGate;
            DetonateTrigrams(false);   // a stance cast again over old ones: those go first
            var g = new GateState(At, hero.Facing);
            gates[spell] = g;
            trigramsLanded = false;
            var door = NewVisual("八卦阵 · 门");
            var art = TrigramDoor.View(door.transform, g);
            door.transform.position = Floor.Point(g.at.x, g.at.y);
            LanVisual.Track(door.transform);
            GameAudio.Action(GameAudio.Cue.LightGateOpen, g.at.x);
            var stance = hero.GetComponent<ComboStance>();
            float time = 0f;
            for (; Active && gates.TryGetValue(spell, out var current) && current == g; time += Time.deltaTime)
            {
                art.SetPose(TrigramDoor.Pose(time));
                FollowTrigrams();
                if (trigramsLanded) { DetonateTrigrams(true); break; }
                bool on = stance && stance.IsUsing(skill);
                if (!on && !fisting && trigramsFlying == 0) { DetonateTrigrams(true); break; }   // 15 s up, or replaced
                yield return null;
            }
            if (gates.TryGetValue(spell, out var last) && last == g) gates.Remove(spell);
            if (Active) GameAudio.Action(GameAudio.Cue.LightGateMelt, g.at.x);
            foreach (int pose in TrigramDoor.End(time, false))
            {
                if (!Active) break;
                art.SetPose(pose);
                yield return null;
            }
            RemoveVisual(door);
        }

        IEnumerator TrigramFlight(int index)
        {
            if (!gates.TryGetValue(WizardSpell.TrigramGate, out var g)) yield break;
            trigramsFlying++;
            var from = g.Mouth(hero.Depth);
            float face = g.facing;
            var obj = NewVisual("八卦飞符");
            var signs = Motion(TrigramSign);   // brush strokes, .53 wide: row r from the bottom is broken when bit r of index is set
            var sign = Draw(obj.transform, "卦象", "relie-" + TrigramSign, Color.white, .55f, SpriteFactory.Kind.Square);
            if (index < signs.Length)
            {
                sign.sprite = signs[index];
                sign.transform.localScale = Vector3.one * (.61f / signs[index].bounds.size.x);
            }
            sign.transform.localPosition = new Vector3(0f, .12f);
            sign.sortingOrder = Floor.Order(from.y) + 12;
            LanVisual.Track(obj.transform);
            var mark = new Trigram { obj = obj, at = from, height = .65f + (index % 3) * .15f, offset = (index - 3.5f) * .08f };
            trigrams.Add(mark);
            FxClip.Play("magic-cast", Floor.Point(from.x, from.y, mark.height), Floor.Order(from.y) + 12, width: .8f, tint: Bone,
                seconds: .25f, share: true);
            GameAudio.Action(GameAudio.Cue.Magic, from.x, .9f + .04f * index);
            for (float travelled = 0f; Active && travelled < TrigramReach && trigrams.Contains(mark);)
            {
                float before = mark.at.x, step = Time.deltaTime * TrigramSpeed;
                mark.at.x += face * step; travelled += step;
                obj.transform.position = Floor.Point(mark.at.x, mark.at.y, mark.height);
                Enemy hit = null;
                foreach (var e in Enemy.AttackTargets)
                    if (e && e.Alive && e.X + e.halfWidth >= Mathf.Min(before, mark.at.x) &&
                        e.X - e.halfWidth <= Mathf.Max(before, mark.at.x) && Mathf.Abs(e.Depth - mark.at.y) < .5f)
                    {
                        if (e.LetsPast) { Hit(e, Mathf.RoundToInt(TrigramHit * fistPower)); continue; }   // a crate: it flies on
                        hit = e; break;
                    }
                if (hit)
                {
                    mark.on = hit;
                    Flash(AtEnemy(hit), Violet, .75f, mark.height);
                    Hit(hit, Mathf.RoundToInt(TrigramHit * fistPower));
                    break;
                }
                yield return null;
            }
            trigramsFlying = Mathf.Max(0, trigramsFlying - 1);
            if (index == TrigramCount - 1) trigramsLanded = true;
        }

        /// The stuck trigrams ride on their enemy; one whose enemy fell stays where it was.
        void FollowTrigrams()
        {
            foreach (var t in trigrams)
            {
                if (!t.obj) continue;
                if (t.on && t.on.Alive) t.at = AtEnemy(t.on) + Vector2.right * t.offset;
                else t.on = null;
                t.obj.transform.position = Floor.Point(t.at.x, t.at.y, t.height);
            }
        }

        /// All the trigrams out go off together, each around where it is.
        void DetonateTrigrams(bool blast)
        {
            TrigramBlastHits = 0;
            if (blast && Active && trigrams.Count > 0)
            {
                int damage = Mathf.RoundToInt(TrigramBlast * fistPower);
                foreach (var t in trigrams)
                {
                    Flash(t.at, Violet, 1.4f, t.height);
                    TrigramBlastHits += Floor.HitArea(hero, t.at.x, t.at.y, .8f, .45f, damage, damage, HitType.Heavy, 1.6f, .45f,
                        null, 1, Element.None, move: PlayMoves.Relie(WizardSpell.TrigramGate));
                }
                GameAudio.Action(GameAudio.Cue.StatusBurst, trigrams[0].at.x, 1f);
                GameFeel.Shake(.16f, .16f);
            }
            foreach (var t in trigrams) if (t.obj) RemoveVisual(t.obj);
            trigrams.Clear();
            trigramsLanded = false;
        }
    }
}
