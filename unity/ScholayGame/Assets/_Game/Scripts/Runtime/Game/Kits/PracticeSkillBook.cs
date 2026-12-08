using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // One row of nine cards (SkillLoadout): the six route cores, then the main route's middle A, B and ultimate on the
    // number keys in the player's dragged order.
    // The full book (camp trial) resolves every card; the limited book (campaign) shows what the character has learned.
    // A character's live Skill stays with the kit, including its cooldown.
    internal sealed class PracticeSkillBook
    {
        internal const int Slots = SkillLoadout.Count;
        static readonly string[] Stages = { "core", "a", "b", "ult" };
        static readonly string[] Routes = { "fumbo.transform", "fumbo.summon", "ustadi.rapid", "ustadi.charge", "tajriba.technique", "tajriba.combo" };
        static readonly Dictionary<string, FieldGuideEntry> Guide = new();
        readonly Card[] authored = new Card[Routes.Length * Stages.Length];
        readonly string hero;
        readonly CharacterKit kit;
        readonly List<Skill> lastEquipped = new();
        readonly List<string> lastUnlocked = new();
        bool haveBindings;
        internal bool Limited { get; }
        internal sealed class Card
        {
            internal string id, name, description, origin;
            internal Sprite icon;
            internal Skill skill;
            internal string runtimeId, guideName, guideDescription, guideOrigin;
            internal Sprite guideIcon;
            internal string CommandId => skill!=null && skill.id!=id && skill.id!=runtimeId ? skill.id : id;
        }

        static string Route(string hero, int route) => hero + "." +
            (route == 0 && (hero == "rhino" || hero == "gorilla") ? "fumbo.ride" : Routes[route]);

        internal static string GuideId(string hero, int route, int stage) => Route(hero, route) + "." + Stages[stage];

        internal static bool TryFind(string hero, string id, out int route, out int stage)
        {
            int dot = id.LastIndexOf('.');
            stage = dot < 0 ? -1 : Array.IndexOf(Stages, id.Substring(dot + 1));
            string path = dot < 0 ? "" : id.Substring(0, dot);
            for (route = 0; stage >= 0 && route < Routes.Length; route++)
                if (Route(hero, route) == path) return true;
            return false;
        }

        static void LoadGuide()
        {
            if (Guide.Count == 0)
            {
                var catalog = Resources.Load<FieldGuideCatalog>("FieldGuide");
                if (catalog) foreach (var entry in catalog.entries) Guide[entry.id] = entry;
            }
        }

        internal static FieldGuideEntry RouteEntry(string hero, int route)
        {
            LoadGuide();
            return route >= 0 && route < Routes.Length && Guide.TryGetValue(Route(hero, route), out var entry) ? entry : null;
        }

        internal static string BranchName(string hero, int route) => RouteEntry(hero, route)?.title ?? "";

        internal static string Name(string id)
        {
            LoadGuide();
            if (!Guide.TryGetValue(id, out var entry)) return "";
            int separator = entry.title.IndexOf('·');
            return (separator < 0 ? entry.title : entry.title.Substring(separator + 1)).Trim();
        }

        internal static string Detail(string id)
        {
            LoadGuide();
            if (!Guide.TryGetValue(id, out var entry) || string.IsNullOrEmpty(entry.body)) return "";
            string[] lines = entry.body.Split('\n');
            return lines.Length > 1 ? lines[1] : entry.body;
        }

        internal PracticeSkillBook(string hero, CharacterKit kit, bool limited = false)
        {
            this.hero = hero;
            this.kit = kit;
            Limited = limited;
            LoadGuide();
            for (int route = 0; route < Routes.Length; route++)
            {
                string path = Route(hero, route);
                Guide.TryGetValue(path, out var branch);
                for (int stage = 0; stage < Stages.Length; stage++)
                {
                    string id = path + "." + Stages[stage];
                    var skill = limited ? null : kit.PracticeSkill(id);
                    Guide.TryGetValue(id, out var entry);
                    string runtimeId = hero == "gorilla" ? "buck." + BuckSpecialization.Get(route,stage).id : id;
                    var icon = SkillIconArt.Get(id) ?? GameSprites.Get("skill-" + (skill?.id ?? runtimeId).Replace('.', '-'));
                    if (!icon && entry != null) icon = entry.art;
                    string name = branch?.slotNames != null && stage < branch.slotNames.Length ? branch.slotNames[stage] : "";
                    string detail = skill?.desc;
                    string rules = Detail(id);
                    if (!string.IsNullOrEmpty(rules) && (string.IsNullOrEmpty(detail) || !detail.Contains(rules)))
                        detail = string.IsNullOrEmpty(detail) ? rules : rules + "\n" + detail;
                    string origin=RhinoSpecialization.Branches[route / 2] +
                        (route % 2 == 0 ? " I" : " II") + " · " + RhinoSpecialization.Stages[stage];
                    authored[route * Stages.Length + stage] = new Card {
                        id = id, runtimeId=runtimeId, guideName=name, guideDescription=rules, guideIcon=icon,
                        name = skill?.name ?? name, skill = skill, icon = icon,
                        description = detail, origin = origin, guideOrigin = origin
                    };
                }
            }
        }

        /// The route on keys 7-9: the open route in play, the player's pick (技能配置) in the camp trial.
        internal int MainRoute => Limited ? SkillLoadout.OpenRoute(hero) : SkillLoadout.PracticeRoute(hero);

        /// The card on row slot `slot` (SkillLoadout.Locate), or null when the slot has nothing. In play a move that
        /// opens but is not learned yet keeps its card, without a skill (drawn greyed).
        internal Card At(int slot)
        {
            var growth = Limited && kit.UsesRunSkills ? kit.RunGrowth : null;
            if (!SkillLoadout.Locate(hero, slot, MainRoute, growth, out int route, out int stage)) return null;
            if (growth != null && !SkillLoadout.Playable(hero, route, stage)) return null;
            return authored[route * Stages.Length + stage];
        }

        internal void RefreshCamp()
        {
            if (!Limited) return;
            var equipped=kit.Skills;
            var unlocked=LanProgress.UnlockedSkills;
            bool equippedChanged=UpdateSnapshot(lastEquipped,equipped);
            bool unlockedChanged=UpdateSnapshot(lastUnlocked,unlocked);
            if (haveBindings && !equippedChanged && !unlockedChanged) return;
            haveBindings=true;
            foreach (var card in authored)
            {
                Skill known=null;
                if(equipped!=null) for(int i=0;i<equipped.Count;i++)
                {
                    var candidate=equipped[i];
                    if(candidate!=null && (candidate.id==card.id || candidate.id==card.runtimeId)) { known=candidate; break; }
                }
                if(known==null && (kit.GuideChoice < 0 || kit.KnowsGuide(card.id)) && LanProgress.HasUnlockedSkill(card.id)) known=kit.PracticeSkill(card.id);
                card.skill=known; card.name=known?.name ?? card.guideName; card.icon=card.guideIcon;
                card.description=known?.desc ?? card.guideDescription; card.origin=card.guideOrigin;
            }
        }

        static bool UpdateSnapshot<T>(List<T> previous, IReadOnlyList<T> current)
        {
            int count=current?.Count ?? 0;
            if(previous.Count==count)
            {
                int i=0;
                while(i<count && EqualityComparer<T>.Default.Equals(previous[i],current[i])) i++;
                if(i==count) return false;
            }
            previous.Clear();
            for(int i=0;i<count;i++) previous.Add(current[i]);
            return true;
        }

        /// Only skills on the row can be cast (direction commands included).
        internal Skill ResolveKnown(string id)
        {
            for (int slot = 0; slot < Slots; slot++)
            {
                var card = At(slot);
                if (card != null && card.id==id && card.skill!=null &&
                    (!Limited || card.skill.id==card.id || card.skill.id==card.runtimeId)) return card.skill;
            }
            return null;
        }
    }
}
