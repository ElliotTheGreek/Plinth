using System.Threading.Tasks;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Interface for MCP command handlers
    /// Each handler processes a specific command from the MCP server
    /// </summary>
    public interface IMCPCommandHandler
    {
        /// <summary>
        /// The command name this handler responds to
        /// </summary>
        string CommandName { get; }

        /// <summary>
        /// Handle the command and return a response
        /// </summary>
        /// <param name="request">The incoming request</param>
        /// <returns>Response to send back to MCP server</returns>
        Task<MCPResponse> HandleAsync(MCPRequest request);
    }

    /// <summary>
    /// Base class for command handlers with common functionality
    /// </summary>
    public abstract class MCPCommandHandlerBase : IMCPCommandHandler
    {
        public abstract string CommandName { get; }

        public abstract Task<MCPResponse> HandleAsync(MCPRequest request);

        /// <summary>
        /// Parse parameters from JSON string
        /// </summary>
        protected T ParseParameters<T>(string parametersJson) where T : new()
        {
            if (string.IsNullOrEmpty(parametersJson))
            {
                return new T();
            }

            try
            {
                return UnityEngine.JsonUtility.FromJson<T>(parametersJson);
            }
            catch
            {
                return new T();
            }
        }

        /// <summary>
        /// Detect whether a top-level key is present in the raw JSON payload.
        ///
        /// Needed because Unity's JsonUtility does NOT distinguish "field absent"
        /// from "field present with default values" for reference-typed
        /// [Serializable] classes (e.g. Vector3Data) — it always gives you a
        /// default-constructed instance. Handlers that treat "absent" and
        /// "zero" differently (notably scale in the transform handlers, where
        /// zero is catastrophic but 1,1,1 is the intended default) must check
        /// presence explicitly via this helper before applying the value.
        ///
        /// Cheap substring match on `"key":` — adequate because MCP parameter
        /// JSON is small and well-formed, and our own keys never appear as
        /// embedded substrings of other keys.
        /// </summary>
        protected static bool JsonHasKey(string rawJson, string key)
        {
            if (string.IsNullOrEmpty(rawJson) || string.IsNullOrEmpty(key)) return false;
            return rawJson.Contains("\"" + key + "\":");
        }

        /// <summary>
        /// Create a success response with result object
        /// </summary>
        protected MCPResponse SuccessResponse(string requestId, object result)
        {
            return new MCPResponse
            {
                id = requestId,
                success = true,
                result = UnityEngine.JsonUtility.ToJson(result),
                error = null
            };
        }

        /// <summary>
        /// Create an error response
        /// </summary>
        protected MCPResponse ErrorResponse(string requestId, string errorCode, string message)
        {
            return new MCPResponse
            {
                id = requestId,
                success = false,
                result = null,
                error = UnityEngine.JsonUtility.ToJson(new MCPError { code = errorCode, message = message })
            };
        }
    }
}
