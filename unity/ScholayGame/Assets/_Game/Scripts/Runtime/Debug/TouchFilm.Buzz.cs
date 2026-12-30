#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 手机震动: what reaches the motor and what does not (DevApi ?a=touch&k=buzz), and on a phone each one in turn with what
    /// they cost in frames (launch argument -haptic-cost; k=buzzcost).
    sealed partial class TouchFilm
    {
        readonly List<(Buzz kind, float power, float at)> felt = new();
        void Feel(Buzz kind, float power) => felt.Add((kind, power, Time.unscaledTime));
        string Felt => string.Join(" ", felt.Select(f => $"{f.kind}:{f.power:0.00}"));

        static void Hit(PlayerController p, Enemy e, DamageSource source = DamageSource.Weapon, float charge = 1f)
        {
            if (e && e.Alive) DamageSystem.Deal(new DamagePacket { attacker = source == DamageSource.Summon ? null : p, owner = p, source = source, min = 1, max = 1, noCrit = true,
                reaction = new HitInfo { type = HitType.Light, shake = .04f, chargePower = charge } }, e);
        }

        IEnumerator Buzzes()
        {
            failed = 0; int was = GameSettings.Vibration;
            bool god = Dev.God; Dev.God = true; Enemy.AiPaused = true; PadInHand.Touched();
            Haptics.Fired += Feel;
            var p = Hero; AllSkills();
            GameSettings.Vibration = 2;
            yield return new WaitForSeconds(1f);
            var foe = Enemy.AttackTargets.FirstOrDefault(e => e && e.Alive);
            if (!p || !foe) { Say(false, "buzz: a hero and an enemy in the room"); yield break; }
            IEnumerator Clear(float wait = 1.6f) { yield return new WaitForSecondsRealtime(wait); felt.Clear(); }
            bool Only(params Buzz[] kinds) => felt.Select(f => f.kind).SequenceEqual(kinds);

            yield return Clear();
            Hit(p, foe); yield return null; yield return null;
            Say(Only(Buzz.Hit), "buzz: a hit (" + Felt + ")"); yield return Clear();
            Hit(p, foe, charge: 2f); Hit(p, foe); yield return null; yield return null;
            Say(Only(Buzz.Heavy), "buzz: a charged one and a plain one at once, the heavy alone (" + Felt + ")"); yield return Clear();
            Hit(p, foe, DamageSource.Summon); Hit(p, foe, DamageSource.Status); yield return null; yield return null;
            Say(felt.Count == 0, "buzz: a summon's and a burn's hits are still (" + Felt + ")"); yield return Clear();

            // a stream of fire: thinned, and never a hum
            for (float t = 0f; t < 5f; t += Time.unscaledDeltaTime) { Hit(p, foe); yield return null; }
            float tight = 9f; for (int i = 1; i < felt.Count; i++) tight = Mathf.Min(tight, felt[i].at - felt[i - 1].at);
            Say(felt.Count is > 6 and < 18 && tight > .1f, $"buzz: hits every frame for 5 s come as {felt.Count}, {tight:0.00} s apart at the least"); yield return Clear();
            float on = 0f;
            for (float t = 0f; t < 5f; t += Time.unscaledDeltaTime) { Hit(p, foe, charge: 2f); yield return null; }
            for (int i = 0; i < felt.Count; i++) on += Haptics.Feels[(int)felt[i].kind].Length;
            Say(on < 2.2f, $"buzz: heavy hits every frame for 5 s: the motor works {on:0.0} s of it ({felt.Count})"); yield return Clear();

            // the blows he takes
            Dev.God = false; ((ICombatant)p).Heal(9999);
            p.TakeHit(1, p.X + 1f, false, foe); yield return null; yield return null;
            Say(Only(Buzz.Hurt), "buzz: a small blow taken (" + Felt + ")");
            for (float t = 0; t < 4f && p.Invulnerable; t += Time.deltaTime) yield return null;
            yield return Clear();
            p.TakeHit(Mathf.CeilToInt(p.maxHp * .3f), p.X + 1f, false, foe); yield return null; yield return null;
            Say(Only(Buzz.HurtBig), "buzz: a heavy one (" + Felt + ")");
            for (float t = 0; t < 4f && (p.Invulnerable || p.State != PlayerState.Free); t += Time.deltaTime) yield return null;
            yield return Clear();
            int stance = Down("Melee"); for (float t = 0; t < .6f && !p.InCatchStance; t += Time.deltaTime) yield return null;
            p.TakeHit(5, p.X + 1f, false, foe); yield return null; yield return null; Up(stance);
            Say(felt.Any(f => f.kind == Buzz.Catch) && felt.All(f => f.kind is not (Buzz.Hurt or Buzz.HurtBig)), "buzz: 接招 (" + Felt + ")");
            Dev.God = true; ((ICombatant)p).Heal(9999); yield return new WaitForSeconds(2f); yield return Clear();

            // his own fingers
            foreach (var s in p.Skills) if (s != null) s.ReadyAt = 0f;
            int aim = Down(TouchPad.At("Slide") ?? default); yield return null; Move(aim, TouchPad.RingSpot(0)); yield return null; yield return null; yield return null;
            Say(Only(Buzz.Tick), "buzz: the sliding key on a move (" + Felt + ")");
            Move(aim, TouchPad.At("Slide") ?? default); yield return null; Up(aim); yield return Clear();
            foreach (var s in p.Skills) if (s != null) s.ReadyAt = Time.time + 30f;
            yield return Tap("Cell" + SkillLoadout.Cores); yield return null; yield return null;
            Say(felt.Any(f => f.kind == Buzz.Deny), "buzz: a move still cooling (" + Felt + ")");
            foreach (var s in p.Skills) if (s != null) s.ReadyAt = 0f;
            yield return Clear();
            // Fire at nothing, held to the full: one snap, one push as it goes
            float home = p.X; int hold = Down("Fire"); for (float t = 0; t < 3.5f && p.RangedChargeProgress < 1f; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(.3f);
            Say(Only(Buzz.Full), "buzz: the charge is full, once (" + Felt + ")"); felt.Clear();
            Up(hold); yield return new WaitForSeconds(.5f);
            Say(felt.Count > 0 && felt[0].kind == Buzz.Heavy, "buzz: let go (" + Felt + ")"); yield return Clear();

            // the room's
            float eye = Camera.main.transform.position.x;
            GameFeel.Quake(eye + 1f, .4f, .3f); yield return null; yield return null; float close = felt.Count == 1 ? felt[0].power : 0f; yield return Clear();
            GameFeel.Quake(eye + 9f, .4f, .3f); yield return null; yield return null; float far = felt.Count == 1 ? felt[0].power : 0f; yield return Clear();
            GameFeel.Quake(eye + 20f, .4f, .3f); yield return null; yield return null;
            Say(close > far && far > 0f && felt.Count == 0, $"buzz: a slam near {close:0.00}, further off {far:0.00}, out of sight none"); yield return Clear();

            // off, weak, and the menu
            GameSettings.Vibration = 1; Hit(p, foe); yield return null; yield return null; float weak = felt.Count == 1 ? felt[0].power : 0f;
            yield return Clear(); GameSettings.Vibration = 0;
            Hit(p, foe, charge: 2f); GameFeel.Quake(eye, .4f, .3f); Haptics.Play(Buzz.Tick); yield return null; yield return null;
            Say(weak is > 0f and < .6f && felt.Count == 0, $"buzz: 弱 is softer ({weak:0.00}), 关 is still (" + Felt + ")");
            GameSettings.Vibration = 2; yield return Clear();
            Haptics.Play(Buzz.Quake); yield return null; yield return null; int stops = Haptics.Stops;
            yield return Tap("Menu", .03f); yield return null; yield return null;
            Say(LanMenu.BlocksInput && Haptics.Stops > stops, "buzz: the menu cuts a hum short"); felt.Clear();
            Haptics.Play(Buzz.Heavy); yield return null; yield return null;
            Say(felt.Count == 0, "buzz: nothing from the fight in a menu (" + Felt + ")");
            LanMenu.DevPlay(); yield return new WaitForSecondsRealtime(1f); yield return Clear();

            foe.ApplyDamage(9999999, new HitInfo { type = HitType.Light }, p); yield return new WaitForSecondsRealtime(.6f);
            Say(!foe.isBoss || felt.Any(f => f.kind == Buzz.BossDown), $"buzz: the boss falls (boss {foe.isBoss}, alive {foe.Alive}: {Felt})"); yield return Clear();

            Dev.God = god; GameSettings.Vibration = was; Haptics.Fired -= Feel;
            Debug.Log("[Touch] BUZZ " + (failed == 0 ? "PASS" : $"FAIL ({failed})"));
        }

        /// His own fall, which ends the run: apart from the rest.
        IEnumerator BuzzDown()
        {
            failed = 0; var p = Hero; PadInHand.Touched(); Enemy.AiPaused = true; Dev.God = false; Haptics.Fired += Feel;
            yield return new WaitForSeconds(2f); felt.Clear();
            int stops = Haptics.Stops; bool hit = p.TakeHit(999999, p.X + 1f, false, null);
            yield return new WaitForSecondsRealtime(.9f);
            Say(felt.Any(f => f.kind == Buzz.Down) && Haptics.Stops == stops, $"buzz: he falls, to the end of it (struck {hit}, alive {p.IsAlive}, cut {Haptics.Stops - stops}: {Felt})");
            Haptics.Fired -= Feel; Debug.Log("[Touch] BUZZ " + (failed == 0 ? "PASS" : "FAIL"));
        }

        /// Each one in turn, for a hand on the phone.
        IEnumerator Tour()
        {
            foreach (var feel in Haptics.Feels)
            {
                Debug.Log("[Touch] now " + feel.name);
                Haptics.Play(feel.kind); yield return new WaitForSecondsRealtime(1.5f);
            }
        }

        /// The same ten seconds of hits with the motor on and off: the frames of both.
        IEnumerator BuzzCost()
        {
            int was = GameSettings.Vibration; PadInHand.Touched(); Dev.God = true; Enemy.AiPaused = true;
            foreach (int step in new[] { 0, 2, 0, 2 })
            {
                GameSettings.Vibration = step; yield return new WaitForSecondsRealtime(1f);
                var foe = Enemy.AttackTargets.FirstOrDefault(e => e && e.Alive); var frames = new List<float>(); int before = Haptics.Count;
                for (float t = 0f, due = 0f; t < 10f; t += Time.unscaledDeltaTime)
                {
                    if (t >= due) { due += .1f; if (foe) { foe.Heal(99); Hit(Hero, foe, charge: (int)(due * 10f) % 8 == 0 ? 2f : 1f); } }
                    yield return null; frames.Add(Time.unscaledDeltaTime * 1000f);
                }
                frames.Sort();
                Debug.Log($"[Touch] COST vibration {step}: {frames.Count / 10f:0.0} fps, median {frames[frames.Count / 2]:0.0} ms, 99% {frames[(int)(frames.Count * .99f)]:0.0} ms, worst {frames[^1]:0.0} ms, {Haptics.Count - before} buzzes");
            }
            GameSettings.Vibration = was;
            Debug.Log("[Touch] COST done");
        }
    }
}
#endif
