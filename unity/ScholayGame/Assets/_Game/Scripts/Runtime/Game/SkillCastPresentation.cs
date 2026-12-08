using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public partial class PlayerController
    {
        internal void BeginCastPresentation(string guideId,float total) =>
            SkillCastPresentation.Begin(View,assets,Def?.id,guideId,total);

        internal void EndCastPresentation() => SkillCastPresentation.End(View);
    }

    /// Draws an anticipation pose into the real character layers. The combat animation, weapon and scale stay owned by the actor.
    [DefaultExecutionOrder(240)]
    internal sealed class SkillCastPresentation : MonoBehaviour
    {
        enum Style { Magic, Ranged, Martial }
        static readonly Dictionary<string,AudioClip> Sounds=new();
        static readonly Dictionary<string,LayeredClip> Windups = new();
        static readonly string[] Branches = { "fumbo", "ustadi", "tajriba", "dizzy" };
        internal const string RhinoDizzyId = "rhino-cast-dizzy";
        LayeredCharacterView actor;
        LayeredClip pose;
        AudioSource startVoice, sustain;
        FxParticle glow;   // the swirl gathering while a channelled skill charges
        Style style;
        float started, length, startPitch, instantEnds;
        int holdFrame;
        bool channel, paused, bodySequence;

        internal static void Begin(LayeredCharacterView view,GameAssets assets,string hero,string guideId,float total,float elapsed=0f)
        {
            if (!view || !assets || string.IsNullOrEmpty(hero) || string.IsNullOrEmpty(guideId)) return;
            if (!view.TryGetComponent<SkillCastPresentation>(out var layer)) layer=view.gameObject.AddComponent<SkillCastPresentation>();
            layer.Play(view,assets,hero,guideId,Mathf.Max(0f,total),Mathf.Max(0f,elapsed));
        }

        internal static void End(LayeredCharacterView view)
        {
            if (view && view.TryGetComponent<SkillCastPresentation>(out var layer) && layer.channel) layer.Stop();
        }

        static Style CastStyle(string hero,string id)
        {
            if (PracticeSkillBook.TryFind(hero,id,out int route,out _)) return (Style)(route/2);
            if (id.StartsWith("buck."))
            {
                string slug=id.Substring(5);
                for(int r=0;r<6;r++) for(int s=0;s<4;s++) if(BuckSpecialization.Get(r,s).id==slug) return (Style)(r/2);
            }
            return id switch {
                "yami-rain" or "rhino-barrage" or "re-ustadi-rapid-core" => Style.Ranged,
                "buck-slam" or "zebra-sweep" => Style.Martial, _=>Style.Magic };
        }

        static LayeredClip SelectPose(GameAssets assets,LayeredCharacterView view,string hero,Style style)
        {
            var current=view.clip;
            if (hero=="gorilla" && current)
            {
                // Armor and Vajra are distinct bodies. Keep their authored silhouette during the wind-up.
                if (current.id.StartsWith("armor-") || current.id.StartsWith("rig-")) return current;
                if (current.id.StartsWith("gorilla-vajra-"))
                    return assets.Clip(style==Style.Martial?"gorilla-vajra-punch":"gorilla-vajra-cast",current.id);
            }
            string id=(hero,style) switch {
                ("rhino",Style.Ranged)=>"rhino-schoolbag-shoot",
                ("rhino",Style.Martial)=>"rhino-schoolbag-melee-1",
                ("gorilla",Style.Ranged)=>"gorilla-shotgun-basic-shoot",
                ("gorilla",_)=>"gorilla-shotgun-basic-armed-idle",
                ("giraffe",Style.Ranged)=>"giraffe-bow-leaf-shoot",
                ("giraffe",Style.Martial)=>"giraffe-bow-leaf-melee-1",
                ("zebra",Style.Ranged)=>"zebra-wand-rainbow-shoot",
                ("zebra",Style.Martial)=>"zebra-wand-rainbow-melee-1",
                _=>hero+"-cast" };
            return assets.Clip(id,hero+"-cast") ?? current;
        }

        internal static LayeredClip RhinoDizzyClip() => BodySequence("rhino",3);

        /// Eight drawn wind-up frames for this hero and cast style, Resources/<Hero>Cast/<branch>_0..7 (牛犀犀 per route pair,
        /// 雅美 ranged, 热烈 magic and ranged), or null where none are drawn: the hero then holds a frame of the attack clip
        /// SelectPose picks. Each folder's sprites share the pivot of that hero's armed idle, so the body does not jump.
        static LayeredClip BodySequence(string hero,int branch)
        {
            // each folder written whole and glued to the branch: the design desk's usage scan reads "RhinoCast/"+… as a load
            string key=hero switch {
                "rhino"=>"RhinoCast/"+Branches[branch],
                "giraffe"=>"GiraffeCast/"+Branches[branch],
                "zebra"=>"ZebraCast/"+Branches[branch],
                _=>null };
            if (key==null) return null;
            // a remembered miss stays a miss; a clip destroyed under the cache (leaving play mode) is built again
            if (Windups.TryGetValue(key,out var cached) && (cached || ReferenceEquals(cached,null))) return cached;
            var frames=new Sprite[8];
            for (int i=0;i<frames.Length;i++)
            {
                frames[i]=Resources.Load<Sprite>(key+"_"+i);
                if (!frames[i]) { Windups[key]=null; return null; }
            }
            var result=ScriptableObject.CreateInstance<LayeredClip>();
            result.hideFlags=HideFlags.HideAndDontSave;
            result.id=hero+"-cast-"+Branches[branch];
            result.body=frames;
            Windups[key]=result;
            return result;
        }

        // Feet and mirrored facing follow the existing body renderer and the imported common sprite pivot.
        static int SequenceFrame(float progress)
        {
            if (progress < .35f) return Mathf.Min(2, (int)(progress*3f/.35f));
            if (progress < .80f)
            {
                // The middle three drawings keep the tool, raised arm or braced shoulder under tension.
                int beat=(int)((progress-.35f)/.09f);
                return beat<3 ? 3+beat : 4+(beat-3)%2;
            }
            return progress < .91f ? 6 : 7;
        }

        static AudioClip Sound(string id)
        {
            if(!Sounds.TryGetValue(id,out var clip)) Sounds[id]=clip=Resources.Load<AudioClip>("GameAudio/"+id);
            return clip;
        }
        AudioSource Voice(bool looping)
        {
            var source=gameObject.AddComponent<AudioSource>();
            source.playOnAwake=false;source.loop=looping;source.spatialBlend=0f;source.dopplerLevel=0f;
            return source;
        }

        void Play(LayeredCharacterView view,GameAssets assets,string hero,string id,float total,float elapsed)
        {
            Stop();
            if (total>0f && elapsed>=total) return;
            actor=view; length=total; started=Time.time-elapsed; channel=total>0f; paused=false;
            instantEnds=channel ? 0f : Time.unscaledTime+.15f;
            style=CastStyle(hero,id);
            startPitch=style==Style.Martial ? .74f : style==Style.Ranged ? .92f : 1.04f;
            if (hero=="zebra") startPitch+=.09f;
            if (!startVoice) startVoice=Voice(false);
            if (elapsed<=.12f)
            {
                string cue=style==Style.Martial ? (hero=="rhino" || hero=="gorilla" ? "swing-heavy" : "swing-hoof") :
                    style==Style.Ranged ? (hero=="giraffe" ? "swing-bow" : "charge-ready") : (hero=="zebra" ? "swing-staff" : "shot-magic");
                startVoice.clip=Sound(cue);startVoice.pitch=startPitch;
                startVoice.volume=GameAudio.EffectsGain*(channel?.47f:.32f);
                if(startVoice.clip) startVoice.Play();
            }
            if (!channel) { enabled=true; return; }
            if (elapsed<=.12f)
            {   // a swirl in the route's colour gathers at the chest; guests replay casts, so it is not shared
                string swirl=style==Style.Martial ? "cast-martial" : style==Style.Ranged ? "cast-ranged" : "cast-magic";
                glow=FxClip.Play(swirl,view.transform.position+Vector3.up*.9f,view.sortingOrder+3,width:1.8f,
                    seconds:Mathf.Clamp(total,.35f,1.2f),fade:.15f,follow:view.transform);
            }
            pose=BodySequence(hero,(int)style);
            bodySequence=pose;
            if (!pose) pose=SelectPose(assets,view,hero,style);
            if (!bodySequence && pose && pose.FrameCount>0)
            {
                int impact=pose.projectileReleaseFrame>=0 ? pose.projectileReleaseFrame : pose.impactFrame>=0 ? pose.impactFrame : pose.castReleaseFrame;
                holdFrame=Mathf.Clamp(pose.chargeHoldFrame>=0 ? pose.chargeHoldFrame : impact>0 ? impact-1 : pose.FrameCount/2,0,pose.FrameCount-1);
            }
            if(!sustain) sustain=Voice(true);
            sustain.clip=Sound("charge-hum");
            float progress=Mathf.Clamp01(elapsed/length);
            SetTone(progress);
            if(sustain.clip)
            {
                sustain.time=elapsed % Mathf.Max(.01f,sustain.clip.length);
                sustain.Play();
            }
            enabled=true;
            Draw(progress);
        }

        void Draw(float progress)
        {
            if (!actor || !pose || pose.FrameCount==0) return;
            var clip=actor.clip;int originalFrame=actor.frame;bool armed=actor.showWeapon;
            int frame=bodySequence ? SequenceFrame(progress) : Mathf.FloorToInt(Mathf.Lerp(0,holdFrame,Mathf.Clamp01(progress/.46f)));
            actor.clip=pose;actor.frame=frame;actor.showWeapon=pose.HasWeapon;
            actor.Apply();
            // Keep gameplay muzzle positions, network snapshots and the underlying release animation intact.
            actor.clip=clip;actor.frame=originalFrame;actor.showWeapon=armed;
        }

        void SetTone(float progress)
        {
            sustain.pitch=startPitch*Mathf.Lerp(.83f,1.24f,progress);
            sustain.volume=GameAudio.EffectsGain*(style==Style.Martial?.19f:.30f)*Mathf.Lerp(.5f,1f,progress);
        }

        void LateUpdate()
        {
            if(!channel)
            {
                if(instantEnds<=Time.unscaledTime) Stop();
                return;
            }
            float progress=Mathf.Clamp01((Time.time-started)/length);
            if(!actor || Time.time-started>length+.08f) {Stop();return;}
            bool pause=Time.timeScale<=0f || LanMenu.SoloPaused;
            if(pause!=paused)
            {
                paused=pause;
                if(pause){startVoice.Pause();sustain.Pause();}
                else {startVoice.UnPause();sustain.UnPause();}
            }
            SetTone(progress); Draw(progress);
        }

        void Stop()
        {
            if(startVoice){startVoice.Stop();startVoice.clip=null;}
            if(glow){Destroy(glow.gameObject);glow=null;}
            if(sustain){sustain.Stop();sustain.clip=null;}
            bool restore=channel;
            channel=false;bodySequence=false;pose=null;instantEnds=0f;
            if(restore && actor && actor.isActiveAndEnabled) actor.Apply();
            enabled=false;
        }

        void OnDisable()
        {
            if(channel || instantEnds>0f) Stop();
        }
    }
}
