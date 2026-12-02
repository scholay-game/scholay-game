using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    public static partial class LanProgress
    {
        public const string ChainRoll = "chain-roll";
        public const int ChainRollCost = 1;
        static readonly List<string> NoReceipts = new List<string>();
        static PlayerController soloActor;
        static float nextProofOffer;

        [Serializable]
        sealed class StudyRequest
        {
            public int epoch, character;
            // A new purchase submits a signed first-clear credit. A reconnect submits the stored purchase.
            public StudyProof credit, purchase;
        }

        static int RewardPoints(string reward)
        {
            if (string.IsNullOrEmpty(reward) || reward.Length > 60) return 0;
            var parts = reward.Split('/');
            if (parts.Length != 4 || !int.TryParse(parts[0], out int cycle) || cycle < 1 ||
                !int.TryParse(parts[1], out int chapter) || chapter < 1 || chapter > 8 ||
                !int.TryParse(parts[2], out int step) || step < 0 || step > 3) return 0;
            if (parts[3] == "elite") return chapter <= 6 && step == 1 ? 1 : 0;
            return parts[3] == "boss" && (chapter > 6 ? step == 0 : step >= 2) ? 2 : 0;
        }

        static bool Present(StudyProof proof) => !string.IsNullOrEmpty(proof?.signature);

        static string Record(string kind, string player, int character, string reward) =>
            kind + "\n" + player + "\n" + character + "\n" + reward;

        static StudyProof Issue(string kind, string player, int character, string reward) =>
            new StudyProof { reward = reward, issuer = LanIdentity.PublicKey,
                signature = LanIdentity.SignSkill(Record(kind, player, character, reward)) };

        static bool Verified(StudyProof proof, string kind, string player, int character)
        {
            if (!Present(proof) || RewardPoints(proof.reward) == 0 ||
                !LanIdentity.Identify(proof.issuer, out string issuerId)) return false;
            string record = Record(kind, player, character, proof.reward);
            if (!LanIdentity.VerifySkill(proof.issuer, record, proof.signature)) return false;
            // Solo saves belong to the authenticated player, and a live room trusts its own host.
            // A record from another host must also have been accepted into this player's signed profile.
            string host = LanSession.IsHost ? LanSession.LocalPlayerId : Array.Find(LanSession.Slots, s => s.seat == 0)?.playerId;
            if (issuerId == player || issuerId == host) return true;
            return LanIdentity.Identify(proof.ownerKey, out string owner) && owner == player &&
                LanIdentity.VerifySkill(proof.ownerKey, "accepted\n" + record + "\n" + proof.signature, proof.endorsement);
        }

        static StudyProof KeepProof(StudyProof proof, string kind, string player, int character) => new StudyProof {
            issuer = proof.issuer, reward = proof.reward, signature = proof.signature, ownerKey = LanIdentity.PublicKey,
            endorsement = LanIdentity.SignSkill("accepted\n" + Record(kind, player, character, proof.reward) + "\n" + proof.signature)
        };

        static PersonalSkills Clone(PersonalSkills source) =>
            JsonUtility.FromJson<PersonalSkills>(JsonUtility.ToJson(source));

        static void EnsureHostStudyCredits()
        {
            foreach (var member in Roster)
            {
                if (Present(member.studyCredit)) continue;
                string reward = member.receipts.Find(r => RewardPoints(r) > 0);
                if (reward != null) member.studyCredit = Issue("credit", member.playerId, member.character, reward);
            }
        }

        static void MergeStudyProofs(int character, PersonalSkills original, ref PersonalSkills updated, StudyProof credit, StudyProof purchase)
        {
            var profile = updated ?? original;
            string id = LanSession.LocalPlayerId;
            if (!Present(profile.studyCredit))
            {
                // v1 personal files predate transferable receipts. Only migrate earned, unspent points.
                bool accepted = Present(credit) && profile.earned.Contains(credit.reward) && Verified(credit, "credit", id, character);
                string legacy = original.points >= ChainRollCost ? original.earned.Find(r => RewardPoints(r) > 0) : null;
                if (accepted || legacy != null)
                {
                    updated ??= Clone(original);
                    updated.studyCredit = accepted ? KeepProof(credit, "credit", id, character) : Issue("credit", id, character, legacy);
                }
            }
            if (Present(profile.chainRoll) || !Verified(purchase, ChainRoll, id, character)) return;
            updated ??= Clone(original);
            updated.chainRoll = KeepProof(purchase, ChainRoll, id, character);
            if (!updated.unlocks.Contains(ChainRoll))
            {
                updated.points = Mathf.Max(0, updated.points - ChainRollCost);
                updated.unlocks.Add(ChainRoll);
            }
        }

        internal static void BindSoloSkills(PlayerController actor)
        {
            soloActor = actor;
            skillCharacter = -1;
            LanProgressDriver.Ensure();
            RefreshSoloSkills();
        }

        internal static void RefreshSoloSkills()
        {
            if (LanSession.Active || !soloActor || skillCharacter == soloActor.CharIndex) return;
            try
            {
                skills = ImportReceipts(soloActor.CharIndex, NoReceipts);
                skillCharacter = soloActor.CharIndex;
                LastError = null;
            }
            catch (Exception e) { LastError = "无法读取个人技能：" + e.Message; }
        }

        internal static bool KnowsChainRoll(int character) =>
            Present(StudyProfile(character).chainRoll) || (LanSession.InGame && LocalMember?.character == character && Present(LocalMember.chainRoll));

        public static bool CanChainRoll(PlayerController actor)
        {
            if (!actor) return false;
            if (actor.DeveloperSkills) return true;
            if (LanSession.InGame)
                return LanSession.IsHost && boundActors.TryGetValue(actor.GetInstanceID(), out var member) &&
                    member.character == actor.CharIndex && Present(member.chainRoll);
            if (actor != soloActor) return false;
            RefreshSoloSkills();
            return skillCharacter == actor.CharIndex && Present(skills?.chainRoll);
        }

        internal static void AwardSoloRoom(PlayerController actor, CampaignState campaign)
        {
            if (DeveloperSkillAccess.LocalStudy || LanSession.Active || !actor || campaign == null) return;
            var kind = campaign.CurrentNode().kind;
            if (kind != NodeKind.Elite && kind != NodeKind.Boss && kind != NodeKind.Final) return;
            string reward = campaign.playthrough + "/" + campaign.chapter + "/" + campaign.step +
                (kind == NodeKind.Elite ? "/elite" : "/boss");
            try
            {
                if (soloActor != actor) BindSoloSkills(actor);
                else RefreshSoloSkills();
                var credit = Present(skills?.studyCredit) ? null : Issue("credit", LanSession.LocalPlayerId, actor.CharIndex, reward);
                skills = ImportReceipts(actor.CharIndex, new List<string> { reward }, credit);
                skillCharacter = actor.CharIndex;
            }
            catch (Exception e) { LastError = "个人技能点尚未保存：" + e.Message; }
        }

        static bool BuyChainRoll()
        {
            if (DeveloperSkillAccess.LocalStudy) return false;
            if (!LanSession.InGame) RefreshSoloSkills();
            if (skills == null || skills.points < ChainRollCost || Present(skills.chainRoll)) return false;
            if (LanSession.InGame)
            {
                var member = LocalMember;
                if (member == null || member.character != skillCharacter || member.playerId != LanSession.LocalPlayerId) return false;
                return SubmitStudy(new StudyRequest { epoch = LanSession.RoomEpoch, character = skillCharacter, credit = skills.studyCredit });
            }
            if (!soloActor || soloActor.CharIndex != skillCharacter || !Present(skills.studyCredit)) return false;
            try
            {
                var updated = Clone(skills);
                updated.points -= ChainRollCost;
                if (!updated.unlocks.Contains(ChainRoll)) updated.unlocks.Add(ChainRoll);
                updated.chainRoll = Issue(ChainRoll, LanSession.LocalPlayerId, skillCharacter, skills.studyCredit.reward);
                SaveAtomic(SkillsPath(skillCharacter), updated);
                skillProfiles[skillCharacter] = skills = updated;
                LastError = null;
                return true;
            }
            catch (Exception e) { LastError = "个人解锁尚未保存：" + e.Message; return false; }
        }

        static void OfferSavedRoll()
        {
            var m = LocalMember;
            if (m == null || m.character != skillCharacter || Present(m.chainRoll) || !Present(skills?.chainRoll) ||
                Time.unscaledTime < nextProofOffer) return;
            nextProofOffer = Time.unscaledTime + 2f;
            SubmitStudy(new StudyRequest { epoch = LanSession.RoomEpoch, character = m.character, purchase = skills.chainRoll });
        }

        static bool SubmitStudy(StudyRequest request)
        {
            if (LanSession.IsHost) return StudyRequestFrom(LanSession.LocalSeat, request);
            LanSession.SendHost("party-study", JsonUtility.ToJson(request));
            return true;
        }

        static bool StudyRequestFrom(int seat, StudyRequest request)
        {
            if (!LanSession.IsHost || !LanSession.InGame || blocked || request == null || request.epoch != LanSession.RoomEpoch) return false;
            var m = MemberAt(seat);
            if (m == null || !Online(m) || m.character != request.character || Present(m.chainRoll)) return false;
            StudyProof permit;
            if (Present(request.purchase))
            {
                if (!Verified(request.purchase, ChainRoll, m.playerId, m.character)) return false;
                permit = request.purchase;
            }
            else
            {
                // The host's own durable room reward is authoritative. Previous hosts' records are
                // bound to the authenticated seat owner and this character by the awarding game's signature.
                var credit = Present(m.studyCredit) ? m.studyCredit : request.credit;
                if (!Verified(credit, "credit", m.playerId, m.character)) return false;
                permit = Issue(ChainRoll, m.playerId, m.character, credit.reward);
            }
            var prior = m.chainRoll;
            m.chainRoll = permit;
            if (Commit()) return true;
            m.chainRoll = prior;
            return false;
        }
    }
}
