namespace ScholayGame
{
    /// Which move a hit belongs to (游玩记录): a field guide id such as "rhino.ustadi.rapid.a", or the hero's plain blows
    /// ("rhino.j", "rhino.k", "rhino.air"), or "status" / "gear" for what burns on and what the gear adds. A hit that lands
    /// later than its cast (pets, traps, shots) carries its move with it (DamagePacket.move); the rest is read off the hero here.
    internal static class PlayMoves
    {
        internal const string Status = "status", Gear = "gear", Other = "other";
        internal const string WhiteGiraffe = "giraffe.fumbo.transform.ult", Porcupine = "giraffe.fumbo.summon.b";

        /// The move `owner` is dealing with now, by where the damage comes from. power above 1: J was held.
        internal static string Of(ICombatant owner, DamageSource source, float power = 1f)
        {
            if (source == DamageSource.Status) return Status;
            if (source == DamageSource.Effect) return Gear;
            if (!(owner is PlayerController hero) || !hero || hero.Def == null) return Other;
            string id = hero.Def.id;
            if (source == DamageSource.Summon) return id + ".fumbo.summon.core";
            if (source == DamageSource.Skill) return hero.MoveNow ?? Other;
            if (hero.TimedForm is ITimedForm form && form.FormGuide != null) return form.FormGuide;
            if (source == DamageSource.Melee)
                return hero.MoveNow != null && hero.TryGetComponent<ComboStance>(out var stance) && stance.SupplyActive ? hero.MoveNow : id + ".k";
            if (source == DamageSource.AirShot) return id + ".air";
            return power > 1f ? id + ".ustadi.charge.core" : id + ".j";
        }

        internal static string Name(string id)
        {
            if (id == Status) return "灼烧等状态";
            if (id == Gear) return "装备效果";
            if (id == Other) return "其他";
            if (id.EndsWith(".j")) return "普攻 J";
            if (id.EndsWith(".k")) return "近战 K";
            if (id.EndsWith(".air")) return "空中 J";
            string name = PracticeSkillBook.Name(id);
            if (string.IsNullOrEmpty(name) && id.IndexOf('.') is int dot && dot > 0
                && PracticeSkillBook.TryFind(id.Substring(0, dot), id, out int route, out int stage)
                && PracticeSkillBook.RouteEntry(id.Substring(0, dot), route)?.slotNames is string[] names && stage < names.Length)
                name = names[stage];
            return string.IsNullOrEmpty(name) ? "其他" : name;
        }

        static string Yami(int route, int stage) => PracticeSkillBook.GuideId("giraffe", route, stage);

        /// 雅美's pets by kind: 枯木之手, 金雕, 豪猪, 鬣狗.
        internal static string YamiPet(int type) => Yami(1, type);

        /// 雅美: the method a hit comes from (or a move's id, handed through).
        internal static string Yami(string by)
        {
            if (by == null || by.IndexOf('.') > 0) return by;
            switch (by)
            {
                case "FormControls": return Yami(0, 0);
                case "MountBlow": return WhiteGiraffe;
                case "PortalLash": return Yami(1, 0);
                case "RainCluster": return Yami(2, 2);
                case "SwordFlight": case "Thunder": return Yami(2, 3);
                case "Fissure": return Yami(3, 1);
                case "MortarLands": return Yami(3, 2);
                case "Judgment": return Yami(3, 3);
                case "BowFlickMove": return Yami(4, 0);
                case "BowstringTrip": return Yami(4, 1);
                case "RangerBrawl": return Yami(4, 2);
                case "Assassinate": return Yami(4, 3);
                case "BackKick": return Yami(5, 0);
                case "FormFist": return Yami(5, 1);
                case "ShadowKick": return Yami(5, 2);
                case "BlackHand": return Yami(5, 3);
                default: return null;
            }
        }

        internal static string Relie(WizardSpell spell) => PracticeSkillBook.GuideId("zebra", (int)spell / 4, (int)spell % 4);

        /// 热烈: the method a hit comes from. Null (the fists, the spirits' punches): what she cast last, or the form she is in.
        internal static string Relie(string by)
        {
            switch (by)
            {
                case "TickForm": return Relie(WizardSpell.Water);
                case "Stake": return Relie(WizardSpell.Wood);
                case "ThrowBall": return Relie(WizardSpell.Capture);
                case "StaffFlickMove": case "Crescent": return Relie(WizardSpell.StaffFlick);
                case "MeteorRain": return Relie(WizardSpell.Meteor);
                case "GroundFire": return Relie(WizardSpell.Geyser);
                case "BurningTrail": return Relie(WizardSpell.FireGate);
                case "BlastSeal": return Relie(WizardSpell.Seal);
                case "Talisman": return Relie(WizardSpell.TalismanGate);
                case "YangStrike": return Relie(WizardSpell.Polarity);
                case "TrigramFlight": return Relie(WizardSpell.TrigramGate);
                default: return null;
            }
        }
    }
}
