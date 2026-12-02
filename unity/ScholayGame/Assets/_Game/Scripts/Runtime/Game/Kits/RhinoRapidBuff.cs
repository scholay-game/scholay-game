using UnityEngine;

namespace ScholayGame
{
    internal sealed class RhinoRapidBuff : MonoBehaviour, ISkillSupply
    {
        internal const float CooldownSeconds = 8f;
        const float Duration = 15f;
        const float SpinTurnSeconds = .42f;
        // Source 7 faces the camera, 8 repeats the first pose. Keep a continuous silhouette between throws.
        static readonly int[] SpinPoses = { 0, 1, 2, 3, 4, 5, 6 };
        PlayerController owner;
        Skill skill;
        int stage, remaining, airUsed, initialFacing;
        float expires, nextThrow, lastThrow = float.NegativeInfinity;
        float spinTurns, nextLift;
        bool withdrawn, held;
        LayeredClip pose, spin, hoverClip;
        internal int Remaining => remaining;
        internal bool IsUsing(Skill action) => action!=null && skill!=null && skill.id==action.id && !withdrawn;
        internal RhinoEelFx.Clip FlightArt => stage == 1 ? RhinoEelFx.Spin : stage == 2 ? RhinoEelFx.Dive : RhinoEelFx.Hand;
        internal int AirUsed => airUsed;
        internal int Capacity => stage==0 ? 30 : 20;
        internal float AmmoFraction => (float)remaining/Capacity;
        internal string CountLabel => $"剩 {remaining} 发";
        internal bool Expiring => expires-Time.time<=3f;
        public bool SupplyActive => skill != null && !withdrawn;
        public int SupplyRemaining => remaining;
        public int SupplyCapacity => Capacity;
        public bool SupplyExpiring => Expiring;
        public string SupplyLabel => CountLabel;
        internal bool CanReplaceWith(Skill action) => action!=null && skill?.id!=action.id &&
            action.id is "rhino.ustadi.rapid.core" or "rhino.ustadi.rapid.a" or "rhino.ustadi.rapid.b";
        internal bool HoldAltitude => skill != null && !withdrawn && held && stage == 2 && airUsed < 10
            && owner.State == PlayerState.Air && owner.Body.height >= .82f;

        internal static bool Active(PlayerController player) =>
            player && player.rhinoRapid && player.rhinoRapid.skill != null && !player.rhinoRapid.withdrawn;

        internal static bool Cast(PlayerController player, int stage, Skill skill)
        {
            if (!player || !player.IsAlive || player.Kit is not RhinoKit kit || !player.gameObject.activeInHierarchy ||
                skill == null || stage < 0 || stage > 2 || kit.Storm || RhinoStrikes.Busy(player)) return false;
            if (skill.CooldownLeft > 0f) return false;
            RhinoGatling.Withdraw(player);   // the rotary gun is the same route's supply: a new throw replaces it
            if (!player.rhinoRapid) player.rhinoRapid = player.gameObject.AddComponent<RhinoRapidBuff>();
            var buff = player.rhinoRapid;
            buff.TickWindow();
            if (skill.CooldownLeft>0f || buff.skill!=null && !buff.CanReplaceWith(skill)) return false;
            if (buff.skill!=null) buff.End(Time.time);
            player.PrepareRapid();
            buff.owner = player;
            buff.skill = skill;
            buff.stage = stage;
            buff.remaining = stage == 0 ? 30 : 20;
            buff.airUsed = 0;
            buff.initialFacing = player.Facing < 0f ? -1 : 1;
            buff.held = player.RapidFireHeld;
            buff.nextLift = Time.time + PlayerController.RangedHoldThreshold;
            buff.withdrawn = false;
            buff.expires = Time.time + Duration;
            buff.nextThrow = Time.time;
            buff.lastThrow = float.NegativeInfinity;
            buff.spinTurns = 0f;
            buff.pose = null;
            if (stage == 1) buff.spin = player.assets.Clip("rhino-strike-spin");
            if (stage == 2) buff.hoverClip = player.assets.Clip("rhino-strike-hover");
            player.Say(stage == 2 ? "长按 J 自动起跳连投 · 每次升空最多 10 发" : "按住 J 连投，松开暂停");
            return true;
        }

        // Expiry uses scaled game time, including time spent off the field. A later re-entry cannot restart the old supply.
        internal static void Withdraw(PlayerController player)
        {
            if (!player || !player.rhinoRapid || player.rhinoRapid.skill == null) return;
            var buff=player.rhinoRapid;
            buff.held=false;
            buff.withdrawn=true;
            buff.pose=null;
            player.CancelRangedInput();
        }

        internal void TickWindow()
        {
            if (skill == null) return;
            if (Time.time >= expires) { End(expires); return; }
            if (withdrawn) return;
            if (!owner || !owner.IsAlive || owner.Kit is not RhinoKit) { Withdraw(owner); return; }
            if (owner.State is PlayerState.Hurt or PlayerState.Down) { held=false; pose=null; }
        }

        internal bool FireEdge(bool pressed)
        {
            if (skill == null || withdrawn) return false;
            bool nextHeld = pressed && owner.IsAlive && owner.State is not (PlayerState.Hurt or PlayerState.Down);
            if (nextHeld && !held) nextLift = Time.time + PlayerController.RangedHoldThreshold;
            held = nextHeld;
            return true;
        }

