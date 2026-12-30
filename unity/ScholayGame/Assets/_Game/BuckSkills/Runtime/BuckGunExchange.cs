using UnityEngine;

namespace ScholayGame
{
    // 装弹手 and 巴克 change guns (the lead 12-24): two of the same gun go round between them. On the ground, near enough, it goes
    // from hand to hand: 巴克 holds the empty one out behind him, broken open, and takes the full one over his shoulder. In the
    // air, or with 装弹手 too far off, they throw: the empty one drops behind him, the full one comes up, both turning, and pass
    // each other. He hangs there while he waits, once a jump, and then goes on along the same arc.
    // The host runs it; the guns in the air are shared visuals, the two of them are drawn from their clips as always.
    public sealed partial class BuckSkillCombat
    {
        const float ShotSeconds = .08f;    // the last shot's kick is seen before he lowers the gun
        const float HandedAt = .2f;        // from hand to hand: when the full one is in his
        const float FlySeconds = .2f;      // the guns' way through the air, longer on the ground from far off
        const float SwingAir = .08f, Swing = .1f;   // with the full gun in his hand, until it is round and can fire

        bool exchanging, tossed, posed, gunTaken, hung;
        float exchangeAt, thrownAt, takenAt;
        int ammoTaken;
        SpriteRenderer fullGun, emptyGun;
        LayeredClip gunClip, swapStand, swapAir;
        readonly LayeredClip[] swapWalk = new LayeredClip[8];   // each picture of swapStand over the eight steps of his walk

        internal bool Exchanging => exchanging;
        /// The full gun is in his hand but not round yet: a press waits that long. K, a roll or a blow still cut it short.
        bool SwingingGun => exchanging && posed && gunTaken && p.Ammo > 0 && Time.time < exchangeAt + takenAt + (p.State == PlayerState.Air ? SwingAir : Swing);
        /// For the checks: guns thrown (out of RelaySwaps) and how long he hung in the air for the last one.
        internal int GunsThrown { get; private set; }
        internal float LastExchangeHang { get; private set; }
        /// Asked by PlayerController.Air: he waits for the gun where he is; the jump goes on from there.
        internal bool ExchangeHangs => exchanging && posed && tossed && hung && !gunTaken && Time.time >= exchangeAt + thrownAt && p.HandsFreeInAir;

        void TickRelay()
        {
            if (exchanging) { TickExchange(); return; }
            if (!recorder || !WaitingForRelay && (p.Ammo > 0 || !p.IsAlive)) { relayEmptySince = -1f; return; }
            if (!WaitingForRelay) return;   // knocked about or in a skill: the gun is still held out to him
            if (relayEmptySince < 0f) relayEmptySince = Time.time;
            float empty = Time.time - relayEmptySince;
            if (empty < ShotSeconds || !recorder.HandsFree) return;
            if (p.State == PlayerState.Air) { if (p.CanTossGuns) BeginExchange(true); }
            else if (!p.HandsFreeOnGround) return;
            else BeginExchange(!recorder.AtHand);   // not right behind him, or no room there: it comes through the air
        }

        void BeginExchange(bool toss)
        {
            bool seated = p.Body.seatLift > 0f;   // up on a mount or a car: always thrown, up to where he sits, and he keeps his seat
            bool air = p.State == PlayerState.Air && !seated;
            toss |= seated;
            exchanging = true;
            posed = !seated;
            tossed = toss;
            gunTaken = false;
            exchangeAt = Time.time;
            float far = Mathf.Abs(recorder.X - p.X), fly = FlySeconds + (air ? 0f : Mathf.Clamp((far - 2f) * .04f, 0f, .2f));
            thrownAt = air ? .05f : .1f;
            takenAt = toss ? thrownAt + fly : HandedAt;
            hung = air && p.TakeExchangeHang();
            LastExchangeHang = 0f;
            if (!seated) p.LowerForExchange();
            recorder.Give(toss, toss ? thrownAt - .05f : 0f, toss ? fly - FlySeconds : 0f);
        }

        void TickExchange()
        {
            float t = Time.time - exchangeAt;
            if (!p.IsAlive || !recorder) { EndExchange(); return; }
            // a shot, K, a roll, a jump out of his friend's reach, a blow: the picture is over, the gun is his all the same
            bool free = p.HandsFreeInAir || p.HandsFreeOnGround;
            if (posed && (!free || p.State == PlayerState.Air && !tossed || gunTaken && p.Ammo < ammoTaken)) posed = false;
            if (!gunTaken && (t >= takenAt || !tossed && !posed)) TakeGun();
            if (!exchanging) return;
            if (tossed) ShowGuns(t);
            if (gunTaken && (!posed || t >= takenAt + (tossed && p.State == PlayerState.Air ? .1f : .15f)) &&
                (!tossed || t >= takenAt + .02f)) EndExchange();
        }

        void TakeGun()
        {
            if (armor != null || p.Brawler || p.Def?.weaponId != "shotgun-basic") { EndExchange(); return; }   // his hands are full of something else: 装弹手 keeps it
            gunTaken = true;
            if (tossed) GunsThrown++;
            if (hung) LastExchangeHang = Time.time - exchangeAt - thrownAt;
            p.ExchangeBuckMagazine(p.Def.ammo);
            ammoTaken = p.Ammo;
            relayEmptySince = -1f;
            relayHandoffAt = Time.time;
            RelayReadyAt = Time.time + RelayLoadSeconds / p.Stats.Get(Stat.ReloadSpeed);
            RelaySwaps++;
            GameAudio.Action(GameAudio.Cue.ShellSecond, p.X, .96f);
        }

