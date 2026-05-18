using NUnit.Framework;
using FlowDot.VR.LiveKit;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Tests for <see cref="PermissionKeyParser"/>. Frozen against the mobile
    /// parser at FlowDotMobile/src/components/Agent/ToolPermissionsManager.tsx::parseKey
    /// so a grant string written by either client renders the same way on
    /// both surfaces.
    /// </summary>
    public class PermissionKeyParserTests
    {
        [Test]
        public void Plain_ToolGrant_Splits_Toolkit_And_Tool()
        {
            var p = PermissionKeyParser.Parse("flowdot-core__list_workflows");
            Assert.AreEqual("Core", p.Toolkit);
            Assert.AreEqual("List Workflows", p.Tool);
            Assert.IsNull(p.Badge);
        }

        [Test]
        public void Toolkit_Wildcard_Renders_With_Badge()
        {
            var p = PermissionKeyParser.Parse("flowdot-core__*");
            Assert.AreEqual("Core", p.Toolkit);
            Assert.AreEqual("Every tool in this toolkit", p.Tool);
            Assert.AreEqual("toolkit-wide", p.Badge);
        }

        [Test]
        public void PerQuery_Research_Grant_Hides_Digest_Sets_Badge()
        {
            // Mobile uses a 12-hex digest suffix (sha256 truncated) for
            // research per-query keys. The parser must drop the digest from
            // the display and tag the badge as "per-query".
            var p = PermissionKeyParser.Parse("flowdot-research__web_search__a1b2c3d4e5f6");
            Assert.AreEqual("Research", p.Toolkit);
            Assert.AreEqual("Web Search", p.Tool);
            Assert.AreEqual("per-query", p.Badge);
        }

        [Test]
        public void ThreeParts_NonHex_Last_Treated_As_Compound_Tool_Name()
        {
            // Some tools have `__` in their internal name. Parts 1..n should
            // be joined with __ (mirrors mobile's parts.slice(1).join('__')).
            // Mobile's TitleCase splits on /[-_]/ then filters empties, so the
            // double underscore collapses to a single space; ours does the
            // same via the "skip if previous was space" guard.
            var p = PermissionKeyParser.Parse("flowdot-core__embed__model");
            Assert.AreEqual("Core", p.Toolkit);
            Assert.AreEqual("Embed Model", p.Tool);
            Assert.IsNull(p.Badge);
        }

        [Test]
        public void Installed_Toolkit_Hash_Is_Surfaced_With_Prefix()
        {
            // installed:<hash> lets the user match the entry against
            // list_agent_toolkits in voice mode.
            var p = PermissionKeyParser.Parse("installed:7d3fab__send_email");
            Assert.AreEqual("Installed: 7d3fab", p.Toolkit);
            Assert.AreEqual("Send Email", p.Tool);
            Assert.IsNull(p.Badge);
        }

        [Test]
        public void Empty_Or_Null_Key_Renders_Safely()
        {
            var p = PermissionKeyParser.Parse(null);
            Assert.AreEqual("Unknown", p.Toolkit);
            Assert.AreEqual("", p.Tool);

            var q = PermissionKeyParser.Parse("");
            Assert.AreEqual("Unknown", q.Toolkit);
            Assert.AreEqual("", q.Tool);
        }

        [Test]
        public void Single_Token_No_Separator_Renders_As_Tool_Only()
        {
            var p = PermissionKeyParser.Parse("orphan_key");
            Assert.AreEqual("Unknown", p.Toolkit);
            Assert.AreEqual("orphan_key", p.Tool);
        }

        [Test]
        public void NonHex_TwelveChar_Tail_Is_Not_PerQuery_Badge()
        {
            // 12-char tail must be HEX to be treated as a digest. Otherwise
            // the parser must fall back to "compound tool name" path so we
            // don't mis-flag a tool whose third part happens to be 12 chars.
            var p = PermissionKeyParser.Parse("flowdot-core__do__notreallyhex");
            Assert.AreEqual("Core", p.Toolkit);
            Assert.IsNull(p.Badge);
            // Joined remainder "do__notreallyhex" → consecutive '__' collapses
            // to a single space, mirroring mobile's split+filter+join pattern.
            Assert.AreEqual("Do Notreallyhex", p.Tool);
        }

        [Test]
        public void PrettifyToolkit_Strips_Flowdot_Prefix_And_TitleCases_Hyphens()
        {
            Assert.AreEqual("Knowledge", PermissionKeyParser.PrettifyToolkit("flowdot-knowledge"));
            Assert.AreEqual("Email", PermissionKeyParser.PrettifyToolkit("flowdot-email"));
            // Multi-word: hyphen → space + title case.
            Assert.AreEqual("Custom Stuff", PermissionKeyParser.PrettifyToolkit("flowdot-custom-stuff"));
        }

        [Test]
        public void PrettifyTool_Underscore_To_Space_Title_Case()
        {
            Assert.AreEqual("Web Search", PermissionKeyParser.PrettifyTool("web_search"));
            Assert.AreEqual("List Workflows", PermissionKeyParser.PrettifyTool("list_workflows"));
        }
    }
}
