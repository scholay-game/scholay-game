using UnityEngine;

namespace ScholayGame
{
    public partial class PlayerController
    {
        internal RhinoStrikes rhinoStrikes;
        internal void BeginRhinoAction()
        {
            CancelRangedInput();
            State = PlayerState.Free;
            seqIndex = -1;
            vz = 0f;
            Armed = false;
        }

        /// A skill's own body motion over the usual animation, the weapon as the clip draws it (FireSupply's per-shot art).
        internal void ShowSkillPose(LayeredClip clip, int frame)
        {
            if (clip) Frame(clip, frame);
        }

        internal void ShowRhinoPose(LayeredClip clip, int frame)
        {
            if (clip) Frame(clip, frame);
            showWeapon = false;
        }
    }

    /// Authoritative Rhino skill simulation. Runs inside the player's existing input and hit-stop clock.
    public sealed partial class RhinoStrikes : MonoBehaviour
    {
        enum Move { None, Trap, Magma, Roll, Rush, PushMountain, LiftSky, TenThousand,
            HornThrust, DemonHeadbutt, Lotus, SparkIai, Storm }
        const float ReleasePose = 5f / 9f;
        PlayerController player;
        Move move;
        float strikePower = 1f;
        LayeredClip clip;
        float elapsed, duration, nextBeat;
        int beats;
        RhinoEelFx rollWake;
        /// 12-21: Ub no longer aims (no landing point to pick), so this is always -1. PlayerController.RangedChargeProgress
        /// still reads it; it can go with that line.
        internal float AimProgress => -1f;
        internal static bool Busy(PlayerController p) => p && p.rhinoStrikes && p.rhinoStrikes.move != Move.None;
        /// Ub (乌斯塔 II): winding up 磁暴陷阱, 岩浆反射仪 or 高速风暴 (`id`); its skill's cooldown waits (RhinoKit.MakeSkill).
        internal static bool WindingUp(PlayerController p, string id) =>
            p && p.rhinoStrikes && p.rhinoStrikes.move != Move.None && p.rhinoStrikes.move == MoveOf(id);
        /// 犀牛翻滚 from the curl to the slam; its skill's cooldown waits (RhinoKit.MakeSkill).
        internal static bool Rolling(PlayerController p) => p && p.rhinoStrikes && p.rhinoStrikes.move == Move.Roll;

        internal static bool Cast(PlayerController p, string id)
        {
            if (!p || !p.IsAlive || p.Def?.id != "rhino" || Busy(p)) return false;
            Move next = MoveOf(id);
            if (next == Move.None || p.Body.height > .05f) return false;
            if (!p.rhinoStrikes) p.rhinoStrikes = p.gameObject.AddComponent<RhinoStrikes>();
            p.rhinoStrikes.segment = next == Move.TenThousand ? TenThousandSegment(p) : 0;
            p.rhinoStrikes.xiliuId = id;
            p.rhinoStrikes.xiliuRound = ComboStance.RoundOf(p);
            var caught = p.TakeCatch(id, out float catchPower);
            return p.rhinoStrikes.StartMove(p, next, RunSkillTuning.Power(p, id) * catchPower, caught);
        }

        static Move MoveOf(string id) => id switch
        {
            RhinoField.TrapId => Move.Trap, RhinoField.MagmaId => Move.Magma, RhinoStorm.SkillId => Move.Storm,
            "rhino.tajriba.technique.a" => Move.Roll,
            "rhino.tajriba.technique.b" => Move.Rush, "rhino.tajriba.combo.a" => Move.PushMountain,
            "rhino.tajriba.combo.b" => Move.LiftSky, "rhino.tajriba.combo.ult" => Move.TenThousand,
            "rhino.tajriba.technique.core" => Move.HornThrust, "rhino.tajriba.technique.ult" => Move.DemonHeadbutt,
            "rhino.tajriba.combo.core" => Move.Lotus, "rhino.ustadi.rapid.core" => Move.SparkIai,
            _ => Move.None
        };

        // Ub's wind-ups (主创 12-21: short, about 0.5 s, then one big hit; no aiming, no charging, no holding): the trap and
        // the reflector play their 9-frame throw over UbPlantSeconds and go down at frame 5 (ReleasePose); 高速风暴 spins
        // round once (rhino-strike-spin, 7 frames) and the storm starts on its last frame.
        internal const float UbPlantSeconds = .9f, UbSpinSeconds = .5f;

