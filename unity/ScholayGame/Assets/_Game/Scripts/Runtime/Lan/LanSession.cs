using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ScholayGame
{
    [Serializable]
    public sealed class LanSlot
    {
        public int seat, character = -1;
        public string name, playerId;
        public bool online, ready;
        /// The player's camp level on its own machine (sent in its hello, coop62): the host opens that many trinket slots.
        public int camp = 1;
    }

    public sealed partial class LanSession : MonoBehaviour
    {
        const string Channel = "scholay.coop";
        // Update this identifier on any incompatible change to the message or simulation contract.
        // coop14: 打铁花's sparks are replayed from world.ironfan / world.ironspark instead of sent sprite by sprite, so an
        // older guest would see none of them.
        // coop15: the 拔高 round's redrawn art (#63, #64, #65) goes to guests by new names (deer-hd_NN, relie-*-hd_NN,
        // relie-water-spirit_NN, relie-capture-spirit_NN, …). An older machine finds none of them and draws a white dot
        // instead (and the old names are gone from the new one), so mixed versions are told 「游戏版本不一致」.
        // coop17: the maze changes (迷宫变换, 7a): the voyage's campaign carries a layout (corridors opened and shut,
        // seals, retyped and grown rooms) that every machine's doors read; an older guest would walk the unchanged maze.
        // coop18: gear in co-op (装备联机): the voyage snapshot carries each member's own gear bag (worn, pack, run
        // pieces, the elite pod's choice), crates and floor pieces belong to a seat, and the host sends each seat its own
        // E prompt (拆 / 放 at its pod, the fire alarm); an older machine would read one shared bag and lose the others.
        // coop19: chapters 2 and 3's maze triggers (7b): the flood vote's own messages (maze.flood, maze.floodvote) and the
        // boxing ring's quarter turns (rotate:cw / rotate:ccw); an older guest would see no vote and could not cast one.
        // coop20: chapter 4's Turing room (7d): the host's dialogue and verdict (maze.turing); an older guest would place no
        // booths, see no dialogue and could not point at one.
        // coop21: the magazine hint (3b 子弹按属性装填): heroes' snapshots carry the next rounds (ActorFrame.mag); an older
        // guest would draw no hint over its teammates' heads.
        // coop22: the rooms' play (第 7 阶段房间线, room.*):
        // a 挑战房's rule, its third wave and the host's word on who missed it; an older guest would fight two waves and
        // never hear the rule.
        // coop23: the 宝箱房's mechanisms and the 补给房 (room.chest, room.supply): an older guest would see no levers,
        // balance or bottles in a room whose crate waits for them.
        // coop24: 空中 L is an evade (planning 第一百四十段): a guest sends L held with its moves (world.move hopHeld) and the
        // host keeps the evade going while it is; an older guest never sends it, so its evades would end at once.
        // coop25: the 机关房 (the 宝箱房's third style, room.chest's trap fields): an older guest would lay no trap, or
        // the plain room, in a room whose crate waits at the far lock.
        // coop26: the 补给房 dealt from the bag (「补」, MazeDeal): an older guest would deal another maze from the same seed.
        // coop27: every route can be learned (六条路线都能学, 第 4 阶段): study has a new action, putting a learned move on the
        // skill row (GrowthAction.Place), and a number key may hold another route's move; an older guest would re-sort its keys.
        // coop28: the 趣味房 (7f, room.fun): each 「趣」 cell plays what the deal gave it, and only one of chapter 1's is the
        // physics lab; an older guest would fight in a quiet room and see no float, booths or cards.
        // coop29: the waiting maze change worked out when noted (MazeLayout.pendingCells / pendingPlan, 第三张清单第 7 条): an
        // older guest's scope would blink no room, or another one, before the change.
        // coop30: eight quick slots (第 5 阶段技能栏): the row has 14 slots and each seat's growth 8 number keys; keys 1-8
        // cast them. An older guest would send slots and read row snapshots of the nine-slot row.
        // coop31: the 趣味房 (7f-b): 孟德尔锻台, D.B. 柜台 and 电车难题 (room.fun's mendel, db and trolley notes); an older
        // guest would see an empty bench, counter or track in a room the deal gave one of them.
        // coop32: 怪物群 (第五张清单第 29 条): two sound cues appended, NoticeMech and NoticeBeast; an older guest would drop
        // them or play nothing when a grunt notices a hero.
        // coop35: 搓招跟着槽走 (5e): each seat's growth keeps eight slot 搓招 (slotCommands), and the 换搓招 request names a
        // quick slot and a SlotChoices entry; an older guest would send a stage and a Choices entry.
        // coop36: 起手 (待定清单 5 第 22–26 条): ten wind-up sound cues appended (WindupMelee … WindupBlink) and the
        // enemies' flash colour in ActorFrame (red wind-ups, an enraged boss's glow); an older guest would miss both.
        // coop37: 近战段数提示器 (主创 12-19): a melee flag on the bar over a hero's head in ActorFrame (meterMelee); an older
        // guest would draw a counted melee move's stages on the ranged meter.
        // coop38: 空投箱三段动态和物品色晕 (12-19): new shared pictures (the chests' frames, halos, the shadows under shared things)
        // and world.shake when a crate lands; an older guest would draw white circles for them and feel no shake.
        // coop39: 整张营地 (主创 12-20): the camp is one large painting with walls, and leaving it is a boarding vote at the
        // landing pad; an older guest would stand in another room, at other depths.
        // coop40: 营地等级 (12-20): chapter 1 starts with a crate for every seat, and a room's crate has the colour each
        // machine's scope works out by itself; an older guest's would show none.
        // coop41: 装备词条接上迷宫 (12-20): new shared pictures (puddles, the chalk line), the message maze.gear, and the hint over a
        // hero may carry what its gear asks (誓约, 授权, 活体) with a mark in front; an older guest would print the mark.
        // coop42: 趣味房整间画 (主创 12-20): D.B. 柜台 has a painted room of its own (fdb, FunRooms.RoomOf) and each machine
        // stands its D.B. itself; an older guest would stand in the chapter's common room at another counter.
        // coop43: 笼中小动物 (主创 12-20): cages in the fight rooms (room.pupils, the cage's shared pictures, the animals as NPCs) and
        // four sound cues appended (CageRattle … PupilCall); an older guest would see an animal run about and get no E.
        // coop44: 商店货架联机 (12-20): every seat's own shelves in its bag, dealt by party-stall, and world.loaded tells the
        // host the guest's camp level; an older guest would find an empty shop.
        // coop46: 五间趣味房和六处钓鱼 (主创 12-20): the other fun rooms and the Turing test have painted rooms of their own, and
        // what stands in them stands where the painting has it; an older guest would stand in another room, at other spots.
        // coop47: 云梯和飞爪重做 (主创 12-20): the claw's maze.lift message in the camp means the throw on the landing pad, and
        // heroes' snapshots name the new ladder and claw clips; an older guest would draw a claw going up and no pose.
        // The ladder also takes heroes out (maze.lift's `up`): a won boss room, and leaving in the middle of a run
        // (world.leaving from the guest who goes).
        // coop45: 子弹属性按触发 (主创 12-20): a hero's lamps travel as the run's shots with the
        // spent ones among them; new shared picture chalk-stub.
        // coop48: 中途退出和续玩 (主创 12-20): a guest that leaves says so (!leave) and has lost the run; an older one would only
        // seem to have dropped out, and an older host would take it back.
        // coop49: 钓鱼重做 (主创 12-20): a guest times its own bite and works its own slider, and says what came of it (room.fish);
        // the catches lie on the floor in room.fun; an older guest would never strike.
        // coop50: 局内的血条和队友栏 (主创 12-20): heroes' snapshots carry the shield and the help a fallen hero is getting, and each
        // seat's HUD row what is on its hero; an older host would send a guest none of them.
        // coop51: 网络慢的人不再落后 (12-20): a long message is deflated (Pack); an older guest could not read one.
        // coop52: 登机和飞机掠过 (主创 12-20): world.flight starts the boarding on every machine and the party leaves at its end (or
        // once everyone sent world.flightskip), and world.plane has the plane pass before a crate; an older guest would stand in the
        // camp for four seconds, never agree to skip, and see a crate come late out of nothing.
        // coop53: 按 E 捡 (主创 12-21): pieces on the floor wait for their seat's E; the host's word to a seat (vehicleHint) may
        // name the piece in its reach (GearField.HintFor); an older guest would show it as words, an older host takes on walking.
        // coop54: 开发键 (主创 12-21): a guest's F2 / F3 five times asks the host (world.cheat) and its HUD row says whether
        // its health is locked; an older host would ignore the ask.
        // coop55: 技能全开放的通用规矩 (主创 12-21): middle and ultimate cooldowns 5 / 10 s, a lasting move cools down from its
        //   end, summons live 15 s, kill-spawned followers blow up after 6 s (world.vehicleblast), every route's slot 搓招 can change.
        // 电磁火炮特效样板 (12-21, on master with coop61): the host sends the new cue RailCannon (the last in GameAudio.Cue); an older guest
        // has no such cue.
        // coop61: 示波器 (主创 12-21): the maze layout carries the corridors the party walked (MazeLayout.walked), drawn bright on
        //   the scope; the party's room votes from the scope once cleared. An older guest would show no route and vote only from afar.
        // coop62: 装备格重排 (主创 12-22): wear slots 帽衣带裤鞋 in two outfits (GearBag.spare / active, a swap request
        //   party-gear action 3), 4 trinkets by each player's camp level (its hello's camp), 6 mods, 30 backpack cells; sets
        //   are one chapter's outfit of five with tiers at 1 / 3 / 5. An older peer reads neither the outfits nor the swap.
        // coop64: 牛犀犀蓄力的扇面 (主创 12-22): a charged swing's sparks fill a band of a fan from her feet (world.ironfan's `feet`) and
        //   crackle where they land; an older guest would see them come down somewhere else, burning.
        // coop65: 装备重做 (主创 12-22; 63 is another branch's): thirty new set pieces (set.<1-6>.<slot>) in place of the
        //   old ones, six new set rules (GearSets.cs), kinds of armour, sets drop in every chapter; no E prompt from gear, no
        //   order at the stall (StallDeal lost Order), one vote a hero. An older peer knows none of the new ids.
        // coop66: 王子 (主创 12-22, Enemy.Prince.cs): his rings, gold lines and floor light are shared sprites from new pictures and
        //   effect clips, and he wears new clips (prince-call, -lash, -pant, -rise). An older guest has none of them.
        // coop67: 迷宫变化做减法 (主创 12-22; 66 is another branch's): the maze only shuts or opens a door of the party's room
        //   (MazeLayout.lastOpened / lastShut / used, a change that waits in its room), every machine plays it in the room and
        //   raises its scope; chapter 1 has at most three fire alarms and no lamp. An older peer would work out another maze.
        // coop68: 招式换一把尺子 (主创 12-22; 66 and 67 are other branches'): every move's damage is multiplied by its own
        //   strength (RunSkillTuning.Strength), cats' and dogs' shots go on to a second enemy, 木之灵 stakes three at once. An
        //   older peer would deal the old numbers.
        // coop69: 空投箱按 F 或打一下才开 (主创 12-22; 66-68 are other branches'): the host no longer opens a crate for a hero walking up,
        //   the seat's F (already in its input) or a blow does; the word to a seat (vehicleHint) may be "F"; closed crates are kept with
        //   the room (MazeFloorGear.crate). No new message. An older guest on a new host would still work; an older host opens on walking.
        // coop70: 消息屏 (主创 12-22): maze.vote also says where each seat's vote stands (BySeat), so every machine's scope shows who
        //   voted and for which room. An older host would not send it: a newer guest's cells would stay dark.
        // coop71: 奥内齐守门带钥匙 (主创 12-22; 70 is the message strip's): the host tells its guests when his door
        // opens a crack and when his key falls ("onezi:away", "onezi:key:…"), and a guest draws the key on his back.
        // coop72: 施法光效用粒子 (主创 12-23): world.burst also carries a colour, an angle, a light and its flicker (the spell flash). An older
        //   guest would draw the flash white and unlit.
        // coop73: 改装格分三类 (主创 12-23): mod slots by type, opened by chapters; an older machine would put the bag's mods in other
        //   slots and does not know the eleven new pieces.
        // coop74: 首领新招 (主创 12-23; 73 and 75 on are other branches'): the prince's, the pupas', 狄罚's, 电鳗's and 讲解员's own moves are drawn from
        //   new pictures and floor marks (ThreatNet, ThreatWheel, ThreatWater, ThreatWet, ThreatBeam, new FxLib clips and particle bursts)
        //   and a seat may be held in a claw. An older guest has none of these pictures and would draw them as white dots.
        // coop75: 召唤物第二版 (主创 12-23; 73 and 74 are other branches'): the summons are shown with new pictures (summon-*, clips) that an older
        //   guest does not have, and 蛙腿发动机's blast is a new kind of world.vehicleblast (ride 5).
        // coop76: 巴克的三套甲各有自己的血 (主创 12-23; 74 and 75 are other branches'): a hero's snapshot also says which armour is on and what
        //   is left of it; in 猿骑重铠 and 大圣重铠 J and J+L are the armour's own blows. An older peer would let the guns through.
        // coop78: 牛犀犀的酸液飞弹车 (主创 12-23; 73–77 are other lines'): the car is drawn from parts sent by name (RhinoRigArt), three
        //   sounds at the end of GameAudio.Cue, and a hero's frame says it rides in a car (riding), so its own guest draws it at the
        //   car's moment. The 扑翼机 likewise, three more sounds, and Space held is one more bit of a hero's holds (JumpControl). An older guest would draw white dots and miss the sounds.
        // coop79: 雅美's four card beasts and 木之灵 redrawn, the armours' own ladder pose, 热烈's other four gates (77 and 78 are other
        //   branches'): guests get the new pictures by name, which an older peer does not have.
        // coop80: 首领新招第二批 (12-24; 75-79 are other branches'): 议长's, 誓约圣像's, 白昼's, 狮虎兽's, 山魈's and 食梦貘's own moves, drawn
        //   from pictures an older guest does not have.
        // coop82: 12-24 第九批, the lines above put together (73-80; 77 and 81 are not in it): one number for the lot.
        // coop83: 猿骑士's sabre and horse (12-24; 81 and 82 are other branches'): new pictures again, and a boss may show a second bar
        //   (the horse's health) that an older guest would not draw.
        // coop85: 48 more sounds at the end of GameAudio.Cue (12-24), and a hero's frame says when its shot has a sound of its own
        //   (ownShot); an older guest would play the plain shot over it. 84 is another branch's.
        // coop86: 12-24 第十批, 83 and 85 above put together with 热烈's six gates of light and the vine unicorn, the heroes' last 40
        //   motions and the six fish kings, all by names an older peer does not have; and an actor's frame says how much of its fading
        //   is a cloak's (its shadow stays). 84 is not in it.
        // coop87: 巴克 and 装弹手 change guns (12-24): their pictures and the two guns in the air go out by names an older peer does not have.
        // coop89: a car's, a summon's and a form's shadow is laid by every machine by its own setting (12-24): the host sends where the thing
        //   stands (world.shade) instead of a picture of the shadow, and a hero's frame says what stands in for them and what
        //   carries them. An older guest would see no shadow under them. 88 is another branch's.
        // coop91: riding (12-25): 巴克's own J on a friend's back goes out by picture names an older peer does not have (gorilla-ride-draw,
        // -fire, -reload, -catch), and each hero's -ride has five pictures instead of two. 88 was kept for this and not used, 90 is kept for the gear.
        // coop92: 雅美's deer and yak give way to 白鹤镖客 and 螳螂忍者 (12-25): pictures by names an older peer does not have (yami-crane-*,
        // yami-mantis-*, yami-darts), and the two old beasts' sounds are gone from GameAudio.Cue, so the numbers after them moved.
        // coop93: 螳螂忍者 stays low and throws a shuriken, 白鹤镖客 a feathered dart (12-25): yami-mantis-cut, -dash, -flip and -ready instead of -throw, -dodge,
        // -draw and -release, sixteen pictures in yami-darts instead of two, and the hits of these and of her arrow by burst names (arrow-hit, star-hit, plume-hit).
        // coop94: those two have cuts, wind and dust of their own (12-25): two more MeleeStyle, two more ChargeBurst and fourteen sounds at the end of
        // GameAudio.Cue, bursts by name (crane-*, mantis-*). An older guest would draw a fist's mark and hear nothing.
        // coop94 too: 牛犀犀, 热烈 and 雅美 use their own weapons on a friend's back (12-25): picture names an older peer does not have
        // (rhino-, zebra- and giraffe-ride-draw, -fire), and his swing (world.ironfan) says where the bat's head is.
        // coop95: 铁花加特林's three sparks come down near, in the middle and far (12-25): the message is the same, but the guests work the
        // flights out of its seed themselves (RhinoBatSpark.PlanBands).
        // coop96: 巴克's 速射 guns (12-25): their own pace and loose shot (each pellet its own way, the two Uzis in turn), eleven motions and bursts by names an older peer
        // does not have (gorilla-*-draw, -empty, -both, -air-down, -kick-walk; origin-, ts12-, uzi-, six-fire ...), one more ChargeBurst, and a burst says how far down the floor is.
        // coop97: the heroes' motions drawn again (12-25): falls, back hops, blows and K have other pictures, more of them, than an older copy would look up.
        // coop98: a dropped guest comes back by itself (Lobby.inGame, addresses and port: where to try, and whether the party
        // is still in its run) and may take its seat back from a silent old connection; moves are learned in the middle of a
        // fight (an older host refuses those, an older guest would never ask). Typed talk (!say, !line, !lines): an older host would drop it.
        // coop99: 巴克's 科学重炮 is a four-tube rocket launcher (12-26): pictures and bursts by names an older peer does not have (gorilla-quad-*,
        // shot-rocket, quad-*, rocket-wake).
        // coop100: a seat records its own 搓招 (12-26): the request carries the 搓招 itself (SkillCommandCatalog.Code), up to four directions,
        // where an older host reads an entry of its list.
        // coop101: a move can be forgotten (GrowthAction.Forget), 长按 J charges slower with a rest after it, a run out of a fight
        // speeds up once more, and the same key takes an armour or a spirit off (12-27).
        // coop102: gear's 攻击力 is on every hit, 近战 means K, 近战技 and 体术, what a piece deals itself grows, and the small 挂钩 are
        // twice what they were (12-28): an older peer's gear page would show other numbers than the host plays by.
        // coop103: 36 sounds more, sent by number (12-28), one of them hushed by a message of its own kind (GameAudio.Hush), and bursts and frames
        // by names an older peer does not have (storm-*, trip-string, paper-scraps, paper-doll).
        // coop104: 脱战疾跑 and 雅美's three calls are drawn in clips of their own (<hero>-sprint, giraffe-call-*), 披挂腿 and 铁山靠 in bursts
        // buck-heel and buck-shoulder: a machine without them would draw the hero in his last picture
        // coop105: 107 pieces and five sets (12-28): 随从 for 共生, 架挡 for 铁闸, 誓约 gone, six new pieces; an older peer has no name or picture
        // for them. A charge sent as 2 is a loaded shot that waits (ChargeFeedback.Kept).
        // coop106: every move's hits grow with its own school (主创 12-28 「改掉」); an older host would reckon 35 moves by the one before.
        // coop107: the ladder out of a won boss room hangs in it (12-29): the host says where (world.phase), a hero takes it with E, and
        // maze.lift says it climbs that one. An older guest would see no ladder and walk to the far door, which no longer leads out.
        // coop108: the story is acted in the rooms (12-30): world.phase carries a row of a scene ("1-1#14") instead of a card, a
        // seat can ask to skip the scene (world.story -2), and a guest without the scenes would stand in front of nothing
        // coop109: 首领宝箱 (12-30): the voyage carries the chapter's 表现 (chapterRun) and chests that stand in a won room, drawn by pictures an
        // older peer does not have (boss-chest-*); an older host would drop none and hang the ladder at once
        const string Rules = "school-exit-coop109";   // Host-authoritative maze rooms (seed in the voyage), door votes, room keys and wave order.
        const int MaxPacket = 512 * 1024;
        internal static string Version => Compatibility;
        static string Compatibility => Rules + "/" + Application.version;
        static string OfferedVersion
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (LanSessionProbe.Mismatch) return "incompatible-test-version";
#endif
                return Compatibility;
            }
        }
        [Serializable] sealed class Hello { public string version, playerId, publicKey, name; public int camp; }
        [Serializable] sealed class Lobby { public LanSlot[] slots; public int epoch; public bool locked, developerSwitch, developerStudy, inGame; public string[] addresses; public int port; }
        [Serializable] sealed class Opening { public Lobby lobby; public string progress; }

        static LanSession self;
        sealed class Pending { public Hello hello; public string challenge, rejection; public float deadline, seatAt; }
        readonly Dictionary<ulong,Pending> pending = new();
        readonly Dictionary<ulong,float> lastOffer = new();
        int attempts;
        bool retryPending;
        float nextRetry, handshakeDeadline, nextRequest;
        static readonly List<LanSlot> roster = new();
        static readonly Dictionary<ulong, LanSlot> peers = new();
        readonly LanDiscovery discovery = new();
        NetworkManager net;
        UnityTransport transport;
        ushort port;
        bool reserved, hostDeveloperSwitch, hostDeveloperStudy;
        internal static bool DeveloperStudyLobby => self && Active && (IsHost ? DeveloperSkillAccess.Enabled : self.hostDeveloperStudy);
        string lastIp, lastName;
        ushort lastPort;

        public static bool Active { get; private set; }
        public static bool IsHost { get; private set; }
        public static bool Connecting { get; private set; }
        public static bool InGame { get; private set; }
        public static int LocalSeat { get; private set; } = -1;
        public static int RoomEpoch { get; set; }
        public static string Status { get; private set; } = "";
        public static LanSlot[] Slots => roster.ToArray();
        public static LanRoom[] Discovered => self ? self.discovery.Rooms : Array.Empty<LanRoom>();
        /// Where guests can reach this room, for the room page: this machine's real cards, best first.
        public static string[] LocalAddresses => IsHost && HostSockets.Listening.Length > 0
            ? HostSockets.Listening.Intersect(realAddresses ??= LanDiscovery.LocalAddresses(real: true)).DefaultIfEmpty(HostSockets.Listening[0]).ToArray()
            : realAddresses ??= LanDiscovery.LocalAddresses(real: true);
        static string[] realAddresses;
        public static bool CanReconnect => self && self.lastIp != null && !Active && !Connecting && (!self.net || (!self.net.IsListening && !self.net.ShutdownInProgress));
        public static bool RosterLocked => Active && self && self.reserved;
        static bool EnoughPlayers => roster.Count(s => s.online) >= (RosterLocked ? 1 : 2);
        static bool RosterReady => EnoughPlayers && roster.All(s => !s.online || (s.ready && ValidCharacter(s.character)))
            && UniqueCharacters(roster);
        public static bool CanStart => IsHost && Active && !InGame && RosterReady;

        static string RoomStatus() => !EnoughPlayers ? "等队友" : !RosterReady ? "等选角"
            : IsHost ? "可以出发" : "等房主出发";

        /// Nothing but whom the room waits for, which the room page says on its button.
        internal static bool RoutineStatus => Active && Status == RoomStatus();

        internal static void ClearLobbyStatus()
        {
            if (!Active && !Connecting) Status = "";
        }
        public static event Action<int,string,string> Message;
        public static event Action Started, Changed;

        public static string LocalPlayerId => LanIdentity.Id;

        internal static bool ValidCharacter(int character) => character >= 0 && character < CharacterDef.Roster.Count;
        static bool UniqueCharacters(IEnumerable<LanSlot> slots)
        {
            var chosen = new HashSet<int>();
            return slots.All(s => s.character == -1 || (ValidCharacter(s.character) && chosen.Add(s.character)));
        }

        static bool ValidId(string id) => !string.IsNullOrEmpty(id) && id.Length <= 64
            && id.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');
        static string NameOf(string name)
        {
            string clean = new string((name ?? "").Where(c => !char.IsControl(c) && c != '<' && c != '>').Take(24).ToArray()).Trim();
            return clean.Length == 0 ? "玩家" : clean;
        }

        static LanSession Get()
        {
            if (self) return self;
            var go = new GameObject("LAN Session");
            DontDestroyOnLoad(go);
            self = go.AddComponent<LanSession>();
            Application.runInBackground = true;
            return self;
        }

        void SetupTransport()
        {
            if (net) return;
            var go = new GameObject("LAN Netcode");
            DontDestroyOnLoad(go);
            transport = go.AddComponent<UnityTransport>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LanSimulatedDriver.Configure();
#endif
            LanDriver.Install();
            transport.DisconnectTimeoutMS = 10000;
            transport.ConnectTimeoutMS = 800;
            transport.MaxConnectAttempts = 6;
            transport.MaxSendQueueSize = 2 * 1024 * 1024;
            // Packets one look at the network can take in. A machine that stands still for a second (a room loads, the save is
            // written) finds a second's worth of every guest's moves and receipts waiting; with the default 128 the transport
            // said "Receive queue is full" three times in the lead's co-op game of 2026-12-25.
            transport.MaxPacketQueueSize = 512;
            net = go.AddComponent<NetworkManager>();
            net.NetworkConfig = new NetworkConfig {
                NetworkTransport = transport, EnableSceneManagement = false, ForceSamePrefabs = false,
                ConnectionApproval = true, TickRate = 30
            };
            net.ConnectionApprovalCallback = Approve;
            net.OnClientConnectedCallback += Connected;
            net.OnClientDisconnectCallback += Disconnected;
            net.OnTransportFailure += FailedTransport;
        }

        static bool Say(string msg) { Status = msg; Changed?.Invoke(); return false; }
        bool Idle()
        {
            SetupTransport();
            return !Active && !Connecting && !net.IsListening && !net.ShutdownInProgress;
        }

        public static void Discover() => Get().discovery.Browse();
        internal static void StopDiscovery() { if (self) self.discovery.StopBrowsing(); }

        public static bool Host(string name, LanSlot[] savedSlots = null, ushort port = 7777)
        {
            var s = Get();
            if (port == 0 || !s.Idle()) return Say("先离开房间");
            realAddresses = null;
            var seats = new List<LanSlot>();
            if (savedSlots != null && savedSlots.Length > 0)
            {
                foreach (var old in savedSlots)
                {
                    if (old == null || old.seat < 0 || old.seat > 3 || old.character < 0 || old.character > 3 ||
                        !ValidId(old.playerId) || seats.Any(r => r.seat == old.seat || r.character == old.character || r.playerId == old.playerId))
                        return Say("存档席位无效");
                    seats.Add(new LanSlot { seat = old.seat, character = old.character, playerId = old.playerId, name = NameOf(old.name) });
                }
                if (!seats.Any(r => r.seat == 0 && r.playerId == LocalPlayerId)) return Say("不是你的存档");
            }
            else seats.Add(new LanSlot { seat = 0, playerId = LocalPlayerId });
            roster.Clear(); peers.Clear(); roster.AddRange(seats.OrderBy(r => r.seat));
            var host = roster[0]; host.online = true; host.ready = ValidCharacter(host.character); host.name = NameOf(name);
            s.reserved = savedSlots != null && savedSlots.Length > 0;
            s.port = port;
            s.transport.SetConnectionData("127.0.0.1",port,"0.0.0.0");
            s.net.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Hello {version=OfferedVersion, playerId=LocalPlayerId, publicKey=LanIdentity.PublicKey, name=host.name, camp=CampLevels.Level}));
            IsHost = Active = true; Connecting = InGame = false; LocalSeat = 0; RoomEpoch = 0;
            peers[NetworkManager.ServerClientId] = host;
            try
            {
                if (!s.net.StartHost()) return s.End("开房失败：端口被占用");
                s.Register();
            }
            catch (Exception ex) { return s.End("开房失败：" + ex.Message); }
            Log("room open, " + (s.reserved ? "going on from a save" : "new"));
            s.NoteSeats(); Status = RoomStatus(); Changed?.Invoke(); return true;
        }

        public static bool Join(string ipv4, string name, ushort port = 7777)
        {
            var s = Get();
            if (port == 0 || !IPAddress.TryParse((ipv4 ?? "").Trim(),out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                return Say("输入房主 IP");
            if (!s.Idle()) return Say("稍后重试");
            s.lastIp = ip.ToString(); s.lastName = NameOf(name); s.lastPort = port;
            s.FindWays();
            s.attempts = 0;
            return s.BeginClient();
        }

        bool BeginClient()
        {
            attempts++; retryPending=false; handshakeDeadline=Time.realtimeSinceStartup+15; nextRequest=0;
            roster.Clear(); peers.Clear(); IsHost = Active = InGame = false; Connecting = true; LocalSeat = -1; RoomEpoch = 0;
            string to = ways[(attempts - 1) % ways.Count];
            transport.MaxConnectAttempts = ways.Count > 1 ? 3 : 6;   // another address is worth more than a longer wait on this one
            transport.SetConnectionData(to,lastPort);
            net.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Hello {version=OfferedVersion, playerId=LocalPlayerId, publicKey=LanIdentity.PublicKey, name=lastName, camp=CampLevels.Level}));
            Status = $"连接 {to}（{attempts}/{Tries}）";
            Log($"connecting to {to}:{lastPort}, attempt {attempts} of {Tries}");
            try
            {
                if (!net.StartClient()) return End("无法连接");
                Register();
            }
            catch (Exception ex) { return End("连接失败：" + ex.Message); }
            Changed?.Invoke(); return true;
        }

        void RetryOrFail(string reason)
        {
            if (retryPending) return;
            if (attempts >= Tries) { End(WhyNoAnswer(reason)); return; }
            retryPending = true;
            nextRetry = Time.realtimeSinceStartup + attempts * 0.5f;
            handshakeDeadline = nextRetry + 8;
            if (net && net.IsListening && !net.ShutdownInProgress) net.Shutdown();
            Say(reason + "，重试中");
            Log("no luck: " + reason + ", trying again");
        }

        public static bool Reconnect() => self && self.lastIp != null && Join(self.lastIp,self.lastName,self.lastPort);
        void Register() => net.CustomMessagingManager.RegisterNamedMessageHandler(Channel, Incoming);

        void Approve(NetworkManager.ConnectionApprovalRequest req, NetworkManager.ConnectionApprovalResponse reply)
        {
            reply.CreatePlayerObject = false; reply.Pending = false;
            if (req.ClientNetworkId == NetworkManager.ServerClientId) { reply.Approved = true; return; }
            Hello h = null;
            if (req.Payload != null && req.Payload.Length <= 800)
                try { h = JsonUtility.FromJson<Hello>(Encoding.UTF8.GetString(req.Payload)); } catch (ArgumentException) { }
            if (pending.Count >= 8) { reply.Reason = "房间忙，稍后重试"; return; }
            string reject;
            if (h == null || h.version != Compatibility) reject = "版本不同：房主是 " + Application.version + " 版，两边要用同一个包";
            else if (!LanIdentity.Identify(h.publicKey,out string id) || id != h.playerId) reject = "身份验证失败";
            else reject = Refusal(h.playerId);
            if (reject != null) Log($"refused {(h == null ? "somebody" : NameOf(h.name))}: {reject}");
            // NGO closes immediately after a negative approval; its optional reason can be lost on a busy LAN.
            // Accept the transport only, then send the refusal reliably before the client shuts it down.
            pending[req.ClientNetworkId] = new Pending { hello=h, rejection=reject, challenge=reject==null ? LanIdentity.Challenge() : null,
                deadline=Time.realtimeSinceStartup+12 };
            reply.Approved = true;
        }

        string Refusal(string id)
        {
            var slot = roster.Find(r => r.playerId == id);
            if (slot != null && slot.online && !Silent(slot)) return "已在房内";
            if (LanProgress.HasLeft(id)) return "这一局已退出，队伍回营地后才能加入";
            if (LanWorld.Falling) return "队伍正在回营地，稍后再加入";
            if (slot == null && (InGame || reserved)) return "阵容已锁定";
            return slot == null && roster.Count >= 4 ? "房间满了，最多四人" : null;
        }

        void Connected(ulong peer)
        {
            if (IsHost) { Offer(peer); return; }
            if (Connecting)
            {
                handshakeDeadline=Time.realtimeSinceStartup+12;
                Say("验证席位");
            }
        }

        // Custom messages can arrive before the client finishes NGO's connection-approved callback.
        // The client requests its offer until it receives its roster; repeated requests are safe.
        void Offer(ulong peer)
        {
            if (peer == NetworkManager.ServerClientId) return;
            float now = Time.realtimeSinceStartup;
            if (lastOffer.TryGetValue(peer,out var last) && now-last < 0.5f) return;
            lastOffer[peer] = now;
            if (pending.TryGetValue(peer,out var p))
            {
                if (p.rejection != null) Wire(peer,"!denied",p.rejection,true);
                else Wire(peer,"!challenge",p.challenge,true);
            }
            else if (peers.ContainsKey(peer))
            {
                Wire(peer,"!roster",JsonUtility.ToJson(Snapshot()),true);
                SendChatSoFar(peer);
                if (InGame) SendOpening(peer);
            }
        }

        void Admit(ulong peer,string proof)
        {
            if (!pending.TryGetValue(peer,out var p) || p.rejection != null) return;
            if (!LanIdentity.Verify(p.hello.publicKey,p.challenge,proof))
            { p.rejection = "签名验证失败"; Wire(peer,"!denied",p.rejection,true); return; }
            string rejection = Refusal(p.hello.playerId);
            if (rejection != null) { p.rejection = rejection; Wire(peer,"!denied",rejection,true); return; }
            if (TakesOver(p)) return;   // its old connection goes first
            Seat(peer,p);
        }

        void Seat(ulong peer,Pending p)
        {
            pending.Remove(peer);
            var slot = roster.Find(r => r.playerId == p.hello.playerId);
            if (slot == null)
            {
                slot = new LanSlot { seat = Enumerable.Range(1,3).First(i => roster.All(r => r.seat != i)),
                    playerId = p.hello.playerId };
                roster.Add(slot); roster.Sort((a,b) => a.seat.CompareTo(b.seat));
            }
            slot.name = NameOf(p.hello.name); slot.online = true; slot.ready = InGame;
            slot.camp = Mathf.Clamp(p.hello.camp, 1, CampLevels.Max);
            peers[peer] = slot; heard[peer] = Time.realtimeSinceStartup;
            NoteSeats(from: CameFrom(peer)); Publish(); SendChatSoFar(peer); if (InGame) SendOpening(peer);
        }

        void Disconnected(ulong peer)
        {
            if (!Active && !Connecting) return;
            if (!IsHost)
            {
                string detail=net.DisconnectReason;
                string reason = DisconnectMessage(detail);
                Log($"disconnected: {reason} ({(string.IsNullOrEmpty(detail) ? "no word from the transport" : detail)})");
                if (rejoining) RejoinFailed(reason);
                else if (Connecting) RetryOrFail(reason);
                else if (InGame) BeginRejoin(reason);
                else End(reason);
                return;
            }
            if (peer == NetworkManager.ServerClientId) { End("房间已关闭"); return; }
            pending.Remove(peer); lastOffer.Remove(peer); chatAsked.Remove(peer);
            heard.Remove(peer);
            if (!peers.Remove(peer,out var slot)) return;
            slot.online = slot.ready = false;
            NoteSeats(DisconnectMessage(net.DisconnectReason));
            if (!InGame && !reserved) roster.Remove(slot);
            Publish();
        }

        static string DisconnectMessage(string detail)
        {
            if (string.Equals(detail, "Disconnected due to host shutting down.", StringComparison.OrdinalIgnoreCase))
                return HostClosed;
            if (detail != null && (detail.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0
                || detail.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0))
                return "连接超时";
            return string.IsNullOrEmpty(detail) || detail.StartsWith("[", StringComparison.Ordinal)
                ? "连接中断" : detail;
        }

        void FailedTransport()
        {
            Log("the transport failed");
            if (rejoining) RejoinFailed("网络中断");
            else if (InGame && !IsHost) BeginRejoin("网络中断");
            else if (Active || Connecting) End("网络中断");
        }

        public static bool Configure(int character)
        {
            if (!Active || InGame || RosterLocked || !ValidCharacter(character) || !self) return false;
            if (roster.Any(r => r.character == character && r.seat != LocalSeat)) return Say("角色已被选");
            if (IsHost) return self.SetCharacter(roster[0],character);
            self.Wire(NetworkManager.ServerClientId,"!char",character.ToString(),true); return true;
        }

        bool SetCharacter(LanSlot slot,int character)
        {
            if (InGame || reserved || !ValidCharacter(character) || roster.Any(r => r.seat != slot.seat && r.character == character)) return false;
            if (slot.character != character) { slot.character = character; slot.ready = slot.seat == 0; }
            Publish(); return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static bool TryDeveloperCharacter(int seat, int character, out string reason)
        {
            reason = "先进战役";
            if (!InGame || !ValidCharacter(character)) return false;
            var slot = roster.Find(s => s.seat == seat && s.online);
            if (slot == null) return false;
            if (roster.Any(s => s.seat != seat && s.character == character))
            { reason = "角色已被选"; return false; }
            if (slot.character == character) { reason = "已是这个角色"; return false; }
            if (!IsHost)
            {
                if (seat != LocalSeat) return false;
                if (!self.hostDeveloperSwitch) { reason = "角色已锁定"; return false; }
                self.Wire(NetworkManager.ServerClientId,"!dev-char",character.ToString(),true);
                reason = "等房主确认"; return true;
            }
            var actor = LanWorld.ForSeat(seat);
            if (!actor || actor.CharIndex != slot.character) { reason = "同步中"; return false; }
            if (actor.State != PlayerState.Free) { reason = "站定再换"; return false; }
            if (!LanProgress.ChangeCharacter(seat, character))
            { reason = LanProgress.LastError ?? "保存失败"; return false; }
            actor.ApplyDeveloperCharacter(character);
            slot.character = character;
            self.Publish();
            reason = "已切换到" + CharacterDef.Roster[character].displayName;
            return true;
        }
#endif

        public static bool Ready(bool ready)
        {
            if (!Active || InGame || (ready && !roster.Any(s => s.seat == LocalSeat && ValidCharacter(s.character)))) return false;
            if (IsHost) { roster[0].ready = ready; self.Publish(); }
            else self.Wire(NetworkManager.ServerClientId,"!ready",ready ? "1" : "0",true);
            return true;
        }

        public static bool StartGame()
        {
            if (!CanStart) return Say("至少两人，各选不同角色并准备");
            if (!LanProgress.LockRoster()) return Say("阵容保存失败");
            InGame = true; self.reserved = true; Status = "战役进行中";
            foreach (var peer in peers.Keys.ToArray()) if (peer != NetworkManager.ServerClientId) self.SendOpening(peer);
            Started?.Invoke(); Changed?.Invoke(); return true;
        }

        Lobby Snapshot() => new Lobby { slots = Slots, epoch = RoomEpoch, locked = reserved, developerSwitch = Debug.isDebugBuild || Application.isEditor,
            developerStudy=DeveloperSkillAccess.Enabled, inGame=InGame, addresses=LocalAddresses.Take(4).ToArray(), port=port };
        void Publish()
        {
            if (!InGame) Status = RoomStatus();
            var payload = JsonUtility.ToJson(Snapshot());
            foreach (var peer in peers.Keys.ToArray())
                if (peer != NetworkManager.ServerClientId && net.ConnectedClients.ContainsKey(peer)) Wire(peer,"!roster",payload,true);
            Changed?.Invoke();
        }

        void SendOpening(ulong peer) => Wire(peer,"!start",JsonUtility.ToJson(new Opening { lobby=Snapshot(),progress=LanProgress.MakeSnapshot() }),true);

        bool AcceptLobby(Lobby lobby)
        {
            if (lobby?.slots == null || lobby.slots.Length == 0 || lobby.slots.Length > 4) return false;
            var slots = lobby.slots;
            if (!slots.All(s => s != null && s.seat >= 0 && s.seat < 4 && ValidId(s.playerId)
                    && (ValidCharacter(s.character) || (s.character == -1 && !lobby.locked && !s.ready)))
                || slots.Select(s => s.seat).Distinct().Count() != slots.Length
                || slots.Select(s => s.playerId).Distinct().Count() != slots.Length
                || !slots.Any(s => s.seat == 0) || !slots.Any(s => s.playerId == LocalPlayerId)
                || !UniqueCharacters(slots)) return false;
            reserved = lobby.locked; hostDeveloperSwitch = lobby.developerSwitch;hostDeveloperStudy=lobby.developerStudy;
            roster.Clear(); roster.AddRange(lobby.slots);
            LocalSeat = roster.Find(r => r.playerId == LocalPlayerId).seat;
            Connecting = false; Active = true;
            KeepWays(lobby);
            NoteSeats();
            return true;
        }

        void Incoming(ulong peer, FastBufferReader reader)
        {
            int n = reader.Length - reader.Position;
            if (n < 2 || n > MaxPacket) return;
            byte[] bytes = new byte[n];
            reader.ReadBytesSafe(ref bytes,n);
            bytes = Unpack(bytes);
            if (bytes == null) return;
            int split = Array.IndexOf(bytes,(byte)'\n');
            if (split < 1 || split > 64) return;
            string kind = Encoding.ASCII.GetString(bytes,0,split);
            string payload = Encoding.UTF8.GetString(bytes,split+1,bytes.Length-split-1);
            if ((!IsHost && peer != NetworkManager.ServerClientId) || retryPending) return;
            heard[peer] = Time.realtimeSinceStartup;
            if (!IsHost && kind == "!denied" && (Connecting || rejoining))
            {
                Log("the host refused: " + payload);
                if (rejoining) RejoinRefused(payload); else End(payload);
                return;
            }
            if (IsHost && kind == "!hello") { Offer(peer); return; }
            if (IsHost && kind == "!proof") { Admit(peer,payload); return; }
            if (!IsHost && (Connecting || rejoining) && kind == "!challenge" && payload.Length == 44)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (LanSessionProbe.WrongProof) payload = LanIdentity.Challenge();
#endif
                if (Status != "验证席位") Say("验证席位");
                Wire(NetworkManager.ServerClientId,"!proof",LanIdentity.Sign(payload),true); return;
            }
            if (kind[0] != '!')
            {
                if (!InGame || rejoining) return;
                if (IsHost) { if (peers.TryGetValue(peer,out var sender)) Message?.Invoke(sender.seat,kind,payload); }
                else Message?.Invoke(0,kind,payload);
                return;
            }
            if (IsHost)
            {
                if (!peers.TryGetValue(peer,out var sender) || peer == NetworkManager.ServerClientId) return;
                if (kind == "!say") { ChatFrom(peer, sender, payload); return; }
                if (InGame)
                {
                    if (kind == "!leave") { SeatLeaves(peer, sender); return; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (kind == "!dev-char" && int.TryParse(payload,out int role))
                    {
                        TryDeveloperCharacter(sender.seat, role, out var result);
                        Wire(peer,"!info",result,true);
                    }
#endif
                    return;
                }
                if (kind == "!char" && int.TryParse(payload,out int ch))
                {
                    if (!SetCharacter(sender,ch))
                    {
                        // Both messages use the ordered reliable channel. Refresh the roster before
                        // the rejection so its generic status cannot erase the reason in the same frame.
                        Publish();
                        Wire(peer,"!info","角色已被选",true);
                    }
                }
                else if (kind == "!ready") { sender.ready = payload == "1" && ValidCharacter(sender.character); Publish(); }
            }
            else if (kind == "!roster")
            {
                var lobby = JsonUtility.FromJson<Lobby>(payload);
                if (AcceptLobby(lobby))
                {
                    if (rejoining && !lobby.inGame) RejoinedLobby();
                    if (!InGame) Status = RoomStatus();
                    Changed?.Invoke();
                }
            }
            else if (kind == "!start" && (!InGame || rejoining))
            {
                Opening open = JsonUtility.FromJson<Opening>(payload);
                if (open?.lobby == null || !open.lobby.locked || !AcceptLobby(open.lobby)) return;
                RoomEpoch = open.lobby.epoch; InGame = true;
                LanProgress.ApplySnapshot(open.progress); Status = "战役进行中";
                if (rejoining) Rejoined();
                Remember();
                Started?.Invoke(); Changed?.Invoke();
            }
            else if (kind == "!info") Say(payload);
            else if (kind == "!line" && Active) LanChat.GuestHears(payload);
            else if (kind == "!lines" && Active) LanChat.TakeRecent(payload);
        }

        /// The longest message that still goes out in one unreliable packet (Netcode takes 1296 bytes with its headers).
        const int OnePacket = 1200;
        const int WorthPacking = 600;
        const byte Deflated = 1;   // the first byte of a deflated message; a kind never starts with it

        /// A message as it travels: its kind, a line break, its payload; deflated when it is long. The
        /// snapshots of heroes and enemies are such messages: JSON of 1000 bytes and more, under half of that deflated. They
        /// must go unreliably, because reliable ones queue up behind each other: a guest on a slow network would draw an
        /// ever older room, and once 2 MB wait the transport drops what comes next ("Couldn't add payload … to reliable send queue").
        static byte[] Pack(string kind,string payload)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(kind + "\n" + payload);
            if (bytes.Length > MaxPacket) { Debug.LogWarning("LAN message exceeds limit: " + kind); return null; }
            if (bytes.Length <= WorthPacking) return bytes;
            using var packed = new MemoryStream(bytes.Length / 2);
            packed.WriteByte(Deflated);
            using (var deflate = new DeflateStream(packed,System.IO.Compression.CompressionLevel.Fastest,true)) deflate.Write(bytes,0,bytes.Length);
            return packed.ToArray();
        }

        /// The message as Pack got it, or null when it is broken or longer than a message may be.
        static byte[] Unpack(byte[] bytes)
        {
            if (bytes[0] != Deflated) return bytes;
            try
            {
                using var deflate = new DeflateStream(new MemoryStream(bytes,1,bytes.Length - 1),CompressionMode.Decompress);
                using var plain = new MemoryStream(bytes.Length * 4);
                var part = new byte[4096];
                for (int n; (n = deflate.Read(part,0,part.Length)) > 0;)
                {
                    if (plain.Length + n > MaxPacket) return null;
                    plain.Write(part,0,n);
                }
                return plain.ToArray();
            }
            catch (Exception e) when (e is InvalidDataException or IOException) { return null; }
        }

        void Wire(ulong peer,string kind,string payload,bool reliable) => Wire(peer,Pack(kind,payload),reliable);
        void Wire(ulong peer,byte[] bytes,bool reliable)
        {
            if (bytes == null || !net || !net.IsListening || net.ShutdownInProgress || net.CustomMessagingManager == null) return;
            using var writer = new FastBufferWriter(bytes.Length,Allocator.Temp);
            writer.WriteBytesSafe(bytes);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!reliable) { TestLongest = Math.Max(TestLongest,bytes.Length); if (bytes.Length > OnePacket) TestTooLong++; }
