using System;
using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class YamiPracticeCombat
    {
        static readonly string[] Sheets = { "fish", "deer", "yak", "giraffe" };
        static readonly Sprite[][] FormFrames = new Sprite[4][];
        static Sprite[] emberFrames;
        // Saddle top in source pixels for the idle pose and the eight stride frames.
        static readonly int[] SaddleTop = {58, 59, 60, 59, 58, 57, 58, 60, 59};
        int formFrame;
        float gaitFrame;

        static Sprite[] LoadFrames(string sheet)
        {
            var frames = Resources.LoadAll<Sprite>("YamiForms/" + sheet);
            Array.Sort(frames, (a, b) => string.CompareOrdinal(a.name, b.name));
            return frames;
        }

        void PlaceForm(float distance)
        {
            var frames = FormFrames[form] ??= LoadFrames(Sheets[form]);
            float rotation = 0f;
            formFrame = 0;
            if (form == 0)
            {
                float progress = Mathf.Clamp01((.78f - formTime) / .78f);
                formFrame = Mathf.Min(8, (int)(progress * 9));
                rotation = formTime > .58f ? Mathf.Lerp(3f,-32f,progress * 3.9f) : Mathf.Lerp(40f,8f,1f-formTime/.2f);
            }
            else if (form == 1 && p.Body.height > 0f)
            {
                float flight = Mathf.InverseLerp(7.4f, -7.4f, jumpSpeed);
                formFrame = 9 + Mathf.Min(5, (int)(flight * 6f));
            }
            else if (distance > .0001f)
            {
                // Drive footfalls by distance so the yak's stride accelerates with the charge.
                float strideLength = form == 1 ? 2.5f : form == 2 ? 2.2f : 2.9f;
                gaitFrame = (gaitFrame + distance * 8f / strideLength) % 8f;
                formFrame = 1 + (int)gaitFrame;
                if (form == 2 && yakSpeed >= 4.5f) formFrame += 8;
            }
            formVisual.sprite = frames[formFrame];
            formVisual.flipX = p.Facing < 0f;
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
