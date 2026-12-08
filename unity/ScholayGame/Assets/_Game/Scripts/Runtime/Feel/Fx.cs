using UnityEngine;

namespace ScholayGame
{
    /// Simple sprite effects: sparks, muzzle flash, impact ring. Each is a short-lived FxParticle.
    public static class Fx
    {
        public static readonly Color Cream = new Color32(255, 242, 176, 255);
        public static readonly Color Mint = new Color32(191, 247, 234, 255);
        public static readonly Color Orange = new Color32(255, 194, 116, 255);

        /// One effect sprite: art names a drawn sprite (Resources/Sprites), else kind's procedural shape is used.
        /// When a library clip has that name (Resources/FxLib, FxClip), the clip plays instead: its frames run over
        /// the life, which the clip's data stretches (a still flash lasts less than its animation), and it fades out
        /// over the last 40%.
        public static FxParticle Spawn(SpriteFactory.Kind kind, Vector3 pos, Color color, float life, float size,
                                       Vector2 velocity = default, float gravity = 0, float growTo = -1, float angle = 0, int order = 20, string art = null)
        {
            var clip = FxClip.Get(art);
            if (clip != null) life *= clip.spawnLife;
            var go = new GameObject("fx");
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, 0, angle);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = clip != null ? clip.frames[clip.spawnFrom] : GameSprites.Get(art) ?? SpriteFactory.Get(kind);
            sr.color = color;
            sr.sortingOrder = order;
            if (clip != null && clip.additive && FxClip.Additive) sr.sharedMaterial = FxClip.Additive;
            var p = go.AddComponent<FxParticle>();
            p.Init(sr, life, size, growTo < 0 ? size : growTo, velocity, gravity);
            if (clip != null)
                p.Animate(clip.frames, clip.spawnFrom, clip.frames.Length - 1, life / (clip.frames.Length - clip.spawnFrom), false, life * .6f);
            return p;
        }

        /// share replicates the flash to co-op guests (LanVisual.Track). Leave it off for a hero's own shots, which
        /// guests draw themselves when the shot count goes up; a pet's shot has no such message.
        public static void MuzzleFlash(Vector3 pos, float angleDeg, int order = 1100, float scale = 1f, bool share = false)
        {
            void Shared(FxParticle particle) { if (share) LanVisual.Track(particle); }
            if (GameSprites.Get("fx-muzzle"))   // drawn flash: one sprite pointing along the shot
                Shared(Spawn(SpriteFactory.Kind.Star, pos, Color.white, 0.07f, 0.6f * scale, growTo: 0.75f * scale, angle: angleDeg, order: order + 1, art: "fx-muzzle"));
            else
            {
                Shared(Spawn(SpriteFactory.Kind.Star, pos, Cream, 0.06f, 0.55f * scale, angle: angleDeg, order: order));
                Shared(Spawn(SpriteFactory.Kind.Circle, pos, Color.white, 0.05f, 0.2f * scale, order: order + 1));
            }
            var dir = new Vector2(Mathf.Cos(angleDeg * Mathf.Deg2Rad), Mathf.Sin(angleDeg * Mathf.Deg2Rad));
            for (int i = 0; i < 4; i++)
                Shared(Spawn(SpriteFactory.Kind.Square, pos, Cream, 0.18f, 0.05f, dir * Random.Range(0.8f, 2f) + Random.insideUnitCircle * 0.6f, 3f, order: order));
        }

        /// Blunderbuss smoke: a fat grey cloud that rolls forward and up from the muzzle and thins out.
        public static void Smoke(Vector3 pos, float facing, int order, float scale = 1f)
        {
            for (int i = 0; i < 9; i++)
            {
                var v = new Vector2(facing * Random.Range(0.6f, 2.6f), Random.Range(0.1f, 0.9f));
                var p = pos + new Vector3(facing * Random.Range(0.05f, 0.45f), Random.Range(-0.12f, 0.12f), 0);
                float g = Random.Range(0.82f, 0.95f);
                Spawn(SpriteFactory.Kind.Circle, p, new Color(g, g, g * 0.97f, 0.75f), Random.Range(0.45f, 0.8f), Random.Range(0.25f, 0.4f) * scale,
                      v, -0.4f, growTo: Random.Range(0.8f, 1.2f) * scale, order: order - (i % 2), art: "fx-smoke");
            }
        }

