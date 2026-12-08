using System;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class YamiPracticeCombat
    {
        // The card forms are drawn at the heroes' density (100 pixels a unit), 1:1 at her size for the depth, each from
        // one sheet (PixelLab, 12-07/08):
        //   射水鱼 (archerfish): 0–8 swim, 9–17 curl out of the floor and spit.
        //   梅花鹿 (deer-hd): 0–7 idle, 8–14 run, 15–23 jump, 24–32 antler toss (K), 33–41 flinch.
        //   牦牛 (yak-hd): 0–7 idle, 8–15 walk, 16–22 charge, 23–31 horn toss (as its charge runs into one), 32–40 flinch.
        //   长颈鹿 (giraffe-hd): 0–7 idle, 8–15 walk, 16–22 neck swing (K), 23–31 flinch.
        static readonly string[] Sheets = { "archerfish", "deer-hd", "yak-hd", "giraffe-hd" };
        // the archerfish's frames as it leaps out (the last .2 s): the curl, then the open mouth
        static readonly int[] FishLeap = { 11, 12, 13, 14, 15, 16 };
        // each mount's motions in its sheet: where idle, stride, attack and flinch start, and how many frames each has
        static readonly int[][] MountMotion = { null, new[] {0,8, 8,7, 24,9, 33,9}, new[] {0,8, 8,8, 23,9, 32,9}, new[] {0,8, 8,8, 16,7, 23,9} };
        const int DeerJump = 15, YakCharge = 16, YakChargeFrames = 7;
        // how far a mount goes in one whole stride (units at depth scale 1), so its feet keep to the floor
        static readonly float[] StrideLength = { 0f, 2.25f, 2.05f, 2.3f };
        // seconds a frame of its attack, and the frame its blow lands on (antlers low and forward, the neck low)
        static readonly float[] AttackSeconds = { 0f, .06f, .05f, .07f };
        static readonly int[] AttackHitFrame = { 0, 4, 4, 3 };
        const float FlinchFrame = .05f;
        // 长颈鹿's saddle in every frame of its sheet, pixels from its feet (measured on the art): a rider sits there
        static readonly sbyte[] SaddleX = {-24,-24,-24,-24,-24,-24,-24,-24, -24,-24,-22,-22,-24,-24,-24,-24,
            -24,-26,-34,-34,-34,-28,-24, -24,-24,-28,-34,-38,-34,-28,-26,-24};
        static readonly byte[] SaddleY = {132,132,132,132,132,132,132,132, 132,132,133,133,133,133,134,133,
            132,132,129,129,129,132,132, 132,132,131,129,128,129,131,132,132};
        static readonly Sprite[][] FormFrames = new Sprite[4][];
        static Sprite[] emberFrames;
        int formFrame, formHits;
        float gait, mountAttackAt, mountHurtAt;
        bool mountBlow;

        static Sprite[] LoadFrames(string sheet)
        {
            var frames = Resources.LoadAll<Sprite>("YamiForms/" + sheet);
            Array.Sort(frames, (a, b) => string.CompareOrdinal(a.name, b.name));
            return frames;
        }

        // Co-op guests are sent a frame's name (deer_07, embers_02) and take that frame from the same sheet.
        internal static Sprite ResolveSprite(string name)
        {
            int cut = name.LastIndexOf('_');
            if (cut <= 0) return null;
            string sheet = name.Substring(0, cut);
            int form = Array.IndexOf(Sheets, sheet);
            var frames = form >= 0 ? (FormFrames[form] ??= LoadFrames(sheet)) : sheet == "embers" ? (emberFrames ??= LoadFrames(sheet)) : null;
            return frames == null ? null : Array.Find(frames, frame => frame.name == name);
        }

        void PlaceForm(float distance)
        {
            var frames = FormFrames[form] ??= LoadFrames(Sheets[form]);
            float rotation = 0f, k = DepthBody.Scale(p.Depth);
            formFrame = 0;
            if (form == 0)
            {
                float progress = Mathf.Clamp01((.78f - formTime) / .78f);
                // swims down into the floor (half a stroke), then curls out of it and spits; the curl carries the
                // leap's tilt, so the code turns it less than the old flat frames
                formFrame = formTime > .58f ? Mathf.Min(4, (int)(progress * 3.9f * 5f))
                    : FishLeap[Mathf.Clamp((int)((.2f - formTime) / .2f * FishLeap.Length), 0, FishLeap.Length - 1)];
                rotation = formTime > .58f ? Mathf.Lerp(3f,-32f,progress * 3.9f) : Mathf.Lerp(14f,0f,1f-formTime/.2f);
            }
            else
            {
                var m = MountMotion[form];
                if (p.HitsTaken != formHits) { formHits = p.HitsTaken; mountHurtAt = Time.time; }
                float attack = Time.time - mountAttackAt, hurt = Time.time - mountHurtAt;
                // footfalls go by the distance covered, so the yak's stride quickens with its charge
                if (distance > .0001f) gait = (gait + distance / (StrideLength[form] * k)) % 1f;
                if (attack < m[5] * AttackSeconds[form]) formFrame = m[4] + Mathf.Min(m[5] - 1, (int)(attack / AttackSeconds[form]));
                else if (hurt < m[7] * FlinchFrame) formFrame = m[6] + Mathf.Min(m[7] - 1, (int)(hurt / FlinchFrame));
                else if (form == 1 && p.Body.height > 0f)
                {   // the jump's own frames 2–7: take-off, rising, three in the air, landing
                    float flight = Mathf.InverseLerp(7.4f, -7.4f, jumpSpeed);
                    formFrame = DeerJump + 2 + Mathf.Min(5, (int)(flight * 6f));
                }
                else if (distance > .0001f)
                    formFrame = form == 2 && yakSpeed >= 4.5f ? YakCharge + (int)(gait * YakChargeFrames) : m[2] + (int)(gait * m[3]);
                else formFrame = m[0] + (int)((FormSeconds - formTime) / .12f) % m[1];
            }
            formVisual.sprite = frames[Mathf.Clamp(formFrame, 0, frames.Length - 1)];
            formVisual.flipX = p.Facing < 0f;
            // drawn 1:1 like Yami, at her size for this depth (DepthScaleDriver)
            formVisual.transform.localScale = Vector3.one * k;
            formVisual.transform.SetPositionAndRotation(p.Body.GroundPoint + Vector3.up * p.Body.height,
                Quaternion.Euler(0, 0, p.Facing * rotation));
            formVisual.sortingOrder = p.Body.SortingOrder;
        }
    }

    public partial class PlayerController
    {
        internal void YamiAimPose(float elapsed, float targetXOffset)
        {
            var bow = c.shoot;
            if (!bow) return;
            if (Mathf.Abs(targetXOffset) > .1f) facing = Mathf.Sign(targetXOffset);
            int drawn = bow.chargeHoldFrame >= 0 ? bow.chargeHoldFrame : Mathf.Max(0, bow.projectileReleaseFrame - 1);
            int frame = Mathf.Min(drawn, (int)(elapsed / .2f * (drawn + 1)));
            Armed = showWeapon = true;
            Frame(bow, frame);
        }

        internal Vector3 YamiCardReleasePose(float direction)
        {
            facing = direction;
            Armed = showWeapon = true;
            if (c.shoot) Frame(c.shoot, Mathf.Max(0, c.shoot.projectileReleaseFrame));
            ShowNow(0f);
            return view.MuzzleWorld() ?? Center;
        }

        internal void YamiSaddlePose(float direction)
        {
            facing = direction;
            var tucked = c.jump ? c.jump : c.unarmedAir;
            if (tucked) Frame(tucked, tucked.FrameCount / 2);
            showWeapon = false;
            ShowNow(0f);
        }
    }
}
