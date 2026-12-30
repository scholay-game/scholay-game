using UnityEngine;

namespace ScholayGame
{
    using Side = CampaignState.MazeSide;

    /// 第 5 章奥内齐 (主创 第一百零五、一百零六段: 「能不能打死一个只会逃跑的快腿 NPC，打死和打不死会影响结果」; 12-22 15:50:
    /// 后五章只开不关; 12-22, on this event being 「有点莫名其妙」: 「留着他，把因果画出来」). Once a run in chapter 5: from
    /// the 2nd, 3rd or 4th fight room on (by the run's seed), the first one the party enters for the first time whose
    /// back door (else its stairs) can open is his; that door stands shut from the moment the party walks in
    /// (MazeTriggerRoom), and Onezi the leopard tortoise waits in front of it with its key on his back. He is no part
    /// of the fight until a hero comes near or strikes him; then he runs for Seconds. Struck down: the key falls
    /// (a flash, a ring), flies to the door and hangs there, and the door opens when the room is won. Still alive: he
    /// runs to that door, it opens a crack for him, he slips in and it falls shut behind him; nothing changes. Left
    /// alone he is there again when the party comes back. No words. The host (or the single player) runs him; guests
    /// see him as any enemy, the key and the door by what the host plays (Show).
    internal sealed class MazeOnezi : MonoBehaviour
    {
        internal const int Chapter = 5;
        internal const float Seconds = 8f;
        internal const string Killed = MazeShifts.Open + ":by=onezi";
        /// In MazeLayout.used: the room that is his this run.
        internal const string Mark = "onezi@";
        /// How long he takes into the door or down the stairs once he is there.
        internal const float LeaveSeconds = .7f;
        /// He is a little tougher than a grunt and runs about 4.5 a second: faster than a hero walks (3), slower than they run (5.8).
        internal static float HpMult = 1.2f, SpeedMult = 2.8f;
        /// A hero this near (across, into the depth) starts him running; the door opens its crack when he is this near it.
        internal static float WakeAcross = 4.5f, WakeDeep = 3.4f, CrackNear = 2.4f;
        /// How far either side of his door he runs.
        internal static float Roam = 6f;

        Enemy onezi;
        LevelDirector level;
        Side? door;
        float left, gone;
        bool done, woke, leaving, cracked;

        /// Which fight room of the chapter (1st, 2nd, …) he comes in: the 2nd, 3rd or 4th by the run's seed.
        internal static int RoomOf(CampaignState s) =>
            2 + (int)(new MazeRng(unchecked(MazeRng.ChapterSeed(s.mazeSeed, s.chapter) ^ 0x0E21u)).Next() * 3) % 3;

        /// This fight room's number among the chapter's fight rooms entered so far (the cleared ones and this one; rooms
        /// whose code says fight: the entry, plain fights and challenges).
        internal static int FightNumber(CampaignState s)
        {
            int n = 1;
            foreach (var c in s.mazeCleared) if (c != s.MazeCell && s.MazeCode(c) is "入" or "战" or "挑") n++;   // the entry room is a fight too
            return n;
        }

        static bool Host => !LanSession.Active || LanSession.IsHost;

        /// 主创 12-22: 「中途会变的出口优先用开着的门」: in his chapter a trigger's door is the back door, else the stairs
        /// (both stand shut and open); never a side door until the new side doors are drawn. The rooms those lead to,
        /// in that order; null in the other chapters (any door).
        internal static string[] DoorRooms(CampaignState s)
        {
            if (s == null || s.chapter != Chapter || string.IsNullOrEmpty(s.MazeCell)) return null;
            var (r, c) = MazeDeal.Parse(s.MazeCell);
            return new[] { MazeDeal.Key(r - 1, c), MazeDeal.Key(r + 1, c) };
        }

        /// His room on data alone: this first-time fight room, when he has no room yet this run, his turn has come and
        /// a door can open here. Marks it.
        internal static bool TakeRoom(CampaignState s)
        {
            var l = s.Layout;
            if (l.used.Contains(Mark + s.MazeCell)) return !MazeTriggerRoom.Ended(s, s.MazeCell) && MazeTriggerRoom.ArmData(s);
            foreach (var u in l.used) if (u.StartsWith(Mark, System.StringComparison.Ordinal)) return false;
            if (FightNumber(s) < RoomOf(s) || !MazeTriggerRoom.ArmData(s)) return false;
            l.used.Add(Mark + s.MazeCell);
            return true;
        }

