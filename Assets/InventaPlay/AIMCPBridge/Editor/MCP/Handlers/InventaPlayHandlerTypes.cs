using System;
using System.Collections.Generic;

namespace InventaPlay.Editor.MCP.Handlers
{
    // ── Batch Operations ────────────────────────────────────────────────────

    [Serializable]
    public class BatchOperation
    {
        public string type;
        public string parameters;
    }

    [Serializable]
    public class BatchOperationsParams
    {
        public List<BatchOperation> operations = new List<BatchOperation>();
    }

    [Serializable]
    public class BatchOperationResult
    {
        public int index;
        public string type;
        public bool success;
        public string error;
        public string message;
    }

    [Serializable]
    public class BatchOperationsResult
    {
        public int totalOperations;
        public int successfulOperations;
        public int failedOperations;
        public List<BatchOperationResult> results = new List<BatchOperationResult>();
    }

    // ── Prefab Operations ───────────────────────────────────────────────────

    [Serializable]
    public class PrefabModification
    {
        public string targetPath;
        public string modificationType;
        public string componentType;
        public string propertyName;
        public string value;
    }

    [Serializable]
    public class EditPrefabParams
    {
        public string assetPath;
        public List<PrefabModification> modifications = new List<PrefabModification>();
    }

    [Serializable]
    public class ApplyPrefabChangesParams
    {
        public string instanceId;
        public bool applyToVariant;
    }

    [Serializable]
    public class CreatePrefabVariantParams
    {
        public string sourcePath;
        public string variantPath;
    }

    [Serializable]
    public class PrefabOperationResult
    {
        public string assetPath;
        public int modificationsApplied;
        public string message;
    }

    // ── Extended Prefab Operations ──────────────────────────────────────────

    [Serializable]
    public class SaveGameObjectAsPrefabParams
    {
        public string instanceId;
        public string prefabPath;
        public bool overwrite;
        public bool connect = true;
    }

    [Serializable]
    public class SaveGameObjectAsPrefabResult
    {
        public string instanceId;
        public string prefabPath;
        public bool connected;
        public string message;
    }

    [Serializable]
    public class InstanceIdOnlyParams
    {
        public string instanceId;
    }

    [Serializable]
    public class UnpackPrefabResult
    {
        public string rootInstanceId;
        public string unpackMode;
        public string message;
    }

    [Serializable]
    public class RevertPrefabInstanceResult
    {
        public string rootInstanceId;
        public string assetPath;
        public string message;
    }

    [Serializable]
    public class ReplacePrefabAssetParams
    {
        public string instanceId;
        public string newPrefabPath;
        public bool keepOverrides = true;
    }

    [Serializable]
    public class ReplacePrefabAssetResult
    {
        public string rootInstanceId;
        public string previousAssetPath;
        public string newAssetPath;
        public string message;
    }

    [Serializable]
    public class GetPrefabInfoParams
    {
        public string instanceId;
        public string assetPath;
    }

    [Serializable]
    public class GetPrefabInfoResult
    {
        public string kind; // "instance" | "asset" | "none"
        public bool isVariant;
        public bool isPartOfModelPrefab;
        public bool isMissing;
        public string assetPath;
        public string prefabAssetType;
        public string outermostRootInstanceId;
        public bool hasAnyOverrides;
        public string message;
    }

    // ── Component Schema ────────────────────────────────────────────────────

    [Serializable]
    public class GetComponentSchemaParams
    {
        public string componentType;
    }

    [Serializable]
    public class ParameterSchema
    {
        public string name;
        public string type;
        public bool hasDefaultValue;
        public string defaultValue;
    }

    [Serializable]
    public class MethodSchema
    {
        public string name;
        public string returnType;
        public bool isPublic;
        public bool isStatic;
        public List<ParameterSchema> parameters = new List<ParameterSchema>();
    }

    [Serializable]
    public class PropertySchema
    {
        public string name;
        public string type;
        public bool isReadOnly;
        public bool isArray;
    }

    [Serializable]
    public class ComponentSchemaResult
    {
        public string componentType;
        public string fullTypeName;
        public List<MethodSchema> methods = new List<MethodSchema>();
        public List<PropertySchema> properties = new List<PropertySchema>();
    }
}
