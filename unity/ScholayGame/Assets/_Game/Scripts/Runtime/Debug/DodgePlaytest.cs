#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    // -dodgeProbe <output directory> runs against the keyboard, rendered body sprites and camera of a real Player.
    internal sealed class DodgePlaytest : MonoBehaviour
    {
        readonly List<float> rollStarts = new();
        readonly List<float> rollPositions = new();
        readonly WaitForEndOfFrame rendered = new();
        Keyboard keyboard;
        PlayerController player;
        string folder;
        int failures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-dodgeProbe");
            if (index < 0 || index + 1 >= args.Length || FindAnyObjectByType<DodgePlaytest>()) return;
            var runner = new GameObject("Keyboard dodge regression").AddComponent<DodgePlaytest>();
            DontDestroyOnLoad(runner.gameObject);
            runner.folder = Path.GetFullPath(args[index + 1]);
            Directory.CreateDirectory(runner.folder);
            Application.runInBackground = true;
        }

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 120;
            Time.captureFramerate = 120;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            yield return null;
            LanMenu.StartSolo(0);
            yield return null;
            var level = FindFirstObjectByType<LevelDirector>();
            player = level.Player;
            while (level.Story && level.Story.Showing) level.Story.Advance();
            for (int character = 0; character < CharacterDef.Roster.Count; character++)
            {
                if (player.CharIndex != character && !CharacterSelection.TryDeveloperSwitch(character, out var reason))
                { Record(false, "Cannot select " + character + ": " + reason); continue; }
                foreach (int facing in new[] { -1, 1 })
                {
                    yield return Exercise(facing, false);
                    yield return Exercise(facing, true);
                }
            }
            yield return VerticalRoll(Key.W, 1);
            yield return VerticalRoll(Key.S, -1);
            yield return VerifyChain();
            InputSystem.RemoveDevice(keyboard);
            Record(failures == 0, "Completed four characters in both directions");
            Application.Quit(failures == 0 ? 0 : 1);
        }

        IEnumerator Exercise(int facing, bool roll)
        {
            for (int i = 0; i < 90; i++) yield return rendered;
            if (roll)
            {
                player.SetAmmo(player.Def.ammo);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.J));
                yield return rendered;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                for (int i = 0; i < 180 && player.State != PlayerState.Free; i++) yield return rendered;
                if (!player.Armed) Record(false, player.Def.id + " roll fixture did not draw a weapon first");
            }
            string label = player.Def.id + (roll ? "-roll-" : "-hop-") + (facing > 0 ? "facing-right" : "facing-left");
            player.Teleport(0, 1.2f, facing);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return rendered;
            int direction = -facing;
            var actualKeys = roll ? new KeyboardState(direction < 0 ? Key.A : Key.D, Key.L) : new KeyboardState(Key.L);
            float start = player.X;
            int hops = player.BackHops;
            InputSystem.QueueStateEvent(keyboard, actualKeys);
            yield return rendered;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());

            var expectedState = roll ? PlayerState.Dodge : PlayerState.Air;
            var view = player.View;
            var body = view.transform.Find("Body").GetComponent<SpriteRenderer>();
            var near = view.transform.Find("NearWeapon/Sprite").GetComponent<SpriteRenderer>();
            var far = view.transform.Find("FarWeapon/Sprite").GetComponent<SpriteRenderer>();
            int frames = roll ? 10 : 8;
            int expectedFacing = roll ? direction : facing;
            var seen = new List<int>();
            var clips = new HashSet<string>();
            var sprites = new HashSet<Sprite>();
            int tile = Mathf.Clamp(Screen.height / 4, 80, 256);
            var strip = new Texture2D(tile * frames, tile, TextureFormat.RGB24, false);
            bool entered = false, matching = true;
            string clipId = player.Def.id + (roll ? "-roll" : "-dodge");
            for (int tick = 0; tick < 240; tick++)
            {
                if (player.State == expectedState)
                {
                    entered = true;
                    clips.Add(view.clip ? view.clip.id : "none");
                    matching &= Mathf.Sign(view.transform.lossyScale.x) == expectedFacing && player.Facing == expectedFacing;
                    if (roll) matching &= !view.showWeapon && !near.enabled && !far.enabled;
                    if (view.clip && view.clip.id == clipId)
                    {
                        int frame = view.frame;
                        matching &= view.clip.FrameCount == frames && body.enabled && body.sprite != null
                            && frame >= 0 && frame < view.clip.FrameCount && body.sprite == view.clip.body[frame];
                        if (frame >= 0 && frame < frames && (seen.Count == 0 || frame != seen[seen.Count - 1]))
                        {
                            seen.Add(frame);
                            sprites.Add(body.sprite);
                            var center = Camera.main.WorldToScreenPoint(body.bounds.center);
                            int x = Mathf.Clamp(Mathf.RoundToInt(center.x - tile * .5f), 0, Screen.width - tile);
                            int y = Mathf.Clamp(Mathf.RoundToInt(center.y - tile * .5f), 0, Screen.height - tile);
                            strip.ReadPixels(new Rect(x, y, tile, tile), tile * frame, 0, false);
                        }
                    }
                }
                else if (entered || tick > 3) break;
                yield return rendered;
            }
            float distance = player.X - start;
            float endFacing = player.Facing, landingX = player.X;
            bool landed = player.State == PlayerState.Free;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
            for (int i = 0; i < 4; i++) yield return rendered;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return rendered;
            bool canMove = player.X > landingX + .04f;
            bool passed = entered && landed && matching && canMove && distance * direction > .5f
                && player.BackHops == hops + (roll ? 0 : 1) && sprites.Count == frames
                && seen.SequenceEqual(Enumerable.Range(0, frames));
            strip.Apply(false);
            File.WriteAllBytes(Path.Combine(folder, label + ".png"), strip.EncodeToPNG());
            Destroy(strip);
            string keys = roll ? (direction < 0 ? "A+L" : "D+L") : "L";
            Record(passed, $"{label} {keys}: clips [{string.Join(",", clips)}], frames [{string.Join(",", seen)}], {sprites.Count} sprites, " +
                $"displacement {distance:0.00}, facing {endFacing:0}, back-hops {player.BackHops - hops}, immediate walk {canMove}");
        }

        IEnumerator VerticalRoll(Key key, int direction)
        {
            // Let a previous roll's recovery end before beginning a new independent roll.
            for (int i = 0; i < 90; i++) yield return rendered;
            player.Teleport(0, 1.4f, -1);
            float depth = player.Depth;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key, Key.L));
            yield return rendered;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            bool rolled = player.State == PlayerState.Dodge;
            for (int i = 0; player.State == PlayerState.Dodge && i < 180; i++) yield return rendered;
            bool keptFacing = player.Facing == -1 && Mathf.Sign(player.View.transform.lossyScale.x) == -1;
            bool moved = (player.Depth - depth) * direction > .2f && Mathf.Abs(player.X) < .01f;
            player.SetAmmo(player.Def.ammo);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.J));
            yield return rendered;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Record(rolled && moved && keptFacing && player.State == PlayerState.Attack,
                key + "+L moves in depth, keeps horizontal facing and accepts fire immediately on landing");
        }

        void OnAction(ActionEvent action)
        {
            if (action.actor != (ICombatant)player || action.kind != ActionKind.Dodge) return;
            rollStarts.Add(Time.time);
            rollPositions.Add(player.X);
        }

        IEnumerator VerifyChain()
        {
            for (int i = 0; i < 180 && player.State != PlayerState.Free; i++) yield return rendered;
            CombatEvents.Acted += OnAction;
            if (LanProgress.CanChainRoll(player)) Record(false, "Fresh character already has the chain unlock");
            yield return ChainCase("locked re-press", false, 1);
            var elite = new CampaignState { playthrough = 1, chapter = 1, step = 1 };
            int before = LanProgress.SkillPoints;
            LanProgress.AwardSoloRoom(player, elite);
            int earned = LanProgress.SkillPoints;
            bool bought = LanProgress.TryUnlockSkill("chain-roll", 1);
            Record(earned == before + 1 && bought && LanProgress.SkillPoints == before && LanProgress.CanChainRoll(player),
                "Spent one earned elite-room skill point on chain-roll");
            yield return ChainCase("unlocked held key", true, 1);
            yield return ChainCase("unlocked re-press and attempted third roll", false, 2);
            CombatEvents.Acted -= OnAction;
        }

        IEnumerator ChainCase(string label, bool hold, int expected)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            for (int i = 0; i < 90; i++) yield return rendered;
            player.Teleport(0, 1.2f, 1);
            rollStarts.Clear(); rollPositions.Clear();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D, Key.L));
            yield return rendered;
            if (!hold) InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            bool repeated = false, third = false, release = false, reversed = false, hidden = true;
            var frames = new[] { new List<int>(), new List<int>() };
            float duration = PlayerController.DodgeSeconds;
            for (int tick = 0; tick < 180; tick++)
            {
                if (!hold && rollStarts.Count > 0 && !repeated && Time.time - rollStarts[0] >= duration * .4f)
                {
                    repeated = release = true;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.A, Key.L));
                }
                else if (!hold && rollStarts.Count >= 2 && !third && Time.time - rollStarts[1] >= duration * .4f)
                {
                    third = release = true;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D, Key.L));
                }
                else if (release)
                {
                    release = false;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                }
                if (player.State == PlayerState.Dodge && rollStarts.Count > 0 && rollStarts.Count <= 2)
                {
                    var sample = frames[rollStarts.Count - 1];
                    if (player.View.clip && player.View.clip.id == player.Def.id + "-roll" &&
                        (sample.Count == 0 || sample[sample.Count - 1] != player.View.frame))
                        sample.Add(player.View.frame);
                    hidden &= !player.View.showWeapon;
                    if (rollPositions.Count == 2)
                        reversed |= player.X < rollPositions[1] - .4f && player.Facing == -1;
                }
                yield return rendered;
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return rendered;
            bool ordered = expected == 1 || (rollStarts.Count >= 2 && third && reversed &&
                rollPositions[1] > .5f && rollStarts[1] - rollStarts[0] >= duration - .017f);
            bool complete = frames.Take(expected).All(segment => segment.SequenceEqual(Enumerable.Range(0, 10)));
            Record(rollStarts.Count == expected && (hold || repeated) && ordered && hidden && complete && player.State == PlayerState.Free,
                $"{label}: {rollStarts.Count} roll starts, full sequences {complete}, reversed {reversed}, third press {third}");
        }

        void Record(bool ok, string result)
        {
            if (!ok) failures++;
            var line = (ok ? "PASS " : "FAIL ") + result;
            Debug.Log("[DodgeProbe] " + line);
            File.AppendAllText(Path.Combine(folder, "result.txt"), line + Environment.NewLine);
        }
    }
}
#endif
