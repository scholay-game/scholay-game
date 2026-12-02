using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// A practice lane inside the camp. Shots share the same combat and ammo resolution as all other rooms.
    public sealed class CampTrainingRange : MonoBehaviour
    {
        public const float LineX = -6f;
        internal sealed class Shell
        {
            public int number, pellets, pending, connected, damage;
            public bool critical;
            public string unit;
            readonly HashSet<CampTrainingDummy> seen = new();
            string targets;
            bool pierced;

            public void Hit(CampTrainingDummy dummy, HitEvent hit, bool firstTarget)
            {
                if (firstTarget) connected++;
                damage += hit.damage;
                critical |= hit.crit;
                if (!firstTarget && hit.chargePower > 1f) pierced = true;
                if (seen.Add(dummy)) targets = targets == null ? dummy.Label : targets + "、" + dummy.Label;
            }

            public string Describe()
            {
                if (connected == 0) return $"第 {number} {unit}    {(pending > 0 ? "飞行中" : "脱靶")}    0/{pellets} 命中";
                return $"第 {number} {unit}    {targets}{(pierced ? " · 贯穿" : "")}    {connected}/{pellets} 命中    {damage} 伤害" + (critical ? "  暴击!" : "");
            }
        }

        static CampTrainingRange active;
        LevelDirector level;
        CampTrainingDummy[] dummies;
        internal Shell Latest { get; private set; }
        internal Shell Previous { get; private set; }
        int shots;
        GUIStyle title, text;

        public static void Attach(LevelDirector level)
        {
            if (LanSession.Active || !level || !level.Player || level.GetComponent<CampTrainingRange>()) return;
            var range = level.gameObject.AddComponent<CampTrainingRange>();
            range.level = level;
            active = range;
            var area = new GameObject("营地试炼场").transform;
            area.SetParent(level.transform, false);
            range.dummies = new[] {
                CampTrainingDummy.Spawn(area, "近靶", -3.25f, DepthBody.Stretch(1.2f)),
                CampTrainingDummy.Spawn(area, "中靶", -1f, DepthBody.Stretch(.15f)),
                CampTrainingDummy.Spawn(area, "远靶", 1.5f, DepthBody.Stretch(2.75f)),
                CampTrainingDummy.Spawn(area, "后靶", .4f, DepthBody.Stretch(1.2f)),
            };
            LanMenu.SetUpPracticeStart(level.Player, range.dummies[0].GetComponent<DepthBody>());
            Color paint = new Color32(245, 214, 146, 215);
            WorldUtil.Rect(area, "射击线", Floor.Point(LineX, DepthBody.MaxDepth / 2f), new Vector2(.045f, DepthBody.MaxDepth * DepthBody.DepthToScreen + .05f), paint, -18);
            foreach (var dummy in range.dummies)
            {
                float depth = dummy.GetComponent<DepthBody>().depth;
                WorldUtil.Rect(area, dummy.Label + "站位", Floor.Point(LineX, depth), new Vector2(.48f, .06f), paint, -17);
            }
        }

        void OnDestroy() { if (active == this) active = null; }

        internal static bool InHeroSwitchZone(PlayerController actor)
        {
            return active && LanMenu.CampPractice != null && !LanSession.Active && actor &&
                active.level.Player == actor && actor.IsAlive && actor.State == PlayerState.Free &&
                (actor.X <= LineX || Mathf.Approximately(actor.X, LineX));
        }

        internal static Shell TrackPellet(ICombatant owner, CharacterDef def, ShotVolley volley)
        {
            if (!active || !ReferenceEquals(owner, active.level.Player) || owner.X > 8f) return null;
            var shell = volley?.rangeShell;
            if (shell == null)
            {
                shell = new Shell { number = ++active.shots, pellets = def.pellets,
                                    unit = def.ThrowsBall ? "投" : def.blunderbuss ? "枪" : "击" };
                if (volley != null) volley.rangeShell = shell;
                active.Previous = active.Latest;
                active.Latest = shell;
            }
            shell.pending++;
            return shell;
        }

        void OnGUI()
        {
            if (!level || !level.Player || level.Player.X > 8f || (level.Story && level.Story.Showing) || LanMenu.SoloPaused) return;
            if (title == null)
            {
                text = new GUIStyle(GUI.skin.label) { font = LanWorld.HudFont, fontSize = 15, alignment = TextAnchor.MiddleLeft };
                title = new GUIStyle(text) { fontSize = 18, fontStyle = FontStyle.Bold };
                title.normal.textColor = new Color32(252, 217, 151, 255);
            }
            var cam = Camera.main;
            if (!cam) return;
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            // The existing controls strip occupies the bottom 52 of the 1080 HUD reference pixels.
            // Keep both shot records immediately above it, clear of the camp exit and skill descriptions.
            string first = Latest?.Describe() ?? "营地试炼场";
            string aim = level.Player.Def.ThrowsBall ? "K 近战   按住 J 再松开，蓄力球可贯穿近靶和后靶" : "K 近战   按住 J 再松开，可贯穿近靶和后靶";
            string second = Previous?.Describe() ?? (Latest == null || level.Player.Def.Unlimited ? aim : "弹仓打空后，继续按 J 换弹。");
            var firstStyle = Latest == null ? title : text;
            float widest = Mathf.Max(firstStyle.CalcSize(new GUIContent(first)).x, text.CalcSize(new GUIContent(second)).x);
            var panel = new Rect(20, Screen.height / scale - 96, widest + 24, 54);
            Shade(panel);
            GUI.Label(new Rect(panel.x + 12, panel.y + 3, widest + 1, 24), first, firstStyle);
            GUI.Label(new Rect(panel.x + 12, panel.y + 27, widest + 1, 24), second, text);
            GUI.matrix = old;
        }

        static void Shade(Rect rect)
        {
            GUI.Box(rect, GUIContent.none, UiSkin.GuiBox);
        }
    }
}
