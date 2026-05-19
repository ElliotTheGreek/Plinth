using System;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditorInternal;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Toggles <c>ProfilerDriver.deepProfiling</c> and the two associated
    /// EditorPrefs flags controlling allocation- and GC-allocation-callstack
    /// capture. Some toggles only take effect after a domain reload; we set
    /// them and return the post-set state without forcing a reload.
    /// </summary>
    public class ProfilerDeepProfileHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_deep_profile";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerDeepProfileParams>(request.parameters);
                var msg = string.Empty;

                try { ProfilerDriver.deepProfiling = p.enable; }
                catch (Exception ex) { msg += $"deepProfiling:{ex.Message};"; }

                try { EditorPrefs.SetBool("ProfilerEnableAllocationCallstacks", p.allocationCallstacks); }
                catch (Exception ex) { msg += $"allocCallstacks:{ex.Message};"; }

                try { EditorPrefs.SetBool("ProfilerEnableCallStacksForGCAllocations", p.gcCallstacks); }
                catch (Exception ex) { msg += $"gcCallstacks:{ex.Message};"; }

                var res = new ProfilerDeepProfileResult
                {
                    deepProfiling = ProfilerDriver.deepProfiling,
                    allocationCallstacks = EditorPrefs.GetBool("ProfilerEnableAllocationCallstacks", false),
                    gcCallstacks = EditorPrefs.GetBool("ProfilerEnableCallStacksForGCAllocations", false),
                    message = string.IsNullOrEmpty(msg) ? "Settings applied. Some changes require a domain reload." : msg
                };

                return Task.FromResult(SuccessResponse(request.id, res));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
