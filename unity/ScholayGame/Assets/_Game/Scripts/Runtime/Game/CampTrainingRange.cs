using UnityEngine;

namespace ScholayGame
{
    /// A practice lane inside the camp. Shots share the same combat and ammo resolution as all other rooms.
    public sealed class CampTrainingRange : MonoBehaviour
    {
        /// The firing line and the row of dummies in the training yard (Camp: pixels of the painting).
        internal static Vector2 Line => Camp.At(4775, 1200);
        static readonly float[] DummyAt = { 4900, 5130, 5360, 5590 };
        internal sealed class Shell
        {
            public int number, pellets, pending, connected, damage;
            public bool critical;

            // the record stays for the dummies' sake; nothing is written on screen (第五张清单删字: the dummies' own
            // flinch, numbers and sounds say what landed)
            public void Hit(CampTrainingDummy dummy, HitEvent hit, bool firstTarget)
            {
                if (firstTarget) connected++;
                damage += hit.damage;
                critical |= hit.crit;
            }
        }

        static CampTrainingRange active;
        LevelDirector level;
        CampTrainingDummy[] dummies;
        internal Shell Latest { get; private set; }
        internal Shell Previous { get; private set; }
        int shots;

        public static void Attach(LevelDirector level)
        {
            if (LanSession.Active || !Camp.Here || !level || !level.Player || level.GetComponent<CampTrainingRange>()) return;
            var range = level.gameObject.AddComponent<CampTrainingRange>();
            range.level = level;
            active = range;
            var area = new GameObject("营地试炼场").transform;
            area.SetParent(level.transform, false);
            range.dummies = new[] {
                Dummy(area, "近靶", 0), Dummy(area, "中靶", 1), Dummy(area, "远靶", 2), Dummy(area, "后靶", 3),
            };
            LanMenu.SetUpPracticeStart(level.Player, range.dummies[0].GetComponent<DepthBody>());
            Color paint = new Color32(245, 214, 146, 215);
            // painted marks (FloorDecals/chalk-line, chalk-tick) laid on the floor in perspective
            FloorDecal.NewZone(area, "射击线", SpriteFactory.Kind.ChalkLine, Line.x, Line.y, .09f, 1.1f, paint, -18);
            FloorDecal.NewZone(area, "站位", SpriteFactory.Kind.ChalkTick, Line.x, Line.y, .26f, .09f, paint, -17);
        }

        static CampTrainingDummy Dummy(Transform area, string label, int i)
        {
            var at = Camp.At(DummyAt[i], 1200);
            return CampTrainingDummy.Spawn(area, label, at.x, at.y, i);
        }

        void OnDestroy() { if (active == this) active = null; }

        static bool InYard(float x) => x > Camp.At(4400, 1200).x && x < Camp.At(6050, 1200).x;

        internal static bool InHeroSwitchZone(PlayerController actor)
        {
            return active && LanMenu.CampPractice != null && !LanSession.Active && actor &&
                active.level.Player == actor && actor.IsAlive && actor.State == PlayerState.Free;
        }

        internal static Shell TrackPellet(ICombatant owner, CharacterDef def, ShotVolley volley)
        {
            if (!active || !ReferenceEquals(owner, active.level.Player) || !InYard(owner.X)) return null;
            var shell = volley?.rangeShell;
            if (shell == null)
            {
                shell = new Shell { number = ++active.shots, pellets = def.pellets };
                if (volley != null) volley.rangeShell = shell;
                active.Previous = active.Latest;
                active.Latest = shell;
            }
            shell.pending++;
            return shell;
        }
    }
}