        /// A hit landing: sparks thrown back along the shot and a burst, the element's (library clips hit-fire,
        /// hit-shock, hit-ice, hit-life) or the plain spark; a critical hit adds a slash and a golden star burst with a flash of light.
        public static void Impact(Vector3 pos, Vector2 shotDir, bool heavy, int order = 1100,
                                  MeleeStyle meleeStyle = MeleeStyle.None, bool meleeHeavy = false,
                                  float chargePower = 0f, bool chargeAccent = false, bool rhinoCell = false,
                                  Element element = Element.None, bool crit = false)
        {
            if (crit)
            {
                FxClip.Play("hit-crit", pos, order + 2, width: heavy ? 1.5f : 1.25f, angle: Random.Range(-25f, 25f),
                            flip: shotDir.x < 0f, seconds: .3f);
                // damage numbers are hidden, so a crit shows itself in light: a golden star burst and a quick flash
                FxClip.Play("hit-crit-nova", pos, order + 3, width: heavy ? 2.3f : 1.9f, angle: Random.Range(0f, 360f),
                            seconds: .38f, light: 1.4f);
            }
            if (rhinoCell)
            {
                RhinoEelFx.Hit(pos, shotDir.x, order);
                return;
            }
            if (chargePower > 1f)
            {
                if (chargeAccent) ChargeFeedback.Impact(pos, shotDir, chargePower, order);
                return;
            }
            if (meleeStyle != MeleeStyle.None)
            {
                MeleeFx.Contact(meleeStyle, pos, shotDir.x, meleeHeavy, order);
                return;
            }
            var (hot, cool) = SparkColours(element);
            int n = heavy ? 16 : 10;
            for (int i = 0; i < n; i++)
            {
                var back = -shotDir.normalized;
                var v = (Vector2)(Quaternion.Euler(0, 0, Random.Range(-70f, 70f)) * back) * Random.Range(2f, heavy ? 6.5f : 4.5f) + Vector2.up * 0.8f;
                Spawn(SpriteFactory.Kind.Square, pos, i % 3 == 0 ? hot : cool, Random.Range(0.25f, 0.45f), heavy ? 0.07f : 0.05f, v, 12f, order: order);
            }
            string burst = element switch
            {
                Element.Fire => "hit-fire", Element.Shock => "hit-shock", Element.Ice => "hit-ice", Element.Life => "hit-life", _ => null
            };
            if (burst != null && FxClip.Play(burst, pos, order + 1, width: heavy ? 1.15f : .85f,
                    angle: element == Element.Ice ? 0f : Random.Range(0f, 360f), seconds: heavy ? .42f : .32f, fade: .08f))
                return;
            if (GameSprites.Get("fx-hit"))
                Spawn(SpriteFactory.Kind.Ring, pos, Color.white, heavy ? 0.14f : 0.1f, heavy ? 0.7f : 0.5f, growTo: heavy ? 0.95f : 0.65f,
                      angle: Random.Range(0f, 360f), order: order + 1, art: "fx-hit");
            else
                Spawn(SpriteFactory.Kind.Ring, pos, Color.white, 0.12f, 0.2f, growTo: heavy ? 1.1f : 0.8f, order: order + 1);
        }

        static (Color hot, Color cool) SparkColours(Element element) => element switch
        {
            Element.Fire => (new Color32(255, 214, 120, 255), new Color32(255, 128, 52, 255)),
            Element.Shock => (new Color32(235, 250, 255, 255), new Color32(120, 210, 255, 255)),
            Element.Ice => (Color.white, new Color32(170, 225, 255, 255)),
            Element.Life => (new Color32(220, 255, 170, 255), new Color32(110, 220, 90, 255)),
            _ => (Orange, Mint)
        };
    }
}
