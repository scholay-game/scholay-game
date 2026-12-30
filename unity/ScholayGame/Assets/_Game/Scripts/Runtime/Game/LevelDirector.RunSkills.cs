using UnityEngine;

namespace ScholayGame
{
    public partial class LevelDirector
    {
        internal bool UsesSoloGrowth => SoloCampaign && LanMenu.CampPractice == null && !DeveloperSkillAccess.Enabled;
        internal RunSkillGrowth SoloGrowth => UsesSoloGrowth && Player ? Player.RunGrowth : null;
        ResourceDropView dropView;

        /// Studying is open at any time, fights included, unless a story page is up (主创 2026-12-25; solo pauses meanwhile, LAN does not).
        internal bool StudyOpen => !(Story && Story.Showing) && !LanWorld.StoryVisible &&
            (lan ? LanProgress.LocalMember?.growth != null : SoloGrowth != null);

        /// The merchant stands in a cleared elite room (and chapter 1's physics lab) until the room is left.
        internal bool MerchantHere => devMerchant || (CampaignMode && Cleared && LanMenu.CampPractice == null && (lan ? !LanProgress.Occupies : !SoloOccupies) &&
            (Node.kind == NodeKind.Elite || Node.kind == NodeKind.Fun || (Node.kind == NodeKind.Shop && !gearStall)));
        /// 学招改占用: the solo run learns from the gear's attributes, so nothing drops 文献 / 数据 / 样本 and the merchant
        /// does not trade them (co-op the same in a maze run: LanProgress.Occupies).
        internal bool SoloOccupies => SoloGrowth?.Occupies ?? false;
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
            BeginGearKills();
            BeginPerformance();
        }

        void OnDestroy() { CombatEvents.Killed -= SoloKill; EndGearKills(); EndPerformance(); }

        // Any kill in the room (heroes, summons, hazards) fills each hero's own meter, as in LAN. The leader's share lands on the floor; companions bank theirs.
        void SoloKill(HitEvent e)
        {
            if (lan || !UsesSoloGrowth || SoloOccupies || e.target is not Enemy enemy || enemy.studyWorth <= 0f) return;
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
            bool pays = StudyDrops.ClearPaysTexts(Node.kind) && !SoloOccupies;
            if (pays)
            {
                var body = Player.Body;
                float x = Mathf.Clamp(body.x + Player.Facing * 1.2f, PlayerMinX + .3f, PlayerMaxX - .3f);
                ResourceField.DropSolo(StudyResource.Texts, StudyDrops.ClearTexts, x, body.depth);
            }
            foreach (var ally in Heroes)
            {
                if (!ally || ally == Player || ally.RunGrowth == null) continue;
                if (pays) ally.RunGrowth.Add(StudyResource.Texts, StudyDrops.ClearTexts);
                if (ally.RunGrowth.AutoStudy(ally.Def.id)) ally.BindRunSkills(ally.RunGrowth);
            }
            CampaignState.Current.Save();
        }

        void TickSoloGrowth()
        {
            if (lan || SoloGrowth == null) return;
            SkillRebind.Tick();
            int got = ResourceField.CollectSolo(Player, SoloGrowth);
            if (got < 0) return;
            GameAudio.Pickup(Player);
            Player.Signal('r', got);   // its counter in the backpack bumps, no words (the lead 12-18)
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
            if (rebind) SkillRebind.Ask(Player, growth);
            return true;
        }

        internal bool StudySoloSkill(int route, int stage) =>
            StudyOpen && CommitSolo(growth => growth.Study(Player.Def.id, route, stage));

        /// 遗忘 (issue 436): one level of a move back, out of a fight only, and not while the move itself is still on.
        internal bool ForgetSoloSkill(int route, int stage) => StudyOpen && LanProgress.OutfitSwapOpen() && !Player.MoveStillOn(route, stage) &&
            CommitSolo(growth => growth.Forget(route, stage));

        /// Dragging on the skill row: two number keys trade their moves. Allowed mid-fight; saved like a study.
        internal bool ArrangeSoloKeys(int a, int b) => CommitSolo(growth => growth.SwapKeys(a, b));

        /// The 技能板: learned middle or ultimate `node` goes on number key `key` (0-2). Saved like a study.
        internal bool PlaceSoloKey(int key, int node) => CommitSolo(growth => growth.PlaceKey(key, node));

        /// The 技能板: quick slot `key` answers to the 搓招 `motion` from now on (5e, recorded since 12-26).
        internal bool SetSoloCommand(int stage, string motion) => CommitSolo(growth => growth.SetCommand(stage, motion), rebind: false);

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
            if (!MerchantHere || SoloOccupies || run == null || !StudyResource.Valid(resource)) return false;
            return CommitSolo(growth =>
            {
                if (buy) { if (!run.Spend(Merchant.BuyPrice)) return false; growth.Add(resource, 1); return true; }
                if (!growth.Take(resource, 1)) return false;
                run.AddCurrency(Merchant.SellPrice);
                return true;
            }, rebind: false);
        }
    }

    /// What was learned or moved on the row in the middle of a fight takes effect once the move under way is over (主创 2026-12-25).
    internal static class SkillRebind
    {
        const float Longest = 4f;   // a form or an aim may hold the hero for long: the new row does not wait for that
        static readonly System.Collections.Generic.Dictionary<PlayerController, (RunSkillGrowth growth, float since)> waiting = new();
        static readonly System.Collections.Generic.List<PlayerController> done = new();

        internal static void Ask(PlayerController hero, RunSkillGrowth growth)
        {
            if (!hero) return;
            if (!Busy(hero)) { waiting.Remove(hero); hero.BindRunSkills(growth); return; }
            waiting[hero] = (growth, waiting.TryGetValue(hero, out var was) ? was.since : Time.time);
        }

        static bool Busy(PlayerController hero) => hero.IsAlive && (hero.CastingSkill != null || hero.State is PlayerState.Cast or PlayerState.Attack
            or PlayerState.Melee or PlayerState.Punch || hero.Kit?.OccupiesControls == true);

        internal static void Tick()
        {
            if (waiting.Count == 0) return;
            foreach (var entry in waiting)
            {
                var hero = entry.Key;
                if (hero && Busy(hero) && Time.time - entry.Value.since < Longest) continue;
                if (hero) hero.BindRunSkills(entry.Value.growth);
                done.Add(hero);
            }
            foreach (var hero in done) waiting.Remove(hero);
            done.Clear();
        }
    }
}
