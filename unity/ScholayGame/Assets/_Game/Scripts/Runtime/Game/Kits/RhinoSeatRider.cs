using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Seated heads replace the hidden rider; RhinoRideArt places them on each ride.
    internal static class RhinoSeatArt
    {
        internal static SpriteRenderer AddHead(Transform parent,string name)
        {
            var go=new GameObject(name);
            go.transform.SetParent(parent,false);
            var head=go.AddComponent<SpriteRenderer>();
            head.enabled=false;
            return head;
        }
    }

    // Rendering ownership follows the person for the whole journey, including a LAN passenger.
    // Keep the original renderer flags for passengers who were already wearing a special pose.
    // A seated rider is hidden behind its seat head; a standing rider (the 老爷车) stays in view and only loses its
    // floor shadow, and its keys are kept to the car (PlayerController.KeepToVehicle).
    internal sealed class RhinoSeatRider : MonoBehaviour
    {
        readonly Dictionary<SpriteRenderer,bool> held=new();
        RhinoMachines seat;
        internal bool Hidden { get; private set; }
        internal bool Standing { get; private set; }
        internal bool HiddenByOther(RhinoMachines machine) => (Hidden || Standing) && seat!=machine;

        internal static void Set(PlayerController actor,RhinoMachines seat,bool hide) => Put(actor,seat,hide,false);
        internal static void Stand(PlayerController actor,RhinoMachines seat,bool on) => Put(actor,seat,on,true);

        static void Put(PlayerController actor,RhinoMachines seat,bool on,bool standing)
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
            if(actor.Body.shadow && actor.Body.shadow.TryGetComponent<SpriteRenderer>(out var shadow))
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
        /// Standing in the 老爷车 (RhinoMachines): the car carries the hero, left / right only turn it and J still shoots.
        /// Walking, jumping, the dodge, melee, chords and skills wait until the hero is off (F, RhinoMachines.TryInteract).
        void KeepToVehicle(ref Vector2 move,ref bool jump,ref bool hop,ref bool melee,ref int slot,ref int page)
        {
            if(!RhinoMachines.StandsOnVehicle(this)) return;
            if(State==PlayerState.Free && Mathf.Abs(move.x)>.2f) facing=Mathf.Sign(move.x);
            move=Vector2.zero;
            jump=hop=melee=false; slot=page=-1;
            jPressed=kPressed=lPressed=padChord=false; lanChord=-1;   // no J+L / K+L, no 长按 K
            meleeHeldFrom=-1f; holdArmed=false;
            if(InCatchStance) DropCatch();
        }
    }
}
