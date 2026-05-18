using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.UI.Widgets;

namespace FlowDot.VR.UI.Knowledge
{
    /// <summary>
    /// Format-aware document renderer for the Knowledge Base spatial viewer.
    /// Mirrors mobile FlowDotMobile/src/components/Knowledge/DocumentRenderers.tsx
    /// dispatch + styling decisions.
    ///
    /// Two-stage design (split for testability):
    ///   1. <see cref="ParseMarkdown"/> — pure text → List&lt;MdBlock&gt;.
    ///      No Unity dependencies, fully unit-testable.
    ///   2. <see cref="BuildBlocks"/> — block list → TMP/Image children
    ///      under a RectTransform. Unity-only.
    ///
    /// V1 covers ATX headings (1-3), paragraphs with inline bold/italic/
    /// inline-code, bullet/ordered lists, blockquotes, fenced code blocks,
    /// horizontal rules, and ASCII-art preservation. Tables fall through to
    /// monospace plain text. Inline links render as olive text without
    /// click handlers (no system-browser bridge in VR yet).
    /// </summary>
    public static class MarkdownRenderer
    {
        public enum Format { Markdown, Json, Csv, Plain }

        public enum BlockKind
        {
            Heading1, Heading2, Heading3,
            Paragraph,
            BulletItem, OrderedItem,
            Blockquote,
            CodeBlock,         // fenced / ASCII-art
            HorizontalRule,
            Empty,             // blank-line separator (skipped on render)
        }

        public class MdBlock
        {
            public BlockKind Kind;
            public string Text;
            public string Lang;        // for code blocks
            public int OrderedIndex;   // for ordered list items
        }

        // Box-drawing / arrow ranges from mobile DocumentRenderers.tsx:25.
        // ASCII-art lines containing these characters get auto-fenced into
        // a code block so the layout doesn't get re-flowed by the markdown
        // engine.
        static readonly char[] AsciiArtRangeStart = new[] { '←', '─', '▀' };
        static readonly char[] AsciiArtRangeEnd   = new[] { '⇿', '╿', '▟' };

        // ----------------- Format dispatch -----------------

        public static Format ResolveFormat(string mimeType, string filename)
        {
            string ext = (filename ?? string.Empty).ToLowerInvariant();
            int dot = ext.LastIndexOf('.');
            if (dot >= 0) ext = ext.Substring(dot + 1);
            else ext = string.Empty;

            switch (ext)
            {
                case "md":
                case "markdown":
                case "mdx":
                    return Format.Markdown;
                case "json":
                    return Format.Json;
                case "csv":
                case "tsv":
                    return Format.Csv;
            }

            string mime = mimeType ?? string.Empty;
            if (mime == "text/markdown" || mime == "text/x-markdown") return Format.Markdown;
            if (mime == "application/json") return Format.Json;
            if (mime == "text/csv") return Format.Csv;
            return Format.Plain;
        }

        // ----------------- Public entry -----------------

        /// <summary>
        /// Top-level render call: clears the target's children and rebuilds
        /// based on detected format. The target is expected to be a
        /// VerticalLayoutGroup-driven content node so the children stack
        /// vertically.
        /// </summary>
        public static void Render(string mimeType, string filename, string content, RectTransform target)
        {
            if (target == null) return;
            // Clear existing children. Caller should have set up a
            // VerticalLayoutGroup + ContentSizeFitter on `target`.
            for (int i = target.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(target.GetChild(i).gameObject);
            }

            string body = content ?? string.Empty;
            switch (ResolveFormat(mimeType, filename))
            {
                case Format.Markdown:
                {
                    var blocks = ParseMarkdown(body);
                    BuildBlocks(target, blocks);
                    break;
                }
                case Format.Json:
                    BuildSingleCodeBlock(target, PrettyPrintJsonOrFallback(body), "json");
                    break;
                case Format.Csv:
                    // V1: monospace plain. Sortable table is a v2 promotion.
                    BuildSingleCodeBlock(target, body, "csv");
                    break;
                default:
                    BuildPlain(target, string.IsNullOrEmpty(body) ? "(empty)" : body);
                    break;
            }
        }

        // ----------------- Pure parser -----------------

