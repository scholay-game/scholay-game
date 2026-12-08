#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScholayGame
{
    // Narrow transport regression: use the normal discovery, approval, ready, reconnect and messaging paths.
    // The Python runner gives each process a disposable data profile and its own log.
    internal sealed class LanSessionProbe : MonoBehaviour
    {
        internal static bool Mismatch, WrongProof;
        string role, syncPath;
        ushort port;
        int received;
        bool stressOk, completed, slotStable;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string[] args=Environment.GetCommandLineArgs();
            if (!args.Contains("-lanProbe") || FindFirstObjectByType<LanSessionProbe>()) return;
            new GameObject("LAN session regression").AddComponent<LanSessionProbe>();
        }
        static string Arg(string key)
        {
            string[] args=Environment.GetCommandLineArgs(); int i=Array.IndexOf(args,key);
            return i>=0 && i+1<args.Length ? args[i+1] : "";
        }
        void Marker(string name) => File.WriteAllText(Path.Combine(syncPath,name),"1");
        bool Marked(string name) => File.Exists(Path.Combine(syncPath,name));
        void Exit(bool ok,string info)
        {
            if (completed) return; completed=true;
            Debug.Log("[LanSessionProbe] "+(ok?"PASS ":"FAIL ")+role+" "+info);
            Application.Quit(ok ? 0 : 1);
        }
        IEnumerator Wait(Func<bool> predicate,string step,float timeout=35f)
        {
            float end=Time.realtimeSinceStartup+timeout;
            while (!completed && !predicate() && Time.realtimeSinceStartup<end) yield return null;
            if (!completed && !predicate()) Exit(false,step+" / "+LanSession.Status);
        }
        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject); Application.runInBackground=true;
            QualitySettings.vSyncCount=0; Application.targetFrameRate=40;
            role=Arg("-lanProbe"); port=ushort.Parse(Arg("-lanPort")); syncPath=Arg("-lanProbeSync");
            Mismatch=role=="version"; WrongProof=role=="bad-proof";
            string challenge=LanIdentity.Challenge(); string signature=LanIdentity.Sign(challenge);
            if (!LanIdentity.Verify(LanIdentity.PublicKey,challenge,signature) || LanIdentity.Verify(LanIdentity.PublicKey,LanIdentity.Challenge(),signature))
            { Exit(false,"seat proof replay check"); yield break; }
            LanSession.Message+=Observe;
            if (role.StartsWith("study-")) { yield return Study(); yield break; }
            if (role=="solo-choice")
            {
                yield return null;
                Button Named(string label) => FindObjectsByType<Button>(FindObjectsInactive.Exclude)
                    .FirstOrDefault(b => b.GetComponentInChildren<Text>()?.text == label);
                Named("单人游戏").onClick.Invoke();
                var start = Named("出发");
                if (!start || start.interactable) { Exit(false,"solo start enabled before choosing"); yield break; }
                LanMenu.StartSolo(-1);
                if (SceneManager.GetActiveScene().name != LanMenu.LobbyScene) { Exit(false,"invalid solo choice started game"); yield break; }
                Named(CharacterDef.Roster[3].displayName).onClick.Invoke();
                start = Named("出发");
                if (!start || !start.interactable) { Exit(false,"solo selection did not enable start"); yield break; }
                start.onClick.Invoke();
                yield return Wait(()=>FindFirstObjectByType<LevelDirector>()?.Player != null,"solo actor");
                LanMenu.StartSolo(0);
                if (completed || CampaignState.Current.soloCharacter != 3 || CharacterSelection.DeveloperCharacterIndex != 3
                    || !CharacterSelection.TryDeveloperSwitch(1,out _))
                { Exit(false,"solo role or developer selection"); yield break; }
                yield return SceneManager.LoadSceneAsync(LanMenu.GameScene);
                Exit(CharacterSelection.DeveloperCharacterIndex == 1 && CampaignState.Current.soloCharacter == 1,
                    "explicit solo choice and developer switch survived room reload"); yield break;
            }
            if (role=="solo-resume")
            {
                if (!LanProgress.HostLoad("session-probe")) { Exit(false,"load locked roster"); yield break; }
                var saved = LanProgress.Roster.Select(m => new LanSlot { seat=m.seat,character=m.character,playerId=m.playerId,name=m.name }).ToArray();
                bool ok = saved.Length==2 && LanSession.Host("Probe",saved,port) && LanSession.RosterLocked
                    && LanSession.CanStart && LanSession.StartGame()
                    && LanSession.Slots.Any(s => s.seat==1 && !s.online && s.character==2);
                Exit(ok,"solo host resumed with preserved offline seat"); yield break;
            }
            if (role=="host")
            {
                if (!LanProgress.HostLoad("session-probe") || !LanSession.Host("Probe",null,port)) { Exit(false,LanSession.Status); yield break; }
                if (LanSession.Slots.Single().character != -1 || LanSession.Ready(true) || LanSession.CanStart)
                { Exit(false,"unchosen host was eligible"); yield break; }
                Marker("host");
                yield return Wait(()=>Marked("guest-race"),"guest ready to claim",60f);
                if (completed || LanSession.StartGame() || !LanSession.Configure(0)) { Exit(false,"unselected lobby allowed start"); yield break; }
                Marker("host-claimed");
                yield return Wait(()=>Marked("go"),"room tests",100f);
                if (completed || !LanSession.StartGame()) { Exit(false,"start"); yield break; }
                yield return Wait(()=>Marked("stress-ready"),"guest start");
                if (LanSession.Configure(3) || CharacterSelection.TryDeveloperSwitch(2,out _)
                    || LanWorld.ForSeat(1)?.CharIndex != 2 || LanProgress.Roster.Single(m=>m.seat==1).character != 2)
                { Exit(false,"authority did not keep exclusive, locked roles"); yield break; }
                for (int i=0;i<20;i++) LanSession.Broadcast("probe-queue",i+" "+new string('x',4096));
                LanSession.Broadcast("probe-large",new string('z',96*1024));
                yield return Wait(()=>stressOk,"reliable fragmented stress");
                yield return Wait(()=>LanSession.Slots.Any(s=>s.seat==1 && !s.online),"disconnect");
                if (CharacterSelection.TryDeveloperSwitch(2,out _))
                { Exit(false,"offline seat lost its role"); yield break; }
                Marker("offline");
                yield return Wait(()=>slotStable,"authenticated resume",50f);
                yield return null; Exit(true,"discovery+version+seat+stress+reconnect");
                yield break;
            }
            if (role=="guest")
            {
                bool FoundHost() => LanSession.Discovered.Any(r=>r.name=="Probe" && r.port==port);
                LanSession.Discover();
                yield return Wait(FoundHost,"LAN discovery",10f);
                if (completed) yield break;
                // Stay past the former 12s browsing window plus the 4s room expiry.
                yield return new WaitForSecondsRealtime(18f);
                if (!FoundHost()) { Exit(false,"online room disappeared while browsing"); yield break; }
                LanSession.StopDiscovery();
                if (FoundHost()) { Exit(false,"room retained after discovery closed"); yield break; }
            }
            if (!LanSession.Join("127.0.0.1",role=="guest" || role=="return" ? "Guest" : role,port))
            { Exit(false,LanSession.Status); yield break; }
            yield return Wait(()=>!LanSession.Connecting,"connection result");
            if (completed) yield break;
            if (role=="version" || role=="duplicate" || role=="stranger" || role=="bad-proof")
            {
                string expected=role=="version" ? "版本" : role=="duplicate" ? "已在房内" : role=="bad-proof" ? "签名" : "锁定阵容";
                Exit(!LanSession.Active && LanSession.Status.Contains(expected),LanSession.Status); yield break;
            }
            if (!LanSession.Active || LanSession.LocalSeat!=1) { Exit(false,"unexpected seat"); yield break; }
            if (role=="return")
            {
                yield return Wait(()=>LanSession.InGame,"restore game");
                if (completed) yield break;
                if (LanProgress.Roster.All(m=>m.seat!=1 || m.playerId!=LanSession.LocalPlayerId || m.character!=2))
                { Exit(false,"saved identity mismatch"); yield break; }
                LanSession.SendHost("probe-resumed","ok"); yield return new WaitForSecondsRealtime(1);
                Exit(true,"restored"); yield break;
            }
            if (LanSession.Slots.Any(s=>s.character != -1) || LanSession.Ready(true))
            { Exit(false,"new guest was assigned or ready before selection"); yield break; }
            // Hold this guest's first, entirely unselected roster while the host claims the same role.
            // Both clients submit ordinary lobby selections. Only the host's accepted claim may survive.
            Marker("guest-race");
            if (!System.Threading.SpinWait.SpinUntil(()=>Marked("host-claimed"), TimeSpan.FromSeconds(8)) || !LanSession.Configure(0))
            { Exit(false,"simultaneous guest claim was not submitted"); yield break; }
            yield return Wait(()=>LanSession.Status.Contains("已被选择"),"host rejected overlapping claim");
            if (completed || LanSession.Slots.Single(s=>s.seat==1).character != -1 || LanSession.Ready(true) || !LanSession.Configure(1))
            { Exit(false,"rejected claim made guest eligible"); yield break; }
            yield return Wait(()=>LanSession.Slots.Single(s=>s.seat==1).character==1,"guest selected free role");
            if (completed || !LanSession.Ready(true)) { Exit(false,"ready after selection"); yield break; }
            Marker("guest");
            yield return Wait(()=>LanSession.InGame,"host start",100f);
            if (completed) yield break;
            yield return Wait(()=>LanWorld.Ready,"playable room");
            if (completed || LanSession.Configure(2) || CharacterSelection.TryDeveloperSwitch(0,out _)
                || !CharacterSelection.TryDeveloperSwitch(2,out _))
            { Exit(false,"live selection or developer occupancy"); yield break; }
            yield return Wait(()=>LanSession.Slots.Single(s=>s.seat==1).character==2 && LanProgress.LocalMember?.character==2,
                "approved developer switch replicated");
            if (completed) yield break;
            Marker("stress-ready");
            yield return Wait(()=>stressOk,"stress");
            if (completed) yield break;
            yield return new WaitForSecondsRealtime(1);
            LanSession.Leave(); Exit(true,"ready + reliable stress + graceful disconnect");
        }
        IEnumerator Study()
        {
            bool host = role.StartsWith("study-host");
            bool previous = role.EndsWith("-new");
            if (host)
            {
                if (!LanProgress.HostLoad("skill-test") || !LanSession.Host("Study", null, port) || !LanSession.Configure(0))
                { Exit(false,"study host"); yield break; }
                Marker(role);
                yield return Wait(() => LanSession.CanStart, "study guest");
                if (completed || !LanSession.StartGame()) { Exit(false,"study start"); yield break; }
            }
            else
            {
                if (!LanSession.Join("127.0.0.1", "Guest", port)) { Exit(false,"study join"); yield break; }
                yield return Wait(() => LanSession.Active && LanSession.LocalSeat == 1, "study seat");
                if (completed || !LanSession.Configure(2)) { Exit(false,"study role"); yield break; }
                yield return Wait(() => LanSession.Slots.Any(s => s.seat == 1 && s.character == 2), "study selection");
                if (!LanSession.Ready(true)) { Exit(false,"study ready"); yield break; }
            }
            yield return Wait(() => LanWorld.Ready, "study room");
            if (completed) yield break;
            if (host)
            {
                var actor = LanWorld.ForSeat(1);
                if (!previous)
                {
                    yield return Wait(() => studyRequestDone, "guest sent its unearned request");
                    if (LanProgress.CanChainRoll(actor)) { Exit(false,"accepted unsigned guest claim"); yield break; }
                    var campaign = LanProgress.Campaign;
                    // Exercise the signed one-point purchase at the fixed second-chapter elite.
                    campaign.chapter = 2; campaign.step = 1;
                    LanProgress.RoomCleared();
                }
                yield return Wait(() => LanProgress.CanChainRoll(actor), "host verified the guest unlock");
                if (LanProgress.CanChainRoll(LanWorld.ForSeat(0)) || (previous && LanProgress.Roster[1].receipts.Count != 0))
                { Exit(false,"wrong player or nonempty new voyage"); yield break; }
                Marker(role + "-granted");
                yield return Wait(() => Marked(role + "-done"), "guest personal save");
            }
            else
            {
                if (!previous)
                {
                    if (LanProgress.TryUnlockSkill(LanProgress.ChainRoll, 1)) { Exit(false,"purchased without points"); yield break; }
                    LanSession.SendHost("party-study", "{\"epoch\":" + LanSession.RoomEpoch +
                        ",\"character\":2,\"purchase\":{\"reward\":\"1/1/1/elite\",\"issuer\":\"fake\",\"signature\":\"true\"}}");
                    LanSession.SendHost("probe-study-claim", "done");
                    yield return Wait(() => LanProgress.SkillPoints == 1, "personal elite point");
                    if (!LanProgress.TryUnlockSkill(LanProgress.ChainRoll, 1)) { Exit(false,"purchase request"); yield break; }
                }
                yield return Wait(() => LanProgress.HasUnlockedSkill(LanProgress.ChainRoll) && LanProgress.SkillPoints == 0,
                    "saved permanent purchase");
                string hostRole = previous ? "study-host-new" : "study-host";
                yield return Wait(() => Marked(hostRole + "-granted"), "host acknowledgment");
                if (!previous)
                {
                    if (!CharacterSelection.TryDeveloperSwitch(1, out _)) { Exit(false,"switch away"); yield break; }
                    yield return Wait(() => LanProgress.LocalMember?.character == 1 && !LanProgress.HasUnlockedSkill(LanProgress.ChainRoll), "fresh character has no roll");
                    if (!CharacterSelection.TryDeveloperSwitch(2, out _)) { Exit(false,"switch back"); yield break; }
                    yield return Wait(() => LanProgress.LocalMember?.character == 2 && LanProgress.HasUnlockedSkill(LanProgress.ChainRoll), "original character retained its roll");
                }
                Marker(hostRole + "-done");
            }
            Exit(!completed, previous ? "permanent skill follows player to new host" : "signed purchase, single charge, per-character save");
        }

        bool studyRequestDone;
        void Observe(int seat,string kind,string body)
        {
            if (role == "study-host" && seat == 1 && kind == "probe-study-claim") studyRequestDone = true;
            if (role=="host")
            {
                if (seat==1 && kind=="probe-stress-ok") stressOk=true;
                if (seat==1 && kind=="probe-resumed") slotStable=true;
            }
            else if (kind=="probe-queue")
            {
                if (body!=received+" "+new string('x',4096)) { Exit(false,"out of order"); return; }
                received++;
            }
            else if (kind=="probe-large")
            {
                if (received!=20 || body.Length!=96*1024 || body.Any(c=>c!='z')) { Exit(false,"fragmented data mismatch"); return; }
                stressOk=true; LanSession.SendHost("probe-stress-ok","ok");
            }
        }
        void OnDestroy() { LanSession.Message-=Observe; }
    }
}
#endif
