using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ScholayGame
{
    /// 梅花 K 白鹤镖客 (form 1) and 红桃 K 螳螂忍者 (form 2), in the places of the deer and the yak (主创 12-24: 「确保跟现有的角色机制
    /// 相同就可以了」, 「这俩远程就是飞镖」, 「不需要考虑被骑乘」). On two legs she keeps every key of her own: walking and running, J (a dart
    /// for the arrow), J held and aimed, the K chain, a jump's K, K held (接招) and let go (侧身挑弓), the dodge, the back-hop, being hit,
    /// knocked down. PlayerController runs all of it on her hidden body; here is only the picture that goes with it, and the dart.
    /// Nobody rides them. 空格+L still dives as the archerfish, and she comes up again in the form she had.
    internal sealed partial class YamiPracticeCombat
    {
        internal bool TwoLegged => form is 1 or 2;
        internal bool CraneForm => form == 1;

        /// A move's pictures: those before its blow (or its dart) and those from the blow on. Written as "sheet:cells|sheet:cells",
        /// the cells as the hero line numbers them in its strips (scripts/cut_two_legged.py).
        sealed class Take
        {
            internal readonly Sprite[] lead, follow;
            internal Take(string who, string text)
            {
                var halves = text.Split('|');
                string sheet = null;
                lead = halves.Length > 1 ? Pick(who, halves[0], ref sheet) : Array.Empty<Sprite>();
                follow = Pick(who, halves[^1], ref sheet);
            }
            static Sprite[] Pick(string who, string half, ref string sheet)
            {
                int colon = half.IndexOf(':');
                if (colon >= 0) { sheet = half[..colon]; half = half[(colon + 1)..]; }
                var frames = SheetOf(who + sheet);
                return Array.ConvertAll(half.Split(' ', StringSplitOptions.RemoveEmptyEntries), n => frames[int.Parse(n)]);
            }
            internal Sprite Lead(float share) => At(lead.Length > 0 ? lead : follow, share);
            internal Sprite Follow(float share) => At(follow, share);
            static Sprite At(Sprite[] of, float share) => of[Mathf.Clamp((int)(share * of.Length), 0, of.Length - 1)];
        }

        sealed class Body
        {
            internal string who;
            internal float stride;   // how far one round of the run goes, at depth scale 1, so that the feet keep to the floor
            internal int dart;   // the first of its eight pictures in yami-darts
            internal Take idle, run, air, land, hop, dodge, hurt, thrown, lying, up, dart1, dart2, draw, hold, release, airK;
            internal Take[] chain;
            /// Its pictures are still there (the editor imports them again).
            internal bool Whole => idle.follow[0];
        }
        static readonly Body[] bodies = new Body[3];
        static Body BodyOf(int form)
        {
            if (bodies[form] is { Whole: true } known) return known;
            sheets.Clear();
            string who = form == 1 ? "yami-crane-" : "yami-mantis-";
            Take T(string text) => new(who, text);
            var b = new Body { who = who, idle = T("idle:0 1 2 3 4 5 6 7"),
                hurt = T("hurt:1 2 3 4 5 6 7 8"), thrown = T("down:3 4 5 6 7 8"), lying = T("down:9 10 11 12"), up = T("down:13 14 15"), hold = T("hold:1 2 3 4 5 6 7 8") };
            if (form == 1)
            {   // 鹤拳: a low kick, a level one, a high one, and the last from above
                b.stride = 3.09f; b.dart = ShotTrail.DartFrames;
                b.run = T("run:3 4 5 6 7 8 9 10 11 12"); b.dodge = T("dodge:1 2 3 4 5 6 7 8 9 10 11"); b.draw = T("draw:1 2 3 4 5 6 7 8");
                b.air = T("jump:4 5 6 7 8 9"); b.land = T("jump:10 11"); b.hop = T("jump:2 5 6 8 9 10");
                b.dart1 = b.dart2 = T("throw:2 4 5|8 9 10 11");
                b.chain = new[] { T("kick:6 1|3 4 5"), T("kick:7 8|10 11"), T("kick:12 13 14|16 17 18 19"), T("release:3 4 5|7 8 9 12 13 14 15") };
                b.airK = T("kick:13 14|16 17 18 19");
                b.release = T("release:1 2 3 4 5|6 7 8 9 12 13 14 15");
            }
            else
            {   // It keeps low like a ninja (主创 12-25, after Akali): a claw out high, one along the floor, a sweep of the leg, both claws apart.
                // The back-hop is a flip over backwards, the dodge a flight just over the floor, 接招 let go a lunge that ends on one knee.
                b.stride = 2.55f;
                b.run = T("run:1 2 3 4 5 6 7 8 9 10 11 12"); b.dodge = T("dash:2 3 5 5 5 5 3 2 1"); b.draw = T("ready:1 2 3 4 5 6 7 8");
                b.air = T("jump:3 4 5 6 7 8"); b.land = T("flip:13 14 15"); b.hop = T("flip:4 5 6 7 9 10");
                b.dart1 = T("cut:0 1|3 3 18"); b.dart2 = T("ready:1 2|cut:3 3 18");
                b.chain = new[] { T("cut:0 1|2 2 3 5"), T("cut:5 11|6 7 7 10 11"), T("cut:11 12|14 14 15 15"), T("cut:12 5|16 17 17 18 20") };
                b.airK = T("fist:11 12|15 16 17 18 19");
                b.release = T("dash:1 2 3 5|6 10 10 11 11 12 12");
            }
            return bodies[form] = b;
        }

        static readonly Dictionary<string, Sprite[]> sheets = new();
        /// One strip of theirs, YamiForms/yami-mantis-run and the like.
        static Sprite[] SheetOf(string name)
        {
            if (!sheets.TryGetValue(name, out var frames) || frames.Length == 0 || !frames[0]) sheets[name] = frames = LoadFrames(name);
            return frames;
        }
        static bool IsTwoLegged(string sheet) => sheet.StartsWith("yami-mantis-", StringComparison.Ordinal) || sheet.StartsWith("yami-crane-", StringComparison.Ordinal) || sheet == DartSheet;

        const float StandFrame = .12f, HoldFrame = .04f, ThrowSeconds = .3f, WalkThrowSeconds = .16f, LandSeconds = .1f, FlickLeadShown = .5f;
        int dartsSeen;
        float dartAt, stanceAt, landAt, flickShare = -1f, flickLands;   // flickShare: how far 侧身挑弓 has gone, -1 out of it
        bool stood;
        Vector2 walkedFrom;
        int divedFrom = -1;   // the form 空格+L was pressed in, and its seconds left
        float divedLeft;

        void BeginTwoLegged()
        {
            dartsSeen = p.ShotsFired; dartAt = landAt = float.NegativeInfinity; flickShare = -1f; stood = false; walkedFrom = At;
        }

        /// Her seconds run and end here: her keys are the hero's own, so FormControls never sees them.
        void TickTwoLegged(float dt)
        {
            formTime -= dt;
            if (formTime > 0f || performing || p.CastingSkill != null || p.State == PlayerState.Down) return;   // she finishes the move, and gets up first
            LeaveTwoLegged();
        }
        void LeaveTwoLegged() { Pulse(p.Center, form == 1 ? Gold : Ember, 1.4f); EndForm(); }

        /// 空格+L in the form: the dive of the archerfish, and out of it into the form again with what was left of its time.
        void DiveFrom()
        {
            int from = form; float left = formTime;
            BeginForm(0);
            divedFrom = from; divedLeft = left;
        }
        bool Resurface()
        {
            if (divedFrom < 0 || !p.IsAlive) return false;
            int back = divedFrom; float left = divedLeft;
            BeginForm(back); formTime = left;
            return true;
        }

        /// What her own J, K and the rest look like on this body now. After everything has moved (LateUpdate).
        void PlaceTwoLegged()
        {
            var sprite = Picture(BodyOf(form));
            formVisual.sprite = sprite;
            formVisual.flipX = p.Facing < 0f;
            formVisual.transform.localScale = Vector3.one * DepthBody.Scale(p.Depth);
            formVisual.transform.SetPositionAndRotation(p.Body.GroundPoint + Vector3.up * p.Body.height, Quaternion.identity);
            formVisual.sortingOrder = p.Body.SortingOrder;
            float over = Mathf.Max(0f, sprite.bounds.max.y + .1f - PlayerController.YamiBar);   // the crane's wings go up over its head in 接招
            barLift = Mathf.MoveTowards(barLift, over, Time.deltaTime * (over > barLift ? 6f : 2f));
            if (p.View) p.View.chargeLift = HandRise(p.View.MuzzleWorld()?.y - p.Body.GroundPoint.y ?? p.Body.height + .97f);
        }

        /// They stand a quarter larger than they are drawn (yami-crane-*, yami-mantis-*, yami-darts: 80 pixels to a unit, 总台 12-25):
        /// the hand and the wing tip that throw are this high, over the nock of her own bow. The dart is seen to come from there;
        /// its path, reach and damage stay the arrow's.
        const float HandHeight = 1.1f;
        float barLift;
        internal float HandRise(float height) => TwoLegged ? Mathf.Max(0f, HandHeight * DepthBody.Scale(p.Depth) + p.Body.height - height) : 0f;

        Sprite Picture(Body b)
        {
            var under = p.View.clip;   // the clip her hidden body plays: a blow and a dart keep its time
            float now = Time.time, gone = now - dartAt;
            float walked = Vector2.Distance(walkedFrom, At); walkedFrom = At;
            if (p.ShotsFired != dartsSeen) { dartsSeen = p.ShotsFired; dartAt = now; gone = 0f; }
            if (p.InCatchStance) { if (!stood) stanceAt = scuffAt = now; stood = true; Scuff(now); } else stood = false;
            bool air = p.Body.height > .02f;
            if (air) landAt = now;
            if (flickShare >= 0f) return flickShare < flickLands ? b.release.Lead(flickShare / flickLands) : b.release.Follow((flickShare - flickLands) / (1f - flickLands));
            switch (p.State)
            {
                case PlayerState.Down:
                    float age = p.KnockdownAge;
                    return age < 1f ? b.thrown.Follow(age) : age < 2f ? b.lying.Follow(age - 1f) : b.up.Follow(age - 2f);
                case PlayerState.Hurt: return b.hurt.Follow(under ? p.View.frame / (float)under.FrameCount : 0f);
                case PlayerState.Dodge: return b.dodge.Follow(p.DodgeAge);
                case PlayerState.Melee: return Struck(b.chain[Mathf.Clamp(p.ActiveMeleeStage, 0, 3)], under);
            }
            if (p.InAirMelee) return Struck(b.airK, under);
            var dart = dartsSeen % 2 == 0 ? b.dart2 : b.dart1;
            float shown = p.Moving && !air ? WalkThrowSeconds : ThrowSeconds;
            if (gone < shown) return dart.Follow(gone / ThrowSeconds);
            if (stood) return b.hold.Follow((now - stanceAt) / HoldFrame / b.hold.follow.Length);
            if (p.IsChargingRanged) return b.draw.Follow((now - p.ChargeShownAt) / HoldFrame / b.draw.follow.Length);
            if (under && under.projectileReleaseFrame > 0 && p.Drawing) return (dartsSeen % 2 == 0 ? b.dart1 : b.dart2).Lead(p.View.frame / (float)under.projectileReleaseFrame);
            if (air) return p.BackHopAge >= 0f ? b.hop.Follow(p.BackHopAge) : b.air.Follow(p.JumpAge);
            if (walked > .0001f && p.State != PlayerState.Reload)
            {
                gait = Mathf.Repeat(gait + walked / (b.stride * DepthBody.Scale(p.Depth)), 1f);
                return b.run.Follow(gait);
            }
            if (now - landAt < LandSeconds) return b.land.Follow((now - landAt) / LandSeconds);
            return b.idle.Follow(Mathf.Repeat(now / StandFrame / b.idle.follow.Length, 1f));
        }

        /// The blow is on the frame that her own lands on.
        Sprite Struck(Take blow, LayeredClip under)
        {
            if (!under) return blow.Follow(0f);
            int lands = Mathf.Max(1, under.impactFrame), now = p.View.frame;
            return now < lands ? blow.Lead(now / (float)lands) : blow.Follow((now - lands) / (float)Mathf.Max(1, under.FrameCount - lands));
        }

        /// For the afterimages of her dodge, in place of her own body's.
        internal Sprite FormPicture => TwoLegged && formVisual ? formVisual.sprite : null;

        /// The card's level is the power of her J and K in the form.
        internal float FormStrike => TwoLegged ? formPower : 1f;

        // ---- what it stirs up and what it sounds like (12-25): the pictures are MeleeFx.TwoLegged's and FxCastPrefabs.TwoLegged's
        internal GameAudio.Cue? ThrowSound(bool charged) => !TwoLegged ? null :
            form == 1 ? charged ? GameAudio.Cue.PlumeHeavy : GameAudio.Cue.PlumeThrow : charged ? GameAudio.Cue.StarHeavy : GameAudio.Cue.StarThrow;

        /// A blow of the K chain, or the one in the air: the same cut or kick a little higher or lower, the fourth its own.
        internal void BlowSound(int stage, bool air)
        {
            bool last = !air && stage >= 3;
            var cue = form == 1 ? last ? GameAudio.Cue.CraneStomp : GameAudio.Cue.CraneKick : last ? GameAudio.Cue.ScytheReap : GameAudio.Cue.ScytheCut;
            GameAudio.Action(cue, p.X, last ? 1f : air ? .94f : stage == 1 ? 1.07f : stage == 2 ? .9f : 1f);
        }

        /// 接招 let go: the blow lands.
        void LetGo()
        {
            Sound(form == 1 ? GameAudio.Cue.CraneDive : GameAudio.Cue.MantisLunge);
            MeleeFx.Strike(p, p.Center, MeleeFx.LetGoStage, reach: 1.9f, finisher: true);
        }

        /// Feet on the floor again after a jump.
        internal void Touchdown() => FxBurst.Play(form == 1 ? "crane-land" : "mantis-land", p.Body.FeetPoint, p.Body.SortingOrder - 1, left: p.Facing < 0f, share: true);

        const float ScuffEvery = .34f;
        float scuffAt;
        /// Standing in 接招: a little of the floor goes on stirring round its feet.
        void Scuff(float now)
        {
            if (now < scuffAt) return;
            scuffAt = now + ScuffEvery * Random.Range(.8f, 1.3f);
            FxBurst.Play(form == 1 ? "crane-hold" : "mantis-hold", p.Body.FeetPoint, p.Body.SortingOrder - 1, left: p.Facing < 0f, share: true);
        }

        const string DartSheet = "yami-darts";
        /// Her arrow as the dart of the body that throws it: a shuriken, a short dart with the crane's feathers. Same speed, reach and damage.
        internal void DressShot(Shot shot)
        {
            if (!TwoLegged || !shot) return;
            var art = SheetOf(DartSheet);
            shot.ScaleDamage(formPower);
            shot.Dress(art[BodyOf(form).dart..(BodyOf(form).dart + ShotTrail.DartFrames)], ShotTrail.DartFps, 0f, null, form == 1 ? ChargeBurst.Plume : ChargeBurst.Star);
            shot.SeenFrom(HandRise(shot.Height));
        }
        /// And the one that follows a perfect 接招.
        void DressArrow(SpriteRenderer arrow)
        {
            if (!TwoLegged) return;
            arrow.sprite = SheetOf(DartSheet)[BodyOf(form).dart]; arrow.color = Color.white; arrow.transform.localScale = Vector3.one * DepthBody.Scale(p.Depth);
        }
    }

    public partial class PlayerController
    {
        internal const float YamiBar = 2.2f;   // how high over 雅美's feet her bar stands
        /// Where a shot is seen to leave: the hand high up on a mount, the hand of the card's body, or the muzzle itself.
        Vector3 SeenMuzzle(Vector3 muzzle) => SaddleHand ?? (Kit is YamiKit { Practice: var card } && card ? muzzle + Vector3.up * card.HandRise(muzzle.y - body.GroundPoint.y) : muzzle);
        /// What is on the screen in place of the hero now (an armour, a spirit, a card's body), for its afterimages; null as themselves.
        Sprite ChangedPicture => Kit is BuckKit { Combat: var worn } && worn ? worn.ArmorPicture() :
            Kit is WizardKit { Practice: var spirit } && spirit ? spirit.FormPicture :
            Kit is YamiKit { Practice: var card } && card ? card.FormPicture : null;
        /// J has been let go and her dart is not out yet.
        internal bool Drawing => State == PlayerState.Attack && seqIndex < 0 || State == PlayerState.Air && airReleaseClip && !airReleased;
    }
}
