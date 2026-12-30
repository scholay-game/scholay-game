#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// 人物融入环境 (do lineup k=<room>:<enemy>,<enemy>,… path=<png>): the four heroes and some enemies standing still on fixed
    /// spots in a painted room, then a screenshot, so that two ways of lighting them can be held side by side. do frametime
    /// k=<seconds> gives the average frame time of whatever is on screen, with no frame-rate limit.
    internal sealed class ActorLineup : MonoBehaviour
    {
        const float Mid = 14f;
        static readonly Vector2[] HeroSpots = { new(Mid, 2.2f), new(Mid - 2.3f, 3.6f), new(Mid + 2.3f, 3.6f), new(Mid + 4.2f, 2f) };
        static readonly Vector2[] FoeSpots = { new(Mid + 6.6f, 3f), new(Mid - 4.4f, 2.2f), new(Mid - 7f, 3.4f) };

        static GameObject stand;

        internal static bool Show(LevelDirector level, string arg, string png)
        {
            if (!level || !level.Player || string.IsNullOrEmpty(arg)) return false;
            var parts = arg.Split(':');
            if (!level.DevShowRoomArt(parts[0])) return false;
            if (stand) Destroy(stand);
            stand = new GameObject("actor lineup");
            stand.AddComponent<ActorLineup>().StartCoroutine(Run(level, parts.Length > 1 ? parts[1].Split(',') : new string[0], png));
            return true;
        }

        static void Hide(DepthBody body)
        {
            if (body.shadow) body.shadow.gameObject.SetActive(false);
            body.gameObject.SetActive(false);
        }

        static IEnumerator Run(LevelDirector level, string[] foes, string png)
        {
            Dev.SetGod(true);
            Enemy.AiPaused = true;
            level.ClearEnemies();
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != level.Player) Hide(other.GetComponent<DepthBody>());
            foreach (var npc in FindObjectsByType<NpcIdle>(FindObjectsSortMode.None)) Hide(npc.GetComponent<DepthBody>());
            level.Player.Teleport(HeroSpots[0].x, HeroSpots[0].y, 1f);
            level.SnapCamera();
            int at = 1;
            foreach (var def in CharacterDef.Roster)
            {
                if (def == level.Player.Def) continue;
                var npc = level.SpawnNpc(LevelDirector.NpcPrefixOf(def), HeroSpots[at].x, HeroSpots[at].y);
                npc.transform.SetParent(stand.transform);
                at++;
            }
            for (int i = 0; i < foes.Length && i < FoeSpots.Length; i++)
            {
                var def = Campaign.AllEnemies().FirstOrDefault(d => d.prefix == foes[i]);
                if (def != null) level.SpawnCampaignEnemy(def, FoeSpots[i].x, FoeSpots[i].y);
            }
            yield return new WaitForSeconds(2.5f);   // their arrival lights are gone
            yield return new WaitForEndOfFrame();
            if (!string.IsNullOrEmpty(png)) ScreenCapture.CaptureScreenshot(png);
            yield return null;
            Debug.Log("[ActorLineup] " + png);
        }

        /// do record k=<dir> v=<seconds>: whatever is on screen, in real time, with its sound (WindupFilm's recorder).
        internal static bool Record(string dir, float seconds)
        {
            var film = string.IsNullOrEmpty(dir) ? null : WindupFilm.Begin(dir);
            if (film) { UnityEngine.Object.DontDestroyOnLoad(film.gameObject); film.StartCoroutine(Recording(film, seconds)); }   // a walk into the next room loads the scene again
            return film;
        }

        static IEnumerator Recording(WindupFilm film, float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            film.End();
        }

        internal static void FrameTime(float seconds) =>
            new GameObject("frame time").AddComponent<ActorLineup>().StartCoroutine(Measure(Mathf.Max(1f, seconds)));

        static IEnumerator Measure(float seconds)
        {
            int rate = Application.targetFrameRate, sync = QualitySettings.vSyncCount;
            Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            yield return new WaitForSecondsRealtime(.5f);
            int from = Time.frameCount;
            float began = Time.realtimeSinceStartup;
            yield return new WaitForSecondsRealtime(seconds);
            float ms = (Time.realtimeSinceStartup - began) * 1000f / (Time.frameCount - from);
            Application.targetFrameRate = rate; QualitySettings.vSyncCount = sync;
            Debug.Log($"[ActorLineup] frame {ms:0.00} ms at {Screen.width}x{Screen.height}, " +
                      $"{FindObjectsByType<LayeredCharacterView>(FindObjectsSortMode.None).Length} actors");
        }
    }
}
#endif
