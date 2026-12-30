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
            player.Heal();   // a real hero starts each room full (Init); the HP the room carries in is applied by Bind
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

        // ---- the maze (§九 阶段 2 「联机进迷宫」): co-op walks the same maze as single-player, door by door
        const uint Seed = 20261217;   // a fixed run seed, so every pass walks the same chapter-one maze
        static CampaignState Maze => LanProgress.Campaign;
        /// The party is in a room of the maze: down from camp into the entry, or, with a run under way, in the room a reopened
        /// save goes on from (续玩, 主创 12-20: no camp in between).
        static void Depart(string label)
        {
            Assert((Maze.HasRun || LanProgress.Advance()) && Maze.UsesMaze && !Maze.restingAtCamp && Maze.CurrentNode().kind != NodeKind.Hub, label);
            Actors();
        }
        /// Put the host's run at a chapter's entry (a fixture checkpoint), reopen it and come down into the entry.
        /// The challenge-room passes use chapter 2: before #93 it was the only chapter whose challenge rooms the deal put on
        /// cells the entry reaches.
        /// A fixture changed the voyage by hand: what it has now is what a reopened save comes back to.
        static void NoRoomStart() => typeof(LanProgress).GetField("roomStart",Hidden).SetValue(null,null);
        static void Checkpoint(string slot,string hostId,int chapter,uint seed)
        {
            Maze.chapter=chapter; Maze.mazeSeed=seed; Maze.mazeCell=""; Maze.mazeCleared.Clear(); Maze.mazeEnteredBy=-1;
            Maze.mazeInterlude=false; Maze.restingAtCamp=false; Maze.step=0; Maze.bossPick="";
            NoRoomStart();
            Assert(LanProgress.LockRoster(),"write a chapter " + chapter + " checkpoint");
            Host(slot,hostId);
            Depart("come down into chapter " + chapter + "'s entry room");
            Assert(Maze.chapter==chapter && Maze.MazeCell==Maze.MazeEntry,"the party is at chapter " + chapter + "'s entry");
        }

        /// The party's door vote passed: through that door of the cleared room into the neighbour.
        static void MoveThrough(CampaignState.MazeSide side,string label)
        {
            string from=Maze.MazeCell;
            Assert(LanProgress.MazeMove(side) && Maze.MazeCell!=from && Maze.MazeIsCleared(from) &&
                Maze.mazeEnteredBy==(int)CampaignState.Opposite(side),label);
            Actors();
        }
        /// Ordinary rooms only on the way, so no challenge or boss reward is collected in passing.
        static bool Passable(string code) => code!="挑" && code!="王";
        /// The doors from here to the nearest room with this desk code (入 固 王 挑 趣 商 宝 剧 战).
        static List<CampaignState.MazeSide> Way(string code)
        {
            string start=Maze.MazeCell;
            var prev=new Dictionary<string,(string from,CampaignState.MazeSide side)> {[start]=(null,default)};
            var queue=new Queue<string>(); queue.Enqueue(start);
            while (queue.Count>0)
            {
                string cell=queue.Dequeue();
                if (cell!=start && Maze.MazeCode(cell)==code)
                {
                    var way=new List<CampaignState.MazeSide>();
                    for (string k=cell; prev[k].from!=null; k=prev[k].from) way.Insert(0,prev[k].side);
                    return way;
                }
                if (cell!=start && !Passable(Maze.MazeCode(cell))) continue;
                foreach (var d in Maze.MazeDoors(cell))
                    if (!prev.ContainsKey(d.to)) { prev[d.to]=(cell,d.side); queue.Enqueue(d.to); }
            }
            return null;
        }
        /// Clear each room on the way and walk on, to the nearest room with this code.
        static void WalkTo(string code,NodeKind kind,string label)
        {
            var way=Way(code);
            Assert(way!=null && way.Count>0,label+": the maze has a way to a "+code+" room (from "+Maze.MazeCell+" in "+Rooms()+")");
            foreach (var side in way) { LanProgress.RoomCleared(); Assert(LanProgress.MazeMove(side),label+": through the door "+side); Actors(); }
            Assert(Maze.MazeCode(Maze.MazeCell)==code && Maze.CurrentNode().kind==kind,label);
        }
        /// A door of this room into an ordinary room.
        static CampaignState.MazeSide OrdinaryDoor()
        {
            foreach (var d in Maze.MazeDoors(Maze.MazeCell)) if (Passable(Maze.MazeCode(d.to))) return d.side;
            throw new Exception("no ordinary room next to " + Maze.MazeCell);
        }
        /// Every room of the chapter's maze with its code, as this machine deals it.
        static string Rooms()
        {
            var seen=new SortedSet<string>(StringComparer.Ordinal); var queue=new Queue<string>();
            queue.Enqueue(Maze.MazeEntry); seen.Add(Maze.MazeEntry);
            while (queue.Count>0) foreach (var d in Maze.MazeDoors(queue.Dequeue())) if (seen.Add(d.to)) queue.Enqueue(d.to);
            var rooms=new List<string>(); foreach (var c in seen) rooms.Add(c+Maze.MazeCode(c));
            return string.Join(" ",rooms);
        }

        /// The door vote (MazeVote): 5 s alone, 4.5 s for two, then 1.5 s less for each more voter, never under 2; each door reads on its own,
        /// so at 2:2 the first to finish wins; stepping out cancels.
        static void Votes()
        {
            Assert(MazeVote.Seconds(1)==5f && MazeVote.Seconds(2)==4.5f && MazeVote.Seconds(3)==3f && MazeVote.Seconds(4)==2f &&
                float.IsPositiveInfinity(MazeVote.Seconds(0)),"door vote: 5 s alone, 4.5 s for two, 3 s for three, 2 s for four");
            const float dt=.05f;
            int Frames(MazeVote v,Func<int,int[]> voters)
            {
                for (int f=1;f<=400;f++) if (v.Tick(voters(f),dt)>=0) return f;
                return -1;
            }
            var vote=new MazeVote();
            int frames=Frames(vote,f=>{ var c=new int[4]; c[1]=2; if (f>10) c[3]=2; return c; });
            int right=vote.SlotOf("1"), left=vote.SlotOf("3");
            Assert(right>=0 && left>=0 && vote.Progress[right]>=1f && Mathf.Abs(frames*dt-4.5f)<dt*1.5f && vote.Progress[left]<1f,
                "door vote 2:2: two on the right from the start, two on the left half a second later: the right reads 4.5 s and wins");
            vote.Clear();
            for (int f=0;f<60;f++) vote.Tick(new[]{0,1,0,0},dt);   // three of the five seconds
            vote.Tick(new int[4],dt);
            Assert(!vote.Any && vote.SlotOf("1")<0,"door vote: stepping out of the door cancels its reading");
            frames=Frames(vote,f=>new[]{0,1,0,0});
            Assert(Mathf.Abs(frames*dt-5f)<dt*1.5f,"door vote: stepping back in reads the whole 5 s again");
            vote.Clear();
            frames=Frames(vote,f=>new[]{0,f<=40 ? 1 : 3,0,0});   // 2 s alone (two fifths), then 3 s for three: 1.8 more seconds
            Assert(Mathf.Abs(frames*dt-3.8f)<dt*1.5f,"door vote: a door that gains voters keeps what it has read and goes on faster");
            // split up: two voters for one room through doors of two different rooms read as two; the first one's door is taken
            vote.Clear();
            var split=new List<MazeVote.Ballot>{ new("2,2",(int)CampaignState.MazeSide.Down,"1,2"), new("2,2",(int)CampaignState.MazeSide.Left,"2,3") };
            int at=-1, step=0;
            for (; step<400 && at<0; step++) at=vote.Tick(split,dt);
            Assert(at>=0 && vote.Target[at]=="2,2" && vote.Voters[at]==2 && vote.From[at]=="1,2" && vote.Side[at]==(int)CampaignState.MazeSide.Down &&
                Mathf.Abs(step*dt-4.5f)<dt*1.5f,
                "door vote across rooms: two players at doors of different rooms into the same room count together (4.5 s), by the first one's door");
        }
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
        /// 学招改占用 (清单第 24 条): in a maze run a seat learns from its gear, and nothing drops or trades 文献 / 数据 / 样本.
        static bool Occupies => (bool)typeof(LanProgress).GetProperty("Occupies",Hidden).GetValue(null);
        /// The host lends the seat what its next core level needs: attributes on its bag in a maze run, resources otherwise.
        static bool TopUp(int seat) => (bool)typeof(LanProgress).GetMethod("TestTopUpCore",Hidden).Invoke(null,new object[]{seat});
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
                Assert(TopUp(member.seat),"seat " + member.seat + " is lent what its next core level needs" + (Occupies ? " (attributes)" : ""));
                int level = Level(member,0);
                Assert(Request(member.seat,Study,0,level) && Level(member,0)==level+1,"seat " + member.seat + " studies its core" +
                    (Occupies ? " from its gear's attributes" : " from the backpack"));
                if (Occupies) Assert(member.growth.order.Count == member.growth.levels[MainRoute(member) * 4] - 1,
                    "seat " + member.seat + " keeps its learning order (" + member.growth.order.Count + " levels)");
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
            string left=Maze.MazeCell;
            MoveThrough(OrdinaryDoor(),"the host moves on to the next room without the dropped seat");
            string reached=Maze.MazeCell;
            Host("Drop","host-drop"); p=LanProgress.Roster; gone=p[party-1];
            Assert(p.Length==party && CharacterDef.Roster[gone.character].id==hero && Held(gone,1)==heldBefore &&
                Maze.MazeCell==reached && Maze.MazeIsCleared(left) && Array.TrueForAll(p,m=>m==gone || Level(m,0)==2) && Level(gone,0)==1,
                "the checkpoint keeps the absent seat's place, hero and backpack; the room it missed gave it nothing");
            Depart("the rejoined seat goes on with the party");
            Assert(Maze.MazeCell==reached,"the party goes on in the room it had reached");
        }

        /// 中途退出和续玩 (主创 12-20): a guest leaves by its own choice in the middle of a room, the host closes the room and
        /// opens the save again (as it is, and as a save from before the room's start was kept), then 重新开始.
        static void LeaveAndResume()
        {
            const string slot="Leave", host="host-leave";
            Host(slot,host);
            Maze.mazeSeed=Seed;
            Depart("leave: into chapter 1");
            LanProgress.RoomCleared(); LanProgress.RoomCleared();
            MoveThrough(OrdinaryDoor(),"leave: on to a room");
            string room=Maze.MazeCell; int gone=party-1;
            foreach (var m in LanProgress.Roster) m.run.AddCurrency(40);
            NoRoomStart();
            typeof(LanProgress).GetField("roomStart",Hidden).SetValue(null,typeof(LanProgress).GetMethod("TakeRoomStart",Hidden).Invoke(null,null));
            foreach (var m in LanProgress.Roster) m.run.AddCurrency(7);   // picked up in the room
            string id=LanProgress.Roster[gone].playerId;
            Assert(!LanProgress.HasLeft(id),"leave: nobody has left yet");
            LanProgress.Roster[gone].receipts.Add("1/9/1/elite");
            Seats[gone].online=false; LanProgress.SeatLeft(gone);
            var p=LanProgress.Roster;
            Assert(LanProgress.HasLeft(id) && LanProgress.HasLeft(gone) && p[gone].currency==0 && p[gone].gear.pack.Count==0 && p[gone].gear.worn.Count==0 &&
                p[gone].receipts.Contains("1/9/1/elite") && p[0].run.Currency==47,
                "a guest that leaves loses its run (经费, gear) and keeps its receipts; the others lose nothing");
            Assert(LanProgress.UnfinishedRun(slot)!=null,"the save has an unfinished run: "+LanProgress.UnfinishedRun(slot));
            Host(slot,host); p=LanProgress.Roster;
            Assert(Maze.MazeCell==room && Maze.CurrentNode().kind!=NodeKind.Hub && !Maze.roomWon && p[0].run.Currency==40,
                "the host opens the save again: the room's start, with what the party carried in");
            Assert(LanProgress.HasLeft(id) && p[gone].currency==0 && p[gone].receipts.Contains("1/9/1/elite"),
                "whoever left before has still left, with its receipts kept");
            string file=Path.Combine(root,host,"coop",slot+".json"), saved=File.ReadAllText(file);
            LanProgress.Leave();
            // a save from before: no room start in the file, and its room's prizes already paid
            saved=System.Text.RegularExpressions.Regex.Replace(saved,"\"roomStart\":\\s*\"(\\\\.|[^\"\\\\])*\"","\"was\":\"\"");
            saved=System.Text.RegularExpressions.Regex.Replace(saved,"\"rewardFinalized\":\\s*false","\"rewardFinalized\":true");
            File.WriteAllText(file,saved);
            Host(slot,host);
            Assert(Maze.MazeCell==room && Maze.roomWon && LanProgress.CanAdvance,"an older save of a cleared room opens there with the room won and nothing paid twice");
            LanProgress.Leave();
            typeof(LanSession).GetProperty("Active").GetSetMethod(true).Invoke(null,new object[]{false});
            Assert(LanProgress.GiveUpRun(slot) && LanProgress.UnfinishedRun(slot)==null,"重新开始: the run in the save is over");
            Host(slot,host); p=LanProgress.Roster;
            Assert(Maze.CurrentNode().kind==NodeKind.Hub && Maze.chapter==0 && Maze.nextChapter==1 && Array.TrueForAll(p,m=>m.run.Currency==0 && !m.left) &&
                p[gone].receipts.Contains("1/9/1/elite") && !LanProgress.HasLeft(id),
                "重新开始: camp, chapter 1 next, nobody carries anything, receipts kept, and whoever left may join again");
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
                    Assert(p[k].run.Currency==paid[k]+pays*bounty && Mathf.Abs(Earned(p[k])-earned[k]-(Occupies ? 0f : pays*worth))<1e-3f,
                        "co-op scaling: seat " + p[k].seat + " earns the one-player wave's " + pays*bounty + " 经费 and " + (pays*worth).ToString("0.0") +
                        " of a drop from " + count + " mobs" + (Occupies ? " (a maze run: no drops)" : ""));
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
                Votes();
                Host("A","host-A");
                Maze.chapter=1; Maze.mazeSeed=Seed;
                Assert(LanProgress.LockRoster(),"write room-entry checkpoint");
                var p=LanProgress.Roster;
                var heroes=new HashSet<int>(Array.ConvertAll(p,m=>m.character));
                Assert(p.Length==party && heroes.Count==party && Array.TrueForAll(p,m=>m.run!=null && m.growth!=null),
                    party + " seats lock with " + party + " different heroes, each with its own inventory and growth");
                p[0].run.AddCurrency(99);
                File.WriteAllText(Path.Combine(root,"host-A","coop","A.json.tmp"),"interrupted next checkpoint");
                Host("A","host-A");
                p=LanProgress.Roster;
                Assert(p[0].run.Currency==0 && Maze.chapter==1 && Maze.CurrentNode().kind==NodeKind.Normal,
                    "interrupted write restores committed inventory and opens in the room the run stands in");
                Depart("the saved first room");
                Assert(Maze.MazeCell==Maze.MazeEntry && Maze.CurrentNode().kind==NodeKind.Normal && Maze.mazeSeed==Seed,
                    "co-op walks the maze: the party comes down into chapter one's entry room, the run's seed kept");
                for(int i=0;i<7;i++)
                {
                    var enemy=NativeEnemy(i);
                    var hit = new HitEvent {target=enemy,owner=p[0].run.Player,killed=true,source=i%2==0 ? DamageSource.Status : DamageSource.Summon};
                    CombatEvents.RaiseHit(hit); CombatEvents.RaiseHit(hit);
                }
                // 学招改占用 (清单第 24 条): a maze run learns from the gear, so kills leave no 数据 and nothing fills the meters
                Assert(Occupies && Drops.Count==0 && Array.TrueForAll(p,m=>m.growth.meters[1]==0f),
                    "seven machine kills in a maze run leave no 数据 on the floor and fill no meter");
                Assert(Array.TrueForAll(p,m=>m.run.Currency==84 && m.run.ReagentTotal==0),
                       "seven native kills pay each player exactly once, including status and summon kills; enemies drop no items");
                Give(p[1],1,3);   // resources an older save still carries
                Assert(!Request(1,Drop,1,3) && Held(p[1],1)==3 && Drops.Count==0,"a maze run drops no 数据 from the backpack");
                Assert(!Request(0,Buy,1,0) && p[0].run.Currency==84,"no trade without a merchant in reach");
                p[0].run.Player.Body.x=2; p[1].run.Player.Body.x=3;
                Assert(LanProgress.TeamWipe(),"commit team wipe");
                Assert(Maze.CurrentNode().kind==NodeKind.Hub && Maze.chapter==0 && Maze.nextChapter==1 && !Maze.restingAtCamp &&
                    Maze.mazeSeed==0 && Maze.mazeCleared.Count==0,
                    "a team wipe ends the run: the claw takes the party to camp, and the next departure starts chapter 1 with a new maze");
                Host("A","host-A"); p=LanProgress.Roster;
                Assert(Array.TrueForAll(p,m=>m.run.Currency==0 && Held(m,1)==(m.seat==1 ? 3 : 0)) && p[0].run.Dropped==null,
                    "a full wipe clears everyone's 经费 and keeps the resources; nothing waits on the floor");
                Maze.mazeSeed=Seed;   // the new run's seed, fixed for the test
                Depart("leaving camp after defeat starts chapter 1 again");
                Assert(Maze.chapter==1 && Maze.MazeCell==Maze.MazeEntry && Maze.mazeSeed==Seed,"the new run comes down into chapter 1's entry room");
                LanProgress.RoomCleared(); ClaimGrowth();
                string entry=Maze.MazeCell;
                MoveThrough(OrdinaryDoor(),"the vote's door takes the whole party into the neighbouring room");
                string second=Maze.MazeCell;
                Host("A","host-A"); p=LanProgress.Roster;
                Assert(Maze.MazeCell==second && Maze.MazeIsCleared(entry) && Maze.CurrentNode().kind!=NodeKind.Hub &&
                    Array.TrueForAll(p,m=>Level(m,0)==2),"post-commit restart keeps the maze room, the cleared rooms and each seat's levels");
                Depart("a reopened save goes on in the same maze room");
                Assert(Maze.MazeCell==second,"the party comes back down into the room it had reached");
                // room-graph sync: no maze message, the seed travels in the voyage and each machine deals the same rooms
                string hostRooms=Rooms(), synced=LanProgress.MakeSnapshot();
                LanProgress.Leave(); Session(false,1,"receipt-guest"); LanProgress.ApplySnapshot(synced);
                Assert(Maze.UsesMaze && Maze.MazeCell==second && Rooms()==hostRooms && Maze.MazeIsCleared(entry),
                    "a guest deals the host's maze from the voyage's seed: the same rooms, the same room, the same cleared rooms");
                // 分头行动: after the move the party room (second) is open and so is the entry behind it; the rooms beyond are not
                Assert(Maze.MazeCanWalkInto(second) && Maze.MazeCanWalkInto(entry) &&
                    Maze.MazeDoors(second).TrueForAll(d=>Maze.MazeCanWalkInto(d.to)==Maze.MazeIsCleared(d.to)),
                    "split up: a player may walk alone into the party's room and rooms already cleared, not into any other");
                // 示波器投票 (主创 「不在这间房的人用示波器投」): the scope offers every unopened room behind a door of the party's
                // room or of a cleared room, and nothing else; the vote goes through the voter's own room's door when it has one
                var offered=Maze.MazeVoteTargets();
                bool Behind(string room,string t) => Maze.MazeDoors(room).Exists(d=>d.to==t);
                Assert(offered.Count>0 && offered.TrueForAll(t=>!Maze.MazeCanWalkInto(t) && (Behind(second,t) || Behind(entry,t))) &&
                    Maze.MazeDoors(second).TrueForAll(d=>Maze.MazeCanWalkInto(d.to) || offered.Contains(d.to)) &&
                    Maze.MazeDoors(entry).TrueForAll(d=>Maze.MazeCanWalkInto(d.to) || offered.Contains(d.to)),
                    "scope vote: the rooms on offer are the unopened rooms behind the party room's and the cleared rooms' doors ("+string.Join(" ",offered)+")");
                foreach (var t in offered)
                {
                    Assert(Maze.MazeVoteDoor(t,entry,out var side,out var through) &&
                        (Behind(entry,t) ? through==entry && Maze.MazeDoors(entry).Find(d=>d.to==t).side==side
                                         : through==null && Maze.MazeDoors(second).Find(d=>d.to==t).side==side),
                        "scope vote for "+t+" from the entry: by the entry's own door if it has one, else by the party room's");
                    Assert(Maze.MazeVoteDoor(t,null,out var side0,out var through0) &&
                        (Behind(second,t) ? through0==null && Maze.MazeDoors(second).Find(d=>d.to==t).side==side0 : through0==entry),
                        "scope vote for "+t+" from no room in particular: by the party room's door first");
                }
                Assert(!Maze.MazeVoteDoor(second,entry,out _,out _) && !Maze.MazeVoteDoor(entry,second,out _,out _) &&
                    !Maze.MazeVoteDoor("",entry,out _,out _),"scope vote: an open room is walked into, not voted for");
                {   // a door voter in the party room and a scope voter for the same room count together, by the first one's door
                    var t=offered.Find(x=>Behind(second,x));
                    if (t!=null && Maze.MazeVoteDoor(t,entry,out var side,out var through))
                    {
                        var mixed=new MazeVote();
                        var door=Maze.MazeDoors(second).Find(d=>d.to==t);
                        var ballots=new List<MazeVote.Ballot>{ new(t,(int)door.side,null), new(t,(int)side,through) };
                        int won=-1, frames=0;
                        for (; frames<400 && won<0; frames++) won=mixed.Tick(ballots,.05f);
                        Assert(won>=0 && mixed.Voters[won]==2 && mixed.From[won]==null && mixed.Side[won]==(int)door.side &&
                            Mathf.Abs(frames*.05f-4.5f)<.08f,
                            "scope vote: a door voter and a scope voter for the same room read as two (4.5 s), by the door voter's door");
                    }
                }
                Host("A","host-A"); p=LanProgress.Roster;
                Depart("the host's party is back in its room");
                // a voter who walked back into the entry votes for one of its other doors: the party goes there by that door
                LanProgress.RoomCleared();
                var beyond=Maze.MazeDoors(entry).Find(d=>d.to!=second && !Maze.MazeCanWalkInto(d.to) && Passable(Maze.MazeCode(d.to)));
                var hurt=LanProgress.Roster[0].run.Player; hurt.CarryHealth(hurt.maxHp/3); int carried=hurt.Hp;
                if (beyond.to!=null)
                {
                    Assert(Maze.MazeVoteDoor(beyond.to,entry,out var scopeSide,out var scopeThrough) && scopeSide==beyond.side &&
                        scopeThrough==entry,"split up: a scope vote from the entry for the room behind its door takes that door");
                    Assert(LanProgress.MazeMove(beyond.side,entry) && Maze.MazeCell==beyond.to && Maze.MazeIsCleared(second) &&
                        Maze.mazeEnteredBy==(int)CampaignState.Opposite(beyond.side),
                        "split up: a vote cast from another cleared room moves the whole party there, by that room's door, the party room left cleared");
                    Actors();
                    var next=LanProgress.Roster[0].run.Player;
                    Assert(next!=hurt && next.Hp==carried && LanProgress.Roster[1].run.Player.Hp==LanProgress.Roster[1].run.Player.maxHp,
                        "HP carries from maze room to maze room, each player's own (the hurt host keeps a third, the guest stays full)");
                }
                else Debug.Log("[LAN progress test] note: the entry has no other unopened ordinary door for this seed");
                Host("A","host-A"); p=LanProgress.Roster;
                Depart("a reopened save");
                Assert(beyond.to==null || LanProgress.Roster[0].run.Player.Hp==carried,"a reopened save keeps each player's HP as it was at the room's door");
                LeaveAndResume();
                Host("A","host-A"); p=LanProgress.Roster;
                Checkpoint("A","host-A",2,Seed);
                LanProgress.RoomCleared(); ClaimGrowth();
                WalkTo("挑",NodeKind.Elite,"the party walks the maze to a challenge room");
                LanProgress.RoomCleared();
                Assert(Occupies && Drops.Count==0,"a maze run's elite clear leaves no 文献: the seats learn from their gear");
                ClaimGrowth();
                p=LanProgress.Roster; p[0].run.AddCurrency(25);
                Merchant(p[0].run.Player.Body.x+.5f);
                int texts=Held(p[0],0);
                Give(p[0],0,1); texts=Held(p[0],0);
                Assert(!Request(0,Buy,0,texts) && !Request(0,Sell,0,texts) && !Request(0,Drop,0,texts) && Held(p[0],0)==texts &&
                    p[0].run.Currency==25,"a maze run trades no 文献 with the merchant and drops none from the backpack");
                Assert(LanProgress.SkillPoints==1,"the elite gives a durable +1 receipt");
                Host("A","host-A"); p=LanProgress.Roster;
                Assert(Maze.CurrentNode().kind==NodeKind.Elite && Maze.roomWon && p[0].run.Currency==0 &&
                    p[0].run.Treasures.Count==0 && p[1].run.Treasures.Count==0,
                    "an elite clear hands out no treasure; reopened, the room is won and its prizes are due again, what was picked up after is gone");
                Depart("a reopened save resumes the cleared elite");
                Assert(Maze.CurrentNode().kind==NodeKind.Elite,"the party is back in the challenge room");
                LanProgress.RoomCleared();
                Assert(LanProgress.CanAdvance && LanProgress.SkillPoints==1,"clearing the resumed elite cannot duplicate the receipt");
                string elite=LanProgress.MakeSnapshot();
                WalkTo("王",NodeKind.Boss,"the way out of the challenge room leads on to the chapter boss");
                LanProgress.Leave(); Session(false,1,"receipt-guest"); LanProgress.ApplySnapshot(elite); LanProgress.ApplySnapshot(elite);
                Assert(LanProgress.SkillPoints==1,"repeated delivery gives one permanent skill point");
                // Another host's run of the same chapter: its challenge room has the same reward identity.
                Host("B","host-B");
                Checkpoint("B","host-B",2,Seed+1);
                WalkTo("挑",NodeKind.Elite,"another host's party reaches a challenge room");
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
                Depart("go on with an offline peer");
                Assert(Maze.CurrentNode().kind==NodeKind.Elite,"an offline peer's party resumes the challenge room");
                WalkTo("王",NodeKind.Boss,"walk on to the chapter boss with an offline peer");
                LanProgress.RoomCleared();
                Assert(LanProgress.SkillPoints==3 && LanProgress.Roster[1].receipts.Count==1,"chapter boss pays two and offline character receives no new award");
                LanProgress.RoomCleared();
                Assert(LanProgress.SkillPoints==3,"repeated clear cannot grant bonus twice");
                Assert(File.ReadAllText(Path.Combine(root,"host-A","campaign.json"))=="{\"chapter\":6}","single-player save untouched");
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
