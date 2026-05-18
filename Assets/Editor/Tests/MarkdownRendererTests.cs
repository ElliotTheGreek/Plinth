using System.Collections.Generic;
using NUnit.Framework;
using FlowDot.VR.UI.Knowledge;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Block-parser tests for <see cref="MarkdownRenderer"/>. The pure parser
    /// has no Unity dependencies so it runs as plain [Test] cases.
    ///
    /// Coverage targets:
    ///   - ATX headings 1–6 (5+6 collapse to H3 styling).
    ///   - Paragraphs collapse multi-line runs to one block.
    ///   - Bullet (-, *, +) and ordered list items.
    ///   - Blockquotes accumulate contiguous "> " lines.
    ///   - Fenced code blocks preserve interior verbatim.
    ///   - Horizontal rules (---/***/___).
    ///   - ASCII-art auto-fencing wraps box-drawing into a code block.
    ///   - Format dispatch by mime/ext.
    /// </summary>
    public class MarkdownRendererTests
    {
        [Test]
        public void ResolveFormat_ByExtension_TakesPrecedenceOverMime()
        {
            Assert.AreEqual(MarkdownRenderer.Format.Markdown,
                MarkdownRenderer.ResolveFormat("application/octet-stream", "notes.md"));
            Assert.AreEqual(MarkdownRenderer.Format.Json,
                MarkdownRenderer.ResolveFormat("text/plain", "data.json"));
            Assert.AreEqual(MarkdownRenderer.Format.Csv,
                MarkdownRenderer.ResolveFormat("application/octet-stream", "rows.csv"));
        }

        [Test]
        public void ResolveFormat_FallsBackToMime_WhenExtensionAmbiguous()
        {
            Assert.AreEqual(MarkdownRenderer.Format.Markdown,
                MarkdownRenderer.ResolveFormat("text/markdown", "file"));
            Assert.AreEqual(MarkdownRenderer.Format.Plain,
                MarkdownRenderer.ResolveFormat("text/plain", "file"));
        }

        [Test]
        public void Parse_AtxHeadings_ProduceHeadingBlocks()
        {
            var blocks = MarkdownRenderer.ParseMarkdown("# Title\n## Subtitle\n### Section\n#### Smaller");
            // Empty separators between adjacent block lines collapse only if
            // there's a blank line — back-to-back headings each become their
            // own block.
            var headings = FilterKind(blocks, MarkdownRenderer.BlockKind.Heading1,
                MarkdownRenderer.BlockKind.Heading2, MarkdownRenderer.BlockKind.Heading3);
            Assert.AreEqual(4, headings.Count);
            Assert.AreEqual(MarkdownRenderer.BlockKind.Heading1, headings[0].Kind);
            Assert.AreEqual("Title", headings[0].Text);
            Assert.AreEqual(MarkdownRenderer.BlockKind.Heading2, headings[1].Kind);
            Assert.AreEqual("Subtitle", headings[1].Text);
            Assert.AreEqual(MarkdownRenderer.BlockKind.Heading3, headings[2].Kind);
            Assert.AreEqual("Section", headings[2].Text);
            Assert.AreEqual(MarkdownRenderer.BlockKind.Heading3, headings[3].Kind);
            Assert.AreEqual("Smaller", headings[3].Text);
        }

        [Test]
        public void Parse_Paragraph_CollapsesContiguousLines()
        {
            var blocks = MarkdownRenderer.ParseMarkdown("First line\nsecond line\nthird line");
            var paras = FilterKind(blocks, MarkdownRenderer.BlockKind.Paragraph);
            Assert.AreEqual(1, paras.Count);
            Assert.AreEqual("First line second line third line", paras[0].Text);
        }

        [Test]
        public void Parse_BlankLine_SeparatesParagraphs()
        {
            var blocks = MarkdownRenderer.ParseMarkdown("Para A\n\nPara B");
            var paras = FilterKind(blocks, MarkdownRenderer.BlockKind.Paragraph);
            Assert.AreEqual(2, paras.Count);
            Assert.AreEqual("Para A", paras[0].Text);
            Assert.AreEqual("Para B", paras[1].Text);
        }

        [Test]
        public void Parse_BulletList_AllVariants()
        {
            var blocks = MarkdownRenderer.ParseMarkdown("- one\n* two\n+ three");
            var items = FilterKind(blocks, MarkdownRenderer.BlockKind.BulletItem);
            Assert.AreEqual(3, items.Count);
            Assert.AreEqual("one", items[0].Text);
            Assert.AreEqual("two", items[1].Text);
            Assert.AreEqual("three", items[2].Text);
        }

        [Test]
        public void Parse_OrderedList_PreservesNumbers()
        {
            var blocks = MarkdownRenderer.ParseMarkdown("1. first\n2. second\n5. fifth");
            var items = FilterKind(blocks, MarkdownRenderer.BlockKind.OrderedItem);
            Assert.AreEqual(3, items.Count);
            Assert.AreEqual(1, items[0].OrderedIndex);
            Assert.AreEqual(2, items[1].OrderedIndex);
            Assert.AreEqual(5, items[2].OrderedIndex);
            Assert.AreEqual("first", items[0].Text);
            Assert.AreEqual("fifth", items[2].Text);
        }

        [Test]
        public void Parse_Blockquote_AccumulatesLines()
        {
            var blocks = MarkdownRenderer.ParseMarkdown("> first line\n> second line");
            var quotes = FilterKind(blocks, MarkdownRenderer.BlockKind.Blockquote);
            Assert.AreEqual(1, quotes.Count);
            Assert.AreEqual("first line second line", quotes[0].Text);
        }

        [Test]
        public void Parse_CodeBlock_PreservesInterior_AndCapturesLang()
        {
            var src = "```csharp\nvar x = 1;\nConsole.WriteLine(x);\n```";
            var blocks = MarkdownRenderer.ParseMarkdown(src);
            var code = FilterKind(blocks, MarkdownRenderer.BlockKind.CodeBlock);
            Assert.AreEqual(1, code.Count);
            Assert.AreEqual("csharp", code[0].Lang);
            Assert.AreEqual("var x = 1;\nConsole.WriteLine(x);", code[0].Text);
        }

        [Test]
        public void Parse_HorizontalRule_AllVariants()
        {
            var blocks = MarkdownRenderer.ParseMarkdown("---\n***\n___");
            var rules = FilterKind(blocks, MarkdownRenderer.BlockKind.HorizontalRule);
            Assert.AreEqual(3, rules.Count);
        }

        [Test]
        public void FenceAsciiArt_WrapsBoxDrawingRunIntoCodeBlock()
        {
            string ascii =
                "Some prose.\n" +
                "┌──────────┐\n" +
                "│ A diagram │\n" +
                "└──────────┘\n" +
                "More prose.";
            string fenced = MarkdownRenderer.FenceAsciiArtBlocks(ascii);
            // Expect three lines wrapped inside ``` … ```.
            StringAssert.Contains("```\n┌──────────┐", fenced);
            StringAssert.Contains("└──────────┘\n```", fenced);
            // Surrounding prose intact.
            StringAssert.Contains("Some prose.", fenced);
            StringAssert.Contains("More prose.", fenced);
        }

        [Test]
        public void FenceAsciiArt_LeavesExistingFencesAlone()
        {
            string src = "```\nverbatim ─ inside fence\n```\nnormal line";
            string fenced = MarkdownRenderer.FenceAsciiArtBlocks(src);
            // The interior dash-line must NOT get re-fenced.
            // Count occurrences of ``` — should be exactly 2 (open + close).
            int count = 0;
            int idx = 0;
            while ((idx = fenced.IndexOf("```", idx, System.StringComparison.Ordinal)) >= 0)
            {
                count++;
                idx += 3;
            }
            Assert.AreEqual(2, count, "Existing fence must not be split or duplicated by ASCII-art pass.");
        }

        [Test]
        public void InlineToTmpRichText_BoldItalicCode_ProduceTmpTags()
        {
            string s = MarkdownRenderer.InlineToTmpRichText("This is **bold** and *italic* and `code`.");
            StringAssert.Contains("<b>bold</b>", s);
            StringAssert.Contains("<i>italic</i>", s);
            StringAssert.Contains("<noparse>code</noparse>", s);
        }

        [Test]
        public void InlineToTmpRichText_UnclosedBold_StillCloses()
        {
            string s = MarkdownRenderer.InlineToTmpRichText("Half **a sentence");
            StringAssert.Contains("<b>", s);
            StringAssert.Contains("</b>", s);
        }

        [Test]
        public void Parse_FullDocument_SequenceMatchesExpected()
        {
            string src = @"# Heading

A paragraph with **bold** and *italic*.

- one
- two

```
code line
```

> quote line

---

Trailing paragraph.";
            var blocks = MarkdownRenderer.ParseMarkdown(src);
            // Filter out Empty separators for a stable sequence assertion.
            var nonEmpty = new List<MarkdownRenderer.MdBlock>();
            foreach (var b in blocks)
            {
                if (b.Kind != MarkdownRenderer.BlockKind.Empty) nonEmpty.Add(b);
            }
            Assert.AreEqual(MarkdownRenderer.BlockKind.Heading1,      nonEmpty[0].Kind);
            Assert.AreEqual(MarkdownRenderer.BlockKind.Paragraph,     nonEmpty[1].Kind);
            Assert.AreEqual(MarkdownRenderer.BlockKind.BulletItem,    nonEmpty[2].Kind);
            Assert.AreEqual(MarkdownRenderer.BlockKind.BulletItem,    nonEmpty[3].Kind);
            Assert.AreEqual(MarkdownRenderer.BlockKind.CodeBlock,     nonEmpty[4].Kind);
            Assert.AreEqual(MarkdownRenderer.BlockKind.Blockquote,    nonEmpty[5].Kind);
            Assert.AreEqual(MarkdownRenderer.BlockKind.HorizontalRule, nonEmpty[6].Kind);
            Assert.AreEqual(MarkdownRenderer.BlockKind.Paragraph,     nonEmpty[7].Kind);
        }

        [Test]
        public void NormalizePaginatorJson_RewritesInnerDataKey()
        {
            // The Laravel paginator envelope shape:
            string raw = "{\"success\":true,\"data\":{\"current_page\":1,\"data\":[{\"id\":1}],\"last_page\":2,\"total\":40}}";
            string normalized = FlowDot.VR.Services.KnowledgeApi.NormalizePaginatorJson(raw);
            // The INNER `"data"` should now be `"items"`. The outer should stay
            // as `"data"` (only one rename).
            StringAssert.Contains("\"items\":[{\"id\":1}]", normalized);
            // Outer envelope still says data.
            StringAssert.StartsWith("{\"success\":true,\"data\":{", normalized);
        }

        // ----------------- Helpers -----------------

        static List<MarkdownRenderer.MdBlock> FilterKind(
            List<MarkdownRenderer.MdBlock> blocks, params MarkdownRenderer.BlockKind[] kinds)
        {
            var result = new List<MarkdownRenderer.MdBlock>();
            var set = new HashSet<MarkdownRenderer.BlockKind>(kinds);
            foreach (var b in blocks) if (set.Contains(b.Kind)) result.Add(b);
            return result;
        }
    }
}
