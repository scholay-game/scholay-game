using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    internal sealed partial class RhinoMachines
    {
        internal const int MouseControl=10, PadControl=11, FireControl=12, MeleeControl=13, JumpControl=14;
        bool aimingDetonation;
        int detonationControl;
        Vector2 detonationPoint;
        internal bool AimingDetonation => aimingDetonation;
        internal Vector2 DetonationPoint => detonationPoint;
        internal bool IsBus => vehicle!=null && vehicle.Kind==3;
        internal static Vector2 BlastRadii(int kind) => new(kind==BusKind ? 5.2f : 2.6f,1.1f);
        internal static bool ExplosiveId(string id) => id is "rhino.fumbo.ride.ult";

        internal static bool CanAimDetonation(PlayerController player,string guideId) =>
            ExplosiveId(guideId) && player && player.TryGetComponent<RhinoMachines>(out var machines) &&
            machines.VehicleId==guideId && machines.ownerExited && !machines.driving && machines.OnDeck(player)==null && machines.busDrop<=0f && !machines.aimingDetonation && !machines.busSeeking && !machines.evacuating &&
            player.IsAlive && player.State==PlayerState.Free && player.CastingSkill==null &&
            (!player.TryGetComponent<RhinoSeatRider>(out var rider) || !rider.HiddenByOther(machines));

        internal static bool HandleDetonationPress(PlayerController player,string id,int control)
        {
            if (!ExplosiveId(id) || !player.TryGetComponent<RhinoMachines>(out var kit) || kit.VehicleId!=id) return false;
            if (kit.aimingDetonation || kit.busSeeking || kit.evacuating) return true;
            if (!CanAimDetonation(player,id))
            {
                GameAudio.Action(GameAudio.Cue.Denied, player.X);
                return true;
            }
            if (player.CastingSkill!=null || player.State!=PlayerState.Free) return true;
            if (kit.IsBus) { kit.LaunchBus(); return true; }
            if (!player.HoldsVehicleControl(control)) return true;
            kit.aimingDetonation=true;
            kit.detonationControl=control;
            Vector2 at=kit.vehicle.Position;
            var enemy=Closest(at,16f);
            kit.detonationPoint=enemy ? At(enemy) : kit.Offset(at,3.5f*kit.vehicle.Face,0f);
            kit.ShowDetonation();
            return true;
        }

        /// 犀牛公交 (主创 12-21): no landing point to aim any more. Pressed again once he is off, it drives straight out the
        /// way he faces and blows up on the first enemy its front meets, on whatever stops it, or at the end of its run.
        internal const float BusRun=12f;
        void LaunchBus()
        {
            AllOff();
            vehicle.Face=owner.Facing<0f ? -1f : 1f;
            detonationPoint=Offset(vehicle.Position,vehicle.Face*BusRun,0f);
            busSeeking=true;
        }

        /// The bus's front is on an enemy.
        bool BusRams(Machine v)
        {
            Vector2 nose=Offset(v.Position,v.Width*.4f*v.Face,0f);
            const float reach=.6f;
            foreach(var e in Enemy.AttackTargets)
                if(e && e.Alive && !e.Cage && Mathf.Abs(e.X-nose.x)<reach+e.halfWidth && Mathf.Abs(e.Depth-nose.y)<.55f) return true;
            return false;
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
                AllOff();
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
            for (int i=0;i<NumberKeys;i++) if (KeyBinds.Held(GameKey.Skill1+i)) mask|=1<<i;
            if (keyboard!=null) for (int i=NumberKeys;i<SlotKeys.Length;i++) if (keyboard[SlotKeys[i]].isPressed) mask|=1<<i;
            if (Mouse.current?.leftButton.isPressed==true) mask|=1<<RhinoMachines.MouseControl;
            if (pad?.rightShoulder.isPressed==true && !KeyBinds.Taken("<Gamepad>/rightShoulder")) mask|=1<<RhinoMachines.PadControl;
            if (KeyBinds.Held(GameKey.Fire)) mask|=1<<RhinoMachines.FireControl;
            if (KeyBinds.Held(GameKey.Melee)) mask|=1<<RhinoMachines.MeleeControl;
            if (KeyBinds.Held(GameKey.Jump)) mask|=1<<RhinoMachines.JumpControl;
            return mask;
        }
        internal bool HoldsVehicleControl(int control) => (((LanSeat>=0 && LanSession.InGame ? NetworkSkillHolds : PhysicalSkillHolds()) | autoHolds) >> control & 1)!=0;
        /// Automated playtest input: these controls held as well (a bit each, as PhysicalSkillHolds).
        internal int autoHolds;
        int VehicleControl(int slot,string command)
        {
            if (!string.IsNullOrEmpty(command)) return command.EndsWith("J") ? RhinoMachines.FireControl : RhinoMachines.MeleeControl;
            int key=SlotKeyIndex(slot);   // the number key bit (keys 1-8 are the quick slots on the skill row)
            if (key>=0 && HoldsVehicleControl(key)) return key;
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
            target=new Vector2(world.x,DepthBody.DepthAt(world.y));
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