        bool StartMove(PlayerController owner, Move next, float power, CatchResult catchResult = CatchResult.Plain)
        {
            var (art, seconds, onset) = next switch
            {
                Move.Trap => ("trap", UbPlantSeconds, UbPlantSeconds*ReleasePose),
                Move.Magma => ("magma", UbPlantSeconds, UbPlantSeconds*ReleasePose),
                Move.Storm => ("spin", UbSpinSeconds, UbSpinSeconds*6f/7f),
                Move.Roll or Move.Rush => (next == Move.Roll ? "roll" : "rush", 0f, float.PositiveInfinity),   // RhinoStrikes.Ta.cs
                Move.HornThrust or Move.SparkIai => ("", 0f, 0f),   // their own clips and clock (RhinoStrikes.M3.cs)
                Move.PushMountain or Move.LiftSky or Move.TenThousand => ("", 0f, 0f),   // 犀流 (RhinoStrikes.Xiliu.cs)
                Move.DemonHeadbutt => ("demon-headbutt", 1.03f, .25f),
                Move.Lotus => ("lotus", 1.22f, LotusContacts[0]),
                _ => ("", 0f, 0f)
            };
            bool xiliu = next is Move.PushMountain or Move.LiftSky or Move.TenThousand;
            var drawing = next == Move.HornThrust ? owner.assets.Clip(HornClip) : next == Move.SparkIai ? owner.assets.Clip(SparkIaiClip) :
                xiliu ? owner.assets.Clip(XiliuClip(next, segment)) : next == Move.Lotus ? owner.assets.Clip(LotusClip) : owner.assets.Clip("rhino-strike-" + art);
            if ((xiliu || next is Move.HornThrust or Move.SparkIai) && !drawing) return false;
            strikePower = power;
            player = owner;
            player.BeginRhinoAction();
            move = next;
            elapsed = 0f; beats = 0;
            duration = seconds; nextBeat = onset;
            clip = next == Move.Storm && owner.assets.Clip("rhino-storm-turn") is LayeredClip turn ? turn : drawing;
            if (next is Move.HornThrust or Move.SparkIai) StartM3(catchResult);
            if (xiliu) StartXiliu();
            if (next == Move.DemonHeadbutt) GameAudio.Action(GameAudio.Cue.Magic, player.X, .70f);
            if (next is Move.Roll or Move.Rush) StartTa();
            if (next == Move.Lotus) { stepDone = 0f; lotusOff = false; straightens = null; }
            if (next == Move.Storm) GameAudio.Action(GameAudio.Cue.SwingStaff, player.X, .74f);
            player.ShowRhinoPose(xiliu && xiliuShown ? xiliuShown : clip, 0);
            return true;
        }

        internal bool ConsumeFire(bool pressed)
        {
            return move != Move.None;   // J does nothing while a move plays
        }

        internal bool Tick(float dt, Vector2 direction, bool meleePressed)
        {
            if (move == Move.None) return false;
            if (!player.IsAlive || player.Def.id != "rhino")
            {
                Finish(false);
                return false;
            }
            elapsed += dt;
            if (player.State is PlayerState.Down or PlayerState.Hurt)
            {
                Finish(false);
                return false;
            }
            if (move is Move.PushMountain or Move.LiftSky or Move.TenThousand) { TickXiliu(); return true; }
            if (move == Move.Roll) { TickRoll(dt); return true; }
            if (move == Move.Rush) { TickRush(dt, direction); return true; }
            if (move == Move.Lotus) AdvanceLotus();
            if (move is Move.HornThrust or Move.SparkIai) { TickM3(); return true; }

            while (nextBeat <= Mathf.Min(elapsed, duration)) Beat();
            ShowMotion();
            if (elapsed < duration) return true;
            if (move == Move.Lotus) StraightenUp(LotusClip);
            Finish(true);
            return true;
        }

        /// 12-21: 犀牛翻滚 no longer ends in a self-stun, so there is nothing to interrupt. PlayerController.TakeHit still
        /// calls this; the call and this method can go together.

        void Shift(Vector2 direction, float distance)
        {
            player.Body.x = Mathf.Clamp(player.X + direction.x * distance, player.minX, player.maxX);
            player.Body.depth = Mathf.Clamp(player.Depth + direction.y * distance * .68f, DepthBody.MinDepth, DepthBody.MaxDepth);
        }

        void ShowMotion()
        {
            if (!clip) return;
            if (ShowMartialMotion()) return;
            float progress = elapsed / duration;
            player.ShowRhinoPose(clip, Mathf.Clamp((int)(progress*clip.FrameCount),0,clip.FrameCount-1));
        }

        void Beat()
        {
            int n = beats++;
            switch (move)
            {
                case Move.Trap: case Move.Magma:
                    RhinoField.Plant(player,move==Move.Magma,strikePower);
                    nextBeat = float.PositiveInfinity; break;
                case Move.Storm:
                    if (player.Kit is RhinoKit kit) kit.CallStorm(strikePower);
                    nextBeat = float.PositiveInfinity; break;
                case Move.DemonHeadbutt:
                    RhinoHeadbuttPhantom.Release(player,strikePower); nextBeat = float.PositiveInfinity; break;
                case Move.Lotus:
                    LotusBeat(n); nextBeat = n + 1 < LotusContacts.Length ? LotusContacts[n + 1] : float.PositiveInfinity; break;
                default: nextBeat = float.PositiveInfinity; break;
            }
        }

        void Impact(float ahead,float width,float depth,float raw,HitType type,float knock,Element element)
        {
            StatusDef status = element==Element.Fire ? StatusDef.Burn : element==Element.Shock ? StatusDef.Shock : null;
            // 12-21: times the move's level power (strikePower), like the other strikes
            int low=Mathf.RoundToInt(raw*strikePower), high=Mathf.RoundToInt((raw+3f)*strikePower);
            Floor.HitArea(player,player.X+player.Facing*ahead,player.Depth,width,depth,low,high,type,knock,.4f,
                status,status==null ? 0 : 1,element,move:xiliuId);
            GameAudio.Action(type==HitType.Down ? GameAudio.Cue.GroundSlam : GameAudio.Cue.SwingHoof,player.X);
        }

        void StopRollWake()
        {
            if (rollWake) rollWake.StopRoll();
            rollWake = null;
        }

        void Finish(bool restoreFloor)
        {
            StopRollWake();
            EndM3(restoreFloor);
            if (player)
            {
                player.Stats.RemoveSource(this);
                if (restoreFloor && move is Move.Lotus or Move.LiftSky or Move.Roll) player.Body.height=0f;
            }
            move=Move.None; clip=null; xiliuShown=null;
        }

        internal void CancelAction() { if (move != Move.None) Finish(true); }

        void OnDisable() { Finish(true); }
    }
}

