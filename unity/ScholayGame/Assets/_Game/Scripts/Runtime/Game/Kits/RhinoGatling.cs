using UnityEngine;

namespace ScholayGame
{
    public partial class PlayerController
    {
        internal RhinoGatling rhinoGatling;
        internal bool GatlingFireHeld => FireButtonHeld;

        internal Vector3? GatlingMuzzle(LayeredClip pose, int frame)
        {
            ShowRhinoPose(pose, frame);
            ShowNow(0f);
            return view.MuzzleWorld();
        }
    }

    /// The rotary gun is a supply (ISkillSupply): once armed, 40 rounds over 15 seconds. Holding or mashing J
    /// plants Rhino and fires; between bursts he walks freely. A back-hop only ends the current burst. The
    /// cooldown starts when the rounds or the time run out.
    internal sealed class RhinoGatling : MonoBehaviour, ISkillSupply
    {
        internal const string SkillId = "rhino.ustadi.rapid.ult";
        internal const int Capacity = 40;
        internal const float WindowSeconds = 15f;
        const float Cadence = .096f;
        static readonly CharacterDef Round = new() {
            id = "rhino-rotary-round", bulletSpeed = 22f, range = 9.5f, dmgMin = 10, dmgMax = 13,
            shotSprite = SpriteFactory.Kind.Bullet, shotScale = 1.5f, hit = HitType.Light, knock = .9f, shake = .025f
        };
        static readonly Element[] Elements = { Element.Fire, Element.Ice, Element.Shock };
        static readonly StatusDef[] Status = { StatusDef.Burn, StatusDef.Chill, StatusDef.Shock };
        static readonly Color[] Colors = { new Color32(255,137,67,255), new Color32(126,230,255,255), new Color32(254,232,109,255) };

        PlayerController owner;
        Skill skill;
        LayeredClip pose;
        bool held, fired;
        float elapsed, nextShot, releasedAt, expires;
        internal int RoundsFired { get; private set; }
        internal bool IsUsing(Skill action) => action != null && skill == action;
        public bool SupplyActive => skill != null;
        public int SupplyRemaining => Capacity - RoundsFired;
        public int SupplyCapacity => Capacity;
        public bool SupplyExpiring => skill != null && expires - Time.time <= 3f;
        public string SupplyLabel => $"剩 {SupplyRemaining} 发";
        internal Vector3 LastMuzzle { get; private set; }
        internal static bool Active(PlayerController p) => p && p.rhinoGatling && p.rhinoGatling.skill != null;
        internal static bool Firing(PlayerController p) => Active(p) && p.rhinoGatling.held;

        internal static bool Arm(PlayerController p, Skill action)
        {
            if (!p || !p.IsAlive || !(p.Kit is RhinoKit) || RhinoStrikes.Busy(p)) return false;
            var clip = p.assets.Clip("rhino-strike-gatling");
            if (!clip || !clip.HasBakedWeapon) return false;
            if (!p.rhinoGatling) p.rhinoGatling = p.gameObject.AddComponent<RhinoGatling>();
            var gun = p.rhinoGatling;
            RhinoRapidBuff.Withdraw(p);
            p.BeginRhinoAction();
            p.Body.height = 0f;
            gun.owner = p;
            gun.pose = clip;
            gun.skill = action;
            gun.held = p.GatlingFireHeld || (p.Companion != null && !LanSession.Active);
            gun.fired = false;
            gun.elapsed = gun.nextShot = 0f;
            gun.releasedAt = -1f;
            gun.RoundsFired = 0;
            gun.expires = Time.time + WindowSeconds;
            action.ReadyAt = 0f;
            p.ShowRhinoPose(clip, 0);
            p.Say("按住或连按 J 扫射，松开可走动");
            return true;
        }

        internal static bool FireEdge(PlayerController p, bool pressed)
        {
            if (!Active(p)) return false;
            var gun = p.rhinoGatling;
            if (pressed)
            {
                if (!p.IsAlive || p.State is not (PlayerState.Free or PlayerState.Air)) return true;
                gun.held = true;
                gun.elapsed = 0f;
                gun.releasedAt = -1f;
                gun.skill.ReadyAt = 0f;
                if (!gun.fired && Time.deltaTime > 0f)
                {
                    gun.Fire();
                    gun.nextShot = Cadence;
                }
            }
            else if (gun.held)
            {
                gun.held = false;
                gun.releasedAt = Time.time;
            }
            return true;
        }

        internal bool Tick(float dt, Vector2 movement, bool hop, bool interrupt)
        {
            if (skill == null) return false;
            if (!owner.IsAlive || !(owner.Kit is RhinoKit)) { Stop(); return false; }
            if (Time.time >= expires || RoundsFired >= Capacity) { Stop(); return false; }
            if (owner.State != PlayerState.Free || hop || interrupt) { held = false; return false; }
            // Between bursts Rhino walks with the gun shouldered; the controller moves him as usual.
            if (!held) return false;
            if (Mathf.Abs(movement.x) > .2f) owner.Face(movement.x);
            elapsed += dt;
            while (RoundsFired < Capacity && nextShot <= elapsed)
            {
                Fire();
                nextShot += Cadence;
            }
            if (RoundsFired >= Capacity) Stop();
            return true;
        }

        void Fire()
        {
            int frame = RoundsFired % pose.FrameCount;
            Vector3? socket = owner.GatlingMuzzle(pose,frame);
            if (!socket.HasValue) return;
            Vector3 mouth = socket.Value;
            int index = RoundsFired % Elements.Length;
            float height = mouth.y - owner.Body.GroundPoint.y;
            var bullet = Shot.Spawn(Round,mouth.x,owner.Depth,height,owner.Facing,
                Mathf.Sin(RoundsFired*.72f)*.22f,false,.38f,owner:owner,source:DamageSource.Skill,
                element:Elements[index],status:Status[index],statusStacks:1,procCoef:.18f,tint:Colors[index]);
            bullet.UseEelCell(RhinoEelFx.Rotary[index], RoundsFired % 2 == 0 ? .15f : -.15f);
            RhinoEelFx.Flash(bullet, owner.Body.SortingOrder + 12, true);
            GameAudio.EelRelease(true, mouth.x, RoundsFired);
            LastMuzzle=mouth;
            RoundsFired++;
            fired=true;
        }

        void Stop()
        {
            if (skill != null) skill.BeginCooldown();
            skill = null;
            held = fired = false;
            releasedAt = -1f;
        }

        internal static void Withdraw(PlayerController p)
        {
            if (p && p.rhinoGatling) p.rhinoGatling.Stop();
        }
        void OnDisable() => Stop();
    }
}
