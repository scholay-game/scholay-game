#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;

namespace ScholayGame
{
    /// Pure checks of the one-row skill layout (SkillLoadout) against 职业与流派「局内」. Run by
    /// EditorTools.SkillRowRegression; needs no scene.
    public static class SkillRowCheck
    {
        static readonly (string hero, int open)[] OpenRoutes = { ("rhino", 5), ("gorilla", 4), ("giraffe", 2), ("zebra", 1) };

        /// Returns the number of failed checks; every result goes to log.
        public static int Run(Action<string> log)
        {
            int failures = 0;
            void Check(bool ok, string label)
            {
                if (!ok) failures++;
                log((ok ? "PASS " : "FAIL ") + label);
            }

            Check(SkillLoadout.Route(2, 4) == 2 && SkillLoadout.Stage(2) == 0 && SkillLoadout.Route(6, 4) == 4 &&
                SkillLoadout.Stage(6) == 1 && SkillLoadout.Stage(7) == 2 && SkillLoadout.Stage(8) == 3,
                "keys 1-6 are the six cores, keys 7-9 the main route's A, B and ultimate");
            foreach (var (hero, open) in OpenRoutes)
            {
                string Id(int route, int stage) => PracticeSkillBook.GuideId(hero, route, stage);
                bool guide = true;
                for (int route = 0; route < SkillLoadout.Cores; route++) guide &= PracticeSkillBook.RouteEntry(hero, route) != null;
                Check(guide, hero + ": all six routes are in the field guide");
                Check(SkillLoadout.OpenRoute(hero) == open, hero + ": open route is " + Id(open, 0).Replace(".core", ""));

                var row = new string[SkillLoadout.Count];
                RhinoSpecialization.Fill(row, RhinoSpecialization.Modern, hero, Id);
                bool cores = true, empty = true;
                for (int i = 0; i < SkillLoadout.Cores; i++) cores &= row[i] == Id(i, 0);
                for (int i = SkillLoadout.Cores; i < row.Length; i++) empty &= row[i] == null;
                Check(cores && empty, hero + ": a fresh study shows the six cores on 1-6 and leaves 7-9 empty");

                int other = (open + 1) % SkillLoadout.Cores, learned = RhinoSpecialization.Modern;
                for (int stage = 1; stage <= 3; stage++)
                    learned = RhinoSpecialization.Learn(RhinoSpecialization.Learn(learned, open, stage), other, stage);
                RhinoSpecialization.Fill(row, learned, hero, Id);
                Check(row[6] == Id(open, 1) && row[7] == Id(open, 2) && row[8] == Id(open, 3),
                    hero + ": learned open-route A, B and ultimate fill 7-9");
                bool hidden = !RhinoSpecialization.Includes(learned, hero, other, 1) && !RhinoSpecialization.Includes(learned, hero, other, 3);
                foreach (var id in row) hidden &= id == null || id.EndsWith(".core") || id.StartsWith(Id(open, 0).Replace(".core", "."));
                Check(hidden, hero + ": another route's learned A, B and ultimate stay hidden");
                Check(SkillLoadout.Playable(hero, other, 0) && !SkillLoadout.Playable(hero, other, 2) && SkillLoadout.Playable(hero, open, 3),
                    hero + ": every core plays; later stages only on the open route");
            }
            return failures;
        }
    }
}
#endif
