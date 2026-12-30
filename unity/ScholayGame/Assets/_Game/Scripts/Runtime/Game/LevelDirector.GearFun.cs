using UnityEngine;

namespace ScholayGame
{
    /// 趣味房给装备 in the solo maze (GearFun): the physics lab gives 评分尺 when it is cleared, once a run; the other fun
    /// rooms call FunRoomGear with how they went when the rooms session builds them (gamble, fish, devil, confess).
    public partial class LevelDirector
    {
        /// A cleared room that plays as a fun room with nothing to decide (the chapter-1 physics lab).
        void SoloFunClearGear()
        {
            if (lan || !CampaignMode || Node.kind != NodeKind.Fun || Node.revisit) return;
            string id = GearFun.OfCampaignRoom(Node.room);
            if (id != null) FunRoomGear(id, "done");
        }

        /// What fun room `id` (gear.json funRooms) gives for `outcome`, laid beside the hero: lab / confess "done", fish
        /// "catch" / "miss", gamble "win" / "lose", devil "take" / "refuse". Solo only; once a run per room. Returns how many
        /// pieces were laid (0 also when the room was played already this run).
        internal int FunRoomGear(string id, string outcome)
        {
            var bag = SoloGearBag;
            if (bag == null || !CampaignMode) return 0;
            var s = CampaignState.Current;
            string hero = Player.Def.id;
            var d = bag.Dropper(hero, s.playthrough, s.mazeSeed * 2654435761u + 0x9E37u);
            var got = GearFun.Play(bag, id, outcome, hero, s.playthrough, d);
            bag.Keep(d);
            if (got.Count > 0)
            {
                if (!gearField) gearField = GearField.Attach(this, world);
                var body = Player.Body;
                gearField.Lay(got, Mathf.Clamp(body.x + Player.Facing * 1.8f, PlayerMinX + .6f, PlayerMaxX - .6f), body.depth);
            }
            s.Save();
            return got.Count;
        }
    }
}
