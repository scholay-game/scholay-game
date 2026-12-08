using System;
using UnityEngine;

namespace ScholayGame
{
    public sealed partial class LanWorld
    {
        [Serializable] sealed class VehicleAimFrame
        {
            public int epoch,seat,tick;
            public bool aiming,bus;
            public Vector2 start,end;
        }
        [Serializable] sealed class VehicleBlastFrame
        {
            public int epoch;
            public Vector2 point;
            public float radius;
            public Color32 color;
            public int warning,ride;
            public float face;   // the way the car faced; 0 from an older host means right
        }
        readonly bool[] hadVehicleAim=new bool[4];
        readonly int[] vehicleAimTicks=new int[4];

        void PublishVehicleAim(PlayerController player,int tick)
        {
            int seat=player.LanSeat;
            bool active=player.TryGetComponent<RhinoMachines>(out var machine) && machine.AimingDetonation;
            if (!active && !hadVehicleAim[seat]) return;
            var f=new VehicleAimFrame {epoch=LanSession.RoomEpoch,seat=seat,tick=tick,aiming=active};
            if (active) {f.start=machine.VehiclePosition;f.end=machine.DetonationPoint;f.bus=machine.IsBus;}
            LanSession.Broadcast("world.vehicletarget",JsonUtility.ToJson(f),active!=hadVehicleAim[seat]);
            hadVehicleAim[seat]=active;
        }
        internal static void VehicleBlast(Vector2 point,float radius,Color color,int rideKind=-1,float face=1f)
        {
            if (HostWorld) LanSession.Broadcast("world.vehicleblast",JsonUtility.ToJson(new VehicleBlastFrame {
                epoch=LanSession.RoomEpoch,point=point,radius=radius,color=color,ride=rideKind+1,face=face }));
        }
        internal static void MachineWarning(Vector2 point,int seconds)
        {
            if(HostWorld)LanSession.Broadcast("world.vehicleblast",JsonUtility.ToJson(new VehicleBlastFrame{
                epoch=LanSession.RoomEpoch,point=point,warning=seconds}));
        }
        bool ReceiveVehicleVisual(string kind,string json)
        {
            if (kind=="world.vehicleblast")
            {
                var f=JsonUtility.FromJson<VehicleBlastFrame>(json);
                if (f.epoch==LanSession.RoomEpoch)
                {
                    if (f.warning>0) RhinoMachines.DrawExpiryWarning(f.point,f.warning);
                    else RhinoMachines.DrawExplosion(f.point,f.radius,f.color,f.ride-1,f.face<0f ? -1f : 1f);
                }
                return true;
            }
            if (kind!="world.vehicletarget") return false;
            var aim=JsonUtility.FromJson<VehicleAimFrame>(json);
            if (aim.epoch!=LanSession.RoomEpoch || !Valid(aim.seat) || aim.tick<=vehicleAimTicks[aim.seat]) return true;
            vehicleAimTicks[aim.seat]=aim.tick;
            if (aim.aiming) VehicleDetonationPreview.Show(aim.seat,aim.start,aim.end,RhinoMachines.BlastRadii(aim.bus?3:2),aim.bus);
            else VehicleDetonationPreview.Hide(aim.seat);
            return true;
        }
    }
}
