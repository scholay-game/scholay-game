using UnityEngine;

namespace ScholayGame
{
    public partial class LevelDirector
    {
        internal bool UsesSoloGrowth => SoloCampaign && LanMenu.CampPractice == null && !DeveloperSkillAccess.Enabled;
        internal RunSkillGrowth SoloGrowth => UsesSoloGrowth && Player ? Player.RunGrowth : null;
        ResourceDropView dropView;

        /// Studying is open whenever the room has no live enemy and no story page is up (solo pauses meanwhile; LAN does not).
        internal bool StudyOpen => !(Story && Story.Showing) && !LanWorld.StoryVisible && EnemiesAlive == 0 &&
            (lan ? LanProgress.LocalMember?.growth != null : SoloGrowth != null);

        /// The merchant stands in a cleared elite room (and chapter 1's physics lab) until the room is left.
        internal bool MerchantHere => devMerchant || (CampaignMode && Cleared && LanMenu.CampPractice == null &&
            (Node.kind == NodeKind.Elite || Node.kind == NodeKind.Fun));
        bool devMerchant;   // DevSummonMerchant: this room trades too, until it is left

        // Host and solo spawn the trader; a LAN guest sees the host's replica (an NpcIdle with the Merchant role).
        void ShowMerchant()
        {
            if (!MerchantHere || (lan && !LanSession.IsHost) || Merchant.Find()) return;
            var npc = SpawnNpc(Merchant.Prefix, Mathf.Min(ExitX - 4.5f, PlayerMaxX - 1f), DepthBody.Stretch(1.8f), Resident.Merchant);
            if (npc) npc.name = "Npc-merchant";
        }

        /// Developer panel checks (DevApi merchant): the trader beside the solo hero in any room, trading until the room is left.
        internal bool DevSummonMerchant()
        {
            if (lan || !Player) return false;
            devMerchant = true;
            if (!Merchant.Find())
            {
                var npc = SpawnNpc(Merchant.Prefix, Player.X + 1.1f, Player.Depth, Resident.Merchant);
                if (npc) npc.name = "Npc-merchant";
            }
            return Merchant.Near(new Vector2(Player.X, Player.Depth));
        }

        internal void LocalNotice(string text) { if (hud) hud.LocalNotice(text); }

        void BeginRoomGrowth()
        {
            ResourceField.ClearSolo();
            if (!dropView) dropView = ResourceDropView.Attach(world);
            CombatEvents.Killed -= SoloKill;
            if (!lan) CombatEvents.Killed += SoloKill;
        }

        void OnDestroy() => CombatEvents.Killed -= SoloKill;

        // Any kill in the room (heroes, summons, hazards) fills each hero's own meter, as in LAN. The leader's share lands on the floor; companions bank theirs.
        void SoloKill(HitEvent e)
        {
            if (lan || !UsesSoloGrowth || e.target is not Enemy enemy || enemy.studyWorth <= 0f) return;
            int resource = StudyDrops.ResourceOf(enemy.clipPrefix);
            int n = SoloGrowth?.Meter(resource, enemy.studyWorth) ?? 0;
            for (int i = 0; i < n; i++)
                ResourceField.DropSolo(resource, 1, enemy.Body.x + (i - (n - 1) * .5f) * .45f, enemy.Body.depth);
            foreach (var ally in Heroes)
                if (ally && ally != Player && ally.RunGrowth != null)
                    ally.RunGrowth.Add(resource, ally.RunGrowth.Meter(resource, enemy.studyWorth));
        }

        void SoloRoomGrowth()
        {
            if (SoloGrowth == null) return;
            if (StudyDrops.ClearPaysTexts(Node.kind))
            {
                var body = Player.Body;
                float x = Mathf.Clamp(body.x + Player.Facing * 1.2f, PlayerMinX + .3f, PlayerMaxX - .3f);
                ResourceField.DropSolo(StudyResource.Texts, StudyDrops.ClearTexts, x, body.depth);
            }
            foreach (var ally in Heroes)
            {
                if (!ally || ally == Player || ally.RunGrowth == null) continue;
                if (StudyDrops.ClearPaysTexts(Node.kind)) ally.RunGrowth.Add(StudyResource.Texts, StudyDrops.ClearTexts);
                if (ally.RunGrowth.AutoStudy(ally.Def.id)) ally.BindRunSkills(ally.RunGrowth);
            }
            CampaignState.Current.Save();
        }

        void TickSoloGrowth()
        {
            if (lan || SoloGrowth == null) return;
            string got = ResourceField.CollectSolo(Player, SoloGrowth);
            if (got == null) return;
            GameAudio.Pickup(Player);
            Player.Say(got);
        }

        // Each change is made on a copy and kept only once the campaign save holds it.
        bool CommitSolo(System.Func<RunSkillGrowth, bool> change, bool rebind = true)
        {
            var growth = SoloGrowth;
            if (growth == null) return false;
            var before = JsonUtility.ToJson(growth);
            int currency = RunState.Current?.Currency ?? 0;
            if (!change(growth)) { JsonUtility.FromJsonOverwrite(before, growth); return false; }
            if (!CampaignState.Current.TrySave())
            {
                JsonUtility.FromJsonOverwrite(before, growth);
                var run = RunState.Current;
                if (run != null && run.Currency != currency) run.AddCurrency(currency - run.Currency);
                return false;
            }
            if (rebind) Player.BindRunSkills(growth);
            return true;
        }

        internal bool StudySoloSkill(int route, int stage) =>
            StudyOpen && CommitSolo(growth => growth.Study(Player.Def.id, route, stage));

        /// Dragging on the skill row: two number keys trade their moves. Allowed mid-fight; saved like a study.
        internal bool ArrangeSoloKeys(int a, int b) => CommitSolo(growth => growth.SwapKeys(a, b));

        /// The 技能板: the main branch's `stage` (1-3) answers to SkillCommandCatalog.Choices[choice] from now on.
        internal bool SetSoloCommand(int stage, int choice) => CommitSolo(growth => growth.SetCommand(stage, choice), rebind: false);

        internal bool DropSoloResource(int resource)
        {
            var body = Player.Body;
            return CommitSolo(growth =>
            {
                if (!growth.Take(resource, 1)) return false;
                ResourceField.DropSolo(resource, 1, body.x, body.depth, lockSeat: 0);
                return true;
            }, rebind: false);
        }

        internal bool TradeSolo(int resource, bool buy)
        {
            var run = RunState.Current;
            if (!MerchantHere || run == null || !StudyResource.Valid(resource)) return false;
            return CommitSolo(growth =>
            {
                if (buy) { if (!run.Spend(Merchant.BuyPrice)) return false; growth.Add(resource, 1); return true; }
                if (!growth.Take(resource, 1)) return false;
                run.AddCurrency(Merchant.SellPrice);
                return true;
            }, rebind: false);
        }
    }
}
