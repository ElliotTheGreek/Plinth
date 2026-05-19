using System.Collections.Generic;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Testing
{
    /// <summary>
    /// UTF callbacks bridging TestRunnerApi events into TestRunRegistry.
    /// Singleton instance held by TestRunnerBootstrap and re-registered on every domain load.
    /// Every callback flushes state so Play Mode reloads don't lose progress.
    /// </summary>
    public class TestRunCallbacks : ICallbacks
    {
        private int _passed;
        private int _failed;
        private int _skipped;
        private int _inconclusive;
        private int _total;

        public void RunStarted(ITestAdaptor testsToRun)
        {
            var runId = TestRunnerBootstrap.ActiveRunId;
            if (string.IsNullOrEmpty(runId)) return;

            _passed = _failed = _skipped = _inconclusive = 0;
            _total = CountLeafTests(testsToRun);

            TestRunRegistry.UpdateStatus(runId, "running");
            TestRunRegistry.SetCounts(runId, _total, 0, 0, 0, 0);
        }

        public void TestStarted(ITestAdaptor test)
        {
            var runId = TestRunnerBootstrap.ActiveRunId;
            if (string.IsNullOrEmpty(runId)) return;
            TestRunRegistry.Heartbeat(runId);
        }

        public void TestFinished(ITestResultAdaptor result)
        {
            var runId = TestRunnerBootstrap.ActiveRunId;
            if (string.IsNullOrEmpty(runId)) return;

            // Ignore suite aggregates; we only count leaf tests for progress.
            if (result.Test != null && result.Test.IsSuite) return;

            switch (result.TestStatus)
            {
                case TestStatus.Passed:  _passed++; break;
                case TestStatus.Failed:  _failed++; break;
                case TestStatus.Skipped: _skipped++; break;
                case TestStatus.Inconclusive: _inconclusive++; break;
            }

            TestRunRegistry.SetCounts(runId, _total, _passed, _failed, _skipped, _inconclusive);

            if (result.TestStatus == TestStatus.Failed)
            {
                var detail = new TestFailureDetail
                {
                    fullName = result.Test != null ? result.Test.FullName : "(unknown)",
                    message = result.Message ?? string.Empty,
                    stackTrace = result.StackTrace ?? string.Empty,
                    duration = (float)result.Duration,
                    assemblyName = GetAssemblyName(result.Test),
                    categories = GetCategories(result.Test),
                };
                TestRunRegistry.AppendFailure(runId, detail);
            }
        }

        public void RunFinished(ITestResultAdaptor result)
        {
            var runId = TestRunnerBootstrap.ActiveRunId;
            if (string.IsNullOrEmpty(runId)) return;

            // Authoritative counts from the root aggregate.
            TestRunRegistry.SetCounts(
                runId,
                result.PassCount + result.FailCount + result.SkipCount + result.InconclusiveCount,
                result.PassCount,
                result.FailCount,
                result.SkipCount,
                result.InconclusiveCount);

            var current = TestRunRegistry.Get(runId);
            string terminal;
            if (current != null && current.status == "cancelling")
            {
                terminal = "cancelled";
            }
            else
            {
                terminal = result.FailCount > 0 ? "failed" : "passed";
            }

            TestRunRegistry.UpdateStatus(runId, terminal);
            TestRunnerBootstrap.ClearActiveRun();
        }

        private static int CountLeafTests(ITestAdaptor node)
        {
            if (node == null) return 0;
            if (!node.IsSuite) return 1;
            var children = node.Children;
            if (children == null) return 0;
            int total = 0;
            foreach (var child in children)
            {
                total += CountLeafTests(child);
            }
            return total;
        }

        private static string GetAssemblyName(ITestAdaptor test)
        {
            // Walk up to the top-most suite; UTF puts the assembly name there as FullName.
            var node = test;
            ITestAdaptor topmost = null;
            while (node != null)
            {
                if (node.IsSuite) topmost = node;
                node = node.Parent;
            }
            return topmost?.FullName ?? string.Empty;
        }

        private static List<string> GetCategories(ITestAdaptor test)
        {
            var list = new List<string>();
            if (test == null) return list;
            var cats = test.Categories;
            if (cats == null) return list;
            foreach (var c in cats)
            {
                if (!string.IsNullOrEmpty(c)) list.Add(c);
            }
            return list;
        }
    }
}
