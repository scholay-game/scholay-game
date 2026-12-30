using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // Marks world elements whose presentation is replicated but whose behaviour only runs on the host.
    public sealed class LanVisual : MonoBehaviour
    {
        internal static readonly List<LanVisual> Active = new();
        static readonly Dictionary<string,Sprite> sprites = new();
        internal SpriteRenderer[] Sprites { get; private set; }
        public static void Track(Component component)
        {
            if (!LanWorld.HostWorld) return;
            var marker = component.gameObject.AddComponent<LanVisual>();
            marker.Sprites = Pictures(component);
        }
        /// All of it but its shadow, which every machine lays by itself (FloorShade).
        static SpriteRenderer[] Pictures(Component component) => Array.FindAll(component.GetComponentsInChildren<SpriteRenderer>(true),
            sr => !sr.TryGetComponent<FloorShade>(out _) && sr.name != "Shade" && !sr.GetComponentInParent<Silhouette>(true));
        void OnEnable() => Active.Add(this);
        void OnDisable() => Active.Remove(this);
        internal static string Key(Sprite sprite) => SkillFx.KeyOf(sprite) ?? sprite.name;

        /// Picks up renderers added under a tracked effect after it was tracked (arrows falling in a rain).
        internal static void Refresh(Component component)
        {
            if (component && component.TryGetComponent(out LanVisual marker))
                marker.Sprites = Pictures(component);
        }
        /// The effect is gone, or out of sight from now on: guests drop their copy at once. Without this it stays until
        /// no frame of it has arrived for a moment, which is too long for a form that ends and gives the hero back.
        /// Covers everything tracked on the object or under it (a pet's root holds the tracked body).
        internal static void End(Component component)
        {
            if (!component || !LanWorld.HostWorld) return;
            foreach (var marker in component.GetComponentsInChildren<LanVisual>(true))
                foreach (var sr in marker.Sprites) if (sr) LanWorld.EndAttackWarning(sr);
        }
        internal static Sprite Resolve(string name) => Resolve(name, LanWorld.Assets);

        /// The picture a name stands for, or a plain circle. assets: the room's clips (LanWorld.Assets in play).
        internal static Sprite Resolve(string name, GameAssets assets)
        {
            if (string.IsNullOrEmpty(name)) return SpriteFactory.Get(SpriteFactory.Kind.Circle);
            if (sprites.TryGetValue(name,out var found) && found) return found;
            var s = name.StartsWith("shape-", StringComparison.Ordinal) && Enum.TryParse(name.Substring(6),out SpriteFactory.Kind k)
                ? SpriteFactory.Get(k)
                : name.StartsWith(FxClip.Prefix, StringComparison.Ordinal) ? FxClip.Resolve(name)
                : name.StartsWith(SkillFx.KeyPrefix, StringComparison.Ordinal) ? SkillFx.Resolve(name) : GameSprites.Get(name);
            if (!s) s = ItemLook.Resolve(name) ?? SceneAmbience.Resolve(name);
            if (!s) s = BuckSkillCombat.ResolveSkillSprite(name);
            if (!s) s = RhinoEelFx.Resolve(name);
            if (!s) s = RhinoRideArt.Resolve(name) ?? RhinoRigArt.Resolve(name);
            if (!s) s = RhinoFieldFx.Resolve(name);
            if (!s) s = YamiPracticeCombat.ResolveSprite(name);
            if (!s) s = WizardPractice.ResolveSprite(name);
            // a summon, a pet or a captured enemy: a body frame of one of the room's clips
            if (!s && assets) s = assets.BodyFrame(name);
            return sprites[name] = s ? s : SpriteFactory.Get(SpriteFactory.Kind.Circle);
        }
    }
}