        /// The host built a room (MazeTriggerRoom.RoomBuilt): is it his? Then he waits before his door from now.
        internal static void RoomBuilt(LevelDirector level)
        {
            var s = CampaignState.Current;
            if (!level.MazeShiftRoom && !s.Layout.used.Contains(Mark + s.MazeCell)) return;
            string before = JsonUtility.ToJson(s.Layout);
            bool his = TakeRoom(s);
            if (JsonUtility.ToJson(s.Layout) != before)
            {
                if (LanSession.Active) LanProgress.MazeChanged(); else s.Save();
                level.RelayMazeDoors();
            }
            if (!his) return;
            Debug.Log($"[Maze] Onezi's room is {s.MazeCell} (fight {FightNumber(s)}): struck down opens the door to {s.Layout.planOpen}");
            Spawn(level);
        }

        /// Onezi stands before the door this room's trigger will open, its key on his back, until a hero comes near
        /// (the dev action and the checks call it in any room; with no such door he stands in the middle).
        internal static Enemy Spawn(LevelDirector level)
        {
            var side = level.MazePlanSide;
            var at = side is { } sd ? LevelDirector.MazeDoorSpot(sd) : new Vector2(LevelDirector.MidX, DepthBody.MaxDepth * .5f);
            at.y = Mathf.Clamp(at.y, DepthBody.MinDepth + .5f, DepthBody.MaxDepth - .45f);
            var def = new EnemyDef("onezi", "奥内齐", EnemyTier.Mob) { hpMult = HpMult, speedMult = SpeedMult };
            var e = level.SpawnCampaignEnemy(def, at.x, at.y);
            e.Fleeing = true; e.FleeWaiting = true;
            e.FleeWaitClip = level.assets.Clip("onezi-guard");
            // he runs to and fro past his door, in sight of it (「抢着往那扇门跑/绕圈逃」), not to the far end of the room
            e.FleeHome = at.x; e.FleeRoam = Roam;
            e.visualScale = 1f; e.transform.localScale = Vector3.one;   // an NPC at the heroes' size (his hit box stays a grunt's)
            e.RunWith(level.assets.Clip("onezi-run"));
            if (LanSession.Active) LanProgress.RegisterEnemy(e);   // a kill pays like any enemy's
            OneziKey.On(e.gameObject);
            var m = e.gameObject.AddComponent<MazeOnezi>();
            m.onezi = e; m.left = Seconds; m.door = side;
            m.level = level;
            Debug.Log($"[Maze] Onezi waits in {CampaignState.Current.MazeCell} before the door {(side is { } d ? d.ToString() : "(none)")}, {e.maxHp} hp");
            return e;
        }

        /// A hero of a player is near him (alone: the player's own; co-op: anyone's), or he was struck.
        bool Disturbed()
        {
            if (onezi.hp < onezi.maxHp) return true;
            foreach (var h in level.Heroes)
            {
                if (!h || !h.gameObject.activeInHierarchy || !h.IsAlive || (!LanSession.Active && h != level.Player)) continue;
                float dx = (h.Body.x - onezi.Body.x) / WakeAcross, dd = (h.Body.depth - onezi.Body.depth) / WakeDeep;
                if (dx * dx + dd * dd < 1f) return true;
            }
            return false;
        }

        void Wake()
        {
            woke = true; left = Mathf.Min(left, Seconds);
            onezi.FleeWaiting = false;
            Debug.Log($"[Maze] Onezi runs: {left:0.0} s");
        }

        void Update()
        {
            if (!onezi || done) return;
            if (!onezi.Living)
            {   // struck down (running, waiting, or on his way into the door)
                Finish(true);
                return;
            }
            if (onezi.FleeWaiting) { if (level && Disturbed()) Wake(); return; }
            if (!leaving)
            {
                if ((left -= Time.deltaTime) > 0f) return;
                Leave();
                return;
            }
            if (!cracked && onezi.FleeDoor is Vector2 to && Mathf.Abs(to.x - onezi.Body.x) + Mathf.Abs(to.y - onezi.Body.depth) < CrackNear)
            {   // his door opens a crack as he gets there
                cracked = true;
                Play(level, "onezi:away");
            }
            if (!onezi.FleeGone) return;
            gone += Time.deltaTime;
            if (door == Side.Down) onezi.Body.depth -= 1.6f * Time.deltaTime;   // down the steps
            Fade(onezi.gameObject, Mathf.Clamp01(gone / LeaveSeconds));
            if (gone < LeaveSeconds) return;
            Finish(false);
            Destroy(gameObject);
        }

