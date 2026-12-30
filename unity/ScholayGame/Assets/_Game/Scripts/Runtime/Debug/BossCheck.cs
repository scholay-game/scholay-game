#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// What the checks and films of the bosses with a kit of their own (Enemy.BossKit.cs) share; each boss has its own class
    /// (DifaCheck, ...). In the room the solo hero stands in: do bosscheck k=difa → [Boss] lines, the last one
    /// "[Boss] STATUS …"; do bossmoves k=difa:<dir> films its moves in turn, do bossfight k=difa:<dir> a whole fight at its
    /// chapter's strength, the statistics bot playing (WindupFilm's pictures and sound).
    internal abstract class BossCheck : MonoBehaviour
    {
        static BossCheck running;
        protected LevelDirector level;
        protected PlayerController p;
        protected Enemy boss;
        int passed, failed;
        float start;

        static BossCheck Of(GameObject go, string prefix) => prefix switch
        {
            "difa" => go.AddComponent<DifaCheck>(),
            "eelbattery" => go.AddComponent<EelCheck>(),
            "concierge" => go.AddComponent<ConciergeCheck>(),
            "speaker" => go.AddComponent<SpeakerCheck>(),
            "oathidol" => go.AddComponent<OathIdolCheck>(),
            "baizhou" => go.AddComponent<BaizhouCheck>(),
            "liger" => go.AddComponent<LigerCheck>(),
            "mandrill" => go.AddComponent<MandrillCheck>(),
            "tapirmech" => go.AddComponent<TapirMechCheck>(),
            "apeknight" => go.AddComponent<ApeKnightCheck>(),
            _ => null
        };
        protected abstract string Prefix { get; }
        protected abstract IEnumerator Checks();
        protected abstract IEnumerator Moves();
        /// Every frame of the filmed fight after the bot's own: what a hero who knows this boss does.
        protected virtual void Play(CampaignBot bot) { }
        protected virtual string Now => "";

        internal static bool Start(LevelDirector level, string key, int what)
        {
            if (running || !level || !level.Player || LanSession.Active || string.IsNullOrEmpty(key)) return false;
            int cut = key.IndexOf(':');
            string prefix = cut < 0 ? key : key.Substring(0, cut), dir = cut < 0 ? null : key.Substring(cut + 1);
            if (what > 0 && string.IsNullOrEmpty(dir)) return false;
            var go = new GameObject("boss check");
            running = Of(go, prefix);
            if (!running) { Destroy(go); return false; }
            running.level = level; running.p = level.Player; level.DoorsHeld = true;
            running.StartCoroutine(what == 0 ? running.RunChecks() : what == 1 ? running.RunMoves(dir) : running.Fight(dir));
            return true;
        }

        protected void Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            Debug.Log($"[Boss] {(ok ? "ok  " : "FAIL")} {what}");
        }
        protected static IEnumerator Until(Func<bool> done, float seconds)
        {
            for (float t = 0f; t < seconds && !done(); t += Time.deltaTime) yield return null;
        }
        protected static WaitForSeconds Wait(float s) => new WaitForSeconds(s);
        protected BossMove Move(string id) => Array.Find(boss.bossDef.moves, m => m.id == id);
        protected void Do(string id) => boss.BeginBossMove(Move(id));
        protected static int Left(string name) => FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(r => r.name == name);
        protected static float Mid => Enemy.LaneCentre(1);
        protected static float Centre => (LevelDirector.PlayerMinX + LevelDirector.PlayerMaxX) * .5f;
        protected int Circles => Hazard.All.Count(h => h && h.Owner == boss);
        protected bool Idle => boss.State == EnemyState.Chase;

        protected virtual void Ready() { }   // a new boss stands there: what the checks leave out of it

        /// A new boss of a million health, the hero dx from it; it does nothing by itself.
        protected IEnumerator Fresh(float dx, float depth, float at = float.NaN)
        {
            level.ClearEnemies();
            yield return null;
            float x = float.IsNaN(at) ? Centre : at;
            p.Teleport(Mathf.Clamp(x + dx, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX), depth, -Mathf.Sign(dx)); p.Heal();
            boss = level.SpawnBoss(x, Mid, Prefix);
            boss.maxHp = boss.hp = 1000000;
            Enemy.AiPaused = true;
            yield return null; yield return null;
            Ready();
            yield return Wait(.25f);
        }

        protected void Alone()
        {
            p.ClearFollowers();
            foreach (var other in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (other != p) other.gameObject.SetActive(false);
        }

        /// A blow of so much from the hero's side; what its body lost.
        protected int Blow(int damage, bool heavy = false)
        {
            int was = boss.hp;
            boss.TakeHit(new HitInfo { damage = damage, type = heavy ? HitType.Heavy : HitType.Light, dirX = Mathf.Sign(boss.X - p.X), point = boss.Center });
            return was - boss.hp;
        }
        /// A blow on one of its parts, as a hero's own hit arrives there.
        protected bool Strike(Enemy part)
        {
            if (!part) return false;
            DamageSystem.Deal(new DamagePacket { attacker = p, owner = p, source = DamageSource.Skill, min = 50, max = 50, noCrit = true,
                reaction = new HitInfo { type = HitType.Light, dirX = Mathf.Sign(part.X - p.X), point = part.Center } }, part);
            return true;
        }
        protected void Walk(float x, float depth)
        {
            float dx = x - p.X, dd = depth - p.Depth;
            p.autoMove = new Vector2(Mathf.Abs(dx) < .15f ? 0f : Mathf.Sign(dx), Mathf.Abs(dd) < .1f ? 0f : Mathf.Sign(dd));
        }
        protected IEnumerator Go(float x, float depth, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) { Walk(x, depth); yield return null; }
            p.autoMove = Vector2.zero;
        }
        protected IEnumerator Over(float seconds = 12f) { yield return null; yield return Until(() => Idle, seconds); p.autoMove = Vector2.zero; }
        /// The hero hits it from where it stands, a blow every so often.
        protected IEnumerator Beat(float seconds, int damage, Func<bool> stop = null)
        {
            float next = 0f;
            for (float t = 0f; t < seconds && (stop == null || !stop()); t += Time.deltaTime)
            {
                if (t >= next) { next += .34f; p.autoFirePress = true; Blow(damage); }
                yield return null;
            }
        }

        void OnDestroy() { if (level) level.DoorsHeld = false; }

        bool paused, god, keys; int maxHp;
        void Take()
        {
            paused = Enemy.AiPaused; god = Dev.God; keys = p.keyboardEnabled; maxHp = p.maxHp;
            Dev.SetGod(false); p.keyboardEnabled = false; p.maxHp = 1000000; p.Heal(); Alone();
        }
        void Give()
        {
            level.ClearEnemies(); p.autoMove = Vector2.zero;
            p.maxHp = maxHp; p.Heal(); p.keyboardEnabled = keys; Enemy.AiPaused = paused; Dev.SetGod(god);
        }

        IEnumerator RunChecks()
        {
            Take();
            yield return Checks();
            Give();
            Debug.Log($"[Boss] STATUS {(failed == 0 ? "OK" : "FAILED")} {passed} passed, {failed} failed ({Prefix})");
            Destroy(gameObject);
        }

        protected void Say(string name) { Alone(); Debug.Log($"[Boss] film {Time.time - start:0.00} s {name}"); }

        IEnumerator KeepAlone() { while (true) { Alone(); foreach (var b in level.Bystanders) if (b) b.SetActive(false); yield return null; } }
        IEnumerator RunMoves(string dir)
        {
            Take();
            yield return Fresh(-5f, Mid);
            level.SnapCamera();
            yield return Wait(.6f);
            var film = WindupFilm.Begin(dir, 1920, 1080);
            if (!film) { Give(); Destroy(gameObject); yield break; }
            start = Time.time; var alone = StartCoroutine(KeepAlone());
            yield return Moves();
            StopCoroutine(alone);
            film.End();
            Give();
            Debug.Log("[Boss] film over");
            Destroy(gameObject);
        }

        IEnumerator Fight(string dir)
        {
            level.ClearEnemies();
            yield return Wait(.5f);
            p.Teleport(Centre - 4f, Mid, 1f); p.Heal(); Alone();
            level.SnapCamera();
            var film = WindupFilm.Begin(dir);
            if (!film) { Destroy(gameObject); yield break; }
            Enemy.AiPaused = false;
            boss = level.SpawnCampaignEnemy(Campaign.AllEnemies().First(d => d.prefix == Prefix), Centre + 4f, Mid);
            bool had = p.keyboardEnabled; p.keyboardEnabled = false;
            var bot = new CampaignBot(p);
            int healed = 0, hits = p.HitsTaken; float from = Time.time; string last = "";
            while (boss && (boss.Alive || boss.Vanished) && Time.time - from < 240f)
            {
                bot.Tick();
                Play(bot);
                p.Body.x = Mathf.Clamp(p.Body.x, LevelDirector.PlayerMinX + 1f, LevelDirector.PlayerMaxX - 1f);
                if (Time.frameCount % 60 == 0) Alone();
                if (p.Hp < p.maxHp * .3f) { p.Heal(); healed++; }
                string now = boss.State == EnemyState.Windup ? boss.LastBossMove : boss.State == EnemyState.Down ? "DOWN" : last;
                if (now != last) { Debug.Log($"[Boss] {Time.time - from:0.0} s {now}, {100f * boss.hp / boss.maxHp:0}% left, hits {p.HitsTaken - hits} {Now}"); last = now; }
                yield return null;
            }
            bot.Release();
            yield return Wait(2f);
            film.End();
            p.keyboardEnabled = had;
            Debug.Log($"[Boss] film over: {Time.time - from:0} s, {(boss && (boss.Alive || boss.Vanished) ? $"{100f * boss.hp / boss.maxHp:0}% left" : "beaten")}, hero hit {p.HitsTaken - hits} times, healed {healed}");
            Destroy(gameObject);
        }
    }
}
#endif
