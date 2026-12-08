using UnityEngine;

namespace ScholayGame
{
    /// Painted marks laid flat on the floor (enemy attack warnings, player landing markers), drawn in the floor's own
    /// perspective by the Scholay/GroundWarning shader: the mark is defined in x / depth, and each corner and pixel goes
    /// through the same rule as the actors and PerspectiveFloor (DepthBody.ScreenY / Scale, joints leaning toward the
    /// room centre when the room has a tiled perspective floor). The mark keeps its gameplay centre: at the centre's depth
    /// it is exactly as wide as the area that hits.
    /// Art: Resources/FloorDecals/*.png, generated top-down and tinted here (white = tint, charcoal = dark rim).
    /// The renderer's own transform stays the plain flat box (x, ScreenY(depth), size), so LAN replicas and culling work
    /// as before; the shader reads the area from the property block.
    internal static class FloorDecal
    {
        static Material material;
        static MaterialPropertyBlock block;
        static readonly int AreaId = Shader.PropertyToID("_Area");
        static readonly int MarkId = Shader.PropertyToID("_Mark");
        static readonly int ArtId = Shader.PropertyToID("_DecalTex");
        static readonly int FloorId = Shader.PropertyToID("_FloorRule");
        static readonly int LeanId = Shader.PropertyToID("_FloorLean");
        static readonly Texture2D[] art = new Texture2D[7];

        /// Called by PerspectiveFloor: on a tiled floor the marks lean with its joints toward the vanishing point.
        internal static void SetLean(bool on, float centre)
        {
            Shader.SetGlobalVector(LeanId, new Vector4(on ? 1f : 0f, centre, 0f, 0f));
        }

        static void SetRule()
        {
            // ScreenY(d) = FloorY + FrontStep * (d - 0.5 * Shrink * d^2), Scale(d) = 1 - Shrink * d
            float shrink = (1f - DepthBody.FarScale) / DepthBody.MaxDepth;
            float frontStep = DepthBody.ScreenPerDepth(0f);
            Shader.SetGlobalVector(FloorId, new Vector4(DepthBody.FloorY, frontStep, shrink, DepthBody.MaxDepth));
        }

        static int Pattern(SpriteFactory.Kind kind) => kind switch
        {
            SpriteFactory.Kind.ThreatEllipse => 0,
            SpriteFactory.Kind.ThreatBox => 1,
            SpriteFactory.Kind.ThreatArrow => 2,
            SpriteFactory.Kind.ThreatCurrent => 3,
            SpriteFactory.Kind.ThreatAim => 5,
            SpriteFactory.Kind.ThreatCrescent => 6,
            _ => 4,
        };

        static readonly string[] ArtNames = { "enemy-circle", "enemy-band", "enemy-arrow", "enemy-current", "player-target", "enemy-aim", "enemy-crescent" };

        static Texture2D Art(int pattern)
        {
            var tex = art[pattern];
            if (tex) return tex;
            tex = Resources.Load<Texture2D>("FloorDecals/" + ArtNames[pattern]);
            if (!tex) return Texture2D.whiteTexture;
            tex.wrapMode = TextureWrapMode.Repeat;
            return art[pattern] = tex;
        }

        internal static bool IsDecal(string key) => key != null &&
            (key.StartsWith("shape-Threat", System.StringComparison.Ordinal) || key == "shape-" + nameof(SpriteFactory.Kind.FloorTarget));

        /// Hand the renderer to the floor shader for an area centred on (x, depth), halfWidth x-units by halfDepth depth-units.
        /// facing flips direction marks (charge arrows) and the start of the repeating band art.
        internal static void Style(SpriteRenderer sr, SpriteFactory.Kind kind, float x, float depth, float halfWidth, float halfDepth, float facing = 1f)
        {
            if (!material)
            {
                material = new Material(Resources.Load<Shader>("GroundWarning"));
                SetRule();
            }
            sr.sharedMaterial = material;
            block ??= new MaterialPropertyBlock();
            block.Clear();
            int pattern = Pattern(kind);
            if (pattern == 6) facing = -facing;   // the crescent art opens to the right: its thick arc goes ahead, at the hero
            var tex = Art(pattern);
            block.SetTexture(ArtId, tex);
            block.SetVector(AreaId, new Vector4(x, depth, halfWidth * (facing < 0f ? -1f : 1f), halfDepth));
            block.SetVector(MarkId, new Vector4(pattern, (float)tex.width / Mathf.Max(1, tex.height), 0f, 0f));
            sr.SetPropertyBlock(block);
        }

        /// Plain flat box transform for an area (what culling, sorting and LAN snapshots see).
        internal static void Place(SpriteRenderer sr, SpriteFactory.Kind kind, float x, float depth, float halfWidth, float halfDepth, float facing = 1f)
        {
            var sprite = SpriteFactory.Get(kind);
            sr.sprite = sprite;
            // a little larger than the area: the perspective shape is wider at its front edge
            float ppu = sprite.pixelsPerUnit;
            sr.transform.position = new Vector3(x, DepthBody.ScreenY(depth), sr.transform.position.z);
            sr.transform.localScale = new Vector3((facing < 0f ? -1f : 1f) * 2f * halfWidth * ppu / sprite.rect.width,
                2f * halfDepth * DepthBody.ScreenPerDepth(depth) * ppu / sprite.rect.height, 1f);
            Style(sr, kind, x, depth, halfWidth, halfDepth, facing);
        }

        /// A player landing / target marker on the floor. Halves default to a round mark (depth half = half the width).
        internal static void Target(SpriteRenderer sr, float x, float depth, float halfWidth, Color tint, float halfDepth = -1f)
        {
            if (halfDepth <= 0f) halfDepth = halfWidth * .5f;
            Place(sr, SpriteFactory.Kind.FloorTarget, x, depth, halfWidth, halfDepth);
            sr.color = tint;
            sr.enabled = true;
        }

        /// LAN guests receive the flat box transform; read the area back from it.
        internal static void StyleReplica(SpriteRenderer sr, string key)
        {
            if (!System.Enum.TryParse(key.Substring(6), out SpriteFactory.Kind kind) || !sr.sprite) return;
            var rect = sr.sprite.rect;
            var scale = sr.transform.lossyScale;
            var pos = sr.transform.position;
            float depth = DepthBody.DepthAt(pos.y);
            float halfWidth = Mathf.Abs(scale.x) * rect.width / (2f * sr.sprite.pixelsPerUnit);
            float halfDepth = Mathf.Abs(scale.y) * rect.height / (2f * sr.sprite.pixelsPerUnit) / DepthBody.ScreenPerDepth(depth);
            Style(sr, kind, pos.x, depth, halfWidth, halfDepth, scale.x < 0f ? -1f : 1f);
        }
    }
}