        /// Dev: he runs now, with `seconds` left (0: his usual time).
        internal static void DevRun(Enemy e, float seconds)
        {
            if (!e || !e.TryGetComponent<MazeOnezi>(out var m) || m.done) return;
            if (!m.woke) m.Wake();
            if (seconds > 0f) m.left = seconds;
        }

        /// Time is up: to his door and into it (the back door or a side door with his back turned, the stairs down
        /// them). With no door of his (the dev action in a room that has none) he is gone where he stands.
        void Leave()
        {
            leaving = true;
            onezi.FleeDoor = door is { } side ? LevelDirector.MazeDoorSpot(side) : new Vector2(onezi.Body.x, onezi.Body.depth);
            onezi.FleeLeave = level.assets.Clip(door == Side.Down ? "onezi-stairs" : "onezi-run-back");
            Debug.Log($"[Maze] Onezi's time is up: to the door {(door is { } d ? d.ToString() : "(none)")}");
        }

        static void Fade(GameObject who, float k)
        {
            foreach (var r in who.GetComponentsInChildren<SpriteRenderer>()) { var c = r.color; c.a = Mathf.Min(c.a, 1f - k * k); r.color = c; }
        }

        /// A guest draws him leaving by the back door or the stairs: he fades as on the host, by how far the clip is.
        internal static void FadeLeaving(GameObject who, int frame, LayeredClip clip)
        {
            if (who && clip && clip.FrameCount > 1) Fade(who, Mathf.Clamp01(frame / (float)(clip.FrameCount - 1)));
        }

        void Finish(bool killed)
        {
            done = true;
            var s = CampaignState.Current;
            bool noted = MazeTriggerRoom.Resolve(s, killed, "onezi");
            if (killed)
            {
                if (noted && level) level.HoldMazeShift(OneziKeyFall.ToTheDoor + .45f);   // the key is on the door before it opens
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                Play(level, $"onezi:key:{onezi.Body.x.ToString("0.00", inv)},{onezi.Body.depth.ToString("0.00", inv)},{(noted ? 1 : 0)}");
            }
            Debug.Log($"[Maze] Onezi {(killed ? "struck down" : "got away")} ({(noted ? killed ? "the key hangs on his door: it opens when the room is won" : "his door fell shut behind him: nothing changes" : "no door was ready here")})");
        }

        /// The party left while he ran: he got away. Left alone before his door he is there again next time.
        void OnDestroy() { if (!done && woke && onezi && CampaignState.Current != null) Finish(false); }

        /// Seconds he has left (the LAN check), -1 when gone or done.
        internal static float LeftOf(Enemy e) => e && e.TryGetComponent<MazeOnezi>(out var m) && !m.done ? m.left : -1f;

        // ---------------------------------------------------------------- what every machine plays
        /// How often this machine played each since it started (the LAN check).
        internal static int ShownAway, ShownKey;
        /// The host plays `what` and the guests after it (LanProgress.NoticeMazeShift).
        static void Play(LevelDirector level, string what)
        {
            var s = CampaignState.Current;
            Show(level, what);
            if (s != null && s.UsesMaze) MazeTriggerRoom.Played(s, what);
        }

