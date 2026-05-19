using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for screenshot capture commands
    /// </summary>
    public class ScreenshotHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "capture_screenshot";

        [Serializable]
        private class ScreenshotParams
        {
            public string viewType = "game"; // "game" or "scene"
            public int width = 0;  // 0 = use current size
            public int height = 0;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableScreenshots)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Screenshots are disabled in MCP settings"));
            }

            var parameters = ParseParameters<ScreenshotParams>(request.parameters);

            try
            {
                string base64Image;
                int width, height;

                if (parameters.viewType == "scene")
                {
                    (base64Image, width, height) = CaptureSceneView(parameters.width, parameters.height);
                }
                else
                {
                    (base64Image, width, height) = CaptureGameView(parameters.width, parameters.height);
                }

                var result = new ScreenshotResult
                {
                    imageBase64 = base64Image,
                    width = width,
                    height = height,
                    viewType = parameters.viewType
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private (string base64, int width, int height) CaptureGameView(int requestedWidth, int requestedHeight)
        {
            // Get Game view
            var gameViewType = Type.GetType("UnityEditor.GameView,UnityEditor");
            var gameView = EditorWindow.GetWindow(gameViewType, false, "Game", false);

            if (gameView == null)
            {
                throw new Exception("Game view not available");
            }

            // Get the render texture from Game view
            var position = gameView.position;
            int width = requestedWidth > 0 ? requestedWidth : (int)position.width;
            int height = requestedHeight > 0 ? requestedHeight : (int)position.height;

            // Create a RenderTexture and capture
            var rt = new RenderTexture(width, height, 24);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);

            // Get main camera
            Camera cam = Camera.main;
            if (cam == null)
            {
                cam = UnityEngine.Object.FindAnyObjectByType<Camera>();
            }

            if (cam != null)
            {
                var previousRT = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = previousRT;

                RenderTexture.active = rt;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                RenderTexture.active = null;
            }
            else
            {
                // Fallback: capture using ScreenCapture
                throw new Exception("No camera available for capture");
            }

            byte[] bytes = texture.EncodeToPNG();
            string base64 = Convert.ToBase64String(bytes);

            // Cleanup
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(texture);

            return (base64, width, height);
        }

        private (string base64, int width, int height) CaptureSceneView(int requestedWidth, int requestedHeight)
        {
            var sceneView = SceneView.lastActiveSceneView;
            if (sceneView == null)
            {
                throw new Exception("No active Scene View");
            }

            var position = sceneView.position;
            int width = requestedWidth > 0 ? requestedWidth : (int)position.width;
            int height = requestedHeight > 0 ? requestedHeight : (int)position.height;

            // Create render texture
            var rt = new RenderTexture(width, height, 24);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);

            // Get scene view camera
            var cam = sceneView.camera;
            if (cam != null)
            {
                var previousRT = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = previousRT;

                RenderTexture.active = rt;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                RenderTexture.active = null;
            }

            byte[] bytes = texture.EncodeToPNG();
            string base64 = Convert.ToBase64String(bytes);

            // Cleanup
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(texture);

            return (base64, width, height);
        }
    }
}
