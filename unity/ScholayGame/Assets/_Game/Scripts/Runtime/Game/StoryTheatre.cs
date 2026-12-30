using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Acts one scene of the script (StoryScript) out in the room, with puppets of its own: the four, and whoever else the
    /// scene has. The real heroes, bystanders and enemies are only not drawn meanwhile (StoryStage). Every co-op machine
    /// acts its own copy, told only which row it is at; a machine that comes late runs the rows it missed at once.
    /// A motion or a person whose picture is not in the game yet falls back to the nearest one that is (Fallbacks).
    internal sealed partial class StoryTheatre : MonoBehaviour
    {
        internal sealed class Puppet
        {
            internal string person;
            internal int n;                    // which of several (the kits)
            internal string[] looks;
            internal GameObject go;
            internal NpcIdle npc;
            internal DepthBody body;
            internal NpcWalk walk;
            internal Vector2 goal;             // where it stands, or is on its way to
            internal float by, faceX = float.NaN;
            internal LayeredClip rest;         // what it does standing still when that is not its usual self (Rest)
            internal bool shielded;            // took the blow already: hurt and thrown in one motion
            internal bool fallen;              // lies across the floor: nobody stands on it
            internal bool lies;                // wounded: its last breath is still to come
            internal bool moving, off, big, seated, drawn = true;    // off: not in the picture
            internal Vector2 At => new(body.x, body.depth);
        }

        static readonly string[] Four = { "gorilla", "rhino", "giraffe", "zebra" };
        internal static bool IsHero(string person) => Array.IndexOf(Four, person) >= 0;

        LevelDirector level;
        StoryStage stage;
        internal StoryScene Scene { get; private set; }
        internal bool Strolling { get; private set; }   // 边走边说: only the people who are not the four stand here
        StoryPlace place;
        readonly List<Puppet> puppets = new();
        readonly Dictionary<string, SkyLift> hanging = new();
        readonly List<SkyLift> lifts = new();
        float now, busyUntil;
        int running;
        /// The room this machine shows for the scene, when it is another than the level's own.
        internal string RoomShown { get; private set; }

        internal static StoryTheatre Raise(LevelDirector level, StoryStage stage, StoryScene scene, bool stroll = false)
        {
            var go = new GameObject("剧情 " + scene.id);
            go.transform.SetParent(level.ActorsRoot, false);
            var t = go.AddComponent<StoryTheatre>();
            t.level = level; t.stage = stage; t.Scene = scene; t.Strolling = stroll;
            t.fullSize = 0f;
            t.Cast();
            t.Enter(scene.places[0], first: true);
            t.Tint(scene.filter, 0f);
            t.FirstLook();
            return t;
        }

        // ------------------------------------------------------------------ who

        /// The clip names a person goes by, the scene's own first.
        static string[] Looks(string scene, string person, int n) => person switch
        {
            "rhino" => new[] { "rhino-schoolbag", "rhino" },
            "kits" => scene == "1-1" ? new[] { $"meerkatkit{n + 1}-gauze", $"meerkatkit{n + 1}" } : scene == "1-3" ? new[] { "meerkatkit3", "meerkatkit1-gauze" } : new[] { $"meerkatkit{n + 1}", $"meerkatkit{n + 1}-gauze" },
            "bigmeerkat" => new[] { "bigmeerkat", "meerkat" },
            "guard" => new[] { "netguard" },
            "student" => scene == "1-1" ? new[] { n == 0 ? "duiker-bed" : "warthog-bed" } : new[] { n == 0 ? "duiker" : "warthog", n == 0 ? "duiker-bed" : "warthog-bed" },
            "apeknight" => new[] { "apeknight-guard", "apeknight-foot", "apeknight" },
            "tapir" => scene == "3-H-2" ? new[] { "tapir-soot", "tapir" } : new[] { "tapir" },
            "mandrill" => new[] { "mandrill-hat", "mandrill" },
            "shadow" => new[] { "mandrill" },
            _ => new[] { person },
        };

        static readonly Dictionary<string, string[]> Fallbacks = new()
        {
            ["idle"] = new[] { "idle", "putdown" },
            ["talk"] = new[] { "talk", "cheer" },
            ["walk"] = new[] { "walk", "move", "run" },
            ["run"] = new[] { "run", "move", "walk" },
            ["aim"] = new[] { "aim", "armed-idle", "guard", "idle" },
            ["shaky-aim"] = new[] { "aimshake", "armed-idle", "idle" },
            ["lance-block"] = new[] { "block", "lance", "idle" },
            ["hurt"] = new[] { "hurt" },
            ["fall"] = new[] { "fall", "knockdown", "death" },
            ["wounded"] = new[] { "wounded", "fall", "kneel", "weak" },
            ["down"] = new[] { "weak", "knockdown", "death" },
            ["getup"] = new[] { "getup" },
            ["overload"] = new[] { "rise", "getup", "hurt" },
            ["climb"] = new[] { "climb", "ladder-climb", "run", "idle" },
            ["mount"] = new[] { "ladder-mount", "climb", "idle" },
            ["land"] = new[] { "ladder-land", "idle" },
            ["door-in"] = new[] { "door-in", "walk" },
            ["take-arc"] = new[] { "shield", "hurt" },
            ["hold-back"] = new[] { "rescue", "interact" },
            ["hatch"] = new[] { "jump", "run", "idle" },
            ["burst"] = new[] { "shadow", "move", "idle" },
            ["case"] = new[] { "case", "interact", "talk" },
            ["tag-slap"] = new[] { "plate", "interact" },
        };

        LayeredClip Clip(Puppet p, string motion)
        {
            if (!Fallbacks.TryGetValue(motion, out var names)) names = new[] { motion, "interact", "talk" };
            foreach (var name in names)
                foreach (var look in p.looks)
                    if (level.assets.Clip(look + "-" + name) is { } clip && clip) return clip;
            return null;
        }

        /// The weapon held on somebody: one frame of a motion that has it in the hands (standing armed, it hangs on the back).
        LayeredClip Aimed(Puppet p)
        {
            var (name, frame) = p.person switch { "gorilla" => ("gorilla-aimshake", 0), "giraffe" => ("giraffe-homing-shot-1", 5), _ => ("", 0) };
            if (name == "") return Clip(p, "aim");
            if (level.assets.Clip(name) is not { } from || !from || from.FrameCount <= frame) { Missing("action " + name); return Clip(p, "aim"); }
            if (stills.TryGetValue(name, out var still) && still) return still;
            still = ScriptableObject.CreateInstance<LayeredClip>();
            still.name = still.id = name + "-held"; still.body = new[] { from.body[frame] }; still.frameSeconds = new[] { 1f };
            return stills[name] = still;
        }
        readonly Dictionary<string, LayeredClip> stills = new();

        /// What it does from now on when it stands, and while it speaks; null: its usual self again.
        void Rest(Puppet p, LayeredClip rest, LayeredClip talk = null)
        {
            p.rest = rest;
            p.npc.SetRest(rest ? rest : Clip(p, "idle"));
            p.npc.SetTalk(talk ? talk : rest ? rest : Clip(p, "talk"));
        }

        /// Only the picture of this very motion.
        LayeredClip Own(Puppet p, string motion)
        {
            foreach (var look in p.looks) if (level.assets.Clip(look + "-" + motion) is { } clip && clip) return clip;
            return null;
        }

        /// Something falls from a hand on the floor: whoever lies wounded breathes his last.
        void LastBreath(bool instant)
        {
            foreach (var p in puppets)
                if (p.lies && Own(p, "die") is { } die) { p.lies = false; p.npc.Perform(die, stay: true, atEnd: instant); }
        }

        void Cast()
        {
            var script = StoryScript.Main;
            var names = new List<string>();
            if (!Strolling) names.AddRange(Four);
            void Add(string who) { if (!string.IsNullOrEmpty(who) && !names.Contains(who) && script.IsPerson(who) && !(Strolling && IsHero(who))) names.Add(who); }
            foreach (var pl in Scene.places) foreach (var s in pl.spots) Add(s.what);
            foreach (var r in Scene.rows) if (r.type == "act") foreach (var w in r.who) Add(w);
            foreach (var who in names)
            {
                int count = 1;
                foreach (var pl in Scene.places) foreach (var s in pl.spots) if (s.what == who) count = Mathf.Max(count, s.count);
                for (int n = 0; n < count; n++) Make(who, n);
            }
        }

        void Make(string person, int n)
        {
            var p = new Puppet { person = person, n = n, looks = Looks(Scene.id, person, n), big = person is "tapirmech" or "liger" or "mandrill" or "apeknight" };
            var idle = Clip(p, "idle");
            var go = new GameObject("剧情-" + person + (n > 0 ? n.ToString() : ""));
            go.transform.SetParent(transform, false);
            p.go = go;
            p.body = go.AddComponent<DepthBody>();
            p.body.shadow = WorldUtil.Shadow(go.transform, .7f);
            var view = go.AddComponent<LayeredCharacterView>();
            view.holds = level.assets.holds;
            view.SetMaterial(level.assets.flashMaterial);
            p.npc = go.AddComponent<NpcIdle>();
            p.npc.ownOnEach = true;
            p.npc.Role = Resident.None;
            if (!idle)
            {   // nobody has drawn this one yet: it speaks and takes its place, unseen
                Debug.Log($"[Story] {Scene.id}: no picture of {person} yet ({string.Join(", ", p.looks)})");
                idle = level.assets.Clip("meerkat-idle");
                p.looks = new[] { "meerkat" }; p.drawn = false;
                view.tint = Color.clear;
                p.body.shadow.gameObject.SetActive(false);
            }
            p.npc.Init(view, idle, p.body, Clip(p, "talk"));
            p.npc.SetWalkClip(Clip(p, "walk"));
            p.walk = go.AddComponent<NpcWalk>();
            puppets.Add(p);
        }

        internal IReadOnlyList<Puppet> Everybody => puppets;
        internal IEnumerable<Puppet> People(string who)
        {
            foreach (var p in puppets) if (p.person == who) yield return p;
        }
        internal Puppet One(string who)
        {
            foreach (var p in puppets) if (p.person == who) return p;
            return null;
        }
        /// Where this one of the four ended up; null when it is no longer in the room.
        internal Vector2? StandsAt(string hero) => One(hero) is { off: false } p ? p.goal : null;

        /// Everybody but the four who is still in the room: the clips they go by, where, and which way they look.
        internal IEnumerable<Staying> WhoStays()
        {
            foreach (var p in puppets)
                if (!IsHero(p.person) && !p.off && p.drawn)
                    foreach (var look in p.looks)
                        if (level.assets.Clip(look + "-idle"))
                        {
                            yield return new Staying { look = look, at = p.goal, side = Mathf.Sign(p.go.transform.localScale.x), height = p.body.height, held = p.npc.Held };
                            break;
                        }
        }
        internal struct Staying { internal string look; internal Vector2 at; internal float side, height; internal LayeredClip held; }

        /// Where the art has a seat of its own for somebody: the two patients in 医务室's beds (x, depth, height), looking left.
        static bool Seat(string room, string person, int n, out Vector3 seat)
        {
            seat = room == "t1" && person == "student" ? new Vector3(n == 0 ? 19.95f : 22.65f, 5.7f, 1.25f) : default;
            return seat != default;
        }

        /// A picture of this one as it stands, for its card.
        internal Sprite Figure(Puppet p) => p.drawn && Clip(p, "idle") is { } clip && clip.FrameCount > 0 ? clip.body[0] : null;

        void Off(Puppet p, bool off) { p.off = off; p.go.SetActive(!off); }

        // ------------------------------------------------------------------ where

        const float People_ = .52f, Things = .7f;   // how deep into the room people and things stand unless the script says

        Vector2 Place(StorySpot s, bool person)
        {
            float x = Painted.TryGetValue((place != null ? place.room : "", s.what), out var drawn) ? drawn : Mathf.Lerp(RoomSpace.MinX, RoomSpace.MaxX, s.x / 100f);
            float d = s.y >= 0f ? DepthBody.DepthAt(Mathf.Lerp(RoomSpace.Top, RoomSpace.Bottom, s.y / 100f)) : DepthBody.MaxDepth * (person ? People_ : Things);
            return Free(new Vector2(x, d));
        }

        static Vector2 Free(Vector2 at)
        {
            at.x = Mathf.Clamp(at.x, LevelDirector.RoomMinX + .5f, LevelDirector.RoomMaxX - .5f);
            at.y = Mathf.Clamp(at.y, .3f, DepthBody.MaxDepth - .3f);
            return RoomSpace.Walk != null ? RoomSpace.Walk.Nearest(at) : at;
        }

        StorySpot SpotIn(StoryPlace pl, string what)
        {
            foreach (var s in pl.spots) if (s.what == what) return s;
            return null;
        }

        /// A thing or a person of the place; false when it has neither.
        internal bool Find(string what, out Vector2 at)
        {
            at = default;
            if (string.IsNullOrEmpty(what)) return false;
            if (One(what) is { off: false } p) { at = p.goal; return true; }
            if (what == "左边出口") { at = Free(new Vector2(LevelDirector.RoomMinX + .8f, DepthBody.MaxDepth * People_)); return true; }
            if (what == "右边出口") { at = Free(new Vector2(LevelDirector.RoomMaxX - .8f, DepthBody.MaxDepth * People_)); return true; }
            if (OnWall.TryGetValue((place.room, what), out var up)) { at = new Vector2(up.x, DepthBody.MaxDepth + 2f); return true; }   // up on the wall
            if (SpotIn(place, what) is not { } s) return false;
            at = Place(s, StoryScript.Main.IsPerson(what));
            return true;
        }

        void Enter(StoryPlace to, bool first)
        {
            place = to;
            foreach (var l in lifts) if (l) Destroy(l.gameObject);
            lifts.Clear(); hanging.Clear();
            if (!Strolling && (!first || to.room != level.CurrentRoom) && level.ShowStoryRoom(to.room)) RoomShown = to.room;
            Furnish(to);
            // who walks in at the start of the scene
            int four = 0;
            foreach (var p in puppets)
            {
                p.moving = false; p.walk.Target = null; p.faceX = float.NaN;
                p.npc.AtEase(); p.body.height = 0f; p.seated = false;
                if (Seat(to.room, p.person, p.n, out var seat) && SpotIn(to, p.person) != null)
                {
                    Off(p, false); Put(p, seat); Turn(p, -1f);
                    p.body.height = seat.z; p.seated = true;
                    p.body.shadow.gameObject.SetActive(false);
                }
                else if (SpotIn(to, p.person) is { } s)
                {
                    Off(p, first && Array.IndexOf(Scene.late, p.person) >= 0);
                    var at = Place(s, true) + new Vector2((p.n - (s.count - 1) / 2f) * (Wide(p) + .15f), (p.n % 2) * .45f);
                    if (IsHero(p.person) && s.y < 0f) at.y += (Array.IndexOf(Four, p.person) - 1.5f) * .5f;
                    Put(p, Free(at));
                }
                else if (IsHero(p.person))
                {
                    int k = four++;
                    Put(p, Free(new Vector2(LevelDirector.RoomMinX + 1.2f + k * .95f, DepthBody.MaxDepth * (People_ + (k % 2 == 0 ? .1f : -.08f)))));
                    Off(p, Scene.enter == "ladder" && first);
                }
                else Off(p, true);
            }
            if (Scene.id == "3-H-1" && One("mandrill") is { off: false } dead && Own(dead, "lie") is { } fell)
            {   // where he was left
                Rest(dead, fell); dead.npc.AtEase(); dead.fallen = true;
                Put(dead, new Vector2(dead.goal.x + 1.5f, DepthBody.MaxDepth * .8f));
            }
            if (Scene.id == "2-F-1" && One("gorilla") is { } first1 && One("zebra") is { } last1)
            {   // it is 巴克 who has to face him: he goes ahead
                var there = first1.goal; Put(first1, last1.goal); Put(last1, there);
            }
            if (!Strolling) Spread(to);
            if (Strolling) foreach (var p in People("porter")) StartCoroutine(Carry(p));
            // where a boss lay a moment ago nobody is simply there: they come over from the door at the far end
            if (Strolling && level.Node.kind == NodeKind.Boss)
                foreach (var p in puppets) if (!p.off) StartCoroutine(ComeOver(p, SpotIn(to, "铁门") is { } door ? Place(door, false).x : LevelDirector.RoomMaxX - 1f));
            // those already here look at each other, those coming in look ahead
            foreach (var p in puppets) Turn(p, IsHero(p.person) ? 1f : -1f);
        }

        System.Collections.IEnumerator ComeOver(Puppet p, float fromX)
        {
            var at = p.goal;
            Off(p, true);
            running++;   // nothing is said before they are in the room
            yield return new WaitForSeconds(2f);
            running--;
            Put(p, new Vector2(fromX, at.y));
            Go(p, at, false, false, float.NaN);
        }

        /// How much of the picture's width this one takes, standing.
        static float Wide(Puppet p) => p.big ? 2.9f : p.person switch { "gorilla" => 1.8f, "rhino" => 1.65f, "kits" => .8f, _ => 1.35f };

        const float Tall = 2.4f;   // so much deeper into the room, and one is seen over the head of the other

        /// How far the two would cover each other standing there, 0 to 1.
        static float Cover(Puppet p, Vector2 at, Puppet q)
        {
            float wide = (Wide(p) + Wide(q)) / 2f, dx = Mathf.Abs(q.goal.x - at.x), dy = Mathf.Abs(q.goal.y - at.y);
            return dx < wide && dy < Tall ? (1f - dx / wide) * (1f - dy / Tall) : 0f;
        }

        /// The nearest place to `want` where this one covers nobody and nobody covers it.
        Vector2 Settle(Puppet p, Vector2 want)
        {
            Vector2 best = p.goal; float least = float.MaxValue;
            for (int i = -14; i <= 14; i++)
                for (int k = -3; k <= 3; k++)
                {
                    var spot = want + new Vector2(i * .25f, k * .5f);
                    if (spot.x < LevelDirector.RoomMinX + .6f || spot.x > LevelDirector.RoomMaxX - .6f || spot.y < .3f || spot.y > DepthBody.MaxDepth - .3f) continue;
                    if (RoomSpace.Walk != null && !RoomSpace.Walk.Free(spot.x, spot.y)) continue;
                    float cost = Mathf.Abs(i) * .25f + Mathf.Abs(k) * .6f + (InLine(p, spot) ? 40f : 0f);
                    foreach (var q in puppets)
                        if (q != p && !q.off)
                        {
                            if (q.fallen && Mathf.Abs(q.goal.x - spot.x) < BodyHalf && Mathf.Abs(q.goal.y - spot.y) < BodyDeep) cost += 30f;
                            float c = Cover(p, spot, q);
                            if (c > .1f) cost += 2f + 14f * c;
                        }
                    if (cost < least) { least = cost; best = spot; }
                }
            return best;
        }

        /// Before somebody speaks: whoever of the four covers another, or is covered, takes a step aside; never the speaker.
        void Loosen(string speaks, bool instant)
        {
            if (Strolling) return;
            foreach (var p in puppets)
            {
                if (!IsHero(p.person) || p.person == speaks || p.off || p.seated || p.fallen || p.shielded || Holding(p)) continue;
                float worst = 0f;
                foreach (var q in puppets) if (q != p && !q.off && !q.fallen && q.drawn && !(Holding(q) && q == held)) worst = Mathf.Max(worst, Cover(p, p.goal, q));
                if (worst < .2f && !InLine(p, p.goal)) continue;
                var to = Settle(p, p.goal);
                if ((to - p.goal).sqrMagnitude < .09f) continue;
                float side = Mathf.Sign(p.go.transform.localScale.x);
                Go(p, to, false, instant, to.x + side * 9f);
            }
        }

        /// The script page puts the four a step or two apart: far enough here that nobody covers another, clear of the big ones.
        void Spread(StoryPlace to)
        {
            const float Clear = 3.1f;
            var four = new List<Puppet>();
            foreach (var p in puppets) if (IsHero(p.person) && !p.off && !p.seated && SpotIn(to, p.person) != null) four.Add(p);
            if (four.Count < 2) return;
            four.Sort((a, b) => b.goal.x.CompareTo(a.goal.x));
            float last = float.MaxValue, wide = 0f;
            foreach (var p in four)
            {
                float x = Mathf.Min(p.goal.x, last - (wide + Wide(p)) / 2f);
                foreach (var q in puppets) if (q.big && !q.off && x <= q.goal.x && x > q.goal.x - Clear) x = q.goal.x - Clear;
                Put(p, Free(new Vector2(x, p.goal.y)));
                last = x; wide = Wide(p);
            }
        }

        void Put(Puppet p, Vector2 at)
        {
            p.goal = at; p.moving = false; p.walk.Target = null;
            p.body.x = at.x; p.body.depth = at.y;
        }

        static void Turn(Puppet p, float side)
        {
            if (Mathf.Abs(side) < .05f || p.seated) return;
            var s = p.go.transform.localScale;
            s.x = Mathf.Abs(s.x) * Mathf.Sign(side);
            p.go.transform.localScale = s;
        }
        void LookAt(Puppet p, string what)
        {
            if (what == p.person) return;
            if (Find(what, out var at)) Turn(p, at.x - p.goal.x);
        }

        /// A free place to stand beside `what`: in front of a thing, a step to the side of a person.
        Vector2 Beside(Puppet p, string what, float reach = 0f, bool together = false)
        {
            if (!Find(what, out var at)) return p.goal;
            var other = One(what);
            bool person = other != null;
            float want = reach > 0f ? reach : other != null && other.fallen ? BodyHalf + .3f : person ? (other.big || p.big ? 2.3f : 1.35f) : 0f;
            float side = p.goal.x <= at.x ? -1f : 1f;
            if (!person) at.y = Mathf.Max(.4f, at.y - .55f);
            Vector2 best = at; float least = float.MaxValue;
            for (int i = 0; i <= 7; i++)
                for (int k = -2; k <= 2; k++)
                    foreach (float s in new[] { side, -side })
                    {
                        var spot = new Vector2(at.x + s * (want + i * .95f), at.y + k * .55f);
                        if (spot.x < LevelDirector.RoomMinX + .6f || spot.x > LevelDirector.RoomMaxX - .6f || spot.y < .3f || spot.y > DepthBody.MaxDepth - .3f) continue;
                        float cost = i * .95f + Mathf.Abs(k) * .5f + (s == side ? 0f : Scene.id == "3-F-2" || together ? 40f : 1.6f);
                        if (RoomSpace.Walk != null && !RoomSpace.Walk.Free(spot.x, spot.y)) cost += 20f;
                        if (InLine(p, spot)) cost += 40f;
                        foreach (var q in puppets)
                            if (q != p && !q.off)
                            {
                                var gap = q.goal - spot;
                                if (q.fallen && Mathf.Abs(gap.x) < BodyHalf && Mathf.Abs(gap.y) < BodyDeep) cost += 30f;
                                if (Cover(p, spot, q) is > .08f and var c) cost += 3f + 14f * c;
                            }
                        if (cost >= least) continue;
                        least = cost; best = spot;
                    }
            return Free(best);
        }

        const float WalkSpeed = 3.4f, RunSpeed = 6.2f, Longest = 3.2f;   // nobody is watched walking for longer than this

        void Go(Puppet p, Vector2 to, bool run, bool instant, float faceX)
        {
            if (p.seated) return;
            Off(p, false);
            p.faceX = faceX;
            float far = Vector2.Distance(p.At, to);
            p.goal = to;
            if (instant || far < .12f) { Arrive(p); return; }
            float speed = Mathf.Max(run ? RunSpeed : WalkSpeed, far / Longest);
            p.npc.AtEase();
            p.npc.SetWalkClip(Clip(p, run || speed > 4.6f ? "run" : "walk"));
            p.walk.Speed = speed;
            p.walk.Target = () => p.goal;
            p.moving = true;
            p.by = now + far / speed * 1.35f + .6f;   // round a table at most; then it is simply there
        }

        void Arrive(Puppet p)
        {
            Put(p, p.goal);
            if (!float.IsNaN(p.faceX)) Turn(p, p.faceX - p.goal.x);
        }

        // ------------------------------------------------------------------ rows

        internal bool Busy
        {
            get
            {
                if (now < busyUntil || running > 0) return true;
                foreach (var p in puppets) if (p.moving) return true;
                return false;
            }
        }

        void Hold(float seconds) => busyUntil = Mathf.Max(busyUntil, now + seconds);

        /// Act the beat that starts at `row`. `instant`: only its outcome (a machine that catches up, a scene being skipped).
        internal void Run(int row, bool instant)
        {
            int end = Scene.BeatEnd(row);
            if (instant) foreach (var p in puppets) if (p.moving) Arrive(p);
            Speaker(null); closeupOn = false;
            for (int i = row; i < end; i++) { Do(Scene.rows[i], instant); Direct(i, instant); }
        }

        void Do(StoryRow r, bool instant)
        {
            switch (r.type)
            {
                case "act": foreach (var w in r.who) if (Strolling && IsHero(w)) return; Act(r, instant); break;
                case "line":
                    Loosen(r.Who, instant);
                    if (!instant) Speaker(r.Who);
                    break;
                case "filter":
                    if (r.what is "white" or "red" && r.seconds > 0f && r.seconds < 1f) { if (!instant) { Flash(r.what, r.seconds); Hold(r.seconds + .35f); } }
                    else { Tint(r.what, instant ? 0f : Mathf.Max(.8f, r.seconds)); if (!instant) Hold(Mathf.Min(r.seconds, 2f)); }
                    break;
                case "sound": Sound(r.what, instant); if (r.what.Contains("crowd-cheer")) foreach (var p in People("gambler")) if (!instant && Own(p, "cheer") is { } cheer) p.npc.Perform(cheer);
                    if (r.what.Contains("guard-last")) LastBreath(instant); break;
                case "wait": Loosen(null, instant); if (Scene.id == "3-F-1") LockOn("gorilla"); if (!instant) Hold(Mathf.Min(r.seconds, 3f)); break;
                case "news": if (!instant && r.text.Length == 0) { stage.Knocks(r.seconds, r.what == "flat"); Hold(r.seconds); } break;
                case "shot": Shot(r, instant); break;
            }
        }

        void Shot(StoryRow r, bool instant)
        {
            if (!string.IsNullOrEmpty(r.place) && r.place != place.name)
            {
                foreach (var pl in Scene.places)
                    if (pl.name == r.place)
                    {
                        if (instant) Enter(pl, false); else StartCoroutine(Elsewhere(pl, r));
                        if (!instant) return;
                        break;
                    }
            }
            if (Strolling) return;
            float seconds = Mathf.Max(.6f, r.seconds);
            switch (r.what)
            {
                case "black": if (!instant) { stage.FadeTo(1f, seconds); Hold(seconds + .1f); } break;
                case "cut" when Scene.id == "3-F-2" && r == Scene.rows[^1]: if (!instant) { stage.FadeTo(1f, .9f); Hold(1f); } break;   // straight on to the next fight: the room is not shown again
                case "cut": Look(r.target, 1f, 0f); if (r.target == "肖莱城" && !instant) { StartCoroutine(CityLights()); Hold(Mathf.Max(4f, r.seconds)); } if (stage.FadeAlpha > 0f) stage.FadeTo(0f, .6f); break;
                case "pan": Look(r.target, OnWall.ContainsKey((place.room, r.target)) ? .66f : 1f, instant ? 0f : seconds); if (!instant) Hold(seconds * .8f); break;
                case "push": Look(r.target, .66f, instant ? 0f : seconds); if (!instant) { Closeup(r.target); Hold(CloseupOf(r.target) != null ? seconds + .8f : seconds * .7f); } break;
                case "player": Look("gorilla", 1f, instant ? 0f : seconds); break;
            }
        }

        /// The scene goes on in another room: dark, the other room, light again.
        IEnumerator Elsewhere(StoryPlace to, StoryRow r)
        {
            running++;
            stage.FadeTo(1f, .45f);
            for (float t = 0f; t < .8f && stage.FadeAlpha < .98f; t += Time.unscaledDeltaTime) yield return null;
            Enter(to, false);
            if (string.IsNullOrEmpty(r.target)) FirstLook(); else Look(r.target, 1f, 0f);
            yield return null;
            stage.FadeTo(0f, .7f);
            yield return new WaitForSecondsRealtime(.4f);
            running--;
        }

        void Act(StoryRow r, bool instant)
        {
            var cast = new List<Puppet>();
            foreach (var w in r.who) cast.AddRange(People(w));
            if (cast.Count == 0) return;
            bool there = Find(r.target, out var at);
            if (!instant && r.what is not ("stand" or "face")) Watch(cast[0]);
            switch (r.what)
            {
                case "land": Land(cast, there ? at : cast[0].goal, instant); return;
                case "fetch": cast[0].npc.AtEase(); StartCoroutine(Fetch(cast[0], Free(at), instant)); return;
                case "scrape": cast.RemoveRange(1, cast.Count - 1); break;   // one of them; the others go on looking at their slips
                case "climb": case "ladder": Climb(cast, r.target, there ? at : cast[0].goal, instant); return;
            }
            // walking somewhere together, whoever is nearest gets there first: nobody passes the others on the way
            if (r.what is "walk" or "run" && there && r.who.Length > 2)
            {
                float toX = at.x;
                cast.Sort((a, b) => Mathf.Abs(a.goal.x - toX).CompareTo(Mathf.Abs(b.goal.x - toX)));
            }
            foreach (var p in cast)
            {
                if (Holding(p) && !(r.what == "fall" && p == held)) continue;   // the two are one picture until he lets go
                bool wasOff = p.off;
                if (wasOff) Off(p, false);
                if (p == Aiming && r.what is not ("aim" or "shaky-aim")) Aiming = AimedAt = null;
                switch (r.what)
                {
                    case "stand":
                        if (p.person != "ibis") Rest(p, null);   // she keeps hold of the page
                        p.npc.AtEase();
                        if (there && r.target != p.person)
                        {
                            if (Mathf.Abs(at.x - p.goal.x) > 3f) Go(p, Beside(p, r.target), false, instant || wasOff, at.x);
                            else LookAt(p, r.target);
                        }
                        break;
                    case "face": LookAt(p, r.target); break;
                    case "aim": LookAt(p, r.target); Rest(p, Aimed(p)); p.npc.AtEase(); Aim(p, r.target, instant); break;
                    case "walk": case "run": if (there) Go(p, Beside(p, r.target, together: r.who.Length > 2), r.what == "run", instant, at.x); break;
                    case "advance": if (there) Go(p, Free(new Vector2(Foremost(p, at.x) + 3.2f * Mathf.Sign(p.goal.x - at.x), at.y)), false, instant, at.x); break;
                    case "backstep":
                    {
                        LookAt(p, r.target);
                        if (r.target == "ibis") foreach (var q in People("ibis")) { Rest(q, null); q.npc.AtEase(); }   // the sleeve is pulled out of her hands
                        float side = there ? Mathf.Sign(p.goal.x - at.x) : -Mathf.Sign(p.go.transform.localScale.x);
                        Go(p, Settle(p, Free(p.goal + new Vector2(side * 1.4f, 0f))), false, instant, p.goal.x - side * 3f);
                        break;
                    }
                    case "door-in": case "hatch": case "burst":
                        if (r.target == "铁门") OpenWellDoor();
                        if (r.what == "burst" && instant) TearDuct(true);
                        if (instant) Off(p, true);
                        else StartCoroutine(Away(p, r.what, !there ? p.goal : r.target == "铁门" && place.room == "schoolroom" ? new Vector2(at.x, DepthBody.MaxDepth - .35f) : at));
                        break;
                    case "wounded":   // down already, and speaking where it lies
                        LookAt(p, r.target);
                        p.npc.Perform(Clip(p, "wounded"), stay: true, atEnd: true, spoken: Own(p, "laytalk"));
                        p.lies = p.fallen = true;
                        MakeRoom(p);
                        break;
                    case "down": case "fall":
                        LookAt(p, r.target);
                        if (r.what == "fall" && LetGo(p, instant)) break;
                        if (r.what == "fall" && p.shielded) { p.shielded = false; if (!instant) Hold(.5f); break; }
                        if (p.person == "tapirmech") StartCoroutine(Smoulder(p));
                        if (p.person == "liger" && Own(p, "rise")) { p.fallen = true; p.npc.Perform(Own(p, "death"), stay: true, atEnd: true); MakeRoom(p); break; }
                        if (Own(p, "lie") is { } lie)
                        {   // down, and breathing where it lies
                            p.fallen = true; MakeRoom(p); Rest(p, lie);
                            if (instant || r.what == "down") p.npc.AtEase(); else { p.npc.Perform(Own(p, "fall")); Hold(2f); }   // "down": it lay there already
                            if (!instant) StartCoroutine(Arcs(p, 9f, 1.6f, 1.4f));
                            break;
                        }
                        p.npc.Perform(Clip(p, r.what), stay: true, atEnd: instant);
                        if (!instant && r.what != "down") Hold(1f);
                        break;
                    case "getup": case "overload":
                        Rest(p, null); p.fallen = p.shielded = false;
                        if (!instant && r.what == "overload") StartCoroutine(Arcs(p, 2.6f, 1.7f, 2.2f));
                        if (!instant) Perform(p, r.what); else p.npc.AtEase();
                        break;
                    case "hold-back": HoldBack(p, One(r.target), instant); break;
                    case "main-switch": StartCoroutine(PullSwitch(p, instant)); break;
                    case "well-door": StartCoroutine(OpenDoor(p, instant)); break;
                    case "shaky-aim": LookAt(p, r.target); Rest(p, Clip(p, r.what)); p.npc.AtEase(); Aim(p, r.target, instant); if (!instant) Hold(1.4f); break;
                    case "scrape":
                        if (!instant && Own(p, "wipe") is { } wipe) { if (there) Go(p, new Vector2(at.x - .7f, at.y), false, false, at.x); Rest(p, wipe); Hold(2.4f); FxBurst.Play("steam-puff", p.body.GroundPoint + Vector3.up * .15f, p.body.SortingOrder + 1); }
                        break;
                    case "shaky-take": case "sleeve":
                    {
                        bool page = r.what == "shaky-take";
                        LookAt(p, r.target);
                        if (!instant && there) Go(p, Beside(p, r.target, 1.15f), false, true, at.x);
                        Rest(p, Own(p, page ? "tremble" : "beg"), page ? Own(p, "page-talk") : null);
                        if (!instant && Own(p, page ? "takepage" : "grab") is { } reach) { p.npc.Perform(reach); Hold(ClipPlayer.Cycle(reach)); } else p.npc.AtEase();
                        break;
                    }
                    case "take-arc":
                        if (instant) { p.npc.Perform(Clip(p, "fall"), stay: true, atEnd: true); p.shielded = true; break; }
                        LookAt(p, "tapirmech");
                        if (Own(p, "shield") is { } shield) { StartCoroutine(Shielded(p, shield)); break; }
                        Perform(p, r.what);
                        break;
                    case "hurt" when p.shielded: break;
                    case "lance-block":
                        LookAt(p, r.target);
                        p.npc.Perform(Clip(p, r.what), stay: true);
                        if (!instant) Hold(.8f);
                        break;
                    default:   // one motion
                        if (r.what == "interact" && r.target == "铁门") { if (instant) OpenWellDoor(); else StartCoroutine(After(.6f, OpenWellDoor)); }
                        if (r.what == "interact" && r.target == "铁笼") { if (instant) Take("铁笼"); else StartCoroutine(After(.5f, () => Take("铁笼"))); }
                        if (r.what == "interact" && r.target is "铁牌" or "臂章") { if (instant) Take(r.target); else { string taken = r.target; StartCoroutine(After(.5f, () => Take(taken))); } }
                        // one motion of the hands: reach out, take, give
                        if (instant) break;
                        if (there && r.target != p.person && Mathf.Abs(at.x - p.goal.x) > 2.6f) StartCoroutine(GoAndDo(p, r, at));
                        else { LookAt(p, r.target); Perform(p, r.what); }
                        break;
                }
            }
        }

        /// The one of the four nearest to `p`, on the way to x.
        float Foremost(Puppet p, float x)
        {
            foreach (var q in puppets) if (IsHero(q.person) && !q.off && Mathf.Abs(q.goal.x - p.goal.x) < Mathf.Abs(x - p.goal.x)) x = q.goal.x;
            return x;
        }

        const float BodyHalf = 2.5f, BodyDeep = .8f;

        /// Whoever stands where this one lies steps to its left.
        void MakeRoom(Puppet body)
        {
            int k = 0;
            foreach (var q in puppets)
            {
                if (q == body || q.off || q.seated || Mathf.Abs(q.goal.x - body.goal.x) > BodyHalf || Mathf.Abs(q.goal.y - body.goal.y) > BodyDeep) continue;
                Put(q, Free(new Vector2(body.goal.x - BodyHalf - .5f - k * 1.6f, body.goal.y + (k % 2 == 0 ? -.3f : .8f))));
                Turn(q, 1f); k++;
            }
        }

        static IEnumerator After(float seconds, Action then) { yield return new WaitForSecondsRealtime(seconds); then(); }

        /// The arc meant for another, and the fall it throws him into.
        IEnumerator Shielded(Puppet p, LayeredClip shield)
        {
            running++; p.shielded = true;
            p.npc.Perform(shield, stay: true);
            StartCoroutine(Arcs(p, 1.3f, .6f, 1.6f));
            FxBurst.Play("rail-hit", p.body.GroundPoint + new Vector3(.5f * Mathf.Sign(p.go.transform.localScale.x), 1f), p.body.SortingOrder + 3, light: 1f, glow: new Color(.5f, .75f, 1f), flicker: .5f);
            yield return new WaitForSecondsRealtime(ClipPlayer.Cycle(shield));
            p.npc.Perform(Clip(p, "fall"), stay: true);
            yield return new WaitForSecondsRealtime(.6f);
            running--;
        }

        void Perform(Puppet p, string motion)
        {
            var clip = Clip(p, motion);
            if (!clip) { Hold(.4f); return; }
            p.npc.Perform(clip);
            Hold(Mathf.Clamp(ClipPlayer.Cycle(clip), .35f, 1.6f));
        }

        IEnumerator GoAndDo(Puppet p, StoryRow r, Vector2 at)
        {
            running++;
            Go(p, Beside(p, r.target), false, false, at.x);
            while (p.moving) yield return null;
            Perform(p, r.what);
            running--;
        }

        /// Out of the picture at a door, a shaft or a hatch; 叼来铁牌 only runs there.
        IEnumerator Away(Puppet p, string how, Vector2 to)
        {
            running++;
            Watch(p);
            var clip = Clip(p, how == "door-in" ? "walk" : how);
            Go(p, how == "hatch" ? Free(new Vector2(to.x - 1f, to.y)) : Free(to), how != "door-in", false, float.NaN);
            if (how == "burst" && clip) p.npc.SetWalkClip(clip);
            while (p.moving) { if (how == "burst" && p.body.x < -3.2f) TearDuct(false); yield return null; }
            {
                if (how == "burst") TearDuct(false);
                if (how == "door-in" && Clip(p, "door-in") is { } door)
                {
                    p.npc.Perform(door, stay: true);
                    yield return new WaitForSecondsRealtime(Mathf.Min(1f, ClipPlayer.Cycle(door)));
                }
                if (how == "hatch" && Own(p, "jump") is { } jump)
                {
                    Turn(p, 1f); p.npc.Perform(jump, stay: true);
                    yield return new WaitForSecondsRealtime(Mathf.Min(1.05f, ClipPlayer.Cycle(jump)));
                    for (float t = 0f; t < .4f; t += Time.unscaledDeltaTime) { p.body.x += 2.4f * Time.unscaledDeltaTime; p.body.height -= t * 16f * Time.unscaledDeltaTime; yield return null; }
                    p.body.height = 0f;
                }
                Off(p, true);
            }
            running--;
        }

        // ------------------------------------------------------------------ 云梯

        SkyLift.Rider RiderOf(Puppet p, bool up) => new() { npc = p.npc, climb = Clip(p, "climb"), land = Clip(p, up ? "mount" : "land") };

        void Land(List<Puppet> cast, Vector2 at, bool instant)
        {
            for (int i = 0; i < cast.Count; i++)
            {
                var spot = Free(new Vector2(at.x + (i - (cast.Count - 1) / 2f) * 1.5f, DepthBody.MaxDepth * People_ + (i % 2 == 0 ? .35f : -.35f)));
                Off(cast[i], false); Put(cast[i], spot); Turn(cast[i], 1f);
            }
            if (instant) return;
            var riders = new List<SkyLift.Rider>();
            foreach (var p in cast) riders.Add(RiderOf(p, false));
            StartCoroutine(Down(SkyLift.DownWith(transform, riders, () => !LoadingScreen.Dark)));
        }

        IEnumerator Down(SkyLift lift)
        {
            running++;
            for (float t = 0f; lift && t < 8f; t += Time.deltaTime) yield return null;
            running--;
        }

        /// Where the plane lets its ladder down in this scene: 「云梯」, or the place the four climb from.
        internal bool LadderAt(out Vector2 at)
        {
            if (Find("云梯", out at)) return true;
            foreach (var r in Scene.rows) if (r.type == "act" && r.what == "ladder" && IsHero(r.Who)) return Find(r.target, out at);
            return false;
        }

        /// The ladder the plane lets down where the scene has one.
        void HangLadder()
        {
            if (Strolling || !LadderAt(out var at) || hanging.TryGetValue("云梯", out var there) && there) return;
            hanging["云梯"] = SkyLift.Hang(transform, at.x, at.y);
        }

        void Climb(List<Puppet> cast, string target, Vector2 at, bool instant)
        {
            if (instant) { foreach (var p in cast) Off(p, true); return; }
            StartCoroutine(ClimbAway(cast, target, at));
        }

        IEnumerator ClimbAway(List<Puppet> cast, string target, Vector2 at)
        {
            running++;
            for (int i = 0; i < cast.Count; i++)
                Go(cast[i], Free(new Vector2(at.x + (i == 0 ? -.3f : (i % 2 == 0 ? -1f : 1f) * (1.1f + i * .35f)), at.y - .15f)), true, false, at.x);
            bool walking = true;
            while (walking) { yield return null; walking = false; foreach (var p in cast) walking |= p.moving; }
            Vector2? hung = null;
            if (hanging.TryGetValue("云梯", out var rope) && rope) { hung = at; Destroy(rope.gameObject); hanging.Remove("云梯"); }
            var riders = new List<SkyLift.Rider>();
            foreach (var p in cast) riders.Add(RiderOf(p, true));
            var lift = SkyLift.UpWith(transform, riders, hung);
            lifts.Add(lift);
            yield return new WaitForSecondsRealtime(SkyLift.RidersUp(cast.Count));
            foreach (var p in cast) Off(p, true);
            if (lift) Destroy(lift.gameObject);
            lifts.Remove(lift);
            if (hung != null) HangLadder();   // it falls again for whoever comes next
            running--;
        }

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            if (!LoadingScreen.Dark) now += dt;
            foreach (var p in puppets)
                if (p.moving && ((p.At - p.goal).sqrMagnitude < .0016f || now >= p.by)) Arrive(p);
            TickLook(dt);
            TickTint(dt);
            TickCloseup(dt);
            TickScreens(dt);
        }

        void OnDestroy()
        {
            foreach (var b in beds.Values) if (b) Destroy(b.gameObject);
            DropTint();
            if (closeup) Destroy(closeup.gameObject);
            if (closeupShade) Destroy(closeupShade.gameObject);
        }
    }
}
