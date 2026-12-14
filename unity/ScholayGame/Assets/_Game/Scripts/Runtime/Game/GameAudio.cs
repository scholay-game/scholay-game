using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    internal sealed class GameAudio : MonoBehaviour
    {
        internal enum Cue { Click, Shot, Heavy, Magic, Hit, Hurt, Pickup, Clear, Jump, Revive, BreechOpen,
            SwingHoof = 12, SwingHeavy, SwingBow, SwingStaff, GroundSlam, BackHop, EnemySwipe, FamiliarSwipe, ShellFirst, ShellSecond,
            RunLightLeft, RunLightRight, RunHeavyLeft, RunHeavyRight, ChargeReady, ChargeRelease, ChargeImpact,
            EelThrowA, EelThrowB, EelCannonA, EelCannonB, EelHitA, EelHitB, RhinoJab, RhinoEmber, RhinoRake,
            // From 38 on cues are only ever appended: host and guests send these numbers to each other.
            SkillShot = 38, SkillHeavy, SkillMagic,
            Land, ShieldAbsorb, ShieldBreak, Block, Denied, Potion, Bounty,
            StatusBurn, StatusShock, StatusFreeze, StatusBurst,
            EnemySpawn, EnemyDeath, MetalDeath,
            BossWarn, BossLand, BossSummon, BossBreak, BossEnrage, BossDeath, BossArrive,
            UiFocus, UiBack, UiPause, UiPage,
            // Swahili incantations, one per starting skill (and per chamber or owl style for the switch skills).
            VoiceRhinoFire, VoiceRhinoIce, VoiceRhinoShock, VoiceRhinoBarrage, VoiceRhinoBot,
            VoiceBuckTransform, VoiceBuckSlam, VoiceBuckShield,
            VoiceYamiOwls, VoiceYamiOwlBig, VoiceYamiOwlSpore, VoiceYamiArrows, VoiceYamiBlessing,
            VoiceRelieSeek, VoiceRelieSweep, VoiceRelieWard,
            // Incantations for the nine-slot row's skills (route cores and the main route's later skills).
            VoiceRhinoRide, VoiceRhinoCow, VoiceRhinoThrow, VoiceRhinoKick, VoiceRhinoLotus,
            VoiceRhinoThunderFist, VoiceRhinoFlameFist, VoiceRhinoFury,
            VoiceBuckRecorder, VoiceBuckDraw, VoiceBuckIronHill, VoiceBuckFlipKick, VoiceBuckCounter, VoiceBuckApeRoar,
            VoiceYamiCard, VoiceYamiDeadWood, VoiceYamiTriple, VoiceYamiBow, VoiceYamiBackKick, VoiceYamiHoming, VoiceYamiSword,
            VoiceRelieWater, VoiceRelieBall, VoiceRelieColourRain, VoiceRelieCharm, VoiceReliePalm,
            VoiceRelieCats, VoiceRelieDogs, VoiceRelieGate,
            // 打铁花 (after the 0.2.0 playtest): the bat cracking the molten ball, and the sparks crackling as they burst.
            // Both sides play them from the shower itself (RhinoIronShower), so they are never sent.
            IronCrack, IronCrackle,
            // Buck's mechanical wings unfolding (BuckMechWings), sent to guests like any host action.
            MechWings,
            // the bell a cloaked 拟色伏击机甲 rings as it comes out at a hero's back (Enemy.Ambush.cs), sent to guests.
            AmbushBell,
            // 拖索机's hook biting into a hero it drags in (Enemy.Hook.cs).
            HookBite,
            // Incantations 推山, 掀天, 破城拳 and 崩天拳 went without until 12-14.
            VoiceRhinoPush, VoiceRhinoLift, VoiceBuckBreach, VoiceBuckSky }
        const Cue LastCue = Cue.VoiceBuckSky;
        // name (Resources/GameAudio; name-b, name-c... are more takes of the cue), gain, minimum seconds between two
        // plays, pitch jitter (a random share up or down), priority (when every voice is busy a cue takes over the
        // oldest voice playing something of lower or equal priority: 0 footsteps and swishes ... 3 UI and stingers)
        static readonly (string name, float gain, float interval, float jitter, int priority)[] Cues = {
            ("click", .55f, .025f, 0f, 3), ("shot", .52f, .04f, .03f, 1), ("shot-heavy", .60f, .05f, .02f, 2), ("shot-magic", .48f, .04f, .03f, 1),
            ("hit", .40f, .085f, .05f, 1), ("hurt", .70f, .12f, .03f, 2), ("pickup", .70f, .07f, 0f, 2), ("clear", .83f, .5f, 0f, 3),
            ("jump", .35f, .08f, .04f, 0), ("revive", .78f, .18f, 0f, 3), (null, 0f, 0f, 0f, 0), (null, 0f, 0f, 0f, 0),
            ("swing-hoof", .51f, 0f, .04f, 1), ("swing-heavy", .55f, 0f, .03f, 1), ("swing-bow", .49f, 0f, .04f, 1), ("swing-staff", .48f, 0f, .04f, 1),
            ("ground-slam", .62f, .05f, .03f, 2), ("back-hop", .50f, 0f, .04f, 0),
            ("swing-hoof", .31f, .065f, .05f, 0), ("swing-bow", .24f, .075f, .05f, 0),
            ("buck-shell-first", .66f, 0f, 0f, 2), ("buck-shell-second", .66f, 0f, 0f, 2),
            ("run-light-l", .16f, 0f, .06f, 0), ("run-light-r", .16f, 0f, .06f, 0),
            ("run-heavy-l", .21f, 0f, .06f, 0), ("run-heavy-r", .21f, 0f, .06f, 0),
            ("charge-ready", .48f, .025f, 0f, 2), ("charge-release", .72f, .025f, 0f, 2), ("charge-impact", .80f, .045f, .02f, 2),
            ("eel-throw-a", .53f, .073f, .02f, 1), ("eel-throw-b", .53f, .073f, .02f, 1),
            ("eel-cannon-a", .49f, .081f, .02f, 1), ("eel-cannon-b", .49f, .081f, .02f, 1),
            ("eel-hit-a", .53f, .105f, .02f, 1), ("eel-hit-b", .53f, .105f, .02f, 1),
            ("rhino-punch-jab", .52f, 0f, .03f, 1), ("rhino-punch-ember", .58f, 0f, .03f, 1), ("rhino-punch-rake", .54f, 0f, .03f, 1),
            ("shot", .52f, .04f, .03f, 1), ("shot-heavy", .60f, .05f, .02f, 2), ("shot-magic", .48f, .04f, .03f, 1),
            ("land", .38f, .08f, .05f, 0), ("shield-absorb", .55f, .08f, .04f, 2), ("shield-break", .70f, .2f, 0f, 3),
            ("block", .60f, .06f, .04f, 2), ("denied", .45f, .15f, 0f, 2), ("potion", .60f, .2f, .02f, 2), ("bounty", .65f, .1f, 0f, 2),
            ("status-burn", .42f, .12f, .04f, 1), ("status-shock", .40f, .12f, .04f, 1), ("status-freeze", .55f, .15f, .03f, 2),
            ("status-burst", .60f, .1f, .03f, 2),
            ("enemy-spawn", .30f, .12f, .05f, 0), ("enemy-death", .45f, .06f, .05f, 1), ("metal-death", .45f, .06f, .04f, 1),
            ("boss-warn", .40f, .3f, 0f, 3), ("boss-land", .62f, .06f, .03f, 2), ("boss-summon", .60f, .5f, 0f, 3),
            ("boss-break", .75f, .5f, 0f, 3), ("boss-enrage", .75f, 1f, 0f, 3), ("boss-death", .85f, 1f, 0f, 3), ("boss-arrive", .80f, 1f, 0f, 3),
            ("ui-focus", .22f, .03f, .02f, 3), ("ui-back", .40f, .05f, 0f, 3), ("ui-pause", .50f, .1f, 0f, 3), ("ui-page", .45f, .08f, .03f, 3),
            // Voices keep their pitch (no jitter) so each hero sounds like one person, and outrank combat sounds.
            ("voice-rhino-fire", .62f, .3f, 0f, 3), ("voice-rhino-ice", .62f, .3f, 0f, 3), ("voice-rhino-shock", .62f, .3f, 0f, 3),
            ("voice-rhino-barrage", .62f, .3f, 0f, 3), ("voice-rhino-bot", .62f, .3f, 0f, 3),
            ("voice-buck-transform", .66f, .3f, 0f, 3), ("voice-buck-slam", .62f, .3f, 0f, 3), ("voice-buck-shield", .62f, .3f, 0f, 3),
            ("voice-yami-owls", .62f, .3f, 0f, 3), ("voice-yami-owl-big", .62f, .3f, 0f, 3), ("voice-yami-owl-spore", .62f, .3f, 0f, 3),
            ("voice-yami-arrows", .62f, .3f, 0f, 3), ("voice-yami-blessing", .62f, .3f, 0f, 3),
            ("voice-relie-seek", .62f, .3f, 0f, 3), ("voice-relie-sweep", .62f, .3f, 0f, 3), ("voice-relie-ward", .62f, .3f, 0f, 3),
            ("voice-rhino-ride", .62f, .3f, 0f, 3), ("voice-rhino-cow", .62f, .3f, 0f, 3), ("voice-rhino-throw", .62f, .3f, 0f, 3),
            ("voice-rhino-kick", .62f, .3f, 0f, 3), ("voice-rhino-lotus", .62f, .3f, 0f, 3),
            ("voice-rhino-thunder-fist", .62f, .3f, 0f, 3), ("voice-rhino-flame-fist", .62f, .3f, 0f, 3), ("voice-rhino-fury", .66f, .3f, 0f, 3),
            ("voice-buck-recorder", .62f, .3f, 0f, 3), ("voice-buck-draw", .62f, .3f, 0f, 3), ("voice-buck-iron-hill", .62f, .3f, 0f, 3),
            ("voice-buck-flip-kick", .62f, .3f, 0f, 3), ("voice-buck-counter", .62f, .3f, 0f, 3), ("voice-buck-ape-roar", .66f, .3f, 0f, 3),
            ("voice-yami-card", .62f, .3f, 0f, 3), ("voice-yami-dead-wood", .62f, .3f, 0f, 3), ("voice-yami-triple", .62f, .3f, 0f, 3),
            ("voice-yami-bow", .62f, .3f, 0f, 3), ("voice-yami-back-kick", .62f, .3f, 0f, 3), ("voice-yami-homing", .62f, .3f, 0f, 3),
            ("voice-yami-sword", .66f, .3f, 0f, 3),
            ("voice-relie-water", .62f, .3f, 0f, 3), ("voice-relie-ball", .62f, .3f, 0f, 3), ("voice-relie-colour-rain", .62f, .3f, 0f, 3),
            ("voice-relie-charm", .62f, .3f, 0f, 3), ("voice-relie-palm", .62f, .3f, 0f, 3), ("voice-relie-cats", .62f, .3f, 0f, 3),
            ("voice-relie-dogs", .62f, .3f, 0f, 3), ("voice-relie-gate", .66f, .3f, 0f, 3),
            ("iron-crack", .62f, .05f, .04f, 2), ("iron-crackle", .16f, .03f, .12f, 0),
            ("mech-wings", .66f, .1f, .03f, 2),
            ("ambush-bell", .5f, .15f, .03f, 3),
            ("hook-bite", .55f, .08f, .04f, 2),
            ("voice-rhino-push", .62f, .3f, 0f, 3), ("voice-rhino-lift", .62f, .3f, 0f, 3),
            ("voice-buck-breach", .62f, .3f, 0f, 3), ("voice-buck-sky", .66f, .3f, 0f, 3)
        };

        /// Route skill (guide ID) -> incantation, for every active skill in the nine-slot row. Passives stay silent.
        static readonly Dictionary<string, Cue> RowVoices = new()
        {
            ["rhino.fumbo.ride.core"] = Cue.VoiceRhinoRide, ["rhino.fumbo.summon.core"] = Cue.VoiceRhinoCow,
            ["rhino.ustadi.rapid.core"] = Cue.VoiceRhinoThrow, ["rhino.tajriba.technique.core"] = Cue.VoiceRhinoKick,
            // 0.2.0 M3: the lines of the old 雷拳 and 火拳, 巴克's 机械护盾, 臂反 and 猿鸣 named those moves, so their
            // successors got lines of their own on 12-14: 推山 (Sukuma mlima!), 掀天 (Inua anga!), 破城拳 (Vunja ngome!),
            // 崩天拳 (Pasua mbingu!). 机械翅膀 still has none. 撼地锤 takes the old 跳跃砸 line (Ardhi, tetemeka!). 勃朗宁小猴
            // is passive; 竖笛 keeps its line on its new slot, the summon route's A (on keys 7-9 when the camp trial
            // picks that route).
            ["rhino.tajriba.combo.a"] = Cue.VoiceRhinoPush, ["rhino.tajriba.combo.b"] = Cue.VoiceRhinoLift,
            ["gorilla.tajriba.technique.b"] = Cue.VoiceBuckBreach, ["gorilla.tajriba.technique.ult"] = Cue.VoiceBuckSky,
            ["rhino.tajriba.combo.core"] = Cue.VoiceRhinoLotus, ["rhino.tajriba.combo.ult"] = Cue.VoiceRhinoFury,
            ["gorilla.ustadi.rapid.core"] = Cue.VoiceBuckDraw, ["gorilla.tajriba.technique.core"] = Cue.VoiceBuckIronHill,
            ["gorilla.tajriba.combo.core"] = Cue.VoiceBuckFlipKick, ["gorilla.tajriba.technique.a"] = Cue.VoiceBuckSlam,
            ["gorilla.fumbo.summon.a"] = Cue.VoiceBuckRecorder,
            ["giraffe.fumbo.transform.core"] = Cue.VoiceYamiCard, ["giraffe.fumbo.summon.core"] = Cue.VoiceYamiDeadWood,
            ["giraffe.ustadi.rapid.core"] = Cue.VoiceYamiTriple, ["giraffe.tajriba.technique.core"] = Cue.VoiceYamiBow,
            ["giraffe.tajriba.combo.core"] = Cue.VoiceYamiBackKick, ["giraffe.ustadi.rapid.a"] = Cue.VoiceYamiHoming,
            ["giraffe.ustadi.rapid.b"] = Cue.VoiceYamiArrows, ["giraffe.ustadi.rapid.ult"] = Cue.VoiceYamiSword,
            ["zebra.fumbo.transform.core"] = Cue.VoiceRelieWater, ["zebra.fumbo.summon.core"] = Cue.VoiceRelieBall,
            ["zebra.ustadi.rapid.core"] = Cue.VoiceRelieColourRain, ["zebra.tajriba.technique.core"] = Cue.VoiceRelieCharm,
            ["zebra.tajriba.combo.core"] = Cue.VoiceReliePalm, ["zebra.fumbo.summon.a"] = Cue.VoiceRelieCats,
            ["zebra.fumbo.summon.b"] = Cue.VoiceRelieDogs, ["zebra.fumbo.summon.ult"] = Cue.VoiceRelieGate,
        };

        /// The caster's incantation, said as the cast begins. Runs where gameplay runs (solo or the LAN host); Action
        /// sends it on to guests. Row skills go by guide ID; the legacy starter skills (developer mode and the old
        /// level) keep their own lines. Skills without a voice line stay silent.
        internal static void Incant(PlayerController caster, Skill skill)
        {
            if (!caster || skill == null) return;
            if (caster.Def != null && RowVoices.TryGetValue(SkillCastTimings.GuideId(caster.Def.id, skill), out var rowCue))
            {
                Action(rowCue, caster.X);
                return;
            }
            Cue? cue = skill.id switch {
                "rhino-element" => (caster.Kit as RhinoKit)?.Current.id switch {
                    "rhino-fire" => Cue.VoiceRhinoFire, "rhino-ice" => Cue.VoiceRhinoIce, "rhino-shock" => Cue.VoiceRhinoShock, _ => null },
                "rhino-barrage" => Cue.VoiceRhinoBarrage,
                "rhino-bomber" => Cue.VoiceRhinoBot,
                "buck-transform" => Cue.VoiceBuckTransform,
                "buck-slam" => Cue.VoiceBuckSlam,
                "buck-shield" => Cue.VoiceBuckShield,
                "yami-style" => (caster.Kit as YamiKit)?.Style.id switch {
                    "flock" => Cue.VoiceYamiOwls, "big" => Cue.VoiceYamiOwlBig, "spread" => Cue.VoiceYamiOwlSpore, _ => null },
                "yami-rain" => Cue.VoiceYamiArrows,
                "yami-bless" => Cue.VoiceYamiBlessing,
                "zebra-homing" => Cue.VoiceRelieSeek,
                "zebra-sweep" => Cue.VoiceRelieSweep,
                "zebra-shield" => Cue.VoiceRelieWard,
                _ => null };
            if (cue.HasValue) Action(cue.Value, caster.X);
        }
        static GameAudio instance;
        // takes and pitch draw from their own generator, never UnityEngine.Random, which the enemy AI uses
        static readonly System.Random Variety = new();
        readonly AudioClip[][] effects = new AudioClip[Cues.Length][];
        readonly int[] lastTake = new int[Cues.Length];
        readonly float[] next = new float[Cues.Length];
        readonly AudioSource[] voices = new AudioSource[12];
        readonly int[] voiceRank = new int[12];
        readonly float[] voiceStart = new float[12];
        // Both shell seats can arrive in one frame. Reserve sources so combat sounds cannot steal them.
        const double ShellSpacing = .17;
        readonly AudioSource[] shellVoices = new AudioSource[2];
        readonly double[] shellEnds = new double[2];
        readonly float[] shellGains = new float[2];
        readonly Queue<(AudioClip clip, float gain, float pan, float pitch)> shellQueue = new();
        double nextShell;
        readonly AudioSource[] music = new AudioSource[2];
        readonly float[] envelopes = new float[2];
        readonly AudioClip[] tracks = new AudioClip[3];
        AudioListener fallback;
        int current = -1;
        public static float MusicGain { get; private set; }
        public static float EffectsGain { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (Application.isBatchMode || DevPanelLaunch.IsTool || instance) return;
            var obj = new GameObject("Game audio");
            DontDestroyOnLoad(obj);
            instance = obj.AddComponent<GameAudio>();
        }

        void Awake()
        {
            MusicGain = Mathf.Clamp01(PlayerPrefs.GetFloat("game.music", .55f));
            EffectsGain = Mathf.Clamp01(PlayerPrefs.GetFloat("game.effects", .78f));
            fallback = gameObject.AddComponent<AudioListener>();
            for (int i = 0; i < voices.Length; i++) voices[i] = Source(false);
            for (int i = 0; i < shellVoices.Length; i++)
            {
                shellVoices[i] = Source(false);
                shellVoices[i].priority = 64;
            }
            for (int i = 0; i < music.Length; i++) music[i] = Source(true);
            if (Cues.Length != (int)LastCue + 1) Debug.LogError($"GameAudio: {Cues.Length} cue rows for {(int)LastCue + 1} cues");
            for (int i = 0; i < effects.Length; i++)
            {
                lastTake[i] = -1;
                if (Cues[i].name != null) effects[i] = Takes(Cues[i].name); // Legacy breech IDs 10 and 11 are silent.
            }
            tracks[0] = Clip("cozy"); tracks[1] = Clip("combat"); tracks[2] = Clip("boss");
            SceneManager.sceneLoaded += SceneLoaded;
            LanSession.Message += OnMessage;
        }

        static AudioClip Clip(string name)
        {
            var clip = Resources.Load<AudioClip>("GameAudio/" + name);
            if (!clip) Debug.LogWarning("Missing game audio: " + name);
            return clip;
        }

        /// A cue's takes: name, then name-b, name-c ... up to the first one missing.
        static AudioClip[] Takes(string name)
        {
            var takes = new List<AudioClip>();
            var first = Clip(name);
            if (first) takes.Add(first);
            for (char c = 'b'; c <= 'h'; c++)
            {
                var more = Resources.Load<AudioClip>($"GameAudio/{name}-{c}");
                if (!more) break;
                takes.Add(more);
            }
            return takes.Count > 0 ? takes.ToArray() : null;
        }

        /// One take at random, never the one played last for this cue.
        AudioClip Pick(int i)
        {
            var takes = effects[i];
            if (takes.Length == 1) return takes[0];
            int k = lastTake[i] < 0 ? Variety.Next(takes.Length) : Variety.Next(takes.Length - 1);
            if (lastTake[i] >= 0 && k >= lastTake[i]) k++;
            lastTake[i] = k;
            return takes[k];
        }

        AudioSource Source(bool loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0;
            source.volume = 0;
            source.priority = loop ? 32 : 128;
            return source;
        }

        void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ResetShellSounds();
            fallback.enabled = true;
            foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (listener != fallback && listener.isActiveAndEnabled) { fallback.enabled = false; break; }
            CombatEvents.Hit -= OnHit;
            CombatEvents.Hit += OnHit;
            if (scene.name == LanMenu.LobbyScene) Room(NodeKind.Hub);
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            CombatEvents.Hit -= OnHit;
            LanSession.Message -= OnMessage;
            if (instance == this) instance = null;
        }

        public static void SetGain(bool isMusic, float gain)
        {
            gain = Mathf.Clamp01(gain);
            if (isMusic) MusicGain = gain;
            else
            {
                EffectsGain = gain;
                if (instance)
                {
                    if (gain == 0f) instance.ResetShellSounds();
                    else
                        for (int i = 0; i < instance.shellVoices.Length; i++)
                            instance.shellVoices[i].volume = instance.shellGains[i] * gain;
                }
            }
            PlayerPrefs.SetFloat(isMusic ? "game.music" : "game.effects", gain);
        }

        static int eelHits;

        internal static void EelRelease(bool rotary, float x, int index)
        {
            var first = rotary ? Cue.EelCannonA : Cue.EelThrowA;
            var cue = (Cue)((int)first + (index & 1));
            Action(cue, x, .975f + index % 3 * .025f);
        }

        internal static void EelFloor(float x)
        {
            Action((eelHits++ & 1) == 0 ? Cue.EelHitA : Cue.EelHitB, x, .89f);
        }

        static void OnHit(HitEvent hit)
        {
            if (hit.source != DamageSource.Status && hit.damage > 0)
                HitSound(hit.target is PlayerController, hit.point.x, hit.chargePower, hit.chargeAccent, hit.rhinoCell);
        }

        internal static void HitSound(bool hurt, float x, float chargePower, bool accent, bool rhinoCell = false)
        {
            if (rhinoCell)
            {
                int index = eelHits++;
                At((index & 1) == 0 ? Cue.EelHitA : Cue.EelHitB, x, 1.025f - index % 3 * .025f);
                return;
            }
            if (chargePower <= 1f) At(hurt ? Cue.Hurt : Cue.Hit, x);
            else if (accent) At(Cue.ChargeImpact, x, Mathf.Lerp(1.14f, .87f, chargePower - 1f));
        }

        public static void Room(NodeKind kind)
        {
            if (!instance) return;
            var clip = instance.tracks[kind == NodeKind.Hub || kind == NodeKind.Interlude ? 0 : kind == NodeKind.Boss || kind == NodeKind.Final ? 2 : 1];
            if (clip) instance.Crossfade(clip);
        }

        void Crossfade(AudioClip clip)
        {
            if (current >= 0 && music[current].clip == clip) return;
            current = current == 0 ? 1 : 0;
            var source = music[current];
            if (source.clip == clip && source.isPlaying) return;
            source.clip = clip;
            source.volume = envelopes[current] = 0;
            source.Play();
        }

        void Update()
        {
            if (shellQueue.Count > 0) PlayQueuedShells();
            for (int i = 0; i < music.Length; i++)
            {
                envelopes[i] = Mathf.MoveTowards(envelopes[i], i == current ? 1 : 0, Time.unscaledDeltaTime * 1.5f);
                music[i].volume = envelopes[i] * MusicGain * .55f;
                if (i != current && envelopes[i] == 0 && music[i].isPlaying) music[i].Stop();
            }
        }

        public static void Play(Cue cue) { if (instance) instance.Effect(cue, 1, 0); }

        public static void At(Cue cue, float x, float pitch = 1f, float delay = 0f)
        {
            if (!instance) return;
            var camera = Camera.main;
            float dx = camera ? x - camera.transform.position.x : 0;
            float gain = Mathf.Clamp01((16f - Mathf.Abs(dx)) / 9f);
            if (gain > 0) instance.Effect(cue, gain, Mathf.Clamp(dx / 16f, -.55f, .55f), pitch, delay);
        }

        public static void Shot(int character, float x) =>
            At(character switch { 0 => Cue.SwingHoof, 1 => Cue.Heavy, 3 => Cue.Magic, _ => Cue.Shot }, x);

        internal static void RunFootstep(float x, bool heavy, bool alternate)
        {
            var cue = heavy ? (alternate ? Cue.RunHeavyRight : Cue.RunHeavyLeft)
                : (alternate ? Cue.RunLightRight : Cue.RunLightLeft);
            Action(cue, x, heavy ? .91f : 1f);
        }

        [System.Serializable]
        sealed class ActionSound
        {
            public int epoch;
            public Cue cue;
            public float x, pitch, delay;
        }

        internal static void Swing(PlayerController player, int stage)
        {
            var cue = player.Def.id switch {
                "gorilla" => Cue.SwingHeavy, "giraffe" => Cue.SwingBow,
                "zebra" => Cue.SwingStaff, _ => Cue.SwingHoof
            };
            Action(cue, player.X, stage == 2 ? .84f : stage == 1 ? 1.06f : 1f);
        }

        // The authoritative action edge sounds once even on a miss. Contacts use the separate Hit cue.
        internal static void Action(Cue cue, float x, float pitch = 1f, float delay = 0f)
        {
            if (Cues[(int)cue].name == null) return;
            At(cue, x, pitch, delay);
            if (LanSession.IsHost && LanSession.InGame)
            {
                // Guests drop cues under 12, which they play themselves (shots, hits, pickups), so a skill's shot, blast
                // or spell goes out under its own number with the same sound.
                var wire = cue == Cue.Shot ? Cue.SkillShot : cue == Cue.Heavy ? Cue.SkillHeavy : cue == Cue.Magic ? Cue.SkillMagic : cue;
                LanSession.Broadcast("audio.action", JsonUtility.ToJson(new ActionSound
                    { epoch = LanSession.RoomEpoch, cue = wire, x = x, pitch = pitch, delay = delay }));
            }
        }

        void Effect(Cue cue, float gain, float pan, float pitch = 1f, float delay = 0f)
        {
            int i = (int)cue;
            // Both takes share the family's interval so a simultaneous volley costs just one voice.
            int gate = cue >= Cue.EelThrowA && cue <= Cue.EelHitB ? i - (i - (int)Cue.EelThrowA) % 2 : i;
            if (EffectsGain <= 0 || effects[i] == null || Time.unscaledTime < next[gate]) return;
            var row = Cues[i];
            var clip = Pick(i);
            if (row.jitter > 0f) pitch *= 1f + row.jitter * (float)(Variety.NextDouble() * 2.0 - 1.0);
            if (cue == Cue.ShellFirst || cue == Cue.ShellSecond)
            {
                shellQueue.Enqueue((clip, gain * row.gain, pan, pitch));
                PlayQueuedShells();
                return;
            }
            int slot = System.Array.FindIndex(voices, v => !v.isPlaying);
            if (slot < 0)
            {   // every voice busy: take over the oldest one playing the least important sound, if it matters no more than this
                for (int v = 0; v < voices.Length; v++)
                    if (voiceRank[v] <= row.priority && (slot < 0 || voiceRank[v] < voiceRank[slot] ||
                        voiceRank[v] == voiceRank[slot] && voiceStart[v] < voiceStart[slot]))
                        slot = v;
                if (slot < 0) return;
                voices[slot].Stop();
            }
            var voice = voices[slot];
            voice.clip = clip;
            voice.volume = gain * row.gain * EffectsGain;
            voice.panStereo = pan;
            voice.pitch = pitch;
            if (delay > 0f) voice.PlayDelayed(delay);
            else voice.Play();
            voiceRank[slot] = row.priority;
            voiceStart[slot] = Time.unscaledTime;
            next[gate] = Time.unscaledTime + row.interval;
        }

        void PlayQueuedShells()
        {
            double now = AudioSettings.dspTime;
            for (int i = 0; i < shellVoices.Length && shellQueue.Count > 0; i++)
            {
                if (shellEnds[i] > now) continue;
                var sound = shellQueue.Dequeue();
                var voice = shellVoices[i];
                voice.clip = sound.clip;
                voice.panStereo = sound.pan;
                voice.pitch = sound.pitch;
                shellGains[i] = sound.gain;
                voice.volume = sound.gain * EffectsGain;
                double start = System.Math.Max(now + .02, nextShell);
                voice.PlayScheduled(start);
                shellEnds[i] = start + sound.clip.length / sound.pitch;
                nextShell = start + ShellSpacing;
            }
        }

        void ResetShellSounds()
        {
            shellQueue.Clear();
            nextShell = 0;
            for (int i = 0; i < shellVoices.Length; i++)
            {
                shellVoices[i].Stop();
                shellEnds[i] = 0;
            }
        }

        public static void Pickup(PlayerController player)
        {
            if (LanSession.InGame && LanSession.IsHost && player && player.LanSeat > 0)
                LanSession.SendSeat(player.LanSeat, "audio.pickup", LanSession.RoomEpoch.ToString());
            else Play(Cue.Pickup);
        }

        static void OnMessage(int sender, string kind, string payload)
        {
            if (LanSession.IsHost || sender != 0 || !LanSession.InGame) return;
            if (kind == "audio.pickup" && int.TryParse(payload, out int epoch) && epoch == LanSession.RoomEpoch)
                Play(Cue.Pickup);
            else if (kind == "audio.action")
            {
                var sound = JsonUtility.FromJson<ActionSound>(payload);
                if (sound != null && sound.epoch == LanSession.RoomEpoch && (sound.cue == Cue.Jump ||
                    sound.cue >= Cue.SwingHoof && (int)sound.cue < Cues.Length))
                    At(sound.cue, sound.x, Mathf.Clamp(sound.pitch, .7f, 1.2f), Mathf.Clamp(sound.delay, 0f, .09f));
            }
        }
    }
}
