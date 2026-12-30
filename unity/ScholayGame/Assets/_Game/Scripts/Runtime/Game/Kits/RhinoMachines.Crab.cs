using UnityEngine;

namespace ScholayGame
{
    /// 牛犀犀's two plain summons as redrawn 12-24. 电子寄居蟹 (rhino.fumbo.summon.core, and the passive's followers): a crab in
    /// the wreck of a police car, crawls up to its prey and nips it, sparks between the claws. 发酵炮 (rhino.fumbo.summon.b):
    /// stands where it landed and coughs lumps of mash; whoever is hit walks slowly for a while (StatusDef.Mash).
    /// Both drop in from above and jump out of the picture when their time is up; neither takes the wheel of his cars.
    internal sealed partial class RhinoMachines
    {
        const string CrabArt = "rhino-hermit-crab", CannonArt = "rhino-ferment-cannon", MashArt = "rhino-mash";
        const float CrabReach = 1.4f, CrabClear = .95f;   // where the outstretched claw still nips, and how far off it stands
        const float CrabEvery = .64f, CannonEvery = 1.28f, CannonSight = 10.5f;
        const int CrabDamage = 13, CannonDamage = 23;

        sealed class Critter
        {
            internal readonly string Art;
            readonly LayeredClip idle, move, attack, appear;
            readonly SpriteRenderer body, shadow;
            readonly float shade, born = Time.time, phase = Random.value * 2f;
            internal float ShadeWidth => shade;
            float struck = -10f, step, stepped = -1f;
            bool landed, blow;

            internal Critter(string art, GameAssets assets, Transform root, SpriteRenderer body, float shade)
            {
                Art = art; this.body = body; this.shade = shade;
                idle = SummonDrop.Clip(assets, art, "idle");
                move = SummonDrop.Clip(assets, art, "move");
                attack = SummonDrop.Clip(assets, art, "attack");
                appear = SummonDrop.Clip(assets, art, "appear");
                shadow = SummonDrop.Shadow(root);
                body.sprite = appear.body[0];
            }

            internal bool Arriving => Time.time - born < SummonDrop.ArriveSeconds(appear);
            internal bool Striking => Time.time - struck < attack.FrameStart(attack.FrameCount);
            internal float BlowSeconds => attack.FrameStart(attack.impactFrame);
            internal void Strike() { struck = Time.time; blow = true; }
            /// True once per strike, when the claw shuts or the shot leaves.
            internal bool Blow()
            {
                if (!blow || Time.time - struck < attack.FrameStart(attack.impactFrame)) return false;
                blow = false;
                return true;
            }

            internal void Draw(Machine m, float walked)
            {
                float height = 0f;
                if (walked > .0005f && move) { step = Mathf.Repeat(step + walked / CrabPace, move.FrameStart(move.FrameCount)); stepped = Time.time; }
                if (Arriving) body.sprite = SummonDrop.Arriving(appear, Time.time - born, out height);
                else if (Striking) body.sprite = attack.body[attack.FrameAt(Time.time - struck)];
                else if (Time.time - stepped < .08f) body.sprite = move.body[move.FrameAt(step)];
                else body.sprite = idle.body[idle.FrameAt(Mathf.Repeat(Time.time + phase, idle.FrameStart(idle.FrameCount)))];
                if (!landed && Time.time - born >= SummonDrop.FallSeconds)
                {
                    landed = true;
                    SummonDrop.Dust(m.Position.x, m.Position.y, shade * 1.5f);
                    GameAudio.Action(GameAudio.Cue.Land, m.Position.x, .85f);
                }
                float scale = DepthBody.Scale(m.Position.y);
                body.transform.localScale = new Vector3(scale * m.Face, scale, 1f);
                body.transform.position = Floor.Point(m.Position.x, m.Position.y, height);
                body.sortingOrder = Floor.Order(m.Position.y) + 6;
                SummonDrop.Shade(shadow, m.Position.x, m.Position.y, shade, height, body);
            }
            const float CrabPace = 2.6f;   // units a second its drawn steps cover
        }

        Machine NewCrab(string id, Vector2 at, float face, float power)
        {
            var m = new Machine(id, "summon", 0, 0f, at, face) { Cooldown = .2f, Power = power };
            m.Critter = new Critter(CrabArt, owner.assets, m.Root.transform, m.Body, 1.5f);
            return m;
        }

