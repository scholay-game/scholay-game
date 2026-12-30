using System;
using UnityEngine;

namespace ScholayGame
{
    /// 挑战房 (第 7 阶段 7e): the room's rule (ChallengeRules), watched while the party fights, and what missing it costs:
    /// the room's crate one colour lower (LevelDirector.RoomCrateDown), nothing else (「失败不会死，只是箱子降一档」).
    /// - 限时清怪: the waves cleared within ChallengeRules.TimeLimit seconds of the first one.
    /// - 无伤: a hero that takes a hit has missed it.
    /// - 守住仪器: an instrument stands in the middle of the room; enemies beside it break it bit by bit.
    /// - 只准近战 / 只准远程: a hero whose plain attack of the other kind lands has missed it (skills, summons don't count).
    /// - 撑过三波: a wave of mobs more before the elites; anyone going down misses it.
    /// 无伤 and 只准… are each hero's own (co-op: each seat its own crate, lowered by its own result); the other three are the
    /// party's. The one player or the co-op host judges and shares it (room.challenge); guests show what the host says.
    public sealed class ChallengeRoom : MonoBehaviour
    {
        internal static ChallengeRoom Current { get; private set; }

        internal ChallengeRule Rule { get; private set; }
        internal string Cell { get; private set; }
        /// Waves the room fights: one more for 撑过三波.
        internal int Waves => Rule == ChallengeRule.ThreeWaves ? 3 : 2;

        LevelDirector level;

        // what the judge saw (shared with the guests)
        float elapsed;              // seconds since the first wave
        float device = 1f;          // 守住仪器: what is left of the instrument
        int seatsFailed;            // a bit per seat that missed it on its own (solo: bit 0)
        bool partyFailed, done;
        float heardAt = -1f;        // a guest: when the host's last word came

        // 守住仪器's instrument (placed by the judge; guests see it through LanVisual)
        SpriteRenderer deviceArt;
        float deviceX, deviceDepth, deviceWidth;
        bool draining;

        // this machine's own short notice under the line (a hero's own miss is not every player's banner)
        string notice;
        float noticeLeft, resultLeft = -1f;
        bool myMissShown;

        float shareIn;
        bool dirty = true;

        internal static bool Judges => !LanSession.Active || LanSession.IsHost;
        static int MySeat => LanSession.Active ? LanSession.LocalSeat : 0;

        internal const int PartyBit = 1 << 8;

        /// A 挑战房 the party walked into (not cleared before): its rule, watched on this machine.
        internal static ChallengeRoom Attach(LevelDirector level, string cell, ChallengeRule rule)
        {
            var c = new GameObject("Challenge room").AddComponent<ChallengeRoom>();
            c.level = level; c.Cell = cell; c.Rule = rule;
            Current = c;
            if (Judges)
            {
                var s = CampaignState.Current;
                if (!s.roomWon) s.challengeMissed = 0;
                c.seatsFailed = s.challengeMissed & (PartyBit - 1);   // won before the game was left: who missed it stays so
                c.partyFailed = (s.challengeMissed & PartyBit) != 0;
            }
            if (rule == ChallengeRule.Guard && Judges) c.PlaceDevice();
            Debug.Log($"[Rooms] challenge room {cell}: {rule}");
            return c;
        }

        /// Missed by `seat` (-1: the one player), on its own or with the party.
        internal bool Failed(int seat)
        {
            if (seat < 0) seat = 0;
            return partyFailed || (seat < 8 && (seatsFailed & (1 << seat)) != 0);
        }

        internal bool PartyFailed => partyFailed;
        internal bool Done => done;
        internal float Elapsed => elapsed;
        internal float Device => device;
        internal Vector2 DeviceSpot => new Vector2(deviceX, deviceDepth);
        /// This machine's own notice under the line while it shows (a hero's own miss in co-op), else null.
        internal string NoticeLine => noticeLeft > 0f && !string.IsNullOrEmpty(notice) ? notice : null;

