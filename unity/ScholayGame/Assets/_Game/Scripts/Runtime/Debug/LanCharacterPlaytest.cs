#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // Three standalone Players with isolated profiles. Only scripts/lan_character_playtest.py enables this driver.
    public sealed class LanCharacterPlaytest : MonoBehaviour
    {
        int role;
        ushort port;
        string output;
        bool returning, guestObserved, finish;
        readonly bool[] seen = new bool[4];

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Arg("-lanCharacterRole") == null || FindAnyObjectByType<LanCharacterPlaytest>()) return;
            new GameObject("LAN character test").AddComponent<LanCharacterPlaytest>();
        }

        IEnumerator Start()
        {
            role = int.Parse(Arg("-lanCharacterRole"));
            port = ushort.Parse(Arg("-lanCharacterPort"));
            output = Arg("-lanCharacterOutput");
            returning = Arg("-lanCharacterBack") == "1";
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 23;
            LanSession.Message += Receive;
            yield return null;
            if (!returning && !Application.isBatchMode)
            {
                yield return Capture("home");
                var button = FindObjectsByType<Button>(FindObjectsInactive.Exclude).First(b => b.GetComponentInChildren<Text>().text == "局域网合作");
                button.onClick.Invoke();
                yield return Capture("browse");
            }

            if (role == 0)
            {
                Require(LanProgress.HostLoad("character-check") && LanSession.Host("房主 牛犀犀", null, port), "open isolated voyage");
                Debug.Log("[LanCharacter] LISTENING");
            }
            else Require(LanSession.Join("127.0.0.1", role == 1 ? "客机 雅美" : "客机 巴克", port), "join");
            yield return Wait(() => LanSession.Active, "joined");
            int character = role == 0 ? 0 : role == 1 ? 2 : 1;
            if (!returning)
            {
                while (LanSession.Slots.First(s => s.seat == LanSession.LocalSeat).character != character)
                {
                    LanSession.Configure(character);
                    yield return new WaitForSecondsRealtime(.2f);
                }
                LanSession.Ready(true);
                Debug.Log("[LanCharacter] CHARACTER READY");
                yield return Wait(() => LanSession.Slots.Count(s => s.ready && s.online) == 3, "three selected");
                yield return Capture("party");
                if (role == 0)
                {
                    // Lobby transport carries only its built-in roster/settings until StartGame.
                    yield return Wait(() => File.Exists(Path.Combine(output,"1.party")) && File.Exists(Path.Combine(output,"2.party")), "guests observed party");
                    Require(LanSession.StartGame(), "start");
                }
                else File.WriteAllText(Path.Combine(output, role + ".party"), "ready");
            }
            yield return Wait(() => LanWorld.Ready, "world ready");
            if (role == 0) yield return Host();
            else yield return Guest();
            yield return new WaitForSecondsRealtime(.7f);
            Debug.Log("[LanCharacter] PASS " + role);
            Application.Quit(0);
        }

        void Update()
        {
            if (LanWorld.StoryVisible) LanWorld.TestConfirmStory();
        }

        IEnumerator Capture(string name)
        {
            if (Application.isBatchMode) yield break;
            yield return new WaitForSecondsRealtime(.7f);
            string file = Path.Combine(output, role + "-" + name + ".png");
            ScreenCapture.CaptureScreenshot(file);
            yield return Wait(() => File.Exists(file) && new FileInfo(file).Length > 1000, "screen " + name);
        }

        static IEnumerator Wait(Func<bool> ready, string reason)
        {
            float deadline = Time.realtimeSinceStartup + 100f;
            while (!ready())
            {
                Require(Time.realtimeSinceStartup < deadline, reason + " timeout");
                yield return null;
            }
        }

        static void Require(bool value, string reason)
        {
            if (!value) throw new InvalidOperationException("[LanCharacter] FAIL " + reason);
        }

        void Receive(int seat, string kind, string json)
        {
            if (LanSession.IsHost)
            {
                if (kind == "character/observed") seen[seat] = true;
            }
            else if (seat == 0)
            {
                if (kind == "character/shoot") LanWorld.TestInput(Vector2.zero, fireTap:true);
                if (kind == "character/verify") guestObserved = true;
                if (kind == "character/finish") finish = true;
            }
        }

        IEnumerator Guest()
        {
            if (!returning)
            {
                yield return Wait(() => LanWorld.Ready && LanWorld.RoomId == "c1a", "combat");
                yield return Capture("combat");
            }
            else
            {
                yield return Wait(() => guestObserved, "rejoin verification");
                yield return Wait(() => LanWorld.TrySeatState(LanSession.LocalSeat,out _,out int hp,out int ammo)
                    && hp == (role == 1 ? 59 : 85) && ammo == (role == 1 ? -1 : 1), "restored client HP and ammo");
                LanSession.SendHost("character/observed", "");
                yield return Capture("return");
            }
            yield return Wait(() => finish, "host finished");
        }

        IEnumerator Host()
        {
            yield return Wait(() => !LanWorld.StoryVisible, "hub story");
            Debug.Log("[LanCharacter] hub ready");
            foreach (var s in LanSession.Slots) LanWorld.ForSeat(s.seat).Body.x = LevelDirector.ExitX;
            yield return Wait(() => LanWorld.Ready && LanWorld.RoomId == "c1a", "first combat room");
            Debug.Log("[LanCharacter] combat ready");
            Enemy.AiPaused = true;
            var rhino = LanWorld.ForSeat(0);
            int yamiSeat = LanSession.Slots.Single(s => s.character == 2).seat;
            int buckSeat = LanSession.Slots.Single(s => s.character == 1).seat;
            var yami = LanWorld.ForSeat(yamiSeat);
            var buck = LanWorld.ForSeat(buckSeat);
            var target = Enemy.All.First(e => e.Alive);

            yami.Teleport(-5f,1.2f,1f); buck.Teleport(-4.8f,1.2f,1f); rhino.Teleport(-5.3f,1.2f,1f);
            Require(yami.maxHp >= 60 && buck.maxHp >= 85, "fixture HP");
            yami.ApplyDamage(yami.Hp - 34,new HitInfo { tick=true },null);
            buck.ApplyDamage(buck.Hp - 85,new HitInfo { tick=true },null);
            Require(!yami.TakeHit(10,rhino.X,false,rhino) && !yami.ApplyDamage(9,new HitInfo { tick=true },rhino) && yami.Hp == 34,
                "melee and status friendly fire");
            // Switch the real skill three times, respecting its cooldown and form transition.
            for (int i=0;i<3;i++)
            {
                yield return Wait(() => rhino.UseSkill(0), "chamber switch");
                yield return new WaitForSecondsRealtime(1.3f);
            }
            var bullet = rhino.NextBullet();
            Require(bullet.element == Element.Life, "treatment chamber");
            for (int i=0;i<3;i++)
            {
                DamageSystem.Deal(new DamagePacket {attacker=rhino,owner=rhino,element=bullet.element,source=DamageSource.Weapon,
                    min=1,max=1,noCrit=true,reaction=new HitInfo {tick=true}}, target);
                Require(yami.Hp == (i<2 ? 34 : 59) && buck.Hp == 85, "three enemy hits heal the nearby lowest health ally");
            }
            // Both edges of a remote tap must reach the authoritative finite-ammo character.
            LanSession.SendSeat(buckSeat,"character/shoot","");
            yield return Wait(() => buck.ShotsFired > 0, "remote fire");
            yield return new WaitForSecondsRealtime(.32f);
            Require(buck.Ammo == 1 && Mathf.Approximately(buck.LastRangedPower, 1f),"remote tap fired one ordinary shell");

            var kit = (YamiKit)yami.Kit;
            YamiKit.RespawnSeconds = 25f; // Leave room for NGO to detect a terminated process before the cooldown ends.
            var owl = kit.Summons[0];
            owl.ApplyDamage(9,new HitInfo {tick=true},null);
            kit.Summons[1].ApplyDamage(10000,new HitInfo {tick=true},null);
            yield return Wait(() => kit.RespawnLeft(1) > 0,"owl cooldown started");
            int epoch = LanSession.RoomEpoch;
            Debug.Log("[LanCharacter] DISCONNECT");
            yield return Wait(() => !yami.gameObject.activeSelf && !buck.gameObject.activeSelf,"offline slots");
            Require(!owl.gameObject.activeSelf && !yami.ApplyDamage(10,new HitInfo {tick=true},null),"absent team excluded");
            Debug.Log("[LanCharacter] OFFLINE");
            yield return Wait(() => yami.gameObject.activeSelf && buck.gameObject.activeSelf,"reloaded original seats");
            Require(epoch == LanSession.RoomEpoch && LanWorld.RoomId=="c1a" && yami.Hp==59 && buck.Hp==85 && buck.Ammo==1,
                "authoritative room, health and spent ammunition retained");
            Require(ReferenceEquals(owl,kit.Summons[0]) && owl.Alive && !kit.Summons[1] && kit.RespawnLeft(1)>0,
                "live owl and paused dead owl cooldown retained");
            owl.ApplyDamage(kit.Style.hp - 8,new HitInfo {tick=true},null);
            Require(!owl.Alive, "owl retained its pre-disconnect damage");
            LanSession.Broadcast("character/verify","");
            yield return Wait(() => seen.Count(x => x) == 2, "both clients agree with authority");
            yield return Capture("combat");
            LanSession.Broadcast("character/finish","");
        }

        void OnDestroy() => LanSession.Message -= Receive;
    }
}
#endif
