using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The shadow of a thing made of plain pictures: a summon, a car and its parts, the pupils' cage, a landed fish (the actors
    /// have ContactShadow). Whoever moves the thing says each frame where it stands and how wide it is (Say); the picture on the
    /// floor follows from that and from this machine's own setting (FloorShadow.Kind). In co-op the host sends just those words
    /// and which of its pictures stand there (LanWorld.PublishShades), never the shadow: every guest lays its own.
    internal sealed class FloorShade : MonoBehaviour
    {
        internal static readonly List<FloorShade> Active = new();
        /// The pictures that cast it.
        internal readonly List<SpriteRenderer> Parts = new();
        /// ground: the floor under it. Up: how high its feet are over that. Wide, Flat: the ellipse, in world units and as a share
        /// of its width. Feet: the darker patch where it touches the floor, 0 for a car (its wheels are in its shape).
        internal Vector2 Ground { get; private set; }
        internal float Up { get; private set; }
        internal float Wide { get; private set; }
        internal float Flat { get; private set; }
        internal float Feet { get; private set; }
        internal Vector2 Foot => Ground + Vector2.up * Up;
        /// Guests get to hear of it: what it belongs to is sent to them (LanVisual), or its owner says so.
        internal bool Shared;
        /// The caller has soft blots of its own for kind 0.
        internal bool OwnSoft;
        int saidAt = -10;
        internal bool Said => Time.frameCount - saidAt <= 1;

        SpriteRenderer blot;
        Silhouette shape;

        /// The shade on this blot, made the first time.
        internal static FloorShade On(SpriteRenderer blot)
        {
            if (blot.TryGetComponent<FloorShade>(out var had)) return had;
            var s = blot.gameObject.AddComponent<FloorShade>();
            s.blot = blot;
            return s;
        }

        /// A new one with a blot of its own.
        internal static FloorShade New(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SceneAmbience.Contact;
            sr.sortingOrder = -10;
            return On(sr);
        }

        void OnEnable() => Active.Add(this);
        void OnDisable() { Active.Remove(this); if (blot) blot.enabled = false; }

        /// Something of it is on this machine's screen (not in another room, not ended).
        internal bool Seen
        {
            get
            {
                if (Parts.Count == 0) return true;
                foreach (var p in Parts) if (Visible(p)) return true;
                return false;
            }
        }
        internal static bool Visible(SpriteRenderer p) => p && p.enabled && !p.forceRenderingOff && p.sprite && p.gameObject.activeInHierarchy;

        internal void Say(Vector2 ground, float up, float wide, float flat, float feet)
        {
            Ground = ground; Up = up; Wide = wide; Flat = flat; Feet = feet;
            saidAt = Time.frameCount;
            if (FloorShadow.Kind == 0 && OwnSoft) { FloorShadow.Soft(blot, -10); blot.enabled = Seen; return; }
            bool shaped = FloorShadow.Kind == 2 && Parts.Count > 0;
            if (!Seen || shaped && feet <= 0f) blot.enabled = false;
            else
            {
                blot.enabled = true;
                transform.position = ground;
                var over = transform.parent ? transform.parent.lossyScale : Vector3.one;
                over.x = over.x == 0f ? 1f : Mathf.Abs(over.x); over.y = over.y == 0f ? 1f : Mathf.Abs(over.y);
                float lift = Mathf.Clamp01(up / 3f), w, h;
                if (FloorShadow.Kind == 0)
                {
                    FloorShadow.Soft(blot, -10);
                    w = wide / FloorShadow.Wide * ContactShadow.Wide; h = ContactShadow.Deep * DepthBody.Scale(DepthBody.DepthAt(ground.y));
                    blot.color = new Color(.015f, .025f, .022f, ContactShadow.Dark * (1f - lift));
                }
                else if (shaped)
                {
                    w = feet; h = feet * .15f;
                    FloorShadow.Ellipse(blot, FloorShadow.FootDark * Mathf.Clamp01(1f - up * 6f), foot: true, FloorShadow.FootOrder);
                }
                else
                {
                    w = wide * (1f - .14f * lift); h = w * flat;
                    FloorShadow.Ellipse(blot, FloorShadow.Dark, foot: false, FloorShadow.Order);
                }
                transform.localScale = new Vector3(w / over.x, h / over.y, 1f);
            }
            if (!shaped) return;
            if (!shape)
            {
                shape = Silhouette.New(this, null);
                shape.Parts = Parts;
            }
            shape.Throw(Foot, ground, Mathf.Clamp01(up / 3f), FloorShadow.Dark);
        }
    }

    /// Whose shadow an actor's joins while something carries it: the car's he stands in, the mount's she sits on.
    internal static class Carried
    {
        /// The host's and the solo game's answer: a FloorShade, the mount's DepthBody, or null on one's own feet.
        internal static Component By(PlayerController p)
        {
            if (!p || p.Body.seatLift == 0f && !p.OnSaddle) return null;
            if (RhinoMachines.ShadeUnder(p) is { } car) return car;
            if (!p.OnSaddle || !p.Level) return null;
            foreach (var hero in p.Level.Heroes)
                if (hero && (hero.Kit is YamiKit { Practice: { } giraffe } && giraffe.Carries(p) || hero.Kit is WizardKit { Practice: { } tree } && tree.Carries(p))) return hero.Body;
            return null;
        }

        /// Its feet and the floor under them.
        internal static (Vector2 foot, Vector2 ground) Footing(Component by) => by switch
        {
            FloorShade shade => (shade.Foot, shade.Ground),
            DepthBody mount => ((Vector2)mount.transform.position, (Vector2)mount.GroundPoint),
            _ => default
        };
    }

    internal sealed partial class YamiPracticeCombat { internal bool Carries(PlayerController who) => who && rider == who; }
    internal sealed partial class WizardPractice { internal bool Carries(PlayerController who) => who && rider == who; }
}
