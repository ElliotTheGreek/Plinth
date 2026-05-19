using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Enumerates every available ProfilerRecorder counter in the running editor
    /// via <c>ProfilerRecorderHandle.GetAvailable</c>. Supports filtering by
    /// category (case-insensitive) and substring query, with a hard cap at 200
    /// results per response to stay within the websocket frame ceiling.
    /// </summary>
    public class ProfilerListCountersHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_list_counters";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerListCountersParams>(request.parameters);
                int limit = Math.Max(1, Math.Min(p.limit <= 0 ? 200 : p.limit, 200));

                var handles = new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(handles);

                var res = new ProfilerListCountersResult { totalAvailable = handles.Count };

                string catFilter = string.IsNullOrEmpty(p.category) ? null : p.category.ToLowerInvariant();
                string qFilter = string.IsNullOrEmpty(p.query) ? null : p.query.ToLowerInvariant();

                foreach (var h in handles)
                {
                    if (!h.Valid) continue;
                    ProfilerRecorderDescription desc;
                    try { desc = ProfilerRecorderHandle.GetDescription(h); }
                    catch { continue; }

                    string name = desc.Name ?? string.Empty;
                    string cat = desc.Category.Name ?? string.Empty;

                    if (catFilter != null && !cat.ToLowerInvariant().Contains(catFilter)) continue;
                    if (qFilter != null && !name.ToLowerInvariant().Contains(qFilter)) continue;

                    res.counters.Add(new ProfilerCounterDescriptor
                    {
                        name = name,
                        category = cat,
                        unitType = desc.UnitType.ToString(),
                        dataType = desc.DataType.ToString(),
                        flags = (int)desc.Flags
                    });

                    if (res.counters.Count >= limit) break;
                }

                res.returned = res.counters.Count;
                return Task.FromResult(SuccessResponse(request.id, res));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
