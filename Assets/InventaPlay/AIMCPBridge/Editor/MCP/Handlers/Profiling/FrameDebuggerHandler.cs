using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Best-effort wrapper around <c>UnityEditorInternal.FrameDebuggerUtility</c>
    /// and <c>UnityEditor.FrameDebuggerWindow</c> (both internal). Supports
    /// enable/disable/step/count/list/event. All reflection is cached in static
    /// fields. If the internal API shape changes in future Unity versions the
    /// handler degrades gracefully with <c>available:false</c> in the response.
    /// </summary>
    public class FrameDebuggerHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "framedebugger";

        private static readonly Type s_utilType = ResolveType("UnityEditorInternal.FrameDebuggerUtility, UnityEditor");
        private static readonly MethodInfo s_setEnabled = s_utilType?.GetMethod("SetEnabled", BindingFlags.Public | BindingFlags.Static);
        private static readonly PropertyInfo s_countProp = s_utilType?.GetProperty("count", BindingFlags.Public | BindingFlags.Static);
        private static readonly MethodInfo s_getEventsCount = s_utilType?.GetMethod("GetFrameEventsCount", BindingFlags.Public | BindingFlags.Static);
        private static readonly MethodInfo s_getEvent = s_utilType?.GetMethod("GetFrameEvent", BindingFlags.Public | BindingFlags.Static);
        private static readonly MethodInfo s_getEventData = s_utilType?.GetMethod("GetFrameEventData", BindingFlags.Public | BindingFlags.Static);
        private static readonly PropertyInfo s_limitProp = s_utilType?.GetProperty("limit", BindingFlags.Public | BindingFlags.Static);
        private static readonly PropertyInfo s_isLocalEnabledProp = s_utilType?.GetProperty("IsLocalEnabled", BindingFlags.Public | BindingFlags.Static)
            ?? s_utilType?.GetProperty("isLocalEnabled", BindingFlags.Public | BindingFlags.Static);

        private static Type ResolveType(string fq)
        {
            try { return Type.GetType(fq) ?? Type.GetType("UnityEditorInternal.FrameDebuggerUtility"); }
            catch { return null; }
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<FrameDebuggerParams>(request.parameters);
                var res = new FrameDebuggerResult { action = p.action ?? "count", available = s_utilType != null };

                if (!res.available)
                {
                    res.message = "FrameDebuggerUtility reflection target not found; internal API may have changed.";
                    return Task.FromResult(SuccessResponse(request.id, res));
                }

                int count = 0;
                try { count = GetCount(); } catch { }
                res.count = count;
                res.enabled = GetEnabled();

                switch (res.action)
                {
                    case "enable":
                        InvokeSetEnabled(true);
                        res.enabled = true;
                        res.message = "FrameDebugger enabled.";
                        break;
                    case "disable":
                        InvokeSetEnabled(false);
                        res.enabled = false;
                        res.message = "FrameDebugger disabled.";
                        break;
                    case "count":
                        res.message = $"{count} frame events.";
                        break;
                    case "step":
                        if (s_limitProp != null && s_limitProp.CanWrite)
                        {
                            int cur = 0;
                            try { cur = (int)s_limitProp.GetValue(null); } catch { }
                            int next = Math.Min(count, cur + 1);
                            s_limitProp.SetValue(null, next);
                            res.currentEvent = next;
                            res.message = $"Stepped to event {next}.";
                        }
                        else res.message = "limit property unavailable.";
                        break;
                    case "list":
                    {
                        int max = Math.Max(1, Math.Min(p.maxEvents <= 0 ? 200 : p.maxEvents, 500));
                        int end = Math.Min(count, max);
                        for (int i = 0; i < end; i++)
                        {
                            var info = ReadEvent(i);
                            if (info != null) res.events.Add(info);
                        }
                        res.message = $"Listed {res.events.Count}/{count} events.";
                        break;
                    }
                    case "event":
                        if (p.eventIndex < 0 || p.eventIndex >= count)
                        {
                            return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                                $"eventIndex {p.eventIndex} out of range [0..{count - 1}]."));
                        }
                        res.eventDetail = ReadEvent(p.eventIndex);
                        res.message = $"Event {p.eventIndex} detail.";
                        break;
                    default:
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                            $"Unknown action '{res.action}'."));
                }

                return Task.FromResult(SuccessResponse(request.id, res));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static void InvokeSetEnabled(bool enabled)
        {
            if (s_setEnabled == null) return;
            var paramList = s_setEnabled.GetParameters();
            try
            {
                if (paramList.Length == 2)
                    s_setEnabled.Invoke(null, new object[] { enabled, 0 });
                else
                    s_setEnabled.Invoke(null, new object[] { enabled });
            }
            catch { }
        }

        private static bool GetEnabled()
        {
            try
            {
                if (s_isLocalEnabledProp != null)
                    return (bool)s_isLocalEnabledProp.GetValue(null);
            }
            catch { }
            return false;
        }

        private static int GetCount()
        {
            try
            {
                if (s_countProp != null) return (int)s_countProp.GetValue(null);
                if (s_getEventsCount != null) return (int)s_getEventsCount.Invoke(null, null);
            }
            catch { }
            return 0;
        }

        private static FrameDebuggerEventInfo ReadEvent(int index)
        {
            var info = new FrameDebuggerEventInfo { index = index };
            try
            {
                object evt = null;
                if (s_getEvent != null) evt = s_getEvent.Invoke(null, new object[] { index });
                if (evt != null) PopulateFromStruct(info, evt);

                if (s_getEventData != null)
                {
                    object data = null;
                    try { data = s_getEventData.Invoke(null, new object[] { index }); } catch { }
                    if (data != null) PopulateFromStruct(info, data);
                }
            }
            catch { }
            return info;
        }

        private static void PopulateFromStruct(FrameDebuggerEventInfo info, object obj)
        {
            var t = obj.GetType();
            info.type = GetFieldOrProp(t, obj, "type")?.ToString() ?? info.type;
            info.vertexCount = ToInt(GetFieldOrProp(t, obj, "vertexCount"), info.vertexCount);
            info.indexCount = ToInt(GetFieldOrProp(t, obj, "indexCount"), info.indexCount);
            info.instanceCount = ToInt(GetFieldOrProp(t, obj, "instanceCount"), info.instanceCount);
            info.drawCallCount = ToInt(GetFieldOrProp(t, obj, "drawCallCount"), info.drawCallCount);
            info.shaderName = GetFieldOrProp(t, obj, "shaderName") as string ?? info.shaderName;
            info.passName = GetFieldOrProp(t, obj, "passName") as string ?? info.passName;
            info.passLightMode = GetFieldOrProp(t, obj, "passLightMode") as string ?? info.passLightMode;
        }

        private static object GetFieldOrProp(Type t, object obj, string name)
        {
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
            if (f != null) { try { return f.GetValue(obj); } catch { } }
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
            if (p != null) { try { return p.GetValue(obj); } catch { } }
            return null;
        }

        private static int ToInt(object o, int fallback)
        {
            if (o == null) return fallback;
            try { return Convert.ToInt32(o); } catch { return fallback; }
        }
    }
}
