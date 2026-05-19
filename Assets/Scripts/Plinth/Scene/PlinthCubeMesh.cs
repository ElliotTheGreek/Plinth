using UnityEngine;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// Procedural cube mesh with 24 verts (6 faces × 4 corners) so each
    /// face can carry its own normal for flat shading. Each of the 8 unique
    /// XYZ corner positions maps to 3 mesh-vertex indices, captured in
    /// <see cref="CornerToMeshIndices"/> so vertex-handle drags can update
    /// all 3 shared verts at once and the faces stay seamless.
    ///
    /// Corner indexing (matches a right-handed Y-up coordinate system):
    ///   0: (-1,-1,-1)  1: (+1,-1,-1)  2: (+1,+1,-1)  3: (-1,+1,-1)
    ///   4: (-1,-1,+1)  5: (+1,-1,+1)  6: (+1,+1,+1)  7: (-1,+1,+1)
    /// </summary>
    public static class PlinthCubeMesh
    {
        public const int CornerCount = 8;
        public const int MeshVertCount = 24;

        // Each corner's mesh-vertex indices.
        public static readonly int[][] CornerToMeshIndices = new int[CornerCount][];

        // Build a fresh mesh at the given half-extents.
        public static Mesh Build(float halfExtent = 0.1f)
        {
            // Corner positions in mesh-local space.
            var corners = new Vector3[CornerCount];
            corners[0] = new Vector3(-halfExtent, -halfExtent, -halfExtent);
            corners[1] = new Vector3(+halfExtent, -halfExtent, -halfExtent);
            corners[2] = new Vector3(+halfExtent, +halfExtent, -halfExtent);
            corners[3] = new Vector3(-halfExtent, +halfExtent, -halfExtent);
            corners[4] = new Vector3(-halfExtent, -halfExtent, +halfExtent);
            corners[5] = new Vector3(+halfExtent, -halfExtent, +halfExtent);
            corners[6] = new Vector3(+halfExtent, +halfExtent, +halfExtent);
            corners[7] = new Vector3(-halfExtent, +halfExtent, +halfExtent);

            // Each face is 4 corners + 2 triangles. Order: front, right, back, left, top, bottom.
            // Corner ids per face — counter-clockwise as viewed from outside, Unity convention.
            var faceCorners = new int[6 * 4]
            {
                3, 2, 1, 0,   // Front  (-Z)  normal (0,0,-1)
                2, 6, 5, 1,   // Right  (+X)  normal (+1,0,0)
                6, 7, 4, 5,   // Back   (+Z)  normal (0,0,+1)
                7, 3, 0, 4,   // Left   (-X)  normal (-1,0,0)
                3, 7, 6, 2,   // Top    (+Y)  normal (0,+1,0)
                4, 0, 1, 5,   // Bottom (-Y)  normal (0,-1,0)
            };

            var verts = new Vector3[MeshVertCount];
            var normals = new Vector3[MeshVertCount];
            var uvs = new Vector2[MeshVertCount];
            var tris = new int[6 * 6]; // 6 faces × 2 tris × 3 indices

            var faceNormals = new Vector3[6]
            {
                new Vector3(0, 0, -1), new Vector3(+1, 0, 0),
                new Vector3(0, 0, +1), new Vector3(-1, 0, 0),
                new Vector3(0, +1, 0), new Vector3(0, -1, 0),
            };

            // Reset corner-to-mesh-index map.
            for (int i = 0; i < CornerCount; i++)
            {
                CornerToMeshIndices[i] = new int[3];
            }
            var cornerSlot = new int[CornerCount]; // counter for each corner

            for (int f = 0; f < 6; f++)
            {
                int mvBase = f * 4;
                int triBase = f * 6;

                for (int k = 0; k < 4; k++)
                {
                    int cornerId = faceCorners[f * 4 + k];
                    int meshIdx = mvBase + k;
                    verts[meshIdx] = corners[cornerId];
                    normals[meshIdx] = faceNormals[f];
                    // UV: each face is its own (0,0)→(1,1) square.
                    uvs[meshIdx] = k switch
                    {
                        0 => new Vector2(0, 1),
                        1 => new Vector2(1, 1),
                        2 => new Vector2(1, 0),
                        _ => new Vector2(0, 0),
                    };
                    CornerToMeshIndices[cornerId][cornerSlot[cornerId]++] = meshIdx;
                }

                // Two triangles per face: 0,1,2 and 0,2,3.
                tris[triBase + 0] = mvBase + 0;
                tris[triBase + 1] = mvBase + 1;
                tris[triBase + 2] = mvBase + 2;
                tris[triBase + 3] = mvBase + 0;
                tris[triBase + 4] = mvBase + 2;
                tris[triBase + 5] = mvBase + 3;
            }

            var mesh = new Mesh { name = "PlinthCube" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Default unit-cube corner positions (matches Build's local space at
        /// halfExtent = 0.1, i.e. a 20 cm cube). Used by EditableObject when
        /// it spawns vertex handles before the user has touched anything.
        /// </summary>
        public static Vector3[] DefaultCorners(float halfExtent = 0.1f)
        {
            return new[]
            {
                new Vector3(-halfExtent, -halfExtent, -halfExtent),
                new Vector3(+halfExtent, -halfExtent, -halfExtent),
                new Vector3(+halfExtent, +halfExtent, -halfExtent),
                new Vector3(-halfExtent, +halfExtent, -halfExtent),
                new Vector3(-halfExtent, -halfExtent, +halfExtent),
                new Vector3(+halfExtent, -halfExtent, +halfExtent),
                new Vector3(+halfExtent, +halfExtent, +halfExtent),
                new Vector3(-halfExtent, +halfExtent, +halfExtent),
            };
        }
    }
}
