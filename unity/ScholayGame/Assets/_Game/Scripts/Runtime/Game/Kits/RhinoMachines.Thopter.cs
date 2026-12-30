using UnityEngine;

namespace ScholayGame
{
    /// 扑翼机 (主创 12-23, in place of 液体飞弹车, kind 1): 牛犀犀 stands in its open pit. On the floor it cannot move, only he
    /// turns and shoots; Space held for ThopterHold takes it up, held again brings it down. In the air it goes any of four
    /// ways and flies backwards rather than turn; blows from the floor miss him there, shots still reach him. He fights with his
    /// own J. Taking off and landing, its wind knocks down whoever is under it. Nobody in it: it comes down by itself.
    /// It stays up AirSeconds at a time and then comes down by itself; down, it rests RestSeconds before it will rise again
    /// (主创's hub, 12-24): it smokes and beats slower before it gives up, and only coughs when asked too soon.
    /// At the end of its 30 s it falls out of the air, comes apart and explodes.
    internal sealed partial class RhinoMachines
    {
        const int Thopter = 1;
        const float ThopterHold = .3f, ThopterRise = .6f, ThopterDescend = .65f;
        const float ThopterRun = 1.45f, ThopterDepthRun = 1.45f, ThopterGetUp = .38f, ThopterStop = .3f;
        const float ThopterBreakSeconds = .95f, WindX = 2.5f, WindDepth = .95f, ArriveFrom = 3.2f;
        const int WindDamage = 8;
        const float AirSeconds = 10f, TiredSeconds = 2f, RestSeconds = 3f, CoughEvery = .55f;
        float flown, wings, spaceHeld, beatAt, jetAt, draftAt, fallSpeed;   // flown: 0 on the floor, 1 at its height
        bool aloft, spaceSpent, arriving;
        float airLeft, restedAt, coughAt, coughedAt, tired;   // tired: 0 fresh, 1 about to give up

        /// Drawn at the heights this gives (scale 1): up and down gently, and lower than that when it falls.
        float ThopterHeight => arriving ? flown * ArriveFrom : flown * flown * (3f - 2f * flown) * RhinoThopter.Hover;

        /// Up in the air in it: what strikes along the floor passes under him (Enemy.StrikeArea); a shot does not.
        internal static bool Aloft(PlayerController actor) =>
            actor && actor.TryGetComponent<RhinoMachines>(out var kit) && kit.driving && kit.vehicle is { Kind: Thopter } && kit.ThopterHeight > AttackFootprint.ClearHeight;

        /// Someone flies it somewhere in that path (EnemyShot goes up at him).
        internal static bool AloftIn(AttackFootprint path)
        {
            foreach (var kit in Flying) if (kit && Aloft(kit.owner) && path.Contains(kit.owner.X, kit.owner.Depth)) return true;
            return false;
        }
        static readonly System.Collections.Generic.HashSet<RhinoMachines> Flying = new();

        void NewThopter(bool falls)
        {
            aloft = false; arriving = falls;
            flown = falls ? 1f : 0f; wings = falls ? 1f : 0f;
            spaceHeld = 0f; spaceSpent = true;   // the Space of 空格+L that called it does not start it as well
            beatAt = jetAt = draftAt = 0f; fallSpeed = 0f;
            airLeft = AirSeconds; restedAt = 0f; coughAt = 0f; coughedAt = -10f; tired = 0f;
            if (falls) GameAudio.Action(GameAudio.Cue.ThopterLand, vehicle.Position.x);
        }

        void TickThopter(Machine v, float dt)
        {
            var rider = driving ? owner : null;
            if (rider && rider.State == PlayerState.Down)
            {   // knocked out of the pit: he falls from where he was
                float lift = rider.Body.seatLift;
                Dismount();
                rider.Body.height = lift;
                rider.Body.Sync();
                rider = null;
            }

            // Space held: up, or down again. The blades open while he holds it, and close if he lets go too soon.
            bool held = rider && !v.Breaking && !arriving && Time.time - standAt > ThopterHopTime && rider.HoldsVehicleControl(JumpControl);
            if (!held) { spaceHeld = 0f; spaceSpent &= rider && rider.HoldsVehicleControl(JumpControl); }
            else if (!aloft && (flown > 0f || Time.time < restedAt)) { spaceHeld = 0f; if (flown <= 0f && !spaceSpent) Cough(v); }
            else if (!spaceSpent && (spaceHeld += dt) >= ThopterHold)
            {
                spaceSpent = true;
                if (!aloft) TakeOff(v); else ComeDown(v);
            }
            if (aloft) airLeft -= dt;
            if (aloft && !v.Breaking && (!rider || airLeft <= 0f)) ComeDown(v);
            tired = Mathf.MoveTowards(tired, aloft && airLeft < TiredSeconds ? 1f : flown > 0f ? tired : 0f, dt / .8f);

            if (flown > 0f) Flying.Add(this); else Flying.Remove(this);
            float was = flown;
            if (v.Breaking) { fallSpeed += 26f * dt; flown = Mathf.Max(0f, flown - fallSpeed * dt / RhinoThopter.Hover); }
            else flown = Mathf.MoveTowards(flown, aloft ? 1f : 0f, dt / (aloft ? ThopterRise : ThopterDescend));
            if (was > 0f && flown <= 0f) ThopterLands(v);
            float ready = aloft || flown > 0f ? 0f : Mathf.Clamp01(spaceHeld / ThopterHold);
            float open = flown > 0f || aloft ? 1f : Mathf.Max(ready, Time.time - coughedAt < .13f ? .42f : 0f);   // too soon: they twitch and close again
            wings = Mathf.MoveTowards(wings, open, dt / (open > wings ? .22f : .4f));

            Vector2 want = rider && aloft && flown > .45f && !v.Breaking ? steer : Vector2.zero;
            steer = Vector2.zero;
            float power = owner.Stats.Get(Stat.MoveSpeed);
            var full = new Vector2(owner.Def.runSpeed * ThopterRun, owner.Def.depthSpeed * ThopterDepthRun) * power;
            float before = truckSpeed.x;
            Roll(v, want, full, ThopterGetUp, ThopterStop, dt);
            v.Thopter.Place(v.Position, v.Face, ThopterHeight, wings, ready, truckSpeed, (truckSpeed.x - before) / dt, driving || hopsOff.Count > 0, tired, v.Body.color, dt);

            if (flown > 0f && !v.Breaking) ThopterAir(v, want);
            if (rider) Carry(rider, v);
        }

