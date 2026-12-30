using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // The three armours (the lead, 12-23): each has health of its own, which every blow takes before his, and no time limit;
    // emptied, it falls off him and only then its long cooldown starts. All three broken at once is the gap he must live through.
    // What is left of them, and of their cooldowns, goes with him from room to room.
    //
    // 猿骑重铠 and 大圣重铠, the two he wears: he fights in
    // them with his own whole melee, unchanged in timing and feel: the K chain, 长按 K, a jump's K, K+L, the roll, the
    // back-hop, his Ta and Tb moves. Only their pictures, their longer reach and their level's power are the armour's.
    // Guns are the one thing he cannot use, so J and J+L are blows of the armour's own here:
    //   J    骑士 lunges and runs the sword through what is in front; 大圣 shoots the staff out to a long reach
    //   J+L  a step back out of the way, then 骑士 cuts through, 大圣 sweeps the staff wide
    // J may cut in once a K blow has landed; the jump, the roll, the back-hop and K all break out of J.
    public sealed partial class BuckSkillCombat
    {
        internal const float DrawCooldown = 3f;   // as the J+L it stands in for
        const float ThrustEvery = .55f, HeavyBuffer = .3f, DrawGuard = .2f;

        internal bool InRig => armor == "ape-rig";
        internal bool WornArmor => armor is "ape-knight" or "cudgel-king";
        bool Knight => armor == "ape-knight";

        string heavy;             // the armour's own blow going on: "-thrust" (J) or "-draw" (J+L)
        bool heavyHit, kAfter;    // it has landed; a K pressed before that waits for it
        float heavyFace, heavyMoved, heavyAsked = float.NegativeInfinity, nextThrust, nextDraw;

        /// For tests.
        internal int Thrusts { get; private set; }
        internal int Draws { get; private set; }
        internal string ArmorBlow => heavy;

        /// He stands in the blow: the arrows do not walk him (a jump, a roll and the back-hop still go).
        internal bool Planted => heavy != null;

        // ------------------------------------------------------------------ J and J+L
        bool ArmorFireEdge(bool pressed)
        {
            if (!WornArmor) return false;
            if (pressed) heavyAsked = Time.time;
            return true;
        }

        /// J+L can go now. `fresh`: the first of the two keys only just started its hop, roll or swing, which is taken back.
        internal bool DrawReady(bool fresh) => WornArmor && p.IsAlive && !MeleeActive && pendingSummon == null && p.CastingSkill == null &&
            Time.time >= nextDraw && !p.Stats.Has(ActorFlag.Frozen) &&
            (p.State is PlayerState.Free or PlayerState.Melee || fresh && (p.State == PlayerState.Dodge || p.State == PlayerState.Air && p.BackHopAge >= 0f));

        internal bool TryDraw()
        {
            if (!DrawReady(false) || p.State != PlayerState.Free) return false;
            nextDraw = Time.time + DrawCooldown;
            if (p.Kit is BuckKit kit) kit.BeginCooldownOf("sixgun");   // its place on the row shows the wait
            p.GearInvulnerable(DrawGuard);
            Draws++;
            BeginHeavy("-draw");
            return true;
        }

        void TryThrust()
        {
            if (MeleeActive || RangedBusy || pendingSummon != null || swinging || p.CastingSkill != null || Time.time < nextThrust) return;
            if (p.State == PlayerState.Air)
            {   // in the air J is the same one blow a jump has
                if (p.Melee()) heavyAsked = float.NegativeInfinity;
                return;
            }
            if (p.State == PlayerState.Melee && !p.EndLandedMelee() || p.State != PlayerState.Free || p.InCatchStance) return;
            nextThrust = Time.time + ThrustEvery;
            Thrusts++;
            BeginHeavy("-thrust");
        }

        void BeginHeavy(string blow)
        {
            var clip = ArmorClip(blow);
            if (!clip) return;
            heavy = blow;
            heavyHit = kAfter = swinging = false;
            heavyMoved = 0f;
            heavyFace = p.Facing;
            heavyAsked = float.NegativeInfinity;
            BeginFumboAction(clip.id);
            bool draw = blow == "-draw";   // one sound a blow, its weight on the frame that lands
            float lands = FrameTime(clip, clip.impactFrame);
            if (draw) GameAudio.Action(Knight ? GameAudio.Cue.KnightSlash : GameAudio.Cue.StaffSweep, p.X, .86f, Mathf.Max(0f, lands - (Knight ? .14f : .09f)));
            else GameAudio.Action(Knight ? GameAudio.Cue.KnightThrust : GameAudio.Cue.StaffThrust, p.X, 1f, Mathf.Max(0f, lands - (Knight ? .07f : .06f)));
        }

        void DropHeavy()
        {
            if (heavy == null) return;
            heavy = null;
            kAfter = false;
            actionClip = null;
        }

        /// K while the armour's own blow is going on: once it has landed the chain takes over, before that it waits.
        internal bool HoldsMelee()
        {
            if (heavy == null) return false;
            if (!heavyHit) { kAfter = true; return true; }
            DropHeavy();
            return false;
        }

        void TickWorn()
        {
            if (heavy != null && (p.State != PlayerState.Free || MeleeActive || p.CastingSkill != null || p.InCatchStance)) DropHeavy();
            if (heavy != null) StepHeavy();
            if (heavy == null && Time.time - heavyAsked <= HeavyBuffer) TryThrust();
        }

        void StepHeavy()
        {
            var clip = FumboClip(actionClip);
            float t = Time.time - actionStarted, lands = FrameTime(clip, clip.impactFrame), end = FrameTime(clip, clip.FrameCount);
            bool draw = heavy == "-draw";
            float back = draw ? 1.3f * Mathf.SmoothStep(0f, 1f, t / (lands * .55f)) : 0f;
            float into = Knight ? draw ? 2.3f : 1.4f : draw ? .7f : .35f;
            float at = into * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lands * (draw ? .65f : .4f), lands, t)) - back;
            p.Body.x = Mathf.Clamp(p.Body.x + heavyFace * (at - heavyMoved), p.minX, p.maxX);
            heavyMoved = at;
            if (!heavyHit && t >= lands) LandHeavy(draw);
            if (heavyHit && kAfter && t >= lands + .06f) { DropHeavy(); p.Melee(); return; }
            if (t >= end) DropHeavy();
        }

        void LandHeavy(bool draw)
        {
            heavyHit = true;
            meleeFacing = heavyFace;
            meleePower = armorPower;
            ArmorEffect(!Knight ? draw ? 2.4f : 3.6f : draw ? 1.5f : 1.3f);
            if (draw && Knight) MeleeHit(-2.2f, 2.1f, .6f, 3.2f, HitType.Launch, 5f, sound: false);        // everyone he cut through
            else if (draw) MeleeHit(-.6f, 3.6f, .8f, 2.8f, HitType.Down, 9f, sound: false);
            else if (Knight) MeleeHit(-.1f, 2.2f, .5f, 1.8f, HitType.Down, 5f, sound: false);
            else MeleeHit(-.1f, StaffReach, .45f, 1.5f, HitType.Heavy, 8f, sound: false);
            GameFeel.Shake(draw ? .16f : .1f, .1f);
            CombatEvents.Attack(p, p, DamageSource.Melee);
        }
        internal const float StaffReach = 5f;

        /// Each of his K in the armour is heard as the armour's own weapon.
        internal void ArmorSwingSound(int stage) => GameAudio.Action(
            armor == "ape-rig" ? GameAudio.Cue.RigPunch : Knight ? GameAudio.Cue.KnightSlash : GameAudio.Cue.StaffSweep, p.X,
            stage switch { 0 => 1f, 1 => 1.04f, 2 => .9f, _ => .86f });

        // ------------------------------------------------------------------ the hero's own K in the armour
        /// What the armour changes of a K swing (PlayerController.MeleeStrikeFor): reach and power, never the timing.
        internal void ArmorStrike(ref MeleeStrike s)
        {
            if (!WornArmor) return;
            float reach = s.airborne ? Knight ? 1.9f : 2.2f : Knight ? 2.1f + .1f * s.stage : 2.6f + .15f * s.stage;
            s.reach = Mathf.Max(s.reach, reach);
            s.growth = 1f;
            s.damage = Mathf.RoundToInt(s.damage * armorPower);
            s.style = MeleeStyle.None;   // the sword and the staff draw their own arc, not a fist's wind
        }

        /// The arc of the sword, or the burst at the end of the level staff, `ahead` of him.
        void ArmorEffect(float ahead) => FumboEffect(armor, ahead, Knight ? .82f : 1.05f);
        /// The same for a K blow; the staff going up, over or down has none, its burst is a level one.
        internal void ArmorSwingEffect(in MeleeStrike s)
        {
            if (Knight || !s.airborne && s.stage is (0 or 2)) ArmorEffect(Knight ? .91f : 1.5f);
        }

        /// He is untouchable but must be seen clearly: the armour falling off him, the step back of J+L. No blinking then.
        internal bool SteadyPicture => TakingOff || heavy == "-draw";

        // ------------------------------------------------------------------ pictures
        LayeredClip ArmorClip(string take) => BuckFumboMotion.Clip(ArmorRole(armor) + take) ?? BuckFumboMotion.Clip(ArmorRole(armor) + "-strike");
        static readonly string[] ChainTakes = { "-strike", "-strike2", "-spin", "-slam" };

        bool WornPose(out LayeredClip clip, out int frame)
        {
            clip = LadderPose(ArmorRole(armor), out frame);
            if (clip) return true;   // over a move the ladder caught him in
            bool swing = p.State == PlayerState.Melee || p.InAirMelee;
            if (heavy != null || actionClip != null && !swing && p.State == PlayerState.Free && !p.InCatchStance)
            {
                bool own = actionClip.StartsWith(BuckFumboMotion.Prefix + ArmorRole(armor), System.StringComparison.Ordinal);
                clip = own ? FumboClip(actionClip) : ArmorClip("-guard");   // an instrument played in the armour
                frame = FumboFrame(clip, Time.time - actionStarted);
                return clip;
            }
            if (!swing) { clip = ArmorRestPose(out frame); return clip; }
            clip = ArmorClip(p.InAirMelee ? "-smash" : ChainTakes[Mathf.Clamp(p.ActiveMeleeStage, 0, 3)]);
            var under = p.View.clip;
            frame = 0;
            if (!clip || !under) return clip;
            // the blade is there on the frame the hero's own blow lands
            int lands = Mathf.Max(1, under.impactFrame), now = p.View.frame;
            frame = Along(clip, now < lands ? now / (float)lands : 1f + (now - lands) / (float)Mathf.Max(1, under.FrameCount - lands));
            return true;
        }

        /// Nothing to do but stand, brace, walk, run, be in the air, roll, or be hit.
        LayeredClip ArmorRestPose(out int frame)
        {
            string role = ArmorRole(armor);
            if (p.State == PlayerState.Air) rigAirAt = Time.time;
            bool hopping = p.BackHopAge >= 0f;
            bool landing = p.State == PlayerState.Free && !p.Moving && Time.time - rigAirAt < .13f && !hopped;
            hopped = hopping || hopped && p.State == PlayerState.Free && Time.time - rigAirAt < .13f;
            bool runs = p.Moving && p.StrideBlend >= .45f && BuckFumboMotion.Clip(role + "-run");
            string take = role + p.State switch
            {
                PlayerState.Hurt => "-hurt",
                PlayerState.Down => "-down",
                PlayerState.Air => hopping && BuckFumboMotion.Clip(role + "-hop") ? "-hop" : "-air",
                PlayerState.Dodge => "-dodge",
                _ when p.InCatchStance => "-guard",
                _ when landing => "-air",
                _ when runs => "-run",
                _ when p.Moving => "-walk",
                _ => "-idle"
            };
            if (take != armorRestTake)
            {
                if (!take.EndsWith("-run") || armorRestTake == null || !armorRestTake.EndsWith("-walk")) armorSteps = 0f;
                armorRestTake = take;
                armorRestStarted = Time.time;
            }
            var clip = BuckFumboMotion.Clip(take);
            frame = 0;
            if (!clip) return FumboClip(Knight ? "armor-knight" : "armor-king");
            int last = clip.FrameCount - 1;
            if (p.State == PlayerState.Down)
            {   // three frames falling, two lying, the rest getting up
                float age = p.KnockdownAge;
                frame = age < 1f ? (int)(age * 3f) : age < 2f ? age < 1.15f ? 3 : 4 : Mathf.Min(last, 5 + (int)((age - 2f) * (last - 4)));
            }
            else if (p.State == PlayerState.Dodge) frame = Mathf.Min(last, (int)(p.DodgeAge * clip.FrameCount));
            else if (hopping) frame = PlayerController.BackHopFrame(p.BackHopAge, clip.FrameCount);
            else if (p.State == PlayerState.Air || landing) frame = landing ? last : p.AirbornePose;
            else if (p.Moving && !p.InCatchStance)
            {   // the steps keep to the ground he covers, faster boots and all
                armorSteps += Time.deltaTime * p.NetWalkSpeed / (runs ? p.Def.runSpeed : p.Def.walkSpeed);
                frame = BuckFumboMotion.At(clip, armorSteps, true);
                ArmorSteps(clip, frame, runs);
            }
            else frame = BuckFumboMotion.At(clip, Time.time - armorRestStarted, p.State != PlayerState.Hurt && !p.InCatchStance);
            return clip;
        }
        LayeredClip stepClip;
        int stepFrame, stepSeen = -1;
        /// The feet of the picture that shows are the ones heard. Once a frame, whoever asks for the picture.
        void ArmorSteps(LayeredClip clip, int frame, bool runs)
        {
            if (stepSeen == Time.frameCount) return;
            bool on = stepSeen == Time.frameCount - 1 && stepClip == clip;
            stepSeen = Time.frameCount;
            if (on && Time.deltaTime > 0f) RunFootfalls.Worn(p, clip, stepFrame, frame, runs, InRig ? .8f : Knight ? .88f : 1f);
            stepClip = clip; stepFrame = frame;
        }

        bool hopped;   // the last time in the air was a back-hop, whose own last pictures are the landing

        /// A clip's frame for a time of 0–1 up to its blow and 1–2 after it.
        static int Along(LayeredClip clip, float age)
        {
            int contact = Mathf.Max(1, clip.impactFrame);
            return Mathf.Clamp(age < 1f ? (int)(contact * age) : contact + (int)((clip.FrameCount - contact) * (age - 1f)), 0, clip.FrameCount - 1);
        }

        /// His Ta and Tb moves (长按 K, K+L, the punches, the stances) in the armour: the move keeps its clock and its hits.
        bool WornMovePose(out LayeredClip clip, out int frame)
        {
            clip = null;
            frame = 0;
            if (!WornArmor || !MeleeActive || !meleeClip) return false;
            clip = ArmorClip(meleeMove switch {
                MeleeMove.Shoulder => "-ram", MeleeMove.Flip => "-flip", MeleeMove.Flare or MeleeMove.Circle => "-spin",
                MeleeMove.Hammer => "-smash", MeleeMove.SkyWindup or MeleeMove.SkyStrike => "-slam",
                MeleeMove.Inch when !FinalSegment => ChainTakes[meleeSegment % 2], _ => "-thrust" });
            if (!clip) return false;
            float end = MeleeFrameStart(meleeClip.FrameCount), lands = MeleeFrameStart(Mathf.Max(1, meleeClip.impactFrame));
            frame = meleeMove switch {
                MeleeMove.Flare or MeleeMove.Circle => Mathf.Min(clip.FrameCount - 1, (int)(clip.FrameCount * meleeClock / end)),
                MeleeMove.SkyWindup => Along(clip, .99f * Mathf.Clamp01(meleeClock / end)),
                _ => Along(clip, meleeClock < lands ? meleeClock / lands : 1f + (meleeClock - lands) / Mathf.Max(.01f, end - lands)) };
            return true;
        }

        /// The armour's picture of him now, for the afterimages of a roll (null out of the two armours).
        internal Sprite ArmorPicture() => WornArmor && WornPose(out var clip, out int frame) ? clip.body[frame] : null;

        // ------------------------------------------------------------------ the armour's own health
        /// The three, in the order of the skill row; ArmorKind is 1 + the place here (0: none on).
        internal static readonly string[] Armors = { "ape-knight", "cudgel-king", "ape-rig" };
        /// An armour's health, as a share of the hero's own full health.
        internal static readonly float[] ArmorShares = { .8f, .8f, 1f };

        float armorHp, armorMax;
        internal int ArmorHp => armor == null ? 0 : Mathf.CeilToInt(armorHp);
        internal int ArmorMax => armor == null ? 0 : Mathf.RoundToInt(armorMax);
        internal int ArmorKind => armor == null ? 0 : 1 + System.Array.IndexOf(Armors, armor);
        internal int ArmorsBroken { get; private set; }
        const float BreakGuard = 1f;   // untouchable this long when it falls off him, so one flurry does not take both

        float ArmorHealth(string id) => Mathf.Round(p.maxHp * ArmorShares[System.Array.IndexOf(Armors, id)]);

        /// The armour takes a blow in his stead, the last one whole. False without one on.
        internal bool ArmorTakes(int damage)
        {
            if (armor == null) return false;
            armorHp = Mathf.Max(0f, armorHp - damage);
            return true;
        }
        internal bool ArmorSpent => armor != null && armorHp <= 0f;

        /// Its health is gone: it falls off him and its cooldown starts.
        internal void BreakArmor()
        {
            if (armor == null) return;
            string id = armor;
            ArmorsBroken++;
            EndArmor();
            if (p.Kit is BuckKit kit) kit.BeginCooldownOf(id);
            p.GearInvulnerable(BreakGuard);
            GameFeel.Shake(.3f, .25f);
            GameAudio.Action(GameAudio.Cue.ShieldBreak, p.X);
            LeaveArmor(ArmorRole(id));
        }

        /// What was left in each armour he took off himself, as a share of its full health; 0: a whole one.
        readonly float[] shelved = new float[3];
        const float ShelfWait = 2f;

        /// The same move again (issue 438): he takes it off. What is left of it waits for him, so nothing is mended by it.
        internal bool TakeArmorOff(string id)
        {
            if (armor != id || armorHp <= 0f || armorMax <= 0f) return false;
            Shelve();
            GameAudio.Action(GameAudio.Cue.ArmorOn, p.X, .82f);
            LeaveArmor(ArmorRole(id));
            return true;
        }

        void Shelve()
        {
            string id = armor;
            shelved[System.Array.IndexOf(Armors, id)] = armorHp / armorMax;
            EndArmor();
            if (p.Kit is not BuckKit kit || kit.Made(id) is not { } skill) return;
            skill.Refund();
            skill.ReadyAt = Time.time + ShelfWait;
        }

        /// The armour as he gets it: whole, or with what was left in it.
        void TakeUp(string id)
        {
            if (armor != null && armorHp > 0f && armorMax > 0f) Shelve(); else EndArmor();
            int at = System.Array.IndexOf(Armors, id);
            float max = ArmorHealth(id) * p.GearFormScale, left = shelved[at] > 0f ? shelved[at] : 1f;
            shelved[at] = 0f;
            PutOn(id, max * left, max, SkillPower(FumboGuide(id)));
        }

        void PutOn(string id, float hp, float max, float power)
        {
            armor = id;
            armorHp = hp;
            armorMax = max;
            armorPower = power;
            backSwing = false;
            rigHurtAt = rigAirAt = float.NegativeInfinity;
            heavy = null;
            heavyAsked = float.NegativeInfinity;
            if (id != "ape-rig") return;
            regularBeforeRig = p.Ammo;
            p.ExchangeBuckMagazine(rigMagazine < 0 ? p.Def.ammo : rigMagazine);
            // The rig steadies him under hits; no dodge, slower, damage +20 %; bare fists on K under the rig's art.
            p.Stats.AddFlags(ActorFlag.SuperArmor | ActorFlag.NoDodge, armorStats);
            p.Stats.Add(RigMods, armorStats);
            // its level: every hit he lands in the rig (its shots and fists) × the skill's power
            if (armorPower != 1f) p.Stats.Add(StatMod.Mul(Stat.Damage, armorPower), armorStats);
            p.SetSkin(BuckKit.RigSkin);
            p.SetBrawler(true);
            nextRigShot = 0f;
            rigHits = p.HitsTaken;
        }

        // ------------------------------------------------------------------ from room to room
        // A room is a new scene with a new hero and new skills, so what he wears and what is still cooling down is kept here by
        // seat until the next one binds: else every door would mend the gap between two armours.
        sealed class Kept
        {
            public string armor;
            public float hp, max, power;   // max: his own full health is not his gear's yet when he comes into a room
            public int run, level;
            public float scale;
            public readonly float[] cooling = new float[3], shelved = new float[3];
        }
        static readonly Dictionary<int, Kept> kept = new();
        Kept restoring;   // cooldowns not given back yet: a skill is only made when it comes onto the row
        bool keptRead;

        /// In a run: the six chapters' mazes and the last fights after them (which are no maze), not the camp.
        bool InRun => p.Level && p.Level.CampaignMode && LanMenu.CampPractice == null && p.Level.Node.kind != NodeKind.Hub &&
            (CampaignState.Current.UsesMaze || CampaignState.Current.chapter > Campaign.Chapters.Length);

        void KeepArmor()
        {
            if (!InRun || p.Kit is not BuckKit kit) { if (!keptRead) { keptRead = true; ForgetArmor(); } return; }
            int run = CampaignState.Current.gearRun;
            if (!keptRead)
            {
                keptRead = true;
                if (kept.TryGetValue(p.LanSeat, out var was) && was.run == run)
                {
                    restoring = was;
                    was.shelved.CopyTo(shelved, 0);
                    if (was.armor != null && armor == null) PutOn(was.armor, was.hp, was.max, was.power);
                }
                kept.Remove(p.LanSeat);
            }
            for (int i = 0; restoring != null && i < Armors.Length; i++)
            {
                var skill = kit.Made(Armors[i]);
                if (skill == null) continue;
                if (restoring.armor == Armors[i])
                {
                    if (armor == Armors[i]) skill.Resume(p, restoring.level, restoring.scale);
                    restoring.armor = null;
                }
                if (restoring.cooling[i] > 0f) skill.ReadyAt = Mathf.Max(skill.ReadyAt, Time.time + restoring.cooling[i]);
                restoring.cooling[i] = 0f;
            }
            if (!kept.TryGetValue(p.LanSeat, out var now)) kept[p.LanSeat] = now = new Kept();
            now.run = run;
            now.armor = armor;
            now.hp = armorHp;
            now.max = armorMax;
            now.power = armorPower;
            shelved.CopyTo(now.shelved, 0);
            for (int i = 0; i < Armors.Length; i++)
            {
                var skill = kit.Made(Armors[i]);
                now.cooling[i] = skill != null ? skill.CooldownLeft : restoring?.cooling[i] ?? 0f;
                if (skill != null && armor == Armors[i]) (now.level, now.scale) = skill.CastAs;
            }
        }

        /// Coming down the ladder he takes no turn of his own (PlayerController.Update), so what he wears is put back on him
        /// here: else he hangs there bare, his armour's health gone from the HUD, until his feet are on the floor.
        void Update()
        {
            if (!keptRead && Active && p && p.IsAlive && SkyLift.Holding(p)) KeepArmor();
        }

        /// On the ladder in what he wears: hand over hand, a rung's height a pull, like his own climb (SkyLift). Null off it.
        LayeredClip LadderPose(string role, out int frame)
        {
            frame = 0;
            if (!SkyLift.Holding(p) || p.Body.height <= .05f || BuckFumboMotion.Clip(role + "-climb") is not { } climb) return null;
            rigAirAt = Time.time;
            armorRestTake = null;
            frame = (int)Mathf.Repeat(Mathf.FloorToInt(p.Body.height / 1.7f * 8f), climb.FrameCount);
            return climb;
        }

        void ForgetArmor() { if (p) kept.Remove(p.LanSeat); }
    }
}
