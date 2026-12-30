using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// What lies and stands in the scene's rooms, the pieces of the painting that change (a door opens, a duct is torn, the
    /// city's lights come back), and the motions two of them share.
    internal sealed partial class StoryTheatre
    {
        /// Where a thing the script names is in the painting (x); everything else stands where the script page puts it.
        static readonly Dictionary<(string room, string what), float> Painted = new()
        {
            [("t1", "病床")] = 18.2f,   // beside the two who lie there, not at the empty beds
            [("schoolroom", "门口")] = -6.6f, [("schoolroom", "课桌")] = 5f, [("schoolroom", "教室中央")] = 12f, [("schoolroom", "讲台")] = 19.6f,
            [("schoolroom", "ibis")] = 22.4f, [("schoolroom", "铁门")] = 28.6f,
            [("dawnroad", "肖莱城")] = 0f, [("dawnroad", "土路尽头")] = 28.5f,
            [("c4h-boss", "电缆井")] = -6.4f, [("c4h-boss", "检修口")] = -2.6f, [("c4h-boss", "shadow")] = 3.5f,
        };

        readonly Dictionary<string, SpriteRenderer> things = new();
        SpriteRenderer closeup, closeupShade;
        float closeupAt;
        bool closeupOn;

        static Sprite Picture(string name)
        {
            var art = Resources.Load<Sprite>("Sprites/" + name);
            if (!art) Missing("picture " + name);
            return art;
        }

        /// Art the scene cannot do without: never quietly nothing.
        static void Missing(string what) => Debug.LogError("[Story] missing " + what);

        /// Things of the scene that stay in the room when the players have it back; not hidden with the room's own people.
        internal Transform Set { get; private set; }

        /// A piece laid over the painting, under the people; x and y are its middle.
        SpriteRenderer Patch(string name, float x, float y, float alpha = 1f, int order = -20)
        {
            if (Picture(name) is not { } art || !art) return null;
            var sr = Thing(name, art, order);
            sr.transform.position = new Vector3(x, y) - art.bounds.center;
            sr.color = new Color(1f, 1f, 1f, alpha);
            return things[name] = sr;
        }

        SpriteRenderer Thing(string name, Sprite art, int order)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = art; sr.sortingOrder = order;
            return sr;
        }

        /// A thing on the floor at (x, depth); `key` is what the script calls it.
        void Lay(string key, string picture, Vector2 at)
        {
            Take(key);
            if (Picture(picture) is not { } art || !art) return;
            var sr = Thing(picture, art, DepthBody.Order(at.y) - 1);
            float s = DepthBody.Scale(at.y);
            sr.transform.localScale = new Vector3(s, s, 1f);
            sr.transform.position = new Vector3(at.x, DepthBody.ScreenY(at.y)) - new Vector3(art.bounds.center.x, art.bounds.min.y) * s;
            things[key] = sr;
        }

        void Take(string key)
        {
            if (things.TryGetValue(key, out var sr) && sr) Destroy(sr.gameObject);
            things.Remove(key);
        }

        /// The place's own things as the scene begins there.
        void Furnish(StoryPlace to)
        {
            foreach (var t in things.Values) if (t) Destroy(t.gameObject);
            things.Clear();
            if (screens) { DropScreens(); Destroy(screens.gameObject); screens = null; }   // the wall of screens stays in its room
            switch (to.room)
            {
                case "c4h-boss":
                    Patch("room-c4h-boss-duct", -7.17f, .45f);
                    foreach (var piece in FindObjectsByType<ParallaxPiece>(FindObjectsSortMode.None))   // the cable that hangs across the duct
                        if (piece.hangsFromTop && piece.anchorX < 0f) piece.gameObject.SetActive(false);
                    Pods();
                    break;
                case "t4" when Scene.id == "1-4": Patch("room-t4-citymap", 24.18f, 2.25f, order: -33); break;
                case "fin3a": if (SpotIn(to, "总闸") is { } sw) Lay("总闸", "story-prop-switch-up", SwitchAt(sw)); Screens(); break;
            }
            if (Scene.id == "1-3" && SpotIn(to, "铁笼") is { } cage)
            {   // the near bars go when it is opened, the far ones stay
                var at = Place(cage, true);
                Lay("铁笼里", "pupil-cage-square-back", at); Lay("铁笼", "pupil-cage-square", at);
                if (things.TryGetValue("铁笼里", out var far)) far.sortingOrder = DepthBody.Order(at.y) - 3;
                if (things.TryGetValue("铁笼", out var near)) near.sortingOrder = DepthBody.Order(at.y) + 5;
            }
            if (Scene.id == "1-0" && SpotIn(to, "铁牌") is { } plate) Lay("铁牌", "story-prop-plate", Place(plate, false));
            if (Scene.id == "2-3" && SpotIn(to, "臂章") is { } badge) Lay("臂章", "story-prop-badge", new Vector2(Place(badge, false).x, DepthBody.MaxDepth * .5f));
        }

        /// Glass tank beside glass tank before both walls, two rows deep, the desk between them. Who floats in them differs, and
        /// so does the way they hang.
        void Pods()
        {
            if (Set = level.ActorsRoot.Find("玻璃舱")) return;
            var hall = Set = new GameObject("玻璃舱").transform; hall.SetParent(level.ActorsRoot, false);
            string[] who = { "duiker-pod", "warthog-pod", "frog-pod", "hare-pod", "hippo-pod" };
            float back = DepthBody.MaxDepth - .35f, front = DepthBody.MaxDepth - 1.5f;
            int n = 0;
            void Row(float from, float to, float depth, int first)
            {
                for (float x = from; x <= to; x += 2.05f, n++)
                {
                    int k = (first + n) % who.Length;
                    var pod = level.assets.Clip(who[k]);
                    if (!pod) { Missing("action " + who[k]); continue; }
                    var go = new GameObject("玻璃舱" + n); go.transform.SetParent(hall, false);
                    var body = go.AddComponent<DepthBody>(); var view = go.AddComponent<LayeredCharacterView>();
                    view.holds = level.assets.holds; view.SetMaterial(level.assets.flashMaterial);
                    body.x = x; body.depth = depth;
                    if (n % 4 == 3) go.transform.localScale = new Vector3(-1f, 1f, 1f);
                    var life = go.AddComponent<NpcIdle>(); life.ownOnEach = true;
                    life.Init(view, pod, body); life.StartAt(n * 3 % pod.FrameCount);
                }
            }
            Row(-1.6f, 9.5f, back, 1); Row(-.55f, 8.5f, front, 2);
            Row(18.6f, 28f, back, 3); Row(19.65f, 27f, front, 0);
        }

        /// What is drawn for a thing the script names; null when it is part of the painting.
        internal Renderer[] Drawn(string what)
        {
            if (what == "玻璃舱" && place.room == "c4h-boss") return Set ? Set.GetComponentsInChildren<SpriteRenderer>(true) : new Renderer[0];
            if (what == "云梯") return hanging.TryGetValue(what, out var lift) && lift ? lift.GetComponentsInChildren<Renderer>(true) : null;
            return things.TryGetValue(what, out var sr) && sr ? new Renderer[] { sr } : null;
        }

        /// The things of this place a line speaks of.
        internal IEnumerable<string> Named(string text)
        {
            foreach (var s in place.spots)
                if (!StoryScript.Main.IsPerson(s.what) && (text.Contains(s.what) || (s.what switch
                    { "玻璃舱" => text.Contains("舱") || text.Contains("玻璃"), "配线总屏" => text.Contains("总屏"), "屏墙" => text.Contains("屏幕"), "总闸" => text.Contains("闸"), _ => false })))
                    yield return s.what;
        }

        Vector2 SwitchAt(StorySpot s) => new(Place(s, false).x, DepthBody.MaxDepth * .66f);

        /// What a push of the camera shows close: the thing itself, large, over the darkened room.
        string CloseupOf(string target) => (Scene.id, target) switch
        {
            ("1-0", "铁牌") or ("2-0", "铁牌") => "story-prop-plate-big",
            ("1-1", "办公桌") => "story-prop-transfer-big",
            ("1-5", "铜火盆") => "story-prop-page-big",
            ("3-6", "讲台") => "story-prop-ledgers-big",
            _ => null,
        };

        void Closeup(string target)
        {
            if (CloseupOf(target) is { } name && !(Scene.id == "3-6" && closeupAt > 0f)) CloseupPicture(name);
        }

        void CloseupPicture(string name)
        {
            if (closeupOn || Picture(name) is not { } art || !art || !Camera.main) return;
            var view = Camera.main.transform;
            if (!closeupShade)
            {
                closeupShade = WorldUtil.Rect(view, "剧情近景暗", new Vector3(0f, 0f, 10f), new Vector2(22f, 13f), Color.clear, 4910);
                closeupShade.transform.localPosition = new Vector3(0f, 0f, 10f);
                closeup = new GameObject("剧情近景").AddComponent<SpriteRenderer>();
                closeup.transform.SetParent(view, false); closeup.sortingOrder = 4911;
            }
            closeup.sprite = art; closeup.transform.localPosition = new Vector3(0f, .35f, 9f) - art.bounds.center * 2.4f;
            closeup.transform.localScale = new Vector3(2.4f, 2.4f, 1f);
            closeupOn = true; closeupAt = 0f;
        }

        void TickCloseup(float dt)
        {
            if (!closeupShade) return;
            closeupAt += closeupOn ? dt : 0f;
            float want = closeupOn && closeupAt > .7f ? 1f : 0f, a = Mathf.MoveTowards(closeup.color.a, want, dt * 3f);
            if (closeupAt == 0f) a = 0f;
            closeup.color = new Color(1f, 1f, 1f, a); closeupShade.color = new Color(.02f, .02f, .03f, .62f * a);
        }

        // ------------------------------------------------------------------ what changes

        void OpenWellDoor()
        {
            if (place.room == "schoolroom" && !things.ContainsKey("room-schoolroom-welldoor-open")) Patch("room-schoolroom-welldoor-open", 28.84f, -.55f);
        }

        void TearDuct(bool instant)
        {
            if (place.room != "c4h-boss" || things.ContainsKey("room-c4h-boss-duct-burst")) return;
            Take("room-c4h-boss-duct");
            Patch("room-c4h-boss-duct-burst", -7.17f, .45f);
            if (instant) return;
            for (int i = 0; i < 4; i++) FxBurst.Play("brick-fly", new Vector3(-6.6f + Random.Range(-.8f, 1f), Random.Range(-1.4f, 1.2f)), 1200, left: Random.value < .3f);
            FxBurst.Play("boss-dust", new Vector3(-5.8f, -2.2f), 1190, tint: new Color(.34f, .33f, .31f));
        }

        /// The city, one patch of windows after the other.
        IEnumerator CityLights()
        {
            var spots = new[] { new Vector2(-8.03f, -.46f), new Vector2(-4.75f, .03f), new Vector2(-1.9f, -.06f), new Vector2(.59f, -.1f), new Vector2(3.5f, -.42f), new Vector2(6.74f, -.55f) };
            var order = new[] { 2, 4, 0, 5, 1, 3 };
            yield return new WaitForSecondsRealtime(1.3f);
            foreach (int i in order) { StartCoroutine(FadeIn(Patch($"room-dawnroad-lights-{i + 1}", spots[i].x, spots[i].y, 0f))); yield return new WaitForSecondsRealtime(Random.Range(.35f, .6f)); }
        }

        static IEnumerator FadeIn(SpriteRenderer sr)
        {
            for (float a = 0f; sr && a < 1f; a += Time.unscaledDeltaTime * 1.6f) { sr.color = new Color(1f, 1f, 1f, a); yield return null; }
            if (sr) sr.color = Color.white;
        }

        /// Current runs over somebody for a while.
        IEnumerator Arcs(Puppet p, float seconds, float wide, float high)
        {
            for (float t = 0f; t < seconds && p.go; )
            {
                FxBurst.Play("rail-crawl", p.body.GroundPoint + new Vector3(Random.Range(-wide, wide), Random.Range(.25f, high)), p.body.SortingOrder + 2, left: Random.value < .5f,
                    light: .5f, glow: new Color(.5f, .75f, 1f), angle: Random.Range(-40f, 60f), flicker: .5f);
                float wait = Random.Range(.09f, .3f);
                t += wait;
                yield return new WaitForSecondsRealtime(wait);
            }
        }

        IEnumerator Smoulder(Puppet p)
        {
            while (p.go && !p.off)
            {
                FxBurst.Play("thopter-smoke", p.body.GroundPoint + new Vector3(Random.Range(-1.1f, .8f), Random.Range(1.4f, 2.6f)), p.body.SortingOrder + 2, left: Random.value < .5f);
                yield return new WaitForSecondsRealtime(Random.Range(.25f, .7f));
            }
        }

        // ------------------------------------------------------------------ motions of their own

        /// 巴克 holds 热烈 back: one picture of the two, until 热烈 falls out of his arm.
        Puppet holder, held;
        void HoldBack(Puppet p, Puppet other, bool instant)
        {
            if (other == null || level.assets.Clip("hold-struggle") is not { } clip || !clip) { p.npc.Perform(Clip(p, "hold-back"), stay: true); return; }
            holder = p; held = other;
            Put(p, Free(new Vector2(other.goal.x - .65f, other.goal.y))); Turn(p, 1f);
            other.moving = false; other.go.SetActive(false);
            Rest(p, clip); p.npc.AtEase();
            if (!instant) Hold(1f);
        }

        bool Holding(Puppet p) => holder != null && (p == holder || p == held);
        internal string Held => holder != null ? held?.person : null;

        /// He lets go; false when nobody is held.
        bool LetGo(Puppet p, bool instant)
        {
            if (holder == null || p != held) return false;
            StartCoroutine(LettingGo(instant));
            return true;
        }
        IEnumerator LettingGo(bool instant)
        {
            Puppet by = holder, one = held;
            holder = held = null;
            if (!instant && level.assets.Clip("hold-release") is { } clip && clip)
            {
                running++;
                by.npc.Perform(clip, stay: true);
                yield return new WaitForSecondsRealtime(ClipPlayer.Cycle(clip));
                running--;
            }
            Rest(by, null); by.npc.AtEase();
            Off(one, false); Put(one, Free(new Vector2(by.goal.x + .65f * DepthBody.Scale(by.goal.y), by.goal.y))); Turn(one, 1f);
            one.npc.Perform(Clip(one, "fall"), stay: true, atEnd: true);
        }

        /// 雅美 pulls the main switch down; it is in the picture with it.
        IEnumerator PullSwitch(Puppet p, bool instant)
        {
            var at = SpotIn(place, "总闸") is { } s ? SwitchAt(s) : p.goal;
            var stand = new Vector2(at.x - 1.25f * DepthBody.Scale(at.y), at.y);
            var clip = level.assets.Clip("giraffe-switch");
            if (!instant && clip)
            {
                running++;
                Go(p, stand, false, false, at.x);
                while (p.moving) yield return null;
                Turn(p, 1f); Take("总闸");
                p.npc.Perform(clip, stay: true);
                yield return new WaitForSecondsRealtime(ClipPlayer.Cycle(clip));
                running--;
            }
            else { Off(p, false); Put(p, stand); Turn(p, 1f); }
            Lay("总闸", "story-prop-switch-down", at);
            p.npc.AtEase();
        }

        /// 小狐獴 brings the plate in its teeth and drops it.
        IEnumerator Fetch(Puppet p, Vector2 to, bool instant)
        {
            if (!instant)
            {
                running++;
                Go(p, to, true, false, float.NaN);
                if (Own(p, "plate-run") is { } run) p.npc.SetWalkClip(run);
                while (p.moving) yield return null;
                if (Own(p, "plate-drop") is { } drop) { p.npc.Perform(drop, stay: true); yield return new WaitForSecondsRealtime(ClipPlayer.Cycle(drop)); }
                running--;
            }
            else { Off(p, false); Put(p, to); }
            Lay("铁牌", "story-prop-plate", new Vector2(to.x + .33f * Mathf.Sign(p.go.transform.localScale.x), to.y - .05f));
            p.npc.AtEase();
        }

        /// The old teacher opens the iron door behind the desk.
        IEnumerator OpenDoor(Puppet p, bool instant)
        {
            Rest(p, null);
            if (!instant && Own(p, "opendoor") is { } clip)
            {
                running++;
                Go(p, new Vector2(27.7f, DepthBody.MaxDepth - .35f), false, false, 28.8f);
                while (p.moving) yield return null;
                Turn(p, 1f);
                p.npc.Perform(clip, stay: true);
                yield return new WaitForSecondsRealtime(1.1f);
                OpenWellDoor();
                yield return new WaitForSecondsRealtime(Mathf.Max(0f, ClipPlayer.Cycle(clip) - 1.1f));
                p.npc.AtEase();
                Go(p, new Vector2(25.9f, DepthBody.MaxDepth * .7f), false, false, 28.8f);
                running--;
            }
            OpenWellDoor();
        }

        /// The dock hands carry barrels to and fro, their backs to everybody (2-2).
        IEnumerator Carry(Puppet p)
        {
            var walk = Own(p, "walk"); var down = Own(p, "putdown");
            if (!walk || !down) yield break;
            float home = p.goal.x, depth = DepthBody.MaxDepth * (.62f + .13f * p.n), way = p.n % 2 == 0 ? 1f : -1f;
            Put(p, new Vector2(home, depth));
            yield return new WaitForSeconds(p.n * 1.7f);
            while (this && p.go)
            {
                p.npc.AtEase(); p.npc.SetWalkClip(walk);
                Turn(p, way);
                p.goal = new Vector2(home + way * (4f + p.n), depth); p.walk.Speed = 1.7f; p.walk.Target = () => p.goal;
                for (float t = 0f; t < 9f && Mathf.Abs(p.body.x - p.goal.x) > .08f; t += Time.deltaTime) yield return null;
                p.walk.Target = null; p.npc.Perform(down, stay: true);
                yield return new WaitForSeconds(ClipPlayer.Cycle(down) + 1.2f + p.n * .5f);
                way = -way;
            }
        }
    }
}
