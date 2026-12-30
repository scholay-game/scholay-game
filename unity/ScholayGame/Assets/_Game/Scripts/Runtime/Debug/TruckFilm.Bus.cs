#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// v=5: 牛犀犀's 公交车: jumped onto, run about on, driven from both ends, left to go by itself, its gun and spearmen at work, its
    /// jets on somebody, walked off, hopped onto with F, and there when it falls. v=6: called with 空格+L out of a jump, then sent off.
    /// v=8: its 长矛手 by themselves, in three PARTs: swaying on the straps, throwing, jumping off as it breaks.
    internal sealed partial class TruckFilm
    {
        (Vector2 at, bool ready, bool breaking, bool driven, int aboard, bool on, Vector2 spot, int men) Deck => (Kit ? Kit.BusNow : null) ?? default;
        void SayBus(string what) { var n = Deck; Debug.Log($"[TruckFilm] {(film ? film.Frames : 0)} {what}: x {n.at.x:0.00} depth {n.at.y:0.00} hero {Hero.X:0.00} {Hero.Depth:0.00} spot {n.spot.x:0.00} {n.spot.y:0.00} lift {Hero.Body.seatLift:0.00} up {Hero.Body.height:0.00} {Hero.State} driven {n.driven} aboard {n.aboard}"); }

        IEnumerator Steer(string name, Vector2 way, float seconds, params Key[] keys)
        {
            var from = Deck;
            yield return Hold(seconds, keys);
            yield return Wait(.3f);
            var gone = Deck.at - from.at;
            SayBus(name);
            Check((way.x == 0f || gone.x * way.x > .8f) && (way.y == 0f || gone.y * way.y > .2f), $"{name}: moved {gone.x:0.00}, {gone.y:0.00}");
            Check(Deck.on && Deck.driven, $"{name}: he is still at the wheel");
        }

        /// Along the deck until he stands there.
        IEnumerator RunTo(float spot)
        {
            Key key = spot > Deck.spot.x ? Key.D : Key.A;
            float way = Mathf.Sign(spot - Deck.spot.x);
            Keys(key);
            for (float t = 0f; t < 4f && Deck.on && (spot - Deck.spot.x) * way > 0f; t += Time.deltaTime) yield return null;
            Keys();
            yield return null; yield return null;
        }

        IEnumerator BusRide(float born)
        {
            SayBus("there");
            Check(Deck.ready && Deck.men == 5, $"it hovers, {Deck.men} spearmen aboard");
            yield return Hold(.08f, Key.Space);
            yield return Wait(.75f);
            SayBus("jumped");
            Check(Deck.on && Hero.Body.seatLift > 1.2f, "he jumps onto the deck");
            yield return RunTo(-2f);
            Check(Deck.on && Deck.spot.x < -1.6f, $"he runs along it ({Deck.spot.x:0.00})");
            yield return Hold(.08f, Key.Space);
            yield return Wait(.9f);
            Check(Deck.on && Hero.Body.height <= 0f && Hero.Body.seatLift > 1.2f, "he jumps on it and comes down on it");

            var right = Put(Mathf.Min(Deck.at.x + 7f, Hero.maxX - .5f), Deck.at.y - .4f);
            var left = Put(Mathf.Max(Deck.at.x - 6f, Hero.minX + .5f), Deck.at.y + .2f);
            long before = right.hp + left.hp; float since = Time.time;
            yield return RunTo(2.35f);
            yield return Wait(.15f);
            yield return Hold(.06f, Key.F);
            yield return Wait(.3f);
            Check(Deck.driven, $"F at the right end takes the wheel ({Deck.spot.x:0.00})");
            yield return Steer("right", Vector2.right, .6f, Key.D);
            yield return Steer("left", Vector2.left, .8f, Key.A);
            yield return Steer("away", Vector2.up, .45f, Key.W);
            yield return Steer("toward", Vector2.down, .5f, Key.S);
            Debug.Log($"[TruckFilm] MEASURE gun and spears: {(before - right.hp - left.hp) / (Time.time - since):0.0} a second over {Time.time - since:0.0} s");
            Check(right.hp + left.hp < before, "the gun and the spearmen hit them by themselves");
            right.gameObject.SetActive(false); left.gameObject.SetActive(false);
            yield return Hold(.06f, Key.J); yield return Wait(.3f);

            var under = Put(Mathf.Min(Deck.at.x + 6.5f, Hero.maxX - .5f), Deck.at.y);
            bool thrown = false;
            Keys(Key.D);
            for (float t = 0f; t < 1.4f && !thrown; t += Time.deltaTime) { thrown |= under.State is EnemyState.Air or EnemyState.Down; yield return null; }
            Keys();
            Check(thrown, $"its jets throw down whoever it runs over ({under.State})");
            under.gameObject.SetActive(false);
            yield return Wait(.3f);
            yield return Hold(.06f, Key.F);
            yield return Wait(.2f);
            Check(!Deck.driven && Deck.on, "F again lets go of the wheel, he stays up there");
            var from = Deck.at; var at = Deck.spot; float away = 0f;
            for (float t = 0f; t < 3.4f; t += Time.deltaTime) { away = Mathf.Max(away, Mathf.Abs(Deck.at.x - from.x)); yield return null; }
            SayBus("by itself");
            Check(away > 1.5f && Deck.on && Mathf.Abs(Deck.spot.x - at.x) < .1f, $"nobody driving it goes by itself ({away:0.0}) and carries him ({Deck.spot.x - at.x:0.00})");

            yield return RunTo(-2.35f);
            yield return Hold(.06f, Key.F);
            yield return Wait(.3f);
            Check(Deck.driven && Deck.spot.x < 0f, "the left end has a wheel as well");
            yield return Steer("left from the left end", Vector2.left, .6f, Key.A);
            yield return Hold(.06f, Key.F);
            yield return RunTo(-1f);
            yield return Hold(.75f, Key.S);
            yield return Wait(.7f);
            SayBus("off the near edge");
            Check(!Deck.on && Hero.Body.seatLift == 0f && Hero.Body.height <= 0f && Hero.Depth < Deck.at.y - .4f, "walking off the near edge he falls to the floor");
            yield return Hold(.06f, Key.F);
            yield return Wait(.6f);
            Check(Deck.on && Hero.Body.seatLift > 1.2f, "F beside it gets him up");
            yield return Hold(1.6f, Key.D);
            yield return Wait(.7f);
            SayBus("off the end");
            Check(!Deck.on && Hero.Body.seatLift == 0f && Hero.X > Deck.at.x + 3.5f, "running off the end he falls past the head");
            yield return Hold(.25f, Key.A);
            while (Time.time - born < 27.8f) yield return null;
            Hero.Teleport(Deck.at.x, Deck.at.y - .4f, 1f);
            yield return Hold(.06f, Key.F);
            yield return Wait(.6f);
            var last = Put(Mathf.Min(Deck.at.x + 2.6f, Hero.maxX - 1f), Deck.at.y - .2f);
            before = last.hp;
            bool broke = false;
            for (float t = 0f; t < 5f && Kit.BusNow != null; t += Time.deltaTime) { broke |= Deck.breaking; yield return null; }
            Check(broke && Kit.BusNow == null, $"falls apart and is gone after {Time.time - born:0.0} s");
            yield return Wait(.6f);
            Check(last.hp < before, $"its blast hurts ({before - last.hp})");
            Check(!RhinoMachines.StandsOnVehicle(Hero) && Hero.Body.seatLift == 0f && Hero.Body.height <= 0f, "he stands on the floor");
            yield return Wait(1f);
            last.gameObject.SetActive(false);
            Finish();
        }

        IEnumerator Spearmen(float born)
        {
            yield return Hold(.08f, Key.Space); yield return Wait(.75f);
            yield return RunTo(-2.35f);
            Part("sway");
            yield return Wait(3.2f);
            yield return Hold(.06f, Key.F); yield return Wait(.25f);
            yield return Hold(1f, Key.D); yield return Wait(.5f);
            yield return Hold(1.1f, Key.A); yield return Wait(1f);
            Part("throw");   // he keeps the wheel, so it stays where it is
            var foe = Put(Mathf.Min(Deck.at.x + 5.6f, Hero.maxX - .5f), Deck.at.y);
            int thrown = Kit.MissilesFired;
            yield return Wait(4f);
            long right = foe.maxHp - foe.hp; foe.gameObject.SetActive(false);
            foe = Put(Mathf.Max(Deck.at.x - 6f, Hero.minX + .5f), Deck.at.y);
            yield return Wait(3.4f);
            Check(right > 0 && foe.hp < foe.maxHp && Kit.MissilesFired > thrown + 10, $"they throw to both sides ({right}, {foe.maxHp - foe.hp})");
            foe.gameObject.SetActive(false);
            while (Time.time - born < 28f) yield return null;
            Part("break");
            for (float t = 0f; t < 5f && Kit.BusNow != null; t += Time.deltaTime) yield return null;
            Check(Kit.BusNow == null, "it is gone");
            yield return Wait(1.5f);
            Finish();
        }

        IEnumerator BusFromTheAir()
        {
            var foe = Put(Mathf.Min(Hero.X + 14f, Hero.maxX - 1f), Hero.Depth);
            yield return Hold(.08f, Key.Space);
            for (float t = 0f; t < 1f && !(Hero.State == PlayerState.Air && Hero.Body.height > 1.55f); t += Time.deltaTime) yield return null;
            // 空格+L casts whichever ride he has learned: this is that cast, with the bus in its place
            var apex = typeof(PlayerController).GetField("airTrigger", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            apex.SetValue(Hero, true);
            Check(RhinoMachines.Cast(Hero, "rhino.fumbo.ride.ult"), "called at the top of a jump");
            apex.SetValue(Hero, false);
            for (float t = 0f; t < 2f && Kit.BusNow == null; t += Time.deltaTime) yield return null;
            yield return Wait(.4f);
            SayBus("called from the air");
            Check(Deck.on && Hero.Body.seatLift > 1.2f, "空格+L brings it in under him");
            yield return Wait(2.2f);
            yield return RunTo(0f);
            yield return Hold(.7f, Key.S);
            yield return Wait(.8f);
            Check(!Deck.on, "off it");
            yield return Hold(.05f, Key.D);
            yield return Wait(.2f);
            long before = foe.hp;
            Check(RhinoMachines.HandleDetonationPress(Hero, "rhino.fumbo.ride.ult", RhinoMachines.FireControl), "cast again");
            for (float t = 0f; t < 4f && Kit.BusNow != null; t += Time.deltaTime) yield return null;
            yield return Wait(.3f);
            Check(Kit.BusNow == null && foe.hp < before, $"it runs out the way he faces and blows up ({before - foe.hp})");
            yield return Wait(1.2f);
            foe.gameObject.SetActive(false);
            Finish();
        }
    }
}
#endif