        /// "onezi:away": the door of this room's trigger opens a crack, he slips in, it falls shut.
        /// "onezi:key:x,depth,opens": struck down at (x, depth), his key falls there, flies to that door and hangs on
        /// it until it opens (opens 0: no door was ready, the key fades where it fell).
        internal static void Show(LevelDirector level, string what)
        {
            if (!level || what == null) return;
            var side = level.MazePlanSide;
            if (what == "onezi:away")
            {
                ShownAway++;
                if (side is { } sd) level.CrackMazeDoor(sd, CrackNear / (Enemy.TunedMoveSpeed * SpeedMult) + LeaveSeconds + .15f);
                return;
            }
            if (!what.StartsWith("onezi:key:", System.StringComparison.Ordinal)) return;
            var p = what.Substring(10).Split(',');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (p.Length < 3 || !float.TryParse(p[0], System.Globalization.NumberStyles.Float, inv, out float x) || !float.TryParse(p[1], System.Globalization.NumberStyles.Float, inv, out float depth)) return;
            ShownKey++;
            foreach (var k in FindObjectsByType<OneziKey>(FindObjectsSortMode.None)) Destroy(k.gameObject);
            OneziKeyFall.Begin(level, x, depth, p[2] == "1" ? side : null);
        }
    }

    /// The key of his door on Onezi's back (a stand-in picture until 美术 draws it: outputs/2026-12-22-迷宫减法/奥内齐守门/).
    /// A child of his body, so it turns with him and fades with him; it draws just over his body.
    internal sealed class OneziKey : MonoBehaviour
    {
        internal const string Art = "onezi-key";
        /// Where its ring hangs from his feet, in units (he faces right; 100 px a unit): standing or running, and
        /// crouched on guard. How wide its picture is drawn (the key fills about half of it), and how it hangs.
        internal static Vector2 Mount = new(-.34f, .85f), MountGuard = new(-.19f, .63f);
        /// The key itself fills 66 of its picture's 136 px: on his back it shows 30 px wide, fallen and on the door 53.
        internal const float Wide = .30f * 136f / 66f, WideLoose = .53f * 136f / 66f, Tilt = 18f;
        /// The middle of its picture from the hole of its ring, in the picture's own units: it turns about the ring.
        static readonly Vector2 FromRing = new(.02f, -.32f);

        /// The key under `parent`, turning about its ring; `wide` is its picture's width in units.
        internal static SpriteRenderer Make(Transform parent, string name, float wide, out Transform ring)
        {
            ring = null;
            var sp = GameSprites.Get(Art);
            if (!sp) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            float k = wide / sp.bounds.size.x;
            go.transform.localScale = new Vector3(k, k, 1f);
            var art = new GameObject("Art");
            art.transform.SetParent(go.transform, false);
            art.transform.localPosition = FromRing;
            var sr = art.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            ring = go.transform;
            return sr;
        }

        SpriteRenderer sr, body;
        LayeredCharacterView view;

        internal static void On(GameObject who)
        {
            if (!who || who.GetComponentInChildren<OneziKey>()) return;
            var art = Make(who.transform, "OneziKey", Wide, out var ring);
            if (!art) return;
            var go = ring.gameObject;
            go.transform.localPosition = new Vector3(Mount.x, Mount.y, 0f);
            go.transform.localRotation = Quaternion.Euler(0f, 0f, Tilt);
            var key = go.AddComponent<OneziKey>();
            key.sr = art;
            key.view = who.GetComponent<LayeredCharacterView>();
        }

        void LateUpdate()
        {
            // a guest's body may be handed to another enemy: the key goes with him only
            if (view && view.clip && !view.clip.id.StartsWith("onezi-", System.StringComparison.Ordinal)) { Destroy(gameObject); return; }
            if (!body && transform.parent) foreach (var r in transform.parent.GetComponentsInChildren<SpriteRenderer>()) if (r.name == "Body") body = r;
            if (!body) return;
            sr.sortingOrder = body.sortingOrder + 3;
            sr.enabled = body.enabled && !body.forceRenderingOff;
            string clip = view && view.clip ? view.clip.id : "";
            bool still = clip == "onezi-idle" || clip == "onezi-guard";
            var at = clip == "onezi-guard" ? MountGuard : Mount;
            transform.localPosition = new Vector3(at.x, at.y, 0f);
            float sway = Mathf.Sin(Time.time * (still ? 2.4f : 9f)) * (still ? 3f : 9f);
            transform.localRotation = Quaternion.Euler(0f, 0f, Tilt + sway);
        }
    }

