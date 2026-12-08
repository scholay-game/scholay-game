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

        internal void ShowRhinoPose(LayeredClip clip, int frame)
        {
            if (clip) Frame(clip, frame);
            showWeapon = false;
        }
    }

    /// Authoritative Rhino skill simulation. Runs inside the player's existing input and hit-stop clock.
    public sealed partial class RhinoStrikes : MonoBehaviour
    {
        enum Move { None, Trap, Magma, Roll, Dizzy, Rush, PushMountain, LiftSky, TenThousand,
            HornThrust, DemonHeadbutt, Lotus, SparkIai }
        const float ReleasePose = 5f / 9f;
        PlayerController player;
        Move move;
        float strikePower = 1f;
        LayeredClip clip;
        float elapsed, duration, nextBeat, throwPower;
        int beats;
        bool aiming, confirmed;
        Vector2 target;
        RhinoFieldFootprint reticle;
        RhinoEelFx rollWake;
        internal float AimProgress => aiming ? Mathf.Clamp01(elapsed / PlayerController.RangedFullChargeTime) : -1f;
        internal static bool Busy(PlayerController p) => RhinoGatling.Firing(p) || (p && p.rhinoStrikes && p.rhinoStrikes.move != Move.None);

        internal static bool Cast(PlayerController p, string id)
        {
            if (!p || !p.IsAlive || p.Def?.id != "rhino" || Busy(p)) return false;
            Move next = id switch
            {
                "rhino.ustadi.charge.a" => Move.Trap,
                "rhino.ustadi.charge.b" => Move.Magma, "rhino.tajriba.technique.a" => Move.Roll,
                "rhino.tajriba.technique.b" => Move.Rush, "rhino.tajriba.combo.a" => Move.PushMountain,
                "rhino.tajriba.combo.b" => Move.LiftSky, "rhino.tajriba.combo.ult" => Move.TenThousand,
                "rhino.tajriba.technique.core" => Move.HornThrust, "rhino.tajriba.technique.ult" => Move.DemonHeadbutt,
                "rhino.tajriba.combo.core" => Move.Lotus, "rhino.ustadi.rapid.core" => Move.SparkIai,
                _ => Move.None
            };
            if (next == Move.None || p.Body.height > .05f) return false;
            if (!p.rhinoStrikes) p.rhinoStrikes = p.gameObject.AddComponent<RhinoStrikes>();
            p.rhinoStrikes.segment = next == Move.TenThousand ? TenThousandSegment(p) : 0;
            var caught = p.TakeCatch(id, out float catchPower);
            return p.rhinoStrikes.StartMove(p, next, RunSkillTuning.Power(p.RunSkillLevel(id)) * catchPower, caught);
        }

        bool StartMove(PlayerController owner, Move next, float power, CatchResult catchResult = CatchResult.Plain)
        {
            var (art, seconds, onset) = next switch
            {
                Move.Trap => ("trap", .48f, .48f*ReleasePose),
                Move.Magma => ("magma", .59f, .59f*ReleasePose), Move.Roll => ("roll", 6f, .06f),
                Move.Rush => ("rush", 1.30f, .09f),
                Move.HornThrust or Move.SparkIai => ("", 0f, 0f),   // their own clips and clock (RhinoStrikes.M3.cs)
                Move.PushMountain or Move.LiftSky or Move.TenThousand => ("", 0f, 0f),   // 犀流 (RhinoStrikes.Xiliu.cs)
                Move.DemonHeadbutt => ("demon-headbutt", 1.03f, .25f),
                Move.Lotus => ("lotus", 1.22f, LotusContacts[0]),
                _ => ("", 0f, 0f)
            };
            bool xiliu = next is Move.PushMountain or Move.LiftSky or Move.TenThousand;
            var drawing = next == Move.HornThrust ? owner.assets.Clip(HornClip) : next == Move.SparkIai ? owner.assets.Clip(SparkIaiClip) :
                xiliu ? owner.assets.Clip(XiliuClip(next, segment)) : owner.assets.Clip("rhino-strike-" + art);
            if ((xiliu || next is Move.HornThrust or Move.SparkIai) && !drawing) return false;
            strikePower = power;
            player = owner;
            player.BeginRhinoAction();
            move = next;
            elapsed = 0f; beats = 0; confirmed = false;
            duration = seconds; nextBeat = onset;
            clip = drawing;
            if (next is Move.HornThrust or Move.SparkIai) StartM3(catchResult);
            if (xiliu) StartXiliu();
            if (next == Move.DemonHeadbutt) GameAudio.Action(GameAudio.Cue.Magic, player.X, .70f);
            aiming = next is Move.Trap or Move.Magma;
            if (next == Move.Roll)
            {
                player.Stats.AddFlags(ActorFlag.SuperArmor, this);
                rollWake = RhinoEelFx.StartRoll(player);
            }
            if (aiming)
            {
                target = new Vector2(Mathf.Clamp(player.X + 3f * player.Facing, player.minX, player.maxX), player.Depth);
                reticle = RhinoFieldFootprint.Create(null, next == Move.Magma);
                reticle.Place(target, player.Facing, player.minX, player.maxX, -1, .84f);
                player.Say("方向键选落点 · J 投掷，K 取消");
            }
            player.ShowRhinoPose(clip, 0);
            return true;
        }

        internal bool ConsumeFire(bool pressed)
        {
            if (move == Move.None) return false;
            if (aiming && pressed) confirmed = true;
            return true;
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
            if (aiming) { Aim(dt, direction, meleePressed); return true; }
            if (move == Move.Dizzy)
            {
                if (clip) player.ShowRhinoPose(clip, Mathf.Min(DizzyFrame(elapsed),clip.FrameCount-1));
                if (elapsed >= 2f) Finish(true);
                return true;
            }
            if (move == Move.Roll || move == Move.Rush)
            {
                if (Mathf.Abs(direction.x) > .1f) player.Face(direction.x);
                var heading = direction.sqrMagnitude > .04f ? direction.normalized : Vector2.right * player.Facing;
                float speed = move == Move.Roll ? 12f : Mathf.Repeat(elapsed,.245f) < .16f ? 7.5f : .6f;
                Shift(heading, speed * dt);
                if (rollWake) rollWake.FollowRoll(player, heading, elapsed);
            }
            if (move == Move.Lotus) AdvanceLotus();
            if (move is Move.HornThrust or Move.SparkIai) { TickM3(); return true; }

            while (nextBeat <= Mathf.Min(elapsed, duration)) Beat();
            ShowMotion();
            if (elapsed >= duration)
            {
                if (move == Move.Roll)
                {
                    player.Stats.RemoveSource(this);
                    StopRollWake();
                    move = Move.Dizzy; elapsed = 0f;
                    clip = player.assets.Clip(SkillCastPresentation.RhinoDizzyId,"rhino-schoolbag-hurt","rhino-hurt","rhino-schoolbag-knockdown");
                    player.ShowRhinoPose(clip, 0);
                    player.Say("翻滚结束 · 眩晕 2 秒");
                    FxClip.Play("stun-stars", player.Center + Vector3.up * .95f, player.Body.SortingOrder + 9, width: 1.1f,
                        loop: true, duration: 2f, fade: .25f, follow: player.transform, share: true);
                }
                else Finish(true);
            }
            return true;
        }

        static int DizzyFrame(float seconds)
        {
            if (seconds < .48f) return Mathf.Min(2,(int)(seconds/.16f));
            if (seconds < 1.55f)
            {
                // Shift the weight from hoof to hoof, returning through the middle pose.
                int beat=(int)((seconds-.48f)/.15f)%4;
                return beat==3 ? 4 : 3+beat;
            }
            return seconds < 1.82f ? 6 : 7;
        }

        internal void InterruptDizzy()
        {
            if (move == Move.Dizzy) Finish(false);
        }

        void Aim(float dt, Vector2 input, bool cancel)
        {
            if (cancel) { Finish(true); return; }
            if (reticle)
            {
                const float range = 12f;
                target.x = Mathf.Clamp(target.x + input.x * dt * 7f, Mathf.Max(player.minX,player.X-range), Mathf.Min(player.maxX,player.X+range));
                target.y = Mathf.Clamp(target.y + input.y * dt * 3f, DepthBody.MinDepth, DepthBody.MaxDepth);
                player.Face(target.x - player.X);
                reticle.Place(target, player.Facing, player.minX, player.maxX, -1, .84f);
            }
            if (clip) player.ShowRhinoPose(clip, Mathf.Min(2, clip.FrameCount-1));
            if (!confirmed) return;
            throwPower = Mathf.Lerp(1.35f,2f,Mathf.Clamp01(elapsed / PlayerController.RangedFullChargeTime));
            aiming = false; elapsed = 0f;
            RemoveReticle();
        }

        void Shift(Vector2 direction, float distance)
        {
            player.Body.x = Mathf.Clamp(player.X + direction.x * distance, player.minX, player.maxX);
            player.Body.depth = Mathf.Clamp(player.Depth + direction.y * distance * .68f, DepthBody.MinDepth, DepthBody.MaxDepth);
        }

        void ShowMotion()
        {
            if (!clip) return;
            if (ShowMartialMotion()) return;
            float progress = move switch
            {
                Move.Roll => Mathf.Repeat(elapsed / .29f, 1f),
                Move.Rush => Mathf.Repeat(elapsed / .245f, 1f),
                _ => elapsed / duration
            };
            player.ShowRhinoPose(clip, Mathf.Clamp((int)(progress*clip.FrameCount),0,clip.FrameCount-1));
        }

        void Beat()
        {
            int n = beats++;
            switch (move)
            {
                case Move.Trap: case Move.Magma:
                    RhinoField.Throw(player,target,move==Move.Magma,throwPower);
                    nextBeat += duration; break;
                case Move.Roll:
                    Impact(.15f, .85f, .49f, 13, HitType.Heavy, 1f, Element.None);
                    nextBeat += .28f; break;
                case Move.Rush:
                    Impact(.65f,1.05f,.54f,21,n==4 ? HitType.Launch : HitType.Light,1.8f,Element.None);
                    nextBeat += .245f; break;
                case Move.DemonHeadbutt:
                    RhinoHeadbuttPhantom.Release(player); nextBeat = float.PositiveInfinity; break;
                case Move.Lotus:
                    LotusBeat(n); nextBeat = n + 1 < LotusContacts.Length ? LotusContacts[n + 1] : float.PositiveInfinity; break;
                default: nextBeat = float.PositiveInfinity; break;
            }
        }

        void Impact(float ahead,float width,float depth,float raw,HitType type,float knock,Element element)
        {
            StatusDef status = element==Element.Fire ? StatusDef.Burn : element==Element.Shock ? StatusDef.Shock : null;
            Floor.HitArea(player,player.X+player.Facing*ahead,player.Depth,width,depth,(int)raw,(int)raw+3,type,knock,.4f,
                status,status==null ? 0 : 1,element);
            GameAudio.Action(type==HitType.Down ? GameAudio.Cue.GroundSlam : GameAudio.Cue.SwingHoof,player.X);
        }

        void RemoveReticle()
        {
            if (reticle) Destroy(reticle.gameObject);
            reticle = null;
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
                if (restoreFloor && move is Move.Lotus or Move.LiftSky) player.Body.height=0f;
            }
            RemoveReticle();
            move=Move.None; aiming=confirmed=false; clip=null;
        }

        internal void CancelAction() { if (move != Move.None) Finish(true); }

        void OnDisable() { Finish(true); }
    }
}

