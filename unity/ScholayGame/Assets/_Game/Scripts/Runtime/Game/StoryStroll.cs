using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 边走边说: a scene that goes on around the players while they keep walking. Its other people stand in the room
    /// (StoryTheatre), what the four say floats over their heads, line after line; a row that has `near` waits until a hero
    /// has come as far as that. The one player's machine or the co-op host turns the rows; guests follow by the row's key (world.phase).
    /// Whoever of the four nobody plays walks along. Nothing here stops anybody: the ladder hangs once a hero is at the
    /// scene's last place, said or not.
    internal sealed class StoryStroll : MonoBehaviour
    {
        const float Near = 3.4f;

        LevelDirector level;
        StoryTheatre theatre;
        StoryScene scene;
        int at = -1, until;          // index into the scene's beats
        float left, since, reached = float.MinValue;
        string speaker, words;
        bool following, over;

        internal static StoryStroll Begin(LevelDirector level, StoryScene scene)
        {
            var theatre = StoryTheatre.Raise(level, level.Story, scene, stroll: true);
            var s = theatre.gameObject.AddComponent<StoryStroll>();
            s.level = level; s.theatre = theatre; s.scene = scene;
            s.until = scene.rows.Length;
            while (s.until > 0 && scene.rows[s.until - 1] is var r && (r.type is "shot" or "sound" || r.type == "act" && r.what is "ladder" or "door-in" or "walk")) s.until--;
            s.left = 1.2f;
            return s;
        }

        static bool Drives => !LanSession.Active || LanSession.IsHost;
        /// The row on, for the guests: "2-1#14"; the scene's id alone before its first row.
        internal string Key => scene.id + "#" + (at < 0 ? -1 : at < scene.Beats.Length ? scene.Beats[at] : scene.rows.Length);
        internal string SceneId => scene.id;
        internal string Saying => words;
        internal bool Over => over;
        internal StoryTheatre Theatre => theatre;
        internal Vector2? Ladder => theatre.LadderAt(out var spot) ? spot : null;

        /// The way out may open: all is said, or a hero has walked up to where the scene ends (its ladder, or the room's door where it has none).
        internal bool AtEnd => over || since > 2f && SomebodyAt(Ladder?.x ?? LevelDirector.ExitX);
        /// Nothing is said until a hero has walked on (`near`): what else the room has to give need not wait for that.
        internal bool Waits { get; private set; }

        bool SomebodyAt(float x)
        {
            foreach (var h in level.Heroes)
                if (h && h.gameObject.activeInHierarchy && h.IsAlive && Mathf.Abs(h.X - x) < Near) return true;
            return false;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .1f);
            if (LoadingScreen.Dark || LanMenu.SoloPaused) return;
            since += dt;
            foreach (var h in level.Heroes) if (h && h.gameObject.activeInHierarchy && h.IsAlive) reached = Mathf.Max(reached, h.X);
            if (!following && Drives && level.CompanionsStand) { following = true; level.WalkAlong(); }
            if ((left -= dt) > 0f) return;
            if (words != null) { words = null; left = .25f; return; }
            if (!Drives || over || theatre.Busy) return;
            int next = at + 1;
            if (next >= scene.Beats.Length || scene.Beats[next] >= until)
            {
                over = true; at = scene.Beats.Length;
                CampaignState.Current.MarkSeen(scene.id);
                return;
            }
            var row = scene.rows[scene.Beats[next]];
            Waits = StoryStage.AutoAdvanceSeconds <= 0f && !string.IsNullOrEmpty(row.near) && theatre.Find(row.near, out var spot) && reached < Mathf.Min(spot.x, Ladder?.x ?? spot.x) - Near;   // nobody has to walk past the ladder to hear them
            if (Waits) return;
            Turn(next);
        }

        void Turn(int beat)
        {
            at = beat;
            int row = scene.Beats[beat];
            theatre.Run(row, false);
            for (int i = row; i < scene.BeatEnd(row); i++)
                if (scene.rows[i].type == "line")
                {
                    speaker = scene.rows[i].Who; words = scene.rows[i].text;
                    left = StoryStage.AutoAdvanceSeconds > 0f ? StoryStage.AutoAdvanceSeconds : Mathf.Clamp(1.4f + words.Length * .12f, 2.2f, 7.5f);
                    StoryStage.Log.Add(scene.id + "#" + row);
                }
        }

        /// A guest: the host is at this row.
        internal void Remote(string key)
        {
            if (string.IsNullOrEmpty(key) || !key.StartsWith(scene.id + "#")) return;
            if (!int.TryParse(key.Substring(scene.id.Length + 1), out int row)) return;
            for (int i = at + 1; i < scene.Beats.Length && scene.Beats[i] <= row; i++)
                if (scene.Beats[i] == row) { words = null; Turn(i); }
                else { at = i; theatre.Run(scene.Beats[i], true); }
        }

        /// Whose head the words float over on this machine.
        internal DepthBody Body()
        {
            if (theatre.One(speaker) is { off: false } p) return p.body;
            int index = CharacterDef.Roster.FindIndex(d => d.id == speaker);
            return index < 0 ? null : LanSession.Active && !LanSession.IsHost ? LanWorld.HeroBody(level, index) : level.HeroBody(index);
        }

        void OnGUI()
        {
            if (words == null || LanMenu.BlocksInput || !Camera.main || Body() is not { } body || !body) return;
            var head = body.GroundPoint + Vector3.up * (body.height + 2.35f * DepthBody.Scale(body.depth));
            StonePlate.Say(Camera.main.WorldToScreenPoint(head), words, 460f, 20);
        }
    }

    public partial class LevelDirector
    {
        /// Whoever comes down a ladder of its own is down.
        internal bool CompanionsStand => !companionsDown;

        /// The heroes nobody plays keep near the players through this room.
        internal void WalkAlong()
        {
            int n = 0;
            foreach (var npc in bystanders.Values)
            {
                if (!npc) continue;
                if (npc.TryGetComponent<NpcWalk>(out var was)) Destroy(was);
                int k = n++;
                Follow(npc, () => new Vector2(-1.5f - k * 1.05f, k % 2 == 0 ? .55f : -.5f), .5f, 4.2f);
            }
        }

        /// Roster hero `index` in this room: played, a companion, or standing by.
        internal DepthBody HeroBody(int index)
        {
            foreach (var h in Heroes) if (h && h.gameObject.activeInHierarchy && h.CharIndex == index) return h.Body;
            return bystanders.TryGetValue(index, out var npc) && npc ? npc.GetComponent<DepthBody>() : null;
        }
    }
}
