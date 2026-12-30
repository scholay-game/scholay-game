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
            VoiceBuckSlam, VoiceBuckShield,
            VoiceYamiOwls, VoiceYamiOwlBig, VoiceYamiOwlSpore, VoiceYamiArrows, VoiceYamiBlessing,
            VoiceRelieSeek, VoiceRelieSweep, VoiceRelieWard,
            // Incantations for the nine-slot row's skills (route cores and the main route's later skills).
            VoiceRhinoRide, VoiceRhinoCow, VoiceRhinoThrow, VoiceRhinoKick, VoiceRhinoLotus,
            VoiceRhinoThunderFist, VoiceRhinoFlameFist, VoiceRhinoFury,
            VoiceBuckRecorder, VoiceBuckDraw, VoiceBuckIronHill, VoiceBuckFlipKick, VoiceBuckCounter, VoiceBuckApeRoar,
            VoiceYamiCard, VoiceYamiDeadWood, VoiceYamiTriple, VoiceYamiBow, VoiceYamiBackKick, VoiceYamiHoming, VoiceYamiSword,
            VoiceRelieWater, VoiceRelieBall, VoiceRelieColourRain, VoiceRelieCharm, VoiceReliePalm,
            VoiceRelieLion, VoiceRelieDogs, VoiceRelieGate,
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
            VoiceRhinoPush, VoiceRhinoLift, VoiceBuckBreach, VoiceBuckSky,
            // 怪物群 (coop32): a grunt or elite noticing a hero calls out, a machine or a creature (Enemy.Brain.cs), sent to guests.
            NoticeMech, NoticeBeast,
            // 第 1 章火警's bell (three takes, fire-bell-b and -c). Each machine plays it itself, never sent.
            FireBell,
            // 起手 (coop34, Enemy.Windup.cs): one sound per kind of enemy move as its wind-up begins, sent to guests.
            WindupMelee, WindupHeavy, WindupCharge, WindupDash, WindupHook, WindupPounce, WindupShot, WindupSpit, WindupSeals, WindupBlink,
            // 笼中小动物 (coop43, CagedPupilRoom): the cage shaken from inside, struck, broken, and the animal's call, sent to guests.
            CageRattle, CageHit, CageBreak, PupilCall,
            // 云梯和飞爪 (主创 12-20, SkyLift.cs). Each machine plays them from its own copy of the lift, never sent.
            RopeDrop, RopeHaul, ClawChain, ClawClamp,
            // 12-20: 第 3 章漏水警报, 祝圣, 空投箱 (falls, lands, opens), 子弹属性触发, and a piece that readies the next one.
            // LampSmoke (碰翻的酒精灯) is silent since 12-23: the lamp left the game with 第 1 章's fire alarms. Its place stays,
            // because cues go to guests by number.
            FloodAlarm, HolyBless, LampSmoke, CrateFall, CrateLand, CrateOpen, AmmoTrigger, AmmoLoad,
            // 钓鱼 (FunFishing). Each machine plays them itself. Every fish bites with the same FishBite, at the same pitch.
            FishCast, FishFloat, FishNibble, FishBite, FishStrike, FishFight, FishOut, FishFlop, FishPick, FishGone,
            // The trolley's bell (FunTrolley, each machine's own), 火 + 冰 steam (rule.2), an animal let go (nothing plays it since the elite pods went, 12-22), and the fishing
            // slider's piston at the end of its slot (the angler's own machine; over and over, so very light).
            TrolleyBell, ReactSteam, AnimalFree, SliderBump,
            // 扑翼机 (coop52): taking off from the camp (CampFlight) and passing over before an air drop (PlanePass). Each
            // machine plays them itself, never sent.
            PlaneTakeoff, PlanePass,
            // 巴克 电磁火炮 (coop61, 12-21 effects sample, BuckHeavyFx): set-up whine, crack and falling hum in one clip, sent to guests.
            RailCannon,
            // 牛犀犀's charged bat (主创 12-22: one dull, heavy, loud blow). Both sides play it from the shower (RhinoIronShower).
            BatHeavy,
            // 迷宫关门开门 (第一百五十五段): 第 1 章's fire shutter coming down and fire door opening, and 迦翌's word back
            // when a room picked on the scope is confirmed (voice-jiayi-go, -b in turn). Each machine plays them itself, never sent.
            DoorShutC1, DoorOpenC1, VoiceJiayiGo,
            // the other chapters' doors, in chapter order (DoorShift.ShutCue / OpenCue count from DoorShutC2)
            DoorShutC2, DoorOpenC2, DoorShutC3, DoorOpenC3, DoorShutC4, DoorOpenC4, DoorShutC5, DoorOpenC5, DoorShutC6, DoorOpenC6,
            // 示波器的操作音 (主创 12-22: 可以用蜂鸣): one buzzer, a short beep for a key, a long one for the confirm; this machine's own keys only
            ScopeBeepStep, ScopeBeepConfirm,
            // 第 3 章水位: the water coming in (a quiet loop, louder as it rises: Bed), and once as it reaches the line
            FloodRise, FloodLine,
            // 蛙腿发动机's diving fins slapping the floor (RhinoMachines.Frog), sent to guests.
            FinSlap,
            // the bosses' own (12-24): 狄罚's die on the boards and his chips, 电鳗电池's short and long hum, sent to guests
            Dice, Chips, HumShort, HumLong,
            // 讲解员机甲's beam, a hologram breaking up, its screen going down and coming back
            HoloBeam, HoloBreak, ScreenDown, ScreenUp,
            // 第二批首领 (12-24): 议长's gavel, court and jaws; 誓约圣像's stone; 白昼's pot and hooves; 狮虎兽; 山魈; 食梦貘.
            Gavel, GavelDrop, Recess, CrocSnap, CrocGrowl,
            StoneArm, IdolHowl, IdolTurn, Slab, IdolLight, StoneTick,
            Soup, Pot, Snort, Hoof, WallBreak, Slurp,
            Paws, LigerRoar, LigerSnarl, Collar, Cable, CrateSmash, YardLamp, MandrillCall, Hose,
            Tape, TapeBack, Bubble, Snore, Nightmare,
            // 牛犀犀的酸液飞弹车 (主创 12-23): a tube fires, the acid lands, the launcher swings to the other side; sent to guests
            AcidShot, AcidSplat, LauncherSwing,
            // his 扑翼机: it takes off, its blades beat (again every 1.2 s, each fading into the next), it comes down
            ThopterRise, ThopterBeat, ThopterLand, ThopterCough,
            // his 公交车 (12-24): its jets (again every 1.2 s, each fading into the next), a burst of its gun, a spear thrown
            BusHover, BusGun, BusSpear,
            // the redrawn summons, 巴克's armours, the card beasts, the spirits and the doors of light (12-24, PixelLab), in the order of their rows
            ApeDoor, StaffSweep, BaboonSwipe, ScrapGun, MashShot, MashSplat, CrabClaw, QuillVolley, HyenaBite,
            DogBite, LionPaw, EagleTalon, HandGrip, HandRise, FrogCharge, FrogLeap, FrogBurst, WoollyRam,
            LionCall, HyenaCall, DogCall, EagleCall, KnightSlash, KnightThrust, StaffThrust, RigPunch, RigShot,
            GiraffeNeck, GolemRise, GolemPunch, GolemSmash, StoneThrow, StoneBreak, LavaRise,
            LavaPunch, LavaSmash, LavaSpit, LavaSplash, AnglerBite, LightGateOpen, LightGateMelt, ArmorOn, WoodStomp,
            WoodStakes, VineLash, WoodRam,
            // 猿骑士 (12-24): the bugle, the horse coming apart, the sabre
            Bugle, HorseBreak, Sabre,
            // his lance: steam that gets urgent before a charge; the head slamming out with its exhaust
            LanceSteam, LanceShot,
            // 螳螂忍者 and 白鹤镖客 (12-25): thrown, thrown with all its strength, landing; the claws and the legs, the fourth blow, K let go; the change
            StarThrow, StarHeavy, StarHit, ScytheCut, ScytheReap, MantisLunge, MantisChange,
            PlumeThrow, PlumeHeavy, PlumeHit, CraneKick, CraneStomp, CraneDive, CraneChange,
            // a critical hit, under the blow's own sound (主创 12-25). Each machine plays it itself (Fx.Impact), never sent.
            CritHit,
            // 12-28, the first batch of the hundreds that were missing, in the order of their rows (one of two takes each: the other is in
            // outputs/pixellab/sfx-1226): 巴克, 牛犀犀, 雅美, 热烈, the monsters. A …Loop is two takes of 1.5 s, played again every 1.2 s (SoundLoop)
            FlameStart, FlameLoop, FlameStop, RocketFly, RocketBlast, ShoulderHit, GunDraw, GunStow, OriginShot,
            RoadsterLoop, ChainLoop, GatlingLoop, GatlingStop, StormLoop, LavaLoop, TrapZap, PhantomRoar, Herd,
            SeekerShot, LightSword, StoneSword, Slide, Grab, PaperStick, PaperBlast, CharmBlast, LandFire,
            LandIce, LandShock, MeteorRoll, FireStrip, BodyLand, MechStep, WallCrash, AcidSplash, BeastHurt }
        const Cue LastCue = Cue.BeastHurt;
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
            ("voice-buck-slam", .62f, .3f, 0f, 3), ("voice-buck-shield", .62f, .3f, 0f, 3),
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
            ("voice-relie-charm", .62f, .3f, 0f, 3), ("voice-relie-palm", .62f, .3f, 0f, 3), ("voice-relie-lion", .62f, .3f, 0f, 3),
            ("voice-relie-dogs", .62f, .3f, 0f, 3), ("voice-relie-gate", .66f, .3f, 0f, 3),
            ("iron-crack", .62f, .05f, .04f, 2), ("iron-crackle", .16f, .03f, .12f, 0),
            ("mech-wings", .66f, .1f, .03f, 2),
            ("ambush-bell", .5f, .15f, .03f, 3),
            ("hook-bite", .55f, .08f, .04f, 2),
            ("voice-rhino-push", .62f, .3f, 0f, 3), ("voice-rhino-lift", .62f, .3f, 0f, 3),
            ("voice-buck-breach", .62f, .3f, 0f, 3), ("voice-buck-sky", .66f, .3f, 0f, 3),
            ("notice-mech", .45f, .12f, .06f, 2), ("notice-beast", .45f, .12f, .06f, 2),
            ("fire-bell", .7f, .5f, 0f, 3),
            ("windup-melee", .42f, .06f, .05f, 2), ("windup-heavy", .5f, .08f, .04f, 2), ("windup-charge", .58f, .2f, .03f, 2),
            ("windup-dash", .5f, .1f, .04f, 2), ("windup-hook", .48f, .1f, .04f, 2), ("windup-pounce", .52f, .1f, .04f, 2),
            ("windup-shot", .46f, .08f, .04f, 2), ("windup-spit", .5f, .1f, .04f, 2), ("windup-seals", .55f, .15f, .03f, 2),
            ("windup-blink", .52f, .1f, .03f, 2),
            ("cage-rattle", .4f, .3f, .06f, 1), ("cage-hit", .55f, .06f, .05f, 2), ("cage-break", .68f, .1f, .03f, 2), ("pupil-call", .42f, .15f, .06f, 1),
            ("rope-drop", .50f, .1f, .04f, 2), ("rope-haul", .42f, .1f, .04f, 2), ("claw-chain", .50f, .1f, .04f, 2), ("claw-clamp", .62f, .1f, .03f, 2),
            ("flood-alarm", .65f, .5f, 0f, 3), ("holy-bless", .7f, .5f, 0f, 3), (null, 0f, 0f, 0f, 0), ("crate-fall", .5f, .15f, .03f, 1),
            ("crate-land", .72f, .06f, .03f, 2), ("crate-open", .62f, .1f, .03f, 2), ("ammo-trigger", .5f, .08f, .04f, 1), ("ammo-load", .5f, .08f, .03f, 2),
            ("fish-cast", .5f, .08f, .04f, 1), ("fish-float", .42f, .08f, .04f, 1), ("fish-nibble", .45f, .1f, 0f, 2), ("fish-bite", .8f, .1f, 0f, 3),
            ("fish-strike", .62f, .1f, .03f, 2), ("fish-fight", .36f, 1f, .03f, 1), ("fish-out", .58f, .1f, .03f, 2), ("fish-flop", .48f, .08f, .05f, 1),
            ("fish-pick", .55f, .08f, .04f, 2), ("fish-gone", .58f, .1f, .03f, 2),
            ("trolley-bell", .5f, .15f, .02f, 3), ("react-steam", .55f, .12f, .04f, 2), ("animal-free", .6f, .1f, .04f, 2), ("slider-bump", .16f, .1f, .06f, 0),
            ("plane-takeoff", .7f, .5f, 0f, 3), ("plane-pass", .62f, .5f, .02f, 3),
            ("rail-cannon", .8f, .1f, 0f, 2),
            ("bat-heavy", .95f, .05f, .03f, 2),
            ("door-c1-shut", .7f, .2f, 0f, 3), ("door-c1-open", .65f, .2f, 0f, 3), ("voice-jiayi-go", .7f, .3f, 0f, 3),
            ("door-c2-shut", .7f, .2f, 0f, 3), ("door-c2-open", .65f, .2f, 0f, 3), ("door-c3-shut", .7f, .2f, 0f, 3), ("door-c3-open", .65f, .2f, 0f, 3),
            ("door-c4-shut", .8f, .2f, 0f, 3), ("door-c4-open", .65f, .2f, 0f, 3), ("door-c5-shut", .7f, .2f, 0f, 3), ("door-c5-open", .65f, .2f, 0f, 3),
            ("door-c6-shut", .7f, .2f, 0f, 3), ("door-c6-open", .65f, .2f, 0f, 3),
            ("scope-beep-step", .45f, .045f, 0f, 3), ("scope-beep-confirm", .45f, .2f, 0f, 3),
            ("flood-rise", .38f, 0f, 0f, 2), ("flood-line", .6f, 1f, 0f, 3),
            ("fin-slap", .26f, .08f, .06f, 0),
            ("boss-dice", .7f, .05f, .03f, 2), ("boss-chips", .5f, .06f, .06f, 1), ("boss-hum-short", .55f, .2f, 0f, 3), ("boss-hum-long", .6f, .2f, 0f, 3),
            ("boss-holo-beam", .42f, .08f, .04f, 3), ("boss-holo-break", .7f, .05f, .05f, 3), ("boss-screen-down", .95f, .3f, 0f, 3), ("boss-screen-up", .7f, .3f, 0f, 3),
            ("boss-gavel", .95f, .1f, .02f, 3), ("boss-gavel-drop", .6f, .05f, .08f, 3), ("boss-recess", .8f, .3f, 0f, 3), ("boss-croc-snap", .9f, .1f, .04f, 3), ("boss-croc-growl", .8f, .3f, .03f, 3),
            ("boss-stone-arm", .85f, .2f, .03f, 3), ("boss-idol-howl", .85f, .3f, .02f, 3), ("boss-idol-turn", .75f, .2f, .03f, 3), ("boss-slab", .8f, .1f, .05f, 3), ("boss-idol-light", .6f, .12f, .04f, 3),
            ("boss-stone-tick", .5f, .09f, .08f, 2), ("boss-soup", .75f, .06f, .06f, 3), ("boss-pot", .85f, .2f, .04f, 3), ("boss-snort", .85f, .2f, .04f, 3), ("boss-hoof", .55f, .1f, .06f, 2),
            ("boss-wall", .95f, .2f, .03f, 3), ("boss-slurp", .7f, .4f, .03f, 2), ("boss-paws", .7f, .2f, .05f, 3), ("boss-liger-roar", .95f, .3f, .02f, 3), ("boss-liger-snarl", .8f, .2f, .04f, 3),
            ("boss-collar", .7f, .2f, .03f, 3), ("boss-cable", .7f, .2f, .04f, 3), ("boss-crate", .8f, .06f, .06f, 3), ("boss-lamp", .5f, .05f, .02f, 2), ("boss-mandrill", .9f, .3f, .03f, 3),
            ("boss-hose", .8f, .3f, .02f, 3), ("boss-tape", .6f, .3f, 0f, 3), ("boss-tape-back", .65f, .3f, 0f, 3), ("boss-bubble", .6f, .2f, .04f, 3), ("boss-snore", .6f, .5f, .02f, 2),
            ("boss-nightmare", .8f, .5f, 0f, 3),
            ("acid-shot", .6f, .08f, .05f, 2), ("acid-splat", .6f, .06f, .06f, 1), ("launcher-swing", .34f, .15f, .04f, 1),
            ("thopter-rise", .55f, .2f, .02f, 2), ("thopter-beat", .3f, .4f, .02f, 1), ("thopter-land", .55f, .2f, .02f, 2), ("thopter-cough", .5f, .2f, .06f, 1),
            ("bus-hover", .3f, .4f, .02f, 1), ("bus-gun", .42f, .2f, .04f, 1), ("bus-spear", .4f, .08f, .07f, 1),
            ("ape-door", .42f, .06f, .04f, 2), ("staff-sweep", .55f, .05f, .04f, 1), ("baboon-swipe", .24f, .08f, .06f, 0),
            ("scrap-gun", .34f, .05f, .04f, 1), ("mash-shot", .42f, .08f, .04f, 1), ("mash-splat", .34f, .08f, .05f, 1),
            ("crab-claw", .3f, .07f, .05f, 0), ("quill-volley", .42f, .08f, .04f, 1), ("hyena-bite", .26f, .075f, .06f, 0),
            ("dog-bite", .26f, .075f, .05f, 0), ("lion-paw", .42f, .08f, .04f, 2), ("eagle-talon", .28f, .08f, .05f, 0),
            ("hand-grip", .36f, .08f, .05f, 1), ("hand-rise", .32f, .08f, .05f, 0), ("frog-charge", .42f, .2f, .02f, 2),
            ("frog-leap", .42f, .1f, .03f, 1), ("frog-burst", .62f, .05f, .03f, 2), ("woolly-ram", .64f, .06f, .03f, 2),
            ("lion-call", .42f, 1.5f, .03f, 2), ("hyena-call", .28f, 1.5f, .06f, 1), ("dog-call", .28f, 1.5f, .05f, 1),
            ("eagle-call", .28f, 1.5f, .03f, 1), ("knight-slash", .55f, .05f, .04f, 1), ("knight-thrust", .57f, .05f, .03f, 2),
            ("staff-thrust", .56f, .05f, .03f, 2), ("rig-punch", .57f, .05f, .03f, 2), ("rig-shot", .6f, .05f, .02f, 2),
            ("giraffe-neck", .55f, .06f, .03f, 2),
            ("golem-rise", .5f, .2f, .03f, 2), ("golem-punch", .56f, .05f, .04f, 2), ("golem-smash", .64f, .08f, .03f, 2),
            ("stone-throw", .44f, .05f, .04f, 1), ("stone-break", .46f, .06f, .05f, 1), ("lava-rise", .48f, .2f, .03f, 2),
            ("lava-punch", .56f, .05f, .04f, 2), ("lava-smash", .64f, .08f, .03f, 2), ("lava-spit", .44f, .05f, .04f, 1),
            ("lava-splash", .44f, .06f, .05f, 1), ("angler-bite", .62f, .1f, .03f, 2), ("light-gate-open", .42f, .5f, .02f, 2),
            ("light-gate-melt", .34f, .5f, .02f, 1), ("armor-on", .5f, .5f, .02f, 2), ("wood-stomp", .56f, .1f, .03f, 2),
            ("wood-stakes", .42f, .1f, .05f, 1), ("vine-lash", .46f, .05f, .04f, 1), ("wood-ram", .56f, .08f, .03f, 2),
            ("boss-bugle", .75f, .5f, 0f, 3), ("boss-horse-break", .9f, .5f, 0f, 3), ("boss-sabre", .5f, .1f, .04f, 2),
            ("boss-lance-steam", .55f, .2f, .02f, 2), ("boss-lance-shot", .62f, .08f, .05f, 2),
            ("star-throw", .42f, .04f, .05f, 1), ("star-heavy", .5f, .05f, .03f, 2), ("star-hit", .46f, .045f, .05f, 1),
            ("scythe-cut", .44f, .05f, .04f, 1), ("scythe-reap", .54f, .05f, .03f, 2), ("mantis-lunge", .56f, .06f, .03f, 2), ("mantis-change", .5f, .3f, .02f, 2),
            ("plume-throw", .42f, .04f, .05f, 1), ("plume-heavy", .5f, .05f, .03f, 2), ("plume-hit", .46f, .045f, .05f, 1),
            ("crane-kick", .44f, .05f, .04f, 1), ("crane-stomp", .54f, .05f, .03f, 2), ("crane-dive", .56f, .06f, .03f, 2), ("crane-change", .5f, .3f, .02f, 2),
            ("crit-hit", .5f, .1f, .04f, 2),
            ("buck-flame-start", .55f, .2f, .02f, 2), ("buck-flame-loop", .46f, .4f, .02f, 2), ("buck-flame-stop", .46f, .2f, .03f, 1),
            ("buck-rocket-fly", .46f, .03f, .05f, 1), ("buck-rocket-blast", .66f, .05f, .03f, 2), ("buck-shoulder-hit", .62f, .06f, .03f, 2),
            ("buck-gun-draw", .34f, .15f, .04f, 1), ("buck-gun-stow", .3f, .15f, .04f, 0), ("buck-origin-shot", .58f, .05f, .04f, 2),
            ("rhino-roadster-loop", .28f, .4f, .02f, 1), ("rhino-chain-loop", .34f, .4f, .02f, 1), ("rhino-gatling-loop", .36f, .4f, .02f, 1),
            ("rhino-gatling-stop", .5f, .2f, .03f, 1), ("rhino-storm-loop", .44f, .4f, .02f, 2), ("rhino-lava-loop", .36f, .4f, .02f, 1),
            ("rhino-trap-zap", .44f, .06f, .05f, 2), ("rhino-phantom-roar", .5f, .3f, .03f, 2), ("rhino-herd", .58f, .3f, .02f, 2),
            ("yami-seeker-shot", .44f, .04f, .05f, 1), ("yami-lightsword-fly", .42f, .05f, .05f, 1), ("yami-stonesword-drop", .64f, .2f, .02f, 2),
            ("yami-slide", .42f, .1f, .04f, 1), ("yami-grab", .5f, .1f, .04f, 2), ("relie-paper-stick", .4f, .05f, .08f, 1),
            ("relie-paper-blast", .5f, .05f, .08f, 1), ("relie-charm-blast", .62f, .06f, .03f, 2), ("relie-land-fire", .4f, .05f, .06f, 1),
            ("relie-land-ice", .38f, .05f, .06f, 1), ("relie-land-shock", .34f, .05f, .06f, 1), ("relie-meteor-roll", .42f, .3f, .04f, 1),
            ("fire-strip-loop", .34f, .4f, .02f, 1), ("mob-body-land", .36f, .09f, .06f, 0), ("mob-mech-step", .13f, .16f, .08f, 0),
            ("mob-wall-crash", .52f, .12f, .04f, 2), ("mob-acid-splash", .44f, .08f, .05f, 1), ("mob-beast-hurt", .3f, .22f, .07f, 0)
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
            ["zebra.tajriba.combo.core"] = Cue.VoiceReliePalm, ["zebra.fumbo.summon.a"] = Cue.VoiceRelieLion,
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// For checks (WindupFilm): a cue this machine really plays and how loud; a LAN test that films its sound has it
        /// without a window too.
        internal static event System.Action<Cue, float> Played;
        static bool FilmedInBatch => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-lanTestSound") >= 0;
