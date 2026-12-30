using UnityEngine;

namespace ScholayGame
{
    /// A room floor drawn in perspective from one tileable top-down texture, using the same depth rule as the actors
    /// (DepthBody.ScreenY / Scale): each tile row is exactly as tall on screen as a hero standing on it is scaled, and the
    /// joints that run away from the wall lean toward a vanishing point over the room's centre. The floor is fixed in the
    /// world (it does not slide with the camera), so feet never skate on it.
    /// Built by PaintedRoom when a room has a floor tile (scene folder: floor-tile.png).
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class PerspectiveFloor : MonoBehaviour
    {
        /// World x and depth covered by one repeat of the texture.
        public const float TileWidth = 4.8f, TileDepth = 3.2f;
        const float StepX = 0.4f, StepDepth = 0.2f;   // mesh grid: fine enough that the texture never visibly bends

        public static PerspectiveFloor Build(Transform parent, Sprite tile, Material material, float minX, float maxX,
                                             float topY, int order, float phase = 0f)
        {
            var go = new GameObject("Perspective Floor");
            go.transform.SetParent(parent, false);
            var floor = go.AddComponent<PerspectiveFloor>();
            var tex = tile.texture;
            tex.wrapMode = TextureWrapMode.Repeat;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            var block = new MaterialPropertyBlock();
            block.SetTexture("_MainTex", tex);
            mr.SetPropertyBlock(block);
            mr.sortingOrder = order;
            go.GetComponent<MeshFilter>().sharedMesh = floor.mesh = MakeMesh(minX, maxX, DepthBody.DepthAt(topY), phase);
            floor.seam = MakeSeamShade(go.transform, material, minX, maxX, topY, order + 1);
            current = floor; FloorDecal.SetLean(true, (minX + maxX) / 2f);   // floor marks lean with these joints
            return floor;
        }

        /// The soft shadow over the floor-wall seam: how far it reaches below / above the wall base, and how dark it gets.
        const float SeamBelow = 0.7f, SeamAbove = 0.3f, SeamDark = 0.55f;

        Mesh mesh, seam;
        static PerspectiveFloor current;   // the newest floor; an old room's floor is destroyed after the next one is built
        void OnDestroy()
        {
            if (mesh) Destroy(mesh); if (seam) Destroy(seam);
            if (current == this) { current = null; FloorDecal.SetLean(false, 0f); }
        }

        /// A dark band laid across the wall base, half on the floor and a little up the wall, so the two read as one corner
        /// in shadow instead of two pictures butted together. Same material as the floor, untextured, alpha from vertex colours.
        /// The same seam shadow under a painted (untiled) floor; freed with the room.
        internal static void SeamShade(Transform parent, Material material, float minX, float maxX, float topY, int order)
        {
            var m = MakeSeamShade(parent, material, minX, maxX, topY, order);
            parent.gameObject.AddComponent<MeshKeeper>().mesh = m;
        }

        static Mesh MakeSeamShade(Transform parent, Material material, float minX, float maxX, float topY, int order)
        {
            var go = new GameObject("Seam Shade");
            go.transform.SetParent(parent, false);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            var block = new MaterialPropertyBlock();
            block.SetTexture("_MainTex", Texture2D.whiteTexture);
            mr.SetPropertyBlock(block);
            mr.sortingOrder = order;
            float[] ys = { topY - SeamBelow, topY - SeamBelow * 0.45f, topY, topY + SeamAbove };
            float[] alphas = { 0f, SeamDark * 0.35f, SeamDark, 0f };
            // the left end stands apart (BareLeft): from its first column to its third the shadow can be let go
            float[] xs = { minX - 1f, minX + SideWall - .9f, minX + SideWall, maxX + 1f };
            var verts = new Vector3[16]; var colors = new Color[16]; var uvs = new Vector2[16];
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                {
                    verts[r * 4 + c] = new Vector3(xs[c], ys[r], 0f);
                    colors[r * 4 + c] = new Color(0f, 0f, 0f, alphas[r]);
                }
            var tris = new int[54];
            for (int r = 0, t = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                {
                    int a = r * 4 + c;
                    tris[t++] = a; tris[t++] = a + 4; tris[t++] = a + 1;
                    tris[t++] = a + 1; tris[t++] = a + 4; tris[t++] = a + 5;
                }
            var m = new Mesh { name = "PerspectiveFloorSeam", vertices = verts, colors = colors, uv = uvs, triangles = tris };
            m.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = m;
            return m;
        }

        /// How far a side wall painted at the room's left end reaches (SideWay.Painted): its foot runs aslant, with its own shadow
        /// painted, so the straight shadow of the back wall's foot must not cross it (and the door in it).
        const float SideWall = 4.2f;
        internal static void BareLeft(Transform world, bool bare)
        {
            foreach (var mf in world.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name != "Seam Shade") continue;
                var colors = mf.sharedMesh.colors;
                for (int r = 0; r < 4; r++)
                    for (int c = 0; c < 2; c++) colors[r * 4 + c].a = bare ? 0f : colors[r * 4 + 2].a;
                mf.sharedMesh.colors = colors;
            }
        }

        /// Horizontal position of logical x at a depth: the floor converges toward the room's centre in step with Scale.
        static float Lean(float x, float depth, float centre) => centre + (x - centre) * (1f - (1f - DepthBody.FarScale) * depth / DepthBody.MaxDepth);

        static Mesh MakeMesh(float minX, float maxX, float backDepth, float phase)
        {
            // logical x range wide enough that the narrowed back edge still reaches both side walls
            float centre = (minX + maxX) / 2f;
            float shrinkAtBack = 1f - (1f - DepthBody.FarScale) * backDepth / DepthBody.MaxDepth;
            float half = (maxX - minX) / 2f / shrinkAtBack + StepX;
            // the front edge is below depth 0: the floor runs on to the bottom of the screen (PaintedRoom.RoomBottom)
            float frontDepth = DepthBody.DepthAt(PaintedRoom.RoomBottom) - StepDepth;
            int cols = Mathf.CeilToInt(2f * half / StepX), rows = Mathf.CeilToInt((backDepth - frontDepth) / StepDepth);
            var verts = new Vector3[(cols + 1) * (rows + 1)];
            var uvs = new Vector2[verts.Length];
            for (int r = 0; r <= rows; r++)
            {
                float d = Mathf.Min(frontDepth + r * StepDepth, backDepth), y = DepthBody.ScreenY(d);
                for (int c = 0; c <= cols; c++)
                {
                    float x = centre - half + c * StepX;
                    int i = r * (cols + 1) + c;
                    verts[i] = new Vector3(Lean(x, d, centre), y, 0f);
                    uvs[i] = new Vector2(x / TileWidth, d / TileDepth + phase);
                }
            }
            var tris = new int[cols * rows * 6];
            for (int r = 0, t = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int a = r * (cols + 1) + c, b = a + 1, up = a + cols + 1, upb = up + 1;
                    tris[t++] = a; tris[t++] = up; tris[t++] = b;
                    tris[t++] = b; tris[t++] = up; tris[t++] = upb;
                }
            // a little darker toward the back: the far end recedes (the seam shadow itself is MakeSeamShade)
            var colors = new Color[verts.Length];
            for (int r = 0; r <= rows; r++)
            {
                float d = Mathf.Min(frontDepth + r * StepDepth, backDepth);
                float k = Mathf.Lerp(1f, 0.82f, d / backDepth);
                var c = new Color(k, k, k, 1f);
                for (int col = 0; col <= cols; col++) colors[r * (cols + 1) + col] = c;
            }
            var m = new Mesh { name = "PerspectiveFloor" };
            m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.vertices = verts; m.uv = uvs; m.colors = colors; m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }
    }

    /// Destroys a runtime mesh together with its owner.
    class MeshKeeper : MonoBehaviour
    {
        internal Mesh mesh;
        void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
