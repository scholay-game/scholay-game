#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 牛犀犀's three vehicles, each for its whole 30 s and its blast, driven from a pretend keyboard (do skilldamage k=rhino:ride):
    /// one and three enemies, held where they stand (as every other move is measured) and left to walk and fall as they do.
    /// `own` is what the machine deals by itself, `J` his own attack from aboard it.
    public sealed partial class SkillMeasure
    {
        /// how: 0 flies and shoots `far` away, 1 stands `far` away and shoots, 2 runs over them and back, 3 at the wheel right over them,
        /// 4 on the deck, shooting `far` away.
        static readonly (string id, int how, float far, string style)[] RideStyles = {
            ("rhino.fumbo.ride.a", 0, 1.7f, "飞着打 J，离 1.7"), ("rhino.fumbo.ride.a", 0, 3f, "飞着打 J，离 3"), ("rhino.fumbo.ride.a", 0, 4.5f, "飞着打 J，离 4.5"),
            ("rhino.fumbo.ride.b", 1, 5f, "停在 5 格外按住 J"), ("rhino.fumbo.ride.b", 2, 4f, "来回碾，按住 J"),
            ("rhino.fumbo.ride.ult", 3, 0f, "握方向盘停在头上"), ("rhino.fumbo.ride.ult", 4, 1.7f, "平板上打 J，离 1.7"), ("rhino.fumbo.ride.ult", 4, 3f, "平板上打 J，离 3") };
        readonly Dictionary<DamageSource, long> bySource = new();
        void Tally(HitEvent e) { bySource.TryGetValue(e.source, out long n); bySource[e.source] = n + e.damage; hits++; }

        IEnumerator Rides(CharacterDef def, Result[] r, string mode)
        {
            int only = mode.Length > 4 ? mode[4] - '0' : -1;
            if (only < 0) foreach (int n in new[] { 1, 3 })
            {
                yield return Plain('J', 2.2f, n, r);
                Debug.Log($"[RideDamage]\t下地平射 J\t{n}\t站定\t{r[0].total / 20f:0.0}");
            }
            using var devices = new TestDevices("ride measure");
            void Keys(params Key[] keys) => InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys));
            var held = new List<Key>();
            if (only is < 0 or 5)
                foreach (float gap in new[] { 2.2f, 4f })
                {   // the same thumb on the floor, for comparison
                    yield return Setup(gap, 1);
                    long had = Hp(); int shot = Hero.ShotsFired; bool press = false;
                    for (float until = Time.time + 20f; Time.time < until;) { press = !press; if (press) Keys(Key.J); else Keys(); yield return null; }
                    Keys();
                    Debug.Log($"[RideDamage]\t下地，同样的按法打 J，离 {gap}\t1\t站定\t每秒 {(had - Hp()) / 20f:0.0}\t{(Hero.ShotsFired - shot) / 20f:0.00} 发/秒");
                    Clear(); yield return new WaitForSeconds(.5f);
                }
            foreach (bool pinned in new[] { true, false })
                for (int s = 0; s < RideStyles.Length; s++)
                    foreach (int n in new[] { 1, 3 })
                    {
                        if (only >= 0 && (RideStyles[s].how != only || !pinned)) continue;
                        var (id, how, far, style) = RideStyles[s];
                        Learn(0, 1);
                        yield return Setup(3f, n);
                        Learn(0, 1);
                        var who = foes.Select(f => f.foe).ToArray();
                        if (!pinned)
                        {   // they walk, flinch and fall as in a fight
                            foes.Clear();
                            foreach (var foe in who) typeof(Enemy).GetField("poised", Any).SetValue(foe, false);
                        }
                        long Left() => who.Sum(f => f ? (long)f.hp : 0L);
                        long before = Left(); hits = 0; bySource.Clear();
                        CombatEvents.Hit += Tally;
                        int fired = Hero.ShotsFired;
                        bool cast = RhinoMachines.Cast(Hero, id);
                        float from = Time.time, offs = 0f, walked = 0f, aboard = 0f, tap = 0f, way = 1f, five = -1f;
                        var kit = Hero.GetComponent<RhinoMachines>();
                        bool down = false, lined = false;
                        yield return null;
                        while (cast && kit && kit.VehicleId == id && Time.time < from + 40f)
                        {
                            held.Clear();
                            var near = who.Where(f => f && f.Alive).OrderBy(f => Mathf.Abs(f.X - Hero.X)).FirstOrDefault();
                            bool on = RhinoMachines.OnVehicle(Hero), over = kit.VehicleSecondsLeft <= 0f;
                            if (on) { aboard += Time.deltaTime; if (near) { offs += Mathf.Abs(near.Depth - Hero.Depth) * Time.deltaTime; if (Hero.Moving) walked += Time.deltaTime; } }
                            if (five < 0f && Time.time > from + 5f) five = (before - Left()) / 5f;
                            if (!over && !on && Hero.State == PlayerState.Free && Time.time > tap)
                            {   // aboard, and again whenever he is knocked off
                                if (Mathf.Abs(Hero.X - kit.VehiclePosition.x) > 3.4f || Mathf.Abs(Hero.Depth - kit.VehiclePosition.y) > .6f) Hero.Teleport(kit.VehiclePosition.x, kit.VehiclePosition.y - .3f, 1f);
                                held.Add(Key.F); tap = Time.time + .5f;
                            }
                            else if (!over && on && near)
                            {
                                if (how == 4 && pinned && !lined && aboard > 1.5f) { lined = true; for (int i = 0; i < foes.Count; i++) foes[i] = (foes[i].foe, foes[i].x, foes[i].depth + Hero.Depth - near.Depth); }   // nobody steers: they stand in line with the deck
                                float dx = near.X - Hero.X, dy = near.Depth - (how >= 3 ? kit.VehiclePosition.y : Hero.Depth), side = dx > 0f ? 1f : -1f;
                                void Go(float x) { if (Mathf.Abs(x) > .05f) held.Add(x > 0f ? Key.D : Key.A); }
                                void Deep(float room) { if (Mathf.Abs(dy) > room) held.Add(dy > 0f ? Key.W : Key.S); }
                                bool shoots = true;
                                if (how == 0)
                                {
                                    if (kit.ThopterNow is { aloft: false }) held.Add(Key.Space);
                                    if (Hero.Facing != side || Mathf.Abs(dx) > far + .3f) Go(side);
                                    else if (Mathf.Abs(dx) < far - .3f) Go(-side);
                                    Deep(.2f);
                                }
                                else if (how == 1) { if (Hero.Facing != side || Mathf.Abs(dx) > far) Go(side); Deep(.4f); }
                                else if (how == 2)
                                {
                                    float past = kit.VehiclePosition.x - near.X;
                                    if (past * way > far || Mathf.Abs(kit.VehiclePosition.x - (way > 0f ? Hero.maxX : Hero.minX)) < 2.5f) way = -way;
                                    Go(way); Deep(.3f);
                                }
                                else if (kit.BusNow is { } bus)
                                {
                                    if (how == 3)
                                    {
                                        shoots = false;
                                        if (!bus.driven) { if (Mathf.Abs(bus.spot.x) < 2.4f) Go(1f); else if (Time.time > tap) { held.Add(Key.F); tap = Time.time + .4f; } }
                                        else { float off = near.X - bus.at.x; if (Mathf.Abs(off) > 1.2f) Go(off); Deep(.25f); }
                                    }
                                    else if (Hero.Facing != side || Mathf.Abs(dx) > far + .3f && bus.spot.x * side < 2.6f) Go(side);
                                    else if (Mathf.Abs(dx) < far - .3f && bus.spot.x * side > -2.6f) Go(-side);
                                }
                                if (shoots) { down = how is 1 or 2 || !down; if (down) held.Add(Key.J); }
                            }
                            Keys(held.ToArray());
                            yield return null;
                        }
                        Keys();
                        float seconds = Time.time - from;
                        yield return new WaitForSeconds(.4f);   // the last of its blast and pools
                        CombatEvents.Hit -= Tally;
                        long total = before - Left();
                        long J = bySource.Where(p => p.Key is DamageSource.Weapon or DamageSource.AirShot or DamageSource.Melee || how is 0 or 4 && p.Key == DamageSource.Status).Sum(p => p.Value);
                        Debug.Log($"[RideDamage]\t{id}\t{style}\t{n}\t{(pinned ? "站定" : "会走会倒")}\t每秒 {total / seconds:0.0}\t车 {(total - J) / seconds:0.0}\tJ {J / seconds:0.0}\t头5秒 {five:0.0}\t共 {total}\t{seconds:0.0} 秒\t在车上 {aboard:0.0}\t{hits} 下\t前后差 {offs / Mathf.Max(.1f, aboard):0.00}\t在走 {walked:0.0}\t{(Hero.ShotsFired - fired) / Mathf.Max(.1f, aboard):0.00} 发/秒{(cast ? "" : "\t没叫出来")}\t{string.Join(" ", bySource.Select(p => p.Key + "=" + p.Value))}");
                        foreach (var foe in who) if (foe) foe.hp = 1;
                        Clear();
                        yield return new WaitForSeconds(.5f);
                    }
        }
    }
}
#endif
