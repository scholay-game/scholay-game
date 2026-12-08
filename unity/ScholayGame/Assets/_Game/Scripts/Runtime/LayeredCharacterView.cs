using UnityEngine;

namespace ScholayGame
{
    public static class GameConst
    {
        public const float PPU = 100f; // pixels per unit; sprites are shown 1:1 at 1920x1080
    }

    /// Draws the far weapon, body, near weapon and gripping hand. A stock can tuck
    /// behind the body, and a sleeve weapon can cover the hand at its cuff.
    /// Facing left = negative X scale on this transform.
    [ExecuteAlways]
    public class LayeredCharacterView : MonoBehaviour
    {
        public LayeredClip clip;
        public WeaponData weapon;
        public HoldTable holds;
        [Min(0)] public int frame;
        public int sortingOrder;
        [Tooltip("Extra recoil rotation in degrees, added on top of the clip's angle.")]
        public float kickNear, kickFar;
        public Color farTint = new Color(0.78f, 0.78f, 0.78f, 1f);
        [Tooltip("False = weapon stowed (DNF gunner rule: the weapon only shows while attacking).")]
        public bool showWeapon = true;
        [Tooltip("Multiplies the weapon scale (used for the 0.05 s pop-in).")]
        public float weaponPop = 1f;
        public Color tint = Color.white;
        [Range(0, 1)] public float flash;
        [Tooltip("Optional material (Scholay/SpriteFlash). Each renderer gets its own copy in play mode.")]
        public Material material;
        MaterialPropertyBlock mpb;

        SpriteRenderer body, over, nearSprite, farSprite, behindBody;
        Transform nearPivot, farPivot;
        ChargeFeedback charge;

        internal void SetCharge(float progress, string hero = null)
        {
            if (!charge && progress >= 0f) charge = gameObject.AddComponent<ChargeFeedback>();
            if (charge) charge.SetProgress(this, progress, hero);
        }

        void OnEnable() { Build(); Apply(); }
        void OnValidate() { if (isActiveAndEnabled) { Build(); Apply(); } }
        void LateUpdate() => Apply();

        void Build()
        {
            if (body) return;
            farPivot = Child("FarWeapon", transform);
            farSprite = Renderer("Sprite", farPivot);
            body = Renderer("Body", transform);
            nearPivot = Child("NearWeapon", transform);
            nearSprite = Renderer("Sprite", nearPivot);
            over = Renderer("Over", transform);
        }

        Transform Child(string n, Transform parent)
        {
            var t = parent.Find(n);
            if (!t) { t = new GameObject(n).transform; t.SetParent(parent, false); }
            return t;
        }

        SpriteRenderer Renderer(string n, Transform parent)
        {
            var t = Child(n, parent);
            var r = t.GetComponent<SpriteRenderer>();
            if (!r) r = t.gameObject.AddComponent<SpriteRenderer>();
            // one material instance per renderer: batch-mode captures mix up textures when sprites share a material
            if (Application.isPlaying) r.material = new Material(material ? material : r.sharedMaterial);
            return r;
        }

        public void Apply()
        {
            if (!body) Build();
            if (behindBody) behindBody.enabled = false;
            if (!clip || clip.FrameCount == 0)
            {
                body.sprite = over.sprite = nearSprite.sprite = farSprite.sprite = null;
                return;
            }
            int f = Mathf.Clamp(frame, 0, clip.FrameCount - 1);
            body.sprite = clip.body[f];
            over.sprite = clip.over.Length > f ? clip.over[f] : null;
            body.sortingOrder = sortingOrder;
            over.sortingOrder = sortingOrder + 2;
            body.color = over.color = tint;
            Place(clip.near, nearPivot, nearSprite, f, kickNear, sortingOrder + 1, tint);
            Place(clip.far, farPivot, farSprite, f, kickFar, sortingOrder - 1, farTint * tint);
            if (Application.isPlaying)
            {
                if (mpb == null) mpb = new MaterialPropertyBlock();
                foreach (var r in new[] { body, over, nearSprite, farSprite, behindBody })
                {
                    if (!r) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetFloat("_Flash", flash);
                    r.SetPropertyBlock(mpb);
                }
            }
        }

        /// Give all four layers their own copy of a material (e.g. Scholay/SpriteFlash for hit flashes).
        public void SetMaterial(Material m)
        {
            material = m;
            if (!body) Build();
            if (!m || !Application.isPlaying) return;
            foreach (var r in new[] { body, over, nearSprite, farSprite, behindBody })
                if (r) r.material = new Material(m);
        }

        /// Local position of the near hand (grip) in this frame, for effects; null when the clip has no weapon slot.
        public Vector3? GripWorld()
        {
            if (!clip || !clip.near.present) return null;
            int f = Mathf.Clamp(frame, 0, clip.FrameCount - 1);
            if (!clip.near.VisibleAt(f)) return null;
            return transform.TransformPoint(clip.near.grip[f]);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Transform VisibleNearWeapon => nearSprite && nearSprite.enabled && showWeapon && weapon && clip ? nearSprite.transform : null;
#endif

        void Place(ProxyTrack track, Transform pivot, SpriteRenderer sr, int f, float kick, int order, Color tint)
        {
            bool on = weapon && showWeapon && track.VisibleAt(f);
            sr.enabled = on;
            if (!on) return;
            var hold = holds ? holds.Find(clip.id, weapon.HoldId) : null;
            float scale = (hold != null ? hold.scale : 1f) * weaponPop;
            pivot.localPosition = track.grip[f];
            pivot.localRotation = Quaternion.Euler(0, 0, track.angle[f] + (hold != null ? hold.angle : 0f) + kick);
            pivot.localScale = new Vector3(scale, scale, 1f);
            sr.transform.localPosition = hold != null
                ? new Vector3(hold.offsetPixels.x / GameConst.PPU, -hold.offsetPixels.y / GameConst.PPU, 0)
                : Vector3.zero;
            var look = clip.weaponVariant.Length > f ? weapon.Variant(clip.weaponVariant[f]) : weapon;
            if (sr == nearSprite && look.behindBody && look.inFront)
            {
                if (!behindBody) behindBody = Renderer("BehindBody", sr.transform);
                behindBody.sprite = look.behindBody;
                behindBody.sortingOrder = sortingOrder - 1;
                behindBody.color = tint;
                behindBody.enabled = true;
                sr.sprite = look.inFront;
            }
            else sr.sprite = look.sprite;
            sr.sortingOrder = sr == nearSprite && look.coversNearHand ? sortingOrder + 3 : order;
            sr.color = tint;
        }

        /// World-space firing direction of the near (or far) weapon, mirrored when facing left.
        public Vector2 AimDirection(bool far = false)
        {
            var pivot = far ? farPivot : nearPivot;
            if (!pivot) return Vector2.right * Mathf.Sign(transform.lossyScale.x);
            Vector2 r = pivot.rotation * Vector3.right;
            return new Vector2(r.x * Mathf.Sign(transform.lossyScale.x), r.y);
        }

        /// World position of the muzzle for "near" (default) or "far" weapon; null if no weapon there.
        public Vector3? MuzzleWorld(bool far = false)
        {
            if (!clip) return null;
            if (!far && clip.HasBakedWeapon)
                return transform.TransformPoint(clip.bakedMuzzle[Mathf.Clamp(frame, 0, clip.FrameCount - 1)]);
            if (!weapon) return null;
            var track = far ? clip.far : clip.near;
            if (!track.present) return null;
            return (far ? farSprite : nearSprite).transform.TransformPoint(weapon.muzzle);
        }
    }
}