        /// <summary>
        /// Line-by-line block parser. NOT a full CommonMark implementation —
        /// covers the documents users actually keep in the KB (notes /
        /// recipes / plans). Inline rich text (bold / italic / code) is
        /// passed through verbatim and converted to TMP rich text by
        /// <see cref="InlineToTmpRichText"/> at render time.
        /// </summary>
        public static List<MdBlock> ParseMarkdown(string source)
        {
            var blocks = new List<MdBlock>();
            if (string.IsNullOrEmpty(source)) return blocks;

            // First pass: auto-fence ASCII-art runs (mirror mobile's
            // fenceAsciiArtBlocks). Contiguous lines containing
            // box-drawing or arrow chars get wrapped in ```...``` so the
            // block parser treats them as a single code block. Existing
            // fences are preserved as-is.
            string fenced = FenceAsciiArtBlocks(source);
            string[] lines = fenced.Replace("\r\n", "\n").Split('\n');

            int i = 0;
            int orderedCounter = 0;
            while (i < lines.Length)
            {
                string line = lines[i];
                string trimmed = line.TrimStart();

                // Fenced code block: ``` ...optional lang... \n ... \n ```
                if (trimmed.StartsWith("```", StringComparison.Ordinal))
                {
                    string lang = trimmed.Length > 3 ? trimmed.Substring(3).Trim() : null;
                    var sb = new StringBuilder();
                    i++;
                    while (i < lines.Length && !lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
                    {
                        if (sb.Length > 0) sb.Append('\n');
                        sb.Append(lines[i]);
                        i++;
                    }
                    // Skip the closing fence (or EOF).
                    if (i < lines.Length) i++;
                    blocks.Add(new MdBlock { Kind = BlockKind.CodeBlock, Text = sb.ToString(), Lang = lang });
                    continue;
                }

                // Horizontal rule: ---, ***, ___ on a line by itself.
                string trimmedFull = line.Trim();
                if (trimmedFull.Length >= 3 && (
                    IsAllSame(trimmedFull, '-') ||
                    IsAllSame(trimmedFull, '*') ||
                    IsAllSame(trimmedFull, '_')))
                {
                    blocks.Add(new MdBlock { Kind = BlockKind.HorizontalRule });
                    i++;
                    orderedCounter = 0;
                    continue;
                }

                // ATX headings.
                if (trimmed.StartsWith("# ", StringComparison.Ordinal))
                {
                    blocks.Add(new MdBlock { Kind = BlockKind.Heading1, Text = trimmed.Substring(2).Trim() });
                    i++;
                    orderedCounter = 0;
                    continue;
                }
                if (trimmed.StartsWith("## ", StringComparison.Ordinal))
                {
                    blocks.Add(new MdBlock { Kind = BlockKind.Heading2, Text = trimmed.Substring(3).Trim() });
                    i++;
                    orderedCounter = 0;
                    continue;
                }
                if (trimmed.StartsWith("### ", StringComparison.Ordinal)
                    || trimmed.StartsWith("#### ", StringComparison.Ordinal)
                    || trimmed.StartsWith("##### ", StringComparison.Ordinal)
                    || trimmed.StartsWith("###### ", StringComparison.Ordinal))
                {
                    int hashCount = 0;
                    while (hashCount < trimmed.Length && trimmed[hashCount] == '#') hashCount++;
                    blocks.Add(new MdBlock
                    {
                        Kind = BlockKind.Heading3,
                        Text = trimmed.Substring(hashCount).Trim()
                    });
                    i++;
                    orderedCounter = 0;
                    continue;
                }

                // Bullet list item.
                if (trimmed.StartsWith("- ", StringComparison.Ordinal)
                    || trimmed.StartsWith("* ", StringComparison.Ordinal)
                    || trimmed.StartsWith("+ ", StringComparison.Ordinal))
                {
                    blocks.Add(new MdBlock { Kind = BlockKind.BulletItem, Text = trimmed.Substring(2) });
                    i++;
                    orderedCounter = 0;
                    continue;
                }

                // Ordered list item: "1. ...", "2. ...". The number is
                // preserved verbatim (we don't auto-renumber).
                int orderedNum = ParseOrderedItemNumber(trimmed, out int orderedTextStart);
                if (orderedNum > 0)
                {
                    orderedCounter = orderedNum;
                    blocks.Add(new MdBlock
                    {
                        Kind = BlockKind.OrderedItem,
                        Text = trimmed.Substring(orderedTextStart),
                        OrderedIndex = orderedNum
                    });
                    i++;
                    continue;
                }

                // Blockquote: lines starting with "> " accumulate.
                if (trimmed.StartsWith("> ", StringComparison.Ordinal))
                {
                    var sb = new StringBuilder();
                    while (i < lines.Length && lines[i].TrimStart().StartsWith("> ", StringComparison.Ordinal))
                    {
                        if (sb.Length > 0) sb.Append(' ');
                        sb.Append(lines[i].TrimStart().Substring(2).Trim());
                        i++;
                    }
                    blocks.Add(new MdBlock { Kind = BlockKind.Blockquote, Text = sb.ToString() });
                    orderedCounter = 0;
                    continue;
                }

                // Empty line — separator. Resets ordered-list counter.
                if (string.IsNullOrWhiteSpace(line))
                {
                    blocks.Add(new MdBlock { Kind = BlockKind.Empty });
                    i++;
                    orderedCounter = 0;
                    continue;
                }

                // Default: paragraph. Collect contiguous non-empty,
                // non-special-prefix lines into one paragraph block.
                var paraSb = new StringBuilder();
                while (i < lines.Length)
                {
                    string ln = lines[i];
                    string t = ln.TrimStart();
                    if (string.IsNullOrWhiteSpace(ln)) break;
                    if (t.StartsWith("#", StringComparison.Ordinal)) break;
                    if (t.StartsWith("- ") || t.StartsWith("* ") || t.StartsWith("+ ")) break;
                    if (t.StartsWith("> ")) break;
                    if (t.StartsWith("```")) break;
                    if (ParseOrderedItemNumber(t, out _) > 0) break;
                    string trimEnd = ln.Trim();
                    if (trimEnd.Length >= 3 && (IsAllSame(trimEnd, '-') || IsAllSame(trimEnd, '*') || IsAllSame(trimEnd, '_'))) break;
                    if (paraSb.Length > 0) paraSb.Append(' ');
                    paraSb.Append(t);
                    i++;
                }
                if (paraSb.Length > 0)
                {
                    blocks.Add(new MdBlock { Kind = BlockKind.Paragraph, Text = paraSb.ToString() });
                }
            }
            return blocks;
        }

        /// <summary>
        /// Direct port of mobile fenceAsciiArtBlocks (DocumentRenderers.tsx:25-58).
        /// Wraps contiguous box-drawing / arrow lines outside an existing
        /// fence in ```...``` so the block parser treats them as code.
        /// </summary>
        public static string FenceAsciiArtBlocks(string source)
        {
            if (string.IsNullOrEmpty(source)) return source ?? string.Empty;
            string[] lines = source.Replace("\r\n", "\n").Split('\n');
            var output = new List<string>(lines.Length);
            var buf = new List<string>();
            bool inFence = false;

            void FlushBuf()
            {
                if (buf.Count == 0) return;
                output.Add("```");
                output.AddRange(buf);
                output.Add("```");
                buf.Clear();
            }

            foreach (var line in lines)
            {
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("```", StringComparison.Ordinal))
                {
                    FlushBuf();
                    inFence = !inFence;
                    output.Add(line);
                    continue;
                }
                if (inFence) { output.Add(line); continue; }
                if (ContainsBoxDrawingChar(line))
                {
                    buf.Add(line);
                }
                else
                {
                    FlushBuf();
                    output.Add(line);
                }
            }
            FlushBuf();
            return string.Join("\n", output);
        }

