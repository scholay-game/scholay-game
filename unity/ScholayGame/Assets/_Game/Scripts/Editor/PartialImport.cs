// Imports only part of game-assets, for checkouts that do not hold every source file.
// CLI: Unity -batchmode -quit -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.PartialImport.Run [-rooms] [-actions id,id]
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class PartialImport
    {
        /// The figures of the story played in the game (scripts/pixellab_story.py), from an open editor: tools/unity exec ScholayGame.EditorTools.PartialImport.StoryStaging
        public static void StoryStaging()
        {
            var ids = new System.Collections.Generic.List<string>();
            foreach (var json in System.IO.Directory.GetFiles(GameAssetImporter.SourceDir, "*.json"))
                if (System.IO.File.ReadAllText(json).Contains("scripts/pixellab_story.py")) ids.Add(System.IO.Path.GetFileNameWithoutExtension(json));
            ids.Sort();
            GameAssetImporter.ImportActions(ids.ToArray());
            SceneArtImporter.ImportRooms("schoolroom", "dawnroad");
            foreach (var only in new[] { "room-schoolroom-*.png", "room-dawnroad-*.png", "room-c4h-boss-*.png", "room-t4-*.png", "story-prop-*.png", "story-ach-*.png" })
                GameAssetImporter.ImportSprites(System.IO.Path.Combine(GameAssetImporter.SourceDir, "sprites"), only);
            GameAssetImporter.ImportPortraits(System.IO.Path.Combine(GameAssetImporter.SourceDir, "portraits"));
            SceneArtImporter.RegisterPortraits("jiayi", "student", "gambler", "bigmeerkat", "kits", "apeknight-guard");
            Debug.Log("[PartialImport] story staging " + string.Join(" ", ids));
        }

        /// The second summons (scripts/pixellab_summons_v2.py), from an open editor: tools/unity exec ScholayGame.EditorTools.PartialImport.Summons
        public static void Summons()
        {
            var ids = new System.Collections.Generic.List<string>();
            foreach (var json in System.IO.Directory.GetFiles(GameAssetImporter.SourceDir, "summon-*.json"))
                if (System.IO.File.ReadAllText(json).Contains("summons-v2-pixellab")) ids.Add(System.IO.Path.GetFileNameWithoutExtension(json));
            GameAssetImporter.ImportActions(ids.ToArray());
            Debug.Log("[PartialImport] summons " + string.Join(" ", ids));
        }

        /// 巴克 and 装弹手 changing guns (scripts/pixellab_gun_exchange.py and pixellab_summons_v2.py buck-loader).
        public static void GunExchange()
        {
            var ids = new System.Collections.Generic.List<string> { "buck-gun-flying" };
            foreach (var json in System.IO.Directory.GetFiles(GameAssetImporter.SourceDir, "gorilla-shotgun-basic-swap*.json")) ids.Add(System.IO.Path.GetFileNameWithoutExtension(json));
            foreach (var json in System.IO.Directory.GetFiles(GameAssetImporter.SourceDir, "summon-buck-loader-*.json")) ids.Add(System.IO.Path.GetFileNameWithoutExtension(json));
            GameAssetImporter.ImportActions(ids.ToArray());
            Debug.Log("[PartialImport] gun exchange " + string.Join(" ", ids));
        }

        /// 牛犀犀's fists (scripts/rhino_fists.py).
        public static void RhinoFists()
        {
            var ids = new System.Collections.Generic.List<string>();
            foreach (var json in System.IO.Directory.GetFiles(GameAssetImporter.SourceDir, "rhino-*.json"))
                if (System.IO.File.ReadAllText(json).Contains("scripts/rhino_fists.py")) ids.Add(System.IO.Path.GetFileNameWithoutExtension(json));
            GameAssetImporter.ImportActions(ids.ToArray());
            Debug.Log("[PartialImport] rhino fists " + string.Join(" ", ids));
        }

        /// The runs of the summons that go after their hero (12-24).
        public static void SummonRuns()
        {
            var ids = new System.Collections.Generic.List<string>();
            foreach (var json in System.IO.Directory.GetFiles(GameAssetImporter.SourceDir, "summon-*-run.json"))
                if (!json.Contains("buck-loader") && !json.Contains("rhino-")) ids.Add(System.IO.Path.GetFileNameWithoutExtension(json));
            GameAssetImporter.ImportActions(ids.ToArray());
            Debug.Log("[PartialImport] runs " + string.Join(" ", ids));
        }

        /// The heroes on a friend's back (scripts/cut_ride.py).
        public static void Riders()
        {
            var ids = new System.Collections.Generic.List<string>();
            foreach (var json in System.IO.Directory.GetFiles(GameAssetImporter.SourceDir, "*-ride*.json"))
                if (System.IO.File.ReadAllText(json).Contains("cut_ride.py")) ids.Add(System.IO.Path.GetFileNameWithoutExtension(json));
            GameAssetImporter.ImportActions(ids.ToArray());
            Debug.Log("[PartialImport] riders " + string.Join(" ", ids));
        }
        /// 越狱猩猩 shoved back behind his door (12-24).
        /// The heroes' motions drawn again (12-25: wrongly drawn or too stiff).
        public static void HeroMotions() => GameAssetImporter.ImportActions(new[] {
            "gorilla-shotgun-basic-armed-dodge", "rhino-schoolbag-dodge", "giraffe-bow-leaf-armed-dodge", "gorilla-shotgun-basic-armed-hurt", "giraffe-bow-leaf-armed-hurt",
            "giraffe-bow-leaf-armed-air", "zebra-sword-peach-melee-2", "zebra-sword-peach-air-melee", "gorilla-shotgun-basic-melee-1", "gorilla-shotgun-basic-melee-2",
            "gorilla-shotgun-basic-melee-3", "gorilla-knockdown", "rhino-schoolbag-knockdown", "giraffe-knockdown", "zebra-knockdown",
            "zebra-sword-peach-air-shot-forward", "zebra-sword-peach-air-shot-down", "giraffe-bow-leaf-walk-fire", "giraffe-bow-leaf-air-shot-forward", "zebra-getup", "rhino-victory" });
        /// 巴克's 速射 guns (12-25).
        public static void BuckGuns() => GameAssetImporter.ImportActions(System.Array.ConvertAll(new[] { "origin-draw", "ts12-draw", "uzi-draw", "origin-empty", "uzi-both", "origin-air-down", "ts12-air-down", "uzi-air-down",
            "origin-kick-walk", "ts12-kick-walk", "uzi-kick-walk", "uzi-forward", "uzi-walk", "uzi-air", "ts12-hip" }, id => "gorilla-" + id));
        /// 招式动作 (12-25), move by move.
        public static void BuckShoulder() => GameAssetImporter.ImportActions(new[] { "gorilla-shoulder-guard", "gorilla-shoulder-hold", "gorilla-shoulder-jolt" });
        /// 热烈's own skill motions (scripts/pixellab_relie_motions.py, 12-25).
        public static void RelieMotions()
        {
            var ids = new System.Collections.Generic.List<string>();
            foreach (var json in System.IO.Directory.GetFiles(GameAssetImporter.SourceDir, "zebra-*.json"))
                if (System.IO.File.ReadAllText(json).Contains("relie-motions-pixellab")) ids.Add(System.IO.Path.GetFileNameWithoutExtension(json));
            GameAssetImporter.ImportActions(ids.ToArray());
            Debug.Log("[PartialImport] 热烈 " + string.Join(" ", ids));
        }
        public static void RhinoMoves() => GameAssetImporter.ImportActions(System.Array.ConvertAll(new[] { "meteor-draw", "meteor-stow", "meteor-spin-1", "meteor-spin-2", "meteor-spin-3", "meteor-spin-walk", "meteor-spin-air",
            "gatling-draw", "gatling-stow", "car-hop", "storm-turn" }, id => "rhino-" + id));
        public static void YamiMoves() => GameAssetImporter.ImportActions(System.Array.ConvertAll(new[] { "demon-shot", "mortar-shot", "judgment-shot", "ranger-slide", "ranger-knife", "blackhand-crush", "homing-rise",
            "sword-send-1", "sword-send-2", "sword-send-walk", "sword-send-air", "rain-shot-1", "rain-shot-2", "rain-shot-walk", "rain-shot-air" }, id => "giraffe-" + id));
        public static void SmallGaps() => GameAssetImporter.ImportActions(new[] { "gorilla-double-charge", "gorilla-double-air", "gorilla-inch-coil", "rhino-lever", "giraffe-back-kick", "giraffe-trip-shot" });
        public static void BuckHeavy() => GameAssetImporter.ImportActions(new[] { "gorilla-croc-draw", "gorilla-croc-spray", "gorilla-croc-off", "gorilla-twin-draw", "gorilla-twin-fire", "gorilla-twin-off", "gorilla-quad-draw", "gorilla-quad-fire", "gorilla-quad-off" });
        public static void OrangutanBrace() => GameAssetImporter.ImportActions(new[] { "summon-buck-jailbreaker-brace" });

        public static void Run()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-rooms") SceneArtImporter.ImportAll(GameAssetImporter.SourceDir);
                if (args[i] == "-actions" && i + 1 < args.Length) GameAssetImporter.ImportActions(args[i + 1].Split(','));
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PartialImport] done");
        }
    }
}
