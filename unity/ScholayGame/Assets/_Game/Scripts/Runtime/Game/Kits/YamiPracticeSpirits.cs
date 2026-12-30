using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class YamiPracticeCombat
    {
        /// A card form, or the arrow that carries her to it, stands in for her: co-op guests hide their copy of her too.
        internal bool Concealed { get; private set; }
        void HideArcher()
        {
            Concealed=true;
            foreach(var sr in p.View.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if(sr.forceRenderingOff) continue;
                sr.forceRenderingOff=true; hidden.Add(sr);
            }
        }
        void ShowArcher()
        {
            Concealed=false;
            foreach(var sr in hidden) if(sr) sr.forceRenderingOff=false;
            hidden.Clear();
        }

        int travelSlot=-1;   // the card whose arrow is carrying her to its form
        internal const float CardReach=6f;   // 主创 12-21: how far ahead a card's arrow flies when it meets nothing
        /// The arrow of the last card: where it stopped, and the enemy it met on the way (null: it flew its whole way).
        internal Vector2 LastCardLanding { get; private set; }
        internal Enemy LastCardMet { get; private set; }

        // 梅花 K, 红桃 K, 黑桃 K (主创 12-21): no aiming. The card's arrow flies a fixed way ahead along her facing, carrying
        // her; if it meets an enemy on the way she lands there early, and either way she takes the form where it stops.
        IEnumerator CardTravel(int slot)
        {
            performing=true; travelSlot=slot;
            float facing=p.Facing;
            var origin=At;
            var end=Clamp(origin+Vector2.right*facing*CardReach);
            var from = p.YamiCardReleasePose(facing);
            var arrow=GameSprites.World(effects,"化形箭","shot-arrow",from,.75f,Gold,p.Body.SortingOrder+8,SpriteFactory.Kind.Bullet,new Vector2(.65f,.12f));
            LanVisual.Track(arrow);
            if(facing<0f) arrow.transform.right=Vector3.left;
            ShotTrail.Follow(arrow);
            Sound(GameAudio.Cue.Shot);
            float seconds=Mathf.Max(.12f,Mathf.Abs(end.x-origin.x)/CardReach*.34f);
            var destination=end;
            Enemy met=null;
            float prevX=origin.x;
            for(float t=0;p.IsAlive;t=Mathf.Min(1f,t+Time.deltaTime/seconds))
            {
                var pos=Vector2.Lerp(origin,end,t);
                // the first enemy on the arrow's way since the last frame stops it there
                float lo=Mathf.Min(prevX,pos.x), hi=Mathf.Max(prevX,pos.x);
                foreach(var e in Enemy.AttackTargets)
                {
                    if(!Valid(e) || e.Cage || Mathf.Abs(e.Depth-origin.y)>.45f) continue;
                    if(e.X+e.halfWidth+.15f<lo || e.X-e.halfWidth-.15f>hi) continue;
                    if(!met || Mathf.Abs(e.X-origin.x)<Mathf.Abs(met.X-origin.x)) met=e;
                }
                if(met)
                {   // she lands on her side of it
                    destination=Clamp(new Vector2(met.X-facing*(met.halfWidth+.2f),origin.y));
                    pos=destination; t=1f;
                }
                prevX=pos.x;
                var to=Floor.Point(pos.x,pos.y,.07f);
                arrow.transform.position=Vector3.Lerp(from,to,t)+Vector3.up*(1.2f*t*(1f-t));
                Vector3 tangent=to-from+Vector3.up*(1.2f-2.4f*t);
                if(tangent.sqrMagnitude>.0001f) arrow.transform.right=tangent;
                arrow.sortingOrder=Floor.Order(pos.y)+8;
                if(t>0f && hidden.Count==0) HideArcher();
                if(t>=1f) break;
                yield return null;
            }
            LastCardLanding=destination; LastCardMet=met;
            LanVisual.End(arrow); Destroy(arrow.gameObject); performing=false; travelSlot=-1; ShowArcher();
            if(!p.IsAlive) yield break;
            p.Teleport(destination.x,destination.y,facing);
            BeginForm(slot);
        }

        void BeginForm(int slot)
        {
            float height=p.Body.height;
            EndForm(); StopTurning(); form=slot; ResetMoves(); formFull=(slot==3?15f:10f)*p.GearFormScale; formTime=slot==0?.78f:formFull;
            formPower=PowerOf(0,slot);
            p.Teleport(p.X,p.Depth,p.Facing);
            diveFrom=slot==0 ? height : 0f;   // 空格+L at the jump's peak: the archerfish dives from there
            p.Body.height=diveFrom; p.Body.Sync();
            fieldBeat=jumpSpeed=0; start=At;
            HideArcher();
            var color=slot switch {0=>Water,1=>Gold,2=>Ember,_=>Frost};
            formVisual=new GameObject(FormNames[slot]).AddComponent<SpriteRenderer>();
            formVisual.transform.SetParent(effects,false);
            RoomStand.Dress(formVisual);
            LanVisual.Track(formVisual);   // co-op guests draw the form too; they find its frames by name (ResolveSprite)
            gait=0f; mountAttackAt=mountHurtAt=kneelAt=rescueAt=mountLandedAt=float.NegativeInfinity; turned=0f; mountBlow=true; formHits=p.HitsTaken;
            carried.Clear();
            if(TwoLegged) { BeginTwoLegged(); PlaceTwoLegged(); } else PlaceForm(0f); Pulse(p.Center,color,1.6f);
            Sound(TwoLegged ? slot==1 ? GameAudio.Cue.CraneChange : GameAudio.Cue.MantisChange : GameAudio.Cue.Magic);
        }

        void EndForm()
        {
            LetFly();
            if(rider) Dismount();
            if(formVisual) { LanVisual.End(formVisual); Destroy(formVisual.gameObject); }
            formVisual=null; DropReins();
            if(form>=0 && !TwoLegged && p) { p.Body.height=0; p.Body.Sync(); }   // on two legs a jump is her own and goes on
            form=divedFrom=-1; flickShare=-1f; barLift=0f; if(p && p.View) p.View.chargeLift=0f;
            ShowArcher();
        }

        float diveFrom, formPower=1f;
        int FormDamage(int damage) => Mathf.RoundToInt(damage*formPower);
        float burrowRipple;
        const float BurrowHold=.4f;   // the archerfish's formTime held under the floor while 空中 L is held
        readonly HashSet<PlayerController> carried = new();   // who has been on the giraffe's back in this form
        void FormControls(float dt,Vector2 move,bool jump,bool melee)
        {
            p.CancelRangedInput();
            Vector2 previous=At;
            float previousTime=formTime;
            formTime-=dt;
            if(form==0)
            {
                // 空中 L held (PlayerController.AirEvade): she stays under the floor at BurrowHold and the arrows steer her
                if(p.Evading && p.EvadeHeld && previousTime<=BurrowHold && formTime<BurrowHold)
                {
                    formTime=previousTime;
                    Vector2 steer=p.EvadeSteer;
                    if(Mathf.Abs(steer.x)>.15f && Mathf.Sign(steer.x)!=Mathf.Sign(p.Facing)) { start.x=2f*p.X-start.x; p.Face(steer.x); }   // turn in place
                    start=Clamp(start+new Vector2(steer.x,steer.y*.6f)*PlayerController.EvadeBurrowSpeed*dt);
                    p.Body.depth=start.y;
                    if(Time.time>=burrowRipple){ Pulse(p.Body.GroundPoint,Water,.7f); burrowRipple=Time.time+.3f; }   // where she swims
                }
                p.Body.x=Clamp(start+Vector2.right*p.Facing*3.3f*Mathf.Clamp01((.78f-formTime)/.62f)).x;
                if(formVisual.enabled==Submerged) GameAudio.Action(Submerged ? GameAudio.Cue.FishFloat : GameAudio.Cue.FishOut,p.X,Submerged ? .8f : 1f);   // in, and out again
                if(formVisual.enabled && Submerged) LanVisual.End(formVisual);   // under the floor: off the guests' screens at once
                formVisual.enabled=!Submerged;
                if(previousTime>.58f && formTime<=.58f) Pulse(p.Body.GroundPoint,Water,1.1f);
                if(formTime<.25f && fieldBeat==0f)
                {
                    fieldBeat=1; Area(At,1.05f,.68f,FormDamage(36),HitType.Launch,Element.Ice);
                    FxClip.Play("water-splash",Floor.Point(p.X,p.Depth),p.Body.SortingOrder+4,width:2.1f,share:true);
                    for(int i=-3;i<=3;i++)
                        LanVisual.Track(Fx.Spawn(SpriteFactory.Kind.Circle,Floor.Point(p.X,p.Depth,.1f),i%2==0?Water:Color.white,
                            .33f,.16f,new Vector2(i*.69f,7.4f-Mathf.Abs(i)*.84f),16f,.035f,order:p.Body.SortingOrder+4));
                    Pulse(p.Body.GroundPoint,Water,1.6f);
                }
                float dive=Mathf.Clamp01((.78f-formTime)/.2f);   // forward and down into the floor, gathering speed
                p.Body.height=formTime>.58f ? diveFrom*(1f-dive*dive) : formTime<.2f?Mathf.Sin(Mathf.PI*Mathf.Clamp01(formTime/.2f))*.68f:0;
            }
            else
            {
                if(Mathf.Abs(move.x)>.15f) p.Face(move.x);
                melee=HoldMoves(dt,melee);   // J and K held at the gallop (YamiFormMoves.cs)
                float speed=Gallop(dt,move);
                Vector2 pos=Clamp(At+new Vector2(move.x*speed,move.y*speed*.57f)*dt);
                p.Body.x=pos.x; p.Body.depth=pos.y;
                if(jump && p.Body.height<=.01f) jumpSpeed=7.4f;
                jumpSpeed-=dt*23f; p.Body.height=Mathf.Max(0,p.Body.height+jumpSpeed*dt); if(p.Body.height==0f) jumpSpeed=0f;
                // K: the giraffe swings its neck, about as hard as her own K strike
                if(melee && Time.time-mountAttackAt>=MountMotion[form][5]*AttackSeconds[form])
                {
                    mountAttackAt=Time.time; mountBlow=false;
                    GameAudio.Action(GameAudio.Cue.GiraffeNeck,p.X,1f,.18f);
                }
                if(!mountBlow && Time.time-mountAttackAt>=SwingHit) { mountBlow=true; MountBlow(); }
                if(form==3 && (fieldBeat-=dt)<=0)
                {   // a fallen friend beside her gets up again (its ring of frost is the wave under K now, 主创 12-24)
                    fieldBeat=.45f;
                    foreach(var ally in p.Level.Heroes)
                        if(ally && ally.gameObject.activeInHierarchy && ally!=p && !ally.IsAlive && Near(ally)) { ally.Revive(); rescueAt=Time.time; Pulse(ally.Center,Frost,1.55f); }
                }
            }
            covered=Vector2.Distance(previous,At); p.Body.Sync(); PlaceForm(covered);
            // not while a skill winds up: it may be the card that turns her back (Cast), which must still find her in the form
            if(formTime<=0 && p.CastingSkill==null) { if(form==0 && Resurface()) return; int was=form; EndForm(); if(was==3) TurnBack(was); }
        }
        /// Knocked down in the form: she falls and gets up like any hero (PlayerController.DownTick), the beast's picture with
        /// her. Until 12-23 the fall never ran in a form, which left her untouchable for the rest of it.
        void FormDown(float dt)
        {
            p.CancelRangedInput(); formTime-=dt; jumpSpeed=0f; mountBlow=true; DropMoves();
            PlaceForm(0f);
        }
        void MountBlow()
        {
            float reach=p.MeleeReach(0);
            foreach(var e in Enemy.AttackTargets.ToArray())
            {
                if(!Valid(e)) continue;
                float ahead=(e.X-p.X)*p.Facing;
                if(ahead<-.3f || ahead>reach || Mathf.Abs(e.Depth-p.Depth)>.55f || Mathf.Abs(e.Height-p.Body.height)>1.9f) continue;
                Deal(e,FormDamage(p.Def.meleeDamage),HitType.Heavy,source:DamageSource.Melee);
            }
        }
        bool Near(PlayerController actor) => Mathf.Abs(actor.X-p.X)<1.75f && Mathf.Abs(actor.Depth-p.Depth)<.85f;
        PlayerController NearbyPassenger()
        {
            PlayerController best=null; float nearest=float.PositiveInfinity;
            foreach(var hero in p.Level.Heroes)
            {
                if(hero==p || !PlayerController.CanSit(p,hero) || !Near(hero)) continue;
                float d=(At-new Vector2(hero.X,hero.Depth)).sqrMagnitude;
                if(d<nearest) {nearest=d;best=hero;}
            }
            return best;
        }
        static YamiPracticeCombat MountFor(PlayerController actor)
        {
            if(!actor || !actor.IsAlive || !actor.Level) return null;
            foreach(var hero in actor.Level.Heroes)
                if(hero && hero.Kit is YamiKit kit && kit.Practice && kit.Practice.form==3)
                {
                    var mount=kit.Practice;
                    if(mount.rider==actor || (actor==hero && (mount.rider || mount.NearbyPassenger())) ||
                        (!mount.rider && actor!=hero && PlayerController.CanSit(hero,actor) && mount.Near(actor))) return mount;
                }
            return null;
        }
        internal static string RideHint(PlayerController actor)
        {
            var mount=MountFor(actor);
            return mount?"E ":null;   // the key cap alone (no words in play, the lead 12-18); NpcConversation shows it as F
        }
        internal static bool TryRide(PlayerController actor)
        {
            var mount=MountFor(actor); if(!mount) return false;
            mount.kneelAt=Time.time;   // it kneels for them getting on or off
            if(mount.rider) mount.Dismount();
            else
            {
                mount.rider=actor==mount.p?mount.NearbyPassenger():actor;
                if(!mount.rider) return false;
                if(mount.carried.Add(mount.rider))
                {   // it heals each of them once in one form (总台 12-24): off with a jump and on again heals nobody
                    ((ICombatant)mount.rider).Heal(Mathf.Max(1,mount.rider.maxHp/4));
                    mount.Pulse(mount.rider.Center,Leaf,1.4f);
                }
                mount.PlaceRider();
            }
            return true;
        }
        /// They leap off its back by themselves (PlayerController.LeapOff): it does not kneel, and they are not put down beside it.
        internal static bool LetGo(PlayerController actor)
        {
            foreach(var hero in actor.Level.Heroes)
                if(hero && hero.Kit is YamiKit kit && kit.Practice && kit.Practice.rider==actor) { kit.Practice.rider=null; return true; }
            return false;
        }
        /// Whoever is on her back gets down where she stands (PlayerController.PartSaddle).
        internal void SetDown() { if(rider) Dismount(); }
        void LateUpdate()
        {
            if(turning) PlaceTurning();
            if(TwoLegged && p && formVisual) PlaceTwoLegged();
            PlaceDarts();
            if(rider)
            {
                if(p && p.IsAlive && rider.IsAlive && rider.gameObject.activeInHierarchy && form==3) PlaceRider();
                else Dismount();
            }
            if(rider || reinLight>0) PlaceReins(rider);
        }
        void PlaceRider()
        {
            GiraffeSaddle.Place(rider,p,formFrame,p.Facing,p.Body.height,Galloping);
        }
        void Dismount()
        {
            if(!rider) return;
            rider.Body.seatLift=0;
            if(p) {var pos=Clamp(At+Vector2.left*p.Facing*1.3f); rider.Body.x=pos.x; rider.Body.depth=pos.y; }
            rider.Body.Sync(); rider=null;
        }
    }
}