        static bool ContainsBoxDrawingChar(string line)
        {
            if (string.IsNullOrEmpty(line)) return false;
            foreach (char c in line)
            {
                for (int i = 0; i < AsciiArtRangeStart.Length; i++)
                {
                    if (c >= AsciiArtRangeStart[i] && c <= AsciiArtRangeEnd[i]) return true;
                }
            }
            return false;
        }

        static bool IsAllSame(string s, char c)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++) if (s[i] != c) return false;
            return true;
        }

        static int ParseOrderedItemNumber(string trimmed, out int textStart)
        {
            textStart = -1;
            if (string.IsNullOrEmpty(trimmed) || !char.IsDigit(trimmed[0])) return 0;
            int i = 0;
            while (i < trimmed.Length && char.IsDigit(trimmed[i])) i++;
            if (i == 0 || i >= trimmed.Length) return 0;
            if (trimmed[i] != '.' && trimmed[i] != ')') return 0;
            if (i + 1 >= trimmed.Length || trimmed[i + 1] != ' ') return 0;
            if (int.TryParse(trimmed.Substring(0, i), out int n))
            {
                textStart = i + 2;
                return n;
            }
            return 0;
        }

        // ----------------- Inline rich-text conversion -----------------

        /// <summary>
        /// Converts a single line of markdown inline syntax (`**bold**`,
        /// `*italic*`, `` `code` ``, `[text](url)`) into TMP-native rich
        /// text (`&lt;b&gt;`, `&lt;i&gt;`, `&lt;color&gt;`). Conservative —
        /// only handles patterns we use; nested/escaped cases pass through
        /// verbatim. Returns a TMP-safe string (every literal `&lt;` is
        /// escaped via `&lt;noparse&gt;` for inline-code segments).
        /// </summary>
        public static string InlineToTmpRichText(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            // First, extract inline-code segments and protect them with
            // <noparse>. Inline code = single-backtick wrapped.
            var sb = new StringBuilder(text.Length + 16);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '`')
                {
                    int end = text.IndexOf('`', i + 1);
                    if (end > i)
                    {
                        string code = text.Substring(i + 1, end - i - 1);
                        sb.Append("<color=#9AA4B0><noparse>");
                        sb.Append(code);
                        sb.Append("</noparse></color>");
                        i = end + 1;
                        continue;
                    }
                }
                sb.Append(c);
                i++;
            }
            string s = sb.ToString();

            // Bold: **text** → <b>text</b>. Greedy non-overlapping passes.
            s = ReplacePairs(s, "**", "<b>", "</b>");
            // Italic: *text* (NOT inside the now-converted <b> tags).
            // We do a naive single-asterisk pass; users rarely mix bare *
            // outside of bold in our docs.
            s = ReplacePairs(s, "*", "<i>", "</i>");
            // Underline-italic alternative: _text_
            s = ReplacePairs(s, "_", "<i>", "</i>");
            // Inline links [text](url) → olive text only (no click handler in v1).
            s = ReplaceLinks(s);
            return s;
        }

        static string ReplacePairs(string source, string token, string open, string close)
        {
            if (string.IsNullOrEmpty(source)) return source;
            var sb = new StringBuilder(source.Length + 16);
            int i = 0;
            bool inside = false;
            while (i < source.Length)
            {
                if (i + token.Length <= source.Length && source.Substring(i, token.Length) == token)
                {
                    sb.Append(inside ? close : open);
                    inside = !inside;
                    i += token.Length;
                    continue;
                }
                sb.Append(source[i]);
                i++;
            }
            // If we ended mid-pair (odd count), close it so we don't leave
            // a hanging tag in the output.
            if (inside) sb.Append(close);
            return sb.ToString();
        }

        static string ReplaceLinks(string source)
        {
            if (string.IsNullOrEmpty(source)) return source;
            var sb = new StringBuilder(source.Length);
            int i = 0;
            while (i < source.Length)
            {
                if (source[i] == '[')
                {
                    int closeBracket = source.IndexOf(']', i + 1);
                    if (closeBracket > i
                        && closeBracket + 1 < source.Length
                        && source[closeBracket + 1] == '(')
                    {
                        int closeParen = source.IndexOf(')', closeBracket + 2);
                        if (closeParen > closeBracket)
                        {
                            string label = source.Substring(i + 1, closeBracket - i - 1);
                            sb.Append("<color=#A7B26F>");
                            sb.Append(label);
                            sb.Append("</color>");
                            i = closeParen + 1;
                            continue;
                        }
                    }
                }
                sb.Append(source[i]);
                i++;
            }
            return sb.ToString();
        }

        // ----------------- Unity build layer -----------------

        public static void BuildBlocks(RectTransform parent, List<MdBlock> blocks)
        {
            if (blocks == null) return;
            foreach (var b in blocks)
            {
                switch (b.Kind)
                {
                    case BlockKind.Empty:
                        // Tight gap; the parent's VerticalLayoutGroup spacing
                        // handles paragraph separation already.
                        break;
                    case BlockKind.Heading1:
                        BuildHeading(parent, b.Text, fontSize: 30, color: UiTokens.OliveAccent, withRule: true);
                        break;
                    case BlockKind.Heading2:
                        BuildHeading(parent, b.Text, fontSize: 24, color: Color.white, withRule: false);
                        break;
                    case BlockKind.Heading3:
                        BuildHeading(parent, b.Text, fontSize: 20, color: Color.white, withRule: false);
                        break;
                    case BlockKind.Paragraph:
                        BuildParagraph(parent, b.Text);
                        break;
                    case BlockKind.BulletItem:
                        BuildListItem(parent, "•  " + InlineToTmpRichText(b.Text));
                        break;
                    case BlockKind.OrderedItem:
                        BuildListItem(parent, $"{b.OrderedIndex}.  {InlineToTmpRichText(b.Text)}");
                        break;
                    case BlockKind.Blockquote:
                        BuildBlockquote(parent, b.Text);
                        break;
                    case BlockKind.CodeBlock:
                        BuildCodeBlock(parent, b.Text, b.Lang);
                        break;
                    case BlockKind.HorizontalRule:
                        BuildHorizontalRule(parent);
                        break;
                }
            }
        }

        static GameObject BuildTextBlock(
            RectTransform parent, string text, int fontSize, Color color,
            FontStyles style = FontStyles.Normal, bool monospace = false)
        {
            var go = new GameObject("MdText", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.raycastTarget = false;
            tmp.richText = true;
            // TMP version-tolerant word wrap (same trick CallView uses).
            var t = tmp.GetType();
            var p = t.GetProperty("textWrappingMode");
            if (p != null) p.SetValue(tmp, System.Enum.ToObject(p.PropertyType, 1));
            else
            {
                var legacy = t.GetProperty("enableWordWrapping");
                if (legacy != null) legacy.SetValue(tmp, true);
            }
            return go;
        }

        static void BuildHeading(RectTransform parent, string text, int fontSize, Color color, bool withRule)
        {
            BuildTextBlock(parent, text, fontSize, color, FontStyles.Bold);
            if (withRule) BuildHorizontalRule(parent, alpha: 0.45f);
        }

        static void BuildParagraph(RectTransform parent, string text)
        {
            BuildTextBlock(parent, InlineToTmpRichText(text), 18, new Color(0.92f, 0.92f, 0.92f, 1f));
        }

        static void BuildListItem(RectTransform parent, string text)
        {
            BuildTextBlock(parent, text, 18, new Color(0.92f, 0.92f, 0.92f, 1f));
        }

        static void BuildBlockquote(RectTransform parent, string text)
        {
            // Simple translucent left-bar treatment via a rounded panel.
            var go = new GameObject("Blockquote",
                typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(UiTokens.OliveAccent.r, UiTokens.OliveAccent.g, UiTokens.OliveAccent.b, 0.18f);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 36;
            le.preferredHeight = 36; // ContentSizeFitter on the inner text will grow it via the child's preferred height; we set a minimum so single-line quotes look right.

            var inner = new GameObject("Inner", typeof(RectTransform));
            inner.transform.SetParent(go.transform, false);
            var iRt = (RectTransform)inner.transform;
            iRt.anchorMin = Vector2.zero;
            iRt.anchorMax = Vector2.one;
            iRt.offsetMin = new Vector2(14, 6);
            iRt.offsetMax = new Vector2(-10, -6);
            var tmp = inner.AddComponent<TextMeshProUGUI>();
            tmp.text = InlineToTmpRichText(text);
            tmp.fontSize = 17;
            tmp.color = new Color(0.85f, 0.85f, 0.85f, 1f);
            tmp.fontStyle = FontStyles.Italic;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.raycastTarget = false;
            // Word wrap reflection.
            var t = tmp.GetType();
            var p = t.GetProperty("textWrappingMode");
            if (p != null) p.SetValue(tmp, System.Enum.ToObject(p.PropertyType, 1));
            else
            {
                var legacy = t.GetProperty("enableWordWrapping");
                if (legacy != null) legacy.SetValue(tmp, true);
            }
            // Have the LayoutElement track the inner content size so multi-
            // line quotes expand properly.
            var fit = inner.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        static void BuildCodeBlock(RectTransform parent, string code, string lang)
        {
            var go = new GameObject("CodeBlock",
                typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.04f, 0.06f, 0.10f, 0.85f);

            var inner = new GameObject("Inner", typeof(RectTransform));
            inner.transform.SetParent(go.transform, false);
            var iRt = (RectTransform)inner.transform;
            iRt.anchorMin = Vector2.zero;
            iRt.anchorMax = Vector2.one;
            iRt.offsetMin = new Vector2(12, 8);
            iRt.offsetMax = new Vector2(-12, -8);
            var tmp = inner.AddComponent<TextMeshProUGUI>();
            // Fenced code is rendered verbatim; we intentionally do NOT pass
            // it through InlineToTmpRichText. Wrap in <noparse> to suppress
            // any TMP rich-text expansion of < > inside source samples.
            tmp.text = $"<noparse>{code ?? string.Empty}</noparse>";
            tmp.fontSize = 16;
            tmp.color = new Color(0.85f, 0.92f, 0.85f, 1f);
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.raycastTarget = false;
            // No word-wrap inside code blocks — preserve the user's exact
            // line layout (especially for ASCII art).
            var t = tmp.GetType();
            var p = t.GetProperty("textWrappingMode");
            if (p != null) p.SetValue(tmp, System.Enum.ToObject(p.PropertyType, 0)); // 0 = none
            else
            {
                var legacy = t.GetProperty("enableWordWrapping");
                if (legacy != null) legacy.SetValue(tmp, false);
            }
            // Outer container needs to size to inner content.
            var fit = inner.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var outerLe = go.AddComponent<LayoutElement>();
            outerLe.minHeight = 36;
        }

        static void BuildHorizontalRule(RectTransform parent, float alpha = 0.18f)
        {
            var go = new GameObject("HR", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            var img = go.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, alpha);
            img.raycastTarget = false;
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 2;
            le.preferredHeight = 2;
        }

        static void BuildSingleCodeBlock(RectTransform parent, string content, string lang)
        {
            BuildCodeBlock(parent, content, lang);
        }

        static void BuildPlain(RectTransform parent, string content)
        {
            // Monospace-aliased plain text in a code-block container so it
            // inherits the same dim panel treatment.
            BuildCodeBlock(parent, content, null);
        }

        static string PrettyPrintJsonOrFallback(string content)
        {
            if (string.IsNullOrEmpty(content)) return "(empty)";
            // JsonUtility doesn't pretty-print arbitrary JSON; do a simple
            // brace-aware reformat. Conservative — strings preserved verbatim.
            try { return PrettyPrintJsonRaw(content); }
            catch { return content; }
        }

        static string PrettyPrintJsonRaw(string raw)
        {
            var sb = new StringBuilder(raw.Length + raw.Length / 8);
            int indent = 0;
            bool inStr = false;
            bool esc = false;
            void NewLine()
            {
                sb.Append('\n');
                for (int k = 0; k < indent; k++) sb.Append("  ");
            }
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (inStr)
                {
                    sb.Append(c);
                    if (esc) { esc = false; continue; }
                    if (c == '\\') { esc = true; continue; }
                    if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; sb.Append(c); continue; }
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r') continue;
                if (c == '{' || c == '[')
                {
                    sb.Append(c);
                    indent++;
                    NewLine();
                    continue;
                }
                if (c == '}' || c == ']')
                {
                    indent = System.Math.Max(0, indent - 1);
                    NewLine();
                    sb.Append(c);
                    continue;
                }
                if (c == ',') { sb.Append(c); NewLine(); continue; }
                if (c == ':') { sb.Append(": "); continue; }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
