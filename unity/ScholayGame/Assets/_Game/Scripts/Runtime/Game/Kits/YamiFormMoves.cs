using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 雅美's two held moves as the white giraffe (主创 12-24: 「长按 J 释放寻踪飞弹，长按 K 是波动」, 「需要保持住跑速」, 「都要有个蓄势完成时间」):
    /// she steers and fights from under whoever rides her. Moving, it breaks into a gallop; J or K held at full speed charges for half
    /// a second and then goes on for as long as it keeps running. Stopping, or a wall, breaks it off.
    ///   J held: darts of ice gather over its horns, and once all are there they fly off one by one, each after an enemy of its own, its
    ///           place filled again. Let go, the rest go too; let go too early, they fall apart. Tapped: one, straight ahead.
    ///   K held: the air is drawn in to its hooves, and then every landing of its feet presses a pulse of cold air out over the floor.
    ///           Tapped: the neck swing, as before.
    /// A dart is a small painted head with a wake of particles, the pulse is particles: tracked sprites and shared bursts, so co-op
    /// guests see it all without a message of its own.
    internal sealed partial class YamiPracticeCombat
    {
        const int Darts = 6, DartDamage = 12, ChillKept = 4;   // a dart slows but never sets the last stack: the freeze belongs to the wave
        const float DartEvery = .26f, TossEvery = .28f, DartBorn = .16f, DartRange = 11f;
        const int RingDamage = 8;
        const float RingWide = 5.9f, RingDeep = 1.9f, Charge = .45f, TapHeld = .2f;
        const float RiderIce = 1.25f, RiderMarkSeconds = 3f;
        const float WalkSpeed = 4.7f, GallopSpeed = 6.6f, GallopIn = .45f, GallopStride = 5.9f;   // how fast, how soon it is there, how far one round of the gallop goes
        const int CallAt = 76, RunAt = 83, StartAt = 99, SwingAt = 106;   // their first frames in the giraffe's sheets

        sealed class Dart { internal SpriteRenderer art; internal FxBurstPlayer tail; internal float born, phase; internal int slot; internal Vector3 at; }
        readonly List<Dart> darts = new();
        // where each hangs, pixels from the horns' tips as it faces, and how steeply it points up: a ragged fan, not an arch
        static readonly Vector3[] Hang = { new(38, 40, 12), new(-46, 72, 28), new(116, 84, 6), new(-126, 42, 33), new(34, 122, 18), new(-70, 146, 36) };
        bool jDown, kDown, jSpent, kSpent;       // spent: this press has already done its short move, letting go does nothing more
        float jFrom = -9f, kFrom = -9f, tossedAt = -9f, charge, nextDart, nextDraw;
        float gallop, steeredAt = -9f, covered, blockedFor, stoppedAt = -9f, stoppedFrom; int beat, shots;
        Enemy riderMark; float riderMarkAt = -9f;

        bool HasMoves => form == 3;
        bool Galloping => form == 3 && gallop > WalkSpeed + .01f;
        bool AtSpeed => form == 3 && gallop >= GallopSpeed - .05f;
        bool Full => charge >= Charge;

        /// Its speed: from a walk into the gallop while it is steered, turning round included; a wall or its own neck swing takes it back.
        float Gallop(float dt, Vector2 move)
        {
            blockedFor = gallop > 0f && covered < 1.5f * dt ? blockedFor + dt : 0f;
            if (move.sqrMagnitude > .36f) steeredAt = Time.time;
            if (Time.time - steeredAt > .1f)
            {
                if (Galloping) { stoppedAt = Time.time; stoppedFrom = Mathf.InverseLerp(WalkSpeed, GallopSpeed, gallop); }
                gallop = 0f; return WalkSpeed;
            }
            bool held = blockedFor > .12f || Time.time - mountAttackAt < MountMotion[3][5] * AttackSeconds[3];
            if (gallop < WalkSpeed) gait = 0f;
            gallop = held ? WalkSpeed : Mathf.MoveTowards(Mathf.Max(gallop, WalkSpeed), GallopSpeed, dt * (GallopSpeed - WalkSpeed) / GallopIn);
            return gallop;
        }

        /// J going down or coming up (PlayerController.QueueRangedEdge: this machine's own keys, or a guest's in their order).
        internal bool FormFire(bool pressed)
        {
            if (!HasMoves) return false;
            if (pressed && !jDown && !kDown && p.IsAlive && p.State != PlayerState.Down)
            {
                jDown = true; jFrom = Time.time; charge = 0f; jSpent = !AtSpeed;
                if (jSpent) Toss();
            }
            else if (!pressed && jDown) JUp();
            return true;
        }
        void JUp()
        {
            jDown = false;
            if (!jSpent && !Full && Time.time - jFrom < TapHeld) { ScatterDarts(); Toss(); }
            else if (Full) LooseDarts();
            else ScatterDarts();
            charge = 0f;
        }

        /// Every frame in the form. What it gives back: whether K swings the neck now.
        bool HoldMoves(float dt, bool pressedK)
        {
            if (!HasMoves) return pressedK;
            bool free = p.CastingSkill == null, swing = false;
            if (jDown)
            {   // a tap can be over between two of a guest's messages, so it is given a moment
                if (!free || Time.time - jFrom > .06f && !p.FireButtonHeld) JUp();
                else if (Charging(dt)) Volley();
                else if (darts.Count > 0) ScatterDarts();
            }
            else if (pressedK && !kDown)
            {
                kDown = true; kFrom = Time.time; charge = nextDraw = 0f; kSpent = !AtSpeed; swing = kSpent;
            }
            if (!kDown) return swing;
            if (!free || !p.MeleeButtonHeld)
            {
                swing |= free && !kSpent && !Full && Time.time - kFrom < TapHeld;
                kDown = false; charge = 0f; return swing;
            }
            bool full = Full;
            if (!Charging(dt)) return swing;
            if (!Full)
            {   // the air is drawn in, ahead of it, for it runs into what gathers
                if ((nextDraw -= dt) > 0f) return swing;
                nextDraw = .13f;
                FxBurst.Play("air-draw", Floor.Point(p.X + p.Facing * 1.3f, p.Depth), OnFloor + 1, left: Random.value < .5f, share: true);
            }
            else if (!full) { beat = Footfall; GameAudio.Action(GameAudio.Cue.Magic, p.X, .8f, gain: .35f); }
            else if (beat != Footfall)
            {   // the forefeet, then the hind ones
                beat = Footfall;
                if (p.Body.height <= .01f) StartCoroutine(AirPulse(At + Vector2.right * (p.Facing * (beat == 1 ? .8f : .2f)), FormDamage(RingDamage)));
            }
            return swing;
        }
        /// Half a second at full speed; anything slower begins it anew.
        bool Charging(float dt)
        {
            if (!AtSpeed) { charge = 0f; return false; }
            if (Time.time - Mathf.Max(jDown ? jFrom : kFrom, mountAttackAt) > .08f || charge > 0f) charge += dt;   // a tap shows nothing of it
            return true;
        }
        int Footfall => gait < .5f ? 0 : 1;   // the hind feet land on the gallop's first frame, the forefeet on its ninth

        static readonly float[] SwingTimes = { .02f, .02f, .02f, .02f, .02f, .03f, .03f, .03f, .07f, .07f, .07f };
        const float SwingHit = .19f;
        /// The neck swing: thrown back and brought down fast, the old sheet's last three to rise again, unless it is off already.
        bool SwingPose(float since, bool still, out int frame)
        {
            frame = 0;
            foreach (float t in SwingTimes) { if (since < t) { frame += SwingAt; return true; } since -= t; frame++; }
            if (since >= (still ? .21f : .07f)) return false;
            frame = 20 + (int)(since / .07f); return true;
        }

        /// Gallop, the way into it, the way out of it, and the head thrown up as a dart is tossed where it stands.
        bool RunPose(bool still, out int frame)
        {
            frame = 0; float since = Time.time - tossedAt;
            if (still && !Galloping)
            {
                float stop = stoppedFrom - (Time.time - stoppedAt) / .16f;
                if (stop > 0f) { frame = StartAt + (int)(stop * 4f); return true; }
                if (since < .3f) { frame = CallAt + (since < .04f ? 1 : since < .08f ? 2 : since < .13f ? 3 : 6); return true; }
                return false;
            }
            if (!Galloping) return false;
            frame = AtSpeed ? RunAt + (int)(gait * 16f) % 16 : StartAt + Mathf.Min(6, (int)(Mathf.InverseLerp(WalkSpeed, GallopSpeed, gallop) * 7f));
            if (!AtSpeed) gait = 0f;
            return true;
        }

        // ------------------------------------------------------------------ J: darts of ice

        Vector3 HornTip()
        {
            int f = Mathf.Clamp(formFrame, 0, HornX.Length - 1); float k = DepthBody.Scale(p.Depth) / 100f;
            return p.Body.GroundPoint + new Vector3(HornX[f] * k * p.Facing, p.Body.height + HornY[f] * k);
        }

        internal const string DartHead = "frost-dart";
        const float DartWidth = .4f;
        /// Its body and tail are particles (主创 12-24: 「寻踪飞弹最好用粒子特效做」), left hanging in the air behind a small head; a co-op guest
        /// gives them to its own copy of the head (LanWorldView).
        internal static FxBurstPlayer Wake(SpriteRenderer head) => FxBurst.Play("frost-wake", head.transform.position, head.sortingOrder - 1, follow: head.transform);

        Dart AddDart(int slot)
        {
            var at = HornTip();
            var art = GameSprites.World(effects, "冰光箭", DartHead, at, DartWidth, Color.white, p.Body.SortingOrder + 6, SpriteFactory.Kind.Bullet, new Vector2(.3f, .12f));
            LanVisual.Track(art);
            var d = new Dart { art = art, tail = Wake(art), born = Time.time, phase = Random.value * 7f, slot = slot, at = at };
            darts.Add(d);
            GameAudio.Action(GameAudio.Cue.Magic, p.X, 1.25f + slot * .09f, gain: Full ? .14f : .26f);
            return d;
        }
        int FreeSlot()
        {
            for (int s = 0; s < Darts; s++) if (!darts.Exists(d => d.slot == s)) return s;
            return 0;
        }

        /// J held at full speed: they gather one by one, and when all are there one after the other goes, as long as there is somebody to go after.
        void Volley()
        {
            if (darts.Count < Darts && darts.Count < charge / Charge * Darts) AddDart(FreeSlot());
            if (!Full) { nextDart = 0f; return; }
            if ((nextDart -= Time.deltaTime) > 0f) return;
            var after = Targets(false);
            if (after.Count == 0) return;
            nextDart += DartEvery; if (nextDart < 0f) nextDart = 0f;
            var d = darts.Find(q => Time.time - q.born > DartBorn); if (d == null) return;
            darts.Remove(d); Send(d, Next(after), false, 0f);
        }
        /// The one the rider has just hit gets every other dart, the rest go round.
        Enemy Next(List<Enemy> after) { shots++; return MarkAlive && shots % 2 == 1 ? riderMark : after[shots / (MarkAlive ? 2 : 1) % Mathf.Min(after.Count, Darts)]; }

        /// Hanging over the head they lag a little behind it, each bobbing in its own time.
        void PlaceDarts()
        {
            if (darts.Count == 0) return;
            if (!p || !formVisual) { DropMoves(); return; }
            float k = DepthBody.Scale(p.Depth); var horn = HornTip();
            foreach (var d in darts)
            {
                float age = Time.time - d.born, up = Mathf.SmoothStep(0f, 1f, age / DartBorn), sway = Time.time * 2.6f + d.phase;
                var spot = horn + new Vector3((Hang[d.slot].x + 5f * Mathf.Sin(sway * .7f)) * p.Facing, Hang[d.slot].y + 7f * Mathf.Sin(sway)) * (up * k / 100f);
                d.at = age < DartBorn ? spot : Vector3.Lerp(d.at, spot, 1f - Mathf.Exp(-Time.deltaTime * 22f));
                Point(d, d.at, Aim(d.slot) + 4f * Mathf.Sin(sway * .9f), p.Body.SortingOrder + 6);
            }
        }
        float Aim(int slot) => p.Facing < 0f ? 180f - Hang[slot].z : Hang[slot].z;

        /// The head is drawn pointing right; turned past upright it is mirrored, so its light stays on top.
        static void Point(Dart d, Vector3 at, float degrees, int order)
        {
            var art = d.art; if (d.tail) d.tail.transform.position = at;   // the tail starts at the head in this very frame
            art.flipY = Mathf.Cos(degrees * Mathf.Deg2Rad) < 0f; art.sortingOrder = order;
            art.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, 0f, degrees));
        }

        /// J tapped: one, straight ahead.
        void Toss()
        {
            if (Time.time - tossedAt < TossEvery) return;   // hammering J is no better than running with it held
            var after = Targets(true); tossedAt = Time.time;
            var d = AddDart(0); darts.Remove(d);
            Send(d, after.Count > 0 ? after[0] : null, true, 0f);
        }
        void LooseDarts()
        {
            var after = Targets(false); int n = 0;
            foreach (var d in darts) Send(d, after.Count == 0 ? null : Next(after), false, n++ * .035f);
            darts.Clear();
        }
        void Send(Dart d, Enemy foe, bool straight, float wait)
        {
            StartCoroutine(DartFlight(d, foe, straight, wait, FormDamage(DartDamage)));
            GameAudio.Action(GameAudio.Cue.Magic, p.X, straight ? 1.7f : 1.5f, gain: straight ? .4f : .3f);
        }
        /// She stopped, or let go too early: they fall apart where they hang.
        void ScatterDarts()
        {
            foreach (var d in darts)
                if (d.art) { FxBurst.Play("frost-hit", d.art.transform.position, d.art.sortingOrder, share: true, angle: Random.Range(-120f, -60f)); Gone(d.art); }
            darts.Clear();
        }
        static void Gone(SpriteRenderer art) { LanVisual.End(art); Destroy(art.gameObject); }
        /// The form is over, or she turns back: what hangs there still flies.
        void LetFly() { if (p && p.IsAlive && Full) LooseDarts(); DropMoves(); }
        /// Struck down: they go with it.
        void DropMoves() { ScatterDarts(); jDown = kDown = false; charge = gallop = 0f; }
        void ResetMoves()
        {
            DropMoves(); jFrom = kFrom = tossedAt = riderMarkAt = steeredAt = stoppedAt = -9f; riderMark = null; covered = blockedFor = stoppedFrom = 0f; shots = 0;
        }

        bool MarkAlive => rider && Valid(riderMark) && Time.time - riderMarkAt < RiderMarkSeconds;
        /// Whom they go after: the one the rider has just hit, then the nearest ahead, then those behind. A tap goes ahead only.
        List<Enemy> Targets(bool ahead)
        {
            var list = new List<Enemy>();
            foreach (var e in Enemy.AttackTargets)
            {
                if (!Valid(e) || e.Cage || Mathf.Abs(e.X - p.X) > DartRange) continue;
                if (ahead && ((e.X - p.X) * p.Facing < .4f || Mathf.Abs(e.Depth - p.Depth) > 1.2f)) continue;
                list.Add(e);
            }
            float Far(Enemy e) => (MarkAlive && e == riderMark ? -1000f : 0f) + ((e.X - p.X) * p.Facing < -.5f ? 200f : 0f) + (new Vector2(e.X, e.Depth) - At).sqrMagnitude;
            list.Sort((a, b) => Far(a).CompareTo(Far(b)));
            return list;
        }

        /// One dart from where it hangs: it leaps off the way it points and bends after its enemy (a tap: straight at where the enemy
        /// stood). Its enemy gone, it takes the next one near it, or goes out on the floor.
        IEnumerator DartFlight(Dart d, Enemy foe, bool straight, float wait, int damage)
        {
            float facing = p.Facing;
            for (float t = 0f; t < wait; t += Time.deltaTime) yield return null;
            if (!d.art) yield break;
            // in x, depth and height, so that it is drawn between the right figures all the way
            float depth = p ? p.Depth : 0f;
            var from = new Vector3(d.at.x, depth, d.at.y - DepthBody.ScreenY(depth));
            Vector3 Body(Enemy e) => new(e.X, e.Depth, e.Height + e.bodyHeight * .55f);
            var to = foe ? Body(foe) : new Vector3(from.x + facing * 8f, depth, .1f);
            float lean = Hang[d.slot].z * Mathf.Deg2Rad, reach = straight ? 0f : 1.6f + .5f * (d.slot % 3);
            var bend = from + new Vector3(Mathf.Cos(lean) * facing, 0f, Mathf.Sin(lean) + .3f) * reach;
            float seconds = Mathf.Clamp(Vector3.Distance(from, to) / (straight ? 17f : 12.5f), .2f, .85f), age = 0f, angle = 0f;
            var was = d.at; var last = from;
            while (age < seconds && p && p.IsAlive)
            {
                yield return null;
                if (!d.art) yield break;
                age += Time.deltaTime; float t = Mathf.Clamp01(age / seconds); t = straight ? t : t * (.55f + .45f * t);   // it gathers speed
                if (!straight)
                {
                    if (!Valid(foe)) foe = Nearest(new Vector2(last.x, last.y), 5f);
                    if (foe) to = Vector3.MoveTowards(to, Body(foe), Time.deltaTime * 26f);
                }
                var mid = straight ? Vector3.Lerp(from, to, t) : Vector3.Lerp(Vector3.Lerp(from, bend, t), Vector3.Lerp(bend, to, t), t);
                var screen = Floor.Point(mid.x, mid.y, mid.z); var way = screen - was;
                if (way.sqrMagnitude > .00001f) angle = Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg;
                Point(d, screen, angle, Floor.Order(mid.y) + 9);
                was = screen; last = mid;
                if (straight)
                {   // it takes whoever it meets
                    var met = Meets(mid); if (met) { foe = met; break; }
                }
            }
            if (p && p.IsAlive && Valid(foe) && (straight ? Meets(last) == foe : Vector3.Distance(last, Body(foe)) < 1.1f))
                Chilled(foe, damage, foe.Status && foe.Status.Stacks(StatusDef.Chill) >= ChillKept ? null : StatusDef.Chill, wave: false);
            if (!d.art) yield break;
            FxBurst.Play("frost-hit", d.art.transform.position, d.art.sortingOrder + 1, left: Mathf.Cos(angle * Mathf.Deg2Rad) < 0f, light: .4f, glow: Frost, share: true);
            Gone(d.art);
        }
        /// The wave wears an enemy down without a blow: it goes on, slower and slower, until it stands frozen. A dart is a light hit.
        /// Neither calls the round burst every other hit of ice shows: the pulse and the dart going to pieces are their own picture.
        void Chilled(Enemy e, int damage, StatusDef status, bool wave)
        {
            if (!p || !p.IsAlive || !Valid(e)) return;
            DamageSystem.Deal(new DamagePacket { attacker = p, owner = p, source = DamageSource.Skill, element = Element.Ice, min = damage, max = damage, procCoef = wave ? .3f : .65f,
                status = status, statusStacks = 1, move = PlayMoves.WhiteGiraffe, reaction = new HitInfo { type = HitType.Light, dirX = Mathf.Sign(e.X - p.X), knock = .15f, shake = wave ? 0f : .03f,
                point = e.Center, chargePower = 1.01f, tick = wave } }, e);
            if (!wave) GameAudio.Action(GameAudio.Cue.StatusFreeze, e.X, 1.5f, gain: .3f);
        }
        static Enemy Meets(Vector3 at)
        {
            foreach (var e in Enemy.AttackTargets)
                if (Valid(e) && !e.Cage && !e.LetsPast && Mathf.Abs(e.X - at.x) < e.halfWidth + .2f && Mathf.Abs(e.Depth - at.y) < .45f && at.z < e.Height + e.bodyHeight + .15f) return e;
            return null;
        }

        // ------------------------------------------------------------------ K: the pulse of air

        /// One pulse (主创 12-24, after 阿修罗's 杀意波动: "像是气动"): cold air pressed out over the floor from under her in torn gusts, not a
        /// ring. Unity's particles throw it (EditorTools.FxWavePrefabs), another one each time; it lies on the floor under everybody's
        /// feet. Its front takes each enemy as it passes.
        IEnumerator AirPulse(Vector2 center, int damage)
        {
            FxBurst.Play("air-pulse", Floor.Point(center.x, center.y), OnFloor, left: Random.value < .5f, share: true);
            GameAudio.Action(GameAudio.Cue.WoodStomp, center.x, 1.3f, gain: .35f); GameAudio.Action(GameAudio.Cue.GiraffeNeck, center.x, .7f, .06f, .55f);
            GameFeel.Shake(.03f, .1f);
            var struck = new HashSet<Enemy>();
            for (float t = 0f; t < PulseOut && p; t += Time.deltaTime)
            {
                float front = 1f - Mathf.Pow(1f - Mathf.Clamp01((t + Time.deltaTime) / PulseOut), 1.7f);
                foreach (var e in Enemy.AttackTargets.ToArray())
                {
                    if (!Valid(e) || struck.Contains(e) || e.Height > .8f) continue;
                    float dx = Mathf.Max(0f, Mathf.Abs(e.X - center.x) - e.halfWidth) / RingWide, dy = (e.Depth - center.y) / RingDeep;
                    if (dx * dx + dy * dy > front * front) continue;
                    struck.Add(e); Chilled(e, damage, StatusDef.Chill, wave: true);
                }
                yield return null;
            }
        }
        const float PulseOut = .4f;
        const int OnFloor = 380;   // over the floor and the shadows, under whoever stands farthest back (DepthBody.Order: 400 there)

        // ------------------------------------------------------------------ with somebody on its back

        void RiderHit(HitEvent hit)
        {
            if (rider && ReferenceEquals(hit.owner, rider) && hit.damage > 0 && hit.target is Enemy e) { riderMark = e; riderMarkAt = Time.time; }
        }

        /// What somebody on the white giraffe's back does to an enemy frozen stiff (DamageSystem).
        internal static float RiderEdge(PlayerController hero)
        {
            if (hero.Level)
                foreach (var other in hero.Level.Heroes)
                    if (other && other.Kit is YamiKit { Practice: { } kit } && kit.rider == hero && kit.form == 3) return RiderIce;
            return 1f;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal int DartsHanging => darts.Count;   // for the films and the co-op test
        internal bool Charged => Full;
        internal float Pace => gallop;
#endif
    }
}