#else
        const bool FilmedInBatch = false;
#endif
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
        readonly Queue<(AudioClip clip, float gain, float pan, float pitch)> shellQueue = new();
        double nextShell;
        AudioSource indoors;   // Muffled
        readonly AudioSource[] music = new AudioSource[2];
        readonly float[] envelopes = new float[2];
        readonly AudioClip[] tracks = new AudioClip[3];
        AudioListener fallback;
        int current = -1;
        public static float MusicGain { get; private set; }
        public static float EffectsGain { get; private set; }
        public static float MasterGain { get; private set; } = 1f;
        public static float VoiceGain { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (Application.isBatchMode && !FilmedInBatch || DevPanelLaunch.IsTool || instance) return;
            var obj = new GameObject("Game audio");
            DontDestroyOnLoad(obj);
            instance = obj.AddComponent<GameAudio>();
        }

        void Awake()
        {
            MusicGain = Mathf.Clamp01(PlayerPrefs.GetFloat("game.music", .55f));
            EffectsGain = Mathf.Clamp01(PlayerPrefs.GetFloat("game.effects", .78f));
            MasterGain = Mathf.Clamp01(PlayerPrefs.GetFloat("game.master", 1f));
            VoiceGain = Mathf.Clamp01(PlayerPrefs.GetFloat("game.voice", EffectsGain));
            if (!PlayerPrefs.HasKey("game.voice")) PlayerPrefs.SetFloat("game.voice", VoiceGain);   // until 12-24 the voices went with 音效: start where that one stands, then on its own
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
                if (Cues[i].name != null) effects[i] = Takes(Cues[i].name); // Legacy breech IDs 10 and 11 and the lamp's are silent.
            }
            tracks[0] = Clip("cozy"); tracks[1] = Clip("combat"); tracks[2] = Clip("boss");
            SceneManager.sceneLoaded += SceneLoaded;
            LanSession.Message += OnMessage;
        }

        void Start() => ApplyGains();   // not in Awake: the mixer's start would undo it

        static AudioClip Clip(string name)
        {
            var clip = Resources.Load<AudioClip>("GameAudio/" + name);
            if (!clip) Debug.LogWarning("Missing game audio: " + name);
            return clip;
        }

        /// The cue has a sound (its file is in the build), and how long its first take is.
        internal static bool Has(Cue cue) => instance && instance.effects[(int)cue] != null;
        internal static float Seconds(Cue cue) => Has(cue) ? instance.effects[(int)cue][0].length : 0f;

        /// Cues whose sounds come with art still on its way: silent without a word until then.
        static bool MayLack(string name) => name.StartsWith("door-c") || name.StartsWith("scope-beep") || name == "voice-jiayi-go";

        /// A cue's takes: name, then name-b, name-c ... up to the first one missing.
        static AudioClip[] Takes(string name)
        {
            var takes = new List<AudioClip>();
            var first = MayLack(name) ? Resources.Load<AudioClip>("GameAudio/" + name) : Clip(name);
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

        AudioSource Source(bool loop) => Source(gameObject, loop);
        static AudioSource Source(GameObject on, bool loop)
        {
            var source = on.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0;
            source.volume = 0;
            source.priority = loop ? 32 : 128;
            GameMixer.Route(source, loop ? GameMixer.Group.Music : GameMixer.Group.Effects);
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
                if (instance && gain == 0f) instance.ResetShellSounds();
            }
            PlayerPrefs.SetFloat(isMusic ? "game.music" : "game.effects", gain);
            if (instance) ApplyGains();
        }

        /// The heroes' and bosses' voices.
        public static void SetVoiceGain(float gain)
        {
            PlayerPrefs.SetFloat("game.voice", VoiceGain = Mathf.Clamp01(gain));
            if (instance) ApplyGains();
        }

        /// All of it together.
        public static void SetMasterGain(float gain)
        {
            PlayerPrefs.SetFloat("game.master", MasterGain = Mathf.Clamp01(gain));
            if (instance) ApplyGains();
        }

        /// The sliders sit on the mixer's groups; 音效 moves the UI with it.
        static void ApplyGains()
        {
            GameMixer.SetVolume(GameMixer.Group.Master, MasterGain);
            GameMixer.SetVolume(GameMixer.Group.Music, MusicGain);
            GameMixer.SetVolume(GameMixer.Group.Effects, EffectsGain);
            GameMixer.SetVolume(GameMixer.Group.Voice, VoiceGain);
            GameMixer.SetVolume(GameMixer.Group.UI, EffectsGain);
        }

        /// Below 1: everything sounds drawn out (食梦貘's nightmare, NightmareView).
        internal static float Drawl = 1f;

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
                HitSound(hit.target is PlayerController, hit.point.x, hit.chargePower, hit.chargeAccent, hit.rhinoCell, hit.chargeBurst);
        }

        internal static void HitSound(bool hurt, float x, float chargePower, bool accent, bool rhinoCell = false, ChargeBurst burst = ChargeBurst.Magic)
        {
            if (!hurt && burst is ChargeBurst.Star or ChargeBurst.Plume)
            {   // one that goes through a crowd is heard on the first
                if (chargePower <= 1f || accent) At(burst == ChargeBurst.Star ? Cue.StarHit : Cue.PlumeHit, x, chargePower > 1f ? .86f : 1f, louder: chargePower > 1f ? 1.15f : 1f);
                return;
            }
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
            var clip = instance.tracks[kind == NodeKind.Hub || kind == NodeKind.Interlude || LevelDirector.Calm(kind) ? 0 : kind == NodeKind.Boss || kind == NodeKind.Final ? 2 : 1];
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
                music[i].volume = envelopes[i] * .55f; music[i].pitch = Mathf.MoveTowards(music[i].pitch, Drawl, Time.unscaledDeltaTime * 1.6f);
                if (i != current && envelopes[i] == 0 && music[i].isPlaying) music[i].Stop();
            }
        }

        /// A sound the story has of its own (Resources/GameAudio/story-<name>); false when it is not in the build.
        internal static bool Story(string name)
        {
            if (!instance || Resources.Load<AudioClip>("GameAudio/story-" + name) is not { } clip) return false;
            var go = new GameObject("Story " + name);
            go.transform.SetParent(instance.transform, false);
            var source = Source(go, false);
            source.volume = .8f * EffectsGain; source.clip = clip; source.Play();
            Destroy(go, clip.length + .2f);
            return true;
        }

        /// The same, going on until its object is destroyed; its volume is the caller's. Null when it is not in the build.
        internal static AudioSource StoryBed(string name)
        {
            if (!instance || Resources.Load<AudioClip>("GameAudio/story-" + name) is not { } clip) return null;
            var go = new GameObject("Story bed " + name);
            go.transform.SetParent(instance.transform, false);
            var source = Source(go, true);
            source.clip = clip; source.Play();
            return source;
        }

        public static void Play(Cue cue) { if (instance) instance.Effect(cue, 1, 0); }

        public static void At(Cue cue, float x, float pitch = 1f, float delay = 0f, float louder = 1f, bool muffled = false)
        {
            if (!instance) return;
            var camera = Camera.main;
            float dx = camera ? x - camera.transform.position.x : 0;
            float gain = Mathf.Clamp01((16f - Mathf.Abs(dx)) / 9f);
            if (gain > 0) instance.Effect(cue, gain * louder, Mathf.Clamp(dx / 16f, -.55f, .55f), pitch, delay, muffled ? instance.indoors : null);
        }

        /// Heard through a roof: the same sound with its highs cut, on a voice of its own (the filter sits on its object and
        /// would muffle every other sound beside it).
        internal static void Muffled(Cue cue, float x)
        {
            if (!instance) return;
            if (!instance.indoors)
            {
                var go = new GameObject("Muffled");
                go.transform.SetParent(instance.transform, false);
                instance.indoors = Source(go, false);
                var filter = go.AddComponent<AudioLowPassFilter>();
                filter.cutoffFrequency = 800f;   // steep: 1-2 kHz comes down by some 17 dB, below 500 Hz all stays
                filter.lowpassResonanceQ = 1f;
            }
            At(cue, x, louder: .8f, muffled: true);
        }

        readonly Dictionary<Cue, AudioSource> beds = new();

        /// How loud a bed sounds now (the checks).
        internal static float BedVolume(Cue cue) => instance && instance.beds.TryGetValue(cue, out var bed) && bed && bed.isPlaying ? bed.volume : 0f;

        /// A sound that goes on under the room for as long as it is asked for (第 3 章's water): call it every frame with
        /// how loud (0–1); 0 lets it die away. A voice of its own, so no fight sound takes it over.
        internal static void Bed(Cue cue, float gain)
        {
            if (!instance || instance.effects[(int)cue] is not { } takes) return;
            instance.beds.TryGetValue(cue, out var bed);
            float want = Mathf.Clamp01(gain) * Cues[(int)cue].gain * EffectsGain;
            if (!bed)
            {
                if (want <= 0f) return;
                var go = new GameObject("Bed " + cue);
                go.transform.SetParent(instance.transform, false);
                instance.beds[cue] = bed = Source(go, true);
                bed.clip = takes[0];
            }
            bed.volume = Mathf.MoveTowards(bed.volume, want, Time.unscaledDeltaTime * .6f);
            if (bed.volume > 0f && !bed.isPlaying) bed.Play();
            else if (bed.volume <= 0f && bed.isPlaying) bed.Stop();
        }

        /// Whatever still sounds of this cue dies away: a long one whose scene was left early (the skipped take-off).
        internal static void FadeOut(Cue cue, float seconds = .3f)
        {
            if (!instance || !instance.isActiveAndEnabled || instance.effects[(int)cue] is not { } takes) return;
            foreach (var voice in instance.voices)
                if (voice && voice.isPlaying && System.Array.IndexOf(takes, voice.clip) >= 0) instance.StartCoroutine(Fading(voice, seconds));
        }

        static System.Collections.IEnumerator Fading(AudioSource voice, float seconds)
        {
            var clip = voice.clip;
            for (float from = voice.volume, left = seconds; voice.clip == clip && voice.isPlaying; left -= Time.unscaledDeltaTime)
            {
                if (left <= 0f) { voice.Stop(); yield break; }
                voice.volume = from * left / seconds;
                yield return null;
            }
        }

        public static void Shot(int character, float x) =>
            At(character switch { 0 => Cue.SwingHoof, 1 => Cue.Heavy, 3 => Cue.Magic, _ => Cue.Shot }, x);

        internal static void RunFootstep(float x, bool heavy, bool alternate, float pitch = 1f, float gain = 1f)
        {
            var cue = heavy ? (alternate ? Cue.RunHeavyRight : Cue.RunHeavyLeft)
                : (alternate ? Cue.RunLightRight : Cue.RunLightLeft);
            Action(cue, x, (heavy ? .91f : 1f) * pitch, gain: gain);
        }

        [System.Serializable]
        sealed class ActionSound
        {
            public int epoch;
            public Cue cue;
            public float x, pitch, delay;
            public float gain = 1f;   // above 1 is louder
        }

        internal static void Swing(PlayerController player, int stage)
        {
            var cue = player.Def.id switch {
                "gorilla" => Cue.SwingHeavy, "giraffe" => Cue.SwingBow,
                "zebra" => Cue.SwingStaff, _ => Cue.SwingHoof
            };
            Action(cue, player.X, stage >= 2 ? .84f : stage == 1 ? 1.06f : 1f);
        }

        // The authoritative action edge sounds once even on a miss. Contacts use the separate Hit cue.
        /// `gain` above 1 is louder, below 1 quieter, on the guests too.
        internal static void Action(Cue cue, float x, float pitch = 1f, float delay = 0f, float gain = 1f)
        {
            if (Cues[(int)cue].name == null) return;
            At(cue, x, pitch, delay, gain);
            if (LanSession.IsHost && LanSession.InGame)
            {
                // Guests drop cues under 12, which they play themselves (shots, hits, pickups), so a skill's shot, blast
                // or spell goes out under its own number with the same sound.
                var wire = cue == Cue.Shot ? Cue.SkillShot : cue == Cue.Heavy ? Cue.SkillHeavy : cue == Cue.Magic ? Cue.SkillMagic : cue;
                LanSession.Broadcast("audio.action", JsonUtility.ToJson(new ActionSound
                    { epoch = LanSession.RoomEpoch, cue = wire, x = x, pitch = pitch, delay = delay, gain = gain }));
            }
        }

        /// Whatever sounds of this cue dies away, on the guests too: what made it has stopped.
        internal static void Hush(Cue cue, float x, float seconds = .2f)
        {
            FadeOut(cue, seconds);
            if (LanSession.IsHost && LanSession.InGame)
                LanSession.Broadcast("audio.action", JsonUtility.ToJson(new ActionSound { epoch = LanSession.RoomEpoch, cue = cue, x = x, delay = seconds, gain = -1f }));
        }

        void Effect(Cue cue, float gain, float pan, float pitch = 1f, float delay = 0f, AudioSource own = null)
        {
            int i = (int)cue;
            // Both takes share the family's interval so a simultaneous volley costs just one voice.
            int gate = cue >= Cue.EelThrowA && cue <= Cue.EelHitB ? i - (i - (int)Cue.EelThrowA) % 2 : i;
            if ((GameMixer.Of(Cues[i].name ?? "") == GameMixer.Group.Voice ? VoiceGain : EffectsGain) <= 0 || effects[i] == null || Time.unscaledTime < next[gate]) return;
            var row = Cues[i];
            var clip = Pick(i);
            if (row.jitter > 0f) pitch *= 1f + row.jitter * (float)(Variety.NextDouble() * 2.0 - 1.0);
            if (cue == Cue.ShellFirst || cue == Cue.ShellSecond)
            {
                shellQueue.Enqueue((clip, gain * row.gain, pan, pitch));
                PlayQueuedShells();
                return;
            }
            int slot = own ? -1 : System.Array.FindIndex(voices, v => !v.isPlaying);
            if (slot < 0 && !own)
            {   // every voice busy: take over the oldest one playing the least important sound, if it matters no more than this
                for (int v = 0; v < voices.Length; v++)
                    if (voiceRank[v] <= row.priority && (slot < 0 || voiceRank[v] < voiceRank[slot] ||
                        voiceRank[v] == voiceRank[slot] && voiceStart[v] < voiceStart[slot]))
                        slot = v;
                if (slot < 0) return;
                voices[slot].Stop();
            }
            var voice = own ? own : voices[slot];
            voice.clip = clip;
            GameMixer.Route(voice, GameMixer.Of(row.name));
            voice.volume = gain * row.gain;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Played?.Invoke(cue, voice.volume * EffectsGain);
#endif
            voice.panStereo = pan;
            voice.pitch = pitch * Drawl;
            if (delay > 0f) voice.PlayDelayed(delay);
            else voice.Play();
            if (!own) { voiceRank[slot] = row.priority; voiceStart[slot] = Time.unscaledTime; }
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
                voice.volume = sound.gain;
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
                    if (sound.gain < 0f) FadeOut(sound.cue, Mathf.Clamp(sound.delay, .05f, 1f));   // Hush
                    else At(sound.cue, sound.x, Mathf.Clamp(sound.pitch, .7f, 1.2f), Mathf.Clamp(sound.delay, 0f, 1f), Mathf.Clamp(sound.gain, .5f, 2f));
            }
        }
    }

    /// A sound that goes on as long as something does: Tick it every frame, End it when that stops. Its takes run into each other.
    internal struct SoundLoop
    {
        const float Every = 1.2f;
        float again;
        internal bool On { get; private set; }

        internal void Tick(GameAudio.Cue cue, float x, float pitch = 1f, float gain = 1f)
        {
            if (On && Time.time < again) return;
            On = true;
            again = Time.time + Every / Mathf.Max(.5f, pitch);
            GameAudio.Action(cue, x, pitch, gain: gain);
        }

        /// True if it was on.
        internal bool End(GameAudio.Cue cue, float x, float seconds = .2f)
        {
            if (!On) return false;
            On = false;
            GameAudio.Hush(cue, x, seconds);
            return true;
        }
    }
}
