using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// Grabbable face marker. Renders as a procedural translucent polygon
    /// matching the face's actual corner shape. When grabbed, applies the
    /// translation delta to all of the face's corners (rigid face slide).
    ///
    /// The polygon mesh is rebuilt from current corner positions on demand,
    /// so non-square faces (post-extrude, post-subdivide, future primitives)
    /// will render correctly without changes to this script — the only
    /// assumption is convexity (fan triangulation from vertex 0).
    /// </summary>
    public class FaceHandle : MonoBehaviour
    {
        public EditableObject Owner { get; private set; }
        public int FaceId { get; private set; }
        public int[] CornerIds { get; private set; }
        public bool IsGrabbed => _visualState != null && _visualState.IsGrabbed;

        Mesh _polyMesh;
        XRGrabInteractable _grab;
        HandleVisualState _visualState;
        BoxCollider _boxCol;
        Vector3 _lastLocalPos;

        public static FaceHandle Build(Transform parent, int faceId, int[] cornerIds, EditableObject owner)
        {
            var go = new GameObject($"FaceHandle_{faceId}");
            go.transform.SetParent(parent, false);

            var meshFilter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // Translucent material so the user can see the cube through the
            // face overlay. HandleVisualState swaps the alpha-baked color per
            // state, but the material itself must be set up for transparency
            // up front (URP transparency requires several shader-keyword and
            // blend-mode tweaks).
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            ConfigureTransparentMaterial(mat);
            renderer.material = mat;

            var boxCol = go.AddComponent<BoxCollider>();

            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            var grab = go.AddComponent<XRGrabInteractable>();
            grab.movementType = XRGrabInteractable.MovementType.Instantaneous;
            grab.trackPosition = true;
            grab.trackRotation = false;
            grab.trackScale = false;
            grab.throwOnDetach = false;
            grab.useDynamicAttach = false;

            var visualState = go.AddComponent<HandleVisualState>();
            // Face palette: translucent olive idle, brighter on hover, white on grab.
            visualState.IdleColor    = new Color(0.302f, 0.565f, 0.478f, 0.25f);
            visualState.HoveredColor = new Color(0.42f,  0.75f,  0.62f,  0.50f);
            visualState.GrabbedColor = new Color(1f,     1f,     1f,     0.60f);

            var handle = go.AddComponent<FaceHandle>();
            handle.Owner = owner;
            handle.FaceId = faceId;
            handle.CornerIds = cornerIds;
            handle._grab = grab;
            handle._visualState = visualState;
            handle._boxCol = boxCol;
            handle._polyMesh = new Mesh { name = $"FaceHandleMesh_{faceId}" };
            meshFilter.sharedMesh = handle._polyMesh;
            handle.RebuildShape();
            return handle;
        }

        static void ConfigureTransparentMaterial(Material mat)
        {
            mat.SetFloat("_Surface", 1f); // 0=Opaque, 1=Transparent
            mat.SetFloat("_Blend", 0f);   // 0=Alpha blending
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            // Flat translucent panels don't need PBR shine.
            mat.SetFloat("_Smoothness", 0f);
        }

        /// <summary>
        /// Recompute the polygon mesh and collider from the current corner
        /// positions in the owner. The face handle's transform.localPosition
        /// is set to the polygon's centroid; mesh vertices are stored
        /// centroid-relative so XR translation moves the whole polygon.
        /// </summary>
        public void RebuildShape()
        {
            if (Owner == null || _polyMesh == null || CornerIds == null || CornerIds.Length < 3) return;

            Vector3 centroid = Vector3.zero;
            for (int i = 0; i < CornerIds.Length; i++)
            {
                centroid += Owner.GetCornerPosition(CornerIds[i]);
            }
            centroid /= CornerIds.Length;

            var verts = new Vector3[CornerIds.Length];
            for (int i = 0; i < CornerIds.Length; i++)
            {
                verts[i] = Owner.GetCornerPosition(CornerIds[i]) - centroid;
            }

            // Fan triangulation from vertex 0. Works for convex polygons; cube
            // faces are always convex. Future non-convex faces will need an
            // ear-clipping pass before this lands in Phase 1c primitives.
            var triCount = CornerIds.Length - 2;
            var tris = new int[triCount * 3];
            for (int i = 0; i < triCount; i++)
            {
                tris[i * 3 + 0] = 0;
                tris[i * 3 + 1] = i + 1;
                tris[i * 3 + 2] = i + 2;
            }

            _polyMesh.Clear();
            _polyMesh.vertices = verts;
            _polyMesh.triangles = tris;
            _polyMesh.RecalculateNormals();
            _polyMesh.RecalculateBounds();

            transform.localPosition = centroid;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            _lastLocalPos = centroid;

            if (_boxCol != null)
            {
                var bounds = _polyMesh.bounds;
                _boxCol.center = bounds.center;
                var size = bounds.size;
                // Inflate the collider's thinnest axis so users can still grab
                // a perfectly-flat face perpendicular to its plane.
                if (size.x < 0.01f) size.x = 0.01f;
                if (size.y < 0.01f) size.y = 0.01f;
                if (size.z < 0.01f) size.z = 0.01f;
                _boxCol.size = size;
            }
        }

        void LateUpdate()
        {
            if (Owner == null) return;
            var localPos = Owner.transform.InverseTransformPoint(transform.position);
            if (IsGrabbed)
            {
                var delta = localPos - _lastLocalPos;
                if (delta != Vector3.zero)
                {
                    Owner.OnFaceMoved(FaceId, delta);
                }
            }
            _lastLocalPos = localPos;
        }
    }
}
