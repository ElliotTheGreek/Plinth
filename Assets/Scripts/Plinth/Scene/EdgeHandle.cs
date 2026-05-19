using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// Grabbable edge marker. Renders as a thin cylinder spanning two corners
    /// of the EditableObject. When grabbed, applies the translation delta to
    /// both endpoint corners (rigid edge slide).
    ///
    /// Edge handles automatically rebuild their shape when their endpoint
    /// corners move (from any source: a neighboring vertex drag, a face drag,
    /// or another edge drag that shares an endpoint).
    /// </summary>
    public class EdgeHandle : MonoBehaviour
    {
        public EditableObject Owner { get; private set; }
        public int EdgeId { get; private set; }
        public int CornerA { get; private set; }
        public int CornerB { get; private set; }
        public bool IsGrabbed => _visualState != null && _visualState.IsGrabbed;

        // Floor cylinder length at 1 cm so a fully-collapsed edge (both
        // corners at the same point) still renders a tiny visible rod the
        // user can grab to pull the corners back apart.
        const float MinLength = 0.01f;

        XRGrabInteractable _grab;
        HandleVisualState _visualState;
        BoxCollider _boxCol;
        float _radius;
        Vector3 _lastLocalPos;

        public static EdgeHandle Build(Transform parent, int edgeId, int cornerA, int cornerB, EditableObject owner, float radius = 0.005f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = $"EdgeHandle_{edgeId}";
            go.transform.SetParent(parent, false);

            // Replace the auto-attached MeshCollider with a BoxCollider so
            // grab targeting matches the cylinder's actual bounds and is cheap
            // to recompute on shape change.
            var meshCol = go.GetComponent<MeshCollider>();
            if (meshCol != null) DestroyImmediate(meshCol);
            var boxCol = go.AddComponent<BoxCollider>();

            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.color = Color.white; // HandleVisualState will overwrite per-state.
                renderer.material = mat;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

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
            visualState.IdleColor    = new Color(0.302f, 0.565f, 0.478f, 1f);
            visualState.HoveredColor = new Color(0.42f,  0.75f,  0.62f,  1f);
            visualState.GrabbedColor = Color.white;

            var handle = go.AddComponent<EdgeHandle>();
            handle.Owner = owner;
            handle.EdgeId = edgeId;
            handle.CornerA = cornerA;
            handle.CornerB = cornerB;
            handle._grab = grab;
            handle._visualState = visualState;
            handle._boxCol = boxCol;
            handle._radius = radius;
            handle.RebuildShape();
            return handle;
        }

        /// <summary>
        /// Recompute position + rotation + length from the current corner
        /// positions in the owner. Cheap. Called on build and from
        /// EditableObject after any corner movement.
        /// </summary>
        public void RebuildShape()
        {
            if (Owner == null) return;
            var a = Owner.GetCornerPosition(CornerA);
            var b = Owner.GetCornerPosition(CornerB);
            var midpoint = (a + b) * 0.5f;
            var direction = b - a;
            var length = Mathf.Max(direction.magnitude, MinLength);
            var rotation = direction.sqrMagnitude > 1e-6f
                ? Quaternion.FromToRotation(Vector3.up, direction.normalized)
                : Quaternion.identity;

            transform.localPosition = midpoint;
            transform.localRotation = rotation;
            // Unity's cylinder primitive is 2 units tall (Y axis) with 1 unit
            // diameter, so localScale.y = length/2 and localScale.x/z = 2*radius.
            transform.localScale = new Vector3(_radius * 2f, length * 0.5f, _radius * 2f);
            _lastLocalPos = midpoint;

            if (_boxCol != null)
            {
                // Cylinder mesh's native local-space size is (1, 2, 1) (full
                // diameter on X/Z, full height on Y). The transform's
                // localScale takes care of world sizing.
                _boxCol.center = Vector3.zero;
                _boxCol.size = new Vector3(1f, 2f, 1f);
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
                    Owner.OnEdgeMoved(EdgeId, delta);
                }
            }
            _lastLocalPos = localPos;
        }
    }
}
