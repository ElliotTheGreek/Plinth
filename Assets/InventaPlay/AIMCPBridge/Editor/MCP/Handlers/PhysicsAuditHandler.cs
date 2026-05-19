using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // -----------------------------------------------------------------------
    // PhysicsAuditHandler  —  physics_audit
    // -----------------------------------------------------------------------
    public class PhysicsAuditHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "physics_audit";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<PhysicsAuditParams>(request.parameters);
                int highPolyThreshold = p.highPolyColliderThreshold > 0 ? p.highPolyColliderThreshold : 256;

                Collider[] colliders;
                if (!string.IsNullOrEmpty(p.parentInstanceId) && int.TryParse(p.parentInstanceId, out int parentId))
                {
                    var parent = EditorUtility.InstanceIDToObject(parentId) as GameObject;
                    if (parent == null)
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.GameObjectNotFound, $"Parent GameObject not found: {p.parentInstanceId}"));
                    colliders = parent.GetComponentsInChildren<Collider>(true);
                }
                else
                {
                    colliders = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                }

                var rigidbodies = UnityEngine.Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Include, FindObjectsSortMode.None);

                // Build set of GO instance IDs that have a Rigidbody
                var rbGoIds = new HashSet<int>();
                var rbParentGoIds = new HashSet<int>();
                foreach (var rb in rigidbodies)
                {
                    rbGoIds.Add(rb.gameObject.GetInstanceID());
                    // Track parent Rigidbody GOs to detect nesting
                    if (rb.transform.parent != null)
                    {
                        var parentRb = rb.transform.parent.GetComponentInParent<Rigidbody>();
                        if (parentRb != null)
                            rbParentGoIds.Add(rb.gameObject.GetInstanceID());
                    }
                }

                var entries = new List<PhysicsIssueEntry>();
                foreach (var col in colliders)
                {
                    var issues = new List<string>();
                    var go = col.gameObject;
                    bool hasRb = col.GetComponentInParent<Rigidbody>() != null;
                    int triCount = 0;
                    bool isConvex = false;

                    if (col is MeshCollider mc)
                    {
                        triCount = mc.sharedMesh?.triangles.Length / 3 ?? 0;
                        isConvex = mc.convex;

                        if (!mc.convex && hasRb)
                            issues.Add("NON_CONVEX_MESH_COLLIDER_WITH_RIGIDBODY");

                        if (triCount > highPolyThreshold)
                            issues.Add("HIGH_POLY_COLLIDER");

                        if (mc.isTrigger)
                            issues.Add("MESH_COLLIDER_ON_TRIGGER");
                    }

                    // Check for nested Rigidbodies
                    if (rbParentGoIds.Contains(go.GetInstanceID()))
                        issues.Add("NESTED_RIGIDBODIES");

                    if (issues.Count > 0)
                    {
                        entries.Add(new PhysicsIssueEntry
                        {
                            gameObjectName = go.name,
                            instanceId = go.GetInstanceID(),
                            hierarchyPath = HierarchyPathHelper.GetPath(go),
                            colliderType = col.GetType().Name,
                            triangleCount = triCount,
                            isConvex = isConvex,
                            isTrigger = col.isTrigger,
                            hasRigidbody = hasRb,
                            issues = issues
                        });
                    }
                }

                var result = new PhysicsAuditResult
                {
                    totalCollidersScanned = colliders.Length,
                    totalRigidbodiesScanned = rigidbodies.Length,
                    withIssues = entries.Count,
                    entries = entries,
                    message = $"Scanned {colliders.Length} collider(s) and {rigidbodies.Length} Rigidbody(s); {entries.Count} have issues"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
