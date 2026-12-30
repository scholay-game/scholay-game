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
        /// Every co-op machine stands this one itself, as part of its room (FunCounter): the host does not send it.
        internal bool ownOnEach;
        ClipPlayer anim;
        DepthBody body;
        LayeredCharacterView view;
        LayeredClip idle, talk, walk, held, heldTalk;
        bool talking, replica, walking, posed, landing, stays;
        Vector2 last;

        void Awake() => body = GetComponent<DepthBody>();
        void OnEnable() => Residents.Add(this);
        void OnDisable() => Residents.Remove(this);

        public void Init(LayeredCharacterView view, LayeredClip clip, DepthBody b, LayeredClip talkClip = null, bool replica = false)
        {
            body = b; this.view = view;
            anim = new ClipPlayer(view);
            this.replica = replica;
            idle = clip; talk = talkClip;
            anim.Play(idle);
            body.Sync();
            last = new Vector2(body.x, body.depth);
        }

        /// Several of a kind side by side: each begins at another frame.
        internal void StartAt(int frame) => anim.Play(idle, restart: true, startFrame: frame);

        /// A clip to play while something (NpcWalk) moves the character; without one it slides in its idle pose.
        internal void SetWalkClip(LayeredClip clip) => walk = clip;

        /// What it does standing still from now on.
        internal void SetRest(LayeredClip clip)
        {
            if (!clip || idle == clip) return;
            idle = clip;
            if (anim != null) anim.Play(Current);
        }

        /// What it does while it speaks, from now on.
        internal void SetTalk(LayeredClip clip)
        {
            if (talk == clip) return;
            talk = clip;
            if (talking && !stays && anim != null) anim.Play(Current);
        }

        internal void SetTalking(bool speaking)
        {
            if (talking == speaking) return;
            talking = speaking;
            if (anim == null) return;
            if (!stays) anim.Play(Current);
            else if (speaking && heldTalk) { anim.Play(heldTalk); landing = false; }
            else if (heldTalk) Perform(held, true, true, heldTalk);
        }

        /// On a ladder (SkyLift): it shows this frame and nothing of its own.
        internal void Pose(LayeredClip clip, int frame, bool loop = false)
        {
            posed = true;
            if (clip) anim.Hold(clip, loop ? (int)Mathf.Repeat(frame, clip.FrameCount) : frame);
        }

        /// Off the ladder: the landing runs on from `frame`, then it rests.
        internal void Release(LayeredClip clip, int frame)
        {
            posed = stays = false; landing = clip;
            last = new Vector2(body.x, body.depth);
            if (clip) anim.Play(clip, false, false, true, frame); else anim.Play(Current);
        }

        /// One motion from its first frame (StoryTheatre), then rest again; `stay`: its last frame holds until the next motion,
        /// at once with `atEnd`, and `spoken` plays while it speaks there (lying down).
        internal void Perform(LayeredClip clip, bool stay = false, bool atEnd = false, LayeredClip spoken = null)
        {
            if (!clip) return;
            posed = false; landing = true; stays = stay; walking = false;
            last = new Vector2(body.x, body.depth);
            held = stay ? clip : null; heldTalk = spoken;
            if (atEnd) anim.Hold(clip, clip.FrameCount - 1); else anim.Play(clip, false, false, true);
        }
        /// The motion whose last frame it holds, if any.
        internal LayeredClip Held => stays ? held : null;

        /// Back to standing, whatever motion it held.
        internal void AtEase()
        {
            posed = landing = stays = false;
            if (anim != null) anim.Play(Current);
        }

        /// Still up in the plane: no picture and no shadow on the floor.
        internal void Aloft(bool on)
        {
            if (body.shadow && body.shadow.gameObject.activeSelf == on) body.shadow.gameObject.SetActive(!on);
        }

        LayeredClip Current => talking && talk ? talk : walking && walk ? walk : idle;

        internal bool Talking => talking && talk;

        void Update()
        {
            if (anim == null || (replica && !Talking)) return;
            var at = new Vector2(body.x, body.depth);
            bool moving = (at - last).sqrMagnitude > 1e-8f;
            last = at;
            if (posed) { view.sortingOrder = body.SortingOrder; body.Sync(); return; }
            if (landing && (anim.Finished && !stays || moving && !stays)) { landing = false; anim.Play(Current); }
            if (walk && moving != walking) { walking = moving; anim.Play(Current); }
            anim.Tick(Time.deltaTime);
            if (!replica) view.sortingOrder = body.SortingOrder;   // in among the heroes and what stands in the room (a guest is told its order)
            body.Sync();
        }
    }
}
