using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    internal sealed partial class RhinoMachines
    {
        internal const int MouseControl=10, PadControl=11, FireControl=12, MeleeControl=13;
        bool aimingDetonation;
        int detonationControl;
        Vector2 detonationPoint;
        internal bool AimingDetonation => aimingDetonation;
        internal Vector2 DetonationPoint => detonationPoint;
        internal bool IsBus => vehicle!=null && vehicle.Kind==3;
        internal static Vector2 BlastRadii(int kind) => new(kind==3 ? 3f : 2.6f,1.1f);
        internal static bool ExplosiveId(string id) => id is "rhino.fumbo.ride.b" or "rhino.fumbo.ride.ult";

        internal static bool CanAimDetonation(PlayerController player,string guideId) =>
            ExplosiveId(guideId) && player && player.TryGetComponent<RhinoMachines>(out var machines) &&
            machines.VehicleId==guideId && machines.ownerExited && !machines.driving && !machines.aimingDetonation && !machines.busSeeking && !machines.evacuating &&
            player.IsAlive && player.State==PlayerState.Free && player.CastingSkill==null &&
            (!player.TryGetComponent<RhinoSeatRider>(out var rider) || !rider.HiddenByOther(machines));

        internal static bool HandleDetonationPress(PlayerController player,string id,int control)
        {
            if (!ExplosiveId(id) || !player.TryGetComponent<RhinoMachines>(out var kit) || kit.VehicleId!=id) return false;
            if (kit.aimingDetonation || kit.busSeeking || kit.evacuating) return true;
            if (!CanAimDetonation(player,id))
            {
                player.Say(kit.driving ? "按 E 下车后可选落点" : "先按 E 上车，再下车选择落点");
                return true;
            }
            if (player.CastingSkill!=null || player.State!=PlayerState.Free || !player.HoldsVehicleControl(control)) return true;
            kit.aimingDetonation=true;
            kit.detonationControl=control;
            Vector2 at=kit.vehicle.Position;
            var enemy=Closest(at,16f);
            kit.detonationPoint=enemy ? At(enemy) : kit.Offset(at,3.5f*kit.vehicle.Face,0f);
            kit.ShowDetonation();
            return true;
        }

        internal void CancelDetonationAim()
        {
            if (!aimingDetonation) return;
            aimingDetonation=false;
            VehicleDetonationPreview.Hide(owner.LanSeat);
        }

        void ShowDetonation() => VehicleDetonationPreview.Show(owner.LanSeat,vehicle.Position,detonationPoint,BlastRadii(vehicle.Kind),IsBus);

        internal bool AimDetonation(Vector2 movement,float dt,bool cancel)
        {
            if (!aimingDetonation) return false;
            if (cancel || !owner.IsAlive || vehicle==null || driving || owner.State!=PlayerState.Free || owner.CastingSkill!=null)
            { CancelDetonationAim(); return false; }
            if (detonationControl==MouseControl && owner.VehiclePointer(out var pointer))
                detonationPoint=Offset(pointer,0f,0f);
            else detonationPoint=Offset(detonationPoint,movement.x*9f*dt,movement.y*3.5f*dt);
            if (!owner.HoldsVehicleControl(detonationControl))
            {
                CancelDetonationAim();
                EjectPassenger();
                busSeeking=true;
            }
            else ShowDetonation();
            return true;
        }
    }

    public partial class PlayerController
    {
        internal int NetworkSkillHolds;
        internal Vector2? NetworkVehiclePointer;
        internal static int PhysicalSkillHolds()
        {
            var keyboard=Keyboard.current; var pad=Gamepad.current; int mask=0;
            if (keyboard!=null) for (int i=0;i<SlotKeys.Length;i++) if (keyboard[SlotKeys[i]].isPressed) mask|=1<<i;
            if (Mouse.current?.leftButton.isPressed==true) mask|=1<<RhinoMachines.MouseControl;
            if (pad?.rightShoulder.isPressed==true) mask|=1<<RhinoMachines.PadControl;
            if (keyboard?.jKey.isPressed==true || pad?.buttonWest.isPressed==true || pad?.rightTrigger.isPressed==true) mask|=1<<RhinoMachines.FireControl;
            if (keyboard?.kKey.isPressed==true || pad?.buttonNorth.isPressed==true) mask|=1<<RhinoMachines.MeleeControl;
            return mask;
        }
        internal bool HoldsVehicleControl(int control) => (((LanSeat>=0 && LanSession.InGame ? NetworkSkillHolds : PhysicalSkillHolds()) >> control)&1)!=0;
        int VehicleControl(int slot,string command)
        {
            if (!string.IsNullOrEmpty(command)) return command.EndsWith("J") ? RhinoMachines.FireControl : RhinoMachines.MeleeControl;
            if (slot>=0 && HoldsVehicleControl(slot%10)) return slot%10;
            if (HoldsVehicleControl(RhinoMachines.MouseControl)) return RhinoMachines.MouseControl;
            return RhinoMachines.PadControl;
        }
        internal static bool WorldVehiclePointer(out Vector2 target)
        {
            target=default;
            var camera=Camera.main; var mouse=Mouse.current;
            if (!camera || mouse==null) return false;
            var screen=mouse.position.ReadValue();
            if (!camera.pixelRect.Contains(screen)) return false;
            var world=camera.ScreenToWorldPoint(new Vector3(screen.x,screen.y,-camera.transform.position.z));
            target=new Vector2(world.x,(world.y-DepthBody.FloorY)/DepthBody.DepthToScreen);
            return target.y>=DepthBody.MinDepth-1f && target.y<=DepthBody.MaxDepth+1f;
        }
        internal bool VehiclePointer(out Vector2 target)
        {
            if (LanSeat<0 || !LanSession.InGame) return WorldVehiclePointer(out target);
            target=NetworkVehiclePointer.GetValueOrDefault();
            return NetworkVehiclePointer.HasValue;
        }
    }
}
