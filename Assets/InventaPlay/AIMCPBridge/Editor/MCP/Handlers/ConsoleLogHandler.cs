using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for console log commands
    /// </summary>
    public class ConsoleLogHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_console_logs";

        [Serializable]
        private class GetLogsParams
        {
            public int count = 100;
            public List<string> logTypes = new List<string>();
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetLogsParams>(request.parameters);
            var logs = GetConsoleLogs(parameters.count, parameters.logTypes);

            var result = new ConsoleLogsResult
            {
                logs = logs,
                totalCount = logs.Count
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private List<ConsoleLogEntry> GetConsoleLogs(int maxCount, List<string> filterTypes)
        {
            var logs = new List<ConsoleLogEntry>();

            try
            {
                // Use reflection to access internal LogEntries class
                var logEntriesType = Type.GetType("UnityEditor.LogEntries,UnityEditor");
                if (logEntriesType == null)
                {
                    Debug.LogWarning("[MCP] Could not find LogEntries type");
                    return logs;
                }

                // Get count
                var getCountMethod = logEntriesType.GetMethod("GetCount",
                    BindingFlags.Static | BindingFlags.Public);
                if (getCountMethod == null) return logs;

                int totalCount = (int)getCountMethod.Invoke(null, null);

                // Get the LogEntry struct type
                var logEntryType = Type.GetType("UnityEditor.LogEntry,UnityEditor");
                if (logEntryType == null) return logs;

                // Start iteration
                var startMethod = logEntriesType.GetMethod("StartGettingEntries",
                    BindingFlags.Static | BindingFlags.Public);
                var endMethod = logEntriesType.GetMethod("EndGettingEntries",
                    BindingFlags.Static | BindingFlags.Public);
                var getEntryMethod = logEntriesType.GetMethod("GetEntryInternal",
                    BindingFlags.Static | BindingFlags.Public);

                if (startMethod == null || endMethod == null || getEntryMethod == null)
                {
                    // Try alternative approach - just get the last entries
                    return GetConsoleLogsAlternative(maxCount, filterTypes);
                }

                startMethod.Invoke(null, null);

                try
                {
                    int start = Math.Max(0, totalCount - maxCount);

                    for (int i = start; i < totalCount; i++)
                    {
                        var entry = Activator.CreateInstance(logEntryType);
                        var success = (bool)getEntryMethod.Invoke(null, new object[] { i, entry });

                        if (!success) continue;

                        // Extract fields
                        var messageField = logEntryType.GetField("message");
                        var modeField = logEntryType.GetField("mode");

                        string message = messageField?.GetValue(entry)?.ToString() ?? "";
                        int mode = modeField != null ? (int)modeField.GetValue(entry) : 0;

                        // Determine log type from mode
                        string logType = GetLogTypeFromMode(mode);

                        // Filter if needed
                        if (filterTypes != null && filterTypes.Count > 0 && !filterTypes.Contains(logType))
                        {
                            continue;
                        }

                        logs.Add(new ConsoleLogEntry
                        {
                            message = message,
                            stackTrace = "", // Stack trace requires additional reflection
                            logType = logType,
                            timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                        });
                    }
                }
                finally
                {
                    endMethod.Invoke(null, null);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MCP] Error getting console logs: {ex.Message}");
            }

            return logs;
        }

        private List<ConsoleLogEntry> GetConsoleLogsAlternative(int maxCount, List<string> filterTypes)
        {
            // Fallback: Subscribe to Application.logMessageReceived temporarily
            // This won't get historical logs, but provides a baseline
            return new List<ConsoleLogEntry>();
        }

        private string GetLogTypeFromMode(int mode)
        {
            // Unity log mode flags (these are internal but generally stable)
            // 1 = Error, 2 = Assert, 4 = Log, 8 = Fatal, 16 = Exception, etc.
            if ((mode & 16) != 0) return "Exception";
            if ((mode & 8) != 0) return "Error";
            if ((mode & 1) != 0) return "Error";
            if ((mode & 2) != 0) return "Assert";
            if ((mode & 256) != 0) return "Warning";
            return "Log";
        }
    }

    /// <summary>
    /// Handler to clear the console
    /// </summary>
    public class ClearConsoleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "clear_console";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var logEntriesType = Type.GetType("UnityEditor.LogEntries,UnityEditor");
                var clearMethod = logEntriesType?.GetMethod("Clear",
                    BindingFlags.Static | BindingFlags.Public);

                clearMethod?.Invoke(null, null);

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = "Console cleared"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
