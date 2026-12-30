using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The shadows of what the host sends as pictures (FloorShade): only where the thing stands, how wide it is and which of the
    /// pictures stand there. A guest lays the shadow under its own copies, by its own setting. The heroes' own frames say
    /// which picture stands in for them and what carries them (ActorFrame.form, carrier).
    public sealed partial class LanWorld
    {
        [Serializable] sealed class ShadeFrame
        {
            public int epoch,tick,id;
            public float ht,x,y,up,wide,flat,feet;
            public int[] parts;
        }
        sealed class ShadeReplica
        {
            internal FloorShade shade;
            internal ShadeFrame last;
            internal float arrival;
            internal readonly Trail trail=new();
        }
        readonly Dictionary<int,ShadeReplica> shades=new();
        readonly List<int> standing=new(), faded=new();

        void PublishShades(int tick)
        {
            foreach(var shade in FloorShade.Active)
            {
                if(!shade.Said) continue;
                if(!shade.Shared && !shade.GetComponentInParent<LanVisual>(true)) continue;
                standing.Clear();
                foreach(var part in shade.Parts)
                    if(part && Drawn(part) && !part.forceRenderingOff && part.sprite && part.gameObject.activeInHierarchy) standing.Add(Entity(part));
                if(standing.Count==0) continue;
                LanSession.Broadcast("world.shade",JsonUtility.ToJson(new ShadeFrame{epoch=LanSession.RoomEpoch,tick=tick,id=Entity(shade),ht=Time.unscaledTime,
                    x=shade.Ground.x,y=shade.Ground.y,up=shade.Up,wide=shade.Wide,flat=shade.Flat,feet=shade.Feet,parts=standing.ToArray()}),false);
            }
        }

        /// The host's names for what stands in for a hero on screen and for what carries them, 0 for none.
        void NameShadow(PlayerController p,ActorFrame f)
        {
            var form=p.Kit?.FormBody;
            f.form=form && Drawn(form) && !form.forceRenderingOff ? Entity(form) : 0;
            f.carrier=Carried.By(p) is { } by && by ? Entity(by) : 0;
        }

        void ReceiveShade(string json)
        {
            var f=JsonUtility.FromJson<ShadeFrame>(json);
            if(f.epoch!=LanSession.RoomEpoch) return;
            if(!shades.TryGetValue(f.id,out var r)) shades.Add(f.id,r=new ShadeReplica{shade=FloorShade.New(transform,"LAN shadow")});
            if(r.last!=null && f.tick<=r.last.tick) return;
            var at=new Vector3(f.x,f.y,f.up);
            if(r.last!=null && (at-new Vector3(r.last.x,r.last.y,r.last.up)).sqrMagnitude>9f) r.trail.Reset();
            ObserveHostTime(f.ht);
            r.trail.Add(f.ht,at);
            r.last=f; r.arrival=Time.unscaledTime;
        }

        /// After RenderReplicas: the pictures are where they are drawn in this frame.
        void RenderShades()
        {
            faded.Clear();
            foreach(var (id,r) in shades)
            {
                if(LanSession.HoldPicture) r.arrival+=Time.unscaledDeltaTime;
                if(Time.unscaledTime-r.arrival>.23f) { faded.Add(id); continue; }
                r.shade.Parts.Clear();
                foreach(int part in r.last.parts) if(replicas.TryGetValue(part,out var picture) && picture.sr) r.shade.Parts.Add(picture.sr);
                r.shade.gameObject.SetActive(r.shade.Parts.Count>0);
                if(r.shade.Parts.Count==0 || !r.trail.Sample(RenderTime,snapshotInterval,out var at)) continue;
                r.shade.Say(at,Mathf.Max(0f,at.z),r.last.wide,r.last.flat,r.last.feet);
            }
            foreach(int id in faded) { Destroy(shades[id].shade.gameObject); shades.Remove(id); }
            foreach(var r in replicas.Values)
            {
                if(r.actor==null || !Valid(r.actor.seat) || !r.body.shadow || !r.body.shadow.TryGetComponent<ContactShadow>(out var own)) continue;
                own.Form=r.actor.form!=0 && replicas.TryGetValue(r.actor.form,out var form) ? form.sr : null;
                own.Carrier=r.actor.carrier==0 ? null : shades.TryGetValue(r.actor.carrier,out var car) ? car.shade
                    : replicas.TryGetValue(r.actor.carrier,out var mount) ? mount.body : null;
            }
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        /// The shadows lying on this machine's floor under what the host shares, each by the picture it belongs to; and whose
        /// shape each hero's is.
        public static void TestShades(List<string> into)
        {
            into.Clear();
            if(!Current) return;
            foreach(var shade in FloorShade.Active)
            {
                if(!shade.Said || LanSession.IsHost && !shade.Shared && !shade.GetComponentInParent<LanVisual>(true)) continue;
                foreach(var part in shade.Parts)
                    if(Seen(part)) { into.Add("shadow of "+LanVisual.Key(part.sprite).TrimEnd('0','1','2','3','4','5','6','7','8','9').TrimEnd('-','_')); break; }
            }
            for(int seat=0;seat<4;seat++)
            {
                Transform shadow=ForSeat(seat) is { } hero ? hero.Body.shadow : null;
                if(!shadow) foreach(var r in Current.replicas.Values) if(r.actor!=null && r.actor.seat==seat) shadow=r.body.shadow;
                if(shadow && shadow.TryGetComponent<ContactShadow>(out var own) && own.Casts!="") into.Add($"shadow of seat {seat}: {own.Casts}");
            }
        }
#endif
    }
}
