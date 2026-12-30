using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 杀怪出的随从（主创 12-21）：活 SkillRules.FollowerSeconds 秒，最后 FollowerBlink 秒闪，到时自毁、炸一圈。
    /// 炸死的怪照常算主人的击杀，所以还能再出随从（像多重施法，凭运气）；同时最多 PlayerController.FollowerCap 只。
    /// 退场画面四人先共用牛犀犀车子那套爆炸（RhinoMachines.DrawExplosion，联机发 world.vehicleblast），颜色按角色。
    /// Lives on the follower's own GameObject; runs where the follower is simulated (solo, or the co-op host).
    internal sealed class FollowerFuse : MonoBehaviour
    {
        PlayerController owner;
        System.Action<GameObject> remove;
        float born;
        SpriteRenderer[] renderers;
        Color[] tints;
        internal static int Blasts { get; private set; }

        /// Light the fuse on a follower that just joined. remove: how the kit takes this follower away (its list, its
        /// bookkeeping); null destroys the GameObject.
        internal static FollowerFuse Light(GameObject follower, PlayerController owner, System.Action<GameObject> remove = null)
        {
            if (!follower || !owner) return null;
            var fuse = follower.GetComponent<FollowerFuse>() ?? follower.AddComponent<FollowerFuse>();
            fuse.owner = owner;
            fuse.remove = remove;
            fuse.born = Time.time;
            return fuse;
        }

        internal float Left => SkillRules.FollowerSeconds - (Time.time - born);

        void Update()
        {
            float left = Left;
            if (left <= SkillRules.FollowerBlink) Blink(left);
            if (left > 0f) return;
            Blast();
        }

        void Blink(float left)
        {
            if (renderers == null)
            {
                renderers = GetComponentsInChildren<SpriteRenderer>(true);
                tints = renderers.Select(r => r ? r.color : Color.white).ToArray();
            }
            // the shared countdown blink: faster as the end comes (about 4 → 10 a second)
            float rate = Mathf.Lerp(10f, 4f, Mathf.Clamp01(left / SkillRules.FollowerBlink));
            bool dim = Mathf.Repeat((SkillRules.FollowerBlink - left) * rate, 1f) < .5f;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i]) renderers[i].color = dim ? new Color(tints[i].r, tints[i].g, tints[i].b, tints[i].a * .35f) : tints[i];
        }

        void Blast()
        {
            enabled = false;
            Vector2 at = transform.position;
            var body = GetComponent<DepthBody>() ?? GetComponentInParent<DepthBody>();
            if (body) at = new Vector2(body.x, body.depth);
            else at = new Vector2(at.x, DepthBody.DepthAt(at.y));
            Blasts++;
            if (owner)
            {
                var color = ColorOf(owner.Def?.id);
                float r = BlastRadius(owner);
                RhinoMachines.DrawExplosion(at, r, color);
                LanWorld.VehicleBlast(at, r, color);
                int damage = SkillRules.FollowerBlast(owner.Def?.id);
                CombatEvents.Attack(owner, owner, DamageSource.Summon, .45f);
                foreach (var e in Enemy.AttackTargets.ToArray())
                {
                    if (!e || !e.Alive) continue;
                    if (new Vector2((e.X - at.x) / r, (e.Depth - at.y) / (r * .55f)).sqrMagnitude > 1f) continue;
                    DamageSystem.Deal(new DamagePacket
                    {
                        attacker = owner, owner = owner, source = DamageSource.Summon, min = damage, max = damage + damage / 10,
                        procCoef = .45f, element = Element.Fire,
                        reaction = new HitInfo { type = HitType.Down, dirX = e.X >= at.x ? 1f : -1f, knock = 5f, point = e.Center, shake = .08f }
                    }, e);
                }
            }
            if (remove != null) remove(gameObject);
            if (this && gameObject) Destroy(gameObject);
        }

        internal static float BlastRadius(PlayerController owner) => SkillRules.FollowerBlastRadius * (1f + owner.GearAdds("burst") / 100f);

        /// Each hero's blast colour: its own flat colour from the HUD (milk tea, cobalt, soft orange, mint).
        static Color ColorOf(string hero) => hero switch
        {
            "gorilla" => new Color32(0x5A, 0x7C, 0xE0, 0xFF),
            "giraffe" => new Color32(0xF2, 0xA0, 0x5A, 0xFF),
            "zebra" => new Color32(0x7C, 0xE0, 0xB8, 0xFF),
            _ => new Color32(0xE0, 0xC0, 0x90, 0xFF),
        };
    }
}
