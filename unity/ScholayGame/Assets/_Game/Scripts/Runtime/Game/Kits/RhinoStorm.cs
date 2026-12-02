using UnityEngine;

namespace ScholayGame
{
    // The wind keeps its ground position and accumulated charge when the caster lets go.
    internal sealed class RhinoStorm : MonoBehaviour
    {
        internal const string SkillId = "rhino.ustadi.charge.ult";
        internal const float Lifetime = 20f;
        const float DamageInterval = .32f;
        const float InitialRadius = 1.05f, MaxRadius = 3.7f, FullChargeSeconds = 19f;

        PlayerController owner;
        SpriteRenderer wall, eye, dust;
        float age, chargeTime, pulseClock;
        Vector2 position, previousPulse;
        internal Vector2 Position => position;
        internal LayeredClip ChannelPose { get; private set; }
        internal float Charge => Mathf.Clamp01(chargeTime / FullChargeSeconds);
        internal float Radius => Mathf.Lerp(InitialRadius,MaxRadius,Mathf.Pow(Charge,.73f));
        float Height => 1.85f + (Radius - InitialRadius) * 1.08f;
        float DepthRadius => .42f + Radius * .44f;

        internal static RhinoStorm Spawn(PlayerController player)
        {
            var storm = new GameObject("高速风暴").AddComponent<RhinoStorm>();
            storm.owner = player;
            storm.ChannelPose = player.assets.Clip("rhino-strike-charge");
            storm.position = storm.previousPulse = new Vector2(
                Mathf.Clamp(player.X + 1.65f * player.Facing, player.minX, player.maxX), player.Depth);
            storm.eye = RhinoFieldFx.Layer(storm.transform, "风眼范围", RhinoFieldFx.StormEye);
            storm.wall = RhinoFieldFx.Layer(storm.transform, "旋壁", RhinoFieldFx.StormWall);
            storm.dust = RhinoFieldFx.Layer(storm.transform, "卷尘", RhinoFieldFx.StormDust);
            storm.Paint();
            LanVisual.Track(storm);
            GameAudio.Action(GameAudio.Cue.SwingStaff, storm.position.x, .74f);
            return storm;
        }

        internal void Steer(Vector2 input, float dt)
        {
            chargeTime = Mathf.Min(FullChargeSeconds, chargeTime + dt);
            position.x = Mathf.Clamp(position.x + input.x * 4.8f * dt, owner.minX, owner.maxX);
            position.y = Mathf.Clamp(position.y + input.y * 3.1f * dt, DepthBody.MinDepth, DepthBody.MaxDepth);
        }

        void Update()
        {
            if (!owner || !owner.isActiveAndEnabled || !owner.IsAlive || owner.Def.id != "rhino")
            {
                Destroy(gameObject);
                return;
            }
            float dt = Time.deltaTime;
            if (dt <= 0f || LanMenu.SoloPaused) return;
            age += dt;
            if (age >= Lifetime)
            {
                Destroy(gameObject);
                return;
            }
            Paint();
            pulseClock -= dt;
            if (pulseClock > 0f) return;
            Strike();
            previousPulse = position;
            pulseClock += DamageInterval;
        }

        void Paint()
        {
            float radius = Radius, height = Height;
            float fade = Mathf.Lerp(.28f,1f,Mathf.Clamp01((Lifetime-age)/.35f));
            int order = Floor.Order(position.y);
            transform.position = Floor.Point(position.x,position.y);
            RhinoFieldFx.Ground(eye,RhinoFieldFx.StormEye,position,new Vector2(radius,DepthRadius),age,.84f*fade);
            wall.sprite = RhinoFieldFx.StormWall.At(Mathf.FloorToInt(age*RhinoFieldFx.StormWall.Fps));
            wall.transform.localPosition = new Vector3(0f,.035f);
            // The lip spans 96 of 124 source pixels, and the cone rises 80 of 98.
            RhinoFieldFx.Fit(wall,2f*radius*124f/96f,height*98f/80f);
            wall.sortingOrder=order+7;
            wall.color=new Color(1f,1f,1f,.94f*fade);
            dust.sprite=RhinoFieldFx.StormDust.At(Mathf.FloorToInt(age*RhinoFieldFx.StormDust.Fps));
            dust.transform.localPosition=new Vector3(0f,.075f);
            RhinoFieldFx.Fit(dust,2f*radius,Mathf.Lerp(.90f,2.4f,Charge));
            dust.sortingOrder=order+9;
            dust.color=new Color(1f,1f,1f,.9f*fade);
        }

        void Strike()
        {
            float radius = Radius;
            float depth = DepthRadius;
            // Sweep between pulse centres, including every enemy crossed while the player steers.
            var path = new Vector2((position.x - previousPulse.x) / radius, (position.y - previousPulse.y) / depth);
            float length = path.sqrMagnitude;
            int damage = Mathf.RoundToInt(5f + 10f * Charge);
            foreach (var enemy in Enemy.AttackTargets.ToArray())
            {
                if (!enemy || !enemy.Alive || enemy.Height > Height) continue;
                var offset = new Vector2((enemy.X - previousPulse.x) / radius, (enemy.Depth - previousPulse.y) / depth);
                float t = length > .00001f ? Mathf.Clamp01(Vector2.Dot(path, offset) / length) : 0f;
                if ((offset - t * path).sqrMagnitude > 1f) continue;
                DamageSystem.Deal(new DamagePacket {
                    attacker = owner, owner = owner, source = DamageSource.Skill, min = damage, max = damage + 1,
                    procCoef = .18f, reaction = new HitInfo {
                        tick = true, type = HitType.Light, dirX = enemy.X >= position.x ? 1f : -1f,
                        point = enemy.Center, chargePower = 1f + Charge
                    }
                }, enemy);
            }
        }
    }
}
