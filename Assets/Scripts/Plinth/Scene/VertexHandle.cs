using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// One grabbable vertex marker. Sits at the position of a single corner
    /// of the EditableObject's mesh. While grabbed, pushes its world position
    /// back into the parent's corner array (converted through the owner's
    /// transform so it works no matter how the cube has been moved or scaled).
    ///
    /// Built procedurally by EditableObject. No prefab required.
    /// </summary>
    public class VertexHandle : MonoBehaviour
    {
        public EditableObject Owner { get; private set; }
        public int CornerId { get; private set; }
        public bool IsGrabbed => _visualState != null && _visualState.IsGrabbed;

        XRGrabInteractable _grab;
        HandleVisualState _visualState;
        Vector3 _lastLocalPos;

        public static VertexHandle Build(Transform parent, int cornerId, Vector3 localPos, EditableObject owner, float radius = 0.025f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"VertexHandle_{cornerId}";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = Vector3.one * (radius * 2f);

            var sphereCol = go.GetComponent<SphereCollider>();
            if (sphereCol != null) sphereCol.radius = 0.5f;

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
            // useDynamicAttach=false so the sphere's CENTER snaps to the hand
            // grip. With dynamic attach on, the surface contact point becomes
            // the anchor and the center is offset by ~one radius — produces a
            // visible gap between the deforming corner and the visible sphere.
            grab.useDynamicAttach = false;

            var visualState = go.AddComponent<HandleVisualState>();
            visualState.IdleColor    = new Color(0.302f, 0.565f, 0.478f, 1f);
            visualState.HoveredColor = new Color(0.42f,  0.75f,  0.62f,  1f);
            visualState.GrabbedColor = Color.white;

            var handle = go.AddComponent<VertexHandle>();
            handle.Owner = owner;
            handle.CornerId = cornerId;
            handle._grab = grab;
            handle._visualState = visualState;
            handle._lastLocalPos = localPos;
            return handle;
        }

        void LateUpdate()
        {
            // CRITICAL: XRGrabInteractable.Grab() calls SetParent(null) on the
            // interactable, so while grabbed the parent is null and
            // transform.localPosition equals transform.position (world space).
            // Convert through the owner's transform to get the correct
            // mesh-local position regardless of parent.
            if (!IsGrabbed || Owner == null) return;
            var meshLocal = Owner.transform.InverseTransformPoint(transform.position);
            if (meshLocal != _lastLocalPos)
            {
                _lastLocalPos = meshLocal;
                Owner.OnVertexMoved(CornerId, meshLocal);
            }
        }
    }
}
