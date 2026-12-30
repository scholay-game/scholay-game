// The figures of the story (scripts/pixellab_story.py) put into a painted room in play mode, to see their size and where their feet stand.
//   Library/StoryStaging.txt, one figure a line: <action> <x> <depth> <height> <1 right | -1 left> [<frame>, without one it plays]
//     or a sprite of Resources/Sprites at its centre: sprite <name> <x> <y> [<sorting order>, -33 on the wall and the floor]
//   tools/unity do roomart k=t1 ; tools/unity exec ScholayGame.EditorTools.StoryStagingShot.Put ; tools/unity do roomshot path=...
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class StoryStagingShot
    {
        const string List = "Library/StoryStaging.txt";

        public static void Put()
        {
            var old = GameObject.Find("story staging");
            if (old) Object.DestroyImmediate(old);
            var assets = Object.FindFirstObjectByType<GameAssets>();
            if (!Application.isPlaying || !assets) { Debug.LogError("[StoryStaging] play mode only"); return; }
            var root = new GameObject("story staging").transform;
            foreach (var line in File.ReadAllLines(List))
            {
                var p = line.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
                float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                if (p.Length >= 4 && p[0] == "sprite")
                {
                    var art = GameSprites.Get(p[1]);
                    if (!art) { Debug.LogError("[StoryStaging] no sprite " + p[1]); continue; }
                    var patch = new GameObject(p[1]).AddComponent<SpriteRenderer>();
                    patch.transform.SetParent(root);
                    patch.sprite = art; patch.sortingOrder = p.Length > 4 ? int.Parse(p[4]) : -33;
                    patch.transform.position = new Vector3(F(2), F(3), 0f) + patch.transform.position - patch.bounds.center;
                    continue;
                }
                if (p.Length < 5) continue;
                var clip = assets.Clip(p[0]);
                if (!clip || clip.id != p[0]) { Debug.LogError("[StoryStaging] no action " + p[0]); continue; }
                var go = new GameObject(p[0]);
                go.transform.SetParent(root);
                var body = go.AddComponent<DepthBody>();
                body.x = F(1); body.depth = F(2); body.height = F(3);
                if (body.height <= 0f) body.shadow = WorldUtil.Shadow(go.transform, 0.7f);
                go.transform.localScale = new Vector3(F(4), 1f, 1f);
                var view = go.AddComponent<LayeredCharacterView>();
                view.holds = assets.holds;
                view.SetMaterial(assets.flashMaterial);
                view.showWeapon = false;
                view.clip = clip;
                view.frame = p.Length > 5 ? int.Parse(p[5]) : 0;
                view.Apply();
                if (p.Length <= 5) go.AddComponent<NpcIdle>().Init(view, clip, body);
                else body.Sync();
            }
            Debug.Log("[StoryStaging] " + root.childCount);
        }
    }
}
