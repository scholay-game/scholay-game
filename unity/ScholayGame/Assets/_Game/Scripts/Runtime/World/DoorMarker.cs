using UnityEngine;
using Side = ScholayGame.CampaignState.MazeSide;

namespace ScholayGame
{
    /// A maze door's marker (the lead, list 5 no. 7): a heavy frame round a side door, a pair of pillars either side of an
    /// up door, in each chapter's own material (image2, outputs/2026-12-19-门标/ch*/). A down door is a flight of steps and has
    /// nothing standing by it: a low kerb with a flat lamp in each corner, part of the painting (DoorPaint). Two layers: the painted
    /// marker (Sprites/door-c{N}-{piece}) and its light channels on their own (…-light, added as light):
    /// - dark before the room is cleared;
    /// - lit once it is;
    /// - brighter while a co-op vote points at it.
    /// In a room whose painting has its own door patches (DoorPaint) the base is in the painting and only the light stays. Every machine builds its own from the maze state (no LAN messages).
    internal sealed class DoorMarker : MonoBehaviour
    {
        /// Pixels per world unit of the cut-out art (the source shots were 1672 px over the 19.2-unit screen, kept at 23 %).
        const float ArtPerUnit = 20f;
        const float FadeSeconds = .45f;

        SpriteRenderer[] lights;
        UnityEngine.Rendering.Universal.Light2D[] posts;   // what the lamps on the posts throw (PostLamp)
        float postGain = 1f;

        /// What lies behind this door (DoorLight): its lamps burn in that colour, as bright as before. The same light, without the
        /// chapter's own hue (scripts/boss_door_lamps.py), takes the place of each light layer that is tinted.
        /// Asked every frame, since rooms are cleared meanwhile and a guest hears where the boss is only after its room is laid.
        internal bool Tell(DoorLight.Kind kind)
        {
            if (kind == told) return false;
            told = kind;
            painted = kind != DoorLight.Kind.Unknown;
            float at = shown;
            shown = Mathf.Max(0f, at - 1e-4f);   // drawn anew on the next frame
            foreach (var l in lights)
            {
                if (!l || !l.sprite) continue;
                var hue = DoorLight.Tint(kind, l.sprite.name);
                var art = GameSprites.Get(hue != null ? l.sprite.name.Replace("-light", "-lamp") : l.sprite.name.Replace("-lamp", "-light"));
                if (!art) continue;
                l.sprite = art;
                l.color = hue != null && art.name.Contains("-door-up-floor-") ? Color.black : hue ?? Color.white;   // the pillars' reflection: no coloured patch on the floor (主创 12-22)
                if (!Pane(art)) continue;
                if (FxClip.Additive) l.sharedMaterial = painted ? l.transform.parent.GetComponentInChildren<SpriteRenderer>().sharedMaterial : FxClip.Additive;   // the painting's own
                Cover(l);
            }
            return true;
        }
        DoorLight.Kind? told;
        /// The lit sign at the right end: its panes are pale glass, on which added red turns pink. Red and green are painted over them instead.
        bool painted;
        static bool Pane(Sprite s) => s && s.name.Contains("-wall-") && (s.name.Contains("-way-lean-") || s.name.Contains("-way-sealed-") || s.name.Contains("-way-none-"));
        void Cover(SpriteRenderer l)
        {
            if (!painted || !Pane(l.sprite) || told == null) { var own = l.color; own.a = 1f; l.color = own; return; }
            var c = DoorLight.Tint(told.Value, l.sprite.name) ?? Color.white;
            // paint cannot shine brighter than its colour: red breathes from it downward (green does not breathe)
            float k = told == DoorLight.Kind.Boss && litAt >= 0f ? Breath(Time.unscaledTime - litAt, breath) / (1f + breath) : 1f;
            l.color = new Color(c.r * Mathf.Min(k, 1f), c.g * Mathf.Min(k, 1f), c.b * Mathf.Min(k, 1f), Mathf.Clamp01(shown / .42f));
        }

        MaterialPropertyBlock block;
        float shown = -1f, target;
        /// The additive shader's own strength at full light (Resources/SkillFxAdditive.shader); the fade goes through
        /// _Intensity and the lamps' own colour stays white, so they are dimmed once.
        const float FullIntensity = 1.6f;
        static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        /// Off (0), lit (about .6) or voted for (up to 1).
        internal void Light(float amount) => target = Mathf.Clamp01(amount);

        /// How bright the lamps are drawn right now (the co-op test reads it).
        internal float Lit => Mathf.Max(shown, 0f);

        /// How deep the lamps breathe once they are on (0: steady), and since when they are on. The rhythm is that of the lamps at the way
        /// down (主创 12-22): two blinks in the first second, then a slow rise and fall every two seconds, no halo.
        float breath, litAt = -1f;
        const float BlinkSeconds = 1f, BreathSeconds = 2f, BlinkHeight = .8f;
        internal static float Breath(float t, float depth) =>
            t < BlinkSeconds ? 1f + BlinkHeight * Mathf.Max(0f, Mathf.Sin(t / BlinkSeconds * 4f * Mathf.PI))
                             : 1f + depth * Mathf.Sin((t - BlinkSeconds) / BreathSeconds * 2f * Mathf.PI);

