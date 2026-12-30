using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// How a hit makes the target react (ANIMATIONS.md, "打击类型").
    public enum HitType { Light, Heavy, Launch, Down }

    /// What a charged shot bursts into on an enemy: her magic, or the thrown thing itself (Shot.Dress).
    /// Plain: none, an arrow or a thrown blade hits as it always does (ShotTrail).
    /// Gun: a round of 巴克's 速射 guns, chips and grains of its own (GunFx.Hit), once for all the pellets of a shot on one body (chargeAccent).
    /// Star, Plume: none either, 螳螂忍者's shuriken and 白鹤镖客's feathered dart, each with a hit sound of its own (GameAudio.HitSound).
    public enum ChargeBurst : byte { Magic, Stone, Lava, Vine, Plain, Star, Plume, Gun }

    public struct HitInfo
    {
        public int damage;
        public HitType type;
        public float dirX, knock, shake;
        public Vector3 point;
        public bool big, critical;
        public MeleeStyle meleeStyle;
        public bool meleeFinisher;
        public float chargePower;
        public bool chargeAccent;
        public ChargeBurst chargeBurst;   // what a full charge bursts into
        public bool rhinoCell;
        public Element element;   // what the hit looks like: fire, shock, ice or life bursts instead of the plain spark
        /// Status ticks / detonations: lose HP only, no stun, no hit-stop, no knock-back.
        public bool tick;
        /// Whom the damage counts for (a summon's master, a burn's giver); DamageSystem fills it in.
        public ICombatant owner;
    }

    /// One playable character: which clips and weapon it uses and how its weapon feels.
    /// Kept in code for now (tuning table); move to ScriptableObjects once the numbers settle.
    public class CharacterDef
    {
        public string id, displayName, weaponId, weaponName;
        public string idleClipId, walkClipId, groundRunId, jumpClipId;
        public string shootClip = "shoot", meleeClip = "melee";
        public int ammo = 6;                 // 0 = unlimited (no reload)
        public float reloadSeconds = 0.9f, fireInterval = 0.24f;
        /// 长按 J: how long it takes to charge full, and how long after a charged shot the next charge can begin (主创 12-27: it
        /// was .75 s for all with no rest, 「非常无脑」, 巴克 most of all).
        public float chargeSeconds = 1.1f, chargeRest = 0.8f;
        public float jumpThrowInterval;
        public float bulletSpeed = 22f, range = 30f;
        public int pellets = 1;              // shotgun: several pellets fanning out over depth lines
        public float spreadDepth;            // depth offset of the outermost pellets at full range
        public int pierce = 1;               // rifle: how many targets one shot goes through
        public int dmgMin = 30, dmgMax = 42;
        public float shellCritChance, shellCritDamageBonus;
        public HitType hit = HitType.Light;
        public float knock = 4.5f, shake = 0.08f, recoil = 10f, pushback = 0.05f;
        public float shotScale = 1.4f;
        public Color shotColor = Color.white;
        public SpriteFactory.Kind shotSprite = SpriteFactory.Kind.Bullet;   // magic orbs use a round sprite
        /// The hero's own school growth (SchoolGrowth; 主创 12-22: heroes may be strong at different times of a run): what J and K
        /// start at, and how much a school's learned levels add. The table the lead agreed on 12-22, in % of the four's average for
        /// chapters 1-2 / 3-4 / 5-6: 牛犀犀 100/95/100, 巴克 120/95/85, 雅美 90/90/120, 热烈 90/120/95, nobody past 120 or under 85.
        /// Provisional numbers of 12-25: the gain is each hero's own too (巴克 grows least, 雅美 most), measured in three bot runs
        /// with 巴克 at .48 and 雅美 at .62; .42 and .80 are worked out from those on paper, no bot has played them.
        public float growthStart = 0.65f, growthGain = 1.37f;
        /// Drawn projectile (GameSprites id, pointing right) and its length in world units; the procedural shape is the fallback.
        public string shotArt; public float shotArtLength = 0.5f;
        public string gun;   // 巴克's 速射 guns: whose rounds these are (GunFx)
        /// Blunderbuss (火铳): pellets fan out in a cone (up/down and across depth), each with its own speed and reach,
        /// slow down and droop, under a big cloud of smoke.
        public bool blunderbuss; public float coneDeg = 14f, airConeDeg = 18f;
        public HitType meleeHit = HitType.Launch;
        /// The four-hit K combo (3b, 12-18): what each hit does, when the hero has its own third hit (Clips.melee3). Heroes
        /// and forms with only three K clips keep the old rule: light, light, then meleeHit.
        public HitType[] comboHits;
        /// The third K's clip when it is not <weapon>-melee-3 (牛犀犀's horn butt, without the bat).
        public string meleeThirdClip;
        public int meleeDamage = 40;
        public float meleeRange = 1.5f;
        public float walkSpeed = 3.0f, runSpeed = 5.8f, depthSpeed = 2.6f;   // run ≈ 3.6x a grunt: you can always get away

        public bool Unlimited => ammo <= 0;
        public bool ThrowsBall => weaponId == "schoolbag";

        /// Item proc coefficient of one pellet: a whole volley counts about as much as one bullet (SYSTEMS.md rule 3).
        public float PelletProcCoef => pellets > 1 ? Mathf.Max(0.25f, 1f / pellets) : 1f;

        public static readonly List<CharacterDef> Roster = new List<CharacterDef>
        {
            new CharacterDef {
                id = "rhino", displayName = "牛犀犀", growthStart = 0.64f, weaponId = "schoolbag", weaponName = "球棒铁花",
                idleClipId = "rhino-schoolbag-idle", walkClipId = "rhino-schoolbag-walk", groundRunId = "rhino-schoolbag-run", jumpClipId = "rhino-schoolbag-jump", meleeClip = "horn-flip", meleeThirdClip = "horn-butt",
                ammo = 0, fireInterval = 0.5f, jumpThrowInterval = 0.42f, dmgMin = 44, dmgMax = 60,
                range = 7f, bulletSpeed = 17.5f, shotSprite = SpriteFactory.Kind.Circle, shotArt = "shot-schoolbag-ball", shotArtLength = 0.36f,
                hit = HitType.Light, knock = 4.5f, pushback = 0, recoil = 0,
                meleeHit = HitType.Launch, meleeDamage = 38,
                comboHits = new[] { HitType.Light, HitType.Light, HitType.Down, HitType.Launch } },
            new CharacterDef {
                id = "gorilla", displayName = "巴克", growthStart = 0.42f, growthGain = 0.8f, weaponId = "shotgun-basic", weaponName = "双管霰弹枪",
                jumpClipId = "gorilla-jump",
                ammo = 2, reloadSeconds = 0.8f, fireInterval = 0.18f, chargeSeconds = 1.7f, dmgMin = 15, dmgMax = 19,
                shellCritChance = 0.25f, shellCritDamageBonus = 0.5f,
                pellets = 9, spreadDepth = 1.3f, range = 7f, bulletSpeed = 24f, blunderbuss = true, coneDeg = 14f,
                hit = HitType.Heavy, knock = 8f, shake = 0.16f, recoil = 16f, pushback = 0.12f,
                shotSprite = SpriteFactory.Kind.ShotTracer, shotColor = Color.white,
                meleeHit = HitType.Down, meleeDamage = 55, meleeRange = 1.7f, walkSpeed = 2.7f, runSpeed = 5.2f,
                comboHits = new[] { HitType.Light, HitType.Light, HitType.Light, HitType.Down } },
            new CharacterDef {
                id = "giraffe", displayName = "雅美", growthStart = 0.8f, growthGain = 4f, weaponId = "bow-leaf", weaponName = "叶子弓",
                jumpClipId = "giraffe-jump",
                ammo = 0, fireInterval = 0.42f, dmgMin = 36, dmgMax = 50, bulletSpeed = 28f,
                hit = HitType.Light, knock = 5f, recoil = 0f, pushback = 0f,
                shotScale = 1.9f, shotColor = new Color32(170, 240, 170, 255), shotArt = "shot-arrow", shotArtLength = 0.9f,
                meleeHit = HitType.Light, meleeDamage = 34, meleeRange = 1.9f,
                comboHits = new[] { HitType.Light, HitType.Light, HitType.Light, HitType.Down } },
            new CharacterDef {
                id = "zebra", displayName = "热烈", growthStart = 0.98f, weaponId = "sword-peach", weaponName = "桃木剑",
                jumpClipId = "zebra-jump",
                // a peach-wood sword (12-18 lead: 茅山术): every thrust sends a paper talisman; unlimited, no reload
                ammo = 0, fireInterval = 0.45f, chargeSeconds = 1.2f, dmgMin = 30, dmgMax = 40, bulletSpeed = 16f, range = 13f,
                hit = HitType.Light, knock = 4f, shake = 0.06f, recoil = 18f, pushback = 0f,
                shotScale = 2.4f, shotColor = Color.white, shotSprite = SpriteFactory.Kind.Circle, shotArt = "shot-talisman", shotArtLength = .62f,
                meleeHit = HitType.Launch, meleeDamage = 36,
                comboHits = new[] { HitType.Light, HitType.Light, HitType.Launch, HitType.Down } },
        };
    }

    /// Advances a LayeredClip on a view (loop / once / ping-pong).
    public class ClipPlayer
    {
        public readonly LayeredCharacterView view;
        public LayeredClip Clip { get; private set; }
        public bool Finished { get; private set; }
        float t; int frame, dir = 1; bool loop, ping, held;

        public ClipPlayer(LayeredCharacterView v) { view = v; }

        public void Play(LayeredClip clip, bool looping = true, bool pingPong = false, bool restart = false, int startFrame = 0)
        {
            if (clip == Clip && !restart && !held) { loop = looping; return; }
            held = false;
            Clip = clip; loop = looping; ping = pingPong; t = 0; dir = 1; Finished = false;
            frame = clip && clip.FrameCount > 0 ? Mathf.Clamp(startFrame, 0, clip.FrameCount - 1) : 0;
            Push();
        }

        /// How far through its loop the clip is, 0..1 (frame and time within it).
        public float Phase
        {
            get
            {
                if (!Clip || Clip.FrameCount == 0) return 0f;
                float into = 0f, total = 0f;
                for (int i = 0; i < Clip.FrameCount; i++)
                {
                    float len = Seconds(Clip, i);
                    if (i < frame) into += len;
                    total += len;
                }
                return total > 0f ? Mathf.Repeat((into + Mathf.Min(t, Seconds(Clip, frame))) / total, 1f) : 0f;
            }
        }

        /// Loop `clip` from the same point of the step: walk and run strips both start on the same foot, so a switch
        /// between them carries on the stride instead of starting it again.
        public void PlayInStep(LayeredClip clip, float phase)
        {
            if (clip == Clip && !held) { loop = true; return; }
            Play(clip, true, false, true);
            if (!clip || clip.FrameCount == 0) return;
            float at = Mathf.Repeat(phase, 1f) * Cycle(clip);
            frame = 0;
            while (frame < clip.FrameCount - 1 && at >= Seconds(clip, frame)) { at -= Seconds(clip, frame); frame++; }
            t = at;
            Push();
        }

        internal static float Seconds(LayeredClip clip, int i) => clip.frameSeconds.Length > i ? clip.frameSeconds[i] : 0.1f;

        /// Seconds of one pass through the clip.
        public static float Cycle(LayeredClip clip)
        {
            if (!clip) return 0f;
            float total = 0f;
            for (int i = 0; i < clip.FrameCount; i++) total += Seconds(clip, i);
            return total;
        }

        /// Show one fixed frame (clamped); stops automatic playback of that clip.
        public void Hold(LayeredClip clip, int f)
        {
            Clip = clip; loop = false; Finished = true; held = true; t = 0;
            frame = clip ? Mathf.Clamp(f, 0, Mathf.Max(0, clip.FrameCount - 1)) : 0;
            Push();
        }

        public void Tick(float dt, float speed = 1f)
        {
            if (!Clip || Clip.FrameCount == 0 || Finished) return;
            t += dt * speed;
            float len = Clip.frameSeconds.Length > frame ? Clip.frameSeconds[frame] : 0.1f;
            while (t >= len)
            {
                t -= len;
                int n = Clip.FrameCount;
                if (ping && n > 1)
                {
                    if (frame + dir >= n || frame + dir < 0) dir = -dir;
                    frame += dir;
                }
                else if (frame + 1 < n) frame++;
                else if (loop) frame = 0;
                else { Finished = true; break; }
            }
            Push();
        }

        void Push() { view.clip = Clip; view.frame = frame; }
    }

    public static class WorldUtil
    {
        /// Floor shadow as a sibling (ignores the owner's flip and squash).
        /// Furniture keeps the faint one it was painted with; an actor's is darker and larger (ContactShadow.Dark / Wide / Deep).
        public static Transform Shadow(Transform owner, float width, bool furniture = false)
        {
            var go = new GameObject(owner.name + "Shadow");
            go.transform.SetParent(owner.parent);
            go.transform.localScale = new Vector3(width, 0.16f, 1);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SceneAmbience.Contact;
            sr.color = new Color32(0x1E, 0x33, 0x2C, 0x66);
            sr.sortingOrder = -10;
            if (owner.TryGetComponent<DepthBody>(out var body))
                go.AddComponent<ContactShadow>().Init(body, sr, width, !furniture);
            return go.transform;
        }

        public static SpriteRenderer Rect(Transform parent, string name, Vector3 pos, Vector2 size, Color color, int order,
                                          SpriteFactory.Kind kind = SpriteFactory.Kind.Square)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(size.x / 0.32f, size.y / 0.32f, 1);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteFactory.Get(kind);
            sr.color = color;
            sr.sortingOrder = order;
            sr.material = new Material(sr.sharedMaterial);
            return sr;
        }
    }
}
