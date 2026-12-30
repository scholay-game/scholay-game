using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 木之灵's two moves (主创 12-24): the beast is twice the size of the other spirits and has to be galloping. Standing, J and
    // K do nothing. At the gallop, J or K held for half a second gathers a great green phantom behind it, 鹿骨骑士 on a beast of
    // his own; let go, the phantom charges out alone: J with the lance, far and through everyone; K with the bone blade, near
    // and wide. Let go sooner, or stopped, or hit, it only blows away. The beast runs on through all of it, but a move costs it
    // its speed, which it has to build up again. Ridden or not, the same.
    // Pictures: scripts/cut_knight.py. relie-knight-lance 0–7 gathering, 8–15 gallop, 16–20 the lance dips, 21–28 the thrust at
    // the gallop, 29–33 coming apart; relie-knight-blade 0–7 gathering, 8–15 the blade up at the gallop, 16–24 the chop, 25–32
    // low after it, 33–37 coming apart. Guests draw them by name (ResolveSprite).
    internal sealed partial class WizardPractice
    {
        const string LanceArt="knight-lance", BladeArt="knight-blade", SlashArt="knight-slash", SlamArt="knight-slam", DustArt="knight-dust";
        static bool IsKnight(string id) => id is LanceArt or BladeArt or SlashArt or SlamArt or DustArt;

        // units a second: a tap of a direction is a trot; kept up, it dips its horn and goes over into the gallop
        const float TrotSpeed=2.4f, GallopSpeed=13.5f, TrotFor=.3f, SpeedUp=.6f;
        const float SpentSpeed=4.2f, SpentIn=.35f, SpentFor=.6f, BackUp=1f;   // after a move
        const float AtSpeed=.8f;            // of the gallop's: from here on a move can gather
        const float GatherFor=.5f;
        // the direction may be off this long (a finger changing keys, or one slow frame) and it is still the same run
        static float Lapse => Mathf.Max(.1f,Time.deltaTime*1.5f);
        const int LanceDamage=45, BladeDamage=60;   // at level 1, times this form's power
        const float LanceFar=11.2f, LanceIn=.34f, LanceTip=4.9f, BladeFar=4.7f, BladeIn=.24f, BladeLands=.14f;

        float setOff=float.NegativeInfinity, ranAt=float.NegativeInfinity, spentAt=float.NegativeInfinity;
        float pace, paceWay, spentFrom, ran, ranX, dustAt, stopAt=float.NegativeInfinity;
        bool fireHeld;                      // J is down (the host hears a guest's J the same way)
        char gathering;                     // 'J' or 'K' while the phantom gathers, else '\0'
        float gatherAt; bool gathered;
        SpriteRenderer knight;

        internal bool Gallops => form==WizardSpell.Wood && woodGate==null;
        /// J as 木之灵 is only held or not: no shot, no charge of her own, no 搓招.
        internal bool TakesFire(bool pressed) { fireHeld=pressed; return form==WizardSpell.Wood; }

        void ResetGallop()
        {
            setOff=ranAt=spentAt=stopAt=float.NegativeInfinity; pace=paceWay=ran=0f; gathering='\0'; gathered=false; knight=null; ranX=hero.X; dustAt=0f;
        }

        /// How fast it goes this frame, units a second, while a direction is held (PlayerController.Free). way: -1, 0 or 1.
        internal float Gallop(float way)
        {
            float now=Time.time;
            bool wall=pace>TrotSpeed*2f && (way>0f ? hero.X>=hero.maxX-.02f : hero.X<=hero.minX+.02f);
            if(now-ranAt>Lapse || way!=paceWay || way==0f || wall) { setOff=now; spentAt=float.NegativeInfinity; }
            ranAt=now; paceWay=way;
            float s=now-spentAt;
            if(s<SpentIn) pace=Mathf.Lerp(spentFrom,SpentSpeed,Mathf.Pow(s/SpentIn,.7f));
            else if(s<SpentFor) pace=SpentSpeed;
            else if(s<SpentFor+BackUp) pace=Mathf.Lerp(SpentSpeed,GallopSpeed,Mathf.Pow((s-SpentFor)/BackUp,1.3f));
            else pace=Mathf.Lerp(TrotSpeed,GallopSpeed,Mathf.Pow(Mathf.Clamp01((now-setOff-TrotFor)/SpeedUp),1.3f));
            return pace;
        }

        /// Its legs while it runs or has just stopped, or -1.
        int GallopFrame()
        {
            var m=Mores[(int)WizardSpell.Wood];
            if(pace>SpentSpeed*.95f) return m.Gallop+(int)(ran/1.25f)%8;
            float dip=Time.time-setOff-TrotFor+.12f;
            if(pace>0f && dip>=0f) return m.Ram+Mathf.Min(3,1+(int)(dip/.06f));
            float stopped=Time.time-stopAt;
            return stopped<.28f ? m.Brake+Mathf.Min(3,(int)(stopped/.07f)) : -1;
        }

        /// One frame of the run and of the phantom behind it (TickForm).
        void TickGallop()
        {
            float now=Time.time, moved=Mathf.Abs(hero.X-ranX);
            ranX=hero.X;
            bool running=hero.State==PlayerState.Free && hero.Body.height<=.02f && now-ranAt<Lapse;
            if(!running) { if(pace>SpentSpeed && hero.State==PlayerState.Free) stopAt=now; pace=0f; }
            else if(moved<2f) ran+=moved;
            if(running && pace>SpentSpeed && (dustAt+=moved)>(pace>GallopSpeed*.66f?1.2f:1.7f))
            {
                dustAt=0f; bool big=pace>GallopSpeed*.66f;
                StartCoroutine(Puff(DustArt,At+new Vector2(-hero.Facing*Random.Range(1.1f,1.9f),Random.Range(-.1f,.14f)),hero.Facing,big?1.5f:1f,.05f,-3));
                if(Random.value<.4f) GameAudio.Action(GameAudio.Cue.SwingHoof,hero.X,.7f);
            }
            bool fast=running && pace>=GallopSpeed*AtSpeed && now-spentAt>SpentFor;
            if(gathering=='\0')
            {
                if(!fast || !fireHeld && !hero.MeleeButtonHeld) return;
                gathering=fireHeld?'J':'K'; gatherAt=now; gathered=false;
                knight=Phantom(gathering); GameAudio.Action(GameAudio.Cue.SwingHeavy,hero.X,.7f);
            }
            float u=Mathf.Clamp01((now-gatherAt)/GatherFor);
            if(!fast || !(gathering=='J' ? fireHeld : hero.MeleeButtonHeld))
            {
                char move=gathering; gathering='\0';
                if(fast && u>=1f) StartCoroutine(ChargeOut(move,knight,hero.Facing,At));
                else StartCoroutine(BlowAway(move,knight,u));
                knight=null; return;
            }
            if(u>=1f && !gathered)
            {
                gathered=true; GameAudio.Action(GameAudio.Cue.ChargeReady,hero.X,.85f);
                Leaves(At,hero.Facing,3);
            }
            Show(knight,gathering=='J'?LanceArt:BladeArt,u<1f ? (int)(u*8f) : 8+(int)(ran/1.25f+6f)%8,At,hero.Facing,u<1f ? .30f+.42f*u : .86f,6);
        }

        SpriteRenderer Phantom(char move)
        {
            var obj=NewVisual("鹿骨骑士"); var sr=Draw(obj.transform,"幻影","",Color.white,1f,SpriteFactory.Kind.Blob);
            sr.enabled=false; LanVisual.Track(sr);
            return sr;
        }

        /// Counted as if the beast itself were at order 10 (BeastOrder): 6 is behind it, 12 before it.
        void Show(SpriteRenderer sr,string art,int frame,Vector2 at,float face,float alpha,int order,float size=1f)
        {
            if(!sr) return;
            var fs=Motion(art); if(fs.Length==0) return;
            float k=DepthBody.Scale(at.y)*size;
            sr.enabled=true; sr.sprite=fs[Mathf.Clamp(frame,0,fs.Length-1)]; sr.color=new Color(1f,1f,1f,alpha);
            sr.transform.localScale=new Vector3(k*face,k,1f);
            Place(sr,at,0f,order-10+BeastOrder);
        }

        void Leaves(Vector2 at,float face,int bursts)
        {
            for(int i=0;i<bursts;i++)
                FxBurst.Play("gate-leaves",Floor.Point(at.x+Random.Range(-3f,3.2f),at.y,Random.Range(1.2f,6f)),Floor.Order(at.y)+13,left:face<0f,share:true);
        }

        IEnumerator BlowAway(char move,SpriteRenderer sr,float u)
        {
            for(float t=0f;t<.25f && sr;t+=Time.deltaTime)
            {
                Show(sr,move=='J'?LanceArt:BladeArt,(int)(Mathf.Min(u,.99f)*8f*(1f-t/.25f)),At,hero.Facing,(.30f+.42f*u)*(1f-t/.25f),6);
                yield return null;
            }
            if(sr) RemoveVisual(sr.transform.parent.gameObject);
        }

        IEnumerator ChargeOut(char move,SpriteRenderer body,float face,Vector2 from)
        {
            bool lance=move=='J'; string art=lance?LanceArt:BladeArt;
            spentAt=Time.time; spentFrom=pace;
            float far=lance?LanceFar:BladeFar, over=lance?LanceIn:BladeIn, goes=lance?LanceIn+.02f:.34f; const float going=.3f;
            float Out(float s) => far*(1f-Mathf.Pow(1f-Mathf.Min(1f,s/over),1.7f))+Mathf.Max(0f,s-over)*2.6f;
            Vector2 Where(float s) => new Vector2(from.x+face*Out(s),from.y);
            int Frame(float s) => lance ? s<.1f ? 16+Mathf.Min(4,(int)(s/.02f)) : 21+(int)((s-.1f)/.035f)%8
                : s<.234f ? 16+Mathf.Min(8,(int)(s/.026f)) : 25+(int)((s-.234f)/.05f)%8;
            int apart=lance?29:33, damage=Mathf.RoundToInt((lance?LanceDamage:BladeDamage)*formPower);
            GameAudio.Action(GameAudio.Cue.SwingHeavy,from.x);
            StartCoroutine(Puff(DustArt,from-Vector2.right*face*1.2f,face,1.5f,.05f,7));
            StartCoroutine(Puff(DustArt,from+new Vector2(face*.4f,-.06f),face,1.5f,.05f,12));
            // two pale copies of where he was a moment ago, each .16 and .28 strong
            var late=new[]{Phantom(move),Phantom(move)};
            var slash=lance ? null : Phantom(move);
            var struck=new HashSet<Enemy>(); bool landed=false; float dust=0f;
            for(float s=0f;s<goes+going && body;s+=Time.deltaTime)
            {
                float gone=Mathf.Clamp01((s-goes)/going);
                Show(body,art,gone>0f ? apart+Mathf.Min(4,(int)(gone*5f)) : Frame(s),Where(s),face,.86f,12);
                for(int i=0;i<2;i++)
                {
                    float then=s-(i==0?.075f:.04f);
                    if(gone>0f) late[i].enabled=false; else if(then>0f) Show(late[i],art,Frame(then),Where(then),face,i==0?.16f:.28f,11);
                }
                if(lance)
                {
                    if(s<LanceIn && (dust+=Time.deltaTime)>.05f) { dust=0f; StartCoroutine(Puff(DustArt,Where(s)-Vector2.right*face*1.5f,face,1.5f,.05f,-3)); }
                    if(s<goes+.05f) Struck(from.x-face*.5f,Where(s).x+face*LanceTip,from.y,.85f,damage,HitType.Down,5f,.1f,face,struck);
                }
                else
                {
                    float cut=s-.02f; int f=cut<0f ? -1 : cut<.128f ? (int)(cut/.032f) : 4+(int)((cut-.128f)/.038f);
                    if(f is >=0 and <11) Show(slash,SlashArt,f,Where(s)-Vector2.right*face*.36f,face,1f,13); else slash.enabled=false;
                    if(s>=BladeLands && !landed)
                    {
                        landed=true; var floor=Where(s);
                        GameAudio.Action(GameAudio.Cue.WoodStomp,floor.x);
                        StartCoroutine(Puff(SlamArt,floor+Vector2.right*face*4.7f,face,1f,.05f,14));
                        Struck(floor.x-face*1f,floor.x+face*6.2f,from.y,1.15f,damage,HitType.Launch,3.4f,.2f,face,struck);
                    }
                }
                if(gone>0f && Random.value<Time.deltaTime*12f) Leaves(Where(s),face,1);
                yield return null;
            }
            foreach(var sr in late) if(sr) RemoveVisual(sr.transform.parent.gameObject);
            if(slash) RemoveVisual(slash.transform.parent.gameObject);
            if(body) RemoveVisual(body.transform.parent.gameObject);
        }

        /// Everyone between two places on this line, once a move.
        void Struck(float x0,float x1,float depth,float lane,int damage,HitType type,float knock,float shake,float face,HashSet<Enemy> struck)
        {
            if(x1<x0) (x0,x1)=(x1,x0);
            foreach(var e in Enemy.AttackTargets.ToArray())
            {
                if(!e || !e.Alive || e.Height>4f || Mathf.Abs(e.Depth-depth)>lane || e.X+e.halfWidth<x0 || e.X-e.halfWidth>x1 || !struck.Add(e)) continue;
                DamageSystem.Deal(new DamagePacket {attacker=hero,owner=hero,source=DamageSource.Skill,min=damage,max=damage,element=Element.Life,procCoef=.45f,move=PlayMoves.Relie(WizardSpell.Wood),
                    reaction=new HitInfo {type=type,dirX=face,knock=knock,point=e.Center,shake=shake}},e);
                GameAudio.Action(GameAudio.Cue.WoodRam,e.X);
            }
        }

        /// A sheet of dust, or the floor breaking up, played once where it is.
        IEnumerator Puff(string art,Vector2 at,float face,float size,float each,int order)
        {
            var sr=Phantom('\0'); int n=Motion(art).Length;
            for(float t=0f;t<n*each && sr;t+=Time.deltaTime) { Show(sr,art,(int)(t/each),at,face,1f,order,size); yield return null; }
            if(sr) RemoveVisual(sr.transform.parent.gameObject);
        }
    }
}
