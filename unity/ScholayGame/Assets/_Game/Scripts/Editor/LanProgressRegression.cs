using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    /// Batch-only persistence regression. Drives the real reward code with a synthetic roster and isolated disk.
    public static class LanProgressRegression
    {
        const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
        static string root, guestId;
        static readonly List<GameObject> created = new List<GameObject>();
        static List<LanSlot> Seats => (List<LanSlot>)typeof(LanSession).GetField("roster",Hidden).GetValue(null);
        static void Assert(bool value,string label)
        {
            if (!value) throw new Exception(label);
            Debug.Log("[LAN progress test] PASS " + label);
        }
        static void Session(bool host,int seat,string id)
        {
            var t = typeof(LanSession);
            t.GetProperty("Active").GetSetMethod(true).Invoke(null,new object[]{true});
            t.GetProperty("IsHost").GetSetMethod(true).Invoke(null,new object[]{host});
            t.GetProperty("LocalSeat").GetSetMethod(true).Invoke(null,new object[]{seat});
            // Each simulated machine has its own persisted key, personal skills and save directory.
            var path = Path.Combine(root,id);
            Directory.CreateDirectory(path);
            typeof(LanProgress).GetField("dataPath",Hidden).SetValue(null,path);
            var credentialType = t.Assembly.GetType("ScholayGame.LanIdentity",true);
            var handle = credentialType.GetField("key",Hidden);
            (handle.GetValue(null) as IDisposable)?.Dispose();
            handle.SetValue(null,null);
        }
        static void Actor(int seat)
        {
            var go=new GameObject("fixture player " + seat);
            created.Add(go);
            var body=go.AddComponent<DepthBody>(); body.x=seat+2; body.depth=1;
            var player=go.AddComponent<PlayerController>();
            typeof(PlayerController).GetField("body",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(player,body);
            LanProgress.Bind(seat,player);
        }
        static Enemy NativeEnemy(int ordinal)
        {
            var go=new GameObject("fixture enemy "+ordinal); created.Add(go);
            var body=go.AddComponent<DepthBody>(); body.x=13; body.depth=1;
            var enemy=go.AddComponent<Enemy>(); enemy.bounty=12;
            typeof(Enemy).GetField("body",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(enemy,body);
            LanProgress.RegisterEnemy(enemy);
            return enemy;
        }
        static void Host(string slot,string hostId)
        {
            Session(true,0,hostId);
            Seats.Clear();
            Seats.Add(new LanSlot {seat=0,character=0,name="主机",playerId=LanSession.LocalPlayerId,online=true});
            Seats.Add(new LanSlot {seat=1,character=1,name="客人",playerId=guestId,online=true});
            Assert(LanProgress.HostLoad(slot) && LanProgress.LockRoster(),"open " + slot);
            Actor(0); Actor(1);
        }
        static void AdvanceTo(NodeKind next,string label)
        {
            Assert(LanProgress.Advance() && LanProgress.Campaign.CurrentNode().kind == next, label);
            Actor(0); Actor(1); // Each scene load replaces the two live PlayerController instances.
        }
        static void TickPickups() => typeof(LanProgress).GetMethod("Tick",Hidden).Invoke(null,null);
        public static void Run()
        {
            if (!Application.isBatchMode || EditorApplication.isPlaying)
                throw new InvalidOperationException("Run this check in a separate batch editor.");
            root=Path.Combine(Path.GetTempPath(),"scholay-lan-regression-"+Guid.NewGuid().ToString("N"));
            string existingData=(string)typeof(LanProgress).GetField("dataPath",Hidden).GetValue(null);
            try
            {
                Directory.CreateDirectory(root);
                Session(false,1,"receipt-guest");
                guestId=LanSession.LocalPlayerId;
                Directory.CreateDirectory(Path.Combine(root,"host-A"));
                File.WriteAllText(Path.Combine(root,"host-A","campaign.json"),"{\"chapter\":6}");
                Host("A","host-A");
                LanProgress.Campaign.chapter=1;
                Assert(LanProgress.LockRoster(),"write room-entry checkpoint");
                var p=LanProgress.Roster;
                p[0].run.AddCurrency(99);
                File.WriteAllText(Path.Combine(root,"host-A","coop","A.json.tmp"),"interrupted next checkpoint");
                Host("A","host-A");
                p=LanProgress.Roster;
                Assert(p[0].run.Currency==0 && LanProgress.Campaign.chapter==1 && LanProgress.Campaign.CurrentNode().kind==NodeKind.Hub,
                    "interrupted write restores committed inventory and opens camp with the combat checkpoint");
                AdvanceTo(NodeKind.Normal,"depart camp for the saved first room");
                for(int i=0;i<7;i++)
                {
                    var enemy=NativeEnemy(i);
                    var hit = new HitEvent {target=enemy,owner=p[0].run.Player,killed=true,source=i%2==0 ? DamageSource.Status : DamageSource.Summon};
                    CombatEvents.RaiseHit(hit); CombatEvents.RaiseHit(hit);
                }
                p[0].run.Player.Body.x=p[1].run.Player.Body.x=13;   // where the enemies fell
                TickPickups();
                Assert(p[0].run.Currency==84 && p[1].run.Currency==84 && p[0].run.ReagentTotal==0 && p[1].run.ReagentTotal==0,
                       "seven native kills pay each player exactly once, including status and summon kills; enemies drop no items");
                p[0].run.Player.Body.x=2; p[1].run.Player.Body.x=3;
                Assert(LanProgress.TeamWipe(),"commit team wipe");
                Assert(LanProgress.Campaign.CurrentNode().kind==NodeKind.Hub && LanProgress.Campaign.step==0,
                    "team wipe routes directly to camp and retains the combat room");
                Host("A","host-A"); p=LanProgress.Roster;
                TickPickups();
                Assert(p[0].run.Dropped?.amount==84 && p[1].run.Dropped?.amount==84 && p[0].run.Currency==0 &&
                    p[0].run.Dropped.room=="1/1/0" && p[1].run.Dropped.room=="1/1/0",
                    "souls belong to the combat checkpoint and cannot be collected at matching coordinates in camp");
                AdvanceTo(NodeKind.Normal,"leaving camp after defeat resumes the same room");
                p[1].run.Player.Body.x=7;
                TickPickups();
                Assert(p[1].run.Dropped?.amount==84 && p[1].run.Currency==0,"one player cannot collect another player's soul");
                Assert(p[0].run.Currency==84 && p[0].run.Dropped==null,"returned player recovers their soul in the original room");
                AdvanceTo(NodeKind.Elite,"commit first room transition");
                Host("A","host-A"); p=LanProgress.Roster;
                Assert(LanProgress.Campaign.step==1 && LanProgress.Campaign.CurrentNode().kind==NodeKind.Hub &&
                    p[0].run.Currency==84 && p[1].run.Dropped?.amount==84,"post-commit restart keeps elite checkpoint and camp inventories");
                AdvanceTo(NodeKind.Elite,"leaving camp after restart resumes the elite room");
                LanProgress.RoomCleared();
                Assert(LanProgress.CanAdvance && LanProgress.SkillPoints==1,"elite opens the exit at once (no chest) and gives a durable +1 receipt");
                Host("A","host-A"); p=LanProgress.Roster;
                Assert(LanProgress.Campaign.CurrentNode().kind==NodeKind.Hub && LanProgress.CanAdvance &&
                    p[0].run.Treasures.Count==0 && p[1].run.Treasures.Count==0,
                    "an elite clear hands out no treasure, and camp is open after restart");
                AdvanceTo(NodeKind.Elite,"departing camp resumes the cleared elite");
                LanProgress.RoomCleared();
                Assert(LanProgress.CanAdvance && LanProgress.SkillPoints==1,"clearing the resumed elite cannot duplicate the receipt");
                string elite=LanProgress.MakeSnapshot();
                LanProgress.Leave(); Session(false,1,"receipt-guest"); LanProgress.ApplySnapshot(elite); LanProgress.ApplySnapshot(elite);
                Assert(LanProgress.SkillPoints==1,"repeated delivery gives one permanent skill point");
                Host("B","host-B"); LanProgress.Campaign.chapter=1; LanProgress.Campaign.step=1;
                LanProgress.RoomCleared();
                Seats[1].online=false;
                LanProgress.Campaign.step=3; // first playthrough chapter 1 has a fun room at step 2
                Assert(LanProgress.Campaign.CurrentNode().kind==NodeKind.Boss,"fixture reached chapter boss");
                string otherElite=LanProgress.MakeSnapshot();
                LanProgress.Leave(); Session(false,1,"receipt-guest"); LanProgress.ApplySnapshot(otherElite);
                Assert(LanProgress.SkillPoints==1 && LanProgress.LocalMember.currency==0,"same node on another host preserves points without repeating it or importing the previous wallet");
                Assert(LanProgress.TryUnlockSkill("fixture-study",1) && !LanProgress.TryUnlockSkill("fixture-study",1),
                    "the personal skill purchase is charged once");
                LanProgress.Leave(); Session(false,1,"receipt-guest"); LanProgress.ApplySnapshot(elite);
                Assert(LanProgress.SkillPoints==0 && LanProgress.HasUnlockedSkill("fixture-study"),
                    "changing hosts keeps a purchased unlock and the spent point");
                Host("B","host-B");
                Seats[1].online=false;
                AdvanceTo(NodeKind.Elite,"depart camp with an offline peer");
                AdvanceTo(NodeKind.Fun,"advance from the elite with an offline peer");
                AdvanceTo(NodeKind.Boss,"advance past chapter fun room");
                LanProgress.RoomCleared();
                Assert(LanProgress.SkillPoints==3 && LanProgress.Roster[1].receipts.Count==1,"chapter boss pays two and offline character receives no new award");
                LanProgress.RoomCleared();
                Assert(LanProgress.SkillPoints==3,"repeated clear cannot grant bonus twice");
                Assert(File.ReadAllText(Path.Combine(root,"host-A","campaign.json"))=="{\"chapter\":6}","single-player save untouched");
                Debug.Log("[LAN progress test] STATUS OK; fixture " + root);
            }
            finally
            {
                LanProgress.Leave();
                foreach (var go in created) if (go) UnityEngine.Object.DestroyImmediate(go);
                created.Clear(); Seats.Clear();
                typeof(LanProgress).GetField("dataPath",Hidden).SetValue(null,existingData);
            }
        }
    }
}