        /// One 寄居蟹: up to the n-th place around its prey, a nip every .64 s; back to him when there is nobody.
        void TickCrab(Machine m, int slot, float dt)
        {
            var crab = m.Critter;
            m.Pin();
            var was = m.Position;
            if (!crab.Arriving)
            {
                m.Cooldown -= dt;
                if (crab.Blow()) Nip(m);
                var target = Closest(m.Position, 12f);
                if (!crab.Striking)
                {
                    if (target)
                    {
                        var spot = SummonLegs.Beside(At(target), SummonSlots.Around(target, slot, owner.X, CrabReach + target.halfWidth, CrabClear));
                        float dx = target.X - m.Position.x;
                        bool near = Mathf.Abs(dx) <= CrabReach + target.halfWidth * .5f && Mathf.Abs(target.Depth - m.Position.y) <= .36f && Mathf.Abs(dx) >= .5f;
                        if ((m.Position - spot).sqrMagnitude > .01f && !(near && m.Cooldown <= 0f)) m.WalkTo(spot, 4.3f, dt, owner);
                        Toward(m, target.X);
                        if (near && m.Cooldown <= 0f)
                        {
                            crab.Strike();
                            m.Cooldown = CrabEvery;
                            GameAudio.Action(GameAudio.Cue.CrabClaw, m.Position.x, 1f, Mathf.Max(0f, crab.BlowSeconds - .06f));
                        }
                    }
                    else
                    {
                        var spot = SummonLegs.Beside(OwnerPosition, Offset(SummonSlots.Follow(owner.X, owner.Depth, owner.Facing, slot), 0f, 0f));
                        if (Vector2.Distance(m.Position, spot) > .35f) m.WalkTo(spot, 3.8f, dt, owner);
                    }
                }
            }
            crab.Draw(m, Vector2.Distance(was, m.Position));
        }

        void Nip(Machine m)
        {
            var claw = Offset(m.Position, m.Face * 1.05f, 0f);
            Strike(claw, .85f, .48f, Scaled(CrabDamage, m.Power), HitType.Light, Element.None, true, move: m.Id);
            float s = DepthBody.Scale(m.Position.y);
            FxClip.Play("hit-shock", Floor.Point(m.Position.x + m.Face * 1.36f * s, m.Position.y, .3f * s), Floor.Order(m.Position.y) + 8, width: .8f * s, share: true);
        }

        /// 发酵炮: it stays where it stands; a lump of mash every 1.28 s at the nearest within its range.
        void TickCannon(Machine m, float dt)
        {
            var cannon = m.Critter;
            m.Pin();
            if (!cannon.Arriving)
            {
                m.Cooldown -= dt;
                var target = Closest(m.Position, CannonSight);
                if (target && !cannon.Striking)
                {
                    Toward(m, target.X);
                    if (m.Cooldown <= 0f)
                    {
                        cannon.Strike();
                        m.Cooldown = CannonEvery;
                    }
                }
                if (cannon.Blow() && target)
                {
                    float s = DepthBody.Scale(m.Position.y);
                    var muzzle = new Vector2(m.Position.x + m.Face * .74f * s, m.Position.y);
                    MissilesFired++;
                    projectiles.Add(RhinoMachineMissile.LaunchMash(this, muzzle, .78f * s, target, Scaled(CannonDamage, m.Power), owner.assets));
                    GameAudio.Action(GameAudio.Cue.MashShot, m.Position.x);
                }
            }
            cannon.Draw(m, 0f);
        }

        /// The mash meets something: it hits like the shot it replaces and whoever is hit walks slowly.
        internal void Splash(Vector2 at, float height, float face, int damage)
        {
            GameAudio.Action(GameAudio.Cue.MashSplat, at.x);
            Strike(at, .86f, .48f, damage, HitType.Heavy, Element.None, true, status: StatusDef.Mash);
            MashSplat.Play(owner ? owner.assets : null, transform.parent, at, height, face);
        }
    }

    /// A lump of 发酵炮's mash bursting where it hit, once.
    internal sealed class MashSplat : MonoBehaviour
    {
        LayeredClip clip;
        SpriteRenderer art;
        float born;

        internal static void Play(GameAssets assets, Transform room, Vector2 at, float height, float face)
        {
            var clip = SummonDrop.Clip(assets, "rhino-mash", "attack");
            if (!clip || clip.FrameCount == 0) return;
            var go = new GameObject("酒糟溅开");
            go.transform.SetParent(room, false);
            var s = go.AddComponent<MashSplat>();
            s.clip = clip; s.born = Time.time;
            s.art = go.AddComponent<SpriteRenderer>();
            s.art.sprite = clip.body[0];
            if (ActorLighting.SharedMaterial) s.art.sharedMaterial = ActorLighting.SharedMaterial;   // in the room's light, like the cannon
            s.art.flipX = face < 0f;
            s.art.sortingOrder = Floor.Order(at.y) + 12;
            go.transform.position = Floor.Point(at.x, at.y, height);
            go.transform.localScale = Vector3.one * DepthBody.Scale(at.y) * 1.25f;
            LanVisual.Track(s);
        }

        void LateUpdate()
        {
            float t = Time.time - born;
            if (t >= clip.FrameStart(clip.FrameCount)) { LanVisual.End(this); Destroy(gameObject); enabled = false; return; }
            art.sprite = clip.body[clip.FrameAt(t)];
        }
    }
}
