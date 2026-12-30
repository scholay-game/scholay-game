#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    public partial class BossAutopilot
    {
        // BossPlaytest.Run -attackIndicators. Probe the painted pixels, then observe real HP and input states.
        static bool Painted(SpriteRenderer sr, float x, float depth)
        {
            if (!sr || !sr.enabled || !sr.gameObject.activeInHierarchy) return false;
            var sp = sr.sprite;
            var point = sr.transform.InverseTransformPoint(new Vector3(x, DepthBody.ScreenY(depth), 0));
            int u = Mathf.FloorToInt(point.x * sp.pixelsPerUnit + sp.pivot.x);
            int v = Mathf.FloorToInt(point.y * sp.pixelsPerUnit + sp.pivot.y);
            return u >= 0 && v >= 0 && u < sp.rect.width && v < sp.rect.height &&
                sp.texture.GetPixel((int)sp.rect.x + u, (int)sp.rect.y + v).a * sr.color.a > .1f;
        }

        static Hazard[] Areas(Enemy e) => Hazard.All.Where(h => h && h.Owner == e).ToArray();
        static int VisibleAreas(Enemy e) => Areas(e).Count(h => h.GetComponent<SpriteRenderer>().enabled);
        static BossMove Move(Enemy e, BossMoveKind kind) => Array.Find(e.bossDef.moves, m => m.kind == kind);

        IEnumerator IndicatorChecks(LevelDirector d, PlayerController p)
        {
            Enemy.AiPaused = true;
            float scale = Time.timeScale, capture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            var background = InputSystem.settings.backgroundBehavior;
            var routing = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var eel = d.SpawnBoss(12f, 3f, "eelbattery");
            // Start on the near lane. The enraged second wave then always lights the middle and back
            // bands together. Put the feet halfway across their seam for the visual comparison.
            yield return new WaitForSeconds(2.2f);
            p.Teleport(8f, 1f, 1f); eel.hp = eel.maxHp / 3;
            eel.BeginBossMove(BossCatalog.TwoLanes);
            p.Teleport(8f, 4f, 1f); d.SnapCamera();
            yield return new WaitForSeconds(1.9f);
            Capture("eel-band-warning");
            yield return new WaitForSeconds(.47f);
            Capture("eel-band-contact");
            yield return new WaitForSeconds(.4f);
            foreach (float seam in new[] { 2f, 4f })
            {
                eel.Teleport(12f, 3f); eel.hp = eel.maxHp / 3;
                p.Teleport(8f, seam, 1f); d.SnapCamera();
                int before = p.HitsTaken, fires = Hazard.Fired;
                eel.BeginBossMove(BossCatalog.TwoLanes);
                var bands = Areas(eel);
                Check(bands.Length == 4 && VisibleAreas(eel) == 2, $"eel D={seam}: only the first two bands appear");
                bool open = true;
                foreach (var h in bands.Where(h => h.Pending))
                {
                    var r = h.GetComponent<SpriteRenderer>();
                    foreach (float x in new[] { eel.minX + .1f, 8f, eel.maxX - .1f })
                        open &= !Painted(r, x, seam - .2f) && !Painted(r, x, seam + .2f) && Painted(r, x, h.Depth);
                }
                Check(open, $"eel D={seam}: open gap across the arena and painted band centers");
                float start = Time.time;
                yield return Until(() => Hazard.Fired > fires, 6f);
                Check(Hazard.Fired == fires + 2 && Time.time - start >= .99f && VisibleAreas(eel) == 2,
                    $"eel D={seam}: first pair fires after a full second with the next pair hidden");
                yield return Until(() => Areas(eel).Any(h => h.Pending), 5f);
                float secondCue = Time.time;
                Check(VisibleAreas(eel) == 2 && Areas(eel).All(h => h.Pending), $"eel D={seam}: second pair appears after the first clears");
                if (seam == 2f) Capture("eel-second-warning");
                yield return Until(() => Hazard.Fired >= fires + 4, 5f);
                Check(Time.time - secondCue >= .965f, $"eel D={seam}: second discharge has its own full windup");
                yield return new WaitForSeconds(.4f);
                Check(Areas(eel).Length == 0 && p.HitsTaken == before, $"eel D={seam}: stationary feet clear both live waves");
            }

            foreach (bool pad in new[] { false, true })
                foreach (bool roll in new[] { false, true }) yield return DodgeWave(p, eel, pad, roll);

            yield return new WaitForSeconds(1.4f);
            p.Teleport(8f, 1f, 1f);
            int hits = p.HitsTaken;
            var line = Hazard.Line(eel, 8f, 3f, 12f, .7f, .3f, 10, false, Color.red, .5f);
            yield return Until(() => line && !line.Pending, 4f);
            p.Teleport(8f, 3f, 1f);
            yield return new WaitForSeconds(.6f);
            Check(p.HitsTaken == hits + 1, "walking into a live band after release takes exactly one hit");

            yield return new WaitForSeconds(1.4f);
            p.Teleport(8f, 3f, 1f); hits = p.HitsTaken;
            Hazard.Line(eel, 8f, 3f, 12f, .7f, .65f, 10, false, Color.red);
            p.autoMove = Vector2.right; p.autoDodgePress = true;
            yield return new WaitForSeconds(.8f); p.autoMove = Vector2.zero;
            Check(p.HitsTaken == hits + 1, "early roll ending before impact still takes damage inside the band");

            yield return new WaitForSeconds(1.4f);
            p.Teleport(8f, 3f, 1f); hits = p.HitsTaken;
            Hazard.Line(eel, 8f, 3f, 12f, .7f, .18f, 10, false, Color.red);
            p.autoJumpPress = true;
            yield return new WaitForSeconds(.7f);
            Check(p.HitsTaken == hits, "jump clears a ground discharge at sufficient height");

            foreach (bool inside in new[] { false, true })
            {
                float u = inside ? .55f : .85f;
                p.Teleport(8f + 2f * u, 3f + u, 1f); hits = p.HitsTaken;
                var circle = Hazard.Circle(eel, 8f, 3f, 2f, 1f, .3f, 10, false, Color.red);
                Check(Painted(circle.GetComponent<SpriteRenderer>(), p.X, p.Depth) == inside, $"circle diagonal {u}: visible pixels agree with position");
                yield return new WaitForSeconds(.45f);
                Check(p.HitsTaken - hits == (inside ? 1 : 0), $"circle diagonal {u}: actual damage matches painted area");
            }
            foreach (bool inside in new[] { false, true })
            {
                yield return new WaitForSeconds(1.4f);
                eel.Teleport(12f, 3f); eel.hp = eel.maxHp;
                var slam = Move(eel, BossMoveKind.Slam);
                float offset = inside ? .5f : .83f;
                p.Teleport(eel.X - slam.radius * eel.visualScale * offset, 3f + slam.depthHalf * offset, 1f);
                hits = p.HitsTaken;
                eel.BeginBossMove(slam);
                yield return new WaitForSeconds(.65f);
                if (!inside) Capture("slam-warning");
                yield return new WaitForSeconds(.47f);
                Check(p.HitsTaken - hits == (inside ? 1 : 0), $"slam diagonal {offset}: damage agrees with the visible ellipse");
            }
            eel.Teleport(12f, 3f); eel.BeginBossMove(BossCatalog.TwoLanes);
            int fired = Hazard.Fired;
            eel.BreakBossPoise(1f);   // blows alone no longer do it (12-21); a short circuit or a knight off his horse does
            yield return new WaitForSeconds(1.4f);
            Check(Areas(eel).Length == 0 && Hazard.Fired == fired && !eel.Telegraphing, "breaking poise cancels queued and visible waves");
            d.ClearEnemies(); yield return null;
            var bull = d.SpawnBoss(12f, 3f, null);   // the plain charge; the bosses with kits have theirs in their own checks
            foreach (float facing in new[] { -1f, 1f })
            {
                foreach (bool inside in new[] { false, true })
                {
                    yield return new WaitForSeconds(1.4f);
                    float wall = facing > 0f ? bull.maxX : bull.minX;
                    bull.Teleport(wall - facing * 2.3f, 3f);
                    bull.TakeHit(new HitInfo { damage = 1, dirX = -facing, type = HitType.Light, point = bull.Center });
                    p.Teleport(wall - facing * .2f, inside ? 3.45f : 3.65f, -facing);
                    hits = p.HitsTaken; bull.BeginBossMove(Move(bull, BossMoveKind.Charge)); d.SnapCamera();
                    bool paint = Painted(bull.Telegraph, p.X, p.Depth);
                    yield return new WaitForSeconds(.6f);
                    if (facing == 1f && !inside) Capture("charge-warning");
                    yield return new WaitForSeconds(.55f);
                    Check(paint == inside && p.HitsTaken - hits == (inside ? 1 : 0) && Mathf.Abs(bull.X - wall) < .02f,
                        $"charge at wall facing {facing}, inside={inside}: painted edge, collision and stopping point agree");
                }
            }
            d.ClearEnemies(); yield return null;

            Time.timeScale = 2f;
            foreach (var def in BossCatalog.Defs.Concat(new[] { BossCatalog.Legacy }))
                yield return BossIndicators(d, p, def);
            foreach (var def in Campaign.AllEnemies().Where(e => e.tier != EnemyTier.Boss))
                yield return MeleeIndicator(d, p, def);
            yield return MeleeIndicator(d, p, null);
            Time.timeScale = scale; Time.captureDeltaTime = capture; Enemy.AiPaused = false;
            InputSystem.settings.editorInputBehaviorInPlayMode = routing;
            InputSystem.settings.backgroundBehavior = background;
        }

        IEnumerator DodgeWave(PlayerController p, Enemy eel, bool pad, bool roll)
        {
            yield return new WaitForSeconds(1.3f);
            p.Teleport(8f, 3f, 1f); p.keyboardEnabled = true;
            var keyboard = pad ? null : InputSystem.AddDevice<Keyboard>();
            var gamepad = pad ? InputSystem.AddDevice<Gamepad>() : null;
            if (pad) gamepad.MakeCurrent(); else keyboard.MakeCurrent();
            yield return null;
            int hits = p.HitsTaken;
            Hazard.Line(eel, 8f, 3f, 12f, .7f, .15f, 10, false, Color.red, .5f);
            if (pad)
            {
                var state = new GamepadState { leftStick = roll ? Vector2.right : Vector2.zero };
                InputSystem.QueueStateEvent(gamepad, state.WithButton(GamepadButton.East));
            }
            else InputSystem.QueueStateEvent(keyboard, roll ? new KeyboardState(Key.D, Key.L) : new KeyboardState(Key.L));
            yield return null;
            var stateAtPress = p.State;
            bool dodged = p.Invulnerable && stateAtPress == (roll ? PlayerState.Dodge : PlayerState.Air);
            if (pad) InputSystem.QueueStateEvent(gamepad, new GamepadState());
            else InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return new WaitForSeconds(.82f);
            Check(dodged && p.HitsTaken == hits, $"{(pad ? "gamepad East" : "keyboard L")} {(roll ? "directional roll" : "neutral back hop")}: state={stateAtPress}, hits={p.HitsTaken - hits} through the full wave");
            if (pad) InputSystem.RemoveDevice(gamepad); else InputSystem.RemoveDevice(keyboard);
            p.keyboardEnabled = false;
        }

        IEnumerator BossIndicators(LevelDirector d, PlayerController p, BossDef def)
        {
            var boss = d.SpawnBoss(12f, 3f, def == BossCatalog.Legacy ? null : def.prefix);
            string name = def == BossCatalog.Legacy ? "legacy" : def.prefix;
            foreach (var m in def.moves)
            {
                if (def.prefix is "prince" or "cursepupa" or "bugpupa") break;   // moves of their own: PrinceCheck, PupaCheck, BugCheck
                if (m.kind == BossMoveKind.Own) continue;   // each kit has a check of its own (*Check.cs)
                foreach (bool rage in new[] { false, true })
                {
                    if (m.enragedOnly && !rage) continue;
                    boss.Teleport(12f, 3f); boss.hp = rage ? boss.maxHp / 3 : boss.maxHp;
                    p.Teleport(7f, 3f, 1f);
                    int flashes = boss.WindupFlashes;
                    boss.BeginBossMove(m);
                    // 起手 (12-19): Bite and Charge are undrawn, with a sound and a flash of their own; the rest stay drawn
                    bool bodyMove = m.kind == BossMoveKind.Bite || m.kind == BossMoveKind.Charge;
                    bool drawn = !boss.Telegraph || !boss.Telegraph.enabled || boss.Telegraph.forceRenderingOff == bodyMove;
                    var cue = boss.WindupCue;
                    bool sounded = !bodyMove || cue == (m.kind == BossMoveKind.Bite ? GameAudio.Cue.WindupHeavy : GameAudio.Cue.WindupCharge);
                    bool placed;
                    switch (m.kind)
                    {
                        case BossMoveKind.Barrage: placed = VisibleAreas(boss) == 1 && Painted(Areas(boss)[0].GetComponent<SpriteRenderer>(), p.X, p.Depth); break;
                        case BossMoveKind.Beam: placed = VisibleAreas(boss) == 1 && Painted(Areas(boss)[0].GetComponent<SpriteRenderer>(), boss.X + boss.Facing, boss.Depth); break;
                        case BossMoveKind.Lanes: placed = VisibleAreas(boss) == m.count; break;
                        case BossMoveKind.Summon: placed = !boss.Telegraphing; break;
                        case BossMoveKind.Bite:
                        case BossMoveKind.Charge:
                            placed = Painted(boss.Telegraph, boss.X + boss.Facing * .5f, boss.Depth) && !Painted(boss.Telegraph, boss.X - boss.Facing, boss.Depth);
                            break;
                        default:
                            float x = m.kind == BossMoveKind.Leap ? p.X : boss.X, dep = m.kind == BossMoveKind.Leap ? p.Depth : boss.Depth;
                            placed = Painted(boss.Telegraph, x, dep) && !Painted(boss.Telegraph, x + .85f * m.radius * boss.visualScale, dep + .85f * m.depthHalf);
                            break;
                    }
                    bool timed = true;
                    if (m.kind == BossMoveKind.Charge || m.kind == BossMoveKind.Leap || m.kind == BossMoveKind.Spin)
                    {
                        float locked = boss.Facing;
                        if (m.kind == BossMoveKind.Charge)
                            boss.TakeHit(new HitInfo { damage = 1, type = HitType.Light, dirX = locked, point = boss.Center });
                        yield return Until(() => boss.State == EnemyState.Strike, 5f);
                        yield return new WaitForSeconds(.15f);
                        if (m.kind == BossMoveKind.Leap) timed = boss.Height > 0f && Painted(boss.Telegraph, 7f, 3f);
                        if (m.kind == BossMoveKind.Spin) timed = Painted(boss.Telegraph, boss.X, boss.Depth);
                        if (m.kind == BossMoveKind.Charge) timed = boss.Facing == locked && Painted(boss.Telegraph, boss.X + locked, boss.Depth);
                    }
                    if (bodyMove && m.kind != BossMoveKind.Charge) yield return Until(() => boss.State != EnemyState.Windup, 5f);
                    bool flashed = !bodyMove || (boss.WindupFlashes == flashes + 1 && boss.WindupFlashRed == (m.kind == BossMoveKind.Charge));
                    Check(placed && timed && drawn && sounded && flashed,
                        $"{name} / {m.name} / {(rage ? "enraged" : "normal")}: correct footprint and attack phase" +
                        (bodyMove ? $", undrawn ({drawn}), sound {cue}, flashes {boss.WindupFlashes - flashes} {(boss.WindupFlashRed ? "red" : "white")}" : $", drawn ({drawn})"));
                }
            }
            d.ClearEnemies(); yield return null;
        }

        /// 主创 12-20: being struck does not turn anyone white, and an elite struck all through its wind-up still flashes.
        IEnumerator StruckColours(LevelDirector d, PlayerController p)
        {
            static HitInfo Blow(Enemy e, bool crit) => new() { damage = 1, type = HitType.Light, dirX = 1f, point = e.Center, big = crit, critical = crit };
            // the bright flash of a plain blow of the fist: how wide, and drawn in front of what
            static (float width, int order) Spark()
            {
                float width = 0f; int order = 0;
                foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                    if (sr.enabled && sr.sprite && sr.sprite.name.Contains("punch-flash") && sr.bounds.size.x > width) { width = sr.bounds.size.x; order = sr.sortingOrder; }
                return (width, order);
            }
            float gruntSpark = 0f;
            Enemy.AiPaused = true;
            foreach (bool asBoss in new[] { false, true })
            {
                d.ClearEnemies(); yield return null;
                var e = asBoss ? d.SpawnBoss(10f, 3f, "prince") : d.SpawnMinion(10f, 3f);
                e.maxHp = e.hp = 100000;
                yield return new WaitForSeconds(.5f);
                var view = e.GetComponent<LayeredCharacterView>();
                float most = 0f; int before = e.hp;
                for (int n = 0; n < 12; n++)
                {
                    var blow = Blow(e, n % 4 == 1);
                    if (n % 4 == 2) blow.meleeStyle = MeleeStyle.Fist;
                    if (n % 4 == 3) blow.tick = true;
                    e.ApplyDamage(1, blow, null);
                    yield return null; most = Mathf.Max(most, view.flash);
                    yield return null; most = Mathf.Max(most, view.flash);
                }
                Check(most == 0f && before - e.hp == 12, $"a struck {(asBoss ? "boss" : "grunt")} keeps its own colours (flash {most:0.00}, {before - e.hp} of 12 blows)");
                yield return new WaitForSeconds(1f);
                var fist = Blow(e, false); fist.meleeStyle = MeleeStyle.Fist;
                e.ApplyDamage(1, fist, null);
                var (width, order) = Spark();
                if (!asBoss) gruntSpark = width;
                else Check(gruntSpark > 0f && width > gruntSpark * 1.6f && order > p.Body.SortingOrder + 100,
                    $"the sparks on a struck boss are bigger than on a grunt and in front of the hero (width {width:0.00} against {gruntSpark:0.00}, order {order}, hero {p.Body.SortingOrder})");
            }
            d.ClearEnemies(); yield return null;
            p.Teleport(9f, 3f, 1f);
            Enemy.AiPaused = false;
            var elite = d.SpawnCampaignEnemy(Campaign.AllEnemies().First(x => x.prefix == "twintether"), 10f, 3f);
            elite.maxHp = elite.hp = 100000;
            var look = elite.GetComponent<LayeredCharacterView>();
            yield return Until(() => elite.State == EnemyState.Windup, 5f);
            int white = 0, red = 0, struck = 0; float strongest = 0f;
            while (elite.State == EnemyState.Windup)
            {
                elite.ApplyDamage(1, Blow(elite, false), null); struck++;
                yield return null;
                strongest = Mathf.Max(strongest, look.flash);
                if (look.flash > 0f) { if (look.flashColor.g < .5f) red++; else white++; }
            }
            Check(elite.WindupFlashes == 1 && red > 0 && white == 0, $"an elite struck {struck} times through its wind-up still shows its red flash (frames red {red}, white {white})");
            Check(strongest > .2f && strongest <= .45f, $"the wind-up flash leaves the body to be seen (strongest {strongest:0.00})");
            // a boss is big and dark: less of the flash, or its pose is gone in it (12-24)
            d.ClearEnemies(); yield return null;
            Enemy.AiPaused = true;
            var big = d.SpawnBoss(11f, 3f, "mandrill"); big.maxHp = big.hp = 100000;
            yield return new WaitForSeconds(.3f);
            Enemy.AiPaused = false;
            big.BeginBossMove(System.Array.Find(big.bossDef.moves, m => m.id == "fists"));
            look = big.GetComponent<LayeredCharacterView>(); strongest = 0f;
            for (float t = 0f; t < 3f && big.State == EnemyState.Windup; t += Time.deltaTime) { yield return null; strongest = Mathf.Max(strongest, look.flash); }
            Check(big.WindupFlashes > 0 && strongest > .05f && strongest <= Enemy.BossFlashPeak + .001f, $"a boss's wind-up flash is weaker still (strongest {strongest:0.00})");
            d.ClearEnemies();   // the AI stays on: the boss fights come next
            yield return new WaitForSeconds(1.4f);
        }

        IEnumerator MeleeIndicator(LevelDirector d, PlayerController p, EnemyDef def)
        {
            Enemy.AiPaused = false;
            p.Teleport(9f, 3f, 1f);
            var mob = def == null ? d.SpawnMinion(10f, 3f) : d.SpawnCampaignEnemy(def, 10f, 3f);
            yield return Until(() => mob.State == EnemyState.Windup, 5f);
            bool windup = Painted(mob.Telegraph, p.X, p.Depth) && !Painted(mob.Telegraph, mob.X + 1f, mob.Depth) &&
                !Painted(mob.Telegraph, p.X, p.Depth + .46f);
            // 起手 (12-19): the area is there but not drawn; the wind-up sounds as it begins and flashes the body just before
            bool unseen = mob.Telegraph && mob.Telegraph.forceRenderingOff;
            var cue = mob.WindupCue;
            bool aiming = mob.Aiming;   // a shooter's first wind-up may be its shot (传讯机甲): the shot's sound
            var wantCue = aiming ? GameAudio.Cue.WindupShot : mob.isElite ? GameAudio.Cue.WindupHeavy : GameAudio.Cue.WindupMelee;
            int flashes = mob.WindupFlashes, hits = p.HitsTaken;
            yield return Until(() => mob.State == EnemyState.Recover, 5f);
            if (aiming) yield return Until(() => p.HitsTaken > hits, 1.5f);   // its shot is still on the way
            bool flashed = mob.WindupFlashes == flashes + 1 && mob.WindupFlashCameAt <= Enemy.WindupFlashLead + .02f &&
                           (aiming || mob.WindupFlashRed == mob.isElite);
            Check(windup && unseen && cue == wantCue && flashed && !mob.Telegraphing && p.HitsTaken == hits + 1,
                $"{(def == null ? "summoned grunt" : def.name)}: its area lies in front, undrawn ({unseen}); wind-up sound {cue} (want {wantCue}), " +
                $"a {(mob.WindupFlashRed ? "red" : "white")} flash {mob.WindupFlashCameAt:0.00} s before the strike ({mob.WindupFlashes - flashes}); " +
                $"warned in front {windup}, hits {p.HitsTaken - hits} (want 1), clears in recovery {!mob.Telegraphing}");
            d.ClearEnemies(); Enemy.AiPaused = true;
            yield return new WaitForSeconds(1.4f);
        }
    }
}
#endif
