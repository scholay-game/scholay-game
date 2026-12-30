using System;
using System.Linq;
using Unity.Behavior;
using Unity.Behavior.GraphFramework;
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    /// Builds the mobs' behaviour graph (Behavior/MobBrain.asset; the game loads Resources/Behavior/MobBrain.asset, the same without
    /// the graph editor's half, whose scripts a player has not got: issue 444; Enemy.Brain.cs) from code, so it can be rebuilt
    /// after a node changes and read in Unity's Behavior graph editor (double-click the asset):
    ///   开始（一直重复）→ 依次：没发现 → 发现 → 先试：走回原处 / 依次：靠近 → 出手 → 收招
    public static class MobBrainGraphBuilder
    {
        public const string Path = "Assets/_Game/Behavior/MobBrain.asset", Played = "Assets/_Game/Resources/Behavior/MobBrain.asset";

        /// The runtime graph and its blackboard out of `Path`, with the same ids, into the file the game loads.
        [MenuItem("Scholay/Write Mob Brain For The Game")]
        public static void WritePlayed()
        {
            var parts = System.Text.RegularExpressions.Regex.Split(System.IO.File.ReadAllText(Path), "(?m)^(?=--- !u!)");
            System.IO.File.WriteAllText(Played, string.Concat(parts.Where(d => !d.Contains("m_EditorClassIdentifier: Unity.Behavior.Authoring::"))));
            AssetDatabase.ImportAsset(Played);
        }

        [MenuItem("Scholay/Build Mob Brain Graph")]
        public static void Build()
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            AssetDatabase.DeleteAsset(Path);
            var graph = ScriptableObject.CreateInstance<BehaviorAuthoringGraph>();
            graph.name = "MobBrain";
            AssetDatabase.CreateAsset(graph, Path);
            graph = AssetDatabase.LoadAssetAtPath<BehaviorAuthoringGraph>(Path);
            if (graph.Roots.Count == 0) graph.CreateNode(typeof(StartNodeModel), Vector2.zero, null, new object[] { Unity.Behavior.NodeRegistry.GetInfo(typeof(Start)) });
            var start = (StartNodeModel)graph.Roots[0];
            start.Repeat = true;
            start.Position = new Vector2(0, 0);

            var main = Add(graph, typeof(SequenceComposite), start, new Vector2(0, 140));
            Add(graph, typeof(MobUnawareAction), main, new Vector2(-520, 300));
            Add(graph, typeof(MobNoticeAction), main, new Vector2(-260, 300));
            var choose = Add(graph, typeof(SelectorComposite), main, new Vector2(80, 300));
            Add(graph, typeof(MobLeashAction), choose, new Vector2(-120, 460));
            var fight = Add(graph, typeof(SequenceComposite), choose, new Vector2(240, 460));
            Add(graph, typeof(MobApproachAction), fight, new Vector2(60, 620));
            Add(graph, typeof(MobStrikeAction), fight, new Vector2(260, 620));
            Add(graph, typeof(MobRecoverAction), fight, new Vector2(460, 620));

            graph.SaveAsset();
            var runtime = graph.BuildRuntimeGraph(true);
            EditorUtility.SetDirty(graph);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            WritePlayed();
            var loaded = AssetDatabase.LoadAllAssetsAtPath(Path).OfType<BehaviorGraph>().FirstOrDefault();
            Debug.Log($"[MobBrain] built {Path}: {graph.Nodes.Count} nodes, runtime graph {(loaded ? "saved" : runtime ? "built but not saved" : "missing")}");
        }

        static BehaviorGraphNodeModel Add(BehaviorAuthoringGraph graph, Type node, NodeModel parent, Vector2 at)
        {
            var info = Unity.Behavior.NodeRegistry.GetInfo(node) ?? throw new InvalidOperationException("no node info for " + node.Name);
            var port = parent.OutputPortModels.First();
            return (BehaviorGraphNodeModel)graph.CreateNode(info.ModelType, at, port, new object[] { info });
        }
    }
}
