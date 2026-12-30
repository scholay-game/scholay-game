using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// When the story plays (the script page, StoryScript): a playthrough's opening in camp, the room between two chapters,
    /// before and after the finals, and the camp's meerkats.
    public partial class LevelDirector
    {
        static bool StoryRun(CampaignState s) => s.playthrough >= 1 && s.playthrough <= Campaign.Playthroughs;

        StoryStroll stroll;
        internal StoryStroll Stroll => stroll;
        Vector2? storyLadder;   // where the scene of this room has its 云梯: the way out hangs there

        /// A scene of the script that is still to be played in this save; null: played, not written, or the camp trial.
        StoryScene ToTell(string id)
        {
            if (!Story || LanMenu.CampPractice != null || CampaignState.Current.Seen(id)) return null;
            var scene = StoryScript.Main ? StoryScript.Main.Scene(id) : null;
            return scene != null && scene.rows.Length > 0 ? scene : null;
        }

        /// Queue a scene, once per save: it counts as played when it is over (leaving in the middle plays it again). `stay`:
        /// the players stay in this room afterwards, each hero where the scene leaves it, and climb out by themselves.
        bool Tell(string id, bool stay = false)
        {
            if (ToTell(id) is not { } scene) return false;
            Story.Play(scene, stay ? WayOutRow(scene) : -1, theatre =>
            {
                CampaignState.Current.MarkSeen(id);
                if (stay && theatre) Settle(theatre);
                if (Story.FadeAlpha > 0f) Story.FadeTo(0f, .6f);
            });
            return true;
        }

        /// The row where the script has the party climb away: from there on it is the players' own (a gift may lie in the
        /// room, the quay has its fish).
        static int WayOutRow(StoryScene scene)
        {
            int n = scene.rows.Length;
            while (n > 0 && scene.rows[n - 1] is var r && (r.type == "shot" && r.what == "black" || r.type == "act" && r.what is "ladder" ||
                r.type == "act" && r.what is "walk" or "run" && r.target == LadderName(scene) && StoryTheatre.IsHero(r.Who) || r.type == "sound" && r.what.Contains("ladder"))) n--;
            return n;
        }

        /// The crates and gear on the floor.
        internal Transform Loot => gearField ? gearField.transform : null;

        static string LadderName(StoryScene scene)
        {
            foreach (var r in scene.rows) if (r.type == "act" && r.what == "ladder" && StoryTheatre.IsHero(r.Who)) return r.target;
            return "云梯";
        }

        /// The scene is over and the room goes on: the heroes stand where their doubles stood, whoever else is there stays.
        void Settle(StoryTheatre theatre)
        {
            if (theatre.LadderAt(out var ladder)) storyLadder = ladder;
            if (lan && !LanSession.IsHost) return;
            foreach (var h in Heroes)
                if (h && h.gameObject.activeInHierarchy && h.IsAlive && theatre.StandsAt(h.Def.id) is { } at) h.Teleport(at.x, at.y, 1f);
            foreach (var pair in bystanders)
                if (pair.Value && pair.Value.TryGetComponent<DepthBody>(out var body) && theatre.StandsAt(CharacterDef.Roster[pair.Key].id) is { } spot)
                {
                    if (pair.Value.TryGetComponent<NpcWalk>(out var walk)) Destroy(walk);
                    body.x = spot.x; body.depth = spot.y;
                }
            foreach (var one in theatre.WhoStays()) Stay(one);
            if (LeavesByLadder && !spoils && storyLadder is { } way) HangWayUp(way);   // a boss's: once the chests are down (TickWayUp)
            SnapCamera();
        }

        void Stay(StoryTheatre.Staying one)
        {
            var npc = SpawnNpc(one.look, one.at.x, one.at.y, Resident.None);
            Face(npc, one.side);
            var body = npc.GetComponent<DepthBody>();
            body.height = one.height;
            if (one.height > 0f) body.shadow.gameObject.SetActive(false);   // up on a bed
            if (one.held) npc.GetComponent<NpcIdle>().Perform(one.held, stay: true, atEnd: true);
        }

        /// This machine shows another room for a scene (or its own again), the painting only. False: that room is not painted.
        internal bool ShowStoryRoom(string room)
        {
            var art = assets ? assets.Room(room) : null;
            if (!art || !art.HasArt || !backdrop) { Debug.Log("[Story] no room " + room + " yet"); return false; }
            RoomSpace.Use(art);
            Destroy(backdrop.gameObject);
            backdrop = new GameObject("背景").transform;
            backdrop.SetParent(world, false);
            var painted = PaintedRoom.Build(art, backdrop, ExitX);
            parallax = painted.parallax; door = painted.doorLamp;
            if (Cleared && door && !LeavesByLadder) door.color = new Color32(0x7F, 0xE0, 0xC8, 0xFF);
            if (wayUp) wayUp.gameObject.SetActive(room == CurrentRoom);
            return true;
        }

        // ---------------------------------------------------------------- camp

        /// Camp: the playthrough's opening (1-0, 2-0, 3-0) on its first visit, and the meerkats.
        void BeginCampStory()
        {
            var s = CampaignState.Current;
            bool departing = s.chapter == 0 && s.nextChapter == 1 && !s.restingAtCamp;
            if (StoryRun(s) && departing) Tell($"{s.playthrough}-0");

            var lookout = OpenCampPeople();
            var scout = SpawnNpc("meerkat", Camp.Sentry.x, Camp.Sentry.y, Resident.Scout);   // at the big gate
            SpawnNpc(CampChief.Prefix, Camp.Chief.x, Camp.Chief.y, Resident.Chief);   // 营地升级 (肖莱币)
            // the children brought home stay around the heroes: two from the infirmary (1-1), the third from the institute (1-3)
            int kids = s.Seen("1-3") || s.Seen("1-T1") || s.playthrough > 1 ? 3 : s.Seen("1-1") ? 2 : 0;
                for (int i = 0; i < kids; i++)
                {
                    var kid = SpawnNpc($"meerkatkit{i + 1}", Camp.Den(i).x, Camp.Den(i).y, Resident.None);
                    if (!kid) continue;
                    if (kid.TryGetComponent<NpcIdle>(out var pup)) pup.SetWalkClip(assets.Clip($"meerkatkit{i + 1}-run"));
                    float angle = i * 2.1f;
                    Follow(kid, () => new Vector2(Mathf.Cos(Time.time * .7f + angle) * 1.6f, Mathf.Sin(Time.time * .7f + angle) * .6f), 0.35f, 2.6f, home: Camp.Den(i));
                }
            // setting out for the last time, the whole tribe walks the heroes to the edge of the camp (3-0)
            if (s.playthrough == 3 && departing)
            {
                Follow(lookout, () => new Vector2(-1.6f, .5f), 0.6f, 3f);
                Follow(scout, () => new Vector2(-2.4f, -.4f), 0.6f, 3f);
            }
            PlaceBystanders(Gathering.Camp);
        }

        GameObject campLookout, campTrader;

        /// The people who come with a part of the camp: the trader behind the market's counter (level 2), the sentry on the
        /// lookout's ledge (level 5). Again when the chief has sold a level. Co-op: by the host's camp.
        internal GameObject OpenCampPeople()
        {
            if (!campTrader && CampLevels.Open("I")) campTrader = SpawnNpc("meerkat", Camp.Trader.x, Camp.Trader.y, Resident.None);
            if (!campLookout && CampLevels.Open("D")) campLookout = SpawnNpc("meerkat", Camp.Lookout.x, Camp.Lookout.y);
            return campLookout;
        }

        const float KidsFollow = 14f;

        /// Make a story NPC keep near the nearest hero (offset in x and depth).
        void Follow(GameObject npc, Func<Vector2> offset, float stopWithin, float speed, Vector2? home = null)
        {
            if (!npc) return;
            var walk = npc.AddComponent<NpcWalk>();
            var body = npc.GetComponent<DepthBody>();
            walk.Speed = speed; walk.StopWithin = stopWithin;
            walk.Target = () =>
            {
                var hero = NearestHero(body.x, body.depth);
                // the children play at their den and only run along with a hero who comes by
                if (home is Vector2 den && (!hero || (new Vector2(hero.X, hero.Depth) - den).sqrMagnitude > KidsFollow * KidsFollow)) return den;
                if (!hero) return new Vector2(body.x, body.depth);
                var o = offset();
                float x = hero.X + o.x;
                if (x < PlayerMinX || x > PlayerMaxX) x = hero.X - o.x;   // no room on that side: on the other, not on top of one another
                return new Vector2(Mathf.Clamp(x, PlayerMinX, PlayerMaxX), hero.Depth + o.y);
            };
        }

        /// What a camp meerkat says: sounds only (StoryScript.chatter). From the second journey on the lookout
        /// hands over an old newspaper first.
        internal static string MeerkatWords(Resident role, int line, int seed)
        {
            var chatter = StoryScript.Main ? StoryScript.Main.chatter : null;
            string sound = chatter != null && chatter.Length > 0 ? chatter[Mathf.Abs(seed + (int)role * 7 + line * 3) % chatter.Length] : "吱！";
            bool paper = (role == Resident.Lookout || role == Resident.Scout && !CampLevels.Open("D")) && line == 0 && CampaignState.Current.playthrough >= 2;
            return paper ? "（递过来一张旧报纸）" + sound : sound;
        }

        // ---------------------------------------------------------------- combat rooms

        /// Entering a combat room: the hidden area's sound, the finals' opening scenes.
        void BeginRoomStory()
        {
            var s = CampaignState.Current;
            if (Node.kind == NodeKind.Normal && (s.UsesMaze ? Node.cell == s.MazeEntry && !Node.revisit : s.step == 0) && s.InHiddenArea(Node.chapter))
                GameAudio.Play(GameAudio.Cue.UiPage);   // no banner (第五张清单): the scope's question mark is a door now, a page turns
            if (Node.kind == NodeKind.Final)
            {   // whoever is not in the party came along and stands behind it, for the final's scenes
                BeginFinalStory();
                PlaceBystanders(Gathering.Entrance);
            }
        }

        /// The room's last enemy fell. The scenes that follow a boss in its own room: chapter 6's of the second journey, the
        /// hidden area's of the third, the ape knight's, and the tapir's, which leads into the ending.
        void ClearedStory()
        {
            var s = CampaignState.Current;
            if (Completed || !StoryRun(s)) return;
            if (Node.kind == NodeKind.Boss && Node.chapter != null)
            {
                s.MarkSeen($"{s.playthrough}-C{Node.chapter.number}");   // how far this journey has come (FurthestChapter, the city map)
                if (s.playthrough == 2 && Node.chapter.number == 6) Walk("2-6");
                else if (s.playthrough == 3 && Node.chapter.number == 4 && ToTell("3-4") != null) { Falls(); Tell("3-4", stay: true); }
            }
            if (Node.kind != NodeKind.Final) return;
            switch (FinalScene())
            {
                case "1-F" when ToTell("1-F") != null && !(CampaignBoss && CampaignBoss.Held): LigerAsleep(); break;       // left in the middle of it
                case "3-F" when ToTell("3-F-2") != null && !(CampaignBoss && CampaignBoss.Held): Tell("3-F-2"); Leave("to the hidden lab"); break;
                case "2-F" when ToTell("2-F-2") != null: Falls(); Tell("2-F-2", stay: true); break;
                case "3-H":
                    if (ToTell("3-E") == null) break;
                    Falls(); Tell("3-H-2"); Tell("3-E");
                    Leave("the end");
                    break;
            }
        }

        /// The fallen boss is seen for a moment, then the picture goes dark for the scene.
        void Falls()
        {
            Story.Then(() => { }, 1.5f, "fallen");
            Story.Then(() => Story.FadeTo(1f, .5f), .6f, "dark");
        }

        void Leave(string label)
        {
            Story.Then(() => Story.FadeTo(1f, .7f), .8f);
            Story.Then(FinishRoomNow, 2f, label);
        }

        /// 边走边说: the scene goes on around the players while they walk (StoryStroll).
        void Walk(string id)
        {
            if (ToTell(id) is { } scene && (!lan || LanSession.IsHost)) stroll = StoryStroll.Begin(this, scene);
        }
        /// A co-op guest: the host's stroll is at this row (null: none).
        internal void FollowStroll(string key)
        {
            if (stroll) { stroll.Remote(key); return; }
            int cut = string.IsNullOrEmpty(key) ? -1 : key.IndexOf('#');
            if (cut < 0 || !StoryScript.Main || StoryScript.Main.Scene(key.Substring(0, cut)) is not { } scene) return;
            stroll = StoryStroll.Begin(this, scene);
            stroll.Remote(key);
        }

        // ---------------------------------------------------------------- finals

        /// The scene of this room's playthrough final: "1-F", "2-F", "3-F", or "3-H" for the hidden fight.
        string FinalScene()
        {
            var s = CampaignState.Current;
            if (Node.kind != NodeKind.Final || !StoryRun(s)) return null;
            return s.chapter == 8 ? "3-H" : $"{s.playthrough}-F";
        }

        /// What comes before the fight: the classroom behind chapter 6 (1-6, 3-6), then the final's own first scene.
        void BeginFinalStory()
        {
            string id = FinalScene();
            if (id == null || !CampaignBoss) return;
            // the liger and the mandrill do not simply die: their fights end in a scene (BossHeld)
            if (id == "1-F" && ToTell("1-F") != null || id == "3-F") CampaignBoss.OnHeld = BossHeld;
            switch (id)
            {
                case "1-F": Tell("1-6"); break;
                case "2-F": Tell("2-F-1"); break;
                case "3-F": JoinAtDoor(); Tell("3-6"); Tell("3-F-1"); break;
                case "3-H": Tell("3-H-1"); break;
            }
        }

        /// 3-F: Buck and Yami have to see this one through. Whoever of the two is not in the party fights along as a
        /// companion when alone; in co-op (no computer allies there) the two stand behind the party (PlaceBystanders).
        void JoinAtDoor()
        {
            if (lan) return;
            foreach (int index in new[] { 1, 2 }) if (!InParty(index)) AddSoloCompanion(index);
        }

        void BossHeld(Enemy boss)
        {
            if (FinalScene() == "1-F") LigerRises(boss);
            else MandrillFalls(boss);
        }

        /// 1-F: the liger is down but not dead. The fight counts as won; the room ends with the scene (on to the next
        /// journey's camp).
        void LigerRises(Enemy boss)
        {
            if (!lan) LanProgress.AwardSoloRoom(Player, CampaignState.Current);
            else if (LanSession.IsHost) lan.RoomCleared();
            LigerAsleep();
        }

        void LigerAsleep()
        {
            Falls();
            Tell("1-F");
            Leave("home");
        }

        /// 3-F: the mandrill goes down still breathing; what is said there ends it, and the party goes on to the hidden fight.
        void MandrillFalls(Enemy boss)
        {
            if (ToTell("3-F-2") == null)
            {   // a rematch after the ending
                boss.Release();
                OpenExit();
                Story.Then(FinishRoomNow, 2f, "to the hidden lab");
                return;
            }
            Falls();
            Tell("3-F-2");
            Story.Then(() => Story.FadeTo(1f, .5f), .6f);
            Story.Then(boss.Release, 1.2f, "thud");
            Story.Then(FinishRoomNow, 2f, "to the hidden lab");
        }

        /// The story moves the heroes on (a final's last scene): on to the next room as if they had walked out.
        void FinishRoomNow()
        {
            if (Completed) return;
            if (Story) Story.FadeTo(1f, .4f);
            if (lan)
            {   // a save that cannot move on yet leaves the room open: climbing the ladder (WayUp) retries it
                if (LanSession.IsHost && !lan.AdvanceNow()) { Story.FadeTo(0f, .4f); OpenExit(); }
                return;
            }
            Completed = true;
            CampaignState.Current.Advance();
            advanceIn = 0.5f;
        }

        // ---------------------------------------------------------------- interludes

        /// The room between two chapters: no enemies, the exit open, and the scene of the chapter just won ("1-1" ... "3-5").
        /// Up by the ladder that hangs there afterwards (WayUp).
        void BeginInterlude()
        {
            var s = CampaignState.Current;
            OpenExit();
            string id = $"{s.playthrough}-{Node.chapter.number}";
            var scene = StoryRun(s) ? ToTell(id) : null;
            PlaceBystanders(Gathering.Entrance, walkIn: !lan && (scene == null || scene.walk));
            if (scene == null) StillHere(id);
            else if (scene.walk) Walk(id);
            else Tell(id, stay: true);
        }

        /// The stopped scene of this room begins at once: nobody comes down the ladder before it (its own people do).
        bool SceneWaits => Node.kind == NodeKind.Interlude && StoryRun(CampaignState.Current) &&
            StoryScript.Main && StoryScript.Main.Scene($"{CampaignState.Current.playthrough}-{Node.chapter.number}") is { walk: false } scene && !CampaignState.Current.Seen(scene.id);

        /// Back in a room whose scene was played (a save picked up again): whoever stayed there stands there.
        void StillHere(string id)
        {
            var scene = StoryRun(CampaignState.Current) && StoryScript.Main ? StoryScript.Main.Scene(id) : null;
            if (scene == null || scene.walk || scene.places.Length != 1 || lan && !LanSession.IsHost) return;
            var theatre = StoryTheatre.Raise(this, Story, scene);
            int until = WayOutRow(scene);
            foreach (int row in scene.Beats) if (row < until) theatre.Run(row, true);
            if (theatre.LadderAt(out var ladder)) storyLadder = ladder;
            foreach (var one in theatre.WhoStays()) Stay(one);
            theatre.gameObject.SetActive(false);
            Destroy(theatre.gameObject);
        }
    }
}
