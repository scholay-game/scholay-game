using UnityEngine;

namespace ScholayGame
{
    /// Dodge after-image: a frozen copy of a sprite that fades out.
    public class GhostFade : MonoBehaviour
    {
        SpriteRenderer sr; float life = 0.22f, age;
        SpriteRenderer[] poseLayers;
        SpriteRenderer cancelRing;
        float ringScale;
        const float CancelHold = .095f, CancelLife = .34f, RingLife = .18f;
        static Shader cancelShader;

        [System.Serializable]
        internal struct Pose
        {
            public int epoch, frame, order;
            public string clip, weapon, changed;   // changed: the picture in place of the hero's own, by its name
            public Vector3 position, scale;
            public float angle, kickNear, kickFar, weaponPop;
            public bool armed;
        }

        internal static void CancelAfterimage(LayeredCharacterView view, Sprite changed)
        {
            if (!view.clip || view.clip.FrameCount == 0) return;
            var tr = view.transform;
            var pose = new Pose {
                epoch = LanSession.RoomEpoch, clip = view.clip.id, frame = view.frame,
                order = view.sortingOrder - 4, position = tr.position, scale = tr.lossyScale, angle = tr.eulerAngles.z,
                weapon = view.weapon ? view.weapon.id : null, armed = view.showWeapon, weaponPop = view.weaponPop,
                kickNear = view.kickNear, kickFar = view.kickFar, changed = changed ? LanVisual.Key(changed) : null
            };
            SpawnPose(pose, view.clip, view.weapon, view.holds, changed);
            if (LanWorld.HostWorld) LanSession.Broadcast("world.cancelghost", JsonUtility.ToJson(pose));
        }

        internal static void SpawnPose(Pose pose, LayeredClip clip, WeaponData weapon, HoldTable holds, Sprite changed)
        {
            if (!clip || pose.frame < 0 || pose.frame >= clip.FrameCount) return;
            var go = new GameObject("Backhop cancel afterimage");
            go.transform.SetPositionAndRotation(pose.position, Quaternion.Euler(0, 0, pose.angle));
            go.transform.localScale = pose.scale;
            var view = go.AddComponent<LayeredCharacterView>();
            view.clip = clip; view.frame = pose.frame; view.sortingOrder = pose.order;
            view.weapon = weapon; view.holds = holds; view.showWeapon = pose.armed;
            view.kickNear = pose.kickNear; view.kickFar = pose.kickFar; view.weaponPop = pose.weaponPop;
            view.Apply();
            view.enabled = false;
            var body = view.transform.Find("Body").GetComponent<SpriteRenderer>();
            if (changed)
            {
                foreach (var layer in go.GetComponentsInChildren<SpriteRenderer>()) if (layer != body) layer.sprite = null;
                body.sprite = changed; body.transform.localPosition = Vector3.zero;
            }
            var fade = go.AddComponent<GhostFade>();
            fade.poseLayers = go.GetComponentsInChildren<SpriteRenderer>();
            fade.life = CancelLife;
            if (!cancelShader) cancelShader = Resources.Load<Shader>("BackhopEcho");
            foreach (var layer in fade.poseLayers)
                if (layer.sharedMaterial && cancelShader) layer.sharedMaterial.shader = cancelShader;

            // The ring belongs to this same local/replicated cancel event. Keep it just above
            // the moving actor so the cue is visible before the two silhouettes separate.
            fade.cancelRing = new GameObject("Cancel flash").AddComponent<SpriteRenderer>();
            fade.cancelRing.transform.SetParent(go.transform, false);
            fade.cancelRing.sprite = SpriteFactory.Get(SpriteFactory.Kind.Square);
            fade.cancelRing.transform.position = body.bounds.center - Vector3.up * (body.bounds.size.y * .10f);
            fade.ringScale = Mathf.Clamp(body.sprite.bounds.size.y * .75f, 1.15f, 2.1f)
                / fade.cancelRing.sprite.bounds.size.y;
            fade.cancelRing.sortingOrder = pose.order + 8;
            var ringMaterial = new Material(cancelShader ? cancelShader : fade.cancelRing.sharedMaterial.shader);
            fade.cancelRing.sharedMaterial = ringMaterial;
            if (cancelShader) ringMaterial.SetFloat("_Ring", 1);
            else fade.cancelRing.sprite = SpriteFactory.Get(SpriteFactory.Kind.Ring);
            fade.DrawCancel();
        }

        public static void Spawn(Sprite sprite, Transform like, int order, Color color)
        {
            if (!sprite) return;
            var go = new GameObject("ghost");
            go.transform.SetPositionAndRotation(like.position, like.rotation);
            go.transform.localScale = like.lossyScale;
            var g = go.AddComponent<GhostFade>();
            g.sr = go.AddComponent<SpriteRenderer>();
            g.sr.sprite = sprite; g.sr.color = color; g.sr.sortingOrder = order;
            g.sr.material = new Material(g.sr.sharedMaterial);
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= life) { Destroy(gameObject); return; }
            if (poseLayers != null) DrawCancel();
            else SetAlpha(sr, .45f * (1f - age / life));
        }

        void DrawCancel()
        {
            float fade = Mathf.InverseLerp(CancelHold, CancelLife, age);
            float alpha = .9f * (1f - Mathf.SmoothStep(0, 1, fade));
            foreach (var layer in poseLayers) SetAlpha(layer, alpha);

            float burst = Mathf.Clamp01(age / RingLife);
            cancelRing.enabled = burst < 1;
            cancelRing.transform.localScale = Vector3.one * (ringScale * Mathf.Lerp(.60f, 1.08f, 1f - (1f - burst) * (1f - burst)));
            SetAlpha(cancelRing, 1f - burst * burst);
        }

        static void SetAlpha(SpriteRenderer layer, float alpha)
        {
            var c = layer.color;
            c.a = alpha;
            layer.color = c;
        }

        void OnDestroy()
        {
            // The frozen layered view and the simple roll ghost each own their renderer materials.
            if (sr) Destroy(sr.sharedMaterial);
            if (poseLayers != null)
                foreach (var layer in poseLayers) if (layer) Destroy(layer.sharedMaterial);
            if (cancelRing) Destroy(cancelRing.sharedMaterial);
        }
    }
}
