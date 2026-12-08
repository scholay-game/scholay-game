using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Lets the actors (Scholay/SpriteFlash: heroes, enemies, bosses) stand in the room's light instead of on top of it.
    /// The room is drawn with the 2D lit material, dimmed and tinted by the global light and lit by its lamps; the actors
    /// stay readable because they take only part of it: Amount of the room's tint, the nearest lamps on top, and a
    /// slight pull towards grey so their colours sit in the room's muted palette. Amount 0 is the old unlit look.
    public class ActorLighting : MonoBehaviour
    {
        public static float Amount = 0.8f;   // share of the room light the actors take (0 = unlit)
        public static float Desat = 0.22f;   // pull towards grey at Amount 1

        static Material shared;
        /// A SpriteFlash material for plain sprites that should take the room light too (training dummies, props).
        public static Material SharedMaterial
        {
            get
            {
                if (shared) return shared;
                var shader = Shader.Find("Scholay/SpriteFlash");
                return shader ? shared = new Material(shader) : null;
            }
        }

        const int Max = 8;
        static readonly int AmbientId = Shader.PropertyToID("_ActorAmbient");
        static readonly int DesatId = Shader.PropertyToID("_ActorDesat");
        static readonly int CountId = Shader.PropertyToID("_ActorLightCount");
        static readonly int PosId = Shader.PropertyToID("_ActorLightPos");
        static readonly int ColId = Shader.PropertyToID("_ActorLightCol");

        readonly List<Light2D> lamps = new();
        readonly Vector4[] pos = new Vector4[Max], col = new Vector4[Max];
        readonly Vector4[] footprints = new Vector4[Max], occlusion = new Vector4[Max];
        Light2D global;
        float rescanAt;

        static readonly List<ActorLighting> Live = new();

        public static void Attach(Transform room)
        {
            if (!room.GetComponent<ActorLighting>()) room.gameObject.AddComponent<ActorLighting>();
        }

        /// A light that has just appeared, such as an effect's flash: it lights the actors from this frame on instead
        /// of from the next rescan, which could come after a short flash is already gone.
        public static void Notice(Light2D light)
        {
            if (!light || light.lightType != Light2D.LightType.Point) return;
            foreach (var a in Live)
                if (!a.lamps.Contains(light)) a.lamps.Add(light);
        }

        void OnEnable() => Live.Add(this);

        void OnDisable()
        {
            Live.Remove(this);
            Shader.SetGlobalVector(AmbientId, Vector4.zero);
        }

        void Rescan()
        {
            lamps.Clear();
            global = null;
            foreach (var l in FindObjectsByType<Light2D>(FindObjectsSortMode.None))
                if (l.lightType == Light2D.LightType.Global) global = l;
                else if (l.lightType == Light2D.LightType.Point) lamps.Add(l);
            rescanAt = Time.unscaledTime + 1f;   // lamps come and go with the room; a second is soon enough
        }

        void LateUpdate()
        {
            if (Time.unscaledTime >= rescanAt) Rescan();
            var amb = global ? global.color * global.intensity : Color.white;
            Shader.SetGlobalVector(AmbientId, new Vector4(amb.r, amb.g, amb.b, Mathf.Clamp01(Amount)));
            Shader.SetGlobalFloat(DesatId, Desat);

            // the nearest lamps to the camera, so the ones on screen always make the cut
            var cam = Camera.main;
            Vector2 c = cam ? (Vector2)cam.transform.position : Vector2.zero;
            lamps.RemoveAll(l => !l);
            lamps.Sort((a, b) => ((Vector2)a.transform.position - c).sqrMagnitude.CompareTo(((Vector2)b.transform.position - c).sqrMagnitude));
            int n = 0;
            // The visible key fixture must keep its place when several combat flashes appear.
            foreach (var l in lamps)
            {
                if (n == Max) break;
                if (!l.isActiveAndEnabled || l.intensity <= 0 || !RoomSpill.Find(l, out var field)) continue;
                AddLamp(l, n);
                footprints[n] = field.Footprint;
                occlusion[n++] = field.Occlusion;
            }
            foreach (var l in lamps)
            {
                if (n == Max) break;
                if (!l.isActiveAndEnabled || l.intensity <= 0f || RoomSpill.Find(l, out _)) continue;
                AddLamp(l, n);
                footprints[n] = occlusion[n] = Vector4.zero;
                n++;
            }
            Shader.SetGlobalFloat(CountId, n);
            Shader.SetGlobalVectorArray(PosId, pos);
            Shader.SetGlobalVectorArray(ColId, col);
            Shader.SetGlobalVectorArray("_ActorLightFootprint", footprints);
            Shader.SetGlobalVectorArray("_ActorLightOcclusion", occlusion);
        }

        void AddLamp(Light2D lamp, int n)
        {
            var p = lamp.transform.position;
            pos[n] = new Vector4(p.x, p.y, lamp.pointLightOuterRadius, lamp.intensity);
            col[n] = lamp.color;
        }
    }
}
