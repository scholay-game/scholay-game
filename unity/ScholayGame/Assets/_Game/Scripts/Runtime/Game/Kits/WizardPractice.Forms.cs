using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 元素之灵's time left (土、火之灵 13 s, 木之灵 14 s) is the bar over her head, one green lamp that drains and blinks
    // red in the last 3 seconds (ITimedForm, PlayerController.Meter). The water spirit's dive is over in about a second
    // and shows none.
    internal sealed partial class WizardPractice : ITimedForm
    {
        const float FormBarFrom = 2f;
        static readonly string[] SpiritNames = { "水之灵", "土之灵", "火之灵", "木之灵" };
        public bool FormActive => form.HasValue && formEnd - formStart >= FormBarFrom;
        public float FormSecondsLeft => form.HasValue ? Mathf.Max(0f, formEnd - Time.time) : 0f;
        public float FormSeconds => formEnd - formStart;
        public string FormName => form.HasValue && (int)form.Value < SpiritNames.Length ? SpiritNames[(int)form.Value] : "";
        public string FormGuide => form.HasValue ? PlayMoves.Relie(form.Value) : null;

        WizardSpell? form;
        const int WoodStakes=3;
        const float WoodAppears=.42f, WoodLands=1.04f;
        float formStart,formEnd,formFacing,nextSpike,windupAt,contactAt,hurtAt,stampAt;
        float formPower=1f;   // the spirit's level power, taken when it is cast (主创 12-21)
        int formHits;   // her HitsTaken when the form last looked: a hit since then makes the spirit flinch
        int punches, shotsSeen;      // K's blows in a row (every second one is the other fist); her ShotsFired when the form last looked
        bool smashDown;              // … and it is on the floor again: the next jump is only a jump
        bool smashing;               // this K was pressed in the air: both fists come down
        float shotAt, landedAt;
        float diveFrom;   // 空格+L at the jump's peak: the water spirit dives from this height into the floor
        bool bite;
        SpriteRenderer shape;
        Sprite[] formFrames;
        readonly List<SpriteRenderer> concealed=new();
        GateState woodGate;
        PlayerController rider;
        static readonly string[] Forms={"anglerfish","stone-golem","lava-beast","vine-unicorn"};
        // The spirits are drawn at the heroes' density (100 pixels a unit, point filter), 1:1, from one sheet each that
        // holds their motions one after another (PixelLab; all four drawn anew 12-24, scripts/cut_cards.py):
        //   水之灵 (relie-water-spirit): 0–5 the small fish going nose first into the floor, 6–8 the lamp of the giant one
        //   standing out of it, 9–16 the giant fish: bursting out, jaws open 11–13, shut 14–15, going back in.
        //   土之灵 (relie-stone-golem-hd): 0–7 idle, 8–15 walk, 16–24 punch, 25–33 flinch.
        //   火之灵 (relie-lava-beast-hd): 0–8 rising out of its lava, 9–16 idle, 17–24 walk, 25–33 punch, 34–42 flinch.
        //   木之灵 (relie-vine-unicorn-hd): 0–8 the leap out of the door, 9–16 idle, 17–24 trot, 25–33 rearing and
        //   stamping (as its vines go up), 34–42 flinch.
        // A punch: 1–3 winding up, 4 the fist lands, 5–6 held out, 7–8 back. Forms names the old four-pose sheets.
        static readonly string[] PixelForms={"water-spirit","stone-golem-hd","lava-beast-hd","vine-unicorn-hd"};
        // where each motion starts in the sheet: the way in (rise or leap; -1 none), idle, walk, attack, flinch
        static readonly int[][] FormMotion={null,new[]{-1,0,8,16,25},new[]{0,9,17,25,34},new[]{0,9,17,25,34}};
        // Their second sheets (scripts/cut_cards.py), counted on from the first sheet's last frame: earth climbs out of
        // rubble and all three fall back to it (rubble, a lava pool, loose vines); the second fist, laid out like the first;
        // the two-fisted smash (0–2 up, 3 down, 4–6 rising from it); a jump (take-off, up, top, falling, near the floor, landed);
        // her J (earth: hands thrown open, back, and at the sheet's end the boulder lifted while she charges; fire: 0–1 swelling, 2–4 jaws open, 5 shut); down (3 thrown back, 5 lying, 4 up);
        // 木之灵's run: 4 pawing and dipping its horn, 8 at the gallop, 4 braking; and 5 of its vines going out (not used since 12-24).
        static readonly string[] MoreForms={null,"stone-golem-more","lava-beast-more","vine-unicorn-more"};
        sealed class More { internal int In=-1,Out,Punch2,Smash,Air,Shot=-1,Down,Lift,Ram,Gallop,Brake; }
        static readonly More[] Mores={null,
            new(){In=34,Out=42,Punch2=50,Smash=59,Air=66,Shot=72,Down=74,Lift=86},
            new(){Out=43,Punch2=51,Smash=60,Air=67,Shot=73,Down=79},
            new(){Out=43,Air=51,Down=57,Ram=69,Gallop=73,Brake=81,Shot=85}};
        const float RiseSeconds=.48f, CrumbleSeconds=.56f;
        // 木之灵's saddle, the moss on its back, in every frame of its two sheets, pixels from its feet (scripts/giraffe_seat.py --wood): a rider sits there
        static readonly sbyte[] WoodSeatX={-12,-27,-27,-22,-5,10,22,26,-11,-12,-11,-11,-10,-11,-11,-11,-11,-12,-11,-13,-12,-12,-12,-11,-12,-12,-50,-58,-63,-63,-1,-1,-5,-12,
            -12,-14,-32,-43,-46,-32,-16,-12,-11,-12,-15,-15,6,-20,-19,-5,-5,-15,-9,-7,0,9,2,-4,-9,-10,-5,-5,2,2,2,3,5,3,-7,-12,-21,-29,-17,-9,
            -2,8,15,17,10,4,-3,-4,-9,-16,-14,-15,22,23,13,-3};
        static readonly byte[] WoodSeatY={110,104,104,123,118,110,138,135,110,110,109,109,108,108,109,109,110,110,112,116,117,116,114,111,110,110,159,166,170,170,105,105,
            107,110,110,110,110,110,111,110,110,110,110,114,88,88,34,42,19,20,20,119,137,119,118,158,125,123,116,115,111,111,69,69,69,70,73,
            81,101,110,113,110,105,105,105,108,110,108,110,108,107,94,101,106,111,109,107,107,107,109};
        // It is drawn twice the size of the others (主创 12-24): its two sheets are cut like theirs and shown at 50 pixels a unit.
        // Its rider stays his own size. What it does: WizardPractice.Knight.cs.
        const float WoodPixels=50f;
        /// Its drawing order over its place on the floor: under whoever rides it, as the giraffe is (a rider's own is about 4).
        int BeastOrder => rider ? 0 : 10;
        static readonly Saddle WoodSaddle=new(WoodSeatX.Length,f=>new Vector2(WoodSeatX[f],WoodSeatY[f]),WoodPixels,3f);
        const int WaterLamp=6, WaterBite=9;
        // 水之灵's bite, from the giant fish's burst (t .62): the frame after each of these seconds. The jaws snap shut
        // (the fifth picture on) when the bite lands (t .82).
        static readonly float[] BiteFrameAt={.04f,.08f,.12f,.16f,.20f,.25f,.38f};
        static readonly Dictionary<string,Sprite[]> motions=new();
        static Sprite[] Motion(string id)
        {
            if(!motions.TryGetValue(id,out var frames) || frames.Length>0 && !frames[0])   // imported again in the editor: the old ones are gone
            {
                frames=Resources.LoadAll<Sprite>("Sprites/relie-"+id);
                System.Array.Sort(frames,(a,b)=>string.CompareOrdinal(a.name,b.name));
                motions[id]=frames;
            }
            return frames;
        }
        /// A spirit's first sheet and its second, one after the other.
        static readonly Sprite[][] forms=new Sprite[4][];
        static Sprite[] FormSheet(int kind)
        {
            if(forms[kind]!=null && forms[kind].Length>0 && forms[kind][0] && forms[kind][^1]) return forms[kind];
            var frames=new List<Sprite>(Motion(PixelForms[kind]));
            if(MoreForms[kind]!=null) frames.AddRange(Motion(MoreForms[kind]));
            return forms[kind]=frames.ToArray();
        }
        // Co-op guests are sent a form frame's name (relie-lava-beast-hd_12) or a door's (relie-wood-light-gate_07)
        // and take the same picture from the same sheet.
        internal static Sprite ResolveSprite(string name)
        {
            const string prefix="relie-";
            if(!name.StartsWith(prefix,System.StringComparison.Ordinal)) return null;
            int cut=name.LastIndexOf('_');
            if(cut<=prefix.Length) return null;
            string id=name.Substring(prefix.Length,cut-prefix.Length);
            if(!IsDoor(id) && id!=TrigramSign && id!=TalismanFlying && id!=CaptureArt && id!=StoneArt && id!=LavaArt && id!=VineArt && !IsKnight(id) && System.Array.IndexOf(Forms,id)<0 && System.Array.IndexOf(PixelForms,id)<0 && System.Array.IndexOf(MoreForms,id)<0) return null;
            return System.Array.Find(Motion(id),f=>f.name==name);
        }
        const float BurrowHold=.4f;   // the lantern fish's time in the form held under the floor while 空中 L is held
        /// The lantern fish of 空格+L, from the dive to the bite (PlayerController.AirEvade).
        internal bool Burrowing => form==WizardSpell.Water;
        void StartForm(WizardSpell next,float seconds,GateState gate=null)
        {
            EndForm(); form=next; formStart=nextSpike=Time.time;
            if(next!=WizardSpell.Water) seconds*=hero.GearFormScale;   // the dive of 空格+L is a move, not a form kept
            formEnd=formStart+seconds; formFacing=hero.Facing;bite=false;
            formPower=PowerOf(next);
            woodGate=gate; windupAt=contactAt=hurtAt=stampAt=shotAt=landedAt=float.NegativeInfinity; punches=0; smashing=false; shotsSeen=hero.ShotsFired; formHits=hero.HitsTaken;
            ResetGallop();
            diveFrom=next==WizardSpell.Water ? hero.Body.height : 0f;
            var obj=NewVisual(next+" · 元素形态");
            formFrames=FormSheet((int)next);
            shape=Draw(obj.transform,"形态","relie-practice-"+Forms[(int)next],Color.white,1f,SpriteFactory.Kind.Blob);
            RoomStand.Dress(shape);
            LanVisual.Track(shape);   // co-op guests draw the form too; they find its frames by name (ResolveSprite)
            if(next!=WizardSpell.Wood) ConcealHero();
            if(next==WizardSpell.Earth || next==WizardSpell.Lava) GameAudio.Action(next==WizardSpell.Earth ? GameAudio.Cue.GolemRise : GameAudio.Cue.LavaRise,hero.X);
            TickForm();
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void ExpireForm(float left=0f) => formEnd=Time.time+left;   // for the films
#endif
        /// What she looks like as a spirit, for the afterimages of a roll.
        internal SpriteRenderer FormBody => shape;
        internal Sprite FormPicture => Concealed && shape ? shape.sprite : null;
        /// A spirit stands in for her: co-op guests hide their copy of her too.
        internal bool Concealed { get; private set; }
        void ConcealHero()
        {
            Concealed=true;
            if(concealed.Count>0) return;
            foreach(var sr in hero.View.GetComponentsInChildren<SpriteRenderer>(true))
                if(!sr.forceRenderingOff) { sr.forceRenderingOff=true; concealed.Add(sr); }
        }
        /// The same move again: she steps out of the spirit, as when its time is up (issue 438).
        bool TurnBack(WizardSpell spell)
        {
            if(form!=spell || Time.time-formStart<.6f) return false;
            formEnd=Time.time;
            if(spell==WizardSpell.Wood) gates.Remove(spell);   // its door melts with it, and the cooldown starts
            return true;
        }
        /// The moves that turn back (checks).
        internal System.Collections.Generic.IEnumerable<Skill> TurnBacks() { foreach (var s in skills.Values) if (s.turnBack != null) yield return s; }
        void EndForm()
        {
            if(rider) LeaveRider();
            if(knight) { RemoveVisual(knight.transform.parent.gameObject); knight=null; } gathering='\0';
            if(form is WizardSpell gone && Mores[(int)gone]!=null && hero && hero.IsAlive && Active && shape && shape.enabled)
                StartCoroutine(Crumble((int)gone,At,hero.Body.height,shape.transform.localScale));
            if(woodGate!=null && hero && hero.Body) { hero.Body.height=0f; hero.Body.Sync(); }
            foreach(var sr in concealed) if(sr)sr.forceRenderingOff=false;
            concealed.Clear(); Concealed=false; woodGate=null;form=null;
            if(shape) RemoveVisual(shape.transform.parent.gameObject);   // off the guests' screens too, at once
            shape=null;
        }
        /// The spirit falls apart where it stood, behind her as she steps out of it: rubble, a pool of lava, loose vines.
        IEnumerator Crumble(int kind,Vector2 at,float h,Vector3 size)
        {
            var obj=NewVisual("元素形态 · 散落"); var frames=FormSheet(kind);
            var left=Draw(obj.transform,"形态","relie-practice-"+Forms[kind],Color.white,1f,SpriteFactory.Kind.Blob);
            RoomStand.Dress(left); LanVisual.Track(left);
            left.transform.localScale=size;
            for(float t=0f,fall=0f;t<CrumbleSeconds;t+=Time.deltaTime)
            {
                if(!left) yield break;
                left.sprite=frames[Mores[kind].Out+Mathf.Min(7,(int)(t/CrumbleSeconds*8f))];
                fall+=30f*Time.deltaTime; h=Mathf.Max(0f,h-fall*Time.deltaTime);
                Place(left,at,h,-2);
                yield return null;
            }
            RemoveVisual(obj);
        }

        /// 土、火、木之灵: the picture for a jump, a roll, a knockdown or her J, or -1 for none of them.
        int BodyFrame()
        {
            var m=Mores[(int)form.Value];
            if(hero.State==PlayerState.Down)
            {
                float age=hero.KnockdownAge;
                return m.Down+(age<1f ? (int)(age*3f) : age<2f ? 3+(int)((age-1f)*5f) : 8+Mathf.Min(3,(int)((age-2f)*4f)));
            }
            if(hero.State==PlayerState.Dodge) return m.Air+1+Mathf.Min(3,(int)(hero.DodgeAge*4f));
            if(hero.Body.height>.02f)
            {
                landedAt=Time.time;
                float age=hero.BackHopAge>=0f ? hero.BackHopAge : hero.JumpAge;
                return m.Air+Mathf.Min(4,(int)(age*5f));
            }
            return Time.time-landedAt<.1f && !hero.Moving ? m.Air+5 : -1;
        }
        /// How far up the boulder is (the four pictures from Lift on), from the moment the hold begins to charge.
        int Lifted => Mathf.Min(3,(int)((Time.time-hero.ChargeShownAt)/.07f));
        /// Her J: earth throws a stone, fire spits lava. Held, earth lifts a boulder over its head. Walking, only for a moment.
        int ShotFrame()
        {
            if(hero.ShotsFired!=shotsSeen){shotsSeen=hero.ShotsFired;shotAt=Time.time;}
            var m=Mores[(int)form.Value];
            if(m.Shot<0) return -1;
            float t=Time.time-shotAt; bool lava=form==WizardSpell.Lava;
            if(t<(hero.Moving?.14f:.32f)) return m.Shot+(lava ? 2+Mathf.Min(3,(int)(t/.08f)) : t<.2f?0:1);
            if(!hero.IsChargingRanged || hero.Moving) return -1;
            return lava ? m.Shot+(hero.RangedChargeProgress<.5f?0:1) : m.Lift+Lifted;
        }
        // 土、火之灵's punch, from the moment it lands: the frame after each of these seconds (4 the fist lands … 8 back)
        static readonly float[] PunchFrameAt={.08f,.16f,.23f,.30f};
        // 木之灵's leap out of the door, by how far along the arc it is: the frame after each of these (1–3 rearing,
        // 4–6 in the air, 7 coming down, 8 standing as it lands)
        static readonly float[] WoodLeapAt={.05f,.11f,.18f,.40f,.62f,.82f,.93f,1f};
        const float FlinchFrame=.05f;
        static int After(float[] marks,float t){int n=0;foreach(float at in marks) if(t>=at) n++;return n;}
        void TickForm()
        {
            if(!form.HasValue) return;
            if(Time.time>=formEnd && hero.State!=PlayerState.Down || !hero.IsAlive){EndForm();return;}   // knocked down, it gets up first
            float t=Time.time-formStart, h=hero.Body.height; float face=hero.Facing;
            // 空中 L held (PlayerController.AirEvade): the lantern fish stays under the floor at BurrowHold, steered by the arrows
            bool holding=form==WizardSpell.Water && hero.Evading && hero.EvadeHeld && t>=BurrowHold && t<.62f;
            if(holding)
            {
                float late=t-BurrowHold;
                formStart+=late; formEnd+=late; t=BurrowHold;
                Vector2 steer=hero.EvadeSteer;
                if(Mathf.Abs(steer.x)>.15f){ formFacing=Mathf.Sign(steer.x); hero.Face(steer.x); }
                Vector2 to=Clamp(At+new Vector2(steer.x,steer.y*.6f)*PlayerController.EvadeBurrowSpeed*Time.deltaTime);
                hero.Body.x=to.x; hero.Body.depth=to.y; hero.Body.Sync();
            }
            int frame=0; bool sunk=false;   // part of it is under the floor: that edge stays on the floor
            bool shown=true;
            var motion=FormMotion[(int)form.Value];
            if(hero.HitsTaken!=formHits){formHits=hero.HitsTaken;hurtAt=Time.time;}
            float hurt=Time.time-hurtAt;
            bool flinch=hurt<9*FlinchFrame;
            switch(form.Value)
            {
                case WizardSpell.Water:
                    face=formFacing;
                    if(t<.25f)
                    {
                        float u=t/.25f;
                        frame=Mathf.Min(hero.Body.height>.12f?3:5,(int)(u*6f));   // the small fish tips its nose down into the floor
                        if(diveFrom>.05f)
                        {   // forward and down from the peak, gathering speed into the floor
                            hero.Body.height=h=diveFrom*(1f-u*u);
                            hero.Body.x=Clamp(At+Vector2.right*face*Time.deltaTime*4f).x;hero.Body.Sync();
                        }
                        else h+=.5f*Mathf.Sin(u*Mathf.PI);
                        sunk=frame>3;
                    }
                    else if(t<.62f)
                    {
                        if(hero.Body.height>0f){hero.Body.height=0f;hero.Body.Sync();}   // a long frame still ends the dive in the floor
                        sunk=true;
                        // only the giant fish's lamp stands out of the floor where it swims, nodding (总台 12-24)
                        frame=WaterLamp+(int)(Time.time/.13f)%4 switch { 0=>0, 2=>1, _=>2 };
                        if(!holding){hero.Body.x=Clamp(At+Vector2.right*face*Time.deltaTime*5f).x;hero.Body.Sync();}
                        if(Time.time>=nextSpike){Flash(At,Tide,.48f,.02f);nextSpike=Time.time+.12f;}
                    }
                    else
                    {
                        h+=.38f*Mathf.Sin((t-.62f)/.48f*Mathf.PI);
                        frame=WaterBite+After(BiteFrameAt,t-.62f);
                        sunk=frame<WaterBite+3 || frame==WaterBite+7;
                        if(t>=.82f && !bite){bite=true;Area(At+Vector2.right*face*.65f,1.4f,.75f,Mathf.RoundToInt(44*formPower),Element.Ice,HitType.Heavy);
                            GameAudio.Action(GameAudio.Cue.AnglerBite,hero.X);}
                    }
                    break;
                case WizardSpell.Earth: case WizardSpell.Lava:
                {
                    bool lava=form==WizardSpell.Lava;
                    if(lava && t<.65f && Time.time>=nextSpike){Flash(At,Ember,1.1f,.03f);nextSpike=Time.time+.14f;}
                    float landed=Time.time-contactAt, winding=Time.time-windupAt;
                    var more=Mores[(int)form.Value];
                    int body=BodyFrame(), shot=ShotFrame(), fist=punches%2==0 ? more.Punch2 : motion[3];
                    bool struck=landed<winding+.0001f && landed<9f, drawing=windupAt>contactAt && windupAt>hurtAt && winding<.56f;
                    if(smashing && struck) { if(h<=.02f)
                        {
                            if(!smashDown) GameAudio.Action(lava ? GameAudio.Cue.LavaSmash : GameAudio.Cue.GolemSmash,hero.X);
                            smashDown=true;
                        } else if(smashDown) smashing=false; }
                    float rise=t*(hero.Moving?2.5f:1f);
                    if(lava && t<.65f) frame=motion[0]+Mathf.Min(8,(int)(t/.65f*9f));   // up out of its lava pool
                    else if(hero.State is PlayerState.Down or PlayerState.Dodge) frame=body;
                    else if(!lava && rise<RiseSeconds && !drawing && !struck && h<.02f) frame=more.In+Mathf.Min(7,(int)(rise/RiseSeconds*8f));   // out of the rubble
                    else if(smashing && drawing && h>.02f) frame=more.Smash+Mathf.Min(2,(int)(winding/.04f));
                    else if(smashing && struck && (h>.02f || Time.time-landedAt<(hero.Moving?.1f:.28f)))
                        frame=h>.02f ? more.Smash+3 : more.Smash+3+Mathf.Min(3,(int)((Time.time-landedAt)/.07f));
                    else if(landed<.38f && !smashing && !drawing) frame=fist+4+After(PunchFrameAt,landed);
                    else if(flinch) frame=motion[4]+Mathf.Min(8,(int)(hurt/FlinchFrame));
                    // K: the fist draws back until her strike lands (OnStrike); a hit on her calls the punch off
                    else if(windupAt>contactAt && windupAt>hurtAt && winding<.56f && !smashing) frame=fist+1+Mathf.Min(2,(int)(winding/.07f));
                    else if(shot>=0) frame=shot;
                    else if(body>=0) frame=body;
                    else if(hero.Moving) frame=motion[2]+(int)(t/.09f)%8;
                    else frame=motion[1]+(int)(t/.12f)%8;
                    break;
                }
                case WizardSpell.Wood:
                    if(woodGate==null) TickGallop();
                    if(woodGate!=null)
                    {
                        face=woodGate.facing;
                        shown=t>=WoodAppears;
                        frame=motion[0];
                        if(t>=.16f)
                        {
                            ConcealHero();
                            float u=Mathf.InverseLerp(WoodAppears,WoodLands,t);
                            var foot=Clamp(woodGate.Mouth(woodGate.castDepth)+Vector2.right*face*Mathf.SmoothStep(0,2.65f,u));
                            hero.Body.x=foot.x;hero.Body.depth=foot.y;
                            hero.Body.height=h=.87f*4f*u*(1f-u);hero.Body.Sync();
                            frame=motion[0]+After(WoodLeapAt,u);
                            if(t>=WoodLands) woodGate=null;
                        }
                    }
                    else if(BodyFrame() is >=0 and var pose && (!flinch || hero.State!=PlayerState.Free)) frame=pose;
                    else if(flinch && pace<=SpentSpeed) frame=motion[4]+Mathf.Min(8,(int)(hurt/FlinchFrame));
                    else if(GallopFrame() is >=0 and var legs) frame=legs;
                    else if(hero.Moving) frame=motion[2]+(int)(t/.09f)%8;
                    else if(Time.time-stampAt<9*.055f) frame=motion[3]+Mathf.Min(8,(int)((Time.time-stampAt)/.055f));
                    else frame=motion[1]+(int)(t/.12f)%8;
                    if(woodGate==null && Time.time>=nextSpike)
                    {
                        var nearby=new List<Enemy>();
                        foreach(var e in Enemy.AttackTargets)if(Within(e,At,3.8f,1.65f) && !e.Cage)nearby.Add(e);
                        if(nearby.Count>0)
                        {
                            // one stake each for up to WoodStakes of them (主创 12-22: more enemies, more stakes)
                            for(int i=0;i<WoodStakes && nearby.Count>0;i++)
                            {
                                int pick=Random.Range(0,nearby.Count);
                                StartCoroutine(Stake(nearby[pick])); nearby.RemoveAt(pick);
                            }
                            if(Time.time-stampAt>1.1f) { stampAt=Time.time; GameAudio.Action(GameAudio.Cue.WoodStomp,hero.X); }   // standing, it rears and stamps as its vines go up
                        }
                        nextSpike=Time.time+.55f;
                    }
                    seatFrame=frame; seatHeight=h; seatFace=face;
                    break;
            }
            if(shape.enabled && !shown) LanVisual.End(shape);   // under the floor: off the guests' screens at once
            shape.enabled=shown;
            if(formFrames.Length>0)
            {   // 1:1 like the heroes, at their size for this depth (DepthScaleDriver)
                shape.sprite=formFrames[Mathf.Clamp(frame,0,formFrames.Length-1)];
                float k=DepthBody.Scale(hero.Depth);
                if(woodGate!=null) k*=Mathf.Lerp(.5f,1f,Mathf.InverseLerp(WoodAppears,WoodLands,t));   // out of its door it comes at the door's size and grows as it leaps
                shape.transform.localScale=new Vector3(k*face,k,1);
            }
            Place(shape,At,sunk?0f:h,BeastOrder);
        }
        int seatFrame; float seatHeight, seatFace=1f;
        /// Whoever rides 木之灵, once everybody has moved and taken their own pose this frame (as on the giraffe).
        void LateUpdate()
        {
            if(!rider) return;
            if(!Active || !rider.IsAlive || !rider.gameObject.activeInHierarchy || !hero.IsAlive || form!=WizardSpell.Wood) { LeaveRider(); return; }
            WoodSaddle.Place(rider,hero,seatFrame,seatFace,seatHeight,GallopFrame()>=0);
        }
        IEnumerator Stake(Enemy target)
        {
            var at=AtEnemy(target);Flash(at,Moss,.7f,.04f);
            yield return new WaitForSeconds(.16f);
            if(!Active || !target || !target.Alive || form!=WizardSpell.Wood)yield break;
            at=AtEnemy(target);
            GameAudio.Action(GameAudio.Cue.WoodStakes,at.x);
            if(!FxClip.Play("vine-snare",Floor.Point(at.x,at.y),Floor.Order(at.y)+10,width:1.1f,share:true))
                Fx.Spawn(SpriteFactory.Kind.Bullet,Floor.Point(at.x,at.y,.15f),Moss,.30f,.85f,
                    Vector2.up*3.5f,angle:90,order:Floor.Order(at.y)+10);
            Hit(target,Mathf.RoundToInt(21*formPower),Element.Life,HitType.Launch);
        }
        static WizardPractice MountFor(PlayerController actor,out PlayerController candidate)
        {
            candidate=null;
            if(!actor || !actor.IsAlive || !actor.Level) return null;
            foreach(var h in actor.Level.Heroes)
            {
                if(!h || !h.gameObject.activeInHierarchy || !h.IsAlive || !(h.Kit is WizardKit kit) ||
                    !kit.Practice || kit.Practice.form!=WizardSpell.Wood || kit.Practice.woodGate!=null) continue;
                var m=kit.Practice;
                if(m.rider && (m.rider==actor || h==actor))return m;
                if(m.rider) continue;
                if(h!=actor)
                {
                    if(PlayerController.CanSit(h,actor) && Distance(m.At,new Vector2(actor.X,actor.Depth))<=2.5f){candidate=actor;return m;}
                    continue;
                }
                float best=2.5f;
                foreach(var ally in h.Level.Heroes)
                {
                    if(ally==h || !PlayerController.CanSit(h,ally))continue;
                    float dist=Distance(m.At,new Vector2(ally.X,ally.Depth));
                    if(dist<=best){candidate=ally;best=dist;}
                }
                if(candidate)return m;
            }
            return null;
        }
        internal static string RideHint(PlayerController actor)
        {
            var mount=MountFor(actor,out var ally);
            return mount?"E ":null;   // the key cap alone (no words in play, the lead 12-18); NpcConversation shows it as F
        }
        internal static bool TryRide(PlayerController actor)
        {
            var mount=MountFor(actor,out var ally);
            if(!mount)return false;
            if(mount.rider)mount.LeaveRider();else mount.rider=ally;
            return true;
        }
        /// As YamiPracticeCombat.LetGo.
        internal static bool LetGo(PlayerController actor)
        {
            foreach(var h in actor.Level.Heroes)
                if(h && h.Kit is WizardKit kit && kit.Practice && kit.Practice.rider==actor) { kit.Practice.rider=null; return true; }
            return false;
        }
        /// As YamiPracticeCombat.SetDown.
        internal void SetDown() => LeaveRider();
        void LeaveRider()
        {
            if(!rider)return;
            rider.Body.seatLift=0;
            rider.Body.x=Clamp(At-Vector2.right*hero.Facing*1.15f).x;
            rider.Body.depth=hero.Depth;rider.Body.Sync();rider=null;
        }
        /// 少阳拳 / 少阴拳 / 八卦阵 are ComboStance stances since 12-21: their segments show as the stance's lamps (a white
        /// fist's lamp white, its finisher bit). Nothing left to show here; kept for PlayerController.Meter.
        internal bool FistLamps(out int left,out int whiteMask)
        {
            left=0; whiteMask=0;
            return false;
        }
        // What earth, fire and wood send out in place of her paper (总台 12-23: a move matches the body that makes it). Pictures only.
        // relie-stone-throw: 0–3 stones, 4 the boulder it lifts, 5 the half left of it behind the first enemy. relie-lava-spit: 0–3 a glob in flight, 4–7 the charged one. relie-vine-lash: 0–3 a lash, 4–5 the charged braid.
        const string StoneArt="stone-throw", LavaArt="lava-spit", VineArt="vine-lash";
        int stones;
        /// Her J as a spirit is heard as what it throws.
        internal GameAudio.Cue? ShotSound => form switch { WizardSpell.Earth => GameAudio.Cue.StoneThrow, WizardSpell.Lava => GameAudio.Cue.LavaSpit,
            WizardSpell.Wood => GameAudio.Cue.VineLash, _ => null };
        /// She comes down on both fists as 土之灵 or 火之灵: that is heard, not her landing.
        internal bool SmashLands => smashing && (form==WizardSpell.Earth || form==WizardSpell.Lava) && contactAt>=windupAt;
        internal bool ThrowsItself => ShowsCharge || form==WizardSpell.Wood;
        /// The body itself shows how full J is; on 木之灵's back it is still her staff that does.
        internal bool ShowsCharge => form==WizardSpell.Earth || form==WizardSpell.Lava;
        /// The lamps over her head make room for the golem, taller than she is, and for the boulder it lifts (ShotFrame).
        internal float BarLift => form==WizardSpell.Wood ? woodGate!=null ? 0f : rider ? 2.15f : 1.9f : form!=WizardSpell.Earth ? 0f : !hero.IsChargingRanged || hero.Moving || Lifted<1 ? .25f : Lifted<2 ? .7f : 1.45f;
        internal void DressShot(Shot shot)
        {
            if(!ThrowsItself) return;
            bool lava=form==WizardSpell.Lava, big=shot.Charged;
            bool vine=form==WizardSpell.Wood;
            var art=Motion(vine?VineArt:lava?LavaArt:StoneArt);
            if(art.Length<(lava?8:6)) return;
            if(vine) shot.Dress(big?art[4..6]:art[..4],big?8f:12f,0f,(at,h)=>Flash(at,Moss,big?1.5f:.9f,h),ChargeBurst.Vine);
            else if(lava) shot.Dress(big?art[4..8]:art[..4],12f,0f,(at,h)=>{Flash(at,Ember,big?1.5f:.9f,h);GameAudio.Action(GameAudio.Cue.LavaSplash,at.x,big?.85f:1.1f);},ChargeBurst.Lava);
            else shot.Dress(new[]{big?art[4]:art[stones++%4]},1f,big?300f:520f,(at,h)=>{Flash(at,Bone,big?1.5f:.9f,h);GameAudio.Action(GameAudio.Cue.StoneBreak,at.x,big?.85f:1.1f);},ChargeBurst.Stone,big?new[]{art[5]}:null);
            if(!lava && !vine && shot.TryGetComponent<SpriteRenderer>(out var stone))
            {   // a piece of its own body: the body's colour in the room's light, whatever round it carries (总台 12-24)
                stone.color=Color.white; RoomStand.Dress(stone);
            }
        }
        /// K is pressed: in the air both fists go up, on the floor the fists take turns while the blows follow each other.
        void DrawFist()
        {
            smashing=hero.State==PlayerState.Air; smashDown=false;
            punches=smashing || Time.time-windupAt>.9f ? smashing?0:1 : punches+1;
            windupAt=Time.time;
        }
        /// The spirits' punches (土之灵, 火之灵) take her K; the water spirit swallows it, the unicorn only heeds a held one (TickGallop).
        internal bool OnStrike()
        {
            bool fists=form==WizardSpell.Earth || form==WizardSpell.Lava;
            if(form==WizardSpell.Water || form==WizardSpell.Wood)return true;
            if(!fists)return false;
            bool lava=form==WizardSpell.Lava;
            if(lava && Time.time-formStart<.65f)return true;
            if(!smashing) GameAudio.Action(lava ? GameAudio.Cue.LavaPunch : GameAudio.Cue.GolemPunch,hero.X);   // the smash is heard where it comes down (TickForm)
            contactAt=Time.time;
            TickForm();
            var point=At+Vector2.right*hero.Facing*1.09f;
            Flash(point,lava?Ember:Bone,1.37f);
            Area(point,1.16f,.6f,Mathf.RoundToInt((lava?42:33)*formPower),lava?Element.Fire:Element.None,HitType.Heavy,lava?StatusDef.Burn:null);
            return true;
        }
    }
}
