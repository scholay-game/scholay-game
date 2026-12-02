// Builds the playable WeaponLab scene on a DNF-style depth floor: the rhino with its launcher,
// two target dummies at different depths, HUD.
// Menu: Scholay > Build Weapon Lab Scene   (rebuilds the "Lab" root; camera and light are kept)
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame.EditorTools
{
    public static class WeaponLabBuilder
    {
        const string Root = ProjectBootstrap.Root;

        [MenuItem("Scholay/Build Weapon Lab Scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.OpenScene(ProjectBootstrap.LabScene);
            var old = GameObject.Find("Lab");
            if (old) Object.DestroyImmediate(old);
            var lab = new GameObject("Lab");

            // depth floor: front edge at depth 0, back edge at MaxDepth; faint lines every 0.5 depth
            float front = DepthBody.FloorY, back = DepthBody.FloorY + DepthBody.MaxDepth * DepthBody.DepthToScreen;
            Rect(lab.transform, "BackWall", new Vector3(0, (back + 5.6f) / 2f, 0), new Vector2(20f, 5.6f - back), new Color32(0x8E, 0xAB, 0x96, 0xFF), -30);
            Rect(lab.transform, "Floor", new Vector3(0, (front - 0.5f + back + 0.3f) / 2f, 0), new Vector2(20f, back + 0.3f - front + 0.5f), new Color32(0x6E, 0x8F, 0x80, 0xFF), -20);
            Rect(lab.transform, "BackEdge", new Vector3(0, back + 0.3f, 0), new Vector2(20f, 0.06f), new Color32(0xD5, 0xF6, 0xE8, 0xFF), -19);
            for (float d = 0; d <= DepthBody.MaxDepth + 0.01f; d += 0.5f)
                Rect(lab.transform, "DepthLine", new Vector3(0, front + d * DepthBody.DepthToScreen, 0), new Vector2(20f, 0.02f), new Color32(0x5E, 0x7E, 0x70, 0xFF), -19);
            Rect(lab.transform, "FrontEdge", new Vector3(0, front - 0.75f, 0), new Vector2(20f, 0.5f), new Color32(0x37, 0x59, 0x53, 0xFF), -18);

            // player
            var rhino = new GameObject("Rhino");
            rhino.transform.SetParent(lab.transform);
            var rb = rhino.AddComponent<DepthBody>();
            rb.x = -4f; rb.depth = 1f;
            rb.shadow = Shadow(rhino.transform, 0.6f);
            rb.Sync();
            var view = rhino.AddComponent<LayeredCharacterView>();
            view.clip = AssetDatabase.LoadAssetAtPath<LayeredClip>(Root + "/Data/Actions/rhino-launcher-shoot.asset");
            view.weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(Root + "/Data/Weapons/launcher-tube.asset");
            view.holds = AssetDatabase.LoadAssetAtPath<HoldTable>(Root + "/Data/HoldTable.asset");
            view.sortingOrder = rb.SortingOrder;
            rhino.AddComponent<LabShooterController>();

            // two dummies: one on the rhino's depth line, one further back
            Dummy(lab.transform, "Dummy", 4f, 1f);
            Dummy(lab.transform, "DummyBack", 4f, 2.4f);

            // HUD canvas (screen space - camera, so camera captures include it)
            var canvasGo = new GameObject("HUD", typeof(RectTransform));
            canvasGo.transform.SetParent(lab.transform);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = Camera.main;
            canvas.planeDistance = 1f;
            canvas.sortingOrder = 5000;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ProjectBootstrap.RefWidth, ProjectBootstrap.RefHeight);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<DamageNumbers>();
            canvasGo.AddComponent<LabHud>();

            // the floor is deeper than the view: look at its front part, where the rhino and the dummies stand
            var cam = Camera.main;
            if (cam) cam.transform.position = new Vector3(0, PaintedRoom.RoomBottom + ProjectBootstrap.RefHeight / 2f / ProjectBootstrap.PixelsPerUnit, -10);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[LabBuilder] built " + ProjectBootstrap.LabScene);
        }

        static void Dummy(Transform parent, string name, float x, float depth)
        {
            var dummy = new GameObject(name);
            dummy.transform.SetParent(parent);
            dummy.transform.localScale = Vector3.one * 1.6f;
            var body = dummy.AddComponent<DepthBody>();
            body.x = x; body.depth = depth;
            body.shadow = Shadow(dummy.transform, 0.5f);
            body.Sync();
            var dsr = dummy.AddComponent<SpriteRenderer>();
            dsr.sortingOrder = body.SortingOrder;
            dsr.sharedMaterial = FlashMaterial();
            dummy.AddComponent<ProceduralSprite>().kind = SpriteFactory.Kind.Blob;
            var hit = dummy.AddComponent<Hittable>();
            hit.halfWidth = 0.5f;
            hit.bodyHeight = 0.9f;
        }

        static void Rect(Transform parent, string name, Vector3 pos, Vector2 size, Color color, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(size.x / 0.32f, size.y / 0.32f, 1);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.color = color;
            sr.sortingOrder = order;
            go.AddComponent<ProceduralSprite>().kind = SpriteFactory.Kind.Square;
        }

        /// Floor shadow: a separate object (not a child) so it ignores the owner's flip and squash.
        static Transform Shadow(Transform owner, float width)
        {
            var go = new GameObject(owner.name + "Shadow");
            go.transform.SetParent(owner.parent);
            go.transform.localScale = new Vector3(width / 0.32f, 0.16f / 0.32f, 1);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.color = new Color32(0x34, 0x53, 0x46, 0x66);
            sr.sortingOrder = -10;
            go.AddComponent<ProceduralSprite>().kind = SpriteFactory.Kind.Circle;
            return go.transform;
        }

        static Material FlashMaterial()
        {
            const string path = Root + "/Art/FX/SpriteFlash.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m) return m;
            m = new Material(Shader.Find("Scholay/SpriteFlash"));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
