using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.Services;
using FlowDot.VR.UI.Knowledge;
using FlowDot.VR.UI.Widgets;

namespace FlowDot.VR.UI.Views
{
    /// <summary>
    /// Spatial big-window viewer for a Knowledge Base document. Mirrors the
    /// <see cref="AgentSpatialView"/> chrome — world-space SpatialPanel with
    /// drag-bar + pin + close + resize. Body is a vertical scroll list
    /// populated by <see cref="MarkdownRenderer.Render"/>.
    ///
    /// Single instance reused across opens. <see cref="Open"/> swaps the
    /// content; pinning lets the user keep one document while opening
    /// another only by promoting to multi-instance later (out of scope v1).
    /// </summary>
    public class KnowledgeDocumentSpatialView : MonoBehaviour, IFlowDotView
    {
        public string Key => "knowledge-doc";
        public string Title => "Knowledge document";
        public bool IsVisible => _panel != null && _panel.gameObject.activeSelf;
        public bool IsPinned => _panel != null && _panel.IsPinned;

        SpatialPanel _panel;
        FlowDotBootstrap _boot;
        RectTransform _scrollContent;
        TextMeshProUGUI _statusText;
        CancellationTokenSource _loadCts;
        int _currentDocId;

        public static KnowledgeDocumentSpatialView Build(Transform sceneRoot, Camera headCamera)
        {
            // Default position — 1.5m in front, slightly to the LEFT so it
            // doesn't overlap the agent panel (which spawns to the right).
            var pos = headCamera != null
                ? headCamera.transform.position + headCamera.transform.forward * 1.5f
                  + headCamera.transform.right * (-0.4f) + Vector3.up * 0.0f
                : new Vector3(-0.4f, 1.4f, 1.5f);

            var panel = SpatialPanel.Build(sceneRoot, "Document", pos, new Vector2(900, 1000));
            var view = panel.gameObject.AddComponent<KnowledgeDocumentSpatialView>();
            view._panel = panel;
            view.BuildBody(panel.Body);
            view.SetVisible(false);
            return view;
        }

        public void Mount(RectTransform body) { /* spatial — body comes from SpatialPanel.Body */ }
        public void SetVisible(bool visible) => _panel?.SetVisible(visible);
        public void Recall(Camera cam) => _panel?.Recall(cam);
        public void Refresh() { /* content state is owned by Open() */ }

