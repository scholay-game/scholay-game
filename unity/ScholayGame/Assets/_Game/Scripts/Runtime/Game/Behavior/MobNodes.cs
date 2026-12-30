using System;
using Unity.Behavior;
using Unity.Properties;
using UnityEngine;
using Action = Unity.Behavior.Action;

namespace ScholayGame
{
    // 怪物群行为图的节点 (Resources/Behavior/MobBrain; Enemy.Brain.cs). Each node asks its own enemy; the graph only decides
    // what comes next: 没发现 → 发现 → (走回原处 | 靠近 → 出手 → 收招), over and over. Category 「肖莱 · 怪物」 in the graph editor.

    /// Shared by the nodes: the enemy on the agent's own object.
    [Serializable, GeneratePropertyBag]
    public abstract partial class MobAction : Action
    {
        internal Enemy Mob;

        protected override Status OnStart()
        {
            if (!Mob) Mob = GameObject ? GameObject.GetComponent<Enemy>() : null;
            if (!Mob || !Mob.Brained) return Status.Failure;
            return OnUpdate();
        }

        protected static Status Of(bool done) => done ? Status.Success : Status.Running;
    }

    [Serializable, GeneratePropertyBag]
    [NodeDescription(name: "没发现", description: "站着，或在自己那一片慢慢走。英雄走进警觉范围（约半屏宽）或打了它，它和同一小群都醒。",
        story: "没发现：站着，或在自己那一片慢慢走", category: "肖莱 · 怪物", id: "7c1f0a52b6e94d3a9a1d0e5f4b2c8a01")]
    public partial class MobUnawareAction : MobAction
    {
        protected override Status OnUpdate() => Mob ? Of(Mob.BrainUnaware()) : Status.Failure;
    }

    [Serializable, GeneratePropertyBag]
    [NodeDescription(name: "发现", description: "回头，愣一下，叫一声。不出字。",
        story: "发现：回头愣一下，叫一声", category: "肖莱 · 怪物", id: "7c1f0a52b6e94d3a9a1d0e5f4b2c8a02")]
    public partial class MobNoticeAction : MobAction
    {
        protected override Status OnUpdate() => Mob ? Of(Mob.BrainNotice()) : Status.Failure;
    }

    [Serializable, GeneratePropertyBag]
    [NodeDescription(name: "走回原处", description: "英雄跑出它那一片太远、身边也没人：走回原处，忘掉他们，不回血。没跑远就不管（失败，换下一条）。",
        story: "跑太远了就走回原处（不回血）", category: "肖莱 · 怪物", id: "7c1f0a52b6e94d3a9a1d0e5f4b2c8a03")]
    public partial class MobLeashAction : MobAction
    {
        protected override Status OnUpdate()
        {
            if (!Mob) return Status.Failure;
            bool? home = Mob.BrainLeash();
            return home == null ? Status.Running : home.Value ? Status.Success : Status.Failure;
        }
    }

    [Serializable, GeneratePropertyBag]
    [NodeDescription(name: "靠近", description: "按自己的脾气走过去：直冲的直接上；试探的慢慢靠近、停一下再上；远程的找到能打到的位置就站住。排不上出手的就地做点小动作。",
        story: "按脾气靠近", category: "肖莱 · 怪物", id: "7c1f0a52b6e94d3a9a1d0e5f4b2c8a04")]
    public partial class MobApproachAction : MobAction
    {
        protected override Status OnUpdate() => Mob ? Of(Mob.BrainApproach()) : Status.Failure;
    }

    [Serializable, GeneratePropertyBag]
    [NodeDescription(name: "出手", description: "抬手、出招（原来的代码照旧）。", story: "出手",
        category: "肖莱 · 怪物", id: "7c1f0a52b6e94d3a9a1d0e5f4b2c8a05")]
    public partial class MobStrikeAction : MobAction
    {
        protected override Status OnUpdate() => Mob ? Of(Mob.BrainStrike()) : Status.Failure;
    }

    [Serializable, GeneratePropertyBag]
    [NodeDescription(name: "收招", description: "收招；挨打的硬直、倒地、起身也在这里等完（原来的代码照旧）。", story: "收招",
        category: "肖莱 · 怪物", id: "7c1f0a52b6e94d3a9a1d0e5f4b2c8a06")]
    public partial class MobRecoverAction : MobAction
    {
        protected override Status OnUpdate() => Mob ? Of(Mob.BrainRecover()) : Status.Failure;
    }
}
