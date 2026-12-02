using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Plays one looping clip on a character that never fights (hub residents, story NPCs).
    public class NpcIdle : MonoBehaviour
    {
        internal static readonly List<NpcIdle> Residents = new();
        internal Resident Role;
        internal DepthBody Body => body;
        ClipPlayer anim;
        DepthBody body;
        LayeredClip idle, talk;
        bool talking, replica;

        void Awake() => body = GetComponent<DepthBody>();
        void OnEnable() => Residents.Add(this);
        void OnDisable() => Residents.Remove(this);

        public void Init(LayeredCharacterView view, LayeredClip clip, DepthBody b, LayeredClip talkClip = null, bool replica = false)
        {
            body = b;
            anim = new ClipPlayer(view);
            this.replica = replica;
            idle = clip; talk = talkClip;
            anim.Play(idle);
            body.Sync();
        }

        internal void SetTalking(bool speaking)
        {
            if (talking == speaking) return;
            talking = speaking;
            if (anim != null) anim.Play(talking && talk ? talk : idle);
        }

        internal bool Talking => talking && talk;

        void Update()
        {
            if (anim == null || (replica && !Talking)) return;
            anim.Tick(Time.deltaTime);
            body.Sync();
        }
    }
}
