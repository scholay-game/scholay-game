using UnityEngine;

namespace ScholayGame
{
    /// The currency the player dropped on death (soulslike, SYSTEMS.md 四): a glowing pile on the floor where they fell.
    /// Walk over it to take it back. Placeholder art (procedural glow), to be replaced by a proper sprite.
    public class CurrencyCache : MonoBehaviour
    {
        public static CurrencyCache Active { get; private set; }
        public float X { get; private set; }
        public float Depth { get; private set; }
        public int Amount { get; private set; }

        PlayerController player;
        LevelHud hud;
        SpriteRenderer core, halo, ring;
        Transform shadow;
        float t;

        bool pouch;

        public static CurrencyCache Spawn(DroppedCurrency d, PlayerController player, LevelHud hud, Transform parent)
        {
            var go = new GameObject("CurrencyCache");
            go.transform.SetParent(parent);
            var c = go.AddComponent<CurrencyCache>();
            c.X = d.x; c.Depth = d.depth; c.Amount = d.amount; c.player = player; c.hud = hud;
            var ground = new Vector3(d.x, DepthBody.FloorY + d.depth * DepthBody.DepthToScreen, 0);
            int order = 1000 - Mathf.RoundToInt(d.depth * 100f);
            c.shadow = WorldUtil.Rect(go.transform, "glow", ground, new Vector2(1.3f, 0.36f), new Color(1f, 0.82f, 0.35f, 0.55f), order - 2, SpriteFactory.Kind.Circle).transform;
            c.halo = WorldUtil.Rect(go.transform, "halo", ground + Vector3.up * 0.45f, new Vector2(1.1f, 1.1f), new Color(1f, 0.85f, 0.4f, 0.55f), order + 1, SpriteFactory.Kind.Circle);
            c.core = WorldUtil.Rect(go.transform, "core", ground + Vector3.up * 0.45f, new Vector2(0.55f, 0.55f), new Color(1f, 0.95f, 0.55f, 1f), order + 2, SpriteFactory.Kind.Star);
            c.ring = WorldUtil.Rect(go.transform, "ring", ground + Vector3.up * 0.45f, new Vector2(0.7f, 0.7f), new Color(1f, 0.8f, 0.3f, 0.8f), order + 2, SpriteFactory.Kind.Ring);
            var pouch = GameSprites.Get("prop-coin-pouch");
            if (pouch)
            {   // the drawn coin pouch replaces the spinning star
                c.core.sprite = pouch; c.core.color = Color.white; c.pouch = true;
                float k = 0.85f / pouch.bounds.size.x;
                c.core.transform.localScale = new Vector3(k, k, 1f);
                c.core.transform.position = ground + Vector3.up * (pouch.bounds.size.y * k * 0.5f);
            }
            Active = c;
            return c;
        }

        void OnDestroy() { if (Active == this) Active = null; }

        void Update()
        {
            t += Time.deltaTime;
            float bob = Mathf.Sin(t * 3f) * 0.08f;
            var ground = new Vector3(X, DepthBody.FloorY + Depth * DepthBody.DepthToScreen, 0);
            if (!pouch)
            {
                core.transform.position = ground + Vector3.up * (0.45f + bob);
                core.transform.rotation = Quaternion.Euler(0, 0, t * 60f);
            }
            halo.transform.position = core.transform.position;
            float pulse = 1f + 0.15f * Mathf.Sin(t * 4f);
            halo.transform.localScale = Vector3.one * (1.1f / 0.32f) * pulse;
            ring.transform.position = core.transform.position;
            ring.transform.localScale = Vector3.one * (0.7f / 0.32f) * (1f + Mathf.Repeat(t, 1.2f) * 0.6f);
            var rc = ring.color; rc.a = 0.8f * (1f - Mathf.Repeat(t, 1.2f) / 1.2f); ring.color = rc;

            if (!player || !player.IsAlive) return;
            if (Mathf.Abs(player.Body.x - X) < 0.7f && Mathf.Abs(player.Body.depth - Depth) < 0.45f && player.Body.height < 0.6f)
                Collect();
        }

        public void Collect()
        {
            var run = RunState.Current;
            int n = run != null ? run.Recover() : 0;
            FxClip.Play("treasure-burst", core.transform.position, 5000, width: 2.2f, share: true);
            GameAudio.Action(GameAudio.Cue.Bounty, core.transform.position.x);
            if (hud && n > 0) hud.Banner($"取回 {n} 经费", 1.6f);
            Destroy(gameObject);
        }
    }
}
