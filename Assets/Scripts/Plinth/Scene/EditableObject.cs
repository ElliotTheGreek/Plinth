using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;
using Plinth.VR.Services;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// A single editable Plinth scene object. Currently hardcoded to a cube
    /// primitive — Phase 1's "Hello, world." Future phases add other
    /// primitives via the IEditableTopology interface (Phase 1c).
    ///
    /// Three modes of interaction:
    ///
    ///   - PlinthEditMode.Mode.Object  → root XRGrabInteractable active,
    ///     handle groups hidden. Grab and move/rotate/scale the whole cube
    ///     (two-handed scale via XRGeneralGrabTransformer).
    ///
    ///   - PlinthEditMode.Mode.Edit + SubMode.Vertex → 8 vertex spheres
    ///     visible. Grab a sphere to move 1 corner.
    ///
    ///   - PlinthEditMode.Mode.Edit + SubMode.Edge → 12 edge cylinders
    ///     visible. Grab one to rigid-slide both endpoint corners by the
    ///     same delta.
    ///
    ///   - PlinthEditMode.Mode.Edit + SubMode.Face → 6 face polygons
    ///     visible. Grab one to rigid-slide all corners of that face by the
    ///     same delta.
    ///
    /// All 26 handles are spawned at Awake and parked under three group
    /// transforms (vertex / edge / face). Only the active group is
    /// SetActive(true) at any time, so XRI's hover/select detection only
    /// runs on the currently-relevant handle set.
    /// </summary>
    public class EditableObject : MonoBehaviour
    {
        public float HalfExtent = 0.1f;

        Mesh _mesh;
        Vector3[] _verts;
        Vector3[] _cornerPositions;
        XRGrabInteractable _rootGrab;
        MeshCollider _meshCollider;

        Transform _vertexHandlesRoot;
        Transform _edgeHandlesRoot;
        Transform _faceHandlesRoot;
        readonly List<VertexHandle> _vertexHandles = new List<VertexHandle>();
        readonly List<EdgeHandle> _edgeHandles = new List<EdgeHandle>();
        readonly List<FaceHandle> _faceHandles = new List<FaceHandle>();

        public static EditableObject Spawn(Vector3 worldPosition, Quaternion worldRotation, Transform parent = null)
        {
            var go = new GameObject("EditableObject_Cube");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPosition, worldRotation);
            return go.AddComponent<EditableObject>();
        }

        void Awake()
        {
            BuildMesh();
            BuildRootGrab();
            BuildVertexHandles();
            BuildEdgeHandles();
            BuildFaceHandles();
            BuildSubModeIndicator();
            RefreshActiveHandleGroup();
        }

        void BuildSubModeIndicator()
        {
            SubModeIndicator.Build(this);
        }

        void OnEnable()
        {
            PlinthEditMode.ModeChanged += OnModeChanged;
            PlinthEditMode.SubModeChanged += OnSubModeChanged;
        }

        void OnDisable()
        {
            PlinthEditMode.ModeChanged -= OnModeChanged;
            PlinthEditMode.SubModeChanged -= OnSubModeChanged;
        }

        void OnModeChanged(PlinthEditMode.Mode _) => RefreshActiveHandleGroup();
        void OnSubModeChanged(PlinthEditMode.SubMode _) => RefreshActiveHandleGroup();

        public Vector3 GetCornerPosition(int cornerId) => _cornerPositions[cornerId];

        void BuildMesh()
        {
            _mesh = PlinthCubeMesh.Build(HalfExtent);
            _verts = _mesh.vertices;
            _cornerPositions = PlinthCubeMesh.DefaultCorners(HalfExtent);

            var mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = _mesh;

            var mr = gameObject.AddComponent<MeshRenderer>();
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.color = new Color(0.85f, 0.85f, 0.85f, 1f);
            mr.material = mat;

            _meshCollider = gameObject.AddComponent<MeshCollider>();
            _meshCollider.sharedMesh = _mesh;
            _meshCollider.convex = true; // required for kinematic Rigidbody on the cube
        }

        void BuildRootGrab()
        {
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            _rootGrab = gameObject.AddComponent<XRGrabInteractable>();
            _rootGrab.movementType = XRGrabInteractable.MovementType.Instantaneous;
            _rootGrab.trackPosition = true;
            _rootGrab.trackRotation = true;
            _rootGrab.trackScale = true;
            _rootGrab.throwOnDetach = false;
            _rootGrab.useDynamicAttach = true;
            _rootGrab.selectMode = InteractableSelectMode.Multiple;

            var transformer = gameObject.AddComponent<XRGeneralGrabTransformer>();
            transformer.allowTwoHandedScaling = true;
            transformer.allowTwoHandedRotation = XRGeneralGrabTransformer.TwoHandedRotationMode.FirstHandDirectedTowardsSecondHand;
            transformer.thresholdMoveRatioForScale = 0f;
            transformer.clampScaling = false;
        }

        void BuildVertexHandles()
        {
            var rootGo = new GameObject("VertexHandles");
            rootGo.transform.SetParent(transform, false);
            _vertexHandlesRoot = rootGo.transform;
            for (int i = 0; i < PlinthCubeMesh.CornerCount; i++)
            {
                var h = VertexHandle.Build(_vertexHandlesRoot, i, _cornerPositions[i], this);
                _vertexHandles.Add(h);
            }
        }

        void BuildEdgeHandles()
        {
            var rootGo = new GameObject("EdgeHandles");
            rootGo.transform.SetParent(transform, false);
            _edgeHandlesRoot = rootGo.transform;
            for (int i = 0; i < PlinthCubeMesh.EdgesByCorner.Length; i++)
            {
                var pair = PlinthCubeMesh.EdgesByCorner[i];
                var h = EdgeHandle.Build(_edgeHandlesRoot, i, pair[0], pair[1], this);
                _edgeHandles.Add(h);
            }
        }

        void BuildFaceHandles()
        {
            var rootGo = new GameObject("FaceHandles");
            rootGo.transform.SetParent(transform, false);
            _faceHandlesRoot = rootGo.transform;
            for (int i = 0; i < PlinthCubeMesh.FacesByCorner.Length; i++)
            {
                var cornerIds = PlinthCubeMesh.FacesByCorner[i];
                var h = FaceHandle.Build(_faceHandlesRoot, i, cornerIds, this);
                _faceHandles.Add(h);
            }
        }

        /// <summary>
        /// Show the right handle group for the current Mode + SubMode, hide
        /// the others, and rebuild the now-visible group from current corner
        /// data (so visuals are coherent even if corners moved while this
        /// group was hidden).
        /// </summary>
        void RefreshActiveHandleGroup()
        {
            var mode = PlinthEditMode.Current;
            var sub = PlinthEditMode.CurrentSubMode;
            bool inEdit = mode == PlinthEditMode.Mode.Edit;

            if (_rootGrab != null) _rootGrab.enabled = !inEdit;

            bool vertexActive = inEdit && sub == PlinthEditMode.SubMode.Vertex;
            bool edgeActive   = inEdit && sub == PlinthEditMode.SubMode.Edge;
            bool faceActive   = inEdit && sub == PlinthEditMode.SubMode.Face;

            if (_vertexHandlesRoot != null) _vertexHandlesRoot.gameObject.SetActive(vertexActive);
            if (_edgeHandlesRoot   != null) _edgeHandlesRoot.gameObject.SetActive(edgeActive);
            if (_faceHandlesRoot   != null) _faceHandlesRoot.gameObject.SetActive(faceActive);

            if (vertexActive)
            {
                for (int i = 0; i < _vertexHandles.Count; i++)
                {
                    _vertexHandles[i].transform.localPosition = _cornerPositions[i];
                }
            }
            else if (edgeActive)
            {
                for (int i = 0; i < _edgeHandles.Count; i++) _edgeHandles[i].RebuildShape();
            }
            else if (faceActive)
            {
                for (int i = 0; i < _faceHandles.Count; i++) _faceHandles[i].RebuildShape();
            }

            PlinthLogger.Info("Editable", $"Mode={mode} SubMode={sub}");
        }

        /// <summary>Called by VertexHandle when its corner moves to an absolute mesh-local position.</summary>
        public void OnVertexMoved(int cornerId, Vector3 newLocalPos)
        {
            if (cornerId < 0 || cornerId >= PlinthCubeMesh.CornerCount) return;
            _cornerPositions[cornerId] = newLocalPos;
            ApplyCornersToMesh();
            RefreshVisibleNeighborHandles();
        }

        /// <summary>Called by EdgeHandle while grabbed. deltaLocal is the per-frame motion.</summary>
        public void OnEdgeMoved(int edgeId, Vector3 deltaLocal)
        {
            if (edgeId < 0 || edgeId >= PlinthCubeMesh.EdgesByCorner.Length) return;
            var pair = PlinthCubeMesh.EdgesByCorner[edgeId];
            _cornerPositions[pair[0]] += deltaLocal;
            _cornerPositions[pair[1]] += deltaLocal;
            ApplyCornersToMesh();
            RefreshVisibleNeighborHandles();
        }

        /// <summary>Called by FaceHandle while grabbed. deltaLocal is the per-frame motion.</summary>
        public void OnFaceMoved(int faceId, Vector3 deltaLocal)
        {
            if (faceId < 0 || faceId >= PlinthCubeMesh.FacesByCorner.Length) return;
            var corners = PlinthCubeMesh.FacesByCorner[faceId];
            for (int i = 0; i < corners.Length; i++)
            {
                _cornerPositions[corners[i]] += deltaLocal;
            }
            ApplyCornersToMesh();
            RefreshVisibleNeighborHandles();
        }

        void ApplyCornersToMesh()
        {
            for (int c = 0; c < PlinthCubeMesh.CornerCount; c++)
            {
                var indices = PlinthCubeMesh.CornerToMeshIndices[c];
                var pos = _cornerPositions[c];
                for (int j = 0; j < indices.Length; j++)
                {
                    _verts[indices[j]] = pos;
                }
            }
            _mesh.vertices = _verts;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            if (_meshCollider != null)
            {
                _meshCollider.sharedMesh = null;
                _meshCollider.sharedMesh = _mesh;
            }
        }

        /// <summary>
        /// After any corner movement, refresh handles in the visible group so
        /// their shapes stay coherent. Skips whichever handle is currently
        /// grabbed (XRI owns its transform during a grab).
        /// </summary>
        void RefreshVisibleNeighborHandles()
        {
            if (PlinthEditMode.Current != PlinthEditMode.Mode.Edit) return;
            var sub = PlinthEditMode.CurrentSubMode;

            if (sub == PlinthEditMode.SubMode.Vertex)
            {
                for (int i = 0; i < _vertexHandles.Count; i++)
                {
                    var h = _vertexHandles[i];
                    if (!h.IsGrabbed) h.transform.localPosition = _cornerPositions[i];
                }
            }
            else if (sub == PlinthEditMode.SubMode.Edge)
            {
                for (int i = 0; i < _edgeHandles.Count; i++)
                {
                    if (!_edgeHandles[i].IsGrabbed) _edgeHandles[i].RebuildShape();
                }
            }
            else
            {
                for (int i = 0; i < _faceHandles.Count; i++)
                {
                    if (!_faceHandles[i].IsGrabbed) _faceHandles[i].RebuildShape();
                }
            }
        }

        /// <summary>Restore the cube to its canonical starting shape.</summary>
        public void ResetShape()
        {
            var canonical = PlinthCubeMesh.DefaultCorners(HalfExtent);
            for (int i = 0; i < PlinthCubeMesh.CornerCount; i++)
            {
                _cornerPositions[i] = canonical[i];
            }
            ApplyCornersToMesh();

            // Re-snap all handle visuals from the canonical positions, even
            // hidden ones, so the next sub-mode switch shows them in the
            // right place without a one-frame jitter.
            for (int i = 0; i < _vertexHandles.Count; i++)
            {
                if (_vertexHandles[i] != null) _vertexHandles[i].transform.localPosition = canonical[i];
            }
            for (int i = 0; i < _edgeHandles.Count; i++) _edgeHandles[i]?.RebuildShape();
            for (int i = 0; i < _faceHandles.Count; i++) _faceHandles[i]?.RebuildShape();

            PlinthLogger.Info("Editable", "Cube reset to unit shape");
        }
    }
}
