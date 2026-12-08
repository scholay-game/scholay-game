using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// A pile of one study resource on the floor. owner = the only LAN seat that sees and takes it (-1: anyone).
    /// lockSeat: the seat that just dropped it from the backpack cannot take it back until it has stepped away.
    [Serializable]
    public sealed class ResourceDrop
    {
        public int id, resource, amount, owner = -1, lockSeat = -1;
        public float x, depth;
        public string room;
    }

    /// Where the study resources come from. Machines leave 数据, organisms leave 样本; 文献 comes from clearing
    /// an elite room, the laboratory, a boss or a final. A playthrough pays about 31 in all (2026-12-08 loot plan; was about 36).
    internal static class StudyDrops
    {
        // A chapter pays ~21 mobs, an elite and a boss: ~1 + 1 + 1 per chapter, plus a 文献 per elite / boss clear.
        // MobWorth was .1 before 主创 2026-12-08 (中档 of the loot plan, with LevelDirector.BountyScale .08).
        // Tuning keys drop.mob, drop.elite, drop.boss, drop.clearTexts (Tuning.cs); a kill's worth is read when it spawns.
        internal static float MobWorth = .05f, EliteWorth = 1f, BossWorth = 1f;
        internal static int ClearTexts = 1;
        internal const float PickupRange = .75f, PickupDepth = .5f;

        static readonly HashSet<string> Machines = new HashSet<string>
        {
            "shieldmech", "tether", "twintether", "indicator", "camomech", "finpack", "eelbattery",
            "rusher", "armturret", "predictor", "concierge", "courier", "lockdown", "tapirmech",
        };

        internal static int ResourceOf(string prefix) => Machines.Contains(prefix ?? "") ? StudyResource.Data : StudyResource.Samples;

        internal static float WorthOf(EnemyTier tier) => tier switch
        {
            EnemyTier.Mob => MobWorth, EnemyTier.Elite => EliteWorth, _ => BossWorth
        };

        internal static bool ClearPaysTexts(NodeKind kind) =>
            kind == NodeKind.Elite || kind == NodeKind.Fun || kind == NodeKind.Boss || kind == NodeKind.Final;

        internal static bool Near(DepthBody body, float x, float depth) =>
            body && body.height < .6f && Mathf.Abs(body.x - x) < PickupRange && Mathf.Abs(body.depth - depth) < PickupDepth;

        internal static string Label(int resource, int amount) =>
            (amount > 0 ? "+" : "") + amount + " " + StudyResource.Names[Mathf.Clamp(resource, 0, StudyResource.Count - 1)];
    }

    /// The solo room's floor drops (LAN keeps them in the host's voyage). Lost when the room reloads.
    internal static class ResourceField
    {
        static readonly List<ResourceDrop> solo = new List<ResourceDrop>();
        static int nextId = 1;

        internal static IReadOnlyList<ResourceDrop> Solo => solo;
        /// Every new pile (the campaign playtest counts what a journey pays out, chapter by chapter).
        internal static event Action<ResourceDrop> Dropped;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { solo.Clear(); nextId = 1; }

        internal static void ClearSolo() => solo.Clear();

        internal static ResourceDrop DropSolo(int resource, int amount, float x, float depth, int lockSeat = -1)
        {
            if (!StudyResource.Valid(resource) || amount <= 0) return null;
            var drop = new ResourceDrop { id = nextId++, resource = resource, amount = amount, x = x, depth = depth, lockSeat = lockSeat };
            solo.Add(drop);
            Dropped?.Invoke(drop);
            return drop;
        }

        /// What this machine's player can see: in LAN only its own drops and the shared ones of the current room.
        internal static IEnumerable<ResourceDrop> Visible() => LanSession.InGame ? LanProgress.VisibleDrops() : solo;

        /// Solo: walk over a pile to take it. Returns the label of what was collected, or null.
        internal static string CollectSolo(PlayerController player, RunSkillGrowth growth)
        {
            if (!player || !player.IsAlive || growth == null) return null;
            string label = null;
            for (int i = solo.Count - 1; i >= 0; i--)
            {
                var d = solo[i];
                bool near = StudyDrops.Near(player.Body, d.x, d.depth);
                if (d.lockSeat >= 0) { if (!near) d.lockSeat = -1; continue; }
                if (!near) continue;
                growth.Add(d.resource, d.amount);
                solo.RemoveAt(i);
                label = StudyDrops.Label(d.resource, d.amount);
            }
            return label;
        }
    }

    /// Draws the visible floor drops: a glow in the resource's colour, its sign, and a bob. Placeholder art.
    public sealed class ResourceDropView : MonoBehaviour
    {
        sealed class Pile { public Transform root; public SpriteRenderer glow, core; public TextMesh label; public float seed; }
        readonly Dictionary<int, Pile> piles = new Dictionary<int, Pile>();
        readonly HashSet<int> seen = new HashSet<int>();
        static readonly SpriteFactory.Kind[] Shapes = { SpriteFactory.Kind.Square, SpriteFactory.Kind.Star, SpriteFactory.Kind.Blob };
        const float IconWidth = .64f;   // world units; a hero stands about 1.6 tall

        internal static ResourceDropView Attach(Transform parent)
        {
            var go = new GameObject("Resource drops");
            go.transform.SetParent(parent);
            return go.AddComponent<ResourceDropView>();
        }

        void LateUpdate()
        {
            seen.Clear();
            foreach (var d in ResourceField.Visible())
            {
                if (d == null || !StudyResource.Valid(d.resource)) continue;
                seen.Add(d.id);
                if (!piles.TryGetValue(d.id, out var pile)) piles[d.id] = pile = Make(d);
                var ground = new Vector3(d.x, DepthBody.ScreenY(d.depth), 0);
                float bob = Mathf.Sin((Time.time + pile.seed) * 3f) * .07f;
                pile.root.position = ground;
                pile.core.transform.position = ground + Vector3.up * (.42f + bob);
                // the glow is a flat ellipse on the floor (Make: .95 x .3), pulsing; a uniform scale had made it a round disc
                pile.glow.transform.localScale = new Vector3(.95f, .3f, .32f) / .32f * (1f + .12f * Mathf.Sin((Time.time + pile.seed) * 4f));
                pile.label.text = d.amount > 1 ? "×" + d.amount : "";
                int order = 1000 - Mathf.RoundToInt(d.depth * 100f);
                pile.glow.sortingOrder = order - 2; pile.core.sortingOrder = order + 2;
                pile.label.GetComponent<MeshRenderer>().sortingOrder = order + 3;
            }
            if (piles.Count == seen.Count) return;
            var gone = new List<int>();
            foreach (var id in piles.Keys) if (!seen.Contains(id)) gone.Add(id);
            foreach (var id in gone)
            {
                var pile = piles[id];
                if (pile.root) Destroy(pile.root.gameObject);
                piles.Remove(id);
            }
        }

        Pile Make(ResourceDrop d)
        {
            var color = StudyResource.Colors[d.resource];
            var root = new GameObject("drop " + StudyResource.Names[d.resource]).transform;
            root.SetParent(transform);
            var pile = new Pile { root = root, seed = d.id * .37f };
            var glowColor = color; glowColor.a = .45f;
            pile.glow = WorldUtil.Rect(root, "glow", root.position, new Vector2(.95f, .3f), glowColor, 0, SpriteFactory.Kind.Circle);
            pile.core = WorldUtil.Rect(root, "sign", root.position, new Vector2(.42f, .42f), color, 0, Shapes[d.resource]);
            // The resource's icon over its coloured glow; the coloured shape stays where the icon is missing.
            bool icon = GameSprites.Use(pile.core, StudyResource.Icons[d.resource], IconWidth);
            if (icon) pile.core.color = Color.white;
            float scale = pile.core.transform.localScale.x;
            var text = new GameObject("count");
            text.transform.SetParent(pile.core.transform, false);
            // on the icon: the count at its upper right, the same size on screen as beside the old shape
            text.transform.localPosition = icon ? new Vector3(.3f, .22f, 0) / scale : new Vector3(.9f, .6f, 0);
            pile.label = text.AddComponent<TextMesh>();
            pile.label.characterSize = icon ? .066f / scale : .05f; pile.label.fontSize = 48; pile.label.anchor = TextAnchor.MiddleLeft;
            pile.label.color = Color.white;
            pile.label.font = UiSkin.Font;
            if (UiSkin.Font) text.GetComponent<MeshRenderer>().sharedMaterial = UiSkin.Font.material;
            return pile;
        }
    }
}
