using UnityEngine;

namespace ScholayGame
{
    [DefaultExecutionOrder(200)]
    internal sealed class ContactShadow : MonoBehaviour
    {
        /// An actor's shadow: how dark, how much wider than the width it was given, and its depth on the screen
        /// (do shadowdark / shadowwide / shadowdeep).
        internal static float Dark = .72f, Wide = 1.4f, Deep = .26f;

        /// The height at which the shadow is widest and faintest (a crate under its canvas comes from much higher than a jump).
        internal float Reach = 2.4f;
        /// 1 as it is, 0 none (something fading away, or not out of its chest yet).
        internal float Fade = 1f;

        bool actor;
        DepthBody caster;
        SpriteRenderer contact, projection;
        Vector3 restScale;
        Color restColor;
        float width;
        int restOrder;

        /// Who casts it (LanWorld hides a shadow with its hero: it is the hero's sibling, not its child).
        internal GameObject Caster => caster ? caster.gameObject : null;
        /// The long shadow thrown by a room light, if there is one now.
        internal GameObject Projection => projection ? projection.gameObject : null;

        internal void Init(DepthBody body, SpriteRenderer shadow, float worldWidth, bool isActor)
        {
            caster = body;
            contact = shadow;
            restOrder = shadow.sortingOrder;
            restColor = shadow.color;
            restScale = transform.localScale;
            width = worldWidth;
            actor = isActor;
        }

        void LateUpdate()
        {
            if (!caster) { Destroy(gameObject); return; }   // whoever cast it is gone
            using var cost = FloorShadow.Cost.Auto();
            if (!caster.gameObject.activeInHierarchy)
            {
                contact.color = Color.clear;
                if (projection) projection.enabled = false;
                return;
            }
            float lift = Mathf.Clamp01(caster.height / Reach);
            Casts = "";
            if (actor && FloorShadow.Kind > 0) { Sharp(); return; }
            FloorShadow.Soft(contact, restOrder);
            if (actor) { restScale = new Vector3(width * Wide, Deep, 1f); restColor = new Color(.015f, .025f, .022f, Dark); }
            transform.localScale = restScale * (1f + .38f * lift);
            var tint = restColor;
            tint.a *= (1f - .72f * lift) * Fade;
            contact.color = tint;
            bool onDeck = caster.deckLift > 0f;   // up on the 公交车: over its deck, under his feet, and no long shadow past its edge
            contact.sortingOrder = onDeck ? caster.SortingOrder - 6 : restOrder;
            Vector2 foot = caster.GroundPoint;
            float strength = RoomSpill.GroundLight(foot, out var away);
            if (onDeck || strength < .025f || !contact.enabled || contact.forceRenderingOff)
            {
                if (projection) projection.enabled = false;
                return;
            }
            if (!projection)
            {
                var go = new GameObject("Cast shadow");
                go.transform.SetParent(transform.parent, false);
                projection = go.AddComponent<SpriteRenderer>();
                projection.sharedMaterial = contact.sharedMaterial;
                projection.sprite = SceneAmbience.Soft;
                projection.sortingOrder = contact.sortingOrder - 1;
                LanVisual.Refresh(GetComponentInParent<LanVisual>());   // a crate's or an item's: guests get this one too
            }
            projection.enabled = true;
            float length = width * (.85f + .75f * Mathf.Clamp01(strength) + lift);
            var tr = projection.transform;
            tr.position = foot + away * length * .38f;
            tr.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(away.y, away.x) * Mathf.Rad2Deg);
            var size = projection.sprite.bounds.size;
            tr.localScale = new Vector3(length * 1.8f / size.x, width * (.66f + lift * .32f) / size.y, 1);
            projection.color = new Color(.06f, .08f, .075f, Mathf.Clamp01(strength) * (.65f - .30f * lift) * Fade);
        }

        Silhouette shape;
        /// How dark its shape lies on the floor now, 0 without one (the checks).
        internal float ShapeDark => shape ? shape.Darkest : 0f;
        LayeredCharacterView view;
        PlayerController hero;
        /// A guest's copy of a hero (LanWorld): the picture that stands in for them, and what carries them (Carried).
        internal SpriteRenderer Form;
        internal Component Carrier;
        /// The checks: whose shape it throws now, "" for none.
        internal string Casts { get; private set; } = "";

        /// Kinds 1 and 2 (FloorShadow.Kind). The floor stays as dark under a jump: only a little smaller.
        void Sharp()
        {
            if (projection) projection.enabled = false;
            float s = DepthBody.Scale(caster.depth);
            bool onDeck = caster.deckLift > 0f;
            if (!view) { caster.TryGetComponent(out view); caster.TryGetComponent(out hero); }
            var by = hero ? Carried.By(hero) : Carrier;
            float high = caster.height + (onDeck ? 0f : caster.seatLift), lift = Mathf.Clamp01(high / Reach);   // hopping into a car is a jump too
            float cloak = view ? Mathf.Max(.02f, view.cloak) : 1f;   // cloaked, only the shadow gives it away: as dark as ever
            float seen = Fade * (view ? Mathf.Min(1f, view.tint.a / cloak) : 1f);
            bool shaped = FloorShadow.Kind == 2 && view;
            if (shaped)
            {   // a small deeper patch where the feet touch; its shadow has the rest
                var form = hero ? hero.Kit?.FormBody : Form;
                float down = by || FloorShade.Visible(form) ? 0f : Mathf.Clamp01(1f - high * 6f);   // not between a beast's four legs
                transform.localScale = new Vector3(width * s, width * s * .15f, 1f);
                FloorShadow.Ellipse(contact, FloorShadow.FootDark * seen * down, foot: true, FloorShadow.FootOrder);
                if (!shape) shape = Silhouette.New(this, transform.parent);
                shape.Parts.Clear();
                view.Layers(shape.Parts);
                if (form) shape.Parts.Add(form);
                Casts = FloorShade.Visible(form) ? "form" : FloorShade.Visible(shape.Parts[0]) ? "body" : "";
                if (by && Casts != "") Casts += by is FloorShade ? " in a car" : " on a back";
                // carried, it is one more part of the shape of what carries it; else it falls on the floor under the feet
                var (foot, ground) = by ? Carried.Footing(by) : ((Vector2)caster.transform.position, (Vector2)caster.FeetPoint);
                shape.Throw(foot, ground, lift: by is DepthBody mount ? Mathf.Clamp01(mount.height / Reach) : by is FloorShade car ? Mathf.Clamp01(car.Up / 3f) : lift,
                    FloorShadow.Dark * Fade, cloak);   // the layers bring the body's own fading
                if (!onDeck) return;   // on the 公交车 there is an ellipse on its deck as well
            }
            else if (by && !onDeck) seen = 0f;
            float wide = width * FloorShadow.Wide * s * (1f - .14f * lift);
            transform.localScale = new Vector3(wide, wide * FloorShadow.Flat, 1f);
            FloorShadow.Ellipse(contact, FloorShadow.Dark * seen, foot: false, onDeck ? caster.SortingOrder - 6 : FloorShadow.Order);
        }

        void OnDisable() { if (projection) projection.enabled = false; }
        void OnDestroy() { if (projection) Destroy(projection.gameObject); }
    }
}
