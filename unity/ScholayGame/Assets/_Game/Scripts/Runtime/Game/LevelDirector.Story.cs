using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// When the story plays (planning/剧情脚本.md, StoryScript): a playthrough's opening in camp, the chapter card after
    /// each chapter boss, the interlude room between chapters, and the camp's meerkats.
    public partial class LevelDirector
    {
        static bool StoryRun(CampaignState s) => s.playthrough >= 1 && s.playthrough <= Campaign.Playthroughs;

        /// Queue one segment of a scene ("" = its unnamed segment), once per save. False if it was played already,
        /// does not exist, or this is the camp trial. `include` decides the conditional lines (the door joiners);
        /// `beforeShot(segment, shot)` may queue actions ahead of a shot's first page (a boss getting up, darts).
        internal bool PlayScene(string sceneId, string key = "", Func<StoryLine, bool> include = null,
                                Action<int, int> beforeShot = null, bool markAfterPlayback = false)
        {
            if (!Story || LanMenu.CampPractice != null) return false;
            var campaign = CampaignState.Current;
            string seen = key == "" ? sceneId : sceneId + "/" + key;
            if (campaign.Seen(seen)) return false;
            var pages = StoryPage.Build(sceneId, key, include);
            if (pages.Count == 0) return false;
            if (!markAfterPlayback) campaign.MarkSeen(seen);
            int segment = -1, shot = -1;
            foreach (var page in pages)
            {
                if (page.segment != segment || page.shot != shot)
                {
                    segment = page.segment; shot = page.shot;
                    beforeShot?.Invoke(segment, shot);
                }
                Story.Play(new[] { page });
            }
            if (markAfterPlayback) Story.Then(() => campaign.MarkSeen(seen));
            return true;
        }

        // ---------------------------------------------------------------- camp

        /// Camp: the playthrough's opening (1-0, 2-0, 3-0) on its first visit, and the meerkats.
        void BeginCampStory()
        {
            var s = CampaignState.Current;
            bool departing = s.chapter == 0 && s.nextChapter == 1 && !s.restingAtCamp;
            if (StoryRun(s) && departing) PlayScene($"{s.playthrough}-0", markAfterPlayback: true);

            var lookout = SpawnNpc("meerkat", 3.5f, DepthBody.Stretch(2.6f));
            var scout = SpawnNpc("meerkat", 5.2f, DepthBody.Stretch(2.0f), Resident.Scout);
            // the three children brought home from the school's infirmary (1-T1) stay around the heroes
            if (s.Seen("1-T1"))
                for (int i = 0; i < 3; i++)
                {
                    var kid = SpawnNpc("meerkat", -3.5f + i * 0.9f, DepthBody.Stretch(0.7f + i * 0.5f), Resident.None);
                    if (!kid) continue;
                    kid.transform.localScale = Vector3.one * 0.6f;
                    float angle = i * 2.1f;
                    Follow(kid, () => new Vector2(Mathf.Cos(Time.time * .7f + angle) * 1.6f, Mathf.Sin(Time.time * .7f + angle) * .6f), 0.35f, 2.6f);
                }
            // setting out for the last time, the whole tribe walks the heroes to the edge of the camp (3-0)
            if (s.playthrough == 3 && departing)
            {
                Follow(lookout, () => new Vector2(-1.6f, .5f), 0.6f, 3f);
                Follow(scout, () => new Vector2(-2.4f, -.4f), 0.6f, 3f);
            }
        }

        /// Make a story NPC keep near the nearest hero (offset in x and depth).
        void Follow(GameObject npc, Func<Vector2> offset, float stopWithin, float speed)
        {
            if (!npc) return;
            var walk = npc.AddComponent<NpcWalk>();
            var body = npc.GetComponent<DepthBody>();
            walk.Speed = speed; walk.StopWithin = stopWithin;
            walk.Target = () =>
            {
                var hero = NearestHero(body.x, body.depth);
                if (!hero) return new Vector2(body.x, body.depth);
                var o = offset();
                return new Vector2(Mathf.Clamp(hero.X + o.x, PlayerMinX, PlayerMaxX), hero.Depth + o.y);
            };
        }

        /// What a camp meerkat says: sounds only (StoryScript.chatter). From the second journey on the lookout
        /// hands over an old newspaper first.
        internal static string MeerkatWords(Resident role, int line, int seed)
        {
            var chatter = StoryScript.Main ? StoryScript.Main.chatter : null;
            string sound = chatter != null && chatter.Length > 0 ? chatter[Mathf.Abs(seed + (int)role * 7 + line * 3) % chatter.Length] : "吱！";
            bool paper = role == Resident.Lookout && line == 0 && CampaignState.Current.playthrough >= 2;
            return paper ? "（递过来一张旧报纸）" + sound : sound;
        }

        // ---------------------------------------------------------------- combat rooms

        /// Entering a combat room: the hidden area's banner, the finals' opening scenes.
        void BeginRoomStory()
        {
            var s = CampaignState.Current;
            if (Node.kind == NodeKind.Normal && s.step == 0 && s.InHiddenArea(Node.chapter))
                hud.Banner("地图上的问号，变成了一扇门", 3f);
            if (Node.kind == NodeKind.Final) BeginFinalStory();
        }

        /// The room's last enemy fell: a chapter boss leaves behind what the heroes learned (知晓新的事, "1-C3");
        /// the ape knight and the tapir's machine get their after-fight scenes, the tapir's leads into the ending.
        void ClearedStory()
        {
            var s = CampaignState.Current;
            if (Completed || !StoryRun(s)) return;
            if (Node.kind == NodeKind.Boss && Node.chapter != null) PlayScene($"{s.playthrough}-C{Node.chapter.number}");
            if (Node.kind != NodeKind.Final) return;
            string id = FinalScene();
            if (id == "2-F") PlayScene(id, "post");
            else if (id == "3-H")
            {
                PlayScene(id, "post");
                if (PlayScene("3-E")) Story.Then(() => { Story.FadeTo(1f, 1.2f); FinishRoomNow(); }, 2f, "the end");
            }
        }

        // ---------------------------------------------------------------- finals

        /// The scene of this room's playthrough final: "1-F", "2-F", "3-F", or "3-H" for the hidden fight.
        string FinalScene()
        {
            var s = CampaignState.Current;
            if (Node.kind != NodeKind.Final || !StoryRun(s)) return null;
            return s.chapter == 8 ? "3-H" : $"{s.playthrough}-F";
        }

        void BeginFinalStory()
        {
            string id = FinalScene();
            if (id == null || !CampaignBoss) return;
            // the liger and the mandrill do not simply die: their fights end in a scene (BossHeld)
            if ((id == "1-F" && !CampaignState.Current.Seen("1-F/phase")) || id == "3-F")
                CampaignBoss.OnHeld = BossHeld;
            if (id == "3-F")
            {
                var joined = JoinAtDoor();
                if (joined.Count > 0) PlayScene(id, "door", line => joined.Contains(line.speaker));
            }
            PlayScene(id, "pre");
        }

        /// 3-F: Buck and Yami have to see this one through. Whoever of the two is not in the party steps in at the door:
        /// alone, as a companion who fights; in co-op (no computer allies there) as a bystander who only watches.
        List<string> JoinAtDoor()
        {
            var joined = new List<string>();
            foreach (var (index, id) in new[] { (1, "gorilla"), (2, "giraffe") })
            {
                if (Heroes.Exists(h => h && h.CharIndex == index)) continue;
                if (!lan) { if (AddSoloCompanion(index)) joined.Add(id); }
                else if (LanSession.IsHost && SpawnNpc(id, -4.2f + joined.Count * 1.1f, DepthBody.Stretch(2.2f - joined.Count * .5f), Resident.None))
                    joined.Add(id);
            }
            return joined;
        }

        void BossHeld(Enemy boss)
        {
            if (FinalScene() == "1-F") LigerRises(boss);
            else MandrillFalls(boss);
        }

        /// 1-F: the liger gets up again, darts from behind put the heroes to sleep, and they wake in the doctor's
        /// infirmary. The fight counts as won; the room ends with the story (on to the next journey's camp).
        void LigerRises(Enemy boss)
        {
            if (!lan) LanProgress.AwardSoloRoom(Player, CampaignState.Current);
            else if (LanSession.IsHost) lan.RoomCleared();
            PlayScene("1-F", "phase", null, (segment, shot) =>
            {
                if (shot == 0) Story.Then(boss.StandUp, 1.4f, "liger rises");
                else Story.Then(() =>
                {   // four soft hits in the neck; the room darkens from the edges
                    for (int i = 0; i < 4; i++) GameAudio.At(GameAudio.Cue.Shot, Player ? Player.X : 0f, 1.8f + i * .06f, i * .24f);
                    Story.FadeTo(.75f, 2.4f);
                }, 1.6f, "darts");
            });
            Story.Then(() => Story.FadeTo(1f, 1.2f), 1.6f, "asleep");
            PlayScene("1-F", "wake");
            Story.Then(FinishRoomNow, 2f, "home");
        }

        /// 3-F: the mandrill goes down still breathing. After Yami's words Buck ends it in the dark; the achievement card
        /// follows and the party goes on to the hidden lab behind the main switch.
        void MandrillFalls(Enemy boss)
        {
            bool played = PlayScene("3-F", "finish", null, (segment, shot) =>
            {
                if (shot != 2) return;
                Story.Then(() => Story.FadeTo(1f, .6f), .7f, "lights out");
                Story.Then(() => { boss.Release(); GameAudio.At(GameAudio.Cue.BossLand, boss.X, .7f); }, 1f, "thud");
                Story.Then(() => Story.FadeTo(0f, .8f), .8f);
            }, markAfterPlayback: true);
            if (!played)
            {
                // A rematch after reading the ending (including old saves that marked it on the first line).
                boss.Release();
                OpenExit();
            }
            if (StoryScript.Main)
                foreach (var a in StoryScript.Main.achievements)
                    if (a.scene == "3-F" && (played || lan || !StoryCollection.Has(a.id)))
                        Story.Play(new[] { new StoryPage { achievement = a.id } });
            Story.Then(FinishRoomNow, 2f, "to the hidden lab");
        }

        /// The story moves the heroes on (a final's last scene): on to the next room as if they had walked out.
        void FinishRoomNow()
        {
            if (Completed) return;
            if (Story) Story.FadeTo(1f, .4f);
            if (lan)
            {   // a save that cannot move on yet leaves the door open: walking out retries it
                if (LanSession.IsHost && !lan.AdvanceNow()) { Story.FadeTo(0f, .4f); OpenExit(); }
                return;
            }
            Completed = true;
            CampaignState.Current.Advance();
            advanceIn = 0.5f;
        }

        // ---------------------------------------------------------------- interludes

        /// The story room after a chapter: no enemies and the exit open. On the first journey the tapir doctor waits
        /// here (1-T1 ... 1-T5); afterwards the room is empty.
        void BeginInterlude()
        {
            var s = CampaignState.Current;
            int number = Node.chapter.number;
            OpenExit();
            if (s.playthrough != 1) return;

            SpawnNpc("tapir", 2.4f, DepthBody.Stretch(1.9f), Resident.None);
            var kids = new List<GameObject>();
            if (number == 1)
                for (int i = 0; i < 3; i++)
                {   // the missing meerkat children, found in the school's infirmary
                    var kid = SpawnNpc("meerkat", 0.6f + i * 0.7f, DepthBody.Stretch(0.9f + i * 0.45f), Resident.None);
                    if (!kid) continue;
                    kid.transform.localScale = new Vector3(-0.6f, 0.6f, 1f);
                    kids.Add(kid);
                }
            if (!PlayScene($"1-T{number}") || kids.Count == 0) return;
            // they run out of the right-hand door, home to the camp
            Story.Then(() =>
            {
                for (int i = 0; i < kids.Count; i++)
                {
                    if (!kids[i]) continue;
                    var walk = kids[i].AddComponent<NpcWalk>();
                    float depth = DepthBody.Stretch(1.1f + i * 0.4f);
                    walk.Speed = 5.5f + i * 0.4f; walk.VanishAtEnd = true;
                    walk.Target = () => new Vector2(ExitX + 1.5f, depth);
                }
            }, 1.2f, "meerkats run home");
        }
    }
}
