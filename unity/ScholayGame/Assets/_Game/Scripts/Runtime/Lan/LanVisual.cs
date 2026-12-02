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
            marker.Sprites = component.GetComponentsInChildren<SpriteRenderer>(true);
        }
        void OnEnable() => Active.Add(this);
        void OnDisable() => Active.Remove(this);
        internal static string Key(Sprite sprite) => SkillFx.KeyOf(sprite) ?? BuckRecorderArt.SpriteKey(sprite);

        /// Picks up renderers added under a tracked effect after it was tracked (arrows falling in a rain).
        internal static void Refresh(Component component)
        {
            if (component && component.TryGetComponent(out LanVisual marker))
                marker.Sprites = component.GetComponentsInChildren<SpriteRenderer>(true);
        }
        internal static Sprite Resolve(string name)
        {
            if (string.IsNullOrEmpty(name)) return SpriteFactory.Get(SpriteFactory.Kind.Circle);
            if (sprites.TryGetValue(name,out var found) && found) return found;
            var s = name.StartsWith("shape-", StringComparison.Ordinal) && Enum.TryParse(name.Substring(6),out SpriteFactory.Kind k)
                ? SpriteFactory.Get(k)
                : name.StartsWith(FxClip.Prefix, StringComparison.Ordinal) ? FxClip.Resolve(name)
                : name.StartsWith(SkillFx.KeyPrefix, StringComparison.Ordinal) ? SkillFx.Resolve(name) : GameSprites.Get(name);
            if (!s) s = BuckSkillCombat.ResolveSkillSprite(name);
            if (!s) s = RhinoEelFx.Resolve(name);
            if (!s) s = RhinoRideArt.Resolve(name);
            if (!s) s = RhinoFieldFx.Resolve(name);
            return sprites[name] = s ? s : SpriteFactory.Get(SpriteFactory.Kind.Circle);
        }
    }
}
