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
    /// primitive — Phase 1's "Hello, world." Future phases add sphere,
    /// cylinder, glTF-loaded meshes, etc.
    ///
    /// Two interaction modes:
    ///   - <see cref="PlinthEditMode.Mode.Object"/> — XRGrabInteractable on
    ///     the root is active; vertex handles are hidden. Grab and move the
    ///     whole cube.
    ///   - <see cref="PlinthEditMode.Mode.Edit"/> — root grab is disabled;
    ///     8 vertex handles spawn at the corners. Grab a handle to move
    ///     that corner; the mesh recomputes in real time.
    /// </summary>
    public class EditableObject : MonoBehaviour
    {
        public float HalfExtent = 0.1f; // 20 cm cube by default.

        Mesh _mesh;
        Vector3[] _verts;
        Vector3[] _cornerPositions;       // 8 entries, mesh-local
        XRGrabInteractable _rootGrab;
        MeshCollider _meshCollider;
        readonly List<VertexHandle> _handles = new List<VertexHandle>();
        Transform _handlesRoot;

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
            BuildHandles();
            ApplyMode(PlinthEditMode.Current);
        }

        void OnEnable()
        {
            PlinthEditMode.ModeChanged += ApplyMode;
        }

        void OnDisable()
        {
            PlinthEditMode.ModeChanged -= ApplyMode;
        }

        void BuildMesh()
        {
            _mesh = PlinthCubeMesh.Build(HalfExtent);
            _verts = _mesh.vertices;

            // Snapshot the 8 corner positions so OnVertexMoved can write
            // back the canonical local positions for each handle.
            _cornerPositions = PlinthCubeMesh.DefaultCorners(HalfExtent);

            var mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = _mesh;

            var mr = gameObject.AddComponent<MeshRenderer>();
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.color = new Color(0.85f, 0.85f, 0.85f, 1f); // neutral light gray
            mr.material = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;

            _meshCollider = gameObject.AddComponent<MeshCollider>();
            _meshCollider.sharedMesh = _mesh;
            _meshCollider.convex = true; // required for kinematic Rigidbody on the cube
        }

        void BuildRootGrab()
        {
            // The cube's whole-body grab. Disabled in Edit mode.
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
            // Multi-grab: allow two interactors to hold the cube at once
            // so two-handed scale + rotate works the Blender / Gravity
            // Sketch way. Default Single mode kicks off the first hand
            // when a second hand grabs.
            _rootGrab.selectMode = InteractableSelectMode.Multiple;

            // The general grab transformer is what actually turns two
            // simultaneous grabs into a scale + rotate. Without it,
            // XRGrabInteractable's default transformer chain only does
            // single-grab translate+rotate.
            //
            // thresholdMoveRatioForScale = 0 disables XRI's default 5%
            // dead-zone before scaling kicks in. With the dead zone the
            // two-handed scale feels "approximate" — small grip-distance
            // changes are ignored and the cube only resizes once the user
            // has moved their hands at least 5% of the starting distance.
            // Setting it to 0 makes the scale track the grips 1:1.
            var transformer = gameObject.AddComponent<XRGeneralGrabTransformer>();
            transformer.allowTwoHandedScaling = true;
            transformer.allowTwoHandedRotation = XRGeneralGrabTransformer.TwoHandedRotationMode.FirstHandDirectedTowardsSecondHand;
            transformer.thresholdMoveRatioForScale = 0f;
            transformer.clampScaling = false; // don't cap min/max for now — Phase 1 wants raw feel
        }

        void BuildHandles()
        {
            var rootGo = new GameObject("VertexHandles");
            rootGo.transform.SetParent(transform, false);
            _handlesRoot = rootGo.transform;

            for (int i = 0; i < PlinthCubeMesh.CornerCount; i++)
            {
                var h = VertexHandle.Build(_handlesRoot, i, _cornerPositions[i], this);
                _handles.Add(h);
            }
        }

        void ApplyMode(PlinthEditMode.Mode mode)
        {
            bool isEdit = mode == PlinthEditMode.Mode.Edit;

            if (_rootGrab != null) _rootGrab.enabled = !isEdit;
            if (_handlesRoot != null) _handlesRoot.gameObject.SetActive(isEdit);

            PlinthLogger.Info("Editable", $"Mode -> {mode}");
        }

        /// <summary>
        /// Called by a VertexHandle when its local position changes while
        /// grabbed. Updates the 3 mesh-vertex indices that share this
        /// corner and recomputes normals + collider.
        /// </summary>
        public void OnVertexMoved(int cornerId, Vector3 newLocalPos)
        {
            if (cornerId < 0 || cornerId >= PlinthCubeMesh.CornerCount) return;
            _cornerPositions[cornerId] = newLocalPos;

            var indices = PlinthCubeMesh.CornerToMeshIndices[cornerId];
            for (int i = 0; i < indices.Length; i++)
            {
                _verts[indices[i]] = newLocalPos;
            }

            _mesh.vertices = _verts;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();

            // Collider rebuild — only the convex hull is used for selection
            // and collision, so refresh it as the mesh deforms.
            if (_meshCollider != null)
            {
                _meshCollider.sharedMesh = null;
                _meshCollider.sharedMesh = _mesh;
            }
        }

        /// <summary>
        /// Restore the cube to its starting unit shape. Called by the
        /// "Reset cube" pill on BuildView.
        /// </summary>
        public void ResetShape()
        {
            var canonical = PlinthCubeMesh.DefaultCorners(HalfExtent);
            for (int i = 0; i < PlinthCubeMesh.CornerCount; i++)
            {
                _cornerPositions[i] = canonical[i];
                if (i < _handles.Count && _handles[i] != null)
                {
                    _handles[i].transform.localPosition = canonical[i];
                }
                var indices = PlinthCubeMesh.CornerToMeshIndices[i];
                for (int j = 0; j < indices.Length; j++)
                {
                    _verts[indices[j]] = canonical[i];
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
            PlinthLogger.Info("Editable", "Cube reset to unit shape");
        }
    }
}
