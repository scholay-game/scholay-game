using UnityEngine;

namespace ScholayGame
{
    [DefaultExecutionOrder(150)]
    internal sealed class ChargeFeedback : MonoBehaviour
    {
        static readonly Color Ice = new Color32(130, 224, 245, 255);
        static readonly Color Violet = new Color32(128, 101, 203, 255);
        static readonly Color Hot = new Color32(255, 226, 131, 255);
        // 热烈's charge is the first effect made the 地下城 way (planning/特效制作规范.md, 光): a high-resolution rainbow
        // swirl added as light at the staff tip, cut from a text-to-video clip (FxLib zebra-charge), showing the frame
        // that matches how full the charge is, and a burst of rainbow stars at the release (zebra-release). Without
        // those clips, and for the other heroes, the glints below stay.
        const string RainbowHero = "zebra", RainbowCharge = "zebra-charge", RainbowRelease = "zebra-release";
        const float RainbowWidth = 1.05f;   // world width of a charge frame; the full swirl nearly fills it
        readonly SpriteRenderer[] motes = new SpriteRenderer[4];
        SpriteRenderer rainbow;
        AudioSource tone;
        LayeredCharacterView view;
        string hero;
        float progress = -1f, spin;
        bool ready;

        /// The roster id of seat character index i (ActorFrame.character), or null.
        internal static string HeroAt(int i) => i >= 0 && i < CharacterDef.Roster.Count ? CharacterDef.Roster[i].id : null;

        internal void SetProgress(LayeredCharacterView owner, float value, string heroId = null)
        {
            if (value < 0f)
            {
                if (progress >= 0f) Silence();
                return;
            }
            view = owner;
            hero = heroId;
            progress = value;
            if (!motes[0])
            {
                for (int i = 0; i < motes.Length; i++)
                {
                    var node = new GameObject("Charge glint");
                    node.transform.SetParent(transform, false);
                    var sr = node.AddComponent<SpriteRenderer>();
                    sr.sprite = SpriteFactory.Get(i == 0 ? SpriteFactory.Kind.Star : SpriteFactory.Kind.Square);
                    motes[i] = sr;
                }
                tone = gameObject.AddComponent<AudioSource>();
                tone.playOnAwake = false;
                tone.loop = true;
                tone.spatialBlend = 0f;
                tone.clip = Resources.Load<AudioClip>("GameAudio/charge-hum");
            }
            if (!ready && value >= .995f)
            {
                GameAudio.At(GameAudio.Cue.ChargeReady, transform.position.x);
                ready = true;
            }
        }

        void OnDisable() => Silence();

        void Silence()
        {
            progress = -1f; ready = false;
            if (tone) tone.Stop();
            foreach (var sr in motes) if (sr) sr.enabled = false;
            if (rainbow) rainbow.enabled = false;
        }

        /// 热烈's swirl at the staff tip: it grows with the charge (the clip's frames are the swirl growing), turns all
        /// the time and breathes once the charge is full. Added as light, so the room and the hero show through it.
        bool ShowRainbow(Vector3 anchor)
        {
            var clip = hero == RainbowHero ? FxClip.Get(RainbowCharge) : null;
            if (clip == null || !FxClip.Additive)
            {
                if (rainbow) rainbow.enabled = false;
                return false;
            }
            if (!rainbow)
            {
                var node = new GameObject("Charge rainbow");
                node.transform.SetParent(transform, false);
                rainbow = node.AddComponent<SpriteRenderer>();
                rainbow.sharedMaterial = FxClip.Additive;
            }
            int last = clip.frames.Length - 1, frame = Mathf.Clamp(Mathf.RoundToInt(progress * last), 0, last);
            rainbow.sprite = clip.frames[frame];
            spin = Mathf.Repeat(spin + Time.deltaTime * (ready ? 260f : 150f), 360f);
            float scale = Mathf.Max(.001f, Mathf.Abs(view.transform.lossyScale.y));
            // the swirl grows forward from the staff tip, so its white middle stays off her snout
            rainbow.transform.position = anchor + (Vector3)(view.AimDirection() * (RainbowWidth * .2f * frame / Mathf.Max(1, last)));
            rainbow.transform.rotation = Quaternion.Euler(0, 0, -spin);
            rainbow.transform.localScale = Vector3.one * (RainbowWidth / rainbow.sprite.bounds.size.x / scale);
            rainbow.color = new Color(1f, 1f, 1f, ready ? .84f + .16f * Mathf.Sin(Time.time * 13f) : 1f);
            rainbow.sortingOrder = view.sortingOrder + 8;
            rainbow.enabled = true;
            foreach (var sr in motes) sr.enabled = false;
            return true;
        }

