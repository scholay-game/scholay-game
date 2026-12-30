using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Ta, grown out of 爆炸符 (长按 K 接招), rebuilt 12-21 (主创「Ta Tb 就按这版」): the middle moves and the ultimate are
    // each ONE hit, cast once and over. Nothing is aimed (no picked spot): the pillar drops just ahead of her and works a
    // ring around itself, the gate's talismans sweep straight ahead. 纸人阵 is the branch's one homing move.
    //   经文立柱 (zebra.tajriba.technique.a): the pillar drops 1.2 ahead, draws everyone in a ring around it (3.4 across,
    //      1.9 deep) to its foot over a second, then the scripture goes off around it: 240.
    //   纸人阵 (zebra.tajriba.technique.b): a handful of 12 paper figures thrown out in a fan; each seeks an enemy (shared
    //      out among the nearest), sticks and bursts after .3 s: 20 each, 240 when all 12 find the same one.
    //   符咒之门 (zebra.tajriba.technique.ult): the spirit gate stands up once in front of her and three volleys of yellow
    //      talismans (36) pour out of its whole width and sweep 7 forward; every enemy they reach goes up once: 480.
    // Damage at skill level 1, times RunSkillTuning.Power at the cast (PowerOf). The cooldowns (5 s, 10 s) start when the
    // effect is over (MakeSkill's Lasting).
    internal sealed partial class WizardPractice
    {
        internal const int PillarDamage = 240, PaperCount = 12, PaperDamage = 20, TalismanDamage = 480;
        internal const float PillarAhead = 1.2f, PillarPullSeconds = 1f, PillarReachX = 3.4f, PillarReachD = 1.9f,
            PillarBlastX = 1.7f, PillarBlastD = .95f;
        const float TalismanReach = 7f, TalismanSpeed = 9f;
        static readonly Color TalismanGold = new Color32(192, 155, 73, 255);

        bool pillarUp;
        int papers, talismansFlying;
        /// For tests: how many the last pillar drew in and struck, the paper figures that burst on an enemy, and the enemies
        /// the last 符咒之门 struck.
        internal int PillarPulled { get; private set; }
        internal int PillarHits { get; private set; }
        internal int PaperBursts { get; private set; }
        internal int TalismanHits { get; private set; }

        // ---- 经文立柱
        IEnumerator ScripturePillar(float power)
        {
            pillarUp = true;
            PillarPulled = PillarHits = 0;
            var at = Clamp(At + Vector2.right * hero.Facing * PillarAhead);
            var root = NewVisual("经文立柱");
            var book = Draw(root.transform, "经书", "book-open", Bone, 1f, SpriteFactory.Kind.Square);
            var pillar = Draw(root.transform, "经柱", "scripture-pillar", Violet, .34f, SpriteFactory.Kind.Square);   // painted column of light
            if (pillar.sprite && pillar.sprite.name == "scripture-pillar") pillar.color = Color.white;
            LanVisual.Track(root.transform);
            // the drop: it falls out of the sky in under a fifth of a second
            for (float t = 0f; t < .18f; t += Time.deltaTime)
            {
                if (!Active) { RemoveVisual(root); pillarUp = false; yield break; }
                float h = Mathf.Lerp(5.2f, 1.05f, t / .18f);
                Place(pillar, at, h, 5); Place(book, at, h + .6f);
                yield return null;
            }
            Place(pillar, at, 1.05f, 5); Place(book, at, 1.65f);
            SkillMoments.Release(hero, "zebra.tajriba.technique.a", at);   // 出手时刻 (美术的特效接口)
            Flash(at, Violet, 1.6f, .05f);
            GameAudio.Action(GameAudio.Cue.GroundSlam, at.x, 1.1f);
            GameFeel.Shake(.08f, .1f);

            // the pull: everyone in the ring is drawn to its foot over a second (a step every .1 s, so they slide in, not jump)
            var pulled = new HashSet<Enemy>();
            const float step = .1f;
            for (float t = 0f; t < PillarPullSeconds && Active; t += step)
            {
                float left = Mathf.Max(step, PillarPullSeconds - t);
                foreach (var e in Enemy.AttackTargets.ToArray())
                {
                    if (!Within(e, at, PillarReachX, PillarReachD)) continue;
                    pulled.Add(e);
                    if (e.Fixture) continue;
                    var from = AtEnemy(e);
                    var side = from - at;
                    var to = at + (side.sqrMagnitude > .0001f ? side.normalized * .45f : Vector2.zero);
                    var pos = Vector2.MoveTowards(from, to, Vector2.Distance(from, to) * step / left);
                    e.Teleport(pos.x, pos.y);
                }
                Flash(at, Violet, Mathf.Lerp(3.2f, 1f, t / PillarPullSeconds), .1f);   // the ring closing in on the pillar
                yield return new WaitForSeconds(step);
            }
            PillarPulled = pulled.Count;

            // the scripture goes off
            if (Active)
            {
                int damage = Mathf.RoundToInt(PillarDamage * power);
                FxClip.Play("arcane-burst", Floor.Point(at.x, at.y, .9f), Floor.Order(at.y) + 13, width: 3.6f, tint: Bone,
                    seconds: .5f, share: true);
                Flash(at, Violet, 3.6f, .1f);
                GameAudio.Action(GameAudio.Cue.StatusBurst, at.x, .9f);
                GameFeel.Shake(.2f, .18f);
                PillarHits = Floor.HitArea(hero, at.x, at.y, PillarBlastX, PillarBlastD, damage, damage, HitType.Heavy, 1.6f, .45f,
                    null, 1, Element.None, move: PlayMoves.Relie(WizardSpell.Pillar));
                pillar.enabled = book.enabled = false;
                yield return new WaitForSeconds(.15f);
            }
            RemoveVisual(root);
            pillarUp = false;
        }

        // ---- 纸人阵
        void ThrowPaper(float power)
        {
            int damage = Mathf.RoundToInt(PaperDamage * power);
            // shared out among the nearest enemies in reach, the nearest first
            var targets = new List<Enemy>();
            foreach (var e in Enemy.AttackTargets)
                if (e && e.Alive && !e.Cage && Distance(At, AtEnemy(e)) <= 9f * 9f) targets.Add(e);
            var from = At;
            targets.Sort((one, two) => Distance(from, AtEnemy(one)).CompareTo(Distance(from, AtEnemy(two))));
            if (targets.Count > 4) targets.RemoveRange(4, targets.Count - 4);
            for (int i = 0; i < PaperCount; i++)
                StartCoroutine(PaperFigure(i, targets.Count > 0 ? targets[i % targets.Count] : null, damage));
            var hand = hero.View.MuzzleWorld() ?? (hero.Body.GroundPoint + new Vector3(hero.Facing * .6f, .8f));
            FxClip.Play("magic-cast", hand, hero.Body.SortingOrder + 8, width: 1f, tint: Bone, seconds: .3f, share: true);
            SkillMoments.Release(hero, "zebra.tajriba.technique.b");   // 出手时刻 (美术的特效接口)
            GameAudio.Action(GameAudio.Cue.Magic, hero.X, 1.05f);
        }

        IEnumerator PaperFigure(int index, Enemy target, int damage)
        {
            papers++;
            var obj = NewVisual("自爆纸人");
            // cut from one flat sheet, scurrying (PixelLab, 12-28); each at its own step and size
            float size = Random.Range(.54f, .66f);
            var body = DrawLoop(obj.transform, "剪纸小人", "paper-doll", null, Color.white, size, SpriteFactory.Kind.Square);
            if (body.TryGetComponent(out FxLoop loop)) loop.Skip(Random.value * .44f);
            RoomStand.Dress(body);
            float half = size * .46f, tumble = Random.Range(-320f, 320f);
            LanVisual.Track(obj.transform);
            float face = hero.Facing;
            // the throw: a fan in front of her, landing 1–2 ahead
            float angle = Mathf.Lerp(-60f, 60f, index / (float)(PaperCount - 1)) * Mathf.Deg2Rad;
            var start = At + Vector2.right * face * .4f;
            var land = Clamp(start + new Vector2(face * Mathf.Cos(angle) * (1.1f + .35f * (index % 3)), Mathf.Sin(angle) * 1.1f));
            var pos = start;
            for (float t = 0f; t < .3f && Active; t += Time.deltaTime)
            {
                float u = t / .3f;
                pos = Vector2.Lerp(start, land, u);
                float h = .8f + 1.1f * 4f * u * (1f - u) * (1f - u * .5f);
                Place(body, pos, h, 9); body.transform.rotation = Quaternion.Euler(0f, 0f, tumble * (1f - u));   // thrown, it turns over and lands on its feet
                yield return null;
            }
            body.transform.rotation = Quaternion.identity;
            // the hunt: each its own enemy, the next nearest once that one is gone
            var stick = new Vector2(((index % 4) - 1.5f) * .12f, 0f);
            float stickHeight = .35f + .16f * (index / 4);
            bool stuck = false;
            for (float until = Time.time + 3f; Active && Time.time < until;)
            {
                if (!target || !target.Alive) target = Nearest(pos, 9f);
                if (!target) break;
                var aim = AtEnemy(target) + stick;
                pos = Vector2.MoveTowards(pos, aim, Time.deltaTime * 7f);
                Place(body, pos, half + .05f * Mathf.Abs(Mathf.Sin((Time.time + index) * 18f)), 9);
                if (Distance(pos, aim) < .01f) { stuck = true; break; }
                yield return null;
            }
            if (stuck && Active)
            {
                if (loop) loop.enabled = false;   // flat on it, at its own angle
                body.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(-28f, 28f));
                GameAudio.Action(GameAudio.Cue.PaperStick, pos.x);
            }
            // stuck on: it burns down for .3 s, then goes up
            for (float fuse = Time.time + .3f; stuck && Active && target && target.Alive && Time.time < fuse;)
            {
                pos = AtEnemy(target) + stick;
                Place(body, pos, stickHeight, target.Body.SortingOrder - Floor.Order(pos.y) + 2);
                yield return null;
            }
            if (Active)
            {
                Flash(pos, Ember, 1.05f, stuck ? stickHeight : .25f);
                FxBurst.Play("paper-scraps", Floor.Point(pos.x, pos.y, stuck ? stickHeight : .25f), Floor.Order(pos.y) + 13, left: Random.value < .5f, share: true);
                GameAudio.Action(GameAudio.Cue.PaperBlast, pos.x);
                int struck = Floor.HitArea(hero, pos.x, pos.y, .6f, .35f, damage, damage, HitType.Light, 1f, .45f, null, 1, Element.Fire, move: PlayMoves.Relie(WizardSpell.Paper));
                if (struck > 0) PaperBursts++;
            }
            RemoveVisual(obj);
            papers = Mathf.Max(0, papers - 1);
        }

        // ---- 符咒之门
        IEnumerator TalismanFlood(float power)
        {
            const WizardSpell spell = WizardSpell.TalismanGate;
            var g = new GateState(At, hero.Facing);
            gates[spell] = g;
            var door = NewVisual("符咒之门");
            // 主创 12-22: the doors of 热烈's ultimates are a see-through sheet of light with no thickness, standing on the floor
            // in the room's own slant: it rises out of a line on the floor, shimmers while the talismans fly, then melts away.
            // Its sides, top and foot fade out in wisps, with no frame, so that it sits in the room (scripts/build_light_gate.py).
            var art = TalismanDoor.View(door.transform, g);
            door.transform.position = Floor.Point(g.at.x, g.at.y);
            LanVisual.Track(door.transform);   // co-op guests draw the door too, its pictures found by name (ResolveSprite)
            GameAudio.Action(GameAudio.Cue.LightGateOpen, g.at.x);
            int damage = Mathf.RoundToInt(TalismanDamage * power);
            var struck = new HashSet<Enemy>();
            TalismanHits = 0;
            int volley = 0;
            const int perVolley = 12, volleys = 3;
            float time = 0f;
            for (; Active && gates.TryGetValue(spell, out var current) && current == g; time += Time.deltaTime)
            {
                art.SetPose(TalismanDoor.Pose(time));
                if (volley < volleys && time >= .32f + volley * .15f)
                {   // a volley out of the gate's whole width, each one a little off the last so the lanes interleave
                    if (volley == 0) SkillMoments.Release(hero, "zebra.tajriba.technique.ult", g.at);   // 出手时刻 (美术的特效接口)
                    for (int i = 0; i < perVolley; i++)
                    {
                        float u = (i + .5f + (volley - 1) * .33f) / perVolley - .5f;
                        StartCoroutine(Talisman(g.Mouth(g.at.y + u * GateState.Span), g.facing, i + volley, damage, struck));
                    }
                    GameAudio.Action(GameAudio.Cue.Magic, g.at.x, .85f + .1f * volley);
                    GameFeel.Shake(.05f, .08f);
                    volley++;
                }
                if (volley >= volleys && talismansFlying == 0 && time >= 1f) break;
                door.transform.position = Floor.Point(g.at.x, g.at.y);
                yield return null;
            }
            if (gates.TryGetValue(spell, out var last) && last == g) gates.Remove(spell);
            if (Active) GameAudio.Action(GameAudio.Cue.LightGateMelt, g.at.x);
            foreach (int pose in TalismanDoor.End(time, false))
            {   // it melts (主创 12-22: no shards): the sheet thins from its rim inward and climbs away in threads of light
                if (!Active) break;
                art.SetPose(pose);
                yield return null;
            }
            RemoveVisual(door);
        }

        const string TalismanFlying = "talisman-flying";

        /// One yellow talisman flying straight on from the gate. It passes through whoever it has already struck and goes
        /// up on the first one it has not: every enemy in the sweep is struck once.
        IEnumerator Talisman(Vector2 from, float face, int index, int damage, HashSet<Enemy> struck)
        {
            talismansFlying++;
            // 主创 12-22 「要平行甩」: flicked like cards. Every paper keeps to its own straight line, all of them parallel; only
            // the moment it leaves, its height in the gate, its size and its spin differ, so they are no drilled ranks.
            var spin = Motion(TalismanFlying);
            float Vary(int salt) => Mathf.Repeat(Mathf.Sin(index * 12.9898f + from.y * 37.719f + salt * 78.233f) * 43758.547f, 1f);
            float height = .45f + (index % 4) * .12f, travelled = 0f, age = Vary(4);
            SpriteRenderer paper = null;
            GameObject obj;
            if (spin.Length > 0)
            {
                height = .3f + 1.15f * Vary(1);
                for (float wait = .13f * Vary(2); wait > 0f && Active; wait -= Time.deltaTime) yield return null;
                obj = NewVisual("黄符纸");
                paper = new GameObject("黄符").AddComponent<SpriteRenderer>();
                paper.transform.SetParent(obj.transform, false);
                paper.transform.localPosition = new Vector3(-face * .12f, 0f);   // its picture has the streak behind: the paper sits on the line
                paper.transform.localScale = Vector3.one * (.85f + .3f * Vary(3));
                paper.flipX = face < 0f;
                paper.sprite = spin[0];
                paper.sortingOrder = Floor.Order(from.y) + 12;
                RoomStand.Dress(paper);
                obj.transform.position = Floor.Point(from.x, from.y, height);
            }
            else
            {
                obj = NewVisual("黄符纸");
                WorldUtil.Rect(obj.transform, "黄纸", Vector3.zero, new Vector2(.16f, .34f), new Color32(209, 173, 77, 255), Floor.Order(from.y) + 12);
                WorldUtil.Rect(obj.transform, "朱砂", Vector3.zero, new Vector2(.05f, .20f), Ember, Floor.Order(from.y) + 13);
            }
            LanVisual.Track(obj.transform);
            bool burst = false;
            while (Active && travelled < TalismanReach)
            {
                float before = from.x, step = Time.deltaTime * TalismanSpeed;
                from.x += face * step; travelled += step;
                obj.transform.position = Floor.Point(from.x, from.y, height);
                if (paper)
                {
                    paper.sprite = spin[(int)((age += Time.deltaTime * (1.6f + Vary(5))) * spin.Length) % spin.Length];
                    paper.color = new Color(1f, 1f, 1f, Mathf.Clamp01((TalismanReach - travelled) / 1.2f));   // spent: it fades on its line
                }
                Enemy hit = null;
                foreach (var e in Enemy.AttackTargets)
                    if (e && e.Alive && !struck.Contains(e) && e.X + e.halfWidth >= Mathf.Min(before, from.x) &&
                        e.X - e.halfWidth <= Mathf.Max(before, from.x) && Mathf.Abs(e.Depth - from.y) < .5f)
                    {
                        if (e.LetsPast) { struck.Add(e); Hit(e, damage, Element.Fire, HitType.Heavy); continue; }   // a crate: it flies on
                        hit = e; break;
                    }
                if (hit)
                {
                    struck.Add(hit);
                    TalismanHits++;
                    Flash(AtEnemy(hit), Ember, 1.8f);
                    Hit(hit, damage, Element.Fire, HitType.Heavy);
                    burst = true;
                    break;
                }
                yield return null;
            }
            if (Active && !burst && !paper) Flash(from, Ember, .55f, height);   // spent at the end of its reach: a small pop
            RemoveVisual(obj);
            talismansFlying = Mathf.Max(0, talismansFlying - 1);
        }
    }
}
