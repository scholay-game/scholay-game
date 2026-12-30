#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 影子走场: everything that lays a shadow of its own, one after another, each shown standing, moving and off the floor.
    /// Alone in the editor: do shadowtour k=<dir>&v=<part>, in a battle room of the maze. 0 牛犀犀's cars with 巴克 aboard, 1 his
    /// summons, 奔袭机甲 and the pupils' cage, 2 雅美's giraffe with 热烈 on its back, 3 热烈's unicorn with 雅美 on its.
    /// Two machines: lan_playtest.py --scenario shadows (0 and 1; with SCHOLAY_SWAP_HEROES=1 2 and 3), where both film.
    /// Four: 4, all of it at once: 牛犀犀 in his truck, 巴克's 越狱猩猩 at the door under fire, 雅美's giraffe with her darts and waves of
    /// air, 热烈's unicorn with the knight behind it.
    internal sealed class ShadowTour : MonoBehaviour
    {
        internal static ShadowTour Current { get; private set; }
        const float Stand = 9f, Depth = 2.4f;
        LevelDirector level;
        WindupFilm film;
        TestDevices devices;
        bool Lan => LanSession.InGame;

        internal static bool Start(LevelDirector level, string dir, params int[] parts)
        {
            if (Current || !level || !level.Player || string.IsNullOrEmpty(dir)) return false;
            Current = new GameObject("shadow tour").AddComponent<ShadowTour>();
            Current.level = level;
            Current.StartCoroutine(Current.Run(dir, parts));
            return true;
        }

        void Say(string what)
        {
            Debug.Log($"[ShadowTour] {(film ? film.Frames : 0)} {what}");
            if (Lan) LanSession.Broadcast("qa/shadows-step", what);
        }
        static IEnumerator Wait(float seconds) { yield return new WaitForSeconds(seconds); }

        /// The hero who plays `character`: alone, the player turns into the first of a part and the other comes as company.
        PlayerController Who(int character) => level.Heroes.FirstOrDefault(h => h && h.CharIndex == character && h.gameObject.activeInHierarchy);

        IEnumerator Cast(int main, int other)
        {
            Company();
            if (!Lan)
            {
                for (float t = 0f; t < 6f && level.Player.CharIndex != main; t += .3f) { level.Player.ApplyDeveloperCharacter(main); yield return Wait(.3f); }
                level.Player.Gear?.Clear(); level.Player.TickGearNow(); level.Player.ClearFollowers();
                if (other >= 0) level.AddSoloCompanion(other);
                yield return Wait(.4f);
            }
            Clear();
            At(Who(main), Stand); if (other >= 0) At(Who(other), Stand - 2f);
            yield return Wait(.5f);
        }
        void Company()
        {
            if (Lan) return;
            foreach (var h in level.Heroes.Where(h => h && h.Companion != null).ToArray()) { level.Heroes.Remove(h); if (h.Body.shadow) h.Body.shadow.gameObject.SetActive(false); h.gameObject.SetActive(false); }
        }
        void Clear() { foreach (var e in Enemy.All.ToArray()) if (e) { if (Lan) Destroy(e.gameObject); else e.gameObject.SetActive(false); } }
        void At(PlayerController p, float x, float depth = Depth) { p.Teleport(x, depth, 1f); if (p == level.Player) level.SnapCamera(); }

        /// Keys for a hero: the keyboard of the one playing alone, or the input of that hero's own machine.
        IEnumerator Keys(PlayerController p, float seconds, float x = 0f, bool jump = false, bool melee = false, bool ride = false)
        {
            if (!Lan)
            {
                var keys = new System.Collections.Generic.List<Key>();
                if (x > 0f) keys.Add(Key.D); if (x < 0f) keys.Add(Key.A);
                if (jump) keys.Add(Key.Space); if (melee) keys.Add(Key.K); if (ride) keys.Add(Key.F);
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState(keys.ToArray()));
                yield return Wait(seconds);
                InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
            }
            else
            {
                Send(p, new Press { x = x, jump = jump, melee = melee, ride = ride });
                yield return Wait(.05f);
                Send(p, new Press { x = x, held = jump });
                yield return Wait(Mathf.Max(0f, seconds - .05f));
                Send(p, new Press());
            }
            yield return Wait(.1f);
        }
        [System.Serializable] struct Press { public float x; public bool jump, melee, ride, held, fire, meleeHeld; }
        static void Send(PlayerController p, Press press)
        {
            string words = JsonUtility.ToJson(press);
            if (p.LanSeat == LanSession.LocalSeat) Pressed(words); else LanSession.Broadcast("qa/shadows-keys", p.LanSeat + "|" + words);
        }
        /// On that hero's machine.
        internal static void Pressed(string words)
        {
            var p = JsonUtility.FromJson<Press>(words);
            LanWorld.TestInput(new Vector2(p.x, 0f), jump: p.jump, melee: p.melee, ride: p.ride, hopHeld: p.held, fire: p.fire, meleeHeld: p.meleeHeld);
        }

        IEnumerator Run(string dir, int[] parts)
        {
            bool cast = DeveloperSkillAccess.DevCast, god = Dev.God, paused = Enemy.AiPaused, ammo = Dev.InfiniteAmmo;
            Dev.SetGod(true); Enemy.AiPaused = true; DeveloperSkillAccess.DevCast = true; Dev.InfiniteAmmo = true;
            if (!Lan) devices = new TestDevices("shadow tour");
            film = WindupFilm.Begin(dir, 1920, 1080);
            foreach (int part in parts)
            {
                if (part == 4) yield return Everything();
                else if (part == 0) yield return Cars();
                else if (part == 1) yield return Summons();
                else if (part == 2) yield return Mount(2, 3, true);
                else yield return Mount(3, 2, false);
            }
            Say("end");
            if (film) film.End();
            devices?.Dispose();
            DeveloperSkillAccess.DevCast = cast; Dev.SetGod(god); Enemy.AiPaused = paused; Dev.InfiniteAmmo = ammo;
            Destroy(gameObject);
        }

        IEnumerator Cars()
        {
            yield return Cast(0, 1);
            var hero = Who(0); var friend = Who(1);
            foreach (string slot in new[] { "core", "a", "b", "ult" })
            {
                At(hero, Stand); At(friend, Stand + 4.2f, .6f);   // the friend's machine films too: it must see the car
                Say(slot + (RhinoMachines.Cast(hero, "rhino.fumbo.ride." + slot) ? "" : ": NOT CAST"));
                yield return Wait(3f);
                var car = hero.GetComponent<RhinoMachines>();
                foreach (var one in slot == "ult" ? new[] { hero, friend } : new[] { hero })
                {
                    one.Teleport(car.BoardingPosition.x, car.BoardingPosition.y, 1f); yield return null;
                    if (!RhinoMachines.OnVehicle(one)) Say($"aboard: {RhinoMachines.TryInteract(one)}");
                    yield return Wait(1f);
                }
                if (slot == "a")
                {
                    hero.autoHolds = 1 << RhinoMachines.JumpControl; yield return Wait(.6f); hero.autoHolds = 0; yield return Wait(.6f);
                    Say("up");
                }
                yield return Keys(hero, 1.3f, 1f); yield return Keys(hero, 1f, -1f);
                if (slot == "ult") { yield return Keys(hero, .1f, jump: true); yield return Wait(1f); }
                yield return Wait(.5f);
                Say("off"); RhinoMachines.LeaveSeat(hero); if (slot == "ult") RhinoMachines.LeaveSeat(friend);
                yield return Wait(1.3f);
                RhinoMachines.LeaveRoom(hero);   // the car away, for the next
                yield return Wait(.4f);
            }
        }

        IEnumerator Summons()
        {
            yield return Cast(0, -1);
            var hero = Who(0);
            foreach (string slot in new[] { "core", "a", "b", "ult" })
            {
                At(hero, Stand);
                Say("summon " + slot + (RhinoMachines.Cast(hero, "rhino.fumbo.summon." + slot) ? "" : ": NOT CAST"));
                yield return Wait(3.2f);
                yield return Keys(hero, 1f, 1f);
            }
            hero.ClearFollowers();
            Say("rusher and a cage");
            At(hero, Stand);
            if (CagedPupilRoom.Current) CagedPupilRoom.Current.DevReset(1);
            for (int i = 0; i < 2; i++)
            {
                var e = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == "rusher"), Stand + 3f + 2.4f * i, Depth - .8f + i * 1.4f);
                e.maxHp = e.hp = 100000000;
            }
            yield return Wait(2f);
            Enemy.AiPaused = false; yield return Wait(4f); Enemy.AiPaused = true;
            Clear();
            if (CagedPupilRoom.Current && CagedPupilRoom.Current.pupils.FirstOrDefault() is { } pupil)
            {
                Say("cage"); At(hero, pupil.x - 2.2f, pupil.depth); if (Lan) At(Who(1), pupil.x - 3.4f, pupil.depth - .6f); yield return Wait(2f);
                yield return Keys(hero, .8f, 1f); yield return Wait(1f);
            }
        }

        IEnumerator Mount(int main, int other, bool giraffe)
        {
            yield return Cast(main, other);
            var hero = Who(main); var friend = Who(other);
            foreach (var one in new[] { hero, friend })
            {   // out of the last part's beast
                if (one.Kit is WizardKit { Practice: { } spirit }) spirit.ExpireForm(); else if (one.Kit is YamiKit { Practice: { } beast }) beast.ExpireForm();
            }
            yield return Wait(1.2f);
            At(hero, Stand); At(friend, Stand - 2f);
            string id = PracticeSkillBook.GuideId(giraffe ? "giraffe" : "zebra", 0, 3);
            if (hero.RunGrowth is { levels: not null } growth && PracticeSkillBook.TryFind(hero.Def.id, id, out int route, out int stage)) growth.levels[RunSkillGrowth.Node(route, stage)] = 1;
            var skill = hero.Kit is YamiKit yami ? yami.TestSkill(id) : hero.Kit.PracticeSkill(id);
            skill.ReadyAt = 0f;
            Say(id + (hero.UseSkillForTest(skill) ? "" : ": NOT CAST"));
            yield return Wait(3.4f);
            if (hero.Kit is WizardKit tree) tree.Practice.ExpireForm(40f); else ((YamiKit)hero.Kit).Practice.ExpireForm(40f);
            bool on = false;
            for (int i = 0; i < 24 && !on; i++)
            {   // 木之灵 takes nobody before its door is gone
                friend.Teleport(hero.X - .6f, hero.Depth, 1f); yield return null;
                on = giraffe ? YamiPracticeCombat.TryRide(friend) : WizardPractice.TryRide(friend);
                if (!on) yield return Wait(.25f);
            }
            Say("on: " + on); yield return Wait(1.4f);
            yield return Keys(hero, 1.2f, 1f); yield return Keys(hero, 1f, -1f);
            yield return Keys(hero, .06f, jump: true); yield return Wait(1.2f);
            yield return Keys(hero, .06f, melee: true); yield return Wait(1.4f);
            Say("off");
            if (giraffe) YamiPracticeCombat.TryRide(friend); else WizardPractice.TryRide(friend);
            yield return Wait(.8f);
            friend.Teleport(hero.X - 2.4f, hero.Depth, 1f); yield return Wait(1.2f);
        }

        /// Held for a while on that hero's machine (co-op).
        static IEnumerator Hold(PlayerController p, float seconds, Press press)
        {
            Send(p, press); yield return Wait(.05f);
            press.melee = press.jump = press.ride = false;
            Send(p, press); yield return Wait(Mathf.Max(0f, seconds - .05f));
        }

        IEnumerator Everything()
        {
            const float Mid = Stand + 1f;
            yield return Cast(0, -1);
            var rhino = Who(0); var buck = Who(1); var yami = Who(2); var relie = Who(3);
            At(rhino, Mid - 4f, 4.6f); At(buck, Mid - 1f); At(yami, Mid - 3f, 1.2f); At(relie, Mid + 1f, 3.6f);
            yield return Wait(.4f);
            foreach (var one in new[] { yami, relie })
            {
                string id = PracticeSkillBook.GuideId(one == yami ? "giraffe" : "zebra", 0, 3);
                if (one.RunGrowth is { levels: not null } growth && PracticeSkillBook.TryFind(one.Def.id, id, out int route, out int stage)) growth.levels[RunSkillGrowth.Node(route, stage)] = 1;
                var form = one.Kit is YamiKit kit ? kit.TestSkill(id) : one.Kit.PracticeSkill(id);
                form.ReadyAt = 0f;
                Say(id + (one.UseSkillForTest(form) ? "" : ": NOT CAST"));
            }
            var door = buck.Kit.PracticeSkill("gorilla.fumbo.summon.b"); door.ReadyAt = 0f;
            Say("door" + (buck.UseSkillForTest(door) ? "" : ": NOT CAST"));
            Say("truck" + (RhinoMachines.Cast(rhino, "rhino.fumbo.ride.b") ? "" : ": NOT CAST"));
            yield return Wait(3.6f);
            if (relie.Kit is WizardKit tree) tree.Practice.ExpireForm(60f);
            if (yami.Kit is YamiKit beast) beast.Practice.ExpireForm(60f);
            var car = rhino.GetComponent<RhinoMachines>();
            rhino.Teleport(car.BoardingPosition.x, car.BoardingPosition.y, 1f); yield return null;
            Say($"aboard: {RhinoMachines.TryInteract(rhino)}");
            void Foe(string prefix, float x, float depth)
            {
                var e = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == prefix), x, depth);
                e.maxHp = e.hp = 100000000;
            }
            Foe("armturret", buck.X + 6.5f, buck.Depth); Foe("shieldmech", Mid + 4f, 1.2f); Foe("shieldmech", Mid - 4.5f, 1.4f);
            yield return Wait(1f);
            Enemy.AiPaused = false;
            Say("all at once");
            var busy = new[] { StartCoroutine(Giraffe(yami)), StartCoroutine(Unicorn(relie)), StartCoroutine(Drive(rhino)) };
            foreach (var one in busy) yield return one;
            Enemy.AiPaused = true;
            Send(yami, new Press()); Send(relie, new Press()); Send(rhino, new Press());
            yield return Wait(1f);
        }
        IEnumerator Giraffe(PlayerController p)
        {
            for (int lap = 0; lap < 12; lap++)
            {   // to and fro at the run: J held, then K
                bool k = lap % 6 >= 3; float way = lap % 2 == 0 ? 1f : -1f;
                yield return Hold(p, lap % 3 == 2 ? 1f : 1.3f, new Press { x = way, fire = !k, meleeHeld = k, melee = k && lap % 3 == 0 });
                if (lap % 3 == 2) yield return Hold(p, .4f, new Press { x = way });
            }
        }
        IEnumerator Unicorn(PlayerController p)
        {
            for (int lap = 0; lap < 6; lap++)
            {
                float way = lap % 2 == 0 ? 1f : -1f; bool k = lap % 4 >= 2;
                yield return Hold(p, .9f, new Press { x = way });
                yield return Hold(p, .8f, new Press { x = way, fire = !k, meleeHeld = k, melee = k });
                yield return Hold(p, .5f, new Press { x = way });
                yield return Hold(p, .4f, new Press());
            }
        }
        IEnumerator Drive(PlayerController p)
        {
            for (int lap = 0; lap < 6; lap++) { yield return Hold(p, 1.2f, new Press { x = lap % 2 == 0 ? 1f : -1f }); yield return Hold(p, 1.2f, new Press()); }
        }

        void OnDestroy() { devices?.Dispose(); if (Current == this) Current = null; }
    }
}
#endif