        void Update()
        {
            float was = shown;
            shown = Mathf.MoveTowards(Mathf.Max(shown, 0f), target, Time.unscaledDeltaTime / FadeSeconds);
            if (target <= 0f) litAt = -1f;
            else if (litAt < 0f) litAt = Time.unscaledTime;
            float deep = told == DoorLight.Kind.Safe ? 0f : breath;   // a room one knows burns steady
            if (shown == was && (shown <= 0f || deep <= 0f)) return;
            block ??= new MaterialPropertyBlock();
            block.SetFloat(IntensityId, FullIntensity * (posts != null && posts.Length > 0 && told == DoorLight.Kind.Boss ? PostLamp.RedGlass : 1f) * shown * (deep > 0f && litAt >= 0f ? Breath(Time.unscaledTime - litAt, deep) : 1f));
            PostLamp.Burn(posts, told ?? DoorLight.Kind.Unknown, postGain * shown / .42f * (deep > 0f && litAt >= 0f ? Breath(Time.unscaledTime - litAt, deep) : 1f));
            foreach (var l in lights)
            {
                if (!l) continue;
                l.enabled = shown > 0f;
                l.SetPropertyBlock(block);
                if (painted) Cover(l);
            }
        }

        /// The marker for one door of this chapter, or null when its art isn't drawn yet (the barrier walls still show it).
        /// doorX: the painted side door's centre (the exit lamp above it), for the right-hand frame.
        /// room: the room's painting; when it has its own door patches (DoorPaint) the door is part of the painting and only
        /// the light layer is laid over it.
        internal static DoorMarker Build(Transform world, Side side, int chapter, float doorX, string room)
        {
            string art = "door-c" + Mathf.Clamp(chapter, 1, 6) + "-";
            var root = new GameObject("MazeDoorMarker-" + side).transform;
            root.SetParent(world, false);
            var m = root.gameObject.AddComponent<DoorMarker>();
            float Mid = (LevelDirector.RoomMinX + LevelDirector.RoomMaxX) / 2f;
            bool painted = DoorPaint.Lay(root, room, side), any = painted;
            if (SideWay.Painted(room, side)) m.breath = side == Side.Left ? SideWay.LeftBreath : SideWay.SignBreath;
            else if (painted) m.breath = SideWay.Slight;
            if (!painted) switch (side)
            {
                case Side.Left:
                case Side.Right:
                {   // one frame round the door at the end of the back wall; the left one is the right one mirrored
                    bool left = side == Side.Left;
                    float x = left ? 2f * Mid - doorX : doorX;
                    float d = DepthBody.MaxDepth;
                    any = Piece(m, art + "frame", x, DepthBody.ScreenY(d) - .3f, Order(d) - 4, left);   // its sill on the floor line
                    break;
                }
                case Side.Up:
                {   // a pillar either side of the way into the back wall
                    float d = DepthBody.MaxDepth - .35f, s = DepthBody.Scale(d), y = DepthBody.ScreenY(d);
                    any = Piece(m, art + "pillar-back-l", Mid - 1.95f, y, Order(d) - 3, false, s)
                        & Piece(m, art + "pillar-back-r", Mid + 1.95f, y, Order(d) - 3, false, s);
                    break;
                }
            }
            if (!any) { Destroy(root.gameObject); return null; }
            m.lights = root.GetComponentsInChildren<SpriteRenderer>();
            m.lights = System.Array.FindAll(m.lights, l => l.name == "light");
            if (painted && side == Side.Up) (m.posts, m.postGain) = (PostLamp.Build(root, room), PostLamp.Gain(room));
            m.Update();
            return m;
        }

        static int Order(float depth) => DepthBody.Order(depth);

        /// One painted piece standing on (x, footY), and its light layer over it. False when the art is missing.
        static bool Piece(DoorMarker m, string id, float x, float footY, int order, bool mirrored, float scale = 1f)
        {
            var sp = GameSprites.Get(id);
            if (!sp) return false;
            var piece = new GameObject(id).transform;
            piece.SetParent(m.transform, false);
            float w = sp.rect.width / ArtPerUnit * scale;
            var body = Layer(piece, "marker", sp, order, w, mirrored);
            // whatever the art's pivot, its lowest pixel stands on the floor
            piece.position = new Vector3(x, footY - sp.bounds.min.y * body.transform.localScale.y, 0f);
            var glow = GameSprites.Get(id + "-light");
            if (glow)
            {
                var l = Layer(piece, "light", glow, order + 1, w, mirrored);
                if (FxClip.Additive) l.sharedMaterial = FxClip.Additive;
            }
            return true;
        }

        static SpriteRenderer Layer(Transform parent, string name, Sprite sp, int order, float width, bool mirrored)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            sr.sprite = sp;
            sr.sortingOrder = order;
            sr.flipX = mirrored;
            float k = width / sp.bounds.size.x;
            sr.transform.localScale = new Vector3(k, k, 1f);
            return sr;
        }
    }
}
