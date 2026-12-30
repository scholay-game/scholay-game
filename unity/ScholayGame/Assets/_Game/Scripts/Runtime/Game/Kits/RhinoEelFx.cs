using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // The sprites use the game pack's registered pivot. Flight sprites face right.
    internal sealed class RhinoEelFx : MonoBehaviour
    {
        internal sealed class Clip
        {
            internal readonly string Key;
            internal readonly int Fps, Count;
            internal readonly float TailReach;
            Sprite[] frames;

            internal Clip(string key, int fps, int count, float tailReach = 0f)
            {
                Key = key;
                Fps = fps;
                Count = count;
                TailReach = tailReach;
            }

            internal Sprite Frame(int index)
            {
                if (frames == null)
                {
                    frames = Resources.LoadAll<Sprite>("RhinoEelFx/" + Key);
                    Array.Sort(frames, (a, b) => string.CompareOrdinal(a.name, b.name));
                }
                return index >= 0 && index < frames.Length ? frames[index] : null;
            }
        }

        internal static readonly Clip Hand = new("core", 22, 6, .54f);
        internal static readonly Clip Spin = new("spin", 24, 6, .68f);
        internal static readonly Clip Dive = new("dive", 24, 6, .66f);
        internal static readonly Clip[] Rotary = {
            new("fire", 28, 4, .54f), new("ice", 28, 4, .54f), new("shock", 28, 4, .54f)
        };
        static readonly Clip Palm = new("palm", 42, 5);
        static readonly Clip Bore = new("bore", 48, 4);
        static readonly Clip Contact = new("hit", 42, 7);
        static readonly Clip Roll = new("roll", 20, 8);
        static readonly Dictionary<string, Clip> named = new() {
            { "core", Hand }, { "spin", Spin }, { "dive", Dive }, { "palm", Palm }, { "bore", Bore },
            { "hit", Contact }, { "roll", Roll }, { "fire", Rotary[0] }, { "ice", Rotary[1] }, { "shock", Rotary[2] }
        };

        internal static Sprite Resolve(string name)
        {
            const string bodyPrefix = "rhino-strike-roll_";
            if (name.StartsWith(bodyPrefix, StringComparison.Ordinal) && int.TryParse(name.Substring(bodyPrefix.Length), out int pose))
            {
                if (!rollBody) rollBody = Resources.Load<LayeredClip>("RhinoStrikes/rhino-strike-roll");
                return rollBody && pose >= 0 && pose < rollBody.FrameCount ? rollBody.body[pose] : null;
            }
            const string prefix = "rhino-eel-";
            if (!name.StartsWith(prefix, StringComparison.Ordinal)) return null;
            int end = name.LastIndexOf('-');
            if (end <= prefix.Length || !int.TryParse(name.Substring(end + 1), out int frame)) return null;
            return named.TryGetValue(name.Substring(prefix.Length, end - prefix.Length), out var clip) ? clip.Frame(frame) : null;
        }

        SpriteRenderer spriteRenderer;
        static LayeredClip rollBody;
        SpriteRenderer echo;
        Sprite sampledPose;
        Vector3 sampledAt, echoPoint;
        float sampledFacing, nextSample, echoAt;
        Clip clip;
        float birth;

        static RhinoEelFx Spawn(Clip art, Vector3 position, Quaternion rotation, int order, bool track)
        {
            var obj = new GameObject("Rhino eel " + art.Key);
            obj.transform.SetPositionAndRotation(position, rotation);
            var fx = obj.AddComponent<RhinoEelFx>();
            fx.clip = art;
            fx.birth = Time.time;
            fx.spriteRenderer = obj.AddComponent<SpriteRenderer>();
            fx.spriteRenderer.sortingOrder = order;
            fx.spriteRenderer.sprite = art.Frame(0);
            if (track) LanVisual.Track(fx);
            return fx;
        }

        internal static void Flash(Shot shot, int order, bool rotary)
        {
            Spawn(rotary ? Bore : Palm, shot.transform.position, shot.transform.rotation, order, true);
        }

        internal static void Hit(Vector3 point, float facing, int order, bool ground = false, float grow = 1f)
        {
            var fx = Spawn(Contact, point, Quaternion.identity, order, ground);
            fx.spriteRenderer.flipX = facing < 0f;
            fx.transform.localScale = ground ? new Vector3(.78f, .49f, 1f) : new Vector3(grow, grow, 1f);
        }

        internal static RhinoEelFx StartRoll(PlayerController player)
        {
            var fx = Spawn(Roll, player.Center, Quaternion.identity, player.Body.SortingOrder + 1, false);
            var ghost = new GameObject("Previous roll pose");
            ghost.transform.SetParent(fx.transform, false);
            fx.echo = ghost.AddComponent<SpriteRenderer>();
            fx.echo.enabled = false;
            LanVisual.Track(fx);
            fx.FollowRoll(player, Vector2.right * player.Facing, 0f);
            return fx;
        }

        internal void FollowRoll(PlayerController player, Vector2 heading, float elapsed)
        {
            float facing = player.Facing;
            // Follow the simulation coordinates even before DepthBody.Sync moves the character transform.
            transform.position = player.Center - Vector3.right * (facing * .20f);
            float tilt = Mathf.Atan2(heading.y * DepthBody.DepthToScreen * .68f, Mathf.Max(.25f, Mathf.Abs(heading.x))) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0, 0, facing * Mathf.Clamp(tilt, -24f, 24f));
            spriteRenderer.flipX = facing < 0f;
            spriteRenderer.sortingOrder = player.Body.SortingOrder + 1;
            spriteRenderer.sprite = Roll.Frame(Mathf.FloorToInt(elapsed * Roll.Fps) % Roll.Count);
            FollowEcho(player, elapsed);
        }

        void FollowEcho(PlayerController player, float elapsed)
        {
            // One earlier frame of the PixelLab schoolbag tumble. Keep it near the body even at full roll speed.
            var feet = player.Body.GroundPoint + Vector3.up * player.Body.height;
            if (elapsed >= nextSample)
            {
                var previous = Vector3.ClampMagnitude(sampledAt - feet, .64f);
                echo.enabled = sampledPose && sampledFacing == player.Facing && previous.sqrMagnitude > .015f;
                if (echo.enabled)
                {
                    echo.sprite = sampledPose;
                    echoPoint = feet + previous;
                    var scale = player.View.transform.lossyScale;
                    echo.transform.localScale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), 1f);
                    echo.flipX = sampledFacing < 0f;
                    echoAt = elapsed;
                }
                var view = player.View;
                sampledPose = view.clip && view.clip.id == "rhino-strike-roll" ?
                    view.clip.body[Mathf.Clamp(view.frame, 0, view.clip.FrameCount - 1)] : null;
                sampledAt = feet;
                sampledFacing = player.Facing;
                nextSample = elapsed + .06f;
            }
            if (!echo.enabled) return;
            if (sampledFacing != player.Facing) { echo.enabled = false; return; }
            echo.transform.SetPositionAndRotation(feet + Vector3.ClampMagnitude(echoPoint - feet, .8f), Quaternion.identity);
            echo.sortingOrder = spriteRenderer.sortingOrder - 3;
            echo.color = new Color(.73f, .48f, .64f, Mathf.Lerp(.28f, .07f, (elapsed - echoAt) / .06f));
        }

        internal void StopRoll()
        {
            spriteRenderer.enabled = false;
            if (echo) echo.enabled = false;
            Destroy(gameObject);
        }

        void Update()
        {
            if (clip == Roll) return;
            int frame = Mathf.FloorToInt((Time.time - birth) * clip.Fps);
            if (frame >= clip.Count) Destroy(gameObject);
            else spriteRenderer.sprite = clip.Frame(frame);
        }
    }
}