        internal void AfterMotion()
        {
            if (skill == null || withdrawn || !owner.IsAlive) return;
            bool airborne = owner.State == PlayerState.Air;
            if (!airborne && owner.Body.height <= .02f && airUsed > 0)
            {
                airUsed=0;
                nextLift=Mathf.Max(nextLift,Time.time+.1f);
            }
            if (owner.State != PlayerState.Free && !airborne) return;
            if (stage == 2 && held && !airborne && Time.time >= nextLift && owner.Jump()) return;
            float cadence = stage == 0 ? .13f : stage == 1 ? .16f : .145f;
            if (stage == 1 && held)
                spinTurns = Mathf.Repeat(spinTurns + Time.deltaTime / SpinTurnSeconds, 1f);
            if (held && (stage != 2 || (HoldAltitude && !owner.RapidBackHopping)) && Time.time >= nextThrow)
            {
                int n=(stage == 0 ? 30 : 20) - remaining;
                float angle=stage == 1 ? (spinTurns - 1f / SpinPoses.Length) * (2f * Mathf.PI) : 0f;
                float horizontal=stage == 1 ? Mathf.Cos(angle) * initialFacing : owner.Facing;
                float lane=stage == 1 ? Mathf.Sin(angle) * .75f : 0f;
                pose=stage == 1 ? spin : stage == 2 ? hoverClip : owner.RapidHandClip(airborne,(n & 1) != 0);
                int release=ReleaseFrame(pose,n);
                owner.RapidThrow(pose,release,horizontal,lane,stage == 2,(n & 1) != 0);
                remaining--;
                if (stage == 2) airUsed++;
                nextThrow = Time.time + cadence;
                lastThrow = Time.time;
                if (remaining == 0) { End(Time.time); return; }
            }
            float since=Time.time-lastThrow;
            if (pose && since < cadence)
            {
                int n=(stage == 0 ? 30 : 20)-remaining-1;
                int release=ReleaseFrame(pose,n);
                int frame=stage == 1 ? release :
                    Mathf.Min(pose.FrameCount-1,release + Mathf.FloorToInt(since / cadence * 2f));
                owner.ShowRhinoPose(pose,frame);
            }
        }

        int ReleaseFrame(LayeredClip clip,int n)
        {
            if (!clip || clip.FrameCount == 0) return 0;
            if (stage == 1) return Mathf.Min(clip.FrameCount - 1, SpinPoses[(int)(spinTurns * SpinPoses.Length)]);
            if (stage == 2) return 3 + (n & 1);
            return clip.projectileReleaseFrame >= 0 ? clip.projectileReleaseFrame : clip.FrameCount / 2;
        }

        void End(float when)
        {
            skill.BeginCooldown(when);
            skill=null; held=false; withdrawn=false; remaining=airUsed=0; pose=null;
            if (owner) owner.CancelRangedInput();
        }
    }

    public partial class PlayerController
    {
        internal RhinoRapidBuff rhinoRapid;
        internal bool RapidFireHeld => FireButtonHeld;
        internal bool RapidBackHopping => backHopping;
        internal LayeredClip RapidHandClip(bool airborne,bool far) =>
            airborne ? (far && farJumpThrow ? farJumpThrow : c.airShot) : (far && farStandThrow ? farStandThrow : c.shoot);

        internal void PrepareRapid()
        {
            CancelRangedInput();
            if (State != PlayerState.Air) BeginRhinoAction();
        }

        internal void RapidThrow(LayeredClip pose,int frame,float horizontal,float lane,bool down,bool far)
        {
            if (pose) ShowRhinoPose(pose,frame);
            ShowNow(0f);
            float fore=Mathf.Abs(horizontal) < .05f ? 0f : Mathf.Sign(horizontal);
            var muzzle=view.MuzzleWorld() ?? body.GroundPoint + new Vector3(fore * (far ? .89f : .66f),body.height + (far ? 1.14f : .96f));
            var chamber=Forms.Current;
            var shot = Shot.Spawn(Def,muzzle.x,body.depth,Mathf.Max(.12f,muzzle.y-body.GroundPoint.y),horizontal,lane * Def.range,
                down,DepthTolerance,owner:this,source:DamageSource.Skill,element:chamber?.bulletElement ?? Element.None,
                status:chamber?.bulletStatus,statusStacks:chamber?.bulletStacks ?? 0);
            shot.UseEelCell(rhinoRapid.FlightArt);
            RhinoEelFx.Flash(shot, body.SortingOrder + 8, false);
            LastRangedPower=1f;
            LastShotAirborne=State==PlayerState.Air;
            if (LastShotAirborne) { LastAirMuzzle=muzzle; LastAirShotAngle=facing>0f ? (down ? -AirShotAngle : 0f) : (down ? 180f+AirShotAngle : 180f); }
            else { LastGroundMuzzle=muzzle; LastGroundFacing=fore; }
            ShotsFired++;
            GameAudio.EelRelease(false, muzzle.x, ShotsFired);
            CombatEvents.Attack(this,this,DamageSource.Skill);
        }
    }
}
