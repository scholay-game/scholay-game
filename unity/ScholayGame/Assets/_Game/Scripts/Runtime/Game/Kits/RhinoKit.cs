using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 牛犀犀 (SYSTEMS.md 六). Starting skills:
    ///   1 火冰电切换: cycles the chamber — fire (burn), ice (chill → freeze), shock (5 stacks burst).
    ///   2 火力倾泻: 3 s of +150% attack speed without using ammo.
    ///   3 自爆小机器人: a little robot runs to the nearest enemy and explodes with the current chamber's element.
    public class RhinoKit : CharacterKit
    {
        public static readonly FormDef FireChamber = new FormDef
        {
            id = "rhino-fire", name = "火焰弹膛", switchCooldown = 0f, switchStagger = 0.15f,
            bulletElement = Element.Fire, bulletStatus = StatusDef.Burn, bulletStacks = 1,
        };
        public static readonly FormDef IceChamber = new FormDef
        {
            id = "rhino-ice", name = "冰霜弹膛", switchCooldown = 0f, switchStagger = 0.15f,
            bulletElement = Element.Ice, bulletStatus = StatusDef.Chill, bulletStacks = 1,
        };
        public static readonly FormDef ShockChamber = new FormDef
        {
            id = "rhino-shock", name = "雷电弹膛", switchCooldown = 0f, switchStagger = 0.15f,
            bulletElement = Element.Shock, bulletStatus = StatusDef.Shock, bulletStacks = 1,
        };
        public static readonly FormDef[] Chambers = { FireChamber, IceChamber, ShockChamber };
        static readonly FormDef LifeChamber = new FormDef
        {
            id = "rhino-life", name = "治疗弹膛", bulletElement = Element.Life, switchStagger = 0.15f,
        };
        int lifeHits;
        const int LifeThreshold = 3;
        static readonly Color[] ChamberColors = { new Color32(255, 140, 80, 255), new Color32(140, 210, 255, 255), new Color32(255, 230, 90, 255), new Color32(123, 237, 164, 255) };
        static readonly string[] ChamberHint = { "灼烧", "冰寒减速，叠满冻结", "感电，叠满爆发", "命中三次治疗附近队员" };

        public static readonly StatusDef Barrage = new StatusDef
        {
            id = "barrage", name = "火力倾泻", color = new Color32(255, 160, 90, 255), maxStacks = 1, duration = 3f,
            perStack = new[] { StatMod.Pct(Stat.AttackSpeed, 1.5f) }, flags = ActorFlag.FreeAmmo,
        };

        public int Index { get; private set; }
        FormDef Chamber(int i) => i == Chambers.Length ? LifeChamber : Chambers[i];
        public FormDef Current => Chamber(Index);
        public Color CurrentColor => ChamberColors[Index];
        readonly List<Skill> skills;
        readonly Skill[] equipped = new Skill[RhinoSpecialization.SlotCount];
        readonly Dictionary<string,Skill> learned = new();
        internal RhinoStorm Storm { get; private set; }
        int specialization = -1;
        internal int Specialization => specialization;
        public override IReadOnlyList<Skill> Skills => RunSkills ?? (specialization >= 0 ? equipped : skills);
        internal override Skill PracticeSkill(string id) =>
            PracticeSkillBook.TryFind("rhino", id, out int route, out int stage) ? MakeSkill(route, stage) : null;
        internal override bool AddFollower(Enemy victim) => RhinoMachines.AddFollower(P, victim);

        // 犀角顶's guard: the head goes down (frames 0-2), then the horn sways in front (3-8, looping)
        internal override (LayeredClip clip, int frame)? CatchPose(float held)
        {
            var guard = P.assets.Clip("rhino-schoolbag-horn-guard");
            if (!guard || guard.FrameCount < 4) return null;
            float intro = guard.FrameStart(3), loop = guard.FrameStart(guard.FrameCount) - intro;
            return (guard, guard.FrameAt(held < intro ? held : intro + Mathf.Repeat(held - intro, loop)));
        }
        internal override int Followers => P.TryGetComponent<RhinoMachines>(out var machines) ? machines.FollowerCount : 0;
        internal override void ClearFollowers() { if (P.TryGetComponent<RhinoMachines>(out var machines)) machines.ClearFollowers(); }

        internal override void Equip(int choice)
        {
            if (!ChangeChoice(choice)) return;
            RhinoSpecialization.Fill(equipped, choice, "rhino", MakeSkill);
            specialization = choice;
        }

        internal static float BaseCooldown(int route, int stage) => SkillCooldowns[route, stage];

        // Core, middle A, middle B, ultimate. The rapid branch's supplies start their timer on discharge; its core is
        // the 闪身打铁 居合 (M3), an instant move.
        static readonly float[,] SkillCooldowns = {
            { 4f, 7f, 9f, 18f }, { 4f, 7f, 8f, 16f },
            { 3f, 8f, 8f, 8f }, { 0f, 6f, 8f, 24f },
            { 2f, 12f, 5f, 12f }, { 2f, 5f, 6f, 13f }
        };

        Skill MakeSkill(int route, int stage)
        {
            string name = RhinoSpecialization.Name(route, stage);
            if (string.IsNullOrEmpty(name)) return null;
            string id = RhinoSpecialization.Id(route, stage);
            if (learned.TryGetValue(id,out var found)) return found;
            var skill = new Skill { id = id, name = name, desc = RhinoSpecialization.Instructions(id),
                castAnim = false, allowAir = route >= 2, cooldown = SkillCooldowns[route, stage],
                activate = () => route < 2 ? RhinoMachines.Cast(P,id) : RhinoStrikes.Cast(P,id) };
            if (route == 2 && stage > 0)
            {
                skill.cooldownOnEnd = true;
                skill.cooldown = stage == 3 ? 8f : RhinoRapidBuff.CooldownSeconds;
                skill.activate = stage == 3 ? () => RhinoGatling.Arm(P, skill) : () => RhinoRapidBuff.Cast(P, stage, skill);
            }
            else if (route == 5 && stage > 0)
            {   // fist stances: the skill enters the stance, K held or mashed plays the combo strings
                skill.cooldownOnEnd = true;
                int rounds = stage == 1 ? RhinoStrikes.PushMountainLayers : stage == 2 ? RhinoStrikes.LiftSkyLayers : RhinoStrikes.TenThousandLayers;
                // 万犀's last segment, the stampede, is its finisher: its lamp over the head is gold
                skill.activate = () => ComboStance.Begin(P, skill, "rhino.tajriba.combo", rounds, 15f,
                    () => RhinoStrikes.Cast(P, id), () => RhinoStrikes.Busy(P), stage == 3 ? 1 << (rounds - 1) : 0);
            }
            else if (route == 3 && stage == 0)
            {
                skill.passive = true;
                skill.activate = null;
            }
            else if (id == RhinoStorm.SkillId)
            {
                skill.blocked = () => Storm ? "龙卷风已在场，按住 J 可继续操控" :
                    RhinoRapidBuff.Active(P) ? "速射结束后可引导风暴" : null;
                skill.activate = () =>
                {
                    if (Storm) return false;
                    P.CancelRangedInput();
                    Storm = RhinoStorm.Spawn(P);
                    return true;
                };
            }
            learned.Add(id,skill);
            return skill;
        }

        public RhinoKit(PlayerController p) : base(p)
        {
            skills = new List<Skill>
            {
                new Skill { id = "rhino-element", name = "火冰电切换", desc = "轮换弹膛：火（灼烧）→ 冰（减速、冻结）→ 电（感电爆发）", cooldown = 1.2f, castAnim = false,
                            run = NextChamber },
                new Skill { id = "rhino-barrage", name = "火力倾泻", desc = "3 秒内攻速 +150%", cooldown = 10f, castAnim = false,
                            run = () =>
                            {
                                P.Status.Apply(Barrage, 1, P);
                                P.SetAmmo(P.Def.ammo);
                                FxClip.Play("buff-burst", P.Center, P.Body.SortingOrder + 9, width: 2.4f, tint: Barrage.color, seconds: .45f, fade: .1f, share: true);
                            } },
                new Skill { id = "rhino-bomber", name = "自爆小机器人", desc = "放出小机器人冲向最近的敌人爆炸，带当前弹膛的属性", cooldown = 8f, castTime = 0.4f,
                            run = PlaceBomber },
            };
        }

        void PlaceBomber()
        {
            float x = P.View.clip && P.View.clip.HasBakedWeapon ? P.View.MuzzleWorld().Value.x : P.X + P.Facing * .8f;
            BomberBot.Spawn(P, x, P.Depth, Current.bulletStatus, CurrentColor);
        }

        public override void Enter()
        {
            P.Forms.TryEnter(Current, true);
            if (LanSession.Active)
            {
                skills[0].name = "弹膛切换";
                skills[0].desc = "依次切换火、冰、电、治疗弹膛。治疗弹命中三次，为附近生命比例最低的队员回复 25 点生命。";
                CombatEvents.Hit += LifeHit;
            }
        }
        public override void Exit()
        {
            CombatEvents.Hit -= LifeHit;
            if (Storm) Object.Destroy(Storm.gameObject);
            Storm = null;
            P.Forms.Exit();
        }

        void LifeHit(HitEvent hit)
        {
            if (hit.owner != (ICombatant)P || hit.element != Element.Life || hit.damage <= 0 || !LanWorld.Available(P)) return;
            if (++lifeHits < LifeThreshold) return;
            lifeHits = 0;
            LanWorld.HealAlly(P);
        }

        void NextChamber()
        {
            int next = (Index + 1) % (Chambers.Length + (LanSession.Active ? 1 : 0));
            if (P.SwitchForm(Chamber(next))) Index = next;
            FxClip.Play("buff-burst", P.Center, P.Body.SortingOrder + 9, width: 1.8f, tint: CurrentColor, seconds: .4f, fade: .1f, share: true);
        }

        public override void OnFire(ref BulletMod b) { b.color = ChamberColors[Index]; }

        public override string Title => specialization >= 0 ? "按 U 选择技能栏 · 数字键使用技能" :
            $"{Current.name}（{ChamberHint[Index]}）" + (P.Status.Has(Barrage) ? "  · 火力倾泻中" : "");
        public override float GaugeFraction => Current == LifeChamber ? lifeHits / (float)LifeThreshold : -1f;
    }
}
