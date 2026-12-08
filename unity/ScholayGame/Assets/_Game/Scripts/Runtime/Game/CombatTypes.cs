using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// How a hit makes the target react (ANIMATIONS.md, "打击类型").
    public enum HitType { Light, Heavy, Launch, Down }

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
        public bool rhinoCell;
        public Element element;   // what the hit looks like: fire, shock, ice or life bursts instead of the plain spark
        /// Status ticks / detonations: lose HP only, no stun, no hit-stop, no knock-back.
        public bool tick;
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
        /// Drawn projectile (GameSprites id, pointing right) and its length in world units; the procedural shape is the fallback.
        public string shotArt; public float shotArtLength = 0.5f;
        /// Blunderbuss (火铳): pellets fan out in a cone (up/down and across depth), each with its own speed and reach,
        /// slow down and droop, under a big cloud of smoke.
        public bool blunderbuss; public float coneDeg = 14f, airConeDeg = 18f;
        public HitType meleeHit = HitType.Launch;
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
                id = "rhino", displayName = "牛犀犀", weaponId = "schoolbag", weaponName = "球棒铁花",
                idleClipId = "rhino-schoolbag-idle", walkClipId = "rhino-schoolbag-walk", groundRunId = "rhino-schoolbag-run", jumpClipId = "rhino-schoolbag-jump", meleeClip = "horn-butt",
                ammo = 0, fireInterval = 0.5f, jumpThrowInterval = 0.42f, dmgMin = 44, dmgMax = 60,
                range = 7f, bulletSpeed = 17.5f, shotSprite = SpriteFactory.Kind.Circle, shotArt = "shot-schoolbag-ball", shotArtLength = 0.36f,
                hit = HitType.Light, knock = 4.5f, pushback = 0, recoil = 0,
                meleeHit = HitType.Launch, meleeDamage = 38 },
            new CharacterDef {
                id = "gorilla", displayName = "巴克", weaponId = "shotgun-basic", weaponName = "双管霰弹枪",
                jumpClipId = "gorilla-jump",
                ammo = 2, reloadSeconds = 0.8f, fireInterval = 0.18f, dmgMin = 15, dmgMax = 19,
                shellCritChance = 0.25f, shellCritDamageBonus = 0.5f,
                pellets = 9, spreadDepth = 1.3f, range = 7f, bulletSpeed = 24f, blunderbuss = true, coneDeg = 14f,
                hit = HitType.Heavy, knock = 8f, shake = 0.16f, recoil = 16f, pushback = 0.12f,
                shotSprite = SpriteFactory.Kind.ShotTracer, shotColor = Color.white,
                meleeHit = HitType.Down, meleeDamage = 55, meleeRange = 1.7f, walkSpeed = 2.7f, runSpeed = 5.2f },
            new CharacterDef {
                id = "giraffe", displayName = "雅美", weaponId = "bow-leaf", weaponName = "叶子弓",
                jumpClipId = "giraffe-jump",
                ammo = 0, fireInterval = 0.42f, dmgMin = 36, dmgMax = 50, bulletSpeed = 28f,
                hit = HitType.Light, knock = 5f, recoil = 0f, pushback = 0f,
                shotScale = 1.9f, shotColor = new Color32(170, 240, 170, 255), shotArt = "shot-arrow", shotArtLength = 0.9f,
                meleeHit = HitType.Light, meleeDamage = 34, meleeRange = 1.9f },
            new CharacterDef {
                id = "zebra", displayName = "热烈", weaponId = "wand-rainbow", weaponName = "彩虹法杖",
                jumpClipId = "zebra-jump",
                // a staff: every swing launches a magic orb; unlimited, no reload
                ammo = 0, fireInterval = 0.45f, dmgMin = 30, dmgMax = 40, bulletSpeed = 16f, range = 13f,
                hit = HitType.Light, knock = 4f, shake = 0.06f, recoil = 18f, pushback = 0f,
                shotScale = 2.4f, shotColor = new Color32(255, 170, 230, 255), shotSprite = SpriteFactory.Kind.Circle, shotArt = "shot-orb", shotArtLength = 1.0f,
                meleeHit = HitType.Launch, meleeDamage = 36 },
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
        public static Transform Shadow(Transform owner, float width)
        {
            var go = new GameObject(owner.name + "Shadow");
            go.transform.SetParent(owner.parent);
            go.transform.localScale = new Vector3(width, 0.16f, 1);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SceneAmbience.Contact;
            sr.color = new Color32(0x1E, 0x33, 0x2C, 0x66);
            sr.sortingOrder = -10;
            if (owner.TryGetComponent<DepthBody>(out var body))
                go.AddComponent<ContactShadow>().Init(body, sr, width);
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