    /// The key of a struck-down Onezi: it falls where he fell with a flash and a ring, lies a moment, flies to his door
    /// and hangs on it until that door opens. Nobody picks it up.
    internal sealed class OneziKeyFall : MonoBehaviour
    {
        const float Fall = .45f, Lie = .5f, Fly = .55f, Fade = .35f;
        /// From his fall until the key hangs on the door.
        internal const float ToTheDoor = Fall + Lie + Fly;
        SpriteRenderer sr;
        Vector3 from, hang;
        float depth, t, fading = -1f, size;
        Side? door;
        string cell, opens;

        internal static void Begin(LevelDirector level, float x, float depth, Side? door)
        {
            var art = OneziKey.Make(level.transform, "OneziKeyFall", OneziKey.WideLoose, out var ring);
            if (!art) return;
            var go = ring.gameObject;
            var k = go.AddComponent<OneziKeyFall>();
            k.sr = art;
            k.size = go.transform.localScale.x;
            k.door = door; k.depth = depth;
            k.from = new Vector3(x, DepthBody.ScreenY(depth) + .22f, 0f);
            var s = CampaignState.Current;
            k.cell = s.MazeCell; k.opens = s.Layout.planOpen;
            if (door is { } side)
            {
                var spot = LevelDirector.MazeDoorSpot(side);
                k.hang = side == Side.Down ? new Vector3(spot.x, DepthBody.ScreenY(DepthBody.MinDepth + .15f) + .2f, 0f)
                                           : new Vector3(spot.x, DepthBody.ScreenY(DepthBody.MaxDepth) + 1.73f, 0f);
            }
            go.transform.position = k.from + Vector3.up * OneziKey.Mount.y;
            k.sr.sortingOrder = DepthBody.Order(depth) + 4;
            GameAudio.At(GameAudio.Cue.Pickup, x, 1.5f, 0f, 1.3f);
            GameAudio.At(GameAudio.Cue.Pickup, x, 1.9f, Fall, 1.1f);
            Fx.Spawn(SpriteFactory.Kind.Star, k.from + Vector3.up * .5f, Fx.Cream, .28f, .5f, default, 0f, 1.5f, 20f, DepthBody.Order(depth) + 5);
        }

        void Update()
        {
            t += Time.deltaTime;
            if (fading >= 0f)
            {
                fading += Time.deltaTime;
                var c = sr.color; c.a = 1f - Mathf.Clamp01(fading / Fade); sr.color = c;
                if (fading >= Fade) Destroy(gameObject);
                return;
            }
            if (t < Fall)
            {   // off his back to the floor, one small bounce
                float k = t / Fall;
                float h = k < .7f ? OneziKey.Mount.y * (1f - (k / .7f) * (k / .7f)) : .16f * Mathf.Sin((k - .7f) / .3f * Mathf.PI);
                transform.position = from + Vector3.up * h;
                transform.rotation = Quaternion.Euler(0f, 0f, 18f + 200f * k);
                return;
            }
            if (t < Fall + Lie)
            {   // it lies there, and glints once
                transform.position = from;
                transform.rotation = Quaternion.Euler(0f, 0f, 75f);
                float g = Mathf.Sin((t - Fall) / Lie * Mathf.PI);
                transform.localScale = Vector3.one * size * (1f + .22f * g);
                return;
            }
            transform.localScale = Vector3.one * size;
            if (door == null) { fading = 0f; return; }
            if (t < Fall + Lie + Fly)
            {   // to his door, in an arc
                float k = Mathf.SmoothStep(0f, 1f, (t - Fall - Lie) / Fly);
                transform.position = Vector3.Lerp(from, hang, k) + Vector3.up * (1.1f * Mathf.Sin(k * Mathf.PI));
                transform.rotation = Quaternion.Euler(0f, 0f, 75f + 285f * k);
                sr.sortingOrder = Mathf.RoundToInt(Mathf.Lerp(DepthBody.Order(depth) + 4, door == Side.Down ? DepthBody.Order(DepthBody.MinDepth) + 4 : DepthBody.Order(DepthBody.MaxDepth) - 2, k));
                return;
            }
            // on the door, swinging a little, until it opens (or the party is elsewhere)
            transform.position = hang;
            transform.rotation = Quaternion.Euler(0f, 0f, 6f * Mathf.Sin(t * 3f));
            var s = CampaignState.Current;
            if (s == null || s.MazeCell != cell || s.Layout.planCell != cell || s.Layout.planOpen != opens) fading = 0f;
        }
    }
}
