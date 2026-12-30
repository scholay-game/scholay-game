using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Rendering ownership follows the person for the whole journey, including a LAN passenger.
    // Keep the original renderer flags for passengers who were already wearing a special pose.
    // A seated rider is hidden behind its seat head; a standing rider (the 老爷车) stays in view and only loses its
    // floor shadow (shade: it keeps it, at the wheel of the 公交车, where it falls on the deck), and its keys are kept to the car (PlayerController.KeepToVehicle).
    internal sealed class RhinoSeatRider : MonoBehaviour
    {
        readonly Dictionary<SpriteRenderer,bool> held=new();
        RhinoMachines seat;
        internal RhinoMachines Seat => seat;
        internal bool Hidden { get; private set; }
        internal bool Standing { get; private set; }
        internal bool HiddenByOther(RhinoMachines machine) => (Hidden || Standing) && seat!=machine;

        /// The hop into the seat or down from it has a picture of its own (牛犀犀's; the others show their jump).
        float hopAt=-10f, hopFor;
        bool lever;   // it is the pull at the 酸液飞弹车's lever instead
        internal static void Pull(PlayerController actor)
        {
            if(!actor || actor.Def.id!="rhino") return;
            Hop(actor,.3f);
            actor.GetComponent<RhinoSeatRider>().lever=true;
        }
        internal static void Hop(PlayerController actor,float seconds)
        {
            if(!actor || seconds<=0f) return;
            if(!actor.TryGetComponent<RhinoSeatRider>(out var rider)) rider=actor.gameObject.AddComponent<RhinoSeatRider>();
            rider.hopAt=Time.time; rider.hopFor=seconds; rider.lever=false;
        }
        internal void HopPose(PlayerController actor)
        {
            float t=(Time.time-hopAt)/Mathf.Max(.01f,hopFor);
            if(t>=1f || !actor.IsAlive || !actor.PlainPose) return;
            if(lever) actor.ShowLever(t); else actor.ShowHop(t);
        }

        internal static void Set(PlayerController actor,RhinoMachines seat,bool hide) => Put(actor,seat,hide,false);
        internal static void Stand(PlayerController actor,RhinoMachines seat,bool on,bool shade=false) => Put(actor,seat,on,true,shade);

        static void Put(PlayerController actor,RhinoMachines seat,bool on,bool standing,bool shade=false)
        {
            if(!actor)return;
            if(!actor.TryGetComponent<RhinoSeatRider>(out var rider))
            {
                if(!on)return;
                rider=actor.gameObject.AddComponent<RhinoSeatRider>();
            }
            bool riding=rider.Hidden || rider.Standing;
            if(!on)
            {
                if(riding && rider.seat==seat) rider.Restore();
                return;
            }
            if(riding && rider.seat==seat && rider.Standing==standing) return;
            if(riding) rider.Restore();
            rider.seat=seat;
            rider.Hidden=!standing;
            rider.Standing=standing;
            if(!standing)
                foreach(var renderer in actor.View.GetComponentsInChildren<SpriteRenderer>(true))
                    rider.Hide(renderer);
            if(!shade && actor.Body.shadow && actor.Body.shadow.TryGetComponent<SpriteRenderer>(out var shadow))
                rider.Hide(shadow);
        }

        void Hide(SpriteRenderer renderer)
        {
            if(held.ContainsKey(renderer))return;
            held[renderer]=renderer.forceRenderingOff;
            renderer.forceRenderingOff=true;
        }

        void Restore()
        {
            foreach(var entry in held) if(entry.Key) entry.Key.forceRenderingOff=entry.Value;
            held.Clear(); Hidden=Standing=false; seat=null;
        }

        void OnDestroy() => Restore();
    }

    public partial class PlayerController
    {
        internal void ShowLever(float t)
        {
            var pull=assets.Clip("rhino-lever");
            if(!pull) return;
            Frame(pull,Mathf.Min(pull.FrameCount-1,(int)(t*pull.FrameCount)));
            showWeapon=false;
        }

        internal void ShowHop(float t)
        {
            var hop=Def.id=="rhino" ? assets.Clip("rhino-car-hop") : null;
            if(!hop) hop=c.jump;
            if(!hop) return;
            Frame(hop,Mathf.Min(hop.FrameCount-1,(int)(t*hop.FrameCount)));
            showWeapon=false;
        }

        /// Standing in the 老爷车 (RhinoMachines): the car carries the hero, left / right only turn it and J still shoots.
        /// Walking, jumping, the dodge, melee, chords and skills wait until the hero is off (F, RhinoMachines.TryInteract).
        void KeepToVehicle(ref Vector2 move,ref bool jump,ref bool hop,ref bool melee,ref int slot,ref int page)
        {
            if(!RhinoMachines.StandsOnVehicle(this)) return;
            if(State==PlayerState.Free && Mathf.Abs(move.x)>.2f) facing=Mathf.Sign(move.x);
            RhinoMachines.Steer(this,move);   // the 酸液飞弹车 and the 扑翼机 go where he steers; the 老爷车 goes its own way
            move=Vector2.zero;
            jump=hop=melee=false; slot=page=-1;
            jPressed=kPressed=lPressed=padChord=false; lanChord=-1;   // no J+L / K+L, no 长按 K
            meleeHeldFrom=-1f; holdArmed=false;
            if(InCatchStance) DropCatch();
        }
    }
}
