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
    internal sealed class RhinoSeatRider : MonoBehaviour
    {
        readonly Dictionary<SpriteRenderer,bool> held=new();
        RhinoMachines seat;
        internal bool Hidden { get; private set; }
        internal bool HiddenByOther(RhinoMachines machine) => Hidden && seat!=machine;

        internal static void Set(PlayerController actor,RhinoMachines seat,bool hide)
        {
            if(!actor)return;
            if(!actor.TryGetComponent<RhinoSeatRider>(out var rider))
            {
                if(!hide)return;
                rider=actor.gameObject.AddComponent<RhinoSeatRider>();
            }
            if(!hide && rider.seat!=seat) return;
            if(rider.Hidden==hide)return;
            rider.seat=hide ? seat:null;
            rider.Hidden=hide;
            if(hide)
            {
                foreach(var renderer in actor.View.GetComponentsInChildren<SpriteRenderer>(true))
                    rider.Hide(renderer);
                if(actor.Body.shadow && actor.Body.shadow.TryGetComponent<SpriteRenderer>(out var shadow))
                    rider.Hide(shadow);
            }
            else rider.Restore();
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
            held.Clear(); Hidden=false;
        }

        void OnDestroy() => Restore();
    }
}
