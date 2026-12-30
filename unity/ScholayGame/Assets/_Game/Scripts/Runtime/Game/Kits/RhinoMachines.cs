using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // One driver, one active vehicle and one active mechanical companion per rhino.
    // The 老爷车 (kind 0) is a 5-second platform: it creeps the way it was summoned, cannot be steered and carries one
    // hero, the rhino or a teammate, standing in its cockpit (turn and J only). The 酸液飞弹车 (kind 2, RhinoMachines.Truck) he
    // drives standing, the 扑翼机 (kind 1, RhinoMachines.Thopter) he flies standing; the 公交车 (kind 3, RhinoMachines.Bus) is a deck
    // everybody walks about on.
    [DefaultExecutionOrder(80)]
    internal sealed partial class RhinoMachines : MonoBehaviour
    {
        PlayerController owner;
        Machine vehicle, partner;
        bool driving, busSeeking, ownerExited;
        float cooldown;
        PlayerController passenger;
        // 老爷车: the hop of the hero getting in (x, depth, lift) and when it started; getting out is a hop in hopsOff
        Vector3 standFrom;
        float standAt = -10f;
        readonly List<Hop> hopsOff = new();
        readonly System.Collections.Generic.List<RhinoMachineMissile> projectiles = new();
        internal string VehicleId => vehicle?.Id;
        internal string PartnerId => partner?.Id;
        internal bool Driving => driving || owner && pilot == owner;
        internal bool BusSeeking => busSeeking;
        internal Vector2 VehiclePosition => vehicle != null ? vehicle.Position : Vector2.zero;
        /// Where one gets in: at the cab of those that have one, else by the middle.
        internal Vector2 BoardingPosition => vehicle == null ? Vector2.zero : HasCab(vehicle.Kind) ? Cab(vehicle) : vehicle.Position;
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
        /// In any of the rhino's cars: standing in one, or up on the 公交车's deck.
        internal static bool OnVehicle(PlayerController actor) => HidesActor(actor) || StandsOnVehicle(actor) || DeckUnder(actor);
        /// 12-21: the car or the summon cast as `id` is still out; its skill's cooldown waits for it (Skill.Lasting).
        internal static bool Out(PlayerController player, string id) =>
            player && player.TryGetComponent<RhinoMachines>(out var kit) && (kit.VehicleId == id || kit.PartnerId == id);
        /// 12-21: a move's damage grows with its skill level, read once when the machine comes out.
        float LevelPower(string id) => RunSkillTuning.Power(owner, id);
        static int Scaled(int damage, float power) => Mathf.RoundToInt(damage * power);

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
        /// The standing spot's offset from the car's centre as drawn at this depth: the car
        /// shrinks toward the back like the heroes (DepthBody.Scale), while positions stay in gameplay units.
        static float SeatAt(int kind,float depth) => RhinoRideArt.StandX(kind)*DepthBody.Scale(depth);
        /// 老爷车: how fast it creeps (world units a second) and the hops in and out of its cockpit.
        const float RoadsterSpeed = 1.2f, HopSeconds = .25f, HopArc = .5f;
        static readonly Color Chem = new Color32(139,239,77,255);
        static readonly Color Bus = new Color32(255,189,65,255);

        void Awake() => owner=GetComponent<PlayerController>();

        bool Seats(PlayerController actor) => (actor == owner && driving) || passenger == actor || OnDeck(actor) != null;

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
                // the 老爷车 takes one hero, anyone; the rhino drives the others, and the bus takes everybody
                bool canBoard = kit.vehicle.Kind==0 ? !kit.driving && !kit.passenger
                    : hero == actor || kit.vehicle.Kind==BusKind;
                bool deck = kit.vehicle.Kind==BusKind;
                bool truck = HasCab(kit.vehicle.Kind);   // boarded at its cab, once it stands
                if (!kit.StandsReady) continue;
                float dx = Mathf.Abs(actor.X - (truck ? kit.Cab(kit.vehicle).x : kit.vehicle.Position.x)), dy = Mathf.Abs(actor.Depth - kit.vehicle.Position.y);
                if (!canBoard || dx > (truck ? CabReach : deck ? DeckReach : kit.vehicle.Width * .5f + .85f) || dy > (deck ? DeckDeep : .70f)) continue;
                float distance = dx * dx + 3f * dy * dy;
                if (distance < best || (distance == best && hero == actor)) { closest = kit; best = distance; }
            }
            return closest;
        }

        internal static string InteractionHint(PlayerController actor)
        {
            var kit = InteractionTarget(actor);
            if (!kit) return null;
            if (kit.vehicle.Kind == BusKind && kit.OnDeck(actor) != null) return kit.DeckHint(actor);
            return kit.Seats(actor) && Time.time - kit.AboardSince(actor) > CapSeconds ? QuietHint : "F ";   // the F key cap alone (no words in play, the lead 12-18)
        }

        /// F still gets him out, but its cap is no longer drawn over him (NpcConversation): aboard, it shows for CapSeconds.
        internal const string QuietHint = "f";
        const float CapSeconds = 2f;
        float AboardSince(PlayerController actor) =>
            standAt;

        internal static void LeaveSeat(PlayerController actor)
        {
            OffDeckNow(actor);
            var kit = InteractionTarget(actor);
            if (!kit) return;
            if (kit.passenger == actor) kit.EjectPassenger();
            else if (kit.owner == actor) kit.Dismount();
        }

        /// He walks into another room alone (co-op, LanWorld.WalkAlone): off whatever he stands in, and a car of his own does not
        /// stay behind with the others; as when a whole room is left.
        internal static void LeaveRoom(PlayerController actor)
        {
            LeaveSeat(actor);
            if (!actor.TryGetComponent<RhinoMachines>(out var own) || own.vehicle == null) return;
            string id = own.vehicle.Breaking ? null : own.VehicleId;
            own.ClearVehicle();
            if (id != null && actor.Kit is RhinoKit moves) moves.Refund(id);   // as in a new room: called again at once
        }

        /// He is high up where J is batted down at them: in the 扑翼机, on the 公交车's deck, or on a friend's back. `over`: the drawing order that is
        /// over all of it; `to`: how far it reaches the way he faces.
        internal static bool BatsFromAbove(PlayerController actor, out int over, out float to)
        {
            if (actor && actor.ShootsFromSaddle(out over, out to)) return true;
            over = 0; to = 0f;
            var kit = DeckUnder(actor);
            if (!kit && !(actor && actor.TryGetComponent(out kit) && kit.driving && kit.vehicle is { Kind: Thopter })) return false;
            var v = kit.vehicle;
            if (v == null) return false;
            over = Floor.Order(v.Position.y) + (v.Kind == BusKind ? RhinoBus.Over : RhinoThopter.Over);
            to = v.Position.x + actor.Facing * v.Width * .5f * DepthBody.Scale(v.Position.y);
            return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Where he gets into the car that is out, for the checks that put him there (ShadowBench).
        internal static Vector2? CabOf(PlayerController player) =>
            player && player.TryGetComponent<RhinoMachines>(out var kit) && kit.vehicle != null ? kit.Cab(kit.vehicle) : null;
#endif

        internal static bool TryInteract(PlayerController actor)
        {
            var kit = InteractionTarget(actor);
            if (!kit) return false;
            if (kit.vehicle.Kind == BusKind) return kit.DeckInteract(actor);
            if (kit.passenger == actor) kit.EjectPassenger(true);
            else if (kit.driving && actor == kit.owner) kit.Dismount(true);
            else if (actor == kit.owner) kit.Mount();
            else { kit.passenger = actor; kit.StandUp(actor); }
            GameAudio.Action(GameAudio.Cue.Jump, actor.X);
            return true;
        }

        /// 空格+L cannot bring the car down now: he drives it already, or it is in use (somebody else aboard,
        /// on its way to blow up, being aimed, or being left before it blows).
        internal static bool RideBusy(PlayerController player) =>
            player && player.TryGetComponent<RhinoMachines>(out var kit) && kit.vehicle != null &&
            (kit.driving || kit.passenger || kit.deck.Count > 0 || kit.busSeeking || kit.evacuating || kit.aimingDetonation);

        // 空格+L (owner.ApexTrigger, also after the wind-up): the car comes down under him and he drops into the seat.
        // A parked car of the same kind is brought over, its time still running (30 s, the 老爷车 5 s); another kind is replaced. Any other
        // cast parks the car beside him as before.
        bool UseRide(string id,int kind)
        {
            bool landing = owner.ApexTrigger;
            if (vehicle != null)
            {
                if (driving) { GameAudio.Action(GameAudio.Cue.Denied, owner.X); return false; }
                if (passenger || deck.Count > 0 || busSeeking || evacuating || aimingDetonation)
                {
                    GameAudio.Action(GameAudio.Cue.Denied, owner.X);
                    return false;
                }
                if (vehicle.Id == id)
                {
                    if (!landing) { GameAudio.Action(GameAudio.Cue.Denied, owner.X); return false; }
                    vehicle.Place(LandingSpot(kind),owner.Facing,false);
                    roadsterFuseAt=-1f; roadsterOnEvade=kind==0;
                    LandIn();
                    return true;
                }
                ClearVehicle();
            }
            float width = RhinoRideArt.Width(kind);
            Vector2 parking = landing ? LandingSpot(kind) : HasCab(kind) || kind==BusKind ? TruckSpot(kind,owner.Facing) : Beside(OwnerPosition, owner.Facing * (width * .5f + .50f));
            vehicle = new Machine(id,"ride",kind,width,parking,owner.Facing,!landing,owner.GearFormScale) { Power = LevelPower(id) };
            NewTruck();
            if (kind==Thopter) NewThopter(!landing);
            if (kind==BusKind) NewBus(!landing);
            LanVisual.Track(vehicle.Root.transform);
            ownerExited=false; cooldown=.36f;
            roadsterFuseAt=-1f; roadsterOnEvade=landing && kind==0;
            if (landing) LandIn();
            return true;
        }

        /// Where the car stands so its seat is right under the hero.
        Vector2 LandingSpot(int kind) => kind==BusKind ? TruckHold(kind,OwnerPosition) : Offset(OwnerPosition,-SeatAt(kind,owner.Depth)*owner.Facing,0f);

        /// From the jump straight into the seat: the hop into the car starts at his feet in the air.
        void LandIn()
        {
            var feet = new Vector3(owner.X,owner.Depth,owner.Body.height);
            owner.EndJumpForSeat();
            if (vehicle.Kind==BusKind) BoardFrom(owner,feet.z);
            else Mount(feet);
            Pulse(vehicle.Position,Bus,1.4f);
        }

        bool UsePartner(string id,int kind)
        {
            if (partner != null && partner.Id==id) return false;   // no summon takes the wheel of his cars any more
            DismissPartner();
            var spot=SummonLegs.Beside(OwnerPosition,Offset(OwnerPosition,owner.Facing*(kind==1?1.6f:kind==3?2.4f:1.2f),.15f));
            partner=kind==0 ? NewCrab(id,spot,owner.Facing,LevelPower(id)) : new Machine(id,"summon",kind,0f,spot,owner.Facing) { Power = LevelPower(id), Cooldown = .2f };
            if (kind==1) partner.Frog=new FrogEngine(owner.assets,partner.Root.transform,partner.Body);
            if (kind==2) partner.Critter=new Critter(CannonArt,owner.assets,partner.Root.transform,partner.Body,1.5f);
            if (kind==3) partner.Woolly=new Woolly(owner.assets,partner.Root.transform,partner.Body);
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
            ownerExited=false;
            StandUp(owner,from);
        }
        void Dismount(bool hop = false)
        {
            if (!driving) return;
            driving=false;
            ownerExited=hop;
            trigger=false;
            if (vehicle!=null) StepOff(owner,vehicle.Kind==0 ? Behind(.38f) : TruckExit(),hop);
        }
        void EjectPassenger(bool hop = false)
        {
            var rider=passenger; passenger=null;
            if (vehicle!=null) StepOff(rider,Behind(.4f),hop);
            else RhinoSeatRider.Set(rider,this,false);
        }
        void ClearVehicle()
        {
            CancelDetonationAim();
            Dismount(); EjectPassenger();
            foreach (var hop in hopsOff) if (hop.actor) Land(hop.actor,hop.to);
            hopsOff.Clear();
            RhinoSeatRider.Set(owner,this,false);
            ClearDeck();
            if(vehicle!=null) vehicle.Dispose();
            vehicle=null; ownerExited=false; busSeeking=false;evacuating=false;
        }

        static Enemy Closest(Vector2 point,float range)
        {
            Enemy nearest=null; float distance=range*range;
            foreach(var target in Enemy.AttackTargets)
            {
                if(!target || !target.Alive || target.Cage)continue;
                float dx=target.X-point.x, dd=(target.Depth-point.y)*1.4f;
                float d=dx*dx+dd*dd;
                if(d<=distance){nearest=target;distance=d;}
            }
            return nearest;
        }
        static Vector2 At(Enemy enemy) => new Vector2(enemy.X,enemy.Depth);

        void LateUpdate()
        {
            bool fallen=owner && !owner.IsAlive;
            if(!owner || owner.Def?.id!="rhino" || fallen && vehicle is not { Kind: Truck }) { Destroy(this); return; }
            float dt=Time.deltaTime;
            if(dt<=0f || LanMenu.SoloPaused)return;
            if(fallen && (partner!=null || followers.Count>0)) { partner?.Dispose(); partner=null; ClearFollowers(); }   // his truck stays out its time where he fell out of it
            TickLifetimes();
            if(hopsOff.Count>0) TickHops();
            if(fallers.Count>0) TickFallers(dt);
            if(vehicle!=null) TickRide(dt);
            if(partner!=null) TickPartner(dt);
            if(followers.Count>0) TickFollowers(dt);
        }

        void TickRide(float dt)
        {
            var v=vehicle;
            if(v.Kind==0) TickRoadster(v,dt);
            else if(v.Kind==Truck) TickTruck(v,dt);
            else if(v.Kind==Thopter) TickThopter(v,dt);
            else TickBus(v,dt);
        }

        /// 老爷车: it creeps the way it was summoned whether anyone stands in it or not and bumps whatever is in its way;
        /// it stops once it falls apart (RhinoMachines.Lifetime). Its one rider rides along standing in the cockpit.
        SoundLoop engine;
        void TickRoadster(Machine v,float dt)
        {
            Vector2 previous=v.Position;
            if(!v.Breaking) v.Position=Offset(v.Position,v.Face*RoadsterSpeed*dt,0f);
            // judged by speed, not by the step: a frame's step is tiny at a high frame rate
            bool moving=dt>0f && (previous-v.Position).magnitude>RoadsterSpeed*dt*.5f;
            v.Motion=v.Breaking ? RhinoRideArt.Break : moving ? RhinoRideArt.Drive : RhinoRideArt.Idle;
            v.Place(v.Position,v.Face,moving);
            if(moving) engine.Tick(GameAudio.Cue.RoadsterLoop,v.Position.x); else engine.End(GameAudio.Cue.RoadsterLoop,v.Position.x);
            Enemy target=moving ? Closest(v.Position,16f) : null;
            if(target)
            {
                Vector2 nose=Offset(v.Position,v.Width*.34f*v.Face,0f);
                float reach=RhinoRideArt.Grow(v.Kind);   // a grown car rams with its longer front
                if((cooldown-=dt)<=0f && Mathf.Abs(target.X-nose.x)<.90f*reach && Mathf.Abs(target.Depth-nose.y)<.55f)
                {
                    Strike(nose,.95f*reach,.55f,Scaled(13,v.Power),HitType.Heavy,Element.None);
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
            RhinoSeatRider.Hop(actor,HopTime(vehicle.Kind));
            Carry(actor,vehicle);
        }

        /// The standing rider rides along with its feet on the cockpit floor (RhinoRideArt.Stand), at the car's depth and
        /// drawn size. The car is drawn over a hero at its own depth, so the door hides the legs.
        void Carry(PlayerController actor,Machine v)
        {
            float scale=DepthBody.Scale(v.Position.y);
            var seat=v.Thopter?.Seat ?? new Vector2(RhinoRideArt.StandX(v.Kind),RhinoRideArt.StandHeight(v.Kind)+(v.Truck?.Lift ?? 0f));
            // in the 扑翼机 he is a little nearer than it, between its hull and the near side of its pit, and drawn in the same place
            float depth=v.Position.y-(v.Thopter!=null ? RhinoThopter.RiderNearer : 0f);
            var spot=new Vector3(Offset(v.Position,seat.x*scale*v.Face,0f).x,depth,seat.y*scale+DepthBody.ScreenY(v.Position.y)-DepthBody.ScreenY(depth));
            float t=Mathf.Clamp01((Time.time-standAt)/HopTime(v.Kind));
            var at=Vector3.Lerp(standFrom,spot,t);
            actor.Body.x=at.x; actor.Body.depth=at.y; actor.Body.height=0f;
            actor.Body.seatLift=at.z+4f*t*(1f-t)*HopHeight(v.Kind);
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
            {
                hopsOff.Add(new Hop{actor=actor,from=new Vector3(actor.X,actor.Depth,actor.Body.seatLift),to=to,at=Time.time});
                RhinoSeatRider.Hop(actor,Mathf.Max(HopSeconds,actor.Body.seatLift*.16f));
            }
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
                float t=Mathf.Clamp01((Time.time-hop.at)/Mathf.Max(HopSeconds,hop.from.z*.16f));   // longer out of the air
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
            if(m.Frog!=null){TickFrog(m,dt);return;}
            if(m.Woolly!=null){TickWoolly(m,dt);return;}
            if(m.Kind==0)TickCrab(m,0,dt); else TickCannon(m,dt);
        }

        internal void Strike(Vector2 point,float width,float depth,int damage,HitType type,Element element,bool familiar=false,bool ellipse=false,StatusDef status=null,string move=null)
        {
            var source=familiar?DamageSource.Summon:DamageSource.Skill;
            CombatEvents.Attack(owner,owner,source,.45f);
            foreach(var e in Enemy.AttackTargets.ToArray())
            {
                if(!e || !e.Alive || Mathf.Abs(e.X-point.x)>width || Mathf.Abs(e.Depth-point.y)>depth)continue;
                if(ellipse && new Vector2((e.X-point.x)/width,(e.Depth-point.y)/depth).sqrMagnitude>1f)continue;
                var result=DamageSystem.Deal(new DamagePacket {
                    attacker=owner,owner=owner,source=source,min=damage,max=damage+3,procCoef=.45f,element=element,status=status,statusStacks=1,move=move??(familiar?PartnerId:VehicleId),
                    reaction=new HitInfo{type=type,dirX=e.X>=point.x?1f:-1f,knock=type==HitType.Down?6.5f:3f,
                        point=e.Center,shake=type==HitType.Down?.15f:.05f}
                },e);
                if(result.damage>0) MachineHits++;
                if(result.damage>0 && strikeHitch>0f) e.Hitch(strikeHitch);
            }
        }
        internal void Forget(RhinoMachineMissile missile)=>projectiles.Remove(missile);
        internal static void Pulse(Vector2 at,Color color,float size)
        {
            if(FxBurst.Flash(Floor.Point(at.x,at.y,.48f),Floor.Order(at.y)+12,size,color,share:true)) return;
            if(!FxClip.Play("spell-flash",Floor.Point(at.x,at.y,.48f),Floor.Order(at.y)+12,width:size,tint:color,seconds:.3f,share:true))
                Fx.Spawn(SpriteFactory.Kind.Ring,Floor.Point(at.x,at.y,.48f),color,.21f,.28f,growTo:size,order:Floor.Order(at.y)+12);
        }
        /// 主创 12-21「用旧的，只补光和震」: the 老爷车's blast keeps its own falling-apart blast (RoadsterBlast) and adds an
        /// orange flash of room light, a harder shake, a scorch on the floor that fades, and a short hold on whoever it hits.
        internal const float RoadsterHitch=.06f, RoadsterScorchHold=2.5f, RoadsterScorchFade=1.5f;
        static readonly Color RoadsterLight=new Color32(255,140,60,255);
        float strikeHitch;

        void Explode(Machine v,float radius,int damage,Color color)
        {
            Explosions++;
            if(v.Kind==0) engine.End(GameAudio.Cue.RoadsterLoop,v.Position.x,.08f);
            DrawExplosion(v.Position,radius,color,v.Kind,v.Face);
            LanWorld.VehicleBlast(v.Position,radius,color,v.Kind,v.Face);
            strikeHitch=v.Kind==0 ? RoadsterHitch : 0f;
            Strike(v.Position,radius,BlastRadii(v.Kind).y,Scaled(damage,v.Power),HitType.Down,v.Kind==2?Element.Life:Element.Fire,ellipse:v.Kind>=1,move:v.Id);
            strikeHitch=0f;
        }
        /// face: the way the car faced (the 老爷车's blast starts from its own heap of parts).
        internal static void DrawExplosion(Vector2 point,float radius,Color color,int rideKind=-1,float face=1f)
        {
            float drawn = DepthBody.Scale(point.y);
            // the bus blows up along its whole length: one head, the tanks in the middle, the other head
            if (rideKind == BusKind && RoadsterBlast.Play(point+new Vector2(-2.7f*drawn*face,.1f),-face))
            {
                RoadsterBlast.Play(point+new Vector2(.3f*drawn*face,0f),face,.12f,1);
                RoadsterBlast.Play(point+new Vector2(3f*drawn*face,.1f),face,.25f,1);
            }
            else if (HasCab(rideKind) && RoadsterBlast.Play(point+new Vector2(.5f*face,0f),face))
                RoadsterBlast.Play(point+new Vector2(-1.9f*DepthBody.Scale(point.y)*face,.12f),-face,.13f,1);   // then its acid tank at the back
            else if (rideKind == FrogBlastKind ? !FrogBlast.Play(point,face) : rideKind != 0 || !RoadsterBlast.Play(point,face))
            {
                Pulse(point,color,radius*1.15f);
                FxClip.Play("bomb-blast",Floor.Point(point.x,point.y,.3f),Floor.Order(point.y)+13,width:radius*1.3f,share:true);
            }
            GameAudio.Action(rideKind==FrogBlastKind ? GameAudio.Cue.FrogBurst : GameAudio.Cue.GroundSlam,point.x);
            if (rideKind == 0 || rideKind == BusKind || HasCab(rideKind)) { RoadsterAfterglow(point,radius); GameFeel.Shake(.3f,.28f); }
            else GameFeel.Shake(.18f,.15f);
        }

        /// The 老爷车 blast's light and scorch. Runs on every peer with the blast (the light is local to each); the scorch
        /// is a tracked SkillFx, so the host's copy reaches the guests and a guest does not add its own.
        static void RoadsterAfterglow(Vector2 point,float radius)
        {
            SkillFx.Flash(Floor.Point(point.x,point.y,.5f),RoadsterLight,radius+3f,2.4f,.7f,peakAt:.1f);
            if (LanSession.Active && !LanWorld.HostWorld) return;
            // a soot oval on the floor, drawn at the blast's size (roadster-scorch: the centre of the lava's image2 soot,
            // magma-scorch, thickened); like every SkillFx layer it plays at its own size
            SkillFx.Play("roadster-scorch",Floor.Point(point.x,point.y),-16,hold:RoadsterScorchHold,fade:RoadsterScorchFade);
        }
        internal void Withdraw()
        {
            ClearVehicle(); if(partner!=null)partner.Dispose();partner=null;
            ClearFollowers(); LandFallers();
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
            internal Vector2 Position;
            internal float Face;
            internal readonly float expiresAt, Lifetime;
            internal readonly bool Ride;
            /// The 老爷车 falling apart before it blows up (RhinoMachines.Lifetime).
            internal bool Breaking;
            const float BreakFps=12f;
            /// How long the break-apart plays: its frames once through, or nothing without the art.
            internal float BreakSeconds => RhinoRideArt.Has(Kind,RhinoRideArt.Break) ? RhinoRideArt.Frames(Kind,RhinoRideArt.Break).Length/BreakFps : 0f;
            internal int lastWarning=WarningSeconds+1;
            readonly Sprite rest;
            // PixelLab rides: frames with a ground pivot at their own pixel scale.
            readonly bool pixel;
            /// 蛙腿发动机 (RhinoMachines.Frog): it moves and draws itself.
            internal FrogEngine Frog;
            /// 撞角披毛犀 (RhinoMachines.Woolly): likewise.
            internal Woolly Woolly;
            /// 电子寄居蟹 and 发酵炮 (RhinoMachines.Crab): likewise.
            internal Critter Critter;
            readonly RoadsterGroundEels groundEels;
            /// The three put together from their parts; the other machines are one drawing (Body).
            internal readonly AcidTruckRig Truck;
            internal readonly RhinoThopter Thopter;
            internal readonly RhinoBus Bus;
            readonly FloorShade shade;   // the 老爷车's
            internal FloorShade Shade => Truck?.Shadow ?? Thopter?.Shadow ?? Bus?.Shadow ?? shade;
            internal string Motion=RhinoRideArt.Idle;
            internal float Cooldown;   // 寄居蟹's and 发酵炮's time to the next strike
            /// Its move's level power (RunSkillTuning.Power), taken when it came out; every hit it deals is times this.
            internal float Power=1f;
            string shown;
            float motionTime;
            float walkTime;
            internal Machine(string id,string type,int kind,float width,Vector2 position,float facing,bool falls=false,float longer=1f)
            {
                Id=id;Kind=kind;Width=width;Position=position;Face=facing;
                Ride=type=="ride";
                Lifetime=!Ride ? SummonLifetime : (kind==0 ? RoadsterLifetime : MachineLifetime)*longer;
                expiresAt=Time.time+Lifetime;
                string key="rhino-machine-"+type+"-"+Slots[kind];
                Root=new GameObject(key);
                if(Ride && kind==RhinoMachines.Truck)
                {
                    Truck=new AcidTruckRig(Root.transform,facing,falls);
                    Body=Truck.Body;
                    Truck.Place(position,facing,Vector2.zero,0f,Tubes,Color.white,0f);
                    return;
                }
                if(Ride && kind==RhinoMachines.Thopter)
                {
                    Thopter=new RhinoThopter(Root.transform);
                    Body=Thopter.Body;
                    Thopter.Place(position,facing,falls ? ArriveFrom : 0f,falls ? 1f : 0f,0f,Vector2.zero,0f,false,0f,Color.white,0f);
                    return;
                }
                if(Ride && kind==BusKind)
                {
                    Bus=new RhinoBus(Root.transform);
                    Body=Bus.Body;
                    Bus.Place(position,falls ? BusFrom : 0f,0f,0f,1f,0,Color.white,0f);
                    return;
                }
                pixel=type=="ride" && RhinoRideArt.Frames(kind,RhinoRideArt.Idle)!=null;
                if(pixel || !Ride)
                {
                    Body=new GameObject("Body").AddComponent<SpriteRenderer>();
                    Body.transform.SetParent(Root.transform,false);
                    if(pixel) Body.sprite=RhinoRideArt.Frames(kind,RhinoRideArt.Idle)[0];   // a summon draws itself
                    if(pixel && kind==0) groundEels=new RoadsterGroundEels(Root.transform,position,facing);
                }
                else Body=GameSprites.World(Root.transform,"Body",key,Vector3.zero,width,Color.white,0,
                    SpriteFactory.Kind.Square,new Vector2(width,width*.6f));
                rest=Body.sprite;
                RoomStand.Dress(Body);
                if(pixel){shade=FloorShade.New(Root.transform,"Shade");shade.Parts.Add(Body);}
                Place(position,facing,false);
            }
            /// A summon on its own feet: round the fences and water of a painted place.
            SummonLegs legs;
            internal void WalkTo(Vector2 to,float speed,float dt,PlayerController player)
            {
                var at=Position;
                var aim=Way(ref at,to,player);
                Position=at;
                MoveTo(aim,speed,dt,player);
            }
            /// The next point on the way to `to`; `at` changes only when it has to be beside its master again.
            internal Vector2 Way(ref Vector2 at,Vector2 to,PlayerController player) =>
                (legs??=new SummonLegs()).Aim(ref at,to,new Vector2(player.X,player.Depth));
            internal void MoveTo(Vector2 to,float speed,float dt,PlayerController player)
            {
                float dx=to.x-Position.x;if(Mathf.Abs(dx)>.04f)Face=Mathf.Sign(dx);
                var was=Position;
                Position=Vector2.MoveTowards(Position,to,speed*dt);
                if(RoomSpace.Walk!=null)Position=RoomSpace.Walk.Free(was.x,was.y)?RoomSpace.Walk.Slide(was,Position):RoomSpace.Walk.Nearest(Position);
                Position.x=Mathf.Clamp(Position.x,player.minX,player.maxX);
                Position.y=Mathf.Clamp(Position.y,DepthBody.MinDepth,DepthBody.MaxDepth);
            }
            internal void Place(Vector2 position,float facing,bool moving)
            {
                Position=position;Face=facing;
                if(Truck!=null || Thopter!=null || Bus!=null)return;   // RhinoMachines.Truck, .Thopter and .Bus place their parts
                if(!Ride)return;
                if(moving)walkTime+=Time.deltaTime;
                // PixelLab rides are sized by their art (RhinoRideArt) and drawn at the depth scale like the heroes.
                float depthScale=DepthBody.Scale(position.y);
                groundEels?.Place(position,facing,depthScale,Floor.Order(position.y)+6);
                if(pixel)PlayMotion();
                else Body.sprite=rest;
                float size=pixel?depthScale:Width/rest.bounds.size.x;
                Body.transform.localScale=new Vector3(size*facing,size,1f);
                float bob=moving&&!pixel?.018f*Mathf.Abs(Mathf.Sin(walkTime*22f)):0f;
                float lift=pixel?0f:-Body.sprite.bounds.min.y*size;
                Body.transform.position=Floor.Point(position.x,position.y,lift+bob);
                Body.sortingOrder=Floor.Order(position.y)+6;
                if(shade)shade.Say(Floor.Point(position.x,position.y),0f,Width*.95f*depthScale,.13f,0f);
            }
            void PlayMotion()
            {
                if(Motion!=shown){shown=Motion;motionTime=0f;}
                motionTime+=Time.deltaTime;
                var frames=RhinoRideArt.Frames(Kind,Motion);
                // The break plays once to its last frame; the others loop.
                int index=Motion==RhinoRideArt.Break ? Mathf.Min(frames.Length-1,(int)(motionTime*BreakFps))
                        : (int)(motionTime*(Motion==RhinoRideArt.Idle?8f:12f))%frames.Length;
                if(groundEels!=null && Motion==RhinoRideArt.Drive) index=groundEels.WheelFrame(frames.Length);
                if(groundEels!=null && Motion==RhinoRideArt.Break) groundEels.GoUnder(motionTime*BreakFps/frames.Length);   // its eels go under as it falls apart
                Body.sprite=frames[index];
            }
            /// Keeps the Root on the floor under it (a follower's fuse blasts where its Root stands); before Place, which
            /// sets the drawn body's own world position.
            internal void Pin(){if(Root)Root.transform.position=Floor.Point(Position.x,Position.y);}
            internal void Dispose(){if(Root)Destroy(Root,(Truck!=null || Thopter!=null || Bus!=null) && Breaking ? TruckGone : 0f);}   // their heap goes in the flash of its own blast
        }
    }
}

