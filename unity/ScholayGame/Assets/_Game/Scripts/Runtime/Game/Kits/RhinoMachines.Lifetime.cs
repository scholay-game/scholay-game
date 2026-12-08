using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class RhinoMachines
    {
        internal const float MachineLifetime=30f;
        /// The 老爷车 is a platform for 5 s, then falls apart and blows up; it counts down its last 2 s.
        internal const float RoadsterLifetime=5f;
        const int WarningSeconds=3, RoadsterWarningSeconds=2;
        const float ExitTime=.22f;
        static readonly Color WarningColor=new Color32(255,131,75,255);
        bool evacuating;
        float evacuationEnds;
        internal int PartnerExplosions {get;private set;}

        void TickLifetimes()
        {
            if (partner!=null && CheckExpiry(partner,mechanicalDriver && driver ? driver : partner.Body,false))
            {
                var at=mechanicalDriver && vehicle!=null ? vehicle.Position : partner.Position;
                mechanicalDriver=false;
                if(driver)driver.color=Color.white;
                partner.Dispose();partner=null;
                PartnerExplosions++;
                DrawExplosion(at,2.2f,Chem);LanWorld.VehicleBlast(at,2.2f,Chem);
                Strike(at,2.2f,1.1f,42,HitType.Down,Element.Life,true,true);
            }
            if(vehicle==null || !CheckExpiry(vehicle,vehicle.Body,true))return;
            if(vehicle.Kind==0){ EndRoadster(); return; }
            if(!evacuating && (driving || passenger))
            {
                var driverWas=driving ? owner : null;
                var rider=passenger;
                CancelDetonationAim();busSeeking=false;
                Dismount();EjectPassenger();mechanicalDriver=false;
                ClearBlastZone(driverWas,-vehicle.Face);
                ClearBlastZone(rider,vehicle.Face);
                evacuating=true;evacuationEnds=Time.time+ExitTime;
                return;
            }
            if(evacuating && Time.time<evacuationEnds)return;
            var v=vehicle;float radius=v.Kind==3?3f:v.Kind==2?2.6f:2.2f;
            Explode(v,radius,v.Kind==3?65:v.Kind==2?58:42,v.Kind==3?Bus:Chem);
            ClearVehicle();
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

        void ClearBlastZone(PlayerController actor,float side)
        {
            if(!actor)return;
            float gap=Mathf.Max(vehicle.Width*.5f,BlastRadii(vehicle.Kind).x)+.55f;
            var safe=Beside(vehicle.Position,side*gap);
            actor.Body.x=safe.x;actor.Body.depth=safe.y;actor.Body.seatLift=0f;actor.Body.Sync();
            RhinoSeatRider.Set(actor,this,false);
        }

        bool CheckExpiry(Machine machine,SpriteRenderer body,bool ride)
        {
            float left=machine.expiresAt-Time.time;
            if(left>(machine.Ride && machine.Kind==0 ? RoadsterWarningSeconds : WarningSeconds))return false;
            int seconds=Mathf.CeilToInt(left);
            if(seconds>0 && seconds<machine.lastWarning)
            {
                machine.lastWarning=seconds;
                var point=machine==partner && mechanicalDriver && vehicle!=null?vehicle.Position:machine.Position;
                DrawExpiryWarning(point,seconds);
                LanWorld.MachineWarning(point,seconds);
                if(seconds==WarningSeconds)owner.Say((ride?"载具":"机关")+"将在 3 秒后自毁");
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
