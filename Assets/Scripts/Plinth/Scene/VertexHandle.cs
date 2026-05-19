using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// One grabbable vertex marker. Sits at the position of a single corner
    /// of the EditableObject's mesh. When grabbed, the parent EditableObject
    /// updates its mesh vertices on every frame to follow this handle's
    /// local position.
    ///
    /// Built procedurally by EditableObject — no prefab required.
    /// </summary>
    public class VertexHandle : MonoBehaviour
    {
        public EditableObject Owner { get; private set; }
        public int CornerId { get; private set; }
        public bool IsGrabbed => _grab != null && _grab.isSelected;

        XRGrabInteractable _grab;
        Vector3 _lastLocalPos;

        public static VertexHandle Build(Transform parent, int cornerId, Vector3 localPos, EditableObject owner, float radius = 0.025f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"VertexHandle_{cornerId}";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = Vector3.one * (radius * 2f);

            // The handle's collider is the sphere primitive's default
            // SphereCollider — fine for selection / grab targeting.
            var sphereCol = go.GetComponent<SphereCollider>();
            if (sphereCol != null) sphereCol.radius = 0.5f; // local-space radius (scaled by lossyScale)

            // Vivid olive-accent material so handles read as "the editable
            // bits" against the cube's neutral material.
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.color = new Color(0.302f, 0.565f, 0.478f, 1f); // ~#4D907A olive
                renderer.material = mat;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            // Rigidbody required by XRGrabInteractable. Kinematic + no
            // gravity so the handle doesn't fly away on release.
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
            // CRITICAL: useDynamicAttach=false so the sphere's CENTER snaps
            // to the hand grip position. With dynamic attach, the contact
            // point on the sphere surface becomes the anchor, leaving the
            // center offset by ~one radius from the hand. That offset is
            // what we read via transform.localPosition and push to the
            // mesh vertex — produces a visually disconnected "ghost"
            // between sphere center and the deforming corner.
            grab.useDynamicAttach = false;

            var handle = go.AddComponent<VertexHandle>();
            handle.Owner = owner;
            handle.CornerId = cornerId;
            handle._grab = grab;
            handle._lastLocalPos = localPos;
            return handle;
        }

        void LateUpdate()
        {
            // While grabbed, propagate position changes to the EditableObject.
            //
            // CRITICAL: XRGrabInteractable.Grab() calls
            // m_Transform.SetParent(null) on the interactable, so while a
            // handle is grabbed its parent is null and transform.localPosition
            // equals transform.position (in world space). Reading
            // localPosition directly and pushing it as "mesh-local" produced
            // wild distortions because the world position was being treated
            // as if it lived in the cube's local frame.
            //
            // The fix: compute mesh-local explicitly by transforming the
            // handle's world position through the owner's transform. That
            // way the math is right whether the handle is parented or not.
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
