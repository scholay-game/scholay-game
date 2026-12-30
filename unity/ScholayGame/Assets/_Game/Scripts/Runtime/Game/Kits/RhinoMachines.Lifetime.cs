using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class RhinoMachines
    {
        internal const float MachineLifetime=30f;
        /// 主创 12-21: an active summon (蛙腿发动机, 发酵炮, 撞角披毛犀) leaves after SkillRules.SummonSeconds; its skill's cooldown starts then (Skill.Lasting, RhinoKit.MakeSkill).
        internal const float SummonLifetime=SkillRules.SummonSeconds;
        /// The 老爷车 is a platform for 5 s, then falls apart and blows up; it counts down its last 2 s.
        internal const float RoadsterLifetime=5f;
        const int WarningSeconds=3, RoadsterWarningSeconds=2;
        static readonly Color WarningColor=new Color32(255,131,75,255);
        bool evacuating;
        float evacuationEnds;
        internal int PartnerExplosions {get;private set;}

        /// 主创 12-21「长按 L 保持在车上，松开 L 就要跳车，车就要读秒后炸掉」: a 老爷车 brought by 空格+L holds him while L
        /// is held (the evade, PlayerController.AirEvade, at most its 3 s); when the evade ends he jumps out behind it, and
        /// the car counts down RoadsterFuse (flashing, one tick) and blows up for RoadsterFuseBlast (times its level).
        internal static float RoadsterFuse=1f;
        /// Older automated checks that ride the 老爷车 for its whole 5 s without holding L turn the fuse off (the evade
        /// check, LevelAutopilot.Evade, turns it back on for itself).
        internal static bool FuseOffForTests;
        internal const int RoadsterFuseBlast=150;
        bool roadsterOnEvade;
        float roadsterFuseAt=-1f, roadsterBlink;
        internal bool RoadsterFuseLit => roadsterFuseAt>=0f;

        /// false when the 老爷车's fuse is burning (it then owns the car until the blast).
        bool TickRoadsterFuse()
        {
            var v=vehicle;
            if(v==null || v.Kind!=0 || !roadsterOnEvade || FuseOffForTests && roadsterFuseAt<0f)return true;
            if(roadsterFuseAt<0f)
            {
                if(!driving || owner.Evading || Time.time-v.expiresAt+v.Lifetime<.15f)return true;
                roadsterFuseAt=Time.time+RoadsterFuse;roadsterBlink=0f;
                Dismount(true);
                DrawExpiryWarning(v.Position,1);LanWorld.MachineWarning(v.Position,1);
            }
            // 主创 12-21「读秒 1 秒车身闪烁越来越快」: from about 3 flashes a second to about 16 at the blast
            float left=Mathf.Clamp01((roadsterFuseAt-Time.time)/Mathf.Max(.01f,RoadsterFuse));
            roadsterBlink+=Time.deltaTime/Mathf.Lerp(.06f,.32f,left);
            if(v.Body)v.Body.color=Mathf.Repeat(roadsterBlink,1f)<.5f ? WarningColor : Color.white;
            if(Time.time<roadsterFuseAt)return false;
            if(passenger)EjectPassenger(true);
            Explode(v,2.2f,RoadsterFuseBlast,Chem);
            roadsterFuseAt=-1f;roadsterOnEvade=false;
            ClearVehicle();
            return false;
        }

        void TickLifetimes()
        {
            if(!TickRoadsterFuse())return;
            // 蛙腿发动机 blows itself up at the end of its time (TickFrog); 撞角披毛犀 finishes its charge first (TickWoolly);
            // 寄居蟹 and 发酵炮 jump out of the picture
            if (partner?.Critter != null && Time.time >= partner.expiresAt && !partner.Critter.Striking) DismissPartner();
            if(vehicle==null || !CheckExpiry(vehicle,vehicle.Body,true))return;
            if(vehicle.Kind==0){ EndRoadster(); return; }
            if(vehicle.Kind==Truck){ EndTruck(); return; }
            if(vehicle.Kind==Thopter) EndThopter(); else EndBus();
        }

        /// 老爷车 at 5 s: its rider jumps out behind it, it falls apart (RhinoRideArt.Break), then it blows up.
        void EndRoadster()
        {
            var v=vehicle;
            if(!v.Breaking)
            {
                v.Breaking=true;   // first, so its riders jump clear of the falling parts (Behind)
                if(driving) Dismount(true);
                if(passenger) EjectPassenger(true);
                evacuating=true;
                evacuationEnds=Time.time+Mathf.Max(v.BreakSeconds,hopsOff.Count>0 ? HopSeconds : 0f);
            }
            if(Time.time<evacuationEnds)return;
            Explode(v,2.2f,42,Chem);
            ClearVehicle();
        }

        bool CheckExpiry(Machine machine,SpriteRenderer body,bool ride)
        {
            float left=machine.expiresAt-Time.time;
            if(left>(machine.Ride && machine.Kind==0 ? RoadsterWarningSeconds : WarningSeconds))return false;
            int seconds=Mathf.CeilToInt(left);
            if(seconds>0 && seconds<machine.lastWarning)
            {
                machine.lastWarning=seconds;
                var point=machine.Position;
                DrawExpiryWarning(point,seconds);
                LanWorld.MachineWarning(point,seconds);
            }
            if(body)body.color=!machine.Breaking && Mathf.Repeat(Mathf.Max(0f,left),.32f)<.15f ? WarningColor : Color.white;
            return left<=0f;
        }

        internal static void DrawExpiryWarning(Vector2 at,int seconds)
        {
            Pulse(at,WarningColor,1.3f);
            GameAudio.Action(GameAudio.Cue.ChargeReady,at.x,1f+(WarningSeconds-seconds)*.15f);
        }
    }
}
