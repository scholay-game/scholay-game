#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// v=3: 牛犀犀's 扑翼机, called, boarded, taken up, flown all four ways and backwards, shot from until it comes down by itself
    /// after its 10 s, asked to rise too soon, flown again, brought down on somebody's feet, left, and there when it falls apart.
    /// v=4: how often he is hit in its 30 s by enemies who only strike, flying whenever it will.
    internal sealed partial class TruckFilm
    {
        (Vector2 at, float face, float height, bool aloft, bool riding, bool breaking, float airLeft) Air => (Kit ? Kit.ThopterNow : null) ?? default;
        void SayAir(string what) { var n = Air; Debug.Log($"[TruckFilm] {(film ? film.Frames : 0)} {what}: x {n.at.x:0.00} depth {n.at.y:0.00} face {n.face} up {n.height:0.00} hero {Hero.X:0.00} {Hero.Depth:0.00} lift {Hero.Body.seatLift:0.00}"); }

        IEnumerator Fly(string name, Vector2 way, float seconds, params Key[] keys)
        {
            var from = Air;
            yield return Hold(seconds, keys);
            yield return Wait(.3f);
            var to = Air; var gone = to.at - from.at;
            SayAir(name);
            Check((way.x == 0f || gone.x * way.x > .8f) && (way.y == 0f || gone.y * way.y > .25f), $"{name}: moved {gone.x:0.00}, {gone.y:0.00}");
            Check(to.face == from.face && to.aloft, $"{name}: still up, and it did not turn round");
        }

        IEnumerator Shoot(string name, Enemy foe)
        {
            long before = foe.hp;
            for (int i = 0; i < 4; i++) { yield return Hold(.06f, Key.J); yield return Wait(.24f); }
            yield return Wait(.5f);
            Check(foe.hp < before, $"{name}: J hits ({before - foe.hp})");
        }

        IEnumerator Flight()
        {
            float born = Time.time - .8f;
            SayAir("parked");
            float home = Air.at.x;
            Check(!Kit.ThopterNow.Value.aloft, "it stands on the floor");
            yield return Hold(.06f, Key.F);
            yield return Wait(.6f);
            Check(Air.riding, "F gets him in");
            var stood = Air.at;
            yield return Hold(.4f, Key.D);
            Check((Air.at - stood).magnitude < .01f, "on the floor it does not move");
            yield return Hold(.12f, Key.Space);
            yield return Wait(.3f);
            Check(!Air.aloft && Air.height == 0f && Air.riding, "a tap on Space does not take off");
            var under = Put(Air.at.x + 1.7f, Air.at.y - .3f);
            yield return Wait(.3f);
            long before = under.hp;
            yield return Hold(.42f, Key.Space);
            yield return Wait(.2f);
            Check(Air.aloft, "Space held takes off");
            Check(under.hp < before && under.State is EnemyState.Air or EnemyState.Down, $"its wind throws the one at its feet ({before - under.hp}, {under.State})");
            yield return Wait(.6f);
            SayAir("up");
            Check(RhinoMachines.Aloft(Hero), "blows from the floor pass under him");
            yield return Fly("forward", Vector2.right, .5f, Key.D);
            yield return Fly("backwards", Vector2.left, .5f, Key.A);
            yield return Fly("away", Vector2.up, .45f, Key.W);
            yield return Fly("toward", Vector2.down, .5f, Key.S);
            under.gameObject.SetActive(false);
            var right = Put(Mathf.Min(Air.at.x + 5f, Hero.maxX - .5f), Air.at.y);
            var left = Put(Mathf.Max(Air.at.x - 4f, Hero.minX + .5f), Air.at.y);
            yield return Hold(.05f, Key.D);
            yield return Shoot("ahead", right);
            yield return Hold(.12f, Key.A);
            yield return Shoot("behind", left);
            Check(Air.face == 1f, "he turned, it did not");
            right.gameObject.SetActive(false); left.gameObject.SetActive(false);
            for (float t = 0f; t < 6f && Air.airLeft > 1.9f; t += Time.deltaTime) yield return null;
            SayAir("out of breath");
            for (float t = 0f; t < 6f && Air.aloft; t += Time.deltaTime) yield return null;
            SayAir("comes down");
            Check(!Air.aloft && Air.airLeft <= 0f && Air.riding, "after its 10 s it comes down by itself");
            for (float t = 0f; t < 3f && Air.height > 0f; t += Time.deltaTime) yield return null;
            float landed = Time.time;
            yield return Wait(.35f);
            stood = Air.at;
            yield return Hold(1.1f, Key.Space);
            Check(!Air.aloft && Air.height == 0f, "asked too soon, it only coughs");
            yield return Hold(.3f, Key.D);
            Check((Air.at - stood).magnitude < .01f, "and does not move");
            yield return Hold(3.6f - (Time.time - landed), Key.Space);
            Check(Air.aloft, $"held through its rest, it rises {Time.time - landed:0.0} s after it landed");
            SayAir("up again");
            yield return Wait(.4f);
            yield return Fly("forward and away", new Vector2(1, 1), .4f, Key.D, Key.W);
            yield return Fly("backwards again", Vector2.left, .5f, Key.A);

            under = Put(Air.at.x - .6f, Air.at.y);
            yield return Wait(.2f);
            before = under.hp;
            yield return Hold(.42f, Key.Space);
            yield return Wait(.75f);
            Check(!Air.aloft && Air.height == 0f && Air.riding, "Space held brings it down as well");
            Check(under.hp < before, $"its wind throws the one under it ({before - under.hp})");
            under.gameObject.SetActive(false);
            yield return Hold(3.6f, Key.Space);
            Check(Air.aloft, "and up a third time");
            yield return Wait(.4f);
            yield return Hold(.06f, Key.F);
            yield return Wait(.7f);
            Check(!Air.riding && Hero.Body.seatLift == 0f, $"F gets him out of the air ({Hero.X - Air.at.x:0.00}, {Hero.Depth - Air.at.y:0.00} from it)");
            yield return Wait(.5f);
            Check(!Air.aloft && Air.height == 0f, "empty, it comes down by itself");
            SayAir("empty");
            while (Time.time - born < 28.6f) yield return null;
            var last = Put(Mathf.Min(Air.at.x + 1.6f, Hero.maxX - 1f), Air.at.y);
            before = last.hp;
            bool broke = false;
            for (float t = 0f; t < 5f && Kit.ThopterNow != null; t += Time.deltaTime) { broke |= Air.breaking; yield return null; }
            Check(broke && Kit.ThopterNow == null, $"falls apart and is gone after {Time.time - born:0.0} s");
            yield return Wait(.3f);
            Check(last.hp < before, $"its blast hurts ({before - last.hp})");
            Check(!RhinoMachines.StandsOnVehicle(Hero) && Hero.Body.seatLift == 0f && !RhinoMachines.Aloft(Hero), "he stands on the floor");
            yield return Wait(1f);
            last.gameObject.SetActive(false);
            Finish();
        }

        void Foe(string id, float x, float depth)
        {
            var e = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == id), Mathf.Clamp(Air.at.x + x, Hero.minX + .5f, Hero.maxX - .5f), Air.at.y + depth);
            e.maxHp = e.hp = 100000;
        }

        /// Its whole 30 s among three who only strike: up as soon as it will go, going after the nearest and shooting, on the
        /// floor shooting as well.
        IEnumerator HowSafe()
        {
            float born = Time.time - .8f;
            yield return Hold(.06f, Key.F);
            yield return Wait(.6f);
            Foe("shieldmech", 3.5f, 0f); Foe("shieldmech", -3.5f, .3f); Foe("shieldmech", 6f, -.2f);
            Dev.SetGod(false); Enemy.AiPaused = false;
            var hits = new int[3]; var lost = new int[3]; var spent = new float[3]; int hp = Hero.Hp;   // up, going up or down, on the floor
            float press = 0f;
            while (Kit.ThopterNow != null && !Air.breaking && Time.time - born < 31f)
            {
                int where = Air.height > AttackFootprint.ClearHeight ? 0 : Air.height > 0f ? 1 : 2;
                spent[where] += Time.deltaTime;
                if (Hero.Hp < hp)
                {
                    hits[where]++; lost[where] += hp - Hero.Hp;
                    Debug.Log($"[TruckFilm] {film.Frames} hit for {hp - Hero.Hp} at {Time.time - born:0.0} s: {(Air.riding ? "in it" : "out of it")}, up {Air.height:0.00}, {Hero.State}");
                    Hero.Heal();
                }
                hp = Hero.Hp;
                if (!Air.riding && Hero.State == PlayerState.Free)
                {   // knocked out of it: back in
                    Hero.Teleport(Air.at.x + 1.2f, Air.at.y, 1f);
                    yield return Hold(.06f, Key.F);
                    continue;
                }
                Enemy near = null;
                foreach (var e in Enemy.All) if (e && e.Alive && (!near || Mathf.Abs(e.X - Hero.X) < Mathf.Abs(near.X - Hero.X))) near = e;
                var keys = new System.Collections.Generic.List<Key>();
                if (!Air.aloft) keys.Add(Key.Space);
                if (near)
                {
                    float dx = near.X - Hero.X, dy = near.Depth - Hero.Depth;
                    bool look = Hero.Facing * dx < 0f;
                    if (look || Mathf.Abs(dx) > 4f) keys.Add(dx > 0f ? Key.D : Key.A);
                    if (Mathf.Abs(dy) > .25f) keys.Add(dy > 0f ? Key.W : Key.S);
                }
                if ((press += Time.deltaTime) > .3f) { press = 0f; keys.Add(Key.J); }
                Keys(keys.ToArray());
                yield return null;
            }
            Keys();
            Dev.SetGod(true);
            string[] names = { "in the air", "rising or coming down", "on the floor" };
            for (int i = 0; i < 3; i++) Debug.Log($"[TruckFilm] MEASURE {names[i]}: {hits[i]} hits, {lost[i]} health in {spent[i]:0.0} s");
            foreach (var e in Enemy.All.ToArray()) if (e) e.gameObject.SetActive(false);
            Finish();
        }

        void Finish()
        {
            if (film) film.End();
            Enemy.AiPaused = pausedWas;
            Debug.Log($"[TruckFilm] done, {failed} failed");
            Destroy(gameObject);
        }
    }
}
#endif
