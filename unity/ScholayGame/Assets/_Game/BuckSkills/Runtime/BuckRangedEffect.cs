using UnityEngine;

namespace ScholayGame
{
    // All damage goes through the standard enemy, dummy, equipment proc and combat event path.
    internal static class BuckRangedDamage
    {
        static readonly CharacterDef AreaRound = new CharacterDef { pellets = 1 };
        internal static CampTrainingRange.Shell Track(PlayerController owner) => CampTrainingRange.TrackPellet(owner, AreaRound, null);

        internal static void Line(PlayerController player, Vector3 muzzle, float facing, float reach,
            float laneWidth, float radiusY, int pelletEquivalent, Element element, float power = 1f, StatusDef status = null, System.Action<Enemy> struck = null, string move = null)
        {
            float h = muzzle.y - player.Body.GroundPoint.y;
            var targets = Enemy.AttackTargets;
            var rangeShell = Track(player);
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                var target = targets[i];
                if (!target || !target.Alive || Mathf.Abs(target.Depth - player.Depth) > laneWidth ||
                    h + radiusY < target.Height || h - radiusY > target.Height + target.bodyHeight) continue;
                float x = (target.X - muzzle.x) * facing;
                if (x < -target.halfWidth || x > reach + target.halfWidth) continue;
                struck?.Invoke(target);
                Hit(player, target, pelletEquivalent, facing, element, rangeShell, power, status, move: move);
            }
            if (rangeShell != null) rangeShell.pending--;
        }

        /// 喷火器's fan (Ub, 主创 12-21): everyone on the floor in front out to reach, the depth it covers widening from
        /// near (at the muzzle) to far (at the end). light: a tick that does not knock them out of the fire.
        internal static int Cone(PlayerController player, Vector3 muzzle, float facing, float reach, float near, float far,
            int pelletEquivalent, Element element, float power, StatusDef status, bool light, string move)
        {
            var targets = Enemy.AttackTargets;
            var rangeShell = Track(player);
            int hits = 0;
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                var target = targets[i];
                if (!target || !target.Alive || target.Height > 1.6f) continue;
                float x = (target.X - muzzle.x) * facing;
                if (x < -target.halfWidth || x > reach + target.halfWidth) continue;
                float spread = Mathf.Lerp(near, far, Mathf.Clamp01(x / reach));
                if (Mathf.Abs(target.Depth - player.Depth) > spread) continue;
                Hit(player, target, pelletEquivalent, facing, element, rangeShell, power, status, light, move);
                hits++;
            }
            if (rangeShell != null) rangeShell.pending--;
            return hits;
        }

        internal static void Hit(PlayerController player, Enemy target, int pelletEquivalent, float facing,
            Element element, CampTrainingRange.Shell rangeShell, float power = 1f, StatusDef status = null, bool light = false, string move = null)
        {   // power: the move's skill level (RunSkillTuning.Power), taken when it was cast; status: one stack of it per hit
            var basis = player.Def;
            bool heavy = pelletEquivalent > 1 && !light;
            var result = DamageSystem.Deal(new DamagePacket {
                attacker = player, owner = player, source = DamageSource.Skill, element = element,
                min = Mathf.RoundToInt(basis.dmgMin * pelletEquivalent * power), max = Mathf.RoundToInt(basis.dmgMax * pelletEquivalent * power),
                procCoef = element == Element.Fire ? .25f : 1f, status = status, statusStacks = status != null ? 1 : 0, move = move,
                reaction = new HitInfo { point = target.Center, dirX = facing, type = heavy ? HitType.Heavy : HitType.Light,
                    knock = heavy ? basis.knock : .2f, shake = heavy ? basis.shake : .015f }
            }, target);
            if (rangeShell != null && target.PracticeDummy && result.damage > 0)
                rangeShell.Hit(target.PracticeDummy, result, rangeShell.connected == 0);
        }
    }

    internal sealed class BuckRangedEffect : MonoBehaviour
    {
        LayeredClip art;
        SpriteRenderer sprite;
        float age, duration;
        int first, count;
        internal static void Play(LayeredClip clip, Vector3 origin, float facing, int order, float seconds,
            float length = 0f, Transform follow = null, int firstFrame = 0, int frameCount = -1, bool solid = false)   // solid: a thing in the room, in its light
        {
            if (!clip || clip.FrameCount == 0) return;
            var lib = FxClip.Get("buck-" + clip.id);
            if (lib != null)
            {   // the library animation fitted to the drawn strip's frame (same anchor and size), over a slightly longer time
                int n = lib.frames.Length;
                int a = Mathf.Clamp(Mathf.RoundToInt(firstFrame * n / (float)clip.FrameCount), 0, n - 1);
                int b = frameCount > 0 ? Mathf.Clamp(Mathf.RoundToInt((firstFrame + frameCount) * n / (float)clip.FrameCount) - 1, a, n - 1) : -1;
                float w = lib.frames[0].bounds.size.x;
                FxClip.Play(lib.id, origin, order, width: length > 0f ? length : w, flip: facing < 0f, seconds: seconds * lib.spawnLife,
                    first: a, stopAt: b, follow: follow, squash: length > 0f ? w / length : 1f, share: true);
                return;
            }
            var effect = new GameObject(clip.id).AddComponent<BuckRangedEffect>();
            effect.art = clip; effect.duration = seconds;
            effect.first = Mathf.Clamp(firstFrame, 0, clip.FrameCount - 1);
            effect.count = frameCount > 0 ? Mathf.Min(frameCount, clip.FrameCount - effect.first) : clip.FrameCount - effect.first;
            effect.sprite = effect.gameObject.AddComponent<SpriteRenderer>();
            effect.sprite.sprite = clip.body[effect.first]; effect.sprite.sortingOrder = order;
            if (solid) RoomStand.Dress(effect.sprite);
            effect.transform.position = origin;
            float sx = length > 0f && effect.sprite.sprite ? length / effect.sprite.sprite.bounds.size.x : 1f;
            effect.transform.localScale = new Vector3(facing * sx, 1f, 1f);
            if (follow) effect.transform.SetParent(follow, true);
            LanVisual.Track(effect);
        }
        void Update()
        {
            age += Time.deltaTime;
            if (age >= duration) { Destroy(gameObject); return; }
            sprite.sprite = art.body[first + Mathf.Min(count - 1, (int)(age / duration * count))];
        }
    }
}
