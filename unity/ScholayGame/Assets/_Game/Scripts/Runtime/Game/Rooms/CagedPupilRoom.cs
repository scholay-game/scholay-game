using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 笼中小动物 in a fight room (CagedPupils): a cage turned over an animal in a school uniform. The cage rattles and the
    /// animal calls (no words, no mark). A hero's blows break it, the enemies' do nothing to it; the animal then runs from the
    /// enemies, who neither look at it nor hurt it. Once the room is clear it comes to the hero who broke the cage, and only
    /// that hero's E talks to it: two short lines, then a piece of gear for that hero, once. A cage left whole can still be
    /// broken after the fight, or on a later visit. The one player or the co-op host judges; guests show (room.pupils, the
    /// animal as any NPC, the cage as a shared picture).
    public sealed class CagedPupilRoom : MonoBehaviour
    {
        internal static CagedPupilRoom Current { get; private set; }
        LevelDirector level;
        internal LevelDirector Level => level;
        internal string Cell { get; private set; }
        internal readonly List<CagedPupil> pupils = new();
        float shareIn;
        bool dirty = true;

        static bool Judge => !LanSession.Active || LanSession.IsHost;

        internal static CagedPupilRoom Attach(LevelDirector level, string cell, int count)
        {
            var r = new GameObject("Caged pupils").AddComponent<CagedPupilRoom>();
            r.level = level; r.Cell = cell ?? "";
            Current = r;
            if (Judge) for (int i = 0; i < count; i++) r.Add(i);
            return r;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        /// Clear of the doors (the middle and both ends), the signs beside them and chapter 1's alarm and lamp; toward the
        /// wall, so the fight in front hides little of it. Two cages stand on two sides of the room.
        internal static Vector2 Spot(uint seed, int chapter, string cell, int index)
        {
            uint h = FunRooms.Mix(seed + ":" + chapter + ":" + cell + ":cage");
            float side = ((h & 1) == 0) == (index % 2 == 0) ? 1f : -1f;
            return new Vector2(LevelDirector.MidX + side * (9f + (h >> 3) % 31 * .1f), 3.4f + (h >> 9) % 13 * .1f);
        }

        /// Where the room's crate may land: x, or past a cage that stands there or lies there broken.
        internal static float ClearOf(float x, float depth, float facing)
        {
            if (!Current) return x;
            foreach (var p in Current.pupils)
                if (p && p.Lies && Mathf.Abs(p.home.x - x) < 2.1f && Mathf.Abs(p.home.y - depth) < 1.5f) return p.home.x + Mathf.Sign(facing) * 2.1f;
            return x;
        }

        /// The sorting order of somebody who may stand at a cage: the whole of them before it or behind it, never between its
        /// near bars (+ 5) and the far ones (- 3) with the animal. At its own depth they are in front.
        internal static int OrderOf(DepthBody body, LayeredCharacterView view = null)
        {
            int order = body.SortingOrder;
            if (!Current || (view && view.clip && view.clip.id.StartsWith("pupil"))) return order;   // a guest draws the animal in the cage here too
            foreach (var p in Current.pupils)
            {
                if (!p || p.state != CagedPupils.Caged || Mathf.Abs(p.x - body.x) > 2.5f) continue;
                int cage = DepthBody.Order(p.depth);
                if (order > cage - 10 && order < cage + 9) return body.depth <= p.depth + .001f ? cage + 9 : cage - 10;
            }
            return order;
        }

        CagedPupil Make(int index)
        {
            var go = new GameObject("Caged pupil " + index);
            go.transform.SetParent(transform);
            var p = go.AddComponent<CagedPupil>();
            p.room = this; p.index = index;
            p.reachX = 1.2f; p.reachDepth = .9f;
            pupils.Add(p);
            return p;
        }

        void Add(int index)
        {
            var s = CampaignState.Current;
            var kept = s.PupilAt(Cell, index);
            if (kept.state == CagedPupils.Gone) return;
            int ch = level.Node.chapter?.number ?? 1;
            var p = Make(index);
            var at = Spot(s.mazeSeed, ch, Cell, index);
            p.Build(CagedPupils.Animal(s.mazeSeed, ch, Cell, index), CagedPupils.CageOf(s.mazeSeed, ch, Cell, index), at, kept.state, kept.seat);
            Debug.Log($"[Pupils] {Cell}#{index}: {(kept.state == CagedPupils.Caged ? "in its cage" : $"loose, waiting for seat {kept.seat}")} at {at.x:0.0},{at.y:0.0}");
        }

        internal void Changed(CagedPupil p)
        {
            dirty = true;
            CampaignState.Current.NotePupil(Cell, p.index, p.state, p.seat);
        }

        /// The developer panel and the checks: cages here from now on, whole.
        internal void DevReset(int count)
        {
            foreach (var p in pupils) if (p) p.Remove();
            pupils.Clear();
            CampaignState.Current.mazePupils?.RemoveAll(x => x.cell == Cell);
            for (int i = 0; i < count; i++) Add(i);
            dirty = true;
        }

        void Update()
        {
            if (!LanSession.Active || !LanSession.IsHost) return;
            if ((shareIn -= Time.unscaledDeltaTime) > 0f && !dirty) return;
            var note = new Note { epoch = LanSession.RoomEpoch, cell = Cell, list = new One[pupils.Count] };
            bool moving = false;
            for (int i = 0; i < pupils.Count; i++)
            {
                var p = pupils[i];
                moving |= p.state == CagedPupils.Loose;
                note.list[i] = new One { index = p.index, state = p.state, seat = p.seat, x = p.x, d = p.depth, said = p.said, open = p.Open };
            }
            LanWorld.ShareRoom("room.pupils", JsonUtility.ToJson(note), reliable: dirty || !moving);
            shareIn = moving ? .2f : 1f;
            dirty = false;
        }

        [Serializable] sealed class One { public int index, state, seat, said; public float x, d; public bool open; }
        [Serializable] sealed class Note { public int epoch; public string cell; public One[] list; }

        internal static void Receive(string json)
        {
            var r = Current;
            if (!r || Judge) return;
            var n = JsonUtility.FromJson<Note>(json);
            if (n?.list == null || n.epoch != LanSession.RoomEpoch || n.cell != r.Cell) return;
            foreach (var o in n.list)
            {
                var p = r.pupils.Find(x => x.index == o.index);
                if (!p) p = r.Make(o.index);
                p.state = o.state; p.seat = o.seat; p.x = o.x; p.depth = o.d; p.Open = o.open;
                if (o.said > p.said) p.Say(o.said);
            }
        }

        // ---------------------------------------------------------------- what it says, over its head on every machine
        void OnGUI()
        {
            if (LanMenu.BlocksInput || !Camera.main || (level && level.ViewCell != null && level.ViewCell != Cell)) return;
            foreach (var p in pupils)
                if (p && p.Words != null) StonePlate.Say(Camera.main.WorldToScreenPoint(new Vector3(p.x, DepthBody.ScreenY(p.depth) + 1.5f, 0)), p.Words, 320f);
        }
    }

    /// One cage and its animal (CagedPupilRoom). On a guest: only where the animal is, whose it is and what it says.
    internal sealed class CagedPupil : RoomProp, IBlowTarget
    {
        internal override bool Wordless => true;   // the key cap alone (no text in play)
        internal CagedPupilRoom room;
        internal int index, state, seat = -1;
        /// Lines said so far; Open: it stands by its rescuer and waits for E.
        internal int said;
        internal bool Open;

        /// What can be hit of the cage; how far its picture's floor (the rim toward the player) lies below the animal's feet;
        /// seconds a picture of the cage coming apart shows.
        const float CageWidth = 1.5f, CageHeight = 1.75f, RimDrop = .28f, BreakStep = .06f, BlowGap = .12f, WordsFor = 3.2f, RunOff = 1.7f, RunOffFade = .6f;

        Enemy cage;
        SpriteRenderer bars, back;
        internal Vector2 home;
        int hitsLeft;
        float hitAt = -9f, shookAt = -9f, rattleIn = 1.2f, saidAt = -99f, goneAt = -1f;
        NpcIdle npc;
        DepthBody body;
        LayeredCharacterView view;
        Vector2 goal;
        float thinkIn;
        string prefix, look;
        LayeredClip idle, hide;
        bool wasClear;
        int breakShown;

        internal string Words => Time.time - saidAt < WordsFor && said > 0 ? CagedPupils.Line(room.Level.Node.chapter?.number ?? 1, said - 1) : null;
        internal bool HasCage => cage;
        public bool LetsPast => false;
        internal DepthBody Body => body;
        internal int HitsLeft => hitsLeft;
        /// The checks: the pictures the cage shows now, and how they and the animal lie over each other.
        internal string Look => look;
        /// The cage or its wreck is there.
        internal bool Lies => bars;
        internal bool BetweenBars => bars && back && view && back.sortingOrder < view.sortingOrder - 1 && bars.sortingOrder > view.sortingOrder + 3;
        internal string BackShows => back && back.enabled && back.sprite ? back.sprite.name : "-";
        internal string BarsShow => bars && bars.sprite ? bars.sprite.name : "-";

        /// The front after that many blows: the cracked one when it is drawn, else as it was.
        string Bars(int hitsTaken)
        {
            for (int n = Mathf.Min(hitsTaken, 2); n > 0; n--) if (GameSprites.Get(look + "-" + n)) return look + "-" + n;
            return look;
        }

        internal void Build(string animal, string cageLook, Vector2 at, int kept, int rescuer)
        {
            home = at; x = at.x; depth = at.y; state = kept; seat = rescuer; prefix = animal; look = cageLook;
            var level = room.Level;
            idle = level.assets.Clip(animal + "-idle");
            hide = level.assets.Clip(animal + "-hide");
            var go = level.SpawnNpc(animal, at.x, at.y, Resident.None);
            if (go)
            {
                go.name = "Npc-pupil";
                npc = go.GetComponent<NpcIdle>(); body = go.GetComponent<DepthBody>(); view = go.GetComponent<LayeredCharacterView>();
                if (kept != CagedPupils.Caged) npc.SetWalkClip(level.assets.Clip(animal + "-run"));   // the rattle pushes it about: no run in the cage
                if (kept == CagedPupils.Caged && level.assets.Clip(animal + "-caged") is { } caged && caged) npc.Init(view, caged, body);
            }
            goal = at;
            if (kept != CagedPupils.Caged) return;
            hitsLeft = Mathf.Max(1, CagedPupils.Hits);
            var root = new GameObject("Pupil cage");
            root.SetActive(false);
            root.transform.SetParent(level.ActorsRoot, false);
            cage = root.AddComponent<Enemy>();
            cage.InitCage(this, at.x, at.y, CageWidth * .5f, CageHeight);
            root.SetActive(true);
            // the bars are their own object: they stay as the wreck when the target goes
            // and in two: the far bars behind the animal (its layers take order - 1 to + 3), the near ones in front of it
            bars = Layer("Pupil cage bars", DepthBody.Order(at.y) + 5);
            back = Layer("Pupil cage back", DepthBody.Order(at.y) - 3);
            Show(bars, Bars(0));
            if (!Show(back, look + "-back")) back.enabled = false;
        }

        SpriteRenderer Layer(string name, int order)
        {
            var sr = WorldUtil.Rect(room.Level.ActorsRoot, name, Vector3.zero, new Vector2(CageWidth, CageHeight), Color.white, order);
            if (ActorLighting.SharedMaterial) sr.sharedMaterial = ActorLighting.SharedMaterial;
            LanVisual.Track(sr);
            return sr;
        }

        /// The picture at its own size (as drawn beside the heroes), its rim on the floor in front of the animal.
        bool Show(SpriteRenderer sr, string id)
        {
            var picture = GameSprites.Get(id);
            if (!picture || !sr) return false;
            float s = DepthBody.Scale(home.y);
            GameSprites.Use(sr, id, picture.bounds.size.x * s);
            sr.transform.position = new Vector3(home.x, DepthBody.ScreenY(home.y) - RimDrop * s, 0f);
            return true;
        }

        internal void Remove()
        {
            if (cage) Destroy(cage.gameObject);
            foreach (var sr in new[] { bars, back }) if (sr) { LanVisual.End(sr); Destroy(sr.gameObject); }
            if (npc) Destroy(npc.gameObject);
            Destroy(gameObject);
        }

        // ---------------------------------------------------------------- the cage
        static int SeatOf(PlayerController p) => LanSession.Active ? p.LanSeat : 0;

        /// A blow reached the cage (DamageSystem). Only a hero's counts, his summons' for him; status ticks do not, and the
        /// pellets of one volley are one blow.
        public bool Struck(ICombatant owner, in HitInfo info)
        {
            if (state != CagedPupils.Caged || hitsLeft <= 0 || info.tick || owner is not PlayerController hero || !hero) return false;
            if (Time.time - hitAt < BlowGap) return true;
            hitAt = shookAt = Time.time;
            hitsLeft--;
            rattleIn = 2.5f;
            float s = DepthBody.Scale(home.y);
            var mid = new Vector3(home.x, DepthBody.ScreenY(home.y) + CageHeight * .5f * s, 0);
            int order = DepthBody.Order(home.y) + 9;
            FxClip.Play("iron-spark", info.point == Vector3.zero ? mid : info.point, order, width: .9f, flip: info.dirX < 0, share: true);
            if (hitsLeft > 0)
            {
                Show(bars, Bars(CagedPupils.Hits - hitsLeft));
                GameAudio.Action(GameAudio.Cue.CageHit, home.x);
                GameFeel.Shake(.05f, .08f);
                return true;
            }
            seat = SeatOf(hero);
            state = CagedPupils.Loose;
            bars.transform.localRotation = Quaternion.identity;
            back.enabled = false;
            bars.sortingOrder = DepthBody.Order(home.y) - 6;   // a low wreck: whoever stands there is in front of it
            breakShown = 0;
            Break();
            FxClip.Play("land-dust", new Vector3(home.x, DepthBody.ScreenY(home.y) + .1f, 0), order, width: 2f, share: true);
            GameAudio.Action(GameAudio.Cue.CageBreak, home.x);
            GameFeel.Shake(.14f, .14f);
            if (npc) npc.SetWalkClip(room.Level.assets.Clip(prefix + "-run"));
            if (npc) npc.Init(view, idle, body, room.Level.assets.Clip(prefix + "-talk"));
            room.Changed(this);
            if (LanSession.Active) LanProgress.MazeChanged();
            else CampaignState.Current.Save();
            Debug.Log($"[Pupils] {room.Cell}#{index}: seat {seat} broke the cage");
            return true;
        }

        /// The cage comes apart picture by picture and stays as the last one, until the party leaves the room.
        void Break()
        {
            if (breakShown < 0) return;
            int want = 1 + (int)((Time.time - hitAt) / BreakStep);
            while (breakShown >= 0 && breakShown < want)
                breakShown = Show(bars, look + "-break-" + (breakShown + 1)) ? breakShown + 1 : -1;
        }

        FloorShade ground;

        /// The standing cage's shadow: its bars, laid down. A guest gets the bars as pictures and lays their shadow as told
        /// (LanWorld.ReceiveShade).
        void Ground()
        {
            if (state != CagedPupils.Caged || !bars) { if (ground) Destroy(ground.gameObject); return; }
            if (!ground)
            {
                ground = FloorShade.New(transform, "Pupil cage shadow");
                ground.Shared = true;
                ground.Parts.Add(bars); ground.Parts.Add(back);
            }
            float s = DepthBody.Scale(depth);
            ground.Say(new Vector2(x, DepthBody.ScreenY(depth) - RimDrop * .7f * s), 0f, CageWidth * FloorShadow.Wide * .8f * s, FloorShadow.Flat, CageWidth * .9f * s);
        }

        void Update()
        {
            Ground();
            if (LanSession.Active && !LanSession.IsHost) return;
            if (bars && state != CagedPupils.Caged) Break();
            if (cage && state != CagedPupils.Caged) { Destroy(cage.gameObject); cage = null; }   // not inside the blow: others still walk the list of targets
            float dt = Time.deltaTime;
            if (state == CagedPupils.Caged) Rattle(dt);
            else if (state == CagedPupils.Loose) Run(dt);
            else Leave(dt);
            if (body && state != CagedPupils.Caged) { x = body.x; depth = body.depth; }
        }

        /// Every few seconds it shakes the bars and calls, when a hero is near enough to see or hear it.
        void Rattle(float dt)
        {
            if (!bars || !back) return;   // a guest has no bars of its own; the moment it loses the host this runs here too
            if ((rattleIn -= dt) <= 0f)
            {
                rattleIn = UnityEngine.Random.Range(2.4f, 3.8f);
                bool near = false;
                foreach (var h in room.Level.Heroes) if (h && h.isActiveAndEnabled && h.IsAlive && Mathf.Abs(h.X - home.x) < 13f) near = true;
                if (near)
                {
                    shookAt = Time.time;
                    GameAudio.Action(GameAudio.Cue.CageRattle, home.x);
                    if (UnityEngine.Random.value < .6f) GameAudio.Action(GameAudio.Cue.PupilCall, home.x, delay: .12f);
                }
            }
            float age = Time.time - shookAt, sway = age < .55f ? Mathf.Sin(age * 46f) * Mathf.Exp(-5f * age) : 0f;
            bars.transform.localRotation = back.transform.localRotation = Quaternion.Euler(0, 0, sway * 4f);
            if (body) body.x = home.x + sway * .05f;
        }

        // ---------------------------------------------------------------- loose
        PlayerController Rescuer()
        {
            if (!LanSession.Active) return room.Level.Player;
            foreach (var h in room.Level.Heroes) if (h && h.isActiveAndEnabled && h.LanSeat == seat) return h;
            return null;
        }

        void Run(float dt)
        {
            if (!body) { Open = room.Level.Cleared; return; }
            bool clear = room.Level.Cleared;
            var at = new Vector2(body.x, body.depth);
            if (clear != wasClear) { wasClear = clear; thinkIn = 0f; }   // not on to where it was fleeing
            if ((thinkIn -= dt) <= 0f || (goal - at).sqrMagnitude < .01f) { thinkIn = .3f; goal = clear ? ToRescuer(at) : Away(at); }
            var to = goal - at;
            float far = to.magnitude;
            var hero = clear ? Rescuer() : null;
            Open = clear && (hero && hero.IsAlive ? InReach(new Vector2(hero.X, hero.Depth)) : far < .6f);
            if (far > .05f)
            {
                var step = to / far * Mathf.Min(far, CagedPupils.RunSpeed * dt);
                body.x += step.x; body.depth += step.y;
                if (Mathf.Abs(step.x) > .0005f) Face(step.x);
            }
            else if (hero) Face(hero.X - body.x);
            if (hide) npc.SetRest(clear ? idle : hide);   // out of their reach it ducks and shivers
            if (said > 0 && Time.time - saidAt > WordsFor) npc.SetTalking(false);
        }

        void Face(float dir)
        {
            if (Mathf.Abs(dir) < .01f) return;
            var s = body.transform.localScale;
            s.x = Mathf.Abs(s.x) * Mathf.Sign(dir);
            body.transform.localScale = s;
        }

        /// Beside the hero who broke the cage; where it stands when that hero is not in the room.
        Vector2 ToRescuer(Vector2 at)
        {
            var hero = Rescuer();
            if (!hero || !hero.IsAlive || said > 0) return at;   // once it talks it stays put
            float gap = Mathf.Abs(hero.X - at.x);
            if (gap >= .55f && gap <= 1.1f && Mathf.Abs(hero.Depth - at.y) <= .6f) return at;   // E reaches it (Make); on top of each other, it steps aside
            float side = at.x < hero.X ? -1f : 1f;
            return Inside(new Vector2(hero.X + side * .9f, hero.Depth));
        }

        static Vector2 Inside(Vector2 p) => new(Mathf.Clamp(p.x, LevelDirector.PlayerMinX + .8f, LevelDirector.PlayerMaxX - .8f),
            Mathf.Clamp(p.y, DepthBody.MinDepth + .3f, DepthBody.MaxDepth - .4f));

        static float Clearance(Vector2 p)
        {
            float best = 99f;
            foreach (var e in Enemy.All)
                if (e && e.Living) best = Mathf.Min(best, Mathf.Sqrt((e.X - p.x) * (e.X - p.x) + (e.Depth - p.y) * (e.Depth - p.y) * 1.6f) - e.halfWidth);
            return best;
        }

        /// Of twelve ways to run and staying put, the one that keeps the nearest enemy farthest, all along the way.
        Vector2 Away(Vector2 at)
        {
            float here = Clearance(at);
            if (here >= CagedPupils.FleeRange) return at;
            var best = at;
            float bestScore = here - .3f;
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6f;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * .7f);
                var end = Inside(at + dir * 2.6f);
                float score = Mathf.Min(Clearance(Vector2.Lerp(at, end, .4f)) + .8f, Clearance(end));
                // it keeps its way rather than turn back and forth, and leaves the corners while it can
                if ((goal - at).sqrMagnitude > .01f) score += .35f * Vector2.Dot((goal - at).normalized, dir.normalized);
                score -= .5f * Mathf.Clamp01(2.5f - Mathf.Min(end.x - LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX - end.x));
                if (score > bestScore) { bestScore = score; best = end; }
            }
            return best;
        }

        // ---------------------------------------------------------------- the talk
        internal override string Hint(Vector2 at, PlayerController hero)
        {
            if (state != CagedPupils.Loose || !Open || !room.Level.Cleared) return null;
            return (hero ? SeatOf(hero) : ChestRoom.MySeat) == seat ? "E 说话" : null;
        }

        internal override bool Use(Vector2 at, PlayerController hero)
        {
            if (Hint(at, hero) == null || !hero || !hero.IsAlive || Time.time - saidAt < .4f) return false;
            hero.InteractPose();
            if (npc) { npc.SetTalking(true); Face(hero.X - body.x); }
            Say(said + 1);
            GameAudio.Action(GameAudio.Cue.PupilCall, x);
            if (said >= CagedPupils.Talks) Give(hero);
            room.Changed(this);
            return true;
        }

        internal void Say(int n) { said = n; saidAt = Time.time; }

        /// The last piece given here, for the checks.
        internal static GearOwned LastGiven;

        void Give(PlayerController hero)
        {
            state = CagedPupils.Gone; Open = false; goneAt = Time.time + WordsFor * .6f;
            var s = CampaignState.Current;
            var bag = hero.Gear;
            var piece = CagedPupils.Draw(bag, hero.Def.id, s.mazeSeed, room.Level.Node.chapter?.number ?? 1, s.playthrough, room.Cell, index);
            LastGiven = piece;
            s.NotePupil(room.Cell, index, state, seat);
            if (piece != null)
            {   // on the floor by the cage for its rescuer alone, taken with E like any piece (主创 12-21)
                float at = Mathf.Clamp(x + (hero.Body.x <= x ? -1f : 1f) * .9f, LevelDirector.PlayerMinX + .6f, LevelDirector.PlayerMaxX - .6f);
                room.Level.GearFloorNow().Lay(new System.Collections.Generic.List<GearOwned> { piece }, at, depth, LanSession.Active ? seat : -1);
                GameAudio.Pickup(hero);
            }
            if (LanSession.Active) LanProgress.GearChanged();
            else s.Save();
            Debug.Log($"[Pupils] {room.Cell}#{index}: gave seat {seat} {(piece == null ? "nothing (no piece fits)" : piece.item.id + " " + piece.q)}");
        }

        /// Its gift given, it runs for the nearer end of the room and is gone.
        void Leave(float dt)
        {
            if (!body || goneAt < 0f || Time.time < goneAt) return;
            float t = Time.time - goneAt;
            npc.SetTalking(false);
            float dir = body.x < LevelDirector.MidX ? -1f : 1f;
            body.x = Mathf.Clamp(body.x + dir * CagedPupils.RunSpeed * 1.2f * dt, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX);
            Face(dir);
            float alpha = Mathf.Clamp01((RunOff - t) / RunOffFade);
            var c = view.tint; c.a = alpha; view.tint = c;
            if (body.shadow && body.shadow.TryGetComponent<SpriteRenderer>(out var sh)) { var k = sh.color; k.a = Mathf.Min(k.a, alpha); sh.color = k; }
            if (t < RunOff) return;
            Destroy(npc.gameObject);
            npc = null; body = null;
        }
    }
}