        void LateUpdate()
        {
            if (progress < 0f || !view) return;
            bool paused = Time.timeScale <= 0f || LanMenu.SoloPaused;
            float gain = GameAudio.EffectsGain;
            if (paused || gain <= 0f) tone.Pause();
            else
            {
                tone.volume = gain * Mathf.Lerp(.22f, .40f, progress);
                tone.pitch = Mathf.Lerp(.70f, 1.36f, progress);
                if (!tone.isPlaying && tone.clip) { tone.UnPause(); if (!tone.isPlaying) tone.Play(); }
            }
            Vector3 anchor = view.MuzzleWorld() ?? view.GripWorld() ?? view.transform.TransformPoint(new Vector3(.38f, .97f, 0));
            if (ShowRainbow(anchor)) return;
            float t = Time.time, pulse = .5f + .5f * Mathf.Sin(t * (ready ? 13f : 7f));
            for (int i = 0; i < motes.Length; i++)
            {
                var sr = motes[i];
                float cycle = Mathf.Repeat(t * 2f + i / 3f, 1f);
                float angle = (i * 2.39996f) + t * 2f;
                var offset = i == 0 ? Vector2.zero : new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)) * (.10f + (1 - cycle) * .29f);
                sr.transform.position = anchor + (Vector3)offset;
                float width = i == 0 ? Mathf.Lerp(.14f, .30f, progress) * (.86f + .24f * pulse) : .045f + cycle * .025f;
                float scale = Mathf.Max(.001f, Mathf.Abs(view.transform.lossyScale.y));
                sr.transform.localScale = Vector3.one * (width / sr.sprite.bounds.size.x / scale);
                sr.transform.rotation = Quaternion.Euler(0,0, i == 0 ? 0f : 45f);
                sr.color = i == 0 ? (ready ? Hot : Ice) : Color.Lerp(Violet,Ice,cycle);
                sr.sortingOrder = view.sortingOrder + 8; sr.enabled = true;
            }
        }

        /// hero: the shooter's roster id; 热烈 ("zebra") bursts into rainbow stars, a little ahead of the staff tip so
        /// the white flash does not sit on her face.
        internal static void Release(Vector3 muzzle, float angle, float power, int order, string hero = null)
        {
            if (power <= 1f) return;
            float strength = Mathf.Clamp01(power - 1f);
            Vector2 dir = Quaternion.Euler(0,0,angle) * Vector2.right;
            var core = strength > .9f ? Hot : Ice;
            GameAudio.At(GameAudio.Cue.ChargeRelease, muzzle.x, Mathf.Lerp(1.12f, .90f, strength));
            // guests play this themselves from the seat frames, so it is not shared
            if (hero == RainbowHero && FxClip.Play(RainbowRelease, muzzle + (Vector3)(dir * .3f), order + 1,
                    width: 1.5f + .6f * strength, velocity: dir * .35f, seconds: .5f, fade: .12f, light: 1f))
                return;
            if (!FxClip.Play("charge-release",muzzle,order+1,width:.8f+.45f*strength,velocity:dir*.5f,seconds:.26f,fade:.06f))
                Fx.Spawn(SpriteFactory.Kind.Star,muzzle,core,.13f,.60f+.30f*strength,dir*2.6f,growTo:.12f,angle:angle,order:order+1);
        }

        internal static void Impact(Vector3 point, Vector2 dir, float power, int order)
        {
            float strength = Mathf.Clamp01(power - 1f);
            int count = strength > .9f ? 8 : 5;
            float radius = .78f + strength * .78f;
            if (!FxClip.Play("charge-impact",point,order+2,width:radius*1.5f,seconds:.42f,fade:.1f))
                Fx.Spawn(SpriteFactory.Kind.Ring,point,Violet,.21f,.28f,growTo:radius,order:order);
            float tilt = dir.x < 0f ? 160f : 20f;
            for (int i = 0; i < count; i++)
            {
                Vector2 ray = Quaternion.Euler(0,0,tilt+360f*i/count)*Vector2.right;
                Fx.Spawn(SpriteFactory.Kind.Square,point+(Vector3)(ray*.12f),i%2==0?Ice:Hot,.22f,.075f,
                    ray*(3.1f+strength*2f),1.4f,growTo:.025f,angle:45f,order:order+1);
            }
        }
    }
}
