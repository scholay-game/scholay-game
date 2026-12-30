using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    /// The host owns the voyage and its inventories. Each machine only writes its own permanent skill receipts.
    public static partial class LanProgress
    {
        static Voyage active;
        /// The co-op save's name, the host's on every machine of the party (游玩记录 numbers its runs by it).
        internal static string VoyageSlot => active?.slot;
        static readonly Dictionary<Enemy,int> enemies = new Dictionary<Enemy,int>();
        static readonly Dictionary<int, Member> boundActors = new Dictionary<int,Member>();
        static int spawnIndex;
        static bool dirty, blocked;
        static bool wipePrepared;
        static PersonalSkills skills;
        static readonly Dictionary<int,PersonalSkills> skillProfiles = new();
        static int skillCharacter = -1;
        public static string LastError { get; private set; }
        public static CampaignState Campaign => (active ??= new Voyage()).campaign;
        public static Member[] Roster => active?.members ?? Array.Empty<Member>();
        public static Member LocalMember => MemberAt(LanSession.LocalSeat);
        public static RunState LocalRun => LocalMember?.run;
        public static int SkillPoints => skills?.points ?? 0;
        public static IReadOnlyList<string> UnlockedSkills => skills?.unlocks ?? (IReadOnlyList<string>)Array.Empty<string>();

        // Skill definitions and their prices belong to the character's skill catalogue. Existing signature
        // skills are baseline abilities. Future learnable skills can query/spend here without editing a voyage.
        public static bool HasUnlockedSkill(string skillId) => skills != null && skills.unlocks.Contains(skillId);
        public static bool TryUnlockSkill(string skillId, int pointCost)
        {
            if (DeveloperSkillAccess.LocalStudy) return false;
            if (skillId == ChainRoll) return pointCost == ChainRollCost && BuyChainRoll();
            if (skillCharacter >= 0 && skillId != null &&
                PracticeSkillBook.TryFind(CharacterDef.Roster[skillCharacter].id, skillId, out _, out int stage))
                return pointCost == SkillStudyRules.Cost(stage) &&
                    BuyGuideSkill(skillCharacter, StudyChoice(skillCharacter), skillId);
            var member = LocalMember;
            if (!ValidName(skillId) || pointCost < 1 || member == null || member.playerId != LanSession.LocalPlayerId ||
                skills == null || member.character != skillCharacter || skills.points < pointCost || HasUnlockedSkill(skillId)) return false;
            var updated = JsonUtility.FromJson<PersonalSkills>(JsonUtility.ToJson(skills));
            updated.points -= pointCost; updated.unlocks.Add(skillId);
            try { SaveAtomic(SkillsPath(member.character), updated); skillProfiles[member.character] = skills = updated; return true; }
            catch (Exception e) { LastError = "个人解锁尚未保存：" + e.Message; return false; }
        }
        public static bool CanAdvance => !blocked && active != null;

        static Member MemberAt(int seat) => Array.Find(Roster, m => m.seat == seat);
        static bool Online(Member member)
        {
            foreach (var slot in LanSession.Slots) if (slot != null && slot.seat == member.seat)
                return slot.online && slot.playerId == member.playerId;
            return false;
        }

        public static RunState RunFor(PlayerController actor) =>
            actor && boundActors.TryGetValue(actor.GetInstanceID(), out var member) ? member.run : null;

        static bool Valid(Voyage v)
        {
            if (v == null || v.version != 1 || !ValidName(v.slot) || v.campaign == null || v.members == null || v.members.Length > 4) return false;
            var characters = new HashSet<int>(); var seats = new HashSet<int>(); var ids = new HashSet<string>();
            foreach (var m in v.members)
            {
                if (m == null || m.seat < 0 || m.seat > 3 || !seats.Add(m.seat) ||
                    string.IsNullOrEmpty(m.playerId) || !ids.Add(m.playerId) || !LanSession.ValidCharacter(m.character) || !characters.Add(m.character) ||
                    m.reagents?.Length != RunState.ReagentSlots || m.counts?.Length != RunState.ReagentSlots ||
                    m.treasures == null || m.receipts == null || m.paidEnemies == null) return false;
                m.soul = null;   // retired: 经费 no longer waits where its owner fell
                m.previousCharacters ??= new List<CharacterReceipts>();
                var previous = new HashSet<int> { m.character };
                if (m.previousCharacters.Exists(h => h == null || !LanSession.ValidCharacter(h.character) ||
                    !previous.Add(h.character) || h.receipts == null)) return false;
            }
            v.drops ??= new List<ResourceDrop>();
            return true;
        }

        public static bool HostLoad(string slot = "default")
        {
            Leave();
            if (!ValidName(slot)) { LastError = "无效的合作存档名"; return false; }
            try
            {
                active = Read<Voyage>(VoyagePath(slot), Valid) ?? new Voyage { slot = slot };
                if (active.slot != slot) throw new InvalidDataException("存档名称不匹配");
                active.campaign.UpgradeStory();
                if (active.campaign.UpgradeSave() && active.members != null)
                    foreach (var m in active.members) if (m != null) m.growth = null;   // v2: in-run growth starts over
                string start = active.roomStart;
                active.roomStart = "";
                active = AtRoomStart(active, start);   // 续玩: the room's start, not camp
                roomStart = InRun ? JsonUtility.ToJson(active) : null;
                Listen(); return true;
            }
            catch(Exception e) { LastError = e.Message; Debug.LogWarning("[LAN save] " + e); active = null; return false; }
        }

        static void Listen()
        {
            LanSession.Message -= Receive; LanSession.Message += Receive;
            LanProgressDriver.Ensure();
        }

        public static bool LockRoster()
        {
            if (active == null || !LanSession.IsHost) return false;
            if (Roster.Length == 0)
            {
                var members = new List<Member>(); var characters = new HashSet<int>();
                foreach (var slot in LanSession.Slots)
                {
                    if (slot == null || !slot.online) continue;
                    if (!LanSession.ValidCharacter(slot.character) || !characters.Add(slot.character)) return false;
                    members.Add(new Member { seat=slot.seat, character=slot.character, playerId=slot.playerId, name=slot.name });
                }
                if (members.Count < 2 || members.Count > 4) return false;
                active.members = members.ToArray();
            }
            foreach (var slot in LanSession.Slots)
            {
                if (slot == null || !slot.online) continue;
                var member = MemberAt(slot.seat);
                if (member == null || member.character != slot.character || member.playerId != slot.playerId) return false;
            }
            if (!Valid(active)) return false;
            if (!DeveloperSkillAccess.LocalStudy)
                foreach (var member in Roster) PrepareGrowth(member);
            return Commit();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static bool ChangeCharacter(int seat, int character)
        {
            var member = MemberAt(seat);
            if (!LanSession.IsHost || member == null || !LanSession.ValidCharacter(character)
                || Array.Exists(Roster, m => m.character == character)) return false;
            int oldCharacter = member.character;
            var oldReceipts = member.receipts;
            var previous = member.previousCharacters;
            var requested = previous.Find(h => h.character == character);
            member.previousCharacters = previous.FindAll(h => h != requested);
            var oldCredit = member.studyCredit;
            var oldRoll = member.chainRoll;
            var oldGrowth = member.growth;
            member.previousCharacters.Add(new CharacterReceipts { character = oldCharacter, receipts = oldReceipts, studyCredit = oldCredit, chainRoll = oldRoll, growth = oldGrowth });
            member.character = character;
            member.receipts = requested?.receipts ?? new List<string>();
            member.studyCredit = requested?.studyCredit;
            member.chainRoll = requested?.chainRoll;
            member.growth = requested?.growth;
            if (!DeveloperSkillAccess.LocalStudy) PrepareGrowth(member);
            if (Commit()) return true;
            member.growth = oldGrowth;
            member.character = oldCharacter;
            member.receipts = oldReceipts;
            member.studyCredit = oldCredit;
            member.chainRoll = oldRoll;
            member.previousCharacters = previous;
            return false;
        }
#endif

        public static RunState Bind(int seat, PlayerController actor)
        {
            var member = MemberAt(seat);
            if (member == null || !actor || !LanSession.IsHost) return null;
            if (member.run?.Player == actor) return member.run;
            // Keep the latest inventory when replacing the scene-local actor.
            member.Capture();
            member.run?.Dispose();
            member.run = new RunState(actor, member.Restore());
            if (CarriesHealth && member.hp > 0) actor.CarryHealth(member.hp);
            boundActors[actor.GetInstanceID()] = member;
            member.run.Changed += MarkDirty;
            CombatEvents.Killed -= Killed; CombatEvents.Killed += Killed;
            return member.run;
        }

        static void MarkDirty() => dirty = true;

        /// HP carries between rooms only inside a maze run; camp and everything outside the maze start full.
        internal static bool CarriesHealth => active != null && active.campaign.UsesMaze && !active.campaign.restingAtCamp;

        static void ResetRoom()
        {
            foreach (Member member in Roster)
            {
                member.Capture();
                member.run?.Dispose(); member.run = null;
            }
            boundActors.Clear(); enemies.Clear(); spawnIndex = 0;
            wipePrepared = false;
            CombatEvents.Killed -= Killed;
        }

        public static void Leave()
        {
            ResetRoom();
            LanSession.Message -= Receive;
            active = null; roomStart = null; dirty = false; blocked = false; skills = null; skillProfiles.Clear(); skillCharacter = -1; LastError = null;
            nextProofOffer = 0;
        }

        static string NodeKey => Campaign.playthrough + "/" + Campaign.chapter + "/" + Campaign.RewardStep +
            (Campaign.restingAtCamp ? "/camp" : "");

        static bool Commit()
        {
            if (!LanSession.IsHost || active == null) return false;
            try
            {
                EnsureHostStudyCredits();
                foreach (var m in Roster) m.Capture();
                active.roomStart = roomStart ?? "";
                try { SaveAtomic(VoyagePath(active.slot),active); }
                finally { active.roomStart = ""; }
            }
            catch(Exception e) { LastError = "合作进度写入失败：" + e.Message; blocked = true; Debug.LogError(LastError); return false; }
            blocked = false; LastError = null; dirty = true;
            ImportLocalReceipts();
            if (LanSession.InGame) PushInventory();
            return true;
        }

        public static string MakeSnapshot()
        {
            if (active == null) return "";
            foreach (var member in Roster) member.Capture();
            return JsonUtility.ToJson(active);
        }

        public static void ApplySnapshot(string json)
        {
            if (LanSession.IsHost || string.IsNullOrEmpty(json)) return;
            var v = JsonUtility.FromJson<Voyage>(json);
            if (!Valid(v)) { Debug.LogWarning("[LAN] Invalid progress snapshot"); return; }
            var bag = LocalGear;
            string gearBefore = bag != null ? JsonUtility.ToJson(bag) : "";
            int shiftsBefore = active?.campaign?.mazeLayout?.shifts ?? 0, chapterBefore = active?.campaign?.chapter ?? -1;
            active = v; Listen(); ImportLocalReceipts();
            NoticeGearSnapshot(gearBefore);
            NoticeMazeShift(shiftsBefore, chapterBefore);
        }

        static void ImportLocalReceipts()
        {
            if (DeveloperSkillAccess.LocalStudy) return;
            var m = LocalMember;
            if (m == null || m.playerId != LanSession.LocalPlayerId) return;
            try
            {
                foreach (var history in m.previousCharacters)
                    ImportReceipts(history.character, history.receipts, history.studyCredit, history.chainRoll);
                skills = ImportReceipts(m.character, m.receipts, m.studyCredit, m.chainRoll);
                skillCharacter = m.character;
            }
            catch(Exception e) { LastError = "个人技能点尚未保存：" + e.Message; Debug.LogWarning(LastError); }
        }

        static PersonalSkills ImportReceipts(int character, List<string> receipts, StudyProof credit = null, StudyProof roll = null)
        {
            string path = SkillsPath(character);
            if (!skillProfiles.TryGetValue(character, out var original))
                original = Read<PersonalSkills>(path, x => x.version == 1 && x.earned != null && x.unlocks != null) ?? new PersonalSkills();
            PersonalSkills updated = null;
            foreach (var receipt in receipts)
            {
                if ((updated ?? original).earned.Contains(receipt)) continue;
                int points = RewardPoints(receipt);
                if (points == 0) continue;
                updated ??= JsonUtility.FromJson<PersonalSkills>(JsonUtility.ToJson(original));
                updated.earned.Add(receipt); updated.points += points;
            }
            MergeStudyProofs(character, original, ref updated, credit, roll);
            if (updated != null) SaveAtomic(path, updated);
            return skillProfiles[character] = updated ?? original;
        }

        public static void RegisterEnemy(Enemy enemy)
        {
            if (!LanSession.IsHost || active == null || !enemy || enemies.ContainsKey(enemy)) return;
            enemies.Add(enemy, spawnIndex++);
        }

        static void Killed(HitEvent hit)
        {
            if (!LanSession.IsHost || !(hit.target is Enemy enemy) || !enemies.TryGetValue(enemy,out int id)) return;
            enemies.Remove(enemy);
            DropForKill(enemy);
            foreach (var m in Roster)
            {
                if (!Online(m) || m.run == null || m.paidEnemies.Contains(id)) continue;
                m.paidEnemies.Add(id); m.run.AddCurrency(enemy.bounty);
            }
            dirty = true;
        }

        public static void RoomCleared()
        {
            if (!LanSession.IsHost || active == null || active.rewardFinalized) return;
            var kind = Campaign.CurrentNode().kind;
            if (kind == NodeKind.Hub || kind == NodeKind.Interlude) return;   // nothing to win in camp or a story room
            MarkRoomWon();
            active.rewardFinalized = true;
            DropForClear(kind);
            if (kind != NodeKind.Elite && kind != NodeKind.Boss && kind != NodeKind.Final) { Commit(); return; }
            string receipt = NodeKey + (kind == NodeKind.Elite ? "/elite" : "/boss");
            foreach (var m in Roster)
            {
                if (!Online(m) || m.roomPrize) continue;
                m.roomPrize = true;
                if (!DeveloperSkillAccess.LocalStudy && !m.receipts.Contains(receipt)) m.receipts.Add(receipt);
            }
            Commit();
        }

        public static bool Advance()
        {
            if (!LanSession.IsHost || !CanAdvance) return false;
            string before = MakeSnapshot(), startBefore = roomStart;
            bool resuming = active.campaign.restingAtCamp;
            int previousCycle = active.campaign.playthrough;
            if (!active.campaign.Advance()) { Rollback(before); return false; }
            if (previousCycle != active.campaign.playthrough && !DeveloperSkillAccess.LocalStudy)
                foreach (var member in Roster) PrepareGrowth(member);
            // Resolve and store the boss draw before publishing the new room.
            active.campaign.CurrentNode();
            if (!resuming)
            {
                foreach (var m in Roster)
                {
                    m.roomPrize = false; m.paidEnemies.Clear();
                }
                active.rewardFinalized = false;
                active.drops.Clear();
            }
            WelcomeBack();
            roomStart = TakeRoomStart();
            if (!Commit()) { Rollback(before); roomStart = startBefore; return false; }
            ResetRoom(); return true;
        }

        /// The party's door vote passed (LanWorld): walk through that door of the cleared maze room into its neighbour.
        /// Like Advance, the new room starts with its own prizes and drops, and the move is one atomic checkpoint.
        /// `through`: the cleared room the voter stood in when the party had split up (null: the party's own room).
        public static bool MazeMove(CampaignState.MazeSide side, string through = null)
        {
            if (!LanSession.IsHost || !CanAdvance) return false;
            string before = MakeSnapshot(), startBefore = roomStart;
            LanWorld.Level?.KeepFloorGear(active.campaign);   // what lies here stays with the room (a rollback takes it back too)
            if (!active.campaign.MazeMove(side, through)) { Rollback(before); return false; }
            active.campaign.CurrentNode();   // resolve and store the boss draw before publishing the new room
            foreach (var m in Roster) { m.roomPrize = false; m.paidEnemies.Clear(); }
            active.rewardFinalized = false;
            active.drops.Clear();
            roomStart = TakeRoomStart();
            if (!Commit()) { Rollback(before); roomStart = startBefore; return false; }
            ResetRoom(); return true;
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        /// The checks put the party into a room of the maze as if it had walked there.
        internal static bool TestEnter(string cell, int interludeOf = 0)
        {
            if (!LanSession.IsHost || !CanAdvance) return false;
            if (interludeOf > 0) { active.campaign.chapter = interludeOf; active.campaign.StartMaze(interludeOf); cell = active.campaign.MazeCell; active.campaign.mazeInterlude = true; }   // after that chapter's boss
            active.campaign.mazeCell = cell; active.campaign.mazeEnteredBy = -1;
            active.campaign.CurrentNode();
            foreach (var m in Roster) { m.roomPrize = false; m.paidEnemies.Clear(); }
            active.rewardFinalized = false;
            active.drops.Clear();
            active.campaign.ForgetRoomStart();
            roomStart = TakeRoomStart();
            if (!Commit()) return false;
            ResetRoom(); return true;
        }
#endif

        static void Rollback(string prior)
        {
            var saved = JsonUtility.FromJson<Voyage>(prior);
            active.campaign = saved.campaign; active.rewardFinalized = saved.rewardFinalized;
            active.drops = saved.drops ?? new List<ResourceDrop>(); active.nextDrop = saved.nextDrop;
            foreach (var m in saved.members)
            {
                var current = MemberAt(m.seat);
                current.roomPrize = m.roomPrize; current.paidEnemies = m.paidEnemies;
                current.growth = m.growth;
                current.left = m.left;
                if (!DeveloperSkillAccess.LocalStudy && current.run?.Player) current.run.Player.BindRunSkills(current.growth);
            }
            blocked = false; // the next attempt can retry the atomic write
        }

        public static bool TeamWipe()
        {
            if (!LanSession.IsHost || active == null) return false;
            if (!wipePrepared)
            {
                // The whole party is down: the claw takes everyone back to camp and the run is over (主创 第六十四段):
                // everyone's 经费 is gone and the next departure starts chapter 1 with a new maze. Resources and skill levels stay.
                foreach (var m in Roster)
                {
                    if (m.run != null) m.run.ReturnToCamp();
                    else { m.currency = 0; m.deaths++; }
                    m.hp = -1;
                }
                active.drops.Clear();
                active.campaign.Fall();
                WelcomeBack();
                roomStart = null;
                wipePrepared = true;
            }
            if (!Commit()) return false;
            ResetRoom(); return true;
        }
    }
}
