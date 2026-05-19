using UnityEditor;
using UnityEngine;
using System.Collections.Generic;

namespace InventaPlay.Editor
{
    public static class MCPPackageExporter
    {
        private const string PackagePath = "Packages/com.inventaplay.aimcpbridge";

        [MenuItem("Window/InventaPlay/AI MCP Bridge/Export Package")]
        public static void ExportPackage()
        {
            // FindAssets with a search folder to enumerate all assets in the package
            string[] guids = AssetDatabase.FindAssets("", new[] { PackagePath });

            if (guids.Length == 0)
            {
                EditorUtility.DisplayDialog("Export Failed", "No assets found in MCPBridge package.", "OK");
                return;
            }

            // Convert GUIDs to asset paths
            var paths = new List<string>();
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(path))
                    paths.Add(path);
            }

            string fileName = "MCPBridge-v1.0.0.unitypackage";
            string savePath = EditorUtility.SaveFilePanel(
                "Export MCP Bridge Package",
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.Desktop),
                fileName,
                "unitypackage"
            );

            if (string.IsNullOrEmpty(savePath))
                return;

            AssetDatabase.ExportPackage(
                paths.ToArray(),
                savePath,
                ExportPackageOptions.Default
            );

            Debug.Log($"[MCP] Exported {paths.Count} assets to: {savePath}");
            EditorUtility.DisplayDialog("Export Complete", $"MCP Bridge package exported ({paths.Count} assets) to:\n{savePath}", "OK");
        }
    }
}
