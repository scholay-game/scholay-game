#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// v=7: ten seconds of J from each of 牛犀犀's three vehicles: down at them from the 扑翼机, down at them from the 公交车's deck, the
    /// 飞弹车's acid held. Then, off camera, what the truck's cab spares him, what still takes him out of it, and calling a car
    /// again at once after a door took the last one away. It ends with him dead, so the run's save is spent.
    internal sealed partial class TruckFilm
    {
        float steepest, flattest;
        void Part(string name) => Debug.Log($"[TruckFilm] {(film ? film.Frames : 0)} PART {name}");

        /// J tapped as fast as a thumb does, while `keys` are held; every fan's angle is noted (0 level, negative down).
        IEnumerator Tap(float seconds, params Key[] keys)
        {
            int fans = RhinoBatSpark.Fans;
            for (float until = Time.time + seconds; Time.time < until;)
            {
                Keys(keys.Append(Key.J).ToArray()); yield return null; yield return null;
                Keys(keys); yield return null; yield return null;
                if (RhinoBatSpark.Fans == fans) continue;
                fans = RhinoBatSpark.Fans;
                float a = RhinoBatSpark.LastFanAngle; if (Hero.Facing < 0f) a = Mathf.DeltaAngle(a, 180f);
                steepest = Mathf.Min(steepest, a); flattest = Mathf.Max(flattest, a);
            }
            Keys();
        }

        void Fresh() { steepest = 90f; flattest = -90f; }
        void Angles(string name, float low, float high) { Check(steepest >= low && flattest <= high, $"{name}: fans go between {steepest:0} and {flattest:0} degrees"); Fresh(); }
        /// Off the floor with the enemies put there for a shot. The room's own wave stands out of sight, nobody's target, so the
        /// room is not cleared and neither its chest nor the other three come down into the picture.
        readonly System.Collections.Generic.HashSet<Enemy> wave = new();
        void Gone()
        {
            foreach (var foe in FindObjectsByType<Enemy>(FindObjectsSortMode.None)) if (!wave.Contains(foe)) foe.gameObject.SetActive(false);
        }
        void Aside()
        {
            foreach (var foe in FindObjectsByType<Enemy>(FindObjectsSortMode.None))
            {
                wave.Add(foe); Enemy.AttackTargets.Remove(foe);
                foe.Body.x = Hero.minX - 12f;
            }
        }

        IEnumerator ShotsAboard()
        {
            float home = (Hero.minX + Hero.maxX) * .5f - 2.5f, depth = Hero.Depth;
            Hero.Teleport(home, depth, 1f); level.SnapCamera();
            Aside(); Fresh();
            Check(RhinoMachines.Cast(Hero, "rhino.fumbo.ride.a"), "the 扑翼机 comes");
            yield return Wait(.9f);
            yield return Hold(.06f, Key.F); yield return Wait(.6f);
            yield return Tap(.8f);
            Angles("nobody there, from the pit", -4f, 4f);
            yield return Wait(.3f);
            yield return Hold(.42f, Key.Space); yield return Wait(.6f);
            Check(Air.aloft, "up");
            Enemy a = Put(Hero.X + 3f, Hero.Depth), b = Put(Hero.X + 5f, Hero.Depth + .15f), c = Put(Hero.X - 3.4f, Hero.Depth);
            yield return Wait(.2f);
            Part("thopter");
            long before = a.hp + b.hp + c.hp;
            yield return Tap(2.8f);
            yield return Tap(.35f, Key.A); yield return Tap(2.4f);
            yield return Tap(.4f, Key.D); yield return Tap(2.4f);
            yield return Wait(.4f);
            SayAir("shot from the air");
            Check(before > a.hp + b.hp + c.hp, $"J from the air hits ({before - a.hp - b.hp - c.hp})");
            Angles("from the air", -46f, 12f);
            Part("end");
            Gone();
            RhinoMachines.LeaveRoom(Hero);
            Hero.Teleport(home, depth, 1f); yield return Wait(.4f);

            Check(RhinoMachines.Cast(Hero, "rhino.fumbo.ride.ult"), "the 公交车 comes");
            for (float t = 0f; t < 3f && !Deck.ready; t += Time.deltaTime) yield return null;
            yield return Hold(.08f, Key.Space); yield return Wait(.8f);
            Check(Deck.on, "on the deck");
            yield return RunTo(1.2f);
            yield return Tap(1f);
            Angles("nobody there, from the deck", -4f, 4f);
            a = Put(Deck.at.x + 4.6f, Deck.at.y); b = Put(Deck.at.x + 3f, Deck.at.y - .45f); c = Put(Deck.at.x - 4.4f, Deck.at.y);
            yield return Wait(.2f);
            Part("bus");
            before = a.hp + b.hp + c.hp;
            yield return Tap(3.2f);
            yield return Tap(.4f, Key.A); yield return Tap(2.6f);
            yield return Hold(.08f, Key.Space); yield return Tap(.6f, Key.D); yield return Tap(2.8f);
            yield return Wait(.4f);
            SayBus("shot from the deck");
            Check(before > a.hp + b.hp + c.hp, $"J from the deck hits ({before - a.hp - b.hp - c.hp}, the bus's own too)");
            Angles("from the deck", -46f, 12f);
            Part("end");
            before = c.hp;
            yield return RunTo(-1f); yield return Hold(.05f, Key.A);
            yield return Hold(1.2f, Key.J); yield return Wait(1.2f);
            Check(c.hp < before, $"held J from the deck comes down past its end ({before - c.hp})");
            Gone();
            RhinoMachines.LeaveRoom(Hero);
            Hero.Teleport(home, depth, 1f); yield return Wait(.4f);

            Check(RhinoMachines.Cast(Hero, "rhino.fumbo.ride.b"), "the 飞弹车 comes");
            yield return Wait(.9f);
            yield return Hold(.06f, Key.F); yield return Wait(.6f);
            a = Put(Now.at.x + 5.6f, Now.at.y); b = Put(Now.at.x + 7f, Now.at.y + .3f); c = Put(Now.at.x + 6.4f, Now.at.y - .4f);
            yield return Wait(.2f);
            Part("truck");
            before = a.hp + b.hp + c.hp;
            int fired = Kit.MissilesFired;
            for (float until = Time.time + 9.6f; Time.time < until;)
            {   // after them as the acid drives them off
                if (a.X - Now.at.x > 6.4f) Keys(Key.J, Key.D); else Keys(Key.J);
                yield return null;
            }
            Keys();
            yield return Wait(.4f);
            Check(before > a.hp + b.hp + c.hp, $"{Kit.MissilesFired - fired} shells ({before - a.hp - b.hp - c.hp})");
            Part("end");
            Gone();
            film.End(); film = null;

            // blows in the cab: health only
            Dev.SetGod(false);
            var at = Now.at; int hp = Hero.Hp, falls = Hero.Knockdowns; bool stayed = true;
            for (int i = 0; i < 4; i++)
            {
                bool took = Hero.TakeHit(3, Hero.X + 2f, i % 2 == 0);
                stayed &= took && Now.riding && Hero.State == PlayerState.Free;
                stayed &= !Hero.TakeHit(3, Hero.X + 2f, true);   // the second after a blow, as on foot
                yield return Wait(1.1f);
                stayed &= Now.riding && Hero.State == PlayerState.Free;
            }
            Check(stayed && Hero.Hp < hp && Hero.Knockdowns == falls, $"four blows in the cab: {hp - Hero.Hp} health and nothing else");
            // a boss's claw takes him out (PlayerController.Grip starts with this), and the truck stays
            Hero.GetOffForLift();
            yield return Wait(.3f);
            Check(!Now.riding && Kit.TruckNow != null && (Now.at - at).magnitude < .1f && Hero.Body.seatLift == 0f, "taken by a claw: out of it, the truck stays where it is");
            Hero.Teleport(Now.at.x - 2f, Now.at.y - .3f, 1f);
            Check(Hero.TakeHit(3, Hero.X + 2f, true) && Hero.State == PlayerState.Down, "on foot a heavy blow still knocks him down");
            for (float t = 0f; t < 4f && Hero.State != PlayerState.Free; t += Time.deltaTime) yield return null;
            // a door takes the car away: called again at once
            var kit = (RhinoKit)Hero.Kit;
            var skill = (Skill)typeof(RhinoKit).GetMethod("MakeSkill", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(kit, new object[] { 0, 2 });
            skill.Used(1, 1f, Hero); yield return Wait(.2f);
            Check(skill.WaitingForEnd, "its cooldown waits while it is out");
            RhinoMachines.LeaveRoom(Hero); yield return Wait(.2f);
            Check(Kit.TruckNow == null && !skill.WaitingForEnd && skill.CooldownLeft <= 0f, $"a door took it: no cooldown ({skill.CooldownLeft:0.0})");
            Check(RhinoMachines.Cast(Hero, "rhino.fumbo.ride.b"), "called again at once");
            yield return Wait(.9f);
            // and falling in it
            Hero.Teleport(Now.at.x + RhinoRideArt.StandX(2), Now.at.y - .3f, 1f);
            yield return Hold(.06f, Key.F); yield return Wait(.7f);
            Check(Now.riding, "in it once more");
            at = Now.at;
            while (Hero.IsAlive && Hero.Hp > 0) { Hero.TakeHit(100000, Hero.X + 2f, true); yield return null; }
            yield return Wait(1f);
            Check(!Hero.IsAlive && Kit && Kit.TruckNow != null && !Now.riding && (Now.at - at).magnitude < .1f && Hero.Body.seatLift == 0f, "health gone: he falls out of it, the truck stays where it is");
            Finish();
        }
    }
}
#endif