        /// On a friend's back: the empty gun is still in his hand, or his hand is up for the full one.
        internal bool SaddleSwap(out bool handEmpty)
        {
            handEmpty = exchanging && tossed && !gunTaken && Time.time >= exchangeAt + thrownAt;
            return exchanging && tossed && !gunTaken;
        }

        /// The picture he is drawn in while he changes guns, asked for after his own move (PlayerController.ShowExchange).
        /// On the walk `step` is the step he is on, and the picture is the one with those legs.
        internal bool ExchangePose(bool air, bool walking, int step, out LayeredClip clip, out int frame)
        {
            clip = null;
            frame = 0;
            if (gunTaken && p.Ammo < ammoTaken) posed = false;   // fired this very frame
            if (!exchanging || !posed) return false;
            swapStand = swapStand ? swapStand : p.assets.Clip("gorilla-shotgun-basic-swap");
            swapAir = swapAir ? swapAir : p.assets.Clip("gorilla-shotgun-basic-swap-air");
            clip = air ? swapAir : swapStand;
            float t = Time.time - exchangeAt, after = t - takenAt;
            if (air) frame = t < thrownAt ? 0 : after < 0f ? 1 : after < .05f ? 2 : 3;
            else if (after >= 0f) frame = Mathf.Min(6, 4 + (int)(after / .05f));
            else if (tossed) frame = t >= thrownAt ? 7 : t < thrownAt * .5f ? 0 : 1;
            else frame = Mathf.Min(3, (int)(t / .05f));
            if (!walking || air) return clip;
            var on = swapWalk[frame] ? swapWalk[frame] : swapWalk[frame] = p.assets.Clip("gorilla-shotgun-basic-swap-walk-" + frame);
            if (!on) return clip;
            clip = on;
            frame = step % on.FrameCount;
            return true;
        }

        void ShowGuns(float t)
        {
            float fly = takenAt - thrownAt, u = (t - thrownAt) / fly;
            if (u < 0f) return;
            bool air = p.State == PlayerState.Air;
            float face = p.Facing, near = recorder.Facing, mine = DepthBody.Scale(p.Depth), his = DepthBody.Scale(recorder.Depth);
            float seat = p.Body.height + p.Body.seatLift;
            var hand = Floor.Point(p.X + face * mine * (air ? -.95f : -.5f), p.Depth, seat + mine * (air ? 1.44f : 1.4f));
            var hip = Floor.Point(p.X + face * mine * (air ? -.62f : -.9f), p.Depth, seat + mine * (air ? .55f : .85f));
            if (p.CatchHand is { } raised) hand = hip = raised;
            var up = Floor.Point(recorder.X + near * his * .92f, recorder.Depth, his * 1.5f);
            var down = Floor.Point(recorder.X + near * his * .42f, recorder.Depth, his * .72f);
            // they pass each other with room between: the full one on the far side of 装弹手's throw, the empty one nearer 巴克
            Fly(ref fullGun, up, hand, u, .22f, -.46f * near, 1, false);
            Fly(ref emptyGun, hip, down, (t - thrownAt) / (fly + .02f), .1f, .26f * near, 0, true);
        }

        void Fly(ref SpriteRenderer gun, Vector3 from, Vector3 to, float u, float rise, float aside, int first, bool open)
        {
            if (u >= 1f) { DropGun(ref gun); return; }
            if (!gun)
            {
                gunClip = gunClip ? gunClip : p.assets.Clip("buck-gun-flying");
                if (!gunClip || u > .6f) return;
                gun = new GameObject(open ? "empty gun" : "full gun").AddComponent<SpriteRenderer>();
                gun.transform.SetParent(p.transform.parent, false);
                if (ActorLighting.SharedMaterial) gun.sharedMaterial = ActorLighting.SharedMaterial;
                Set(gun);
                LanVisual.Track(gun);
            }
            else Set(gun);

            void Set(SpriteRenderer sr)
            {   // less than one turn: from the angle it leaves the one hand in to the one the other takes it in
                int turn = (first - Mathf.Min(7, (int)(Mathf.Max(0f, u) * 8f)) + 16) % 8;
                sr.sprite = gunClip.body[turn + (open ? 8 : 0)];
                sr.flipX = recorder.Facing < 0f;
                float bow = 4f * u * (1f - u);
                sr.transform.position = Vector3.Lerp(from, to, u) + new Vector3(aside * bow, rise * bow);
                sr.transform.localScale = Vector3.one * Mathf.Lerp(DepthBody.Scale(p.Depth), DepthBody.Scale(recorder.Depth), open ? u : 1f - u);
                sr.sortingOrder = Mathf.Max(p.Body.SortingOrder, Floor.Order(recorder.Depth)) + 3;
            }
        }

        static void DropGun(ref SpriteRenderer gun)
        {
            if (gun) { LanVisual.End(gun); Destroy(gun.gameObject); }
            gun = null;
        }

        void EndExchange()
        {
            exchanging = posed = tossed = hung = false;
            DropGun(ref fullGun);
            DropGun(ref emptyGun);
        }
    }
}
