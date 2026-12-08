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
        static int party = 2;   // seats in the current pass: 2, 3 or 4, each seat on its own hero
        static readonly string[] guestIds = new string[4];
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
            t.GetProperty("InGame").GetSetMethod(true).Invoke(null,new object[]{host});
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
            var enemy=go.AddComponent<Enemy>(); enemy.bounty=12; enemy.clipPrefix="shieldmech"; enemy.studyWorth=.5f;
            typeof(Enemy).GetField("body",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(enemy,body);
            LanProgress.RegisterEnemy(enemy);
            return enemy;
        }
        static void Host(string slot,string hostId)
        {
            Session(true,0,hostId);
            Seats.Clear();
            Seats.Add(new LanSlot {seat=0,character=0,name="主机",playerId=LanSession.LocalPlayerId,online=true});
            for (int seat=1;seat<party;seat++)
                Seats.Add(new LanSlot {seat=seat,character=seat,name="客人"+seat,playerId=guestIds[seat],online=true});
            Assert(LanProgress.HostLoad(slot) && LanProgress.LockRoster(),"open " + slot);
            Actors();
        }
        static void Actors() { for (int seat=0;seat<party;seat++) Actor(seat); }
        static void AdvanceTo(NodeKind next,string label)
        {
            Assert(LanProgress.Advance() && LanProgress.Campaign.CurrentNode().kind == next, label);
            Actors(); // Each scene load replaces every live PlayerController instance.
        }
        static void TickPickups() => typeof(LanProgress).GetMethod("Tick",Hidden).Invoke(null,null);
        [Serializable] sealed class GrowthRequest { public int epoch, character, action, value, route, other, expect; }
        const int Study = 0, Drop = 1, Sell = 2, Buy = 3, Arrange = 4;
        // Study: `value` is a stage of the seat's main route. Arrange: number keys `value` and `other` trade moves.
        static bool Request(int seat,int action,int value,int expect,int other = 0)
        {
            var member = Array.Find(LanProgress.Roster, m => m.seat == seat);
            var json = JsonUtility.ToJson(new GrowthRequest { epoch = LanSession.RoomEpoch, character = member.character, action = action, value = value,
                route = MainRoute(member), other = other, expect = expect });
            string before = JsonUtility.ToJson(member.growth) + member.run?.Currency;
            typeof(LanProgress).GetMethod("Receive",Hidden).Invoke(null,new object[]{seat,"party-growth",json});
            return JsonUtility.ToJson(member.growth) + member.run?.Currency != before;
        }
        static int Held(LanProgress.Member m,int resource) => ((int[])typeof(RunSkillGrowth).GetField("resources").GetValue(m.growth))[resource];
        // the skill tree keeps route * 4 + stage; the regression studies the main route's moves
        static int Level(LanProgress.Member m,int stage) => m.growth.levels[MainRoute(m) * 4 + stage];
        static int MainRoute(LanProgress.Member m) => (int)typeof(LanProgress).Assembly.GetType("ScholayGame.SkillLoadout")
            .GetMethod("OpenRoute",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{CharacterDef.Roster[m.character].id});
        /// The main route's own resource.
        static int Route(LanProgress.Member m) => MainRoute(m) / 2;
        static void Give(LanProgress.Member m,int resource,int n) =>
            ((int[])typeof(RunSkillGrowth).GetField("resources").GetValue(m.growth))[resource] += n;
        static List<ResourceDrop> Drops => (List<ResourceDrop>)typeof(LanProgress).Assembly.GetType("ScholayGame.LanProgress+Voyage")
            .GetField("drops").GetValue(typeof(LanProgress).GetField("active",Hidden).GetValue(null));
        // Rooms no longer wait for a draft. Each seat studies its core once; a repeated request is a no-op.
        static bool SeatOnline(int seat) => Seats.Exists(s => s.seat == seat && s.online);
        static void ClaimGrowth()
        {
            Assert(LanProgress.CanAdvance,"a cleared room never waits for skill choices");
            foreach (var member in LanProgress.Roster)
            {
                if (Level(member,0) >= 5 || !SeatOnline(member.seat)) continue;
                if (Level(member,0) == 1)
                {   // the first claim also drags number key 1 onto key 3 and back (any time, not only in a cleared room)
                    int first = member.growth.keys[0];
                    Assert(Request(member.seat,Arrange,0,first,2) && member.growth.keys[2]==first,"seat " + member.seat + " drags number key 1 onto key 3");
                    Assert(!Request(member.seat,Arrange,0,first,2),"seat " + member.seat + " repeating the same drag changes nothing");
                    Assert(Request(member.seat,Arrange,0,member.growth.keys[0],2) && member.growth.keys[0]==first,"seat " + member.seat + " drags it back");
                }
                Give(member,Route(member),Level(member,0) >= 3 ? 3 : 2);   // Lv2-3 cost 2, Lv4-5 cost 3
                int level = Level(member,0);
                Assert(Request(member.seat,Study,0,level) && Level(member,0)==level+1,"seat " + member.seat + " studies its core from the backpack");
                Assert(!Request(member.seat,Study,0,level),"seat " + member.seat + " repeating the same request changes nothing");
            }
        }
        static void Merchant(float x)
        {
            var go=new GameObject("fixture merchant"); created.Add(go);
            var body=go.AddComponent<DepthBody>(); body.x=x; body.depth=1;
            var npc=go.AddComponent<NpcIdle>();
            var t=typeof(NpcIdle);
            t.GetField("body",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(npc,body);
            t.GetField("Role",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(npc,Enum.Parse(t.Assembly.GetType("ScholayGame.Resident"),"Merchant"));
            var residents=(System.Collections.IList)t.GetField("Residents",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            residents.Add(npc);
        }
        static void DrawSchoolRoom(int seed,NodeKind expected)
        {
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(seed);
                AdvanceTo(expected,"the school exit draws " + expected);
            }
            finally { UnityEngine.Random.state = random; }
        }
        // The last seat drops while a fight is under way. The host must still pay the others, finish the room,
        // move on and save; the absent seat keeps its place, hero and backpack and simply earns nothing meanwhile.
        static void DropOutMidRoom()
        {
            Host("Drop","host-drop");
            AdvanceTo(NodeKind.Normal,"mid-room drop: enter the first fight");
            var p=LanProgress.Roster; var gone=p[party-1];
            NativeEnemy(100);
            var before=NativeEnemy(101);
            CombatEvents.RaiseHit(new HitEvent {target=before,owner=p[0].run.Player,killed=true,source=DamageSource.Status});
            int paid=gone.run.Currency, heldBefore=Held(gone,1);
            string hero=CharacterDef.Roster[gone.character].id;
            Seats.Find(s=>s.seat==gone.seat).online=false;   // as LanSession.Disconnected leaves it
            var after=NativeEnemy(102);
            CombatEvents.RaiseHit(new HitEvent {target=after,owner=p[0].run.Player,killed=true,source=DamageSource.Status});
            Assert(gone.run.Currency==paid && Array.TrueForAll(p,m=>m==gone || m.run.Currency==2*after.bounty) &&
                !Drops.Exists(d=>d.owner==gone.seat && d.x==after.Body.x),
                "a seat that drops mid-fight earns nothing more while the others keep being paid");
            Assert(!Request(gone.seat,Study,0,Level(gone,0)),"the host ignores growth requests from a seat that is offline");
            LanProgress.RoomCleared(); ClaimGrowth();
            Assert(LanProgress.CanAdvance,"the host can leave a cleared room with a seat offline");
            AdvanceTo(NodeKind.Normal,"the host moves on to the next room without the dropped seat");
            Host("Drop","host-drop"); p=LanProgress.Roster; gone=p[party-1];
            Assert(p.Length==party && CharacterDef.Roster[gone.character].id==hero && Held(gone,1)==heldBefore &&
                LanProgress.Campaign.step==1 && Array.TrueForAll(p,m=>m==gone || Level(m,0)==2) && Level(gone,0)==1,
                "the checkpoint keeps the absent seat's place, hero and backpack; the room it missed gave it nothing");
            AdvanceTo(NodeKind.Normal,"the rejoined seat leaves camp with the party");
        }

        // Co-op scaling (CoopScaling, 主创 2026-12-06): a party's wave fields more mobs than the one-player wave, and
        // together they pay each player what that wave paid: the same 经费 to the unit and the same worth of drops.
        static void CoopWaves()
        {
            int[] added={0,0,2,3,4}; float[] mobHp={1f,1f,1.5f,2f,2.4f}, bigHp={1f,1f,2f,3f,4f};
            // one player's waves (LevelDirector, 主创 2026-12-08: 7 and 8, six mobs beside an elite room's elites)
            int first=LevelDirector.SoloWave1, second=LevelDirector.SoloWave2;
            Assert(CoopScaling.MobsAdded(1)==0 && CoopScaling.WaveMobs(first,1)==first && CoopScaling.WaveMobs(second,1)==second &&
                CoopScaling.Health(EnemyTier.Mob,1)==1f && CoopScaling.Health(EnemyTier.Elite,1)==1f &&
                CoopScaling.Health(EnemyTier.Boss,1)==1f && CoopScaling.BossPoise(1)==1f,
                "co-op scaling: one player online plays the unscaled game");
            Assert(CoopScaling.MobsAdded(party)==added[party] &&
                CoopScaling.WaveMobs(first,party)==first+added[party] && CoopScaling.WaveMobs(second,party)==second+added[party] &&
                Mathf.Approximately(CoopScaling.Health(EnemyTier.Mob,party),mobHp[party]) &&
                Mathf.Approximately(CoopScaling.Health(EnemyTier.Elite,party),bigHp[party]) &&
                Mathf.Approximately(CoopScaling.Health(EnemyTier.Boss,party),bigHp[party]) &&
                Mathf.Approximately(CoopScaling.BossPoise(party),bigHp[party]),
                "co-op scaling: the approved row for " + party + " players (waves of " + (first+added[party]) + " and " + (second+added[party]) +
                " mobs, mob health x" + mobHp[party] + ", elite and boss health and boss poise x" + bigHp[party] + ")");
            Assert(CoopScaling.WaveMobs(6,party,0)<=CoopScaling.WaveCap && CoopScaling.WaveMobs(9,4)==CoopScaling.WaveCap &&
                CoopScaling.WaveMobs(4,party,3)==Mathf.Min(4+added[party],CoopScaling.WaveCap-3) && CoopScaling.WaveMobs(12,4)==12,
                "co-op scaling: a wave stops at " + CoopScaling.WaveCap + " enemies, elites included, and never fields fewer mobs than one player meets");

            Host("Scale","host-scale");
            AdvanceTo(NodeKind.Normal,"co-op scaling: enter the first fight");
            var p=LanProgress.Roster;
            const int bounty=14; const float worth=.1f; const int data=1;   // a chapter-one mob; machines leave 数据
            float Earned(LanProgress.Member m) => Drops.FindAll(d=>d.owner==m.seat && d.resource==data).Count + Held(m,data) + m.growth.meters[data];
            int ordinal=200;
            // a normal room's two waves, then the mobs beside the elites of an elite room's second wave: one elite in the
            // first playthrough, two in the second (CycleBalance.Elites, 0.2.0 M5), where four players fill all twelve
            // spots (CoopScaling.WaveCap 12 since 主创 2026-12-08: a party gets every mob it adds, so no wave is capped)
            // Each wave's mobs pay what fewer mobs pay (LevelDirector.PaidWave1: seven pay what five did), with a party too.
            int elites1=CycleBalance.ElitesOf(1), elites2=CycleBalance.ElitesOf(2);
            foreach (var (solo,pays,others) in new[]{(first,Mathf.Min(first,LevelDirector.PaidWave1),0),
                (second,Mathf.Min(second,LevelDirector.PaidWave2),0),
                (LevelDirector.EliteRoomSoloMobs(elites1),LevelDirector.EliteRoomPaidMobs(elites1),elites1),
                (LevelDirector.EliteRoomSoloMobs(elites2),LevelDirector.EliteRoomPaidMobs(elites2),elites2)})
            {
                int count=CoopScaling.WaveMobs(solo,party,others), sum=0;
                var paid=Array.ConvertAll(p,m=>m.run.Currency);
                var earned=Array.ConvertAll(p,Earned);
                for (int i=0;i<count;i++)
                {
                    var mob=NativeEnemy(ordinal++); mob.bounty=bounty; mob.studyWorth=worth;
                    CoopScaling.Share(mob,pays,count,i);
                    sum+=mob.bounty;
                    var hit=new HitEvent {target=mob,owner=p[i%party].run.Player,killed=true,source=DamageSource.Status};
                    CombatEvents.RaiseHit(hit); CombatEvents.RaiseHit(hit);
                }
                Assert(count==solo+added[party] && others+count<=CoopScaling.WaveCap && sum==pays*bounty,
                    "co-op scaling: " + count + " mobs in place of " + solo + (others>0 ? " beside " + others + " elite(s)" : "") +
                    " carry the " + pays*bounty + " 经费 of " + pays + " mobs between them");
                for (int k=0;k<p.Length;k++)
                    Assert(p[k].run.Currency==paid[k]+pays*bounty && Mathf.Abs(Earned(p[k])-earned[k]-pays*worth)<1e-3f,
                        "co-op scaling: seat " + p[k].seat + " earns the one-player wave's " + pays*bounty + " 经费 and " + (pays*worth).ToString("0.0") +
                        " of a drop from " + count + " mobs");
            }
            var lone=NativeEnemy(ordinal++); lone.bounty=bounty; lone.studyWorth=worth;
            CoopScaling.Share(lone,5,5,2);
            Assert(lone.bounty==bounty && lone.studyWorth==worth,"co-op scaling: a wave no bigger than the one-player wave pays in full");
        }

        /// `-lanSeats 3` runs one party size; without it every size from two to four seats runs in turn.
        public static void Run()
        {
            if (!Application.isBatchMode || EditorApplication.isPlaying)
                throw new InvalidOperationException("Run this check in a separate batch editor.");
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args,"-lanSeats");
            int[] sizes = at >= 0 && at + 1 < args.Length ? new[]{int.Parse(args[at+1])} : new[]{2,3,4};
            string fixtures = "";
            // what guests draw: every picture the host sends by name is found by that name (seconds, no scene)
            Debug.Log("[LAN progress test] PASS " + LanVisualRegression.Check());
            foreach (int size in sizes)
            {
                if (size < 2 || size > 4) throw new ArgumentException("-lanSeats takes 2, 3 or 4");
                party = size;
                Debug.Log("[LAN progress test] ==== " + size + " seats ====");
                RunParty();
                fixtures += " " + size + ":" + root;
            }
            Debug.Log("[LAN progress test] STATUS OK; seats " + string.Join(",",sizes) + "; fixtures" + fixtures);
        }
        static void RunParty()
        {
            root=Path.Combine(Path.GetTempPath(),"scholay-lan-regression-"+Guid.NewGuid().ToString("N"));
            string existingData=(string)typeof(LanProgress).GetField("dataPath",Hidden).GetValue(null);
            bool existingInGame=LanSession.InGame;
            try
            {
                Directory.CreateDirectory(root);
                for (int seat=party-1;seat>=1;seat--)
                {
                    Session(false,seat,seat==1 ? "receipt-guest" : "receipt-guest-"+seat);
                    guestIds[seat]=LanSession.LocalPlayerId;
                }
                guestId=guestIds[1];
                Directory.CreateDirectory(Path.Combine(root,"host-A"));
                File.WriteAllText(Path.Combine(root,"host-A","campaign.json"),"{\"chapter\":6}");
                Host("A","host-A");
                LanProgress.Campaign.chapter=1;
                Assert(LanProgress.LockRoster(),"write room-entry checkpoint");
                var p=LanProgress.Roster;
                var heroes=new HashSet<int>(Array.ConvertAll(p,m=>m.character));
                Assert(p.Length==party && heroes.Count==party && Array.TrueForAll(p,m=>m.run!=null && m.growth!=null),
                    party + " seats lock with " + party + " different heroes, each with its own inventory and growth");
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
                Assert(Drops.Count==3*party && Array.TrueForAll(p,m=>Drops.FindAll(d=>d.owner==m.seat).Count==3) &&
                    Drops.TrueForAll(d=>d.resource==1 && d.x==13),
                    "seven machine kills at .5 each leave three 数据 per player where they fell, each pile owned by one seat");
                for (int seat=1;seat<party;seat++) p[seat].run.Player.Body.x=13;   // only the guests walk over
                TickPickups();
                Assert(Array.TrueForAll(p,m=>m.seat==0 || Held(m,1)==3) && Held(p[0],1)==0 && Drops.Count==3 && Drops.TrueForAll(d=>d.owner==0),
                    "a player picks up only their own drops");
                p[0].run.Player.Body.x=13;
                TickPickups();
                Assert(Array.TrueForAll(p,m=>m.run.Currency==84 && m.run.ReagentTotal==0) && Held(p[0],1)==3 && Drops.Count==0,
                       "seven native kills pay each player exactly once, including status and summon kills; enemies drop no items");
                p[0].run.Player.Body.x=2;
                for (int seat=2;seat<party;seat++) p[seat].run.Player.Body.x=4+seat;   // later guests step aside
                Assert(Request(1,Drop,1,3) && Held(p[1],1)==2 && Drops.Count==1 && Drops[0].owner==-1,"the guest drops one 数据 for anyone");
                TickPickups();
                Assert(Drops.Count==1,"the dropper does not take it straight back");
                p[1].run.Player.Body.x=5; TickPickups();
                p[0].run.Player.Body.x=13; TickPickups();
                Assert(Drops.Count==0 && Held(p[0],1)==4,"a teammate picks up the dropped 数据");
                Assert(!Request(0,Buy,1,4) && p[0].run.Currency==84,"no trade without a merchant in reach");
                p[0].run.Player.Body.x=2; p[1].run.Player.Body.x=3;
                Assert(LanProgress.TeamWipe(),"commit team wipe");
                Assert(LanProgress.Campaign.CurrentNode().kind==NodeKind.Hub && LanProgress.Campaign.step==0,
                    "team wipe routes directly to camp and retains the combat room");
                Host("A","host-A"); p=LanProgress.Roster;
                Assert(Array.TrueForAll(p,m=>m.run.Currency==0 && Held(m,1)==(m.seat==0 ? 4 : m.seat==1 ? 2 : 3)) && p[0].run.Dropped==null,
                    "a full wipe clears everyone's 经费 and keeps the resources; nothing waits on the floor");
                AdvanceTo(NodeKind.Normal,"leaving camp after defeat resumes the same room");
                LanProgress.RoomCleared(); ClaimGrowth();
                AdvanceTo(NodeKind.Normal,"the first fight advances to school practice");
                Host("A","host-A"); p=LanProgress.Roster;
                Assert(LanProgress.Campaign.step==1 && LanProgress.Campaign.CurrentNode().kind==NodeKind.Hub &&
                    Array.TrueForAll(p,m=>Level(m,0)==2),"post-commit restart keeps the practice checkpoint and each seat's levels");
                AdvanceTo(NodeKind.Normal,"departing camp resumes the second fight");
                Assert(LanProgress.Campaign.CurrentNode().room=="c1field" && LanProgress.Campaign.schoolPath==CampaignState.SchoolPath.Undecided,
                    "school practice has not drawn its next room");
                LanProgress.RoomCleared(); ClaimGrowth();
                DrawSchoolRoom(0,NodeKind.Elite);
                Host("A","host-A"); p=LanProgress.Roster;
                Assert(LanProgress.Campaign.step==2 && LanProgress.Campaign.schoolPath==CampaignState.SchoolPath.Elite,
                    "the committed elite draw survives a host restart");
                AdvanceTo(NodeKind.Elite,"leaving camp after restart resumes the drawn elite room");
                LanProgress.RoomCleared();
                Assert(Drops.FindAll(d=>d.resource==0).Count==party,"an elite clear leaves each player a 文献");
                ClaimGrowth();
                p=LanProgress.Roster; p[0].run.AddCurrency(25);
                Merchant(p[0].run.Player.Body.x+.5f);
                int texts=Held(p[0],0);
                Assert(Request(0,Buy,0,texts) && Held(p[0],0)==texts+1 && p[0].run.Currency==5,"buy one 文献 from the merchant for 20 经费");
                Assert(!Request(0,Buy,0,texts+1),"cannot buy with 5 经费");
                Assert(Request(0,Sell,0,texts+1) && Held(p[0],0)==texts && p[0].run.Currency==15,"sell it back for 10 经费");
                Assert(LanProgress.SkillPoints==1,"the elite gives a durable +1 receipt");
                Host("A","host-A"); p=LanProgress.Roster;
                Assert(LanProgress.Campaign.CurrentNode().kind==NodeKind.Hub && LanProgress.CanAdvance &&
                    p[0].run.Treasures.Count==0 && p[1].run.Treasures.Count==0,
                    "an elite clear hands out no treasure, and camp is open after restart");
                AdvanceTo(NodeKind.Elite,"departing camp resumes the cleared elite");
                LanProgress.RoomCleared();
                Assert(LanProgress.CanAdvance && LanProgress.SkillPoints==1,"clearing the resumed elite cannot duplicate the receipt");
                string elite=LanProgress.MakeSnapshot();
                AdvanceTo(NodeKind.Boss,"the drawn elite rejoins the chapter boss");
                LanProgress.Leave(); Session(false,1,"receipt-guest"); LanProgress.ApplySnapshot(elite); LanProgress.ApplySnapshot(elite);
                Assert(LanProgress.SkillPoints==1,"repeated delivery gives one permanent skill point");
                // A pre-migration checkpoint already on the elite uses the old linear route and the same reward identity.
                Host("B","host-B"); LanProgress.Campaign.chapter=1; LanProgress.Campaign.step=1;
                Assert(LanProgress.Campaign.CurrentNode().kind==NodeKind.Elite,"legacy checkpoint resumes at the elite");
                LanProgress.RoomCleared(); ClaimGrowth();
                Seats[1].online=false;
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
                Host("Lab","host-lab");
                AdvanceTo(NodeKind.Normal,"the laboratory run enters the first school fight");
                LanProgress.RoomCleared(); ClaimGrowth();
                AdvanceTo(NodeKind.Normal,"the laboratory run reaches school practice");
                LanProgress.RoomCleared(); ClaimGrowth();
                DrawSchoolRoom(2,NodeKind.Fun);
                Host("Lab","host-lab");
                Assert(LanProgress.Campaign.step==2 && LanProgress.Campaign.schoolPath==CampaignState.SchoolPath.Laboratory,
                    "the committed laboratory draw survives a host restart");
                AdvanceTo(NodeKind.Fun,"departing camp resumes the drawn laboratory");
                LanProgress.RoomCleared();
                Assert(LanProgress.CanAdvance && LanProgress.SkillPoints==0,"the laboratory grants no skill award");
                AdvanceTo(NodeKind.Boss,"the laboratory rejoins the chapter boss");
                DropOutMidRoom();
                CoopWaves();
                Debug.Log("[LAN progress test] PASS " + party + " seats; fixture " + root);
            }
            finally
            {
                LanProgress.Leave();
                foreach (var go in created) if (go) UnityEngine.Object.DestroyImmediate(go);
                created.Clear(); Seats.Clear();
                typeof(LanSession).GetProperty("InGame").GetSetMethod(true).Invoke(null,new object[]{existingInGame});
                typeof(LanProgress).GetField("dataPath",Hidden).SetValue(null,existingData);
            }
        }
    }
}