        void OnEnable()
        {
            CombatEvents.Hurt += OnHurt;
            CombatEvents.Hit += OnHit;
        }

        void OnDisable()
        {
            CombatEvents.Hurt -= OnHurt;
            CombatEvents.Hit -= OnHit;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        bool Fighting => level && level.Wave > 0 && !level.Cleared;
        /// The clock stands still while a story card shows, the game is paused or the ladder is still letting the party down.
        bool Held => LanMenu.SoloPaused || (level.Story && level.Story.Showing) || (level.Player && SkyLift.Holding(level.Player));

        int SeatOf(PlayerController h)
        {
            if (!h) return -1;
            if (LanSession.Active) return h.LanSeat;
            return h == level.Player ? 0 : -1;   // the computer teammates do not count for a hero's own rule
        }

        // ---------------------------------------------------------------- judging (solo, co-op host)
        void Update()
        {
            if (!level) return;
            if (noticeLeft > 0) noticeLeft -= Time.unscaledDeltaTime;
            if (resultLeft > 0) resultLeft -= Time.unscaledDeltaTime;
            if (!Judges) { GuestTick(); return; }
            if (Fighting && !Held)
            {
                elapsed += Time.deltaTime;
                switch (Rule)
                {
                    case ChallengeRule.Timed:
                        if (elapsed > ChallengeRules.TimeLimit) FailParty("超时了");
                        break;
                    case ChallengeRule.Guard:
                        TickDevice(Time.deltaTime);
                        break;
                    case ChallengeRule.ThreeWaves:
                        foreach (var h in level.Heroes)
                            if (h && h.gameObject.activeInHierarchy && h.State == PlayerState.Dead) { FailParty(h.Def.displayName + "倒下了"); break; }
                        break;
                }
            }
            else draining = false;
            if (deviceArt)
            {   // the instrument blinks red while something breaks it
                float pulse = draining ? .5f + .5f * Mathf.Sin(Time.unscaledTime * 18f) : 0f;
                deviceArt.color = device <= 0f ? Color.white : Color.Lerp(Color.white, new Color(1f, .45f, .4f), pulse);
            }
            if (!done && level.Cleared)
            {
                done = true; dirty = true; resultLeft = 8f;
                Debug.Log($"[Rooms] challenge {Rule} over in {elapsed:0.0} s: party {(partyFailed ? "missed" : "made")} it, seats missed {Convert.ToString(seatsFailed, 2)}, instrument {device:0.00}");
            }
            if (LanSession.Active) Share();
        }

        void OnHurt(HurtEvent e)
        {
            if (!Judges || Rule != ChallengeRule.NoHit || !Fighting || e.damage <= 0 || e.victim is not PlayerController h) return;
            FailSeat(SeatOf(h), h.Def.displayName + "挨打了");
        }

        void OnHit(HitEvent e)
        {
            if (!Judges || (Rule != ChallengeRule.MeleeOnly && Rule != ChallengeRule.RangedOnly) || !Fighting) return;
            if (e.attacker is not PlayerController h || e.target is not Enemy) return;
            bool melee = e.source == DamageSource.Melee, shot = e.source == DamageSource.Weapon || e.source == DamageSource.AirShot;
            if (Rule == ChallengeRule.MeleeOnly && shot) FailSeat(SeatOf(h), h.Def.displayName + "用了射击");
            else if (Rule == ChallengeRule.RangedOnly && melee) FailSeat(SeatOf(h), h.Def.displayName + "用了近身");
        }

        void FailSeat(int seat, string why)
        {
            if (seat < 0 || seat > 7 || done || Failed(seat)) return;
            seatsFailed |= 1 << seat;
            CampaignState.Current.challengeMissed |= 1 << seat;
            dirty = true;
            Debug.Log($"[Rooms] challenge {Rule}: seat {seat} missed it ({why})");
            // no words in play (the lead, 12-18): the sign at the top greys and shakes, and a denied sound
            if (!LanSession.Active) { Notice($"挑战没做到：{why} · 箱子降一档"); Missed(); }
            else if (seat == MySeat) { Notice($"挑战没做到：{why} · 你的箱子降一档"); myMissShown = true; Missed(); }
        }

        void FailParty(string why)
        {
            if (partyFailed || done) return;
            partyFailed = true;
            CampaignState.Current.challengeMissed |= PartyBit;
            dirty = true;
            myMissShown = true;
            Debug.Log($"[Rooms] challenge {Rule}: the party missed it ({why})");
            Notice($"挑战没做到：{why} · 箱子降一档");
            Missed();   // the guests grey their own sign as the host's note comes in (Hear)
        }

        /// What it would say, for the checks only: never drawn.
        void Notice(string words) { notice = words; noticeLeft = 3.5f; }

        float missShake;
        /// This machine's sign turns: it shakes for a moment as it greys, with the denied sound.
        void Missed() { missShake = .5f; GameAudio.Play(GameAudio.Cue.Denied); }

        // ---------------------------------------------------------------- 守住仪器
        /// Where 守住仪器's instrument stands (every machine: guests draw it from the host's picture).
        static Vector2 GuardSpot => new Vector2(LevelDirector.MidX, DepthBody.Stretch(1.5f));

        void PlaceDevice()
        {
            deviceX = GuardSpot.x;
            deviceDepth = GuardSpot.y;
            var root = new GameObject("Challenge instrument").transform;
            root.SetParent(transform);
            root.position = new Vector3(deviceX, DepthBody.ScreenY(deviceDepth), 0);
            deviceArt = WorldUtil.Rect(root, "art", Vector3.zero, new Vector2(.6f, 1f), Color.white, 0);
            deviceWidth = 1.2f * DepthBody.Scale(deviceDepth);   // waist-high beside a hero
            GameSprites.Use(deviceArt, "room-challenge-device", deviceWidth);
            deviceArt.transform.localPosition = Vector3.zero;   // the art stands on its bottom edge
            deviceArt.sortingOrder = DepthBody.Order(deviceDepth);
            LanVisual.Track(deviceArt);
        }

        void TickDevice(float dt)
        {
            draining = false;
            if (device <= 0f) return;
            float take = 0f;
            foreach (var e in Enemy.All)
                if (e && e.Alive && Mathf.Abs(e.X - deviceX) <= ChallengeRules.GuardReachX && Mathf.Abs(e.Depth - deviceDepth) <= ChallengeRules.GuardReachDepth)
                    take += e.isElite || e.isBoss ? 2f : 1f;
            if (take <= 0f) return;
            draining = true;
            device = Mathf.Max(0f, device - take * ChallengeRules.GuardDrain * dt);
            if (device > 0f) return;
            if (deviceArt) GameSprites.Use(deviceArt, "room-challenge-device-broken", deviceWidth * 80f / 90f);
            GameAudio.Play(GameAudio.Cue.ShieldBreak);
            FailParty("仪器被弄坏了");
        }

        /// Developer panel and checks: the instrument left at `left` (0 = broken now, as enemies beside it would).
        internal void DevDevice(float left)
        {
            if (!Judges || Rule != ChallengeRule.Guard || device <= 0f) return;
            dirty = true;
            if (left > 0f) { device = Mathf.Clamp01(left); return; }
            device = 0f;
            if (deviceArt) GameSprites.Use(deviceArt, "room-challenge-device-broken", deviceWidth * 80f / 90f);
            FailParty("仪器被弄坏了");
        }

        /// Developer panel and checks: the time limit runs out now (限时清怪).
        internal void DevTimeUp() { if (Judges && Rule == ChallengeRule.Timed) elapsed = ChallengeRules.TimeLimit + .01f; }

        // ---------------------------------------------------------------- co-op: the host's word, the guests' copy
        [Serializable]
        internal sealed class Note
        {
            public int epoch;
            public string cell;
            public int rule, seats;
            public float elapsed, device;
            public bool party, done;
        }

        void Share()
        {
            if (!LanSession.IsHost) return;
            if ((shareIn -= Time.unscaledDeltaTime) > 0f && !dirty) return;
            shareIn = Fighting ? .25f : 1f;
            dirty = false;
            LanWorld.ShareRoom("room.challenge", JsonUtility.ToJson(new Note
            {
                epoch = LanSession.RoomEpoch, cell = Cell, rule = (int)Rule, seats = seatsFailed,
                elapsed = elapsed, device = device, party = partyFailed, done = done,
            }));
        }

        /// A guest: the host's word about the room's challenge.
        internal static void Receive(string json)
        {
            var c = Current;
            if (!c || Judges) return;
            var n = JsonUtility.FromJson<Note>(json);
            if (n == null || n.epoch != LanSession.RoomEpoch || n.cell != c.Cell) return;
            c.Rule = (ChallengeRule)Mathf.Clamp(n.rule, 0, (int)ChallengeRule.ThreeWaves);
            c.elapsed = n.elapsed; c.device = n.device; c.seatsFailed = n.seats; c.partyFailed = n.party;
            c.heardAt = Time.unscaledTime;
            if (n.done && !c.done) { c.done = true; c.resultLeft = 8f; }
            if (!c.myMissShown && (n.seats & (1 << MySeat)) != 0)
            {
                c.myMissShown = true;
                c.Notice($"挑战没做到：{c.MissWords()} · 你的箱子降一档");
                c.Missed();
            }
            if (n.party && !c.myMissShown) { c.myMissShown = true; c.Notice("挑战没做到 · 箱子降一档"); c.Missed(); }
        }

        void GuestTick()
        {
            // between the host's words the clock runs on here
            if (heardAt >= 0f && Fighting && !done && !Held) elapsed += Time.deltaTime;
        }

        string MissWords() => Rule switch
        {
            ChallengeRule.NoHit => "挨打了",
            ChallengeRule.MeleeOnly => "用了射击",
            ChallengeRule.RangedOnly => "用了近身",
            _ => ChallengeRules.Short(Rule),
        };

        // ---------------------------------------------------------------- the room's state in words, and the sign at the top
        /// The room's state in words, for the checks and the developer panel only: nothing is written on screen in play
        /// (the lead, 12-18). Players see the rule's sign at the top (OnGUI).
        internal string StatusLine(out Color color)
        {
            color = new Color32(244, 236, 214, 255);
            bool missed = Failed(MySeat);
            if (done)
            {
                if (resultLeft <= 0f) return null;
                if (missed) { color = new Color32(255, 160, 140, 255); return "挑战没做到 · 箱子降一档"; }
                color = new Color32(170, 232, 160, 255);
                return "挑战完成 · 箱子照常";
            }
            string line = "挑战 · " + ChallengeRules.Short(Rule);
            switch (Rule)
            {
                case ChallengeRule.Timed:
                    float left = Mathf.Max(0f, ChallengeRules.TimeLimit - elapsed);
                    line += $" {Mathf.FloorToInt(left / 60f)}:{Mathf.FloorToInt(left % 60f):00}";
                    break;
                case ChallengeRule.Guard:
                    line += $" {Mathf.CeilToInt(device * 100f)}%";
                    break;
                case ChallengeRule.ThreeWaves:
                    if (level && level.Wave > 0) line += $" 第 {Mathf.Min(level.Wave, Waves)}/{Waves} 波";
                    break;
            }
            if (missed) { line += " · 没做到，箱子降一档"; color = new Color32(255, 160, 140, 255); }
            return line;
        }

        static Sprite[] signs;

        /// The rule's sign (the same picture as the one by the door) at the top of the screen instead of a line of words:
        /// - 限时清怪: the sign darkens from the top as the time runs out, and reddens in the last ten seconds;
        /// - 守住仪器: a short bar over the instrument (it already blinks red while something breaks it);
        /// - missed: grey, with a shake and the denied sound as it turns; made: bright for a moment once the room clears.
        void OnGUI()
        {
            if (!level || LanMenu.BlocksInput || LanMenu.SoloPaused || (level.Story && level.Story.Showing)) return;
            if (Event.current.type != EventType.Repaint) return;
            bool missed = Failed(MySeat);
            if (done && resultLeft <= 0f) return;
            signs ??= new Sprite[(int)ChallengeRule.ThreeWaves + 1];
            int r = (int)Rule;
            if (!signs[r]) signs[r] = GameSprites.Get(ChallengeRules.SignSprite(Rule));
            var sign = signs[r];
            if (!sign) return;
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            if (scale <= 0f) return;
            var old = GUI.matrix; var oldColor = GUI.color;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            if (missShake > 0f) missShake = Mathf.Max(0f, missShake - Time.unscaledDeltaTime);
            float h = 64f, w = h * sign.rect.width / sign.rect.height;
            float made = done && !missed ? 1f + .12f * Mathf.Sin(Mathf.Clamp01((8f - resultLeft) / .6f) * Mathf.PI) : 1f;
            var box = new Rect(1280f / 2f - w * made / 2f + 4f * Mathf.Sin(missShake * 60f) * missShake, 56f, w * made, h * made);
            float left = Rule == ChallengeRule.Timed && !done ? Mathf.Clamp01(1f - elapsed / ChallengeRules.TimeLimit) : 1f;
            Color tint = missed ? new Color(.55f, .55f, .55f, .85f)
                : Rule == ChallengeRule.Timed && !done && left * ChallengeRules.TimeLimit < 10f
                    ? Color.Lerp(Color.white, new Color(1f, .55f, .5f), .5f + .5f * Mathf.Sin(Time.unscaledTime * 6f)) : Color.white;
            if (done && !missed) tint = new Color(1.15f, 1.12f, 1f);
            GUI.color = tint;
            DrawSprite(sign, box);
            if (left < 1f && !missed)
            {   // the time gone, as a shade falling over the sign from the top
                GUI.color = new Color(0f, 0f, 0f, .55f);
                GUI.DrawTexture(new Rect(box.x, box.y, box.width, box.height * (1f - left)), Texture2D.whiteTexture);
            }
            GUI.color = oldColor;
            GUI.matrix = old;
            if (Rule == ChallengeRule.Guard && !done) DeviceBar(scale);
        }

        void DeviceBar(float scale)
        {
            if (!Camera.main) return;
            var spot = GuardSpot;
            var head = Camera.main.WorldToScreenPoint(new Vector3(spot.x, DepthBody.ScreenY(spot.y) + 1.35f * DepthBody.Scale(spot.y), 0f));
            if (head.z <= 0f) return;
            float w = 56f * scale, h = 6f * scale;
            var r = new Rect(head.x - w / 2f, Screen.height - head.y - h, w, h);
            var oldColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, .6f);
            GUI.DrawTexture(new Rect(r.x - scale, r.y - scale, r.width + 2f * scale, r.height + 2f * scale), Texture2D.whiteTexture);
            GUI.color = Color.Lerp(new Color(.9f, .3f, .25f), new Color(.45f, .9f, .55f), device);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(device), r.height), Texture2D.whiteTexture);
            GUI.color = oldColor;
        }

        static void DrawSprite(Sprite s, Rect to)
        {
            var t = s.texture; var tr = s.textureRect;
            GUI.DrawTextureWithTexCoords(to, t, new Rect(tr.x / t.width, tr.y / t.height, tr.width / t.width, tr.height / t.height));
        }
    }
}