        void TakeOff(Machine v)
        {
            aloft = true; airLeft = AirSeconds;
            GameAudio.Action(GameAudio.Cue.ThopterRise, v.Position.x);
            beatAt = Time.time + 1.05f;
            Wind(v, 1f);
        }

        void ComeDown(Machine v)
        {
            aloft = false;
            GameAudio.Action(GameAudio.Cue.ThopterLand, v.Position.x);
        }

        void ThopterLands(Machine v)
        {
            v.Thopter.Touch(v.Breaking ? 4f : arriving ? 3.4f : 2.4f);
            bool fresh = arriving; arriving = false;
            if (v.Breaking) { GameAudio.Action(GameAudio.Cue.BossLand, v.Position.x); GameFeel.Shake(.2f, .18f); return; }
            if (!fresh) { restedAt = Time.time + RestSeconds; coughAt = Time.time + .25f; }
            GameFeel.Shake(.12f, .14f);
            Wind(v, .8f);
        }

        /// Asked to rise before it has rested: one exhaust spits black smoke, the blades twitch, and that is all.
        void Cough(Machine v)
        {
            if (Time.time < coughAt) return;
            coughAt = Time.time + CoughEvery * Random.Range(.9f, 1.15f); coughedAt = Time.time;
            v.Thopter.Touch(1.1f);
            FxBurst.Play("thopter-cough", v.Thopter.Exhaust(Random.Range(0, 2)), Floor.Order(v.Position.y) + 1, left: v.Face > 0f, share: true);
            GameAudio.Action(GameAudio.Cue.ThopterCough, v.Position.x);
        }

        /// The blast of air off its blades: dust along the floor to both sides, and whoever is under it is thrown down.
        void Wind(Machine v, float strength)
        {
            float scale = DepthBody.Scale(v.Position.y);
            for (int side = -1; side <= 1; side += 2)
                FxBurst.Play("thopter-wash", Floor.Point(v.Position.x + side * Random.Range(.5f, 1.1f) * scale, v.Position.y, .08f), Floor.Order(v.Position.y) + 40, left: side < 0, share: true);
            Strike(v.Position, WindX * scale, WindDepth, Scaled(Mathf.RoundToInt(WindDamage * strength), v.Power), HitType.Down, Element.None, ellipse: true);
        }

        /// While it flies: the beat of its blades, the two exhausts, now and then a little dust from the floor under it.
        void ThopterAir(Machine v, Vector2 want)
        {
            float now = Time.time;
            if (aloft && now >= beatAt) { beatAt = now + 1.2f; GameAudio.Action(GameAudio.Cue.ThopterBeat, v.Position.x, 1f - .22f * tired); }
            if (now >= jetAt && tired > 0f)
            {   // out of breath: thick black smoke from both
                jetAt = now + Random.Range(.07f, .13f);
                for (int i = 0; i < 2; i++) FxBurst.Play("thopter-smoke", v.Thopter.Exhaust(i), Floor.Order(v.Position.y) + 1, left: v.Face > 0f, share: true);
            }
            else if (now >= jetAt)
            {
                bool ahead = want.x * v.Face > .1f;
                jetAt = now + (ahead ? .09f : .2f) * Random.Range(.8f, 1.25f);
                FxBurst.Play("thopter-jet", v.Thopter.Exhaust(Random.Range(0, 2)), Floor.Order(v.Position.y) + 1, left: v.Face > 0f, share: true);
            }
            if (now >= draftAt)
            {
                draftAt = now + Random.Range(.35f, .75f);
                float side = Random.value < .5f ? -1f : 1f;
                FxBurst.Play("thopter-draft", Floor.Point(v.Position.x + side * Random.Range(.2f, 1.8f), v.Position.y - .1f, .05f), Floor.Order(v.Position.y) + 40, left: side < 0f, share: true);
            }
        }

        /// 30 s are up: he jumps clear, it drops, comes apart, then blows up (RoadsterBlast).
        void EndThopter()
        {
            var v = vehicle;
            if (!v.Breaking)
            {
                v.Breaking = true; aloft = false;
                v.Body.color = Color.white;
                v.Thopter.Break();
                if (driving) Dismount(true);
                evacuating = true;
                evacuationEnds = Time.time + ThopterBreakSeconds;
                GameAudio.Action(GameAudio.Cue.MetalDeath, v.Position.x);
            }
            if (Time.time < evacuationEnds) return;
            v.Thopter.Bury();
            Explode(v, BlastRadii(Thopter).x, 58, Chem);
            ClearVehicle();
        }
    }
}

namespace ScholayGame
{
    internal sealed partial class RhinoMachines
    {
        /// The 扑翼机 as it stands now, for the film's checks and the campaign bot (which the release player compiles too).
        internal (Vector2 at, float face, float height, bool aloft, bool riding, bool breaking, float airLeft)? ThopterNow =>
            vehicle is { Kind: Thopter } v ? (v.Position, v.Face, ThopterHeight, aloft, driving, v.Breaking, airLeft) : null;
    }
}
