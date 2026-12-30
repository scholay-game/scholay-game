using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// What the phone's motor can say (主创 12-29, outputs/2026-12-28-交接/单子/1-触屏.md). Heavier ones come later in the list.
    internal enum Buzz { Tick, Hit, Deny, Full, Heavy, Quake, Catch, Hurt, HurtBig, BossDown, Down }

    /// 手机震动: this player's own hits, blows taken and refusals in the hand. Callers say what happened; what it feels like, how
    /// often it may come and whether it comes at all are settled here, once a frame, the heaviest alone.
    /// A gamepad's motors can hang on Fire later: the patterns say nothing of a phone.
    internal sealed class Haptics : MonoBehaviour
    {
        // ---------------------------------------------------------------- how each one feels: all the numbers

        /// One stroke. length 0 = a tap; above, it hums and dies away over that long. sharp 0 = dull, 1 = crisp.
        internal readonly struct Beat
        {
            internal readonly float at, length, strength, sharp;
            internal Beat(float at, float length, float strength, float sharp) { this.at = at; this.length = length; this.strength = strength; this.sharp = sharp; }
        }
        internal sealed class Feel
        {
            internal readonly Buzz kind; internal readonly string name; internal readonly float gap; internal readonly Beat[] beats;
            internal Feel(Buzz kind, string name, float gap, params Beat[] beats) { this.kind = kind; this.name = name; this.gap = gap; this.beats = beats; }
            internal float Length { get { float end = 0f; foreach (var b in beats) end = Mathf.Max(end, b.at + Mathf.Max(b.length, .02f)); return end; } }
        }
        /// In the order of Buzz. gap: seconds before the same one may come again.
        internal static readonly Feel[] Feels = {
            new(Buzz.Tick, "滑到一格", .03f, new Beat(0f, 0f, .32f, .8f)),
            new(Buzz.Hit, "打中", .13f, new Beat(0f, 0f, .5f, .55f)),
            new(Buzz.Deny, "放不出", .3f, new Beat(0f, 0f, .4f, .3f), new Beat(.09f, 0f, .4f, .3f)),
            new(Buzz.Full, "蓄满", .3f, new Beat(0f, 0f, .75f, 1f)),
            new(Buzz.Heavy, "重招", .45f, new Beat(0f, 0f, 1f, .5f), new Beat(.02f, .14f, .55f, .25f)),
            new(Buzz.Quake, "首领砸地", .6f, new Beat(0f, 0f, .9f, .1f), new Beat(.01f, .3f, .8f, .05f)),
            new(Buzz.Catch, "接招", .2f, new Beat(0f, 0f, 1f, .95f), new Beat(.1f, 0f, .45f, .9f)),
            new(Buzz.Hurt, "挨打", .25f, new Beat(0f, .11f, .7f, .05f)),
            new(Buzz.HurtBig, "挨重打", .25f, new Beat(0f, 0f, 1f, .05f), new Beat(0f, .22f, 1f, .05f)),
            new(Buzz.BossDown, "打倒首领", 1f, new Beat(0f, 0f, 1f, .4f), new Beat(.14f, 0f, .8f, .5f), new Beat(.28f, .5f, .9f, .2f)),
            new(Buzz.Down, "倒下", 1f, new Beat(0f, .16f, 1f, .1f), new Beat(.26f, .5f, .7f, 0f)),
        };
        /// The panel's hand on each (Tuning, haptic.*): times the strengths above.
        internal static float TickPower = 1f, HitPower = 1f, DenyPower = 1f, FullPower = 1f, HeavyPower = 1f, QuakePower = 1f, CatchPower = 1f, HurtPower = 1f, HurtBigPower = 1f, BossDownPower = 1f, DownPower = 1f;
        static float Power(Buzz kind) => kind switch
        {
            Buzz.Tick => TickPower,
            Buzz.Hit => HitPower,
            Buzz.Deny => DenyPower,
            Buzz.Full => FullPower,
            Buzz.Heavy => HeavyPower,
            Buzz.Quake => QuakePower,
            Buzz.Catch => CatchPower,
            Buzz.Hurt => HurtPower,
            Buzz.HurtBig => HurtBigPower,
            Buzz.BossDown => BossDownPower,
            _ => DownPower,
        };
        /// 关、弱、强. A blow that takes this share of his health is a heavy one. A hit that shakes the screen this much, too.
        static readonly float[] Steps = { 0f, .55f, 1f };
        const float BigHurt = .12f, BigShake = .14f;
        /// Hits coming this close together are one run, and a run thins out: after Tiring of them the gap is Tired.
        const float Run = .6f, Tired = .5f; const int Tiring = 6;
        /// The motor rests: at most this much of any second, except for what outranks a hit (Quake and up).
        const float Budget = .4f;

        // ---------------------------------------------------------------- what happened

        /// For a hero, wherever its player sits: the host works every fight out and passes a guest's on.
        internal static void For(ICombatant hero, Buzz kind, float scale = 1f)
        {
            int by = DamageNumbers.By(hero);
            if (by <= 0) return;
            if (DamageNumbers.Mine(by)) Play(kind, scale);
            else if (LanWorld.HostWorld && Spare(by - 1, kind)) LanWorld.PassBuzz(by - 1, kind, scale);
        }

        /// Something the whole room feels (a boss's slam), fainter the further off. amount: as GameFeel.Shake.
        internal static void Quake(float x, float amount)
        {
            if (LanWorld.HostWorld) LanWorld.PassQuake(x, amount);
            QuakeHere(x, amount);
        }
        internal static void QuakeHere(float x, float amount)
        {
            var eye = Camera.main;
            float off = eye ? Mathf.Abs(x - eye.transform.position.x) : 0f;
            float near = Mathf.InverseLerp(14f, 3f, off);
            if (near > 0f) Play(Buzz.Quake, Mathf.Clamp01(.35f + amount * 1.5f) * Mathf.Lerp(.35f, 1f, near));
        }
        internal static void BossDown()
        {
            if (LanWorld.HostWorld) LanWorld.PassBuzz(-1, Buzz.BossDown, 1f);
            Play(Buzz.BossDown);
        }

        internal static void Play(Buzz kind, float scale = 1f)
        {
            if (!inst || scale <= 0f) return;
            if (inst.next is { } n && (n > kind || n == kind && inst.nextScale >= scale)) return;
            inst.next = kind; inst.nextScale = scale;
        }

        void Struck(HitEvent e)
        {
            if (e.damage <= 0 || e.target is PlayerController) return;
            if (e.source is not (DamageSource.Weapon or DamageSource.AirShot or DamageSource.Melee or DamageSource.Skill)) return;   // a summon's and a burn's are not in his hand
            if (e.owner is not PlayerController hero) return;
            bool heavy = e.chargePower > 1f || e.shake >= BigShake || e.source == DamageSource.Skill && (e.meleeFinisher || hero.MoveNow != null && hero.MoveNow.EndsWith(".ult"));
            For(hero, heavy ? Buzz.Heavy : Buzz.Hit, heavy || e.crit ? 1f : .8f);
        }
        void Hurt(HurtEvent e)
        {
            if (e.tick || e.damage <= 0 || e.victim is not PlayerController hero) return;
            For(hero, e.damage >= hero.maxHp * BigHurt ? Buzz.HurtBig : Buzz.Hurt);
        }

        // ---------------------------------------------------------------- when it comes

        static Haptics inst;
        Buzz? next; float nextScale;
        readonly float[] last = new float[Feels.Length];
        readonly Queue<(float at, float length)> spent = new();
        float busyUntil, lastHit = -9f; Buzz busy; int run;
        int hooks = -1; bool quiet;
        static readonly float[,] sent = new float[4, 16];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (inst) return;
            var go = new GameObject("Haptics"); DontDestroyOnLoad(go);
            inst = go.AddComponent<Haptics>();
            for (int i = 0; i < inst.last.Length; i++) inst.last[i] = -9f;
        }

        /// This machine has something to shake, and its player holds it: not with a gamepad in the hands and the phone on the table.
        internal static bool Offered => TouchPad.Live && (HapticMotor.Able || Application.isEditor);
        static bool InPlay => !LanMenu.BlocksInput && Time.timeScale > 0f && !StoryStage.Telling;

        void Update() { if (hooks != CombatEvents.Clears) { hooks = CombatEvents.Clears; CombatEvents.Hit -= Struck; CombatEvents.Hurt -= Hurt; CombatEvents.Hit += Struck; CombatEvents.Hurt += Hurt; } }

        void LateUpdate()
        {
            bool still = !InPlay || !PadInHand.Touch || GameSettings.Vibration == 0;
            if (still && !quiet && Time.unscaledTime < busyUntil) Stop();   // no tail runs on into a menu, a story or a pause
            quiet = still;
            if (next is not { } kind) return;
            next = null;
            // the menus' own: a button dropped in its place
            if (GameSettings.Vibration == 0 || !PadInHand.Touch || !InPlay && kind != Buzz.Tick) return;
            Fire(kind, nextScale);
        }

        void Fire(Buzz kind, float scale)
        {
            float now = Time.unscaledTime;
            if (kind == Buzz.Heavy && now - last[(int)kind] < Feels[(int)kind].gap) { kind = Buzz.Hit; scale = 1f; }
            var feel = Feels[(int)kind];
            float gap = feel.gap;
            if (kind == Buzz.Hit)
            {
                if (now - lastHit > Run) run = 0;
                lastHit = now;
                gap = Mathf.Lerp(gap, Tired, run / (float)Tiring);
            }
            if (now - last[(int)kind] < gap || now < busyUntil && kind <= busy) return;
            while (spent.Count > 0 && now - spent.Peek().at > 1f) spent.Dequeue();
            float used = 0f; foreach (var s in spent) used += s.length;
            if (kind < Buzz.Quake && used + feel.Length > Budget) return;
            float power = Mathf.Clamp01(scale * Power(kind)) * Steps[GameSettings.Vibration];
            if (power <= 0f) return;
            if (kind == Buzz.Hit) run = Mathf.Min(run + 1, Tiring);
            last[(int)kind] = now; busy = kind; busyUntil = now + feel.Length + .04f; spent.Enqueue((now, feel.Length));
            Count++; Fired?.Invoke(kind, power);
            HapticMotor.Play(feel, power);
        }

        /// A guest's run of hits is thinned before it goes on the wire; the guest's own machine does the rest.
        static bool Spare(int seat, Buzz kind)
        {
            if (seat < 0 || seat >= sent.GetLength(0)) return false;
            if (kind is Buzz.Hit or Buzz.Heavy && Time.unscaledTime - sent[seat, (int)kind] is >= 0f and < .1f) return false;
            sent[seat, (int)kind] = Time.unscaledTime;
            return true;
        }

        /// The settings page: what the choice feels like, felt at once.
        internal static void Sample()
        {
            HapticMotor.Stop();
            if (GameSettings.Vibration > 0) HapticMotor.Play(Feels[(int)Buzz.Heavy], Steps[GameSettings.Vibration]);
        }

        void Stop() { next = null; busyUntil = 0f; HapticMotor.Stop(); Stops++; }
        void OnApplicationFocus(bool on) { if (!on) Stop(); }
        void OnApplicationPause(bool on) { if (on) Stop(); }
        void OnDestroy() { if (inst == this) { HapticMotor.Stop(); inst = null; } }

        /// For the checks: what went to the motor.
        internal static event Action<Buzz, float> Fired;
        internal static int Count { get; private set; }
        internal static int Stops { get; private set; }
    }
}
