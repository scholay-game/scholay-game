using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Marks a post lamp's low light for ActorLighting.
    internal sealed class PostLight : MonoBehaviour { }

    /// The lamp on a post beside the front door gives real light (the lead, 12-23, of the flat strips: 「我感觉有点假」,「对，是灯」, and of the lamps
    /// that are only pictures: 「没有用到unity 的能力」). The fitting and its glowing glass are painted (scripts/post_lamps.py); this is what falls from it:
    /// - a light in the shape of the glass on the post and the wall behind it: it multiplies the paint, so what is dark stays dark and nothing hangs in the air;
    /// - a point light lower down, on the foot of the wall, the floor there and the people who pass (ActorLighting takes point lights only).
    /// Both in the colour of what lies behind the door and in the breath of the lamp itself (DoorMarker).
    internal static class PostLamp
    {
        /// In the painting's pixels, as scripts/post_lamps.py measures them: middle of the left and the right glass, its top and bottom row, half its width; the row the feet end at; how strong the light is there (the light multiplies the paint: less on a pale wall).
        static readonly Dictionary<string, (float left, float right, float top, float bottom, float half, float foot, float gain)> Glass = new()
        {
            ["c2casino"] = (2187f, 2600f, 455f, 585f, 20f, 725f, 1f),
            ["ftu"] = (2228f, 2575f, 485f, 600f, 21f, 725f, 1.00f),
            ["ftr"] = (2202f, 2582f, 545f, 635f, 22f, 725f, 0.91f),
            ["ftb"] = (2200f, 2590f, 460f, 605f, 20f, 725f, 1.00f),
            ["fsk"] = (2220f, 2585f, 545f, 625f, 20f, 725f, 1.00f),
            ["fmd"] = (2178f, 2610f, 450f, 570f, 21f, 725f, 1.00f),
            ["fdb"] = (2210f, 2575f, 455f, 575f, 22f, 725f, 1.00f),
            ["c6boss"] = (2205f, 2595f, 480f, 605f, 22f, 725f, 1.00f),
            ["c6b"] = (2192f, 2608f, 460f, 610f, 18f, 725f, 1.00f),
            ["c6a"] = (2212f, 2570f, 490f, 610f, 21f, 725f, 0.90f),
            ["c5boss"] = (2222f, 2580f, 540f, 615f, 21f, 725f, 0.98f),
            ["c5b"] = (2220f, 2572f, 530f, 630f, 19f, 725f, 0.96f),
            ["c5a"] = (2215f, 2588f, 525f, 635f, 19f, 725f, 0.97f),
            ["c4h-boss"] = (2195f, 2595f, 495f, 650f, 30f, 725f, 1.00f),
            ["c4h-b"] = (2185f, 2602f, 485f, 580f, 19f, 725f, 1.00f),
            ["c4h-a"] = (2192f, 2600f, 505f, 610f, 21f, 725f, 1.00f),
            ["c4boss"] = (2198f, 2542f, 475f, 640f, 22f, 725f, 0.99f),
            ["c4b"] = (2210f, 2582f, 545f, 635f, 31f, 725f, 0.99f),
            ["c4a"] = (2205f, 2555f, 540f, 635f, 25f, 725f, 0.94f),
            ["c3boss"] = (2222f, 2560f, 425f, 690f, 34f, 795f, 0.92f),
            ["c3b"] = (2195f, 2620f, 530f, 690f, 30f, 820f, 0.89f),
            ["c3a"] = (2180f, 2615f, 430f, 615f, 35f, 760f, 0.94f),
            ["c2tavern"] = (2202f, 2598f, 505f, 660f, 22f, 725f, 1.00f),
            ["c2b"] = (2195f, 2585f, 480f, 615f, 20f, 725f, 0.76f),
            ["c2a"] = (2182f, 2588f, 485f, 620f, 18f, 725f, 1.00f),
            ["c1lab"] = (2198f, 2588f, 515f, 660f, 22f, 725f, 0.86f),
            ["c1field"] = (2210f, 2580f, 555f, 650f, 18f, 725f, 1.00f),
            ["c1classroom"] = (2198f, 2580f, 505f, 650f, 29f, 725f, 0.95f),
            ["c1b"] = (2192f, 2565f, 540f, 625f, 21f, 725f, 0.96f),
            ["c1a"] = (2195f, 2582f, 550f, 640f, 31f, 725f, 0.95f),
        };
        internal static float Gain(string room) => room != null && Glass.TryGetValue(room, out var g) ? g.gain : 1f;
        internal static bool Has(string room) => room != null && Glass.ContainsKey(room);

        // turned while playing: do postlamp k=<name> v=<value>
        internal static float Strength = 1.7f, Reach = 1.9f, Falloff = .66f, People = 1.5f, PeopleReach = 3.2f, Low = .15f, OnPeople = .5f;
        /// Red alone: how strong the glass and what stands behind the door shine, and how strong the light on post and wall is (pure red carries furthest on these walls).
        internal static float RedGlass = 1.8f, RedLamp = .45f;

        internal static Light2D[] Build(Transform door, string room)
        {
            if (!Has(room)) return System.Array.Empty<Light2D>();
            var g = Glass[room];
            var lights = new List<Light2D>();
            foreach (float px in new[] { g.left, g.right })
            {
                var at = new Vector3(LevelDirector.RoomMinX + px / 100f, PaintedRoom.RoomTop - (g.top + g.bottom) / 200f, 0f);
                float h = (g.bottom - g.top) / 200f, w = g.half / 100f;
                var glass = Add(door, "Post lamp", at, Light2D.LightType.Freeform);
                glass.SetShapePath(new[] { new Vector3(-w, -h), new Vector3(w, -h), new Vector3(w, h), new Vector3(-w, h) });
                glass.shapeLightFalloffSize = Reach;
                glass.falloffIntensity = Falloff;
                var people = Add(door, "Post lamp, low", new Vector3(at.x, PaintedRoom.RoomTop - g.foot / 100f + Low, 0f), Light2D.LightType.Point);
                people.pointLightOuterRadius = PeopleReach;
                people.pointLightInnerRadius = .3f;
                people.falloffIntensity = .7f;
                people.gameObject.AddComponent<PostLight>();
                lights.Add(glass); lights.Add(people);
            }
            return lights.ToArray();
        }

        static Light2D Add(Transform parent, string name, Vector3 at, Light2D.LightType type)
        {
            var l = new GameObject(name).AddComponent<Light2D>();
            l.transform.SetParent(parent, false);
            l.transform.position = at;
            l.lightType = type;
            l.intensity = 0f;
            return l;
        }

        /// burn: 0 off, 1 lit, more or less with the breath.
        internal static void Burn(Light2D[] lights, DoorLight.Kind kind, float burn)
        {
            if (lights == null) return;
            var c = kind == DoorLight.Kind.Boss ? DoorLight.Red : kind == DoorLight.Kind.Safe ? DoorLight.Green : DoorLight.Yellow;
            c /= c.maxColorComponent; c.a = 1f;
            if (kind == DoorLight.Kind.Boss) burn *= RedLamp;
            foreach (var l in lights)
            {
                if (!l) continue;
                l.enabled = burn > 0f;
                l.color = c;
                l.intensity = burn * (l.lightType == Light2D.LightType.Point ? People : Strength);
            }
        }
    }
}
