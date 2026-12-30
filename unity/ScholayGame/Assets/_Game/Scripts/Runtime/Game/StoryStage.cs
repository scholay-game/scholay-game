using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Plays the story (StoryScript) in the room itself: a StoryTheatre acts a scene out, and what is said stands on a card
    /// with the speaker's face up close. Steps queue up: a beat of rows goes on by itself when it is done, a line and an
    /// achievement wait for J / Enter / Space / A or a tap, an action (a fade, a room change) runs and holds for a moment.
    /// Holding the same key for a second skips the rest of the scene. While anything is queued the players' input is off,
    /// the enemies stand still, and the real people of the room are not drawn.
    /// In co-op the host turns the rows and every seat confirms a line (LanWorld.StoryTick); each guest acts the same rows
    /// from its own copy of the script (ShowRemote), so only the row's key travels.
    public sealed partial class StoryStage : MonoBehaviour
    {
        public static float AutoAdvanceSeconds;   // > 0: lines turn themselves (automated playtests)
        /// Every row key and action shown since the last reset, in order (playtests read it).
        internal static readonly List<string> Log = new();

        static StoryStage here;
        /// A scene is on, the host's own or its copy here (Haptics keeps still).
        internal static bool Telling => here && (here.Showing || here.remoteKey != null);
        void OnEnable() => here = this;

        public bool Showing => steps.Count > 0;
        /// Steps finished, rows and actions alike (LAN numbers what it waits on with this).
        public int Shown { get; private set; }
        /// "1-1#14": that row's beat; "@stamp": an achievement; "" an action.
        internal string CurrentKey => Showing ? steps.Peek().Key : "";
        /// A guest: the host's row that is on screen here.
        internal string RemoteKey => remoteKey ?? "";
        internal string CurrentScene => Showing ? steps.Peek().scene?.id ?? steps.Peek().achievement ?? "" : "";
        /// The line on the card, null while none is.
        internal string Line => Showing && lineCard.activeSelf ? words.text : null;
        /// The step on screen waits for the players.
        internal bool Reading => Showing && steps.Peek().started && steps.Peek().Waits;
        /// Seconds a reader needs for what is on screen (films).
        internal float ReadingTime => prizeCard.activeSelf ? 3.5f : Mathf.Clamp(1f + words.text.Length * .085f, 1.6f, 4.4f);
        internal float FadeAlpha => fade ? fade.color.a : 0f;
        internal StoryTheatre Theatre { get; private set; }

        sealed class Step
        {
            internal StoryScene scene; internal int row;
            internal string achievement, label;
            internal Action run; internal float hold;
            internal bool started, waits;
            internal bool Waits => achievement != null || waits;
            internal string Key => achievement != null ? "@" + achievement : scene != null ? scene.id + "#" + row : "";
        }
        readonly Queue<Step> steps = new();

        LevelDirector level;
        PlayerController player;
        float shownFor, fadeFrom, fadeTo, fadeTime, fadeLength, heldFor;
        bool locked, aiWasPaused, heldLong;
        string remoteKey;

        internal static StoryStage Build(LevelDirector level, Transform rig, PlayerController player)
        {
            var go = new GameObject("剧情幕", typeof(RectTransform));
            go.transform.SetParent(rig, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            canvas.sortingOrder = 5010;   // over the HUD
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(1920, 1080);
            rt.localScale = Vector3.one / GameConst.PPU;
            go.AddComponent<HudFit>();
            var stage = go.AddComponent<StoryStage>();
            stage.level = level; stage.player = player;
            level.PracticeHeroChanged += stage.SetPlayer;
            stage.Draw();
            return stage;
        }

        void SetPlayer(PlayerController next) => player = next;

        void OnDestroy()
        {
            if (level) level.PracticeHeroChanged -= SetPlayer;
            if (locked) Enemy.AiPaused = aiWasPaused;
        }

        // ------------------------------------------------------------------ queue

        /// Queue a scene's rows up to `until` (-1: all of them), its achievement, and the end of its staging.
        internal void Play(StoryScene scene, int until = -1, Action<StoryTheatre> atEnd = null)
        {
            if (until < 0) until = scene.rows.Length;
            foreach (int row in scene.Beats)
            {
                if (row >= until) break;
                bool reads = false;
                for (int i = row; i < scene.BeatEnd(row); i++) reads |= scene.rows[i].Read;
                steps.Enqueue(new Step { scene = scene, row = row, waits = reads });
            }
            if (!string.IsNullOrEmpty(scene.achievement)) steps.Enqueue(new Step { achievement = scene.achievement });
            Then(() => { var t = Theatre; atEnd?.Invoke(t); Strike(); }, 0f, "end " + scene.id);
        }

        internal void PlayAchievement(string id) { steps.Enqueue(new Step { achievement = id }); Kick(); }

        /// Queue an action: it runs when the story reaches it, then holds the screen for `hold` seconds.
        public void Then(Action run, float hold = 0f, string label = null)
        {
            steps.Enqueue(new Step { run = run, hold = hold, label = label });
            Kick();
        }

        void Kick()
        {
            if (steps.Count == 0) return;
            if (!locked)
            {
                locked = true;
                aiWasPaused = Enemy.AiPaused;
                Enemy.AiPaused = true;
                if (player && !LanSession.Active) player.keyboardEnabled = false;
            }
            if (!steps.Peek().started) Begin(steps.Peek());
        }

        void Begin(Step step, bool instant = false)
        {
            step.started = true;
            shownFor = 0;
            if (step.scene != null) { if (!instant) Log.Add(step.Key); Act(step.scene, step.row, instant); return; }
            if (step.achievement != null) { Log.Add(step.Key); ShowAchievement(step.achievement); return; }
            HideCards();
            if (!string.IsNullOrEmpty(step.label)) Log.Add("!" + step.label);
            step.run?.Invoke();
        }

        void Act(StoryScene scene, int row, bool instant)
        {
            if (Theatre && Theatre.Scene != scene) Strike();
            if (!Theatre)
            {
                Theatre = StoryTheatre.Raise(level, this, scene);
                heldLong = Holding;   // a thumb still on the stick, or J from the fight, is no wish to skip: it lets go first
                Curtain(true);
                if (FadeAlpha > 0f) FadeTo(0f, .8f);
                StoryCollection.SeeScene(scene.id);
            }
            Theatre.Run(row, instant);
            HideCards();
            if (instant) return;
            for (int i = row; i < scene.BeatEnd(row); i++) if (scene.rows[i].Read) { Say(scene.rows[i]); break; }
        }

        /// The scene is over on this machine: its people go, the room's own come back.
        void Strike()
        {
            HideCards();
            if (Theatre)
            {
                if (Theatre.RoomShown != null && Theatre.RoomShown != level.CurrentRoom && !level.Completed) level.ShowStoryRoom(level.CurrentRoom);
                Theatre.gameObject.SetActive(false);
                Destroy(Theatre.gameObject);
            }
            Theatre = null;
            Curtain(false);
        }

        /// Confirm what is on screen (beats and actions go on by themselves).
        internal void Advance()
        {
            if (Reading) Finish();
        }

        /// Dev and tests: finish the step on screen whatever it is (an action not yet run runs now).
        internal void Skip()
        {
            if (steps.Count == 0) return;
            var step = steps.Peek();
            if (!step.started) Begin(step, instant: true);
            Finish(instant: true);
        }

        /// The rest of the scene at once: everybody where it leaves them. Its achievement still shows.
        internal void SkipScene()
        {
            if (!Showing || steps.Peek().scene == null) return;
            var scene = steps.Peek().scene;
            Log.Add("!skip " + scene.id);
            if (FadeAlpha > 0f) FadeTo(0f, .3f);
            while (Showing && steps.Peek().scene == scene)
            {
                var step = steps.Peek();
                if (!step.started) Begin(step, instant: true);
                steps.Dequeue(); Shown++;
            }
            Next();
        }
        internal bool Skippable => Showing && steps.Peek().scene != null;

        void Finish(bool instant = false)
        {
            steps.Dequeue();
            Shown++;
            Next(instant);
        }

        void Next(bool instant = false)
        {
            if (steps.Count > 0) { Begin(steps.Peek(), instant && steps.Peek().scene != null && !steps.Peek().Waits); return; }
            HideCards();
            if (!locked) return;
            locked = false;
            Enemy.AiPaused = aiWasPaused;
            if (player && !LanSession.Active) player.keyboardEnabled = true;
        }

        void Update()
        {
            TickFade();
            TickDrawing();
            if (LanMenu.SoloPaused) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);   // the first frame after a scene load can take a second
            bool guest = LanSession.Active && !LanSession.IsHost;
            if (guest ? Theatre && !string.IsNullOrEmpty(remoteKey) && remoteKey[0] != '@' : Skippable) TickSkip(dt); else ShowHold(heldFor = 0f);
            if (guest || steps.Count == 0) return;
            var step = steps.Peek();
            if (!step.started) Begin(step);
            shownFor += LoadingScreen.Dark ? 0f : dt;
            if (step.Waits)
            {
                if (LanSession.Active) return;   // co-op: LanWorld.StoryTick turns it once every seat confirmed
                if (shownFor < .3f) return;      // not with the key press that opened the room
                if (Pressed || AutoAdvanceSeconds > 0 && shownFor >= AutoAdvanceSeconds) { GameAudio.Play(GameAudio.Cue.UiPage); Advance(); }
            }
            else if (step.scene != null)
            {
                if (AutoAdvanceSeconds > 0 && shownFor >= AutoAdvanceSeconds) Finish(instant: true);
                else if (!Theatre || !Theatre.Busy) Finish();
            }
            else if ((step.hold -= dt) <= 0) Finish();
        }

        static bool Pressed
        {
            get
            {
                var kb = Keyboard.current; var gp = Gamepad.current;
                return TouchPad.Down(GameKey.Fire) || kb != null && (KeyBinds.Down(GameKey.Fire, pad: false) || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
                    || gp != null && gp.buttonSouth.wasPressedThisFrame;
            }
        }

        static bool Holding
        {
            get
            {
                if (LanMenu.BlocksInput) return false;
                var kb = Keyboard.current; var gp = Gamepad.current; var touch = Touchscreen.current;
                return kb != null && (KeyBinds.Held(GameKey.Fire, pad: false) || kb.enterKey.isPressed || kb.spaceKey.isPressed)
                    || gp != null && gp.buttonSouth.isPressed || PadInHand.Touch && touch != null && touch.primaryTouch.press.isPressed;
            }
        }

        // ------------------------------------------------------------------ skipping

        const float HoldToSkip = 1.3f, HoldShows = .35f;

        /// The confirm key (or a finger) held down: a ring fills, then the scene is skipped. Co-op: this seat says so, and
        /// it is skipped once everyone online has (LanWorld.StoryTick); until then its lines count as read here.
        void TickSkip(float dt)
        {
            if (!Holding || heldLong) { if (!Holding) heldLong = false; heldFor = 0f; ShowHold(0f); return; }
            heldFor += dt;
            ShowHold(Mathf.Clamp01((heldFor - HoldShows) / (HoldToSkip - HoldShows)));
            if (heldFor < HoldToSkip) return;
            heldLong = true;
            if (LanSession.Active) LanWorld.SkipStory(); else SkipScene();
        }

        // ------------------------------------------------------------------ fade

        /// Darken (1) or clear (0) the whole screen over `seconds`. A guest's follows the host's (SetFade).
        internal void FadeTo(float alpha, float seconds)
        {
            if (LanSession.Active && !LanSession.IsHost) return;
            fadeFrom = FadeAlpha; fadeTo = alpha; fadeTime = 0; fadeLength = Mathf.Max(.01f, seconds);
        }

        /// LAN guests follow the host's fade.
        internal void SetFade(float alpha)
        {
            fadeLength = 0;
            if (fade) fade.color = new Color(0, 0, 0, alpha);
        }

        void TickFade()
        {
            if (fadeLength <= 0 || !fade || LoadingScreen.Dark) return;
            fadeTime += Mathf.Min(Time.unscaledDeltaTime, .1f);
            float t = Mathf.Clamp01(fadeTime / fadeLength);
            fade.color = new Color(0, 0, 0, Mathf.Lerp(fadeFrom, fadeTo, t * t * (3f - 2f * t)));
            if (t >= 1f) fadeLength = 0;
        }

        // ------------------------------------------------------------------ LAN guests

        /// Act the host's row (null: the story is over; "": an action of the host's) and say who the table still waits for.
        internal void ShowRemote(string key, string waitingFor)
        {
            if (key != remoteKey)
            {
                remoteKey = key;
                if (key == null) Strike();
                else if (key.Length == 0) HideCards();
                else if (key[0] == '@') ShowAchievement(key.Substring(1));
                else
                {
                    int cut = key.IndexOf('#');
                    var scene = cut > 0 && StoryScript.Main ? StoryScript.Main.Scene(key.Substring(0, cut)) : null;
                    if (scene != null && int.TryParse(key.Substring(cut + 1), out int row))
                    {   // the rows this machine did not see: their outcome, then the one on screen
                        int from = Theatre && Theatre.Scene == scene ? remoteRow + 1 : 0;
                        foreach (int b in scene.Beats) if (b >= from && b < row) Act(scene, b, true);
                        remoteRow = row;
                        Act(scene, row, false);
                    }
                }
            }
            SetWaiting(waitingFor);
        }
        int remoteRow;

        // ------------------------------------------------------------------ the room's own people

        readonly List<Renderer> unseen = new();
        bool curtain;

        void Curtain(bool on)
        {
            curtain = on;
            if (level.Hud) level.Hud.GetComponent<Canvas>().enabled = !on;
            if (on) { HideRoom(); return; }
            foreach (var r in unseen) if (r) r.forceRenderingOff = false;
            unseen.Clear();
        }

        void LateUpdate() { if (curtain) HideRoom(); }

        /// Heroes, bystanders, enemies, summons: not drawn while their doubles act. Things of the room stay.
        void HideRoom()
        {
            if (!Theatre) return;
            foreach (Transform t in level.ActorsRoot) if (t != Theatre.transform && t != Theatre.Set) Hide(t);
            if (level.Loot is { } loot && loot) Hide(loot);   // the crates come back with the heroes
            if (LanSession.Active && !LanSession.IsHost && LanWorld.Current) foreach (Transform t in LanWorld.Current.transform) if (t != level.transform && t.name.StartsWith("LAN ")) Hide(t);
            foreach (var mark in LanVisual.Active) if (mark && !mark.transform.IsChildOf(Theatre.transform)) Hide(mark.transform);
        }

        void Hide(Transform t)
        {
            foreach (var r in t.GetComponentsInChildren<Renderer>())
                if (!r.forceRenderingOff) { r.forceRenderingOff = true; unseen.Add(r); }
        }
    }
}
