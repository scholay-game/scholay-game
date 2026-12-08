using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // One driver, one active vehicle and one active mechanical companion per rhino.
    // The 老爷车 (kind 0) is a 5-second platform: it creeps the way it was summoned, cannot be steered and carries one
    // hero, the rhino or a teammate, standing in its cockpit (turn and J only). The rhino drives the other three seated.
    [DefaultExecutionOrder(80)]
    internal sealed partial class RhinoMachines : MonoBehaviour
    {
        PlayerController owner;
        Machine vehicle, partner;
        SpriteRenderer driver, passengerHead;
        bool driving, mechanicalDriver, busSeeking, ownerExited;
        float cooldown, partnerCooldown, shotAt, partnerContactAt;
        PlayerController passenger;
        float driverHopAt = -10f, passengerSeatedAt;
        Vector3 driverHopFrom;
        // 老爷车: the hop of the hero getting in (x, depth, lift) and when it started; getting out is a hop in hopsOff
        Vector3 standFrom;
        float standAt = -10f;
        readonly List<Hop> hopsOff = new();
        StatMod[] driveSpeed;
        readonly System.Collections.Generic.List<RhinoMachineMissile> projectiles = new();
        internal string VehicleId => vehicle?.Id;
        internal string PartnerId => partner?.Id;
        internal bool Driving => driving;
        internal bool MechanicalDriver => mechanicalDriver;
        internal bool BusSeeking => busSeeking;
        internal Vector2 VehiclePosition => vehicle != null ? vehicle.Position : Vector2.zero;
        internal GameObject VehicleRoot => vehicle?.Root;
        /// The current vehicle's whole life and what is left of it, for a HUD timer; 0 without a vehicle.
        /// Host only: on a LAN guest the rhino has no kit.
        internal float VehicleSeconds => vehicle?.Lifetime ?? 0f;
        internal float VehicleSecondsLeft => vehicle == null ? 0f : Mathf.Max(0f, vehicle.expiresAt - Time.time);
        internal int MachineHits { get; private set; }
        internal int Explosions { get; private set; }
        internal int MissilesFired { get; private set; }
        internal static bool HidesActor(PlayerController actor) =>
            actor && actor.TryGetComponent<RhinoSeatRider>(out var rider) && rider.Hidden;
        /// Standing in the 老爷车, or hopping in or out of it: the keys only turn the hero and shoot.
        internal static bool StandsOnVehicle(PlayerController actor) =>
            actor && actor.TryGetComponent<RhinoSeatRider>(out var rider) && rider.Standing;
        /// In any of the rhino's cars: seated (hidden behind a head) or standing.
        internal static bool OnVehicle(PlayerController actor) => HidesActor(actor) || StandsOnVehicle(actor);

        internal static bool Cast(PlayerController player, string id)
        {
            if (!player || !player.IsAlive || player.Def?.id != "rhino" || (LanSession.Active && !LanSession.IsHost)) return false;
            int dot = id?.LastIndexOf('.') ?? -1;
            if (dot < 0) return false;
            string route = id.Substring(0,dot);
            if (route != "rhino.fumbo.ride" && route != "rhino.fumbo.summon") return false;
            int index = System.Array.IndexOf(Slots, id.Substring(dot+1));
            if (index < 0) return false;
            var kit = player.GetComponent<RhinoMachines>();
            if (!kit) kit = player.gameObject.AddComponent<RhinoMachines>();
            return route == "rhino.fumbo.ride" ? kit.UseRide(id,index) : kit.UsePartner(id,index);
        }

        static readonly string[] Slots = { "core", "a", "b", "ult" };
        const float FireShow=9f/14f;
        static readonly float[] PetWidths = { 1.80f, 2.20f, 2.10f, 3.40f };
        static readonly float[] RiderHeight = { 1.40f,1.50f,1.50f,1.50f };
        // Where the hopping driver's feet land: just under the painted seat.
        static float HopSeat(int kind) => Mathf.Max(.1f,RhinoRideArt.SeatHeight(kind)-.55f);
        /// The rider's offset from the car's centre (seat, or the 老爷车's standing spot) as drawn at this depth: the car
        /// shrinks toward the back like the heroes (DepthBody.Scale), while positions stay in gameplay units.
        static float SeatAt(int kind,float depth,bool passenger=false) => RhinoRideArt.RiderX(kind,passenger)*DepthBody.Scale(depth);
        /// 老爷车: how fast it creeps (world units a second) and the hops in and out of its cockpit.
        const float RoadsterSpeed = 1.2f, HopSeconds = .25f, HopArc = .5f;
        static readonly Color Liquid = new Color32(80,212,244,255), Chem = new Color32(139,239,77,255);
        static readonly Color Bus = new Color32(255,189,65,255);

        void Awake()
        {
            owner=GetComponent<PlayerController>();
            driveSpeed = new[] { StatMod.Pct(Stat.MoveSpeed,.50f) };
        }

        bool Seats(PlayerController actor) => (actor == owner && driving) || passenger == actor;

        static RhinoMachines InteractionTarget(PlayerController actor)
        {
            if (!actor || !actor.IsAlive || !actor.Level || (LanSession.Active && !LanSession.IsHost)) return null;
            RhinoMachines closest = null;
            float best = float.PositiveInfinity;
            foreach (var hero in actor.Level.Heroes)
            {
                if (!hero || !hero.TryGetComponent<RhinoMachines>(out var kit) || kit.vehicle == null) continue;
                if (kit.Seats(actor)) return kit;
                if (!hero.IsAlive || kit.busSeeking || kit.evacuating || kit.aimingDetonation || actor.State != PlayerState.Free || actor.Body.height > .15f ||
                    actor.IsChargingRanged || RhinoStrikes.Busy(actor) || StandsOnVehicle(actor)) continue;
                // the 老爷车 takes one hero, anyone; the rhino drives the others, and the bus takes one more
                bool canBoard = kit.vehicle.Kind==0 ? !kit.driving && !kit.passenger
                    : hero == actor ? !kit.mechanicalDriver || kit.vehicle.Kind>=2 : kit.vehicle.Kind==3 && !kit.passenger;
                float dx = Mathf.Abs(actor.X - kit.vehicle.Position.x), dy = Mathf.Abs(actor.Depth - kit.vehicle.Position.y);
                if (!canBoard || dx > kit.vehicle.Width * .5f + .85f || dy > .70f) continue;
                float distance = dx * dx + 3f * dy * dy;
                if (distance < best || (distance == best && hero == actor)) { closest = kit; best = distance; }
            }
            return closest;
        }

        internal static string InteractionHint(PlayerController actor)
        {
            var kit = InteractionTarget(actor);
            return kit ? (kit.Seats(actor) ? "F 下车" : "F 上车") : null;
        }

        internal static void LeaveSeat(PlayerController actor)
        {
            var kit = InteractionTarget(actor);
            if (!kit) return;
            if (kit.passenger == actor) kit.EjectPassenger();
            else if (kit.owner == actor) kit.Dismount();
        }

        internal static bool TryInteract(PlayerController actor)
        {
            var kit = InteractionTarget(actor);
            if (!kit) return false;
            if (kit.passenger == actor) kit.EjectPassenger(true);
            else if (kit.driving && actor == kit.owner) kit.Dismount(true);
            else if (actor == kit.owner) kit.Mount();
            else if (kit.vehicle.Kind == 0) { kit.passenger = actor; kit.StandUp(actor); }
            else
            {
                kit.passenger = actor;
                kit.passengerSeatedAt = Time.time;
                kit.TickPassenger(kit.vehicle);
            }
            GameAudio.Action(GameAudio.Cue.Jump, actor.X);
            return true;
        }

        /// 空格+L cannot bring the car down now: he drives it already, or it is in use (a mechanical driver, a passenger,
        /// on its way to blow up, being aimed, or being left before it blows).
        internal static bool RideBusy(PlayerController player) =>
            player && player.TryGetComponent<RhinoMachines>(out var kit) && kit.vehicle != null &&
            (kit.driving || kit.mechanicalDriver || kit.passenger || kit.busSeeking || kit.evacuating || kit.aimingDetonation);

        // 空格+L (owner.ApexTrigger, also after the wind-up): the car comes down under him and he drops into the seat.
        // A parked car of the same kind is brought over, its time still running (30 s, the 老爷车 5 s); another kind is replaced. Any other
        // cast parks the car beside him as before.
        bool UseRide(string id,int kind)
        {
            bool landing = owner.ApexTrigger;
            if (vehicle != null)
            {
                if (driving) { owner.Say("按 F 下车"); return false; }
                if (mechanicalDriver || passenger || busSeeking || evacuating || aimingDetonation)
                {
                    owner.Say("载具正在使用中");
                    return false;
                }
                if (vehicle.Id == id)
                {
                    if (!landing) { owner.Say(Parked(kind)); return false; }
                    vehicle.Place(LandingSpot(kind),owner.Facing,false);
                    LandIn();
                    return true;
                }
                ClearVehicle();
            }
            float width = RhinoRideArt.Width(kind);
            Vector2 parking = landing ? LandingSpot(kind) : Beside(OwnerPosition, owner.Facing * (width * .5f + .50f));
            vehicle = new Machine(id,"ride",kind,width,parking,owner.Facing);
            if (!RhinoRideArt.Stands(kind)) driver = RhinoSeatArt.AddHead(vehicle.Root.transform,"Seated driver");
            if(kind==3) passengerHead=RhinoSeatArt.AddHead(vehicle.Root.transform,"Seated passenger");
            LanVisual.Track(vehicle.Root.transform);
            ownerExited=false; cooldown=.36f; shotAt=.35f;
            if (landing) LandIn();
            else owner.Say(Parked(kind));
            return true;
        }

        static string Parked(int kind) => kind == 0 ? "靠近老爷车按 F 上车" : "载具已停放，靠近按 F 上车";

        /// Where the car stands so its seat is right under the hero.
        Vector2 LandingSpot(int kind) => Offset(OwnerPosition,-SeatAt(kind,owner.Depth)*owner.Facing,0f);

        /// From the jump straight into the seat: the hop into the car starts at his feet in the air.
        void LandIn()
        {
            var from = Floor.Point(owner.X,owner.Depth,owner.Body.height);
            var feet = new Vector3(owner.X,owner.Depth,owner.Body.height);
            owner.EndJumpForSeat();
            Mount(feet);
            driverHopFrom = from;
            Pulse(vehicle.Position,Bus,1.4f);
        }

        bool UsePartner(string id,int kind)
        {
            if (partner != null && partner.Id==id)
            {
                if (vehicle==null || vehicle.Kind==0 || driving || mechanicalDriver || busSeeking || evacuating || aimingDetonation ||
                    Mathf.Abs(owner.X-vehicle.Position.x)>vehicle.Width*.5f+.85f ||
                    Mathf.Abs(owner.Depth-vehicle.Position.y)>.70f) return false;
                mechanicalDriver=true;
                partnerContactAt=Time.time+.25f;
                partner.Place(vehicle.Position,vehicle.Face,false);
                return true;
            }
            if (mechanicalDriver) return false;
            if (partner!=null) partner.Dispose();
            partner=new Machine(id,"summon",kind,PetWidths[kind],Offset(OwnerPosition,owner.Facing*.82f,.15f),owner.Facing);
            partnerCooldown=.2f;
            LanVisual.Track(partner.Root.transform);
            return true;
        }

        Vector2 OwnerPosition => new Vector2(owner.X, owner.Depth);
        Vector2 Offset(Vector2 point,float dx,float dd) =>
            new Vector2(Mathf.Clamp(point.x+dx,owner.minX,owner.maxX),Mathf.Clamp(point.y+dd,DepthBody.MinDepth,DepthBody.MaxDepth));

        Vector2 Beside(Vector2 point, float dx)
        {
            if (point.x + dx < owner.minX || point.x + dx > owner.maxX) dx = -dx;
            return Offset(point, dx, 0f);
        }

        void Mount(Vector3? from = null)
        {
            driving=true;
            mechanicalDriver=false;
            ownerExited=false;
            driverHopFrom=owner.Body.GroundPoint; driverHopAt=Time.time;
            owner.Stats.RemoveSource(this);
            if (vehicle.Kind==0) { StandUp(owner,from); return; }
            owner.Stats.Add(driveSpeed,this);
            owner.Face(vehicle.Face);
            owner.Body.x=Offset(vehicle.Position,SeatAt(vehicle.Kind,vehicle.Position.y)*vehicle.Face,0f).x;
            owner.Body.depth=vehicle.Position.y;
            owner.Body.Sync();
        }
        void Dismount(bool hop = false)
        {
            if (!driving) return;
            driving=false;
            ownerExited=hop;
            if (owner) owner.Stats.RemoveSource(this);
            if (vehicle!=null && vehicle.Kind==0) { StepOff(owner,Behind(.38f),hop); return; }
            driverHopAt = hop && driver && driver.enabled ? Time.time : -10f;
            if (vehicle!=null) driverHopFrom=Floor.Point(vehicle.Position.x+vehicle.Face*RhinoRideArt.SeatX(vehicle.Kind),
                vehicle.Position.y,HopSeat(vehicle.Kind));
            if (driverHopAt < 0f)
            {
                RhinoSeatRider.Set(owner,this,false);
                if (driver) driver.enabled=false;
            }
            if (owner && owner.IsAlive && vehicle!=null)
            {
                owner.Body.x=Beside(vehicle.Position,-vehicle.Face*(vehicle.Width*.50f+.38f)).x;
                owner.Body.depth=vehicle.Position.y;
                owner.Body.Sync();
            }
        }
        void EjectPassenger(bool hop = false)
        {
            if (vehicle!=null && vehicle.Kind==0)
            {
                var rider=passenger; passenger=null;
                StepOff(rider,Behind(.4f),hop);
                return;
            }
            if (passengerHead) passengerHead.enabled=false;
            RhinoSeatRider.Set(passenger,this,false);
            if (passenger)
            {
                if (vehicle!=null)
                {
                    var exit=Beside(vehicle.Position,-vehicle.Face*(vehicle.Width*.52f+.4f));
                    passenger.Body.x=exit.x;passenger.Body.depth=exit.y;
                    passenger.Body.seatLift=0f;
                    passenger.Body.Sync();
                }
                passenger=null;
            }
        }
        void ClearVehicle()
        {
            CancelDetonationAim();
            Dismount(); EjectPassenger();
            foreach (var hop in hopsOff) if (hop.actor) Land(hop.actor,hop.to);
            hopsOff.Clear();
            RhinoSeatRider.Set(owner,this,false); driverHopAt=-10f;
            if(vehicle!=null) vehicle.Dispose();
            vehicle=null; driver=null; passengerHead=null; mechanicalDriver=false; ownerExited=false; busSeeking=false;evacuating=false;
        }

        static Enemy Closest(Vector2 point,float range)
        {
            Enemy nearest=null; float distance=range*range;
            foreach(var target in Enemy.AttackTargets)
            {
                if(!target || !target.Alive)continue;
                float dx=target.X-point.x, dd=(target.Depth-point.y)*1.4f;
                float d=dx*dx+dd*dd;
                if(d<=distance){nearest=target;distance=d;}
            }
            return nearest;
        }
        static Vector2 At(Enemy enemy) => new Vector2(enemy.X,enemy.Depth);

        void LateUpdate()
        {
            if(!owner || owner.Def?.id!="rhino" || !owner.IsAlive) { Destroy(this); return; }
            float dt=Time.deltaTime;
            if(dt<=0f || LanMenu.SoloPaused)return;
            TickLifetimes();
            if(hopsOff.Count>0) TickHops();
            if(vehicle!=null) TickRide(dt);
            if(partner!=null) TickPartner(dt);
            if(followers.Count>0) TickFollowers(dt);
        }

        void TickRide(float dt)
        {
            var v=vehicle;
            if(v.Kind==0){ TickRoadster(v,dt); return; }
            Enemy target=Closest(v.Position,16f);
            Vector2 previous=v.Position;
            if(driving)
            {
                v.Position=Offset(OwnerPosition,-SeatAt(v.Kind,owner.Depth)*owner.Facing,0f);
                v.Face=owner.Facing;
            }
            else if(busSeeking)
            {
                v.MoveTo(detonationPoint,8.5f,dt,owner);
                if((v.Position-detonationPoint).sqrMagnitude<.00001f)
                {
                    v.Position=detonationPoint;
                    Explode(v,BlastRadii(v.Kind).x,v.Kind==3?65:58,v.Kind==3?Bus:Chem);
                    ClearVehicle(); return;
                }
            }
            else if(mechanicalDriver && !aimingDetonation && target)
            {
                v.MoveTo(At(target),5.2f,dt,owner);
                if(v.Kind<2 && Time.time>=partnerContactAt && Vector2.Distance(v.Position,At(target))<.72f*RhinoRideArt.Grow(v.Kind))
                {
                    Explode(v,2.2f,42,Chem);
                    ClearVehicle();return;
                }
            }
            bool moving=(previous-v.Position).sqrMagnitude>.00001f;
            v.Motion=v.expiresAt-Time.time<=WarningSeconds && RhinoRideArt.Has(v.Kind,RhinoRideArt.Warning) ? RhinoRideArt.Warning
                    : Time.time<v.FiredAt+FireShow && RhinoRideArt.Has(v.Kind,RhinoRideArt.Fire) ? RhinoRideArt.Fire
                    : moving ? RhinoRideArt.Drive : RhinoRideArt.Idle;
            v.Place(v.Position,v.Face,moving);
            if(driving || mechanicalDriver)
            {
                Vector2 nose=Offset(v.Position,v.Width*.34f*v.Face,0f);
                float reach=RhinoRideArt.Grow(v.Kind);   // a grown car rams with its longer front
                if(target && moving && (cooldown-=dt)<=0f && Mathf.Abs(target.X-nose.x)<.90f*reach && Mathf.Abs(target.Depth-nose.y)<.55f)
                {
                    Strike(nose,.95f*reach,.55f,v.Kind==0?13:20,HitType.Heavy,Element.None);
                    cooldown=.62f;
                }
                if((v.Kind==1 || v.Kind==3) && !busSeeking && target && (shotAt-=dt)<=0f)
                {
                    Fire(nose,target,v.Kind==3?25:19,v.Kind==3?Bus:Liquid,bus:v.Kind==3);
                    v.FiredAt=Time.time;
                    shotAt=v.Kind==3?.68f:.95f;
                }
            }
            float hopProgress=Mathf.Clamp01((Time.time-driverHopAt)/.22f);
            bool hopping=hopProgress<1f && !mechanicalDriver;
            RhinoSeatRider.Set(owner,this,driving || hopping);
            driver.enabled = driving || mechanicalDriver || hopping;
            if (!mechanicalDriver) driver.color=Color.white;
            if(hopping)
            {
                // Only the transfer uses the original whole-body hopping pose.
                driver.sprite=GameSprites.Get("rhino-machine-driver");
                driver.sortingOrder=v.Body.sortingOrder+(hopProgress<.78f ? 2 : -1);
                float fit=RiderHeight[v.Kind]/driver.sprite.bounds.size.y;
                driver.transform.localScale=new Vector3(v.Face*fit,fit,1f);
                var destination=driving ? Floor.Point(v.Position.x+v.Face*RhinoRideArt.SeatX(v.Kind),v.Position.y,HopSeat(v.Kind))
                                        : owner.Body.GroundPoint;
                var feet=Vector3.Lerp(driverHopFrom,destination,hopProgress)+Vector3.up*(4f*hopProgress*(1f-hopProgress)*.5f);
                driver.transform.position=feet-Vector3.up*driver.sprite.bounds.min.y*fit;
            }
            else if(driver.enabled)
            {
                var head=mechanicalDriver ? partner.SeatHead : GameSprites.Get("rhino-seat-head-rhino");
                driver.sprite=head;
                driver.enabled=head;
                if(head) driver.transform.position=RhinoRideArt.PlaceHead(driver,v.Body,v.Kind,v.Face,false);
            }
            if(v.Kind==3 && !busSeeking) TickPassenger(v);
        }

        void TickPassenger(Machine v)
        {
            if(!passenger) return;
            if(!passenger.IsAlive || !passenger.gameObject.activeInHierarchy){EjectPassenger();return;}
            float t=Mathf.Clamp01((Time.time-passengerSeatedAt)/.22f);
            passenger.Body.x=Offset(v.Position,v.Face*RhinoRideArt.SeatX(v.Kind,true),0f).x;
            passenger.Body.seatLift=1.10f*t+4f*t*(1f-t)*.50f;
            passenger.Body.depth=v.Position.y+.02f;passenger.Body.Sync();
            passengerHead.sprite=GameSprites.Get("rhino-seat-head-"+passenger.Def.id);
            bool seated=t>=1f && passengerHead.sprite;
            passengerHead.enabled=seated;
            RhinoSeatRider.Set(passenger,this,seated);
            if(seated) passengerHead.transform.position=RhinoRideArt.PlaceHead(passengerHead,v.Body,v.Kind,v.Face,true);
        }

        /// 老爷车: it creeps the way it was summoned whether anyone stands in it or not and bumps whatever is in its way;
        /// it stops once it falls apart (RhinoMachines.Lifetime). Its one rider rides along standing in the cockpit.
        void TickRoadster(Machine v,float dt)
        {
            Vector2 previous=v.Position;
            if(!v.Breaking) v.Position=Offset(v.Position,v.Face*RoadsterSpeed*dt,0f);
            // judged by speed, not by the step: a frame's step is tiny at a high frame rate
            bool moving=dt>0f && (previous-v.Position).magnitude>RoadsterSpeed*dt*.5f;
            v.Motion=v.Breaking ? RhinoRideArt.Break : moving ? RhinoRideArt.Drive : RhinoRideArt.Idle;
            v.Place(v.Position,v.Face,moving);
            Enemy target=moving ? Closest(v.Position,16f) : null;
            if(target)
            {
                Vector2 nose=Offset(v.Position,v.Width*.34f*v.Face,0f);
                float reach=RhinoRideArt.Grow(v.Kind);   // a grown car rams with its longer front
                if((cooldown-=dt)<=0f && Mathf.Abs(target.X-nose.x)<.90f*reach && Mathf.Abs(target.Depth-nose.y)<.55f)
                {
                    Strike(nose,.95f*reach,.55f,13,HitType.Heavy,Element.None);
                    cooldown=.62f;
                }
            }
            var rider=driving ? owner : passenger;
            if(rider && (!rider.IsAlive || !rider.gameObject.activeInHierarchy || rider.State==PlayerState.Down))
            {   // knocked out of the car
                if(driving) Dismount(); else EjectPassenger();
                rider=null;
            }
            if(rider) Carry(rider,v);
        }

        /// Into the 老爷车's cockpit: a short hop from `from` (x, depth, lift), by default where the hero stands.
        void StandUp(PlayerController actor,Vector3? from = null)
        {
            standFrom=from ?? new Vector3(actor.X,actor.Depth,actor.Body.height+actor.Body.seatLift);
            standAt=Time.time;
            RhinoSeatRider.Stand(actor,this,true);
            Carry(actor,vehicle);
        }

        /// The standing rider rides along with its feet on the cockpit floor (RhinoRideArt.Stand), at the car's depth and
        /// drawn size. The car is drawn over a hero at its own depth, so the door hides the legs.
        void Carry(PlayerController actor,Machine v)
        {
            float scale=DepthBody.Scale(v.Position.y);
            var spot=new Vector3(Offset(v.Position,RhinoRideArt.StandX(v.Kind)*scale*v.Face,0f).x,v.Position.y,
                                 RhinoRideArt.StandHeight(v.Kind)*scale);
            float t=Mathf.Clamp01((Time.time-standAt)/HopSeconds);
            var at=Vector3.Lerp(standFrom,spot,t);
            actor.Body.x=at.x; actor.Body.depth=at.y; actor.Body.height=0f;
            actor.Body.seatLift=at.z+4f*t*(1f-t)*HopArc;
            actor.Body.Sync();
        }

        /// Just behind the car, where its riders get out; falling apart, past where its parts come down.
        Vector2 Behind(float gap) => Beside(vehicle.Position,
            -vehicle.Face*(vehicle.Width*.50f+gap+(vehicle.Breaking ? RhinoRideArt.BreakReach(vehicle.Kind) : 0f)));

        /// Out of the 老爷车: a hop down to `to`, or straight there (the car going away, the hero switched out). The keys
        /// stay with the car until the feet are down.
        void StepOff(PlayerController actor,Vector2 to,bool hop)
        {
            if(!actor)return;
            if(hop && actor.IsAlive && actor.gameObject.activeInHierarchy)
                hopsOff.Add(new Hop{actor=actor,from=new Vector3(actor.X,actor.Depth,actor.Body.seatLift),to=to,at=Time.time});
            else Land(actor,to);
        }

        void Land(PlayerController actor,Vector2 to)
        {
            actor.Body.x=to.x; actor.Body.depth=to.y; actor.Body.seatLift=0f; actor.Body.Sync();
            RhinoSeatRider.Stand(actor,this,false);
        }

        void TickHops()
        {
            for(int i=hopsOff.Count-1;i>=0;i--)
            {
                var hop=hopsOff[i];
                float t=Mathf.Clamp01((Time.time-hop.at)/HopSeconds);
                if(!hop.actor || !hop.actor.IsAlive || t>=1f)
                {
                    hopsOff.RemoveAt(i);
                    if(hop.actor) Land(hop.actor,hop.to);
                    continue;
                }
                var body=hop.actor.Body;
                body.x=Mathf.Lerp(hop.from.x,hop.to.x,t);
                body.depth=Mathf.Lerp(hop.from.y,hop.to.y,t);
                body.seatLift=Mathf.Lerp(hop.from.z,0f,t)+4f*t*(1f-t)*HopArc;
                body.Sync();
            }
        }

        sealed class Hop { internal PlayerController actor; internal Vector3 from; internal Vector2 to; internal float at; }

        void TickPartner(float dt)
        {
            var m=partner;
            if(mechanicalDriver && vehicle!=null)
            {
                m.Position=vehicle.Position;
                m.Face=vehicle.Face;
                m.Body.enabled=false;
                return;
            }
            m.Body.enabled=true;
            Enemy target=Closest(m.Position,m.Kind==2?10.5f:12f);
            Vector2 previous=m.Position;
            if(target)
            {
                float dx=target.X-m.Position.x;
                if(Mathf.Abs(dx)>.04f)m.Face=Mathf.Sign(dx);
                if(m.Kind!=2 && (Mathf.Abs(dx)>m.Width*.45f+.36f || Mathf.Abs(target.Depth-m.Position.y)>.38f))
                    m.MoveTo(At(target),m.Kind==0?4.3f:m.Kind==1?2.8f:4.9f,dt,owner);
                if((partnerCooldown-=dt)<=0f)
                {
                    if(m.Kind==2){Fire(m.Position,target,23,Bus,true);partnerCooldown=1.28f;}
                    else if(Vector2.Distance(m.Position,At(target))<m.Width*.5f+.62f)
                    {
                        bool heavy=m.Kind!=0;
                        var point=Offset(m.Position,m.Face*m.Width*.30f,0f);
                        Strike(point,m.Kind==3?1.7f:.92f,m.Kind==3?.9f:.48f,m.Kind==3?35:heavy?23:13,
                            heavy?HitType.Heavy:HitType.Light,m.Kind==3?Element.Life:Element.None,true);
                        m.Kick();partnerCooldown=m.Kind==3?1.25f:heavy?.98f:.64f;
                        GameAudio.Action(GameAudio.Cue.FamiliarSwipe,point.x);
                        if(m.Kind==3)Pulse(point,Chem,1.9f);
                    }
                }
            }
            else if(m.Kind!=2 && Vector2.Distance(m.Position,OwnerPosition)>1.65f)
                m.MoveTo(Offset(OwnerPosition,-owner.Facing*1.05f,0f),3.8f,dt,owner);
            m.StrikeIn=target && m.Kind!=2 && Vector2.Distance(m.Position,At(target))<m.Width*.5f+.62f ? Mathf.Max(0f,partnerCooldown) : -1f;
            m.Place(m.Position,m.Face,(m.Position-previous).sqrMagnitude>.00001f);
        }

        internal void Strike(Vector2 point,float width,float depth,int damage,HitType type,Element element,bool familiar=false,bool ellipse=false)
        {
            var source=familiar?DamageSource.Summon:DamageSource.Skill;
            CombatEvents.Attack(owner,owner,source,.45f);
            foreach(var e in Enemy.AttackTargets.ToArray())
            {
                if(!e || !e.Alive || Mathf.Abs(e.X-point.x)>width || Mathf.Abs(e.Depth-point.y)>depth)continue;
                if(ellipse && new Vector2((e.X-point.x)/width,(e.Depth-point.y)/depth).sqrMagnitude>1f)continue;
                var result=DamageSystem.Deal(new DamagePacket {
                    attacker=owner,owner=owner,source=source,min=damage,max=damage+3,procCoef=.45f,element=element,
                    reaction=new HitInfo{type=type,dirX=e.X>=point.x?1f:-1f,knock=type==HitType.Down?6.5f:3f,
                        point=e.Center,shake=type==HitType.Down?.15f:.05f}
                },e);
                if(result.damage>0) MachineHits++;
            }
        }
        void Fire(Vector2 origin,Enemy target,int damage,Color color,bool familiar=false,bool bus=false)
        {
            MissilesFired++;
            var rocket=RhinoMachineMissile.Launch(this,origin,target,damage,color,familiar,bus);
            projectiles.Add(rocket);
        }
        internal void Forget(RhinoMachineMissile missile)=>projectiles.Remove(missile);
        internal static void Pulse(Vector2 at,Color color,float size)
        {
            if(!FxClip.Play("spell-flash",Floor.Point(at.x,at.y,.48f),Floor.Order(at.y)+12,width:size,tint:color,seconds:.3f,share:true))
                Fx.Spawn(SpriteFactory.Kind.Ring,Floor.Point(at.x,at.y,.48f),color,.21f,.28f,growTo:size,order:Floor.Order(at.y)+12);
        }
        void Explode(Machine v,float radius,int damage,Color color)
        {
            Explosions++;
            DrawExplosion(v.Position,radius,color,v.Kind,v.Face);
            LanWorld.VehicleBlast(v.Position,radius,color,v.Kind,v.Face);
            Strike(v.Position,radius,BlastRadii(v.Kind).y,damage,HitType.Down,v.Kind==2?Element.Life:Element.Fire,ellipse:v.Kind>=2);
        }
        /// face: the way the car faced (the 老爷车's blast starts from its own heap of parts).
        internal static void DrawExplosion(Vector2 point,float radius,Color color,int rideKind=-1,float face=1f)
        {
            if (rideKind == 2 || rideKind == 3)
            {
                var blast = rideKind == 3 ? RhinoFieldFx.BusOverload : RhinoFieldFx.ChemicalBurst;
                float width = radius * 2f;
                float height = rideKind == 3 ? width * 2f / 3f : width;
                // The blast event plays this once on each peer, including its sound and shake.
                RhinoFieldFx.Play(blast, Floor.Point(point.x,point.y,.68f), width, height, Floor.Order(point.y)+13, replicate:false);
            }
            else if (rideKind != 0 || !RoadsterBlast.Play(point,face))
            {
                Pulse(point,color,radius*1.15f);
                FxClip.Play("bomb-blast",Floor.Point(point.x,point.y,.3f),Floor.Order(point.y)+13,width:radius*1.3f,share:true);
            }
            GameAudio.Action(GameAudio.Cue.GroundSlam,point.x);
            GameFeel.Shake(.18f,.15f);
        }
        internal void Withdraw()
        {
            ClearVehicle(); if(partner!=null)partner.Dispose();partner=null;
            ClearFollowers();
            foreach(var rocket in projectiles.ToArray()) if(rocket) Destroy(rocket.gameObject);
            projectiles.Clear();
        }
        void OnDestroy() => Withdraw();

        sealed class Machine
        {
            internal readonly string Id;
            internal readonly int Kind;
            internal readonly GameObject Root;
            internal readonly SpriteRenderer Body;
            internal readonly float Width;
            internal readonly Sprite SeatHead;
            internal Vector2 Position;
            internal float Face;
            internal readonly float expiresAt, Lifetime;
            internal readonly bool Ride;
            /// The 老爷车 falling apart before it blows up (RhinoMachines.Lifetime).
            internal bool Breaking;
            const float FireFps=14f, BreakFps=12f;
            /// How long the break-apart plays: its frames once through, or nothing without the art.
            internal float BreakSeconds => RhinoRideArt.Has(Kind,RhinoRideArt.Break) ? RhinoRideArt.Frames(Kind,RhinoRideArt.Break).Length/BreakFps : 0f;
            internal int lastWarning=WarningSeconds+1;
            readonly Sprite rest;
            readonly Sprite[] walk;
            // PixelLab rides: frames with a ground pivot at their own pixel scale, plus the bus window foreground.
            readonly bool pixel;
            // The summon core's PixelLab 电子牛 (RhinoRideArt.Cow): idle and walk loops, and its butt played around each strike.
            readonly bool cow;
            readonly float cowPhase;
            /// Seconds to this summon's next strike while its target is in reach (its tick sets it every frame), else -1:
            /// the 电子牛 lowers its head over the last of it, and the butt itself plays from the strike on.
            internal float StrikeIn=-1f;
            const float CowFps=12f, CowIdleFps=8f, CowButtFps=14f;
            const int CowButtImpact=5;
            readonly SpriteRenderer front;
            readonly RoadsterGroundEels groundEels;
            internal string Motion=RhinoRideArt.Idle;
            internal float FiredAt=-10f;
            internal float Cooldown;   // a passive follower's own strike timer (RhinoMachines.Followers)
            string shown;
            float motionTime;
            float walkTime,kickedAt=-10f;
            internal Machine(string id,string type,int kind,float width,Vector2 position,float facing)
            {
                Id=id;Kind=kind;Width=width;Position=position;Face=facing;
                Ride=type=="ride";
                Lifetime=Ride && kind==0 ? RoadsterLifetime : MachineLifetime;
                expiresAt=Time.time+Lifetime;
                string key="rhino-machine-"+type+"-"+Slots[kind];
                Root=new GameObject(key);
                pixel=type=="ride" && RhinoRideArt.Frames(kind,RhinoRideArt.Idle)!=null;
                cow=type=="summon" && kind==0 && RhinoRideArt.Frames(RhinoRideArt.Cow,RhinoRideArt.Idle)!=null;
                if(cow) cowPhase=Random.value;   // the followers do not all breathe at once
                if(pixel || cow)
                {
                    Body=new GameObject("Body").AddComponent<SpriteRenderer>();
                    Body.transform.SetParent(Root.transform,false);
                    Body.sprite=RhinoRideArt.Frames(cow ? RhinoRideArt.Cow : kind,RhinoRideArt.Idle)[0];
                    if(pixel && kind==0) groundEels=new RoadsterGroundEels(Root.transform,position,facing);
                    if(pixel && RhinoRideArt.HasFront(kind))
                    {
                        front=new GameObject("Window front").AddComponent<SpriteRenderer>();
                        front.transform.SetParent(Body.transform,false);
                    }
                }
                else Body=GameSprites.World(Root.transform,"Body",key,Vector3.zero,width,Color.white,0,
                    SpriteFactory.Kind.Square,new Vector2(width,width*.6f));
                rest=Body.sprite;
                if(type=="summon") SeatHead=GameSprites.Get("rhino-seat-head-"+Slots[kind]);
                if(type=="summon" && kind!=2 && !cow)
                {
                    walk=new Sprite[8];
                    for(int i=0;i<walk.Length;i++)walk[i]=GameSprites.Get(key+"-walk-"+i);
                }
                Place(position,facing,false);
            }
            internal void MoveTo(Vector2 to,float speed,float dt,PlayerController player)
            {
                float dx=to.x-Position.x;if(Mathf.Abs(dx)>.04f)Face=Mathf.Sign(dx);
                Position=Vector2.MoveTowards(Position,to,speed*dt);
                Position.x=Mathf.Clamp(Position.x,player.minX,player.maxX);
                Position.y=Mathf.Clamp(Position.y,DepthBody.MinDepth,DepthBody.MaxDepth);
            }
            internal void Place(Vector2 position,float facing,bool moving)
            {
                Position=position;Face=facing;
                if(moving)walkTime+=Time.deltaTime;
                // PixelLab rides are sized by their art (RhinoRideArt) and drawn at the depth scale like the heroes.
                float depthScale=DepthBody.Scale(position.y);
                groundEels?.Place(position,facing,depthScale,Floor.Order(position.y)+6);
                if(pixel)PlayMotion();
                else if(cow)PlayCow(moving);
                else
                {
                    var pose=walk!=null && moving?walk[(int)(walkTime*12f)%walk.Length]:rest;
                    Body.sprite=pose?pose:rest;
                }
                float size=pixel||cow?depthScale:Width/rest.bounds.size.x;
                Body.transform.localScale=new Vector3(size*facing,size,1f);
                float bob=moving&&walk==null&&!pixel&&!cow?.018f*Mathf.Abs(Mathf.Sin(walkTime*22f)):0f;
                float lift=pixel||cow?0f:-Body.sprite.bounds.min.y*size;
                // the 电子牛's butt is in its frames; the hand-drawn machines are shoved forward and tipped instead
                float shove=cow?0f:Mathf.Clamp01(1f-(Time.time-kickedAt)*5f);
                Body.transform.position=Floor.Point(position.x+facing*shove*.12f,position.y,lift+bob);
                Body.transform.rotation=Quaternion.Euler(0,0,facing*shove*-6f);
                Body.sortingOrder=Floor.Order(position.y)+6;
                if(front){front.sortingOrder=Body.sortingOrder+2;front.color=Body.color;}
            }
            void PlayMotion()
            {
                if(Motion!=shown){shown=Motion;motionTime=0f;}
                motionTime+=Time.deltaTime;
                var frames=RhinoRideArt.Frames(Kind,Motion);
                // Fire plays once per shot and the break once to its last frame; the others loop.
                int index=Motion==RhinoRideArt.Fire ? Mathf.Min(frames.Length-1,(int)(motionTime*FireFps))
                        : Motion==RhinoRideArt.Break ? Mathf.Min(frames.Length-1,(int)(motionTime*BreakFps))
                        : (int)(motionTime*(Motion==RhinoRideArt.Idle?8f:12f))%frames.Length;
                if(groundEels!=null && Motion==RhinoRideArt.Drive) index=groundEels.WheelFrame(frames.Length);
                if(groundEels!=null && Motion==RhinoRideArt.Break) groundEels.GoUnder(motionTime*BreakFps/frames.Length);   // its eels go under as it falls apart
                Body.sprite=frames[index];
                if(front)front.sprite=RhinoRideArt.Frames(Kind,Motion,true)[index];
            }
            void PlayCow(bool moving)
            {
                var butt=RhinoRideArt.Frames(RhinoRideArt.Cow,RhinoRideArt.Attack);
                int after=(int)((Time.time-kickedAt)*CowButtFps);
                int before=StrikeIn>=0f ? (int)(StrikeIn*CowButtFps) : int.MaxValue;
                if(butt!=null && CowButtImpact+after<butt.Length) Body.sprite=butt[CowButtImpact+after];   // the butt, from the strike on
                else if(butt!=null && before<CowButtImpact-1) Body.sprite=butt[CowButtImpact-1-before];       // the head going down before it
                else
                {
                    var loop=RhinoRideArt.Frames(RhinoRideArt.Cow,moving ? RhinoRideArt.Move : RhinoRideArt.Idle);
                    Body.sprite=moving ? loop[(int)(walkTime*CowFps)%loop.Length] : loop[(int)((Time.time+cowPhase)*CowIdleFps)%loop.Length];
                }
            }
            internal void Kick()=>kickedAt=Time.time;
            internal void Dispose(){if(Root)Destroy(Root);}
        }
    }
}

