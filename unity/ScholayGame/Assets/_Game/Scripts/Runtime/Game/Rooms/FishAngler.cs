using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// This machine's own angler: reads K (walking away and L end it), times the bite and runs the slider here, so that
    /// nothing waits for the network, and tells the judge what came of it (FunFishing.Tell). Draws the slider (FishGauge)
    /// beside the hero for this player alone.
    internal sealed class FishAngler : MonoBehaviour
    {
        internal FunFishing owner;
        internal FishReel reel;
        internal FishBite bite;
        /// Seconds since the float landed (negative while it flies).
        internal float waited;
        internal const float FlySeconds = .35f;
        int heard = -1, was;
        bool told, stood, held;
        float deafUntil;
        Vector3 slotAt;
        float reelOver;

        /// The wait's clock: a frame that hangs counts little, so a stutter never eats a bite.
        internal static float Step => Mathf.Min(Time.deltaTime, .05f);

        /// Checks and films: presses K for this machine's angler without a keyboard.
        internal static bool AutoHeld, AutoPress;

        void Update()
        {
            if (!owner) return;
            int seat = FunPlay.MySeat;
            if (seat < 0 || seat >= FunPlay.Seats) return;
            var now = owner.StanceOf(seat);
            if (now == FunFishing.Stance.Off) { reel = null; was = 0; stood = false; heard = owner.casts[seat]; Draw(null); return; }
            if (heard != owner.casts[seat] || was == 0)
            {   // a new cast: the float is on its way
                heard = owner.casts[seat];
                bite = FishBite.Roll(new System.Random(owner.dice[seat]));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (owner.devBite != null) bite = owner.devBite;
#endif
                waited = -(owner.lead[seat] + FlySeconds); told = false; reel = null;
                deafUntil = Time.time + FishReelRules.Deaf;
            }
            if (now == FunFishing.Stance.Ready && was != (int)FunFishing.Stance.Ready) { told = false; reel = null; }
            was = (int)now;
            bool press = Keys(seat, out bool away);
            if (away) { owner.Tell(FunFishing.Word.Leave); Draw(null); return; }
            if (Time.time < deafUntil) press = false;
            if (reel != null && reel.result != 0 && Time.time > reelOver) reel = null;
            if (told) { Draw(reel); return; }
            switch (now)
            {
                case FunFishing.Stance.Ready:
                    if (press) { told = Judged(FunFishing.Word.Cast); deafUntil = Time.time + FishReelRules.Deaf; }
                    break;
                case FunFishing.Stance.Out or FunFishing.Stance.Reel when reel != null:
                    reel.Run(Step, held);   // a frame that hangs costs the slider no more than .05 s: nothing is lost while nothing is seen
                    if (reel.struck != 0f) GameAudio.At(GameAudio.Cue.SliderBump, slotAt.x);
                    if (reel.result != 0)
                    {
                        told = true; reelOver = Time.time + (reel.result > 0 ? .45f : .7f);   // the full or empty gauge is seen for a moment
                        owner.Tell(reel.result > 0 ? FunFishing.Word.Landed : FunFishing.Word.Lost, reel.ChestWon, reel.perfect);
                    }
                    break;
                case FunFishing.Stance.Out:
                    waited += Step;
                    if (waited >= bite.bite + bite.window) { told = true; owner.Tell(FunFishing.Word.Late); }
                    else if (press && waited >= bite.bite)
                    {
                        reel = new FishReel(owner.TrackOf(seat), owner.dice[seat], owner.chest[seat]);
                        owner.Tell(FunFishing.Word.Strike);
                        GameAudio.Play(GameAudio.Cue.FishStrike);
                    }
                    else if (press && waited >= 0f) { told = true; owner.Tell(FunFishing.Word.Early); }   // not heard while the float is in the air
                    break;
            }
            Draw(reel);
        }

        /// Solo hears a refused cast at once (the purse is short) and goes on listening; a guest's answer comes with the note.
        bool Judged(FunFishing.Word word) { owner.Tell(word); return false; }

        bool Keys(int seat, out bool away)
        {
            away = false; held = AutoHeld;
            bool press = AutoPress;
            AutoPress = false;
            if (LanMenu.BlocksInput) { held = false; return false; }
            var gp = Gamepad.current;
            held |= KeyBinds.Held(GameKey.Melee);
            press |= KeyBinds.Down(GameKey.Melee);
            bool walks = KeyBinds.Walk() != Vector2.zero || gp != null && gp.leftStick.ReadValue().magnitude > .5f;
            // the key it walked up with does not count until it was let go once
            if (!walks) stood = true;
            away = walks && stood || KeyBinds.Down(GameKey.Hop);
            return press;
        }

        // ---------------------------------------------------------------- the slider (FishGauge draws it)
        FishGauge gauge;

        internal static Color TierColour(int tier) => tier switch
        {
            0 => new Color32(215, 235, 240, 255), 1 => new Color32(80, 150, 240, 255), 2 => new Color32(240, 160, 70, 255),
            3 => new Color32(190, 110, 220, 255), 4 => new Color32(235, 70, 60, 255), _ => new Color32(250, 210, 80, 255),
        };
        internal static float TierSize(int tier) => tier switch { 0 => .3f, 1 => .42f, 2 => .62f, 3 => .6f, 4 => .95f, _ => .4f };

        void Draw(FishReel r)
        {
            if (!gauge)
            {
                if (r == null) return;
                gauge = FishGauge.Make(transform);
            }
            if (r == null || !owner.SeatSpot(FunPlay.MySeat, out var hero)) { gauge.Show(null, default); return; }
            // behind the hero's back as it were: the rod, the line and the float are on the other side
            float side = owner.floatX[FunPlay.MySeat] >= hero.x ? -1f : 1f;
            slotAt = new Vector3(hero.x + side * 1.3f, DepthBody.ScreenY(hero.y) + .12f, 0f);
            gauge.Show(r, slotAt);
        }
    }

    /// One seat's rod, line and float, and the fish's shadow under the water, on every machine: it runs the cast's own times
    /// from when this machine heard of the cast.
    internal sealed class FishRod : MonoBehaviour
    {
        FunFishing owner;
        int seat, heard = -1, wasStance, wasWord;
        FishBite bite;
        float t, flee, actFor, shown, fightIn;
        FunFishing.Stance acted;
        SpriteRenderer rod, bob, shadow;
        FishLine line;
        bool nibbled, bitten;

        internal void Init(FunFishing f, int s)
        {
            owner = f; seat = s;
            transform.SetParent(f.transform);
            shadow = WorldUtil.Rect(transform, "Shadow", Vector3.zero, Vector2.one, Color.clear, FunFishing.WaterOrder + 1, SpriteFactory.Kind.Circle);
            float w = RoomArt.Width("room-bobber", f.EdgeSpot.y) * (f.Quay ? .85f : 1.1f);
            bob = WorldUtil.Rect(transform, "Float", Vector3.zero, new Vector2(w, w), Color.white, FunFishing.WaterOrder + 3);
            GameSprites.Use(bob, "room-bobber", w);
            line = FishLine.Make(transform);
            rod = WorldUtil.Rect(transform, "Rod", Vector3.zero, Vector2.one, new Color32(120, 80, 45, 255), 0);
            heard = 0;
        }

        static void Stick(SpriteRenderer sr, Vector2 a, Vector2 b, float thick)
        {
            var d = b - a;
            sr.transform.SetPositionAndRotation((a + b) / 2f, Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg));
            sr.transform.localScale = new Vector3(d.magnitude / .32f, thick / .32f, 1f);
        }

        void Ring(float wide, float delay = 0f)
        {
            FxClip.Play("water-splash", owner.Water(owner.floatX[seat]), FunFishing.WaterOrder + 4, width: wide);
        }

        /// The judge shows the hero's part, act by act, by this cast's own clock; the guests see it from its snapshots.
        void Update()
        {
            if (!owner || !FunPlay.Judges) return;
            var hero = owner.HeroOf(seat);
            if (!hero) return;
            var now = owner.StanceOf(seat);
            if (now != acted) { acted = now; actFor = 0f; } else actFor += Time.deltaTime;
            if (!hero.Fishing) return;
            if (!hero.IsAlive || hero.State != PlayerState.Free) { hero.EndFishing(); return; }
            if (now == FunFishing.Stance.Show && actFor == 0f) shown = 0f; else shown += Time.deltaTime;
            float lift = hero.FishSeconds(FishAct.Lift);
            switch (now)
            {
                case FunFishing.Stance.Off:   // round to the side view again, the rod away
                    if (actFor >= hero.FishSeconds(FishAct.ReelIn)) hero.EndFishing();
                    else hero.FishPose(FishAct.ReelIn, actFor);
                    break;
                case FunFishing.Stance.Reel when actFor < lift: hero.FishPose(FishAct.Lift, actFor); break;
                case FunFishing.Stance.Reel: hero.FishPose(FishAct.Fight, actFor - lift); break;
                case FunFishing.Stance.Out: Waits(hero, owner.casts[seat] == heard && bite != null ? t : -(owner.lead[seat] + FishAngler.FlySeconds)); break;
                default:
                    var end = owner.last[seat] == (int)FunFishing.Word.Landed ? FishAct.Land : FishAct.Miss;
                    if (shown < hero.FishSeconds(end)) hero.FishPose(end, shown); else hero.FishPose(FishAct.Wait, Time.time);
                    break;
            }
        }

        /// From the cast to the bite, `at` seconds after the float lands: turns (the first time), throws, waits, a 虚惊, the bite.
        void Waits(PlayerController hero, float at)
        {
            float since = at + FishAngler.FlySeconds + owner.lead[seat], turn = owner.turn[seat];
            if (since < turn) { hero.FishPose(FishAct.Turn, since); return; }
            if (at >= bite.bite) { hero.FishPose(FishAct.Bite, at - bite.bite); return; }
            foreach (float n in bite.nibbles)
                if (at >= n && at < n + hero.FishSeconds(FishAct.Nibble)) { hero.FishPose(FishAct.Nibble, at - n); return; }
            if (since - turn < hero.FishSeconds(FishAct.Throw)) hero.FishPose(FishAct.Throw, since - turn);
            else hero.FishPose(FishAct.Wait, at);
        }

        void OnDestroy()
        {
            if (owner && owner.HeroOf(seat) is { } hero && hero) hero.EndFishing();
        }

        /// The rod's tip where this machine draws the hero with its fishing clips; null for one that has none yet.
        Vector3? Tip()
        {
            var hero = owner.HeroOf(seat);
            return hero ? hero.Fishing ? hero.FishTip : null : LanWorld.ShownFishTip(seat);
        }

        void LateUpdate()
        {
            if (!owner) return;
            var now = owner.StanceOf(seat);
            bool at = now != FunFishing.Stance.Off && owner.SeatSpot(seat, out _);
            var painted = Tip();
            rod.enabled = at && painted == null;
            var tier = (int)owner.TrackOf(seat).Tier;
            float x = owner.floatX[seat];
            if (owner.casts[seat] != heard)
            {
                heard = owner.casts[seat];
                bite = FishBite.Roll(new System.Random(owner.dice[seat]));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (owner.devBite != null) bite = owner.devBite;
#endif
                t = -(owner.lead[seat] + FishAngler.FlySeconds); nibbled = bitten = false; flee = 0f;
                GameAudio.At(GameAudio.Cue.FishCast, x, 1f, Mathf.Max(0f, owner.lead[seat] - .3f));
            }
            float was = t;
            t += FishAngler.Step;
            bool wet = at && now is FunFishing.Stance.Out or FunFishing.Stance.Reel;
            bool reeling = now == FunFishing.Stance.Reel, under = false;   // under: the float is out of sight, the line goes into the water
            float tug = 0f;   // how hard the tip is pulled down
            var w = owner.Water(x);
            float dip = Mathf.Sin(Time.time * 2.6f + seat) * .02f;
            if (wet && !reeling)
            {
                if (was < 0f && t >= 0f) { Ring(.5f); GameAudio.At(GameAudio.Cue.FishFloat, x); }
                float n = bite.Nibble(t);
                if (n >= 0f)
                {   // 虚惊: a light dip, a small ring, the tip trembles, a light sound
                    dip -= Mathf.Sin(n * Mathf.PI) * .06f; tug = .12f + .05f * Mathf.Sin(t * 70f);
                    if (!nibbled) { nibbled = true; Ring(.35f); GameAudio.At(GameAudio.Cue.FishNibble, x); }
                }
                else nibbled = false;
                if (t >= bite.bite && t < bite.bite + bite.window)
                {   // the bite: all of it goes under, a splash, the tip goes down hard, a deep sound
                    under = true; tug = .6f + .06f * Mathf.Sin(t * 45f);
                    if (!bitten) { bitten = true; Ring(1f); GameAudio.At(GameAudio.Cue.FishBite, x); }
                }
            }
            // the fight: one sound again and again, the same for every fish (its size is not to be told by it)
            if (!reeling) fightIn = .3f;
            else if ((fightIn -= Time.deltaTime) <= 0f) { fightIn = 1.3f; GameAudio.At(GameAudio.Cue.FishFight, x); }
            if (reeling) { under = true; tug = .6f + .08f * Mathf.Sin(Time.time * 23f); }
            var word = now == FunFishing.Stance.Show ? owner.last[seat] : 0;
            if (word != wasWord)
            {
                wasWord = word;
                if (word is (int)FunFishing.Word.Early or (int)FunFishing.Word.Late or (int)FunFishing.Word.Lost)
                { flee = .001f; Ring(1f); GameAudio.At(GameAudio.Cue.FishGone, x); }
            }
            if (flee > 0f) { flee += Time.deltaTime; if (flee > .9f) flee = 0f; }

            // got away: its shadow swims off, as big as it was (nothing tells its size before that)
            bool shade = flee > 0f;
            shadow.enabled = shade;
            float size = FishAngler.TierSize(tier) * 1.5f;
            if (shade)
            {
                float away = flee * 3f, a = .5f * (1f - flee / .9f);
                shadow.color = new Color(.02f, .05f, .08f, a);
                shadow.transform.position = w + new Vector3(away, -.12f, 0f);
                shadow.transform.localScale = new Vector3(size / .32f, size * .34f / .32f, 1f);
            }

            bool thrown = wet && t >= -FishAngler.FlySeconds;   // out of the hero's hand
            bob.enabled = thrown && !under;
            line.Hide();
            if (!at) return;
            owner.SeatSpot(seat, out var hero);
            float s = DepthBody.Scale(hero.y);
            var hand = new Vector2(hero.x, DepthBody.ScreenY(hero.y) + 1.05f * s);
            float side = x >= hero.x ? 1f : -1f;
            var tip = hand + new Vector2(side * .75f, 1.15f - tug) * s;
            if (wet && t < 0f) tip = Vector2.Lerp(hand + new Vector2(-side * .7f, .9f) * s, tip, 1f + t / FishAngler.FlySeconds);   // the swing
            int order = RoomArt.Order(hero.y);
            if (painted is { } drawn) tip = (Vector2)drawn + Vector2.down * (reeling || t >= bite.bite ? 0f : tug * .25f * s);
            else { rod.sortingOrder = order + 12; Stick(rod, hand, tip, .07f); }
            Vector3 end = w + (under ? new Vector3(Mathf.Sin(Time.time * 5f) * .06f, -.02f, 0f) : Vector3.up * dip);
            if (wet && t < 0f) { float f = 1f + t / FishAngler.FlySeconds; end = Vector3.Lerp(tip, w, f) + Vector3.up * Mathf.Sin(f * Mathf.PI) * .6f; }
            bob.transform.position = end;
            if (painted != null && now == FunFishing.Stance.Show)
            {   // on the line: out of the water and up over the head; an empty pull brings the float in
                if (word == (int)FunFishing.Word.Landed) { if (owner.Field.Mouth(seat) is { } mouth) line.Show(tip, mouth, 0f, order + 11); }
                else if (flee > 0f)
                {
                    bob.enabled = true;
                    bob.transform.position = Vector3.Lerp(w, (Vector3)tip + Vector3.down * .55f, Mathf.SmoothStep(0f, 1f, flee / .45f));
                    line.Show(tip, bob.transform.position, 0f, order + 11);
                }
            }
            if (thrown) line.Show(tip, end, tug > .3f ? 0f : .1f * Mathf.Clamp01(1f + t / FishAngler.FlySeconds), order + 11);
        }
    }
}