        void BuildBody(RectTransform body)
        {
            // ScrollRect filling the body.
            var scrollGo = new GameObject("Scroll",
                typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(body, false);
            var scrollRt = (RectTransform)scrollGo.transform;
            scrollRt.anchorMin = new Vector2(0, 0);
            scrollRt.anchorMax = new Vector2(1, 1);
            scrollRt.offsetMin = new Vector2(0, 40);
            scrollRt.offsetMax = Vector2.zero;
            var bg = scrollGo.GetComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.04f, 0.06f, 0.10f, 1f);

            var vpGo = new GameObject("Viewport",
                typeof(RectTransform), typeof(Image), typeof(Mask));
            vpGo.transform.SetParent(scrollGo.transform, false);
            var vRt = (RectTransform)vpGo.transform;
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = new Vector2(12, 12);
            vRt.offsetMax = new Vector2(-12, -12);
            vpGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            vpGo.GetComponent<Mask>().showMaskGraphic = false;

            var contentGo = new GameObject("Content",
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            var cRt = (RectTransform)contentGo.transform;
            cRt.anchorMin = new Vector2(0, 1);
            cRt.anchorMax = new Vector2(1, 1);
            cRt.pivot = new Vector2(0.5f, 1);
            cRt.sizeDelta = Vector2.zero;
            cRt.anchoredPosition = Vector2.zero;
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 12;
            vlg.padding = new RectOffset(8, 8, 8, 8);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fit = contentGo.GetComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scrollContent = cRt;
            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.viewport = vRt;
            scroll.content = cRt;

            // Footer status (file size / status / errors).
            var statusGo = new GameObject("Status", typeof(RectTransform));
            statusGo.transform.SetParent(body, false);
            var sRt = (RectTransform)statusGo.transform;
            sRt.anchorMin = new Vector2(0, 0);
            sRt.anchorMax = new Vector2(1, 0);
            sRt.pivot = new Vector2(0.5f, 0);
            sRt.sizeDelta = new Vector2(0, 32);
            sRt.anchoredPosition = new Vector2(0, 4);
            _statusText = statusGo.AddComponent<TextMeshProUGUI>();
            _statusText.fontSize = 13;
            _statusText.color = new Color(1, 1, 1, 0.55f);
            _statusText.alignment = TextAlignmentOptions.MidlineLeft;
            _statusText.text = "";
            _statusText.raycastTarget = false;
            _statusText.margin = new Vector4(8, 0, 8, 0);
        }

        // ----------------- Public entry -----------------

        /// <summary>
        /// Load and render the given document. Called by KnowledgeView when
        /// the user taps a document row. Re-entrant — calling Open(newId)
        /// while a load is in flight cancels the previous and starts fresh.
        /// </summary>
        public async void Open(int documentId)
        {
            _currentDocId = documentId;
            _boot ??= FlowDotBootstrap.Instance;
            if (_boot?.Knowledge == null)
            {
                ShowError("Bootstrap not ready.");
                return;
            }

            _loadCts?.Cancel();
            _loadCts = new CancellationTokenSource();

            // Show a stale-but-immediate render if we have one cached.
            var cached = _boot.Knowledge.GetCachedContent(documentId);
            if (cached != null) RenderContent(cached);
            else ShowLoading(documentId);

            try
            {
                var content = await _boot.Knowledge.LoadContentAsync(documentId, _loadCts.Token);
                if (_currentDocId != documentId) return; // user switched while loading
                if (content == null) ShowError("Document not found.");
                else RenderContent(content);
            }
            catch (System.OperationCanceledException) { /* superseded */ }
            catch (System.Exception ex)
            {
                if (_currentDocId == documentId) ShowError(ex.Message);
                TelemetryLogger.Error("KnowledgeDocSpatial", ex);
            }
        }

        // ----------------- Rendering -----------------

        void RenderContent(DocumentContent content)
        {
            if (_panel != null && _panel.TitleLabel != null)
            {
                string title = !string.IsNullOrEmpty(content.Title) ? content.Title :
                    (!string.IsNullOrEmpty(content.OriginalFilename) ? content.OriginalFilename : "Document");
                _panel.TitleLabel.text = title;
            }

            if (string.IsNullOrEmpty(content.Content))
            {
                // No text body — could be a binary type (PDF, DOCX) the
                // server hasn't extracted text for, or a processing failure.
                ClearContent();
                var msg = !string.IsNullOrEmpty(content.ProcessingError)
                    ? $"This document failed to process:\n\n{content.ProcessingError}"
                    : (content.Status == "ready"
                        ? "No text content extracted for this file. Open it on the web for download."
                        : $"Document is {content.Status}; try again in a moment.");
                MarkdownRenderer.Render("text/plain", null, msg, _scrollContent);
            }
            else
            {
                MarkdownRenderer.Render(content.MimeType, content.OriginalFilename, content.Content, _scrollContent);
            }

            UpdateFooter(content);
        }

        void ShowLoading(int documentId)
        {
            if (_panel != null && _panel.TitleLabel != null) _panel.TitleLabel.text = "Loading…";
            ClearContent();
            MarkdownRenderer.Render("text/plain", null, $"Loading document #{documentId}…", _scrollContent);
            if (_statusText != null) _statusText.text = "";
        }

        void ShowError(string message)
        {
            if (_panel != null && _panel.TitleLabel != null) _panel.TitleLabel.text = "Document";
            ClearContent();
            MarkdownRenderer.Render("text/plain", null, $"Failed to load: {message}", _scrollContent);
            if (_statusText != null) _statusText.text = "";
        }

        void ClearContent()
        {
            if (_scrollContent == null) return;
            for (int i = _scrollContent.childCount - 1; i >= 0; i--)
            {
                Destroy(_scrollContent.GetChild(i).gameObject);
            }
        }

        void UpdateFooter(DocumentContent c)
        {
            if (_statusText == null) return;
            string size = FormatBytes(c.FileSizeBytes);
            string status = c.Status ?? "";
            _statusText.text = $"{c.OriginalFilename}  ·  {size}  ·  {status}";
        }

        static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "0 B";
            string[] units = { "B", "KB", "MB", "GB" };
            int idx = 0;
            double v = bytes;
            while (v >= 1024 && idx < units.Length - 1) { v /= 1024; idx++; }
            return $"{v:0.##} {units[idx]}";
        }
    }
}