#endif
            reliable |= bytes.Length > OnePacket;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (reliable) TestReliable += bytes.Length; else TestLoose += bytes.Length;
#endif
            net.CustomMessagingManager.SendNamedMessage(Channel,peer,writer,
                reliable ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.Unreliable);
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Bytes sent so far, to all peers together: those that must arrive, and those that may be lost.
        internal static long TestReliable, TestLoose;
        /// The longest message that may be lost, as it travels, and how many were too long for one packet and had to arrive after all.
        internal static int TestLongest, TestTooLong;
#endif

        static bool PublicKind(string kind) => !string.IsNullOrEmpty(kind) && kind.Length <= 64 && kind[0] != '!' && !kind.Contains("\n");
        public static void SendHost(string kind,string payload,bool reliable=true)
        {
            if (!Active || !InGame || Rejoining || !PublicKind(kind)) return;
            if (IsHost) Message?.Invoke(0,kind,payload);
            else self.Wire(NetworkManager.ServerClientId,kind,payload,reliable);
        }
        public static void Broadcast(string kind,string payload,bool reliable=true)
        {
            if (!IsHost || !Active || !InGame || !PublicKind(kind)) return;
            byte[] bytes = null;   // packed once for all of them
            foreach (var peer in peers.Keys)
                if (peer != NetworkManager.ServerClientId && self.net.ConnectedClients.ContainsKey(peer)) self.Wire(peer,bytes ??= Pack(kind,payload),reliable);
        }
        public static void SendSeat(int seat,string kind,string payload,bool reliable=true)
        {
            if (!IsHost || !Active || !InGame || !PublicKind(kind)) return;
            if (seat==0) { Message?.Invoke(0,kind,payload); return; }
            foreach (var entry in peers)
                if (entry.Value.seat==seat && self.net.ConnectedClients.ContainsKey(entry.Key)) { self.Wire(entry.Key,kind,payload,reliable); return; }
        }

        /// Out by this player's own choice. A guest in a game tells the host, which is not the same as dropping out
        /// (LanProgress.SeatLeft); the message goes out before the transport closes.
        public static void Leave()
        {
            if (!self || !(Active || Connecting || IsHost)) return;
            if (!IsHost && InGame && !self.rejoining)
            {
                self.Wire(NetworkManager.ServerClientId,"!leave","",true);
                Forget();   // left by its own choice: there is no way back into this run
            }
            Log(IsHost ? "closing the room" : "leaving");
            self.End("已离开");
        }

        void SeatLeaves(ulong peer, LanSlot slot)
        {
            peers.Remove(peer); lastOffer.Remove(peer); heard.Remove(peer);
            slot.online = slot.ready = false;
            NoteSeats("自己退出", left: true);
            LanProgress.SeatLeft(slot.seat);
            Publish();
        }
        bool End(string reason)
        {
            bool hadGame = InGame || Active || IsHost;
            IsHost = Active = InGame = Connecting = false; RoomEpoch = 0; LocalSeat = -1;
            retryPending=false; pending.Clear(); lastOffer.Clear(); peers.Clear(); roster.Clear(); heard.Clear(); seats.Clear();
            StopRejoin();
            if (net && net.IsListening && !net.ShutdownInProgress) net.Shutdown();
            if (hadGame) LanProgress.Leave();
            if (!string.IsNullOrEmpty(reason)) Log("session over: " + reason);
            return Say(reason);
        }

        void Update()
        {
            float now=Time.realtimeSinceStartup;
            if (Connecting)
            {
                if (retryPending)
                {
                    if (now>=nextRetry && !net.IsListening && !net.ShutdownInProgress) BeginClient();
                    else if (now>=handshakeDeadline) End("稍后重试");
                }
                else if (now>=handshakeDeadline) RetryOrFail("连接超时");
                else if (net.IsConnectedClient && now>=nextRequest)
                {
                    nextRequest=now+1;
                    Wire(NetworkManager.ServerClientId,"!hello","",true);
                }
            }
            if (rejoining) TickRejoin(now);
            bool serving = IsHost && Active && roster.Count != 0;
            if (serving) SeatTakeovers(now);
            if (serving && pending.Count != 0)
            {
                foreach (var entry in pending.ToArray())
                    if (Time.realtimeSinceStartup >= entry.Value.deadline)
                    {
                        pending.Remove(entry.Key);
                        net.DisconnectClient(entry.Key,"验证超时");
                    }
            }
            discovery.Poll(serving ? new LanRoom { name=roster[0].name,players=roster.Count(s=>s.online),port=port,inGame=InGame,
                host=ShortId(LocalPlayerId),version=Compatibility,addresses=HostSockets.Listening.Take(4).ToArray() } : null);
        }
        void OnDestroy() { discovery.Dispose(); if (self == this) self = null; }
    }
}
