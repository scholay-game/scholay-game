using System;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class YamiPracticeCombat
    {
        // The card forms are drawn at the heroes' density (100 pixels a unit), 1:1 at her size for the depth, each from
        // one sheet (drawn anew 12-24 with the cards' suits grown into them, scripts/cut_cards.py):
        //   射水鱼 (archerfish): 0–7 tips over and goes into the floor nose first, 8–11 bursts out in a curl, 12–14 spits.
        //   白鹤镖客 and 螳螂忍者, on two legs, have a sheet a motion: YamiTwoLegged.cs.
        //   长颈鹿 (giraffe-hd): 0–7 idle, 8–15 walk, 16–22 neck swing (K); its flinch (23–31) opens the second sheet, it is the biggest and has three.
        // The giraffe's second and third sheets (12-23), counted on from the first sheet's last frame: she drops on all
        // fours and grows into the beast (7; turning back is the same the other way round), a knockdown (3 thrown back,
        // 5 lying, 4 up), a jump (take-off, up, top, falling, near the floor, landed), and
        // the giraffe kneeling for a rider (8) and lowering its neck over a fallen friend (11). Then what came 12-24: giraffe-cast, the head
        // thrown up (7, J tapped where it stands); giraffe-run, one round of its gallop (16, the forefeet land on 8); giraffe-swing, from
        // standing into the gallop (7) and the neck swing under K (11, the blow on its ninth), which goes on with 20–22 of the first sheet.
        static readonly string[] MoreSheets = { null, null, null, "giraffe-more" }, LastSheets = { null, null, null, "giraffe-low" }, CastSheets = { null, null, null, "giraffe-cast" };
        static readonly string[] RunSheets = { "giraffe-run", "giraffe-swing" };
        static readonly int[] TurnAt = { -1, -1, -1, 32 }, DownAt = { -1, -1, -1, 45 }, AirAt = { -1, -1, -1, 39 };
        const int TurnFrames = 7, KneelAt = 57, RescueAt = 65, RescueFrames = 11;
        const float TurnSeconds = .34f, RescueFrame = .07f, KneelFrame = .05f;
        static readonly int[] Kneel = { 1, 3, 5, 6, 7, 7, 6, 5, 4, 3, 2, 1, 0 };
        static readonly string[] Sheets = { "archerfish", null, null, "giraffe-hd" };
        const int FishDive = 8, FishLeap = 7;   // frames down into the floor (.2 s), frames out of it and spitting (the last .2 s)
        // each mount's motions in its sheet: where idle, stride, attack and flinch start, and how many frames each has
        static readonly int[][] MountMotion = { null, null, null, new[] {0,8, 8,8, 16,7, 23,9} };
        // how far a mount goes in one whole stride (units at depth scale 1), so its feet keep to the floor
        static readonly float[] StrideLength = { 0f, 0f, 0f, 3f };
        // seconds a frame of its attack
        static readonly float[] AttackSeconds = { 0f, 0f, 0f, .07f };
        const float FlinchFrame = .05f;
        // 长颈鹿's saddle and the corner of its jaw in every frame of its sheets, pixels from its feet (scripts/giraffe_seat.py):
        // a rider sits on the one, the reins of light start at the other
        static readonly sbyte[] SaddleX = {-6,-6,-6,-6,-6,-6,-6,-6,-6,4,16,26,34,28,16,4,-24,-36,-24,-14,-10,-8,-6,-6,-10,-24,-38,-40,-24,-12,
            -6,-6,-14,-14,-14,-24,-25,-11,-8,-16,-8,6,18,12,2,-2,26,26,26,26,26,26,26,20,14,6,0,-6,-6,-4,
            2,10,8,8,8,-2,2,4,6,6,6,4,0,-2,-4,-6,-6,-6,-8,-8,-8,-8,-6,
            14,12,10,6,4,4,4,4,8,8,12,14,14,16,16,14,-6,-6,-8,16,6,8,16,-6,-6,-6,-6,-6,0,2,-2,-12,-20,-16};
        static readonly short[] SaddleY = {252,252,252,252,252,252,252,252,252,252,252,250,248,250,252,252,252,252,252,252,252,252,252,252,252,248,246,246,248,250,
            252,252,170,170,170,180,202,226,250,248,246,192,236,262,234,216,110,92,86,86,86,86,86,108,142,188,226,252,242,216,
            172,120,102,102,102,252,252,252,252,252,252,252,252,252,252,252,252,252,252,252,252,252,252,
            206,204,200,198,198,198,202,204,208,208,210,210,210,210,208,208,242,202,206,210,198,208,210,246,244,246,246,246,248,250,248,244,252,252};
        static readonly short[] CheekX = {178,178,176,176,174,176,178,178,178,186,194,196,200,196,192,184,104,82,212,272,278,236,178,178,172,138,110,106,138,164,
            178,178,60,60,60,59,102,209,192,202,212,232,234,220,196,150,258,278,278,278,278,278,278,250,238,224,204,178,178,180,
            186,194,180,168,164,232,216,178,160,166,180,200,224,232,218,192,172,158,110,110,110,110,202,
            206,210,216,226,234,242,248,250,248,246,240,234,226,216,210,206,172,162,230,216,226,248,214,118,82,48,20,-4,56,136,202,272,252,274};
        static readonly short[] CheekY = {350,350,352,352,352,352,350,350,350,350,352,356,358,356,354,352,386,388,334,174,172,296,350,350,352,366,374,376,366,356,
            350,350,170,170,170,273,292,264,338,344,328,248,272,300,306,332,124,22,12,12,12,12,32,134,180,242,302,350,340,314,
            270,218,202,206,208,264,126,72,58,58,58,90,148,234,298,336,352,344,370,370,370,370,338,
            266,262,258,252,246,240,236,234,236,240,246,252,258,264,266,268,338,292,230,264,252,236,264,366,378,382,390,384,411,406,374,210,172,178};
        // the tips of its horns, where its light arrows come from
        static readonly short[] HornX = {86,86,84,84,82,84,86,86,86,94,102,104,108,104,100,92,32,10,140,193,199,144,86,86,80,46,18,14,46,72,
            86,86,15,30,12,31,69,128,100,123,133,153,155,128,104,58,166,186,186,186,186,186,186,158,146,132,112,86,86,88,
            94,108,115,112,108,176,225,225,216,222,218,229,224,203,153,113,86,110,78,80,80,80,105,
            141,145,151,154,162,163,162,164,162,160,154,148,147,144,145,141,86,114,165,144,154,162,142,46,-20,-62,-88,-62,-10,31,90,180,165,195};
        static readonly short[] HornY = {414,414,416,416,416,416,414,414,414,414,416,420,422,420,418,416,472,474,420,253,251,360,414,414,416,430,438,440,430,420,
            414,414,140,100,214,348,379,332,402,423,407,327,351,364,370,396,188,86,76,76,76,76,96,198,244,306,366,414,404,378,
            334,290,294,303,305,361,238,174,155,155,163,198,260,342,390,415,424,445,488,490,490,490,394,
            358,354,350,338,332,319,308,306,308,312,318,324,337,350,358,360,410,393,322,350,338,308,350,452,425,362,300,310,330,367,374,245,225,257};
        static readonly Saddle GiraffeSaddle = new(SaddleX.Length, f => new Vector2(SaddleX[f], SaddleY[f]), 100f, 2.7f);
        static readonly Sprite[][] FormFrames = new Sprite[4][];
        int formFrame, formHits;
        float gait, mountAttackAt, mountHurtAt, kneelAt, rescueAt, turned, mountLandedAt;
        bool mountBlow;

        static Sprite[] LoadFrames(string sheet)
        {
            var frames = Resources.LoadAll<Sprite>("YamiForms/" + sheet);
            Array.Sort(frames, (a, b) => string.CompareOrdinal(a.name, b.name));
            return frames;
        }

        /// A form's sheets, one after the other.
        static Sprite[] FormSheet(int form)
        {
            if (FormFrames[form] is { Length: > 0 } known && known[0] && known[^1]) return known;
            var frames = new System.Collections.Generic.List<Sprite>(LoadFrames(Sheets[form]));
            if (MoreSheets[form] != null) frames.AddRange(LoadFrames(MoreSheets[form]));
            if (LastSheets[form] != null) frames.AddRange(LoadFrames(LastSheets[form]));
            if (CastSheets[form] != null) { frames.AddRange(LoadFrames(CastSheets[form])); foreach (var sheet in RunSheets) frames.AddRange(LoadFrames(sheet)); }
            return FormFrames[form] = frames.ToArray();
        }

        // Co-op guests are sent a frame's name (giraffe-hd_07, yami-crane-run_03) and take that frame from the same sheet.
        internal static Sprite ResolveSprite(string name)
        {
            int cut = name.LastIndexOf('_');
            if (cut <= 0) return null;
            string sheet = name.Substring(0, cut);
            if (IsTwoLegged(sheet)) return Array.Find(SheetOf(sheet), frame => frame.name == name);
            int form = Array.IndexOf(RunSheets, sheet) >= 0 ? 3 : Mathf.Max(Array.IndexOf(Sheets, sheet), Array.IndexOf(MoreSheets, sheet), Array.IndexOf(LastSheets, sheet), Array.IndexOf(CastSheets, sheet));
            var frames = form >= 0 ? FormSheet(form) : sheet == "giraffe-rein" ? ReinFrames : null;
            return frames == null ? null : Array.Find(frames, frame => frame.name == name);
        }

        void PlaceForm(float distance)
        {
            var frames = FormSheet(form);
            float k = DepthBody.Scale(p.Depth);
            formFrame = 0;
            if (form == 0)
            {
                float progress = Mathf.Clamp01((.78f - formTime) / .78f);
                formFrame = formTime > .58f ? Mathf.Min(p.Body.height > .12f ? FishDive - 3 : FishDive - 1, (int)(progress * 3.9f * FishDive))   // its last two are half in the floor
                    : FishDive + Mathf.Clamp((int)((.2f - formTime) / .2f * FishLeap), 0, FishLeap - 1);
            }
            else
            {
                var m = MountMotion[form];
                if (p.HitsTaken != formHits) { formHits = p.HitsTaken; mountHurtAt = Time.time; }
                float attack = Time.time - mountAttackAt, hurt = Time.time - mountHurtAt;
                // footfalls go by the distance covered
                if (distance > .0001f) gait = (gait + distance / ((Galloping ? GallopStride : StrideLength[form]) * k)) % 1f;
                bool still = distance <= .0001f, air = p.Body.height > .01f;
                if (air) mountLandedAt = Time.time;
                turned += Time.deltaTime * (still ? 1f : 2.5f) / TurnSeconds;
                if (p.State == PlayerState.Down)
                {
                    float age = p.KnockdownAge; turned = 1f;
                    formFrame = DownAt[form] + (age < 1f ? (int)(age * 3f) : age < 2f ? 3 + (int)((age - 1f) * 5f) : 8 + Mathf.Min(3, (int)((age - 2f) * 4f)));
                }
                else if (turned < 1f && !air && attack > 9f && hurt > 9f) formFrame = TurnAt[form] + Mathf.Min(TurnFrames - 1, (int)(turned * TurnFrames));
                else if (SwingPose(attack, still, out int swing)) formFrame = swing;
                else if (hurt < m[7] * FlinchFrame) formFrame = m[6] + Mathf.Min(m[7] - 1, (int)(hurt / FlinchFrame));
                else if (!air && RunPose(still, out int pose)) formFrame = pose;
                else if (air)
                    formFrame = AirAt[form] + Mathf.Min(4, (int)(Mathf.InverseLerp(7.4f, -7.4f, jumpSpeed) * 5f));
                else if (!still)
                    formFrame = m[2] + (int)(gait * m[3]);
                else if (Time.time - mountLandedAt < .1f) formFrame = AirAt[form] + 5;
                else if (Time.time - kneelAt < Kneel.Length * KneelFrame) formFrame = KneelAt + Kneel[(int)((Time.time - kneelAt) / KneelFrame)];
                else if (Time.time - rescueAt < RescueFrames * RescueFrame) formFrame = RescueAt + (int)((Time.time - rescueAt) / RescueFrame);
                else formFrame = m[0] + (int)((FormSeconds - formTime) / .12f) % m[1];
            }
            formVisual.sprite = frames[Mathf.Clamp(formFrame, 0, frames.Length - 1)];
            formVisual.flipX = p.Facing < 0f;
            // drawn 1:1 like Yami, at her size for this depth (DepthScaleDriver)
            formVisual.transform.localScale = Vector3.one * k;
            formVisual.transform.SetPositionAndRotation(p.Body.GroundPoint + Vector3.up * p.Body.height, Quaternion.identity);
            formVisual.sortingOrder = p.Body.SortingOrder;
        }

        // The giraffe's reins (主创 12-24 「可以持握半透明的缰绳」, from the side of its face): two ribbons of light from its jaw to
        // the rider's hands, their loose ends below the fists. Nothing is worn: they light up as somebody sits down and melt
        // when they get off. One ribbon in eight waving frames (scripts/cut_rein.py) is turned and stretched between the two
        // points, so it follows every motion, and guests draw it from its name like any other effect.
        static Sprite[] reinFrames;
        static Sprite[] ReinFrames => reinFrames is { Length: > 0 } && reinFrames[0] ? reinFrames : reinFrames = LoadFrames("giraffe-rein");
        const float ReinSpan = 2.4f, ReinFrame = .11f;   // between the ribbon's two ends as drawn; seconds a frame
        // where a rider's fists are, pixels from the seat (<hero>-ride): the near one and the far one, and the near one while the other points
        static readonly System.Collections.Generic.Dictionary<string, (Vector2 near, Vector2 far, Vector2 aiming, Vector2 leanNear, Vector2 leanFar)> Fists = new()
        {
            ["rhino"] = (new(35, 19), new(55, 29), new(30, 21), new(90, 24), new(108, 37)), ["gorilla"] = (new(76, 15), new(83, 20), new(68, 21), new(107, 22), new(117, 30)),
            ["zebra"] = (new(29, 24), new(42, 27), new(29, 22), new(55, 25), new(70, 25)), ["giraffe"] = (new(36, 25), new(49, 27), new(36, 25), new(56, 25), new(69, 27)),
        };
        readonly SpriteRenderer[] reins = new SpriteRenderer[4];   // far, near, and the two loose ends
        float reinLight; Vector2 lastNear, lastFar;

        void PlaceReins(bool held)
        {
            reinLight = Mathf.MoveTowards(reinLight, held ? 1f : 0f, Time.deltaTime / (held ? .3f : .22f));
            if (reinLight <= 0f || form != 3 || !formVisual) { DropReins(); return; }
            int f = Mathf.Clamp(formFrame, 0, SaddleX.Length - 1);
            float k = DepthBody.Scale(p.Depth);
            if (held && Fists.TryGetValue(rider.Def.id, out var fists)) (lastNear, lastFar) = rider.Riding switch
                { RideState.Sit => (fists.near, fists.far), RideState.Lean => (fists.leanNear, fists.leanFar), _ => (fists.aiming, fists.aiming) };
            var seat = GiraffeSaddle.Seat(f);
            var jaw = new Vector2(CheekX[f], CheekY[f]);
            Rein(0, jaw + new Vector2(-12f, 1f), seat + lastFar, .8f, .75f, 5, 1, k);
            Rein(1, jaw, seat + lastNear, 1f, 1f, 0, 2, k);
            Rein(2, seat + lastFar, seat + lastFar + new Vector2(5f, -44f), .55f, .6f, 2, 3, k);
            Rein(3, seat + lastNear, seat + lastNear + new Vector2(3f, -50f), .6f, .8f, 6, 40, k);   // over the rider's knee
        }
        /// One ribbon from one point to another (pixels from the giraffe's feet, as it faces).
        void Rein(int n, Vector2 from, Vector2 to, float deep, float light, int late, int above, float k)
        {
            if (!reins[n])
            {
                reins[n] = new GameObject("光缰绳").AddComponent<SpriteRenderer>();
                reins[n].transform.SetParent(effects, false); LanVisual.Track(reins[n]);
            }
            var sr = reins[n]; float face = p.Facing < 0f ? -1f : 1f; var along = to - from; along.x *= face;
            sr.sprite = ReinFrames[((int)(Time.time / ReinFrame) + late) % ReinFrames.Length];
            sr.flipX = face < 0f;
            sr.color = new Color(1f, 1f, 1f, light * reinLight);
            sr.sortingOrder = p.Body.SortingOrder + above;
            sr.transform.localScale = new Vector3(along.magnitude / 100f / ReinSpan * k, deep * k, 1f);
            var turn = along * -face;   // the ribbon runs from its pivot to the left, or to the right when it is flipped
            sr.transform.SetPositionAndRotation(p.Body.GroundPoint + Vector3.up * p.Body.height + new Vector3(from.x * face, from.y) * (k / 100f),
                Quaternion.Euler(0f, 0f, Mathf.Atan2(turn.y, turn.x) * Mathf.Rad2Deg));
        }
        void DropReins()
        {
            reinLight = 0f;
            for (int n = 0; n < reins.Length; n++) if (reins[n]) { LanVisual.End(reins[n]); Destroy(reins[n].gameObject); reins[n] = null; }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void ExpireForm(float left = 0f) => formTime = left;   // for the films
        internal void ShowGiraffe(bool kneel) { if (kneel) kneelAt = Time.time; else rescueAt = Time.time; }
#endif
        // Turning back: the change into the beast the other way round, on her while she is already free to act. It is over
        // at once when she does anything but stand or walk.
        internal SpriteRenderer FormBody => formVisual ? formVisual : turning;
        SpriteRenderer turning; int turningForm; float turningLeft;
        void TurnBack(int from)
        {
            StopTurning();
            turning = new GameObject(FormNames[from] + " · 变回去").AddComponent<SpriteRenderer>();
            turning.transform.SetParent(effects, false);
            RoomStand.Dress(turning); LanVisual.Track(turning);
            turningForm = from; turningLeft = 1f;
            HideArcher(); PlaceTurning();
        }
        void PlaceTurning()
        {
            turningLeft -= Time.deltaTime * (p.Moving ? 2f : 1f) / TurnSeconds;
            if (turningLeft <= 0f || form >= 0 || performing || !p.IsAlive || p.State != PlayerState.Free || p.CastingSkill != null) { StopTurning(); return; }
            turning.sprite = FormSheet(turningForm)[TurnAt[turningForm] + Mathf.Clamp((int)(turningLeft * TurnFrames), 0, TurnFrames - 1)];
            turning.flipX = p.Facing < 0f;
            turning.transform.localScale = Vector3.one * DepthBody.Scale(p.Depth);
            turning.transform.position = p.Body.GroundPoint + Vector3.up * p.Body.height;
            turning.sortingOrder = p.Body.SortingOrder;
        }
        void StopTurning()
        {
            if (!turning) return;
            LanVisual.End(turning); Destroy(turning.gameObject); turning = null;
            if (form < 0 && !performing) ShowArcher();
        }
    }

    public partial class PlayerController
    {
        /// `own`: a move's own drawn shot instead of the normal one (恶魔之剑, 迫击箭, 审判之剑).
        internal void YamiAimPose(float elapsed, float targetXOffset, LayeredClip own = null)
        {
            var bow = own ? own : c.shoot;
            if (!bow) return;
            if (Mathf.Abs(targetXOffset) > .1f) facing = Mathf.Sign(targetXOffset);
            int drawn = bow.chargeHoldFrame >= 0 ? bow.chargeHoldFrame : Mathf.Max(0, bow.projectileReleaseFrame - 1);
            int frame = Mathf.Min(drawn, (int)(elapsed / .2f * (drawn + 1)));
            Armed = showWeapon = true;
            Frame(bow, frame);
        }

        /// `after`: how far through letting the bow down she is (0 to 1).
        internal Vector3 YamiCardReleasePose(float direction, float after = 0f, LayeredClip own = null)
        {
            var bow = own ? own : c.shoot;
            facing = direction;
            Armed = showWeapon = true;
            if (bow) { int loosed = Mathf.Max(0, bow.projectileReleaseFrame); Frame(bow, Mathf.Min(bow.FrameCount - 1, loosed + (int)(after * (bow.FrameCount - loosed)))); }
            ShowNow(0f);
            return view.MuzzleWorld() ?? Center;
        }
    }
}
