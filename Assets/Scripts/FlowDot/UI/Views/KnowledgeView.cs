using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.Services;
using FlowDot.VR.UI.Widgets;

namespace FlowDot.VR.UI.Views
{
    /// <summary>
    /// Body-resident wrist view for the Knowledge Base browser. Two modes:
    ///
    ///   Categories          — top-level scroll of categories.
    ///   DocumentsInCategory — drilled into a category, scroll of docs.
    ///
    /// Tapping a document calls the panel controller to show the spatial
    /// <see cref="KnowledgeDocumentSpatialView"/> (key "knowledge-doc") with
    /// the selected id. The spatial viewer is reused across opens — pinning
    /// the spatial panel keeps it visible across category navigation.
    ///
    /// Layout mirrors <see cref="CharactersView"/>: header with a couple of
    /// pills + status, scroll list filling the rest of the wrist body.
    /// </summary>
    public class KnowledgeView : MonoBehaviour, IFlowDotView
    {
        public string Key => "knowledge";
        public string Title => "Knowledge";
        public bool IsVisible => gameObject.activeSelf;
        public bool IsPinned => false;

        enum Mode { Categories, DocumentsInCategory }

        FlowDotBootstrap _boot;
        Mode _mode = Mode.Categories;
        int _currentCategoryId;
        string _currentCategoryName;
        int _currentPage = 1;

        RectTransform _content;
        ScrollRect _scroll;
        TextMeshProUGUI _statusText;
        PillButton _refreshPill;
        PillButton _backPill;
        TextMeshProUGUI _emptyHint;
        CancellationTokenSource _loadCts;
        bool _serviceSubscribed;
        readonly List<GameObject> _rows = new List<GameObject>();

        public static KnowledgeView Build(Transform parent)
        {
            var go = new GameObject("KnowledgeView", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go.AddComponent<KnowledgeView>();
        }

        public void Mount(RectTransform body) => BuildLayout((RectTransform)transform);
        public void SetVisible(bool visible) => gameObject.SetActive(visible);
        public void Recall(Camera headCamera) { /* body-resident */ }
        public void Refresh()
        {
            UpdateStatus();
            RebuildRows();
        }

        void BuildLayout(RectTransform root)
        {
            // Header row: status text on left, two pills on right.
            var headerGo = new GameObject("Header", typeof(RectTransform));
            headerGo.transform.SetParent(root, false);
            var hRt = (RectTransform)headerGo.transform;
            hRt.anchorMin = new Vector2(0, 1);
            hRt.anchorMax = new Vector2(1, 1);
            hRt.pivot = new Vector2(0.5f, 1);
            hRt.sizeDelta = new Vector2(0, UiTokens.PillButtonHeight + 8);
            hRt.anchoredPosition = Vector2.zero;

            const float pillW = 90f;
            const float pillGap = 6f;

            _refreshPill = PillButton.Build(headerGo.transform, "Refresh", chevron: false);
            var rRt = (RectTransform)_refreshPill.transform;
            rRt.anchorMin = new Vector2(1, 0.5f);
            rRt.anchorMax = new Vector2(1, 0.5f);
            rRt.pivot = new Vector2(1, 0.5f);
            rRt.anchoredPosition = new Vector2(-4, 0);
            rRt.sizeDelta = new Vector2(pillW, UiTokens.PillButtonHeight);
            _refreshPill.Clicked += OnRefreshClicked;

            _backPill = PillButton.Build(headerGo.transform, "Back", chevron: false);
            var bRt = (RectTransform)_backPill.transform;
            bRt.anchorMin = new Vector2(1, 0.5f);
            bRt.anchorMax = new Vector2(1, 0.5f);
            bRt.pivot = new Vector2(1, 0.5f);
            bRt.anchoredPosition = new Vector2(-(4 + pillW + pillGap), 0);
            bRt.sizeDelta = new Vector2(pillW, UiTokens.PillButtonHeight);
            _backPill.Clicked += OnBackClicked;
            _backPill.gameObject.SetActive(false); // hidden in Categories mode

            // Status text fills the left side. Reserve room for two pills.
            var statusGo = new GameObject("Status", typeof(RectTransform));
            statusGo.transform.SetParent(headerGo.transform, false);
            var sRt = (RectTransform)statusGo.transform;
            sRt.anchorMin = new Vector2(0, 0);
            sRt.anchorMax = new Vector2(1, 1);
            sRt.offsetMin = new Vector2(8, 0);
            sRt.offsetMax = new Vector2(-(4 + pillW + pillGap + pillW + pillGap), 0);
            _statusText = statusGo.AddComponent<TextMeshProUGUI>();
            _statusText.fontSize = UiTokens.StatusFontSize + 1;
            _statusText.color = UiTokens.StatusColor;
            _statusText.alignment = TextAlignmentOptions.MidlineLeft;
            _statusText.text = "Loading...";
            _statusText.raycastTarget = false;

            // Scroll list filling the rest of the body.
            var scrollGo = new GameObject("Scroll",
                typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(root, false);
            var scrollRt = (RectTransform)scrollGo.transform;
            scrollRt.anchorMin = new Vector2(0, 0);
            scrollRt.anchorMax = new Vector2(1, 1);
            scrollRt.offsetMin = new Vector2(0, 0);
            scrollRt.offsetMax = new Vector2(0, -(UiTokens.PillButtonHeight + 16));
            var scrollImg = scrollGo.GetComponent<Image>();
            scrollImg.sprite = RoundedSpriteFactory.PillSprite;
            scrollImg.type = Image.Type.Sliced;
            scrollImg.color = new Color(0.04f, 0.06f, 0.10f, 1f);

            var vpGo = new GameObject("Viewport",
                typeof(RectTransform), typeof(Image), typeof(Mask));
            vpGo.transform.SetParent(scrollGo.transform, false);
            var vRt = (RectTransform)vpGo.transform;
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = new Vector2(6, 6);
            vRt.offsetMax = new Vector2(-6, -6);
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
            vlg.spacing = 6;
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _content = cRt;
            _scroll = scrollGo.GetComponent<ScrollRect>();
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.viewport = vRt;
            _scroll.content = cRt;

            // Empty-state hint inside the viewport, behind the rows.
            var hintGo = new GameObject("EmptyHint", typeof(RectTransform));
            hintGo.transform.SetParent(vpGo.transform, false);
            var hRt2 = (RectTransform)hintGo.transform;
            hRt2.anchorMin = Vector2.zero;
            hRt2.anchorMax = Vector2.one;
            hRt2.offsetMin = new Vector2(16, 16);
            hRt2.offsetMax = new Vector2(-16, -16);
            _emptyHint = hintGo.AddComponent<TextMeshProUGUI>();
            _emptyHint.fontSize = 14;
            _emptyHint.color = new Color(1, 1, 1, 0.45f);
            _emptyHint.alignment = TextAlignmentOptions.Center;
            _emptyHint.raycastTarget = false;
            EnableWordWrap(_emptyHint);
            _emptyHint.gameObject.SetActive(false);
        }

        // ----------------- Lifecycle -----------------

        void OnEnable()
        {
            _boot ??= FlowDotBootstrap.Instance;
            EnsureSubscription();
            // First-time activation kicks off categories load. Subsequent
            // visits paint cached data; user taps Refresh to re-fetch.
            if (_boot?.Knowledge != null && !_boot.Knowledge.CategoriesLoaded)
            {
                _ = LoadCategoriesAsync();
            }
            Refresh();
        }

        void OnDisable()
        {
            if (_boot?.Knowledge != null && _serviceSubscribed)
            {
                _boot.Knowledge.CategoriesChanged -= OnCategoriesChanged;
                _boot.Knowledge.DocumentsChanged -= OnDocumentsChanged;
                _serviceSubscribed = false;
            }
            _loadCts?.Cancel();
        }

        void EnsureSubscription()
        {
            if (_serviceSubscribed) return;
            _boot ??= FlowDotBootstrap.Instance;
            if (_boot?.Knowledge == null) return;
            _boot.Knowledge.CategoriesChanged += OnCategoriesChanged;
            _boot.Knowledge.DocumentsChanged += OnDocumentsChanged;
            _serviceSubscribed = true;
        }

        void OnCategoriesChanged(IReadOnlyList<DocumentCategory> _) => Refresh();
        void OnDocumentsChanged(int categoryId, PaginatedDocuments _)
        {
            if (_mode == Mode.DocumentsInCategory && categoryId == _currentCategoryId)
            {
                Refresh();
            }
        }

        // ----------------- Header buttons -----------------

        async void OnRefreshClicked()
        {
            try
            {
                if (_mode == Mode.Categories) await LoadCategoriesAsync();
                else await LoadDocumentsAsync(_currentCategoryId, page: 1);
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("KnowledgeView", ex);
                if (_statusText != null) _statusText.text = $"Load failed: {ex.Message}";
            }
        }

        void OnBackClicked()
        {
            _mode = Mode.Categories;
            _currentCategoryId = 0;
            _currentCategoryName = null;
            _currentPage = 1;
            _boot?.Knowledge?.SetSelectedCategory(null);
            UpdateHeaderForMode();
            Refresh();
        }

        void UpdateHeaderForMode()
        {
            if (_backPill != null) _backPill.gameObject.SetActive(_mode == Mode.DocumentsInCategory);
        }

        // ----------------- Loading -----------------

        async System.Threading.Tasks.Task LoadCategoriesAsync()
        {
            _boot ??= FlowDotBootstrap.Instance;
            if (_boot?.Knowledge == null)
            {
                if (_statusText != null) _statusText.text = "Bootstrap not ready";
                return;
            }
            if (!_boot.Auth.IsAuthenticated)
            {
                if (_statusText != null) _statusText.text = "Sign in to browse Knowledge";
                return;
            }
            _loadCts?.Cancel();
            _loadCts = new CancellationTokenSource();
            if (_statusText != null) _statusText.text = "Loading…";
            try
            {
                await _boot.Knowledge.LoadCategoriesAsync(_loadCts.Token);
            }
            catch (System.OperationCanceledException) { }
        }

        async System.Threading.Tasks.Task LoadDocumentsAsync(int categoryId, int page)
        {
            _boot ??= FlowDotBootstrap.Instance;
            if (_boot?.Knowledge == null) return;
            _loadCts?.Cancel();
            _loadCts = new CancellationTokenSource();
            if (_statusText != null) _statusText.text = "Loading…";
            try
            {
                await _boot.Knowledge.LoadDocumentsAsync(categoryId, page, perPage: 20, _loadCts.Token);
                _currentPage = page;
            }
            catch (System.OperationCanceledException) { }
        }

        // ----------------- Rendering -----------------

        void RebuildRows()
        {
            if (_content == null) return;
            foreach (var r in _rows) if (r != null) Destroy(r);
            _rows.Clear();

            if (_boot?.Knowledge == null)
            {
                ShowEmptyHint("Bootstrap not ready.");
                return;
            }

            switch (_mode)
            {
                case Mode.Categories:
                    RebuildCategories();
                    break;
                case Mode.DocumentsInCategory:
                    RebuildDocuments();
                    break;
            }
        }

        void RebuildCategories()
        {
            var cats = _boot.Knowledge.Categories;
            if (cats == null || cats.Count == 0)
            {
                if (_boot.Knowledge.CategoriesLoaded)
                    ShowEmptyHint("No categories yet.\n\nCreate a category from the web or mobile app, then upload documents into it.");
                else
                    ShowEmptyHint("Loading…");
                return;
            }
            HideEmptyHint();
            foreach (var c in cats)
            {
                var row = CategoryRow.Build(_content, c, OnCategoryTapped);
                _rows.Add(row.gameObject);
            }
        }

        void RebuildDocuments()
        {
            var page = _boot.Knowledge.GetDocuments(_currentCategoryId);
            if (page == null || page.Data.Count == 0)
            {
                ShowEmptyHint("No documents in this category.");
                return;
            }
            HideEmptyHint();
            foreach (var d in page.Data)
            {
                var row = DocumentRow.Build(_content, d, OnDocumentTapped);
                _rows.Add(row.gameObject);
            }
            // "Load more" row at the bottom if more pages exist.
            if (page.HasMore)
            {
                var more = LoadMoreRow.Build(_content, () => _ = LoadMoreAsync());
                _rows.Add(more.gameObject);
            }
        }

        async System.Threading.Tasks.Task LoadMoreAsync()
        {
            try
            {
                await LoadDocumentsAsync(_currentCategoryId, _currentPage + 1);
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("KnowledgeView", ex);
            }
        }

        void UpdateStatus()
        {
            if (_statusText == null) return;
            switch (_mode)
            {
                case Mode.Categories:
                {
                    int n = _boot?.Knowledge?.Categories?.Count ?? 0;
                    _statusText.text = (_boot?.Knowledge?.CategoriesLoaded ?? false)
                        ? (n == 0 ? "No categories" : $"{n} categor{(n == 1 ? "y" : "ies")}")
                        : "Loading…";
                    break;
                }
                case Mode.DocumentsInCategory:
                {
                    var page = _boot?.Knowledge?.GetDocuments(_currentCategoryId);
                    int total = page?.Total ?? 0;
                    string label = _currentCategoryName ?? "Category";
                    _statusText.text = total == 0
                        ? label
                        : $"{label} ({total})";
                    break;
                }
            }
            UpdateHeaderForMode();
        }

        void ShowEmptyHint(string text)
        {
            if (_emptyHint == null) return;
            _emptyHint.text = text;
            _emptyHint.gameObject.SetActive(true);
        }

        void HideEmptyHint()
        {
            if (_emptyHint == null) return;
            _emptyHint.gameObject.SetActive(false);
        }

        // ----------------- Row tap handlers -----------------

        void OnCategoryTapped(DocumentCategory c)
        {
            if (c == null || _boot?.Knowledge == null) return;
            _mode = Mode.DocumentsInCategory;
            _currentCategoryId = c.Id;
            _currentCategoryName = c.Name;
            _currentPage = 1;
            _boot.Knowledge.SetSelectedCategory(c.Id);
            // Show cached page immediately if we have one, then fire a
            // fresh load to update.
            UpdateHeaderForMode();
            Refresh();
            _ = LoadDocumentsAsync(c.Id, page: 1);
        }

        void OnDocumentTapped(KnowledgeDocument d)
        {
            if (d == null) return;
            // Hand off to the spatial document viewer via the panel
            // controller. Use FindObjectsInactive.Include because the wrist
            // menu canvas may be inactive (palm-down) at tap time.
            var ctrl = FindFirstObjectByType<UI.FlowDotPanelController>(FindObjectsInactive.Include);
            if (ctrl == null)
            {
                TelemetryLogger.Warn("KnowledgeView", "FlowDotPanelController not in scene");
                return;
            }
            var view = ctrl.GetView("knowledge-doc") as KnowledgeDocumentSpatialView;
            if (view == null)
            {
                TelemetryLogger.Warn("KnowledgeView", "KnowledgeDocumentSpatialView not registered");
                return;
            }
            // ShowView pins focus + recalls. Then hand the doc id to the view.
            ctrl.ShowView("knowledge-doc");
            view.Open(d.Id);
        }

        static void EnableWordWrap(TextMeshProUGUI tmp)
        {
            var t = tmp.GetType();
            var p = t.GetProperty("textWrappingMode");
            if (p != null) { p.SetValue(tmp, System.Enum.ToObject(p.PropertyType, 1)); return; }
            var legacy = t.GetProperty("enableWordWrapping");
            if (legacy != null) legacy.SetValue(tmp, true);
        }
    }

    // ===================================================================
    // Row builders
    // ===================================================================

    /// <summary>One category row: color swatch + name + (N docs).</summary>
    public class CategoryRow : MonoBehaviour
    {
        DocumentCategory _category;
        System.Action<DocumentCategory> _onClick;

        public static CategoryRow Build(Transform parent, DocumentCategory c,
            System.Action<DocumentCategory> onClick)
        {
            var go = new GameObject($"Category_{c.Id}",
                typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(0, 56);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 56;
            le.minHeight = 56;
            le.flexibleHeight = 0;

            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = UiTokens.PillButtonFill;

            // Color swatch (left side).
            var swatchGo = new GameObject("Swatch", typeof(RectTransform), typeof(Image));
            swatchGo.transform.SetParent(go.transform, false);
            var swatchRt = (RectTransform)swatchGo.transform;
            swatchRt.anchorMin = new Vector2(0, 0.5f);
            swatchRt.anchorMax = new Vector2(0, 0.5f);
            swatchRt.pivot = new Vector2(0, 0.5f);
            swatchRt.anchoredPosition = new Vector2(10, 0);
            swatchRt.sizeDelta = new Vector2(8, 32);
            var swatchImg = swatchGo.GetComponent<Image>();
            swatchImg.sprite = RoundedSpriteFactory.PillSprite;
            swatchImg.type = Image.Type.Sliced;
            swatchImg.color = HexToColor(c.Color);
            swatchImg.raycastTarget = false;

            // Name (center).
            var nameGo = new GameObject("Name", typeof(RectTransform));
            nameGo.transform.SetParent(go.transform, false);
            var nameRt = (RectTransform)nameGo.transform;
            nameRt.anchorMin = new Vector2(0, 0);
            nameRt.anchorMax = new Vector2(1, 1);
            nameRt.offsetMin = new Vector2(28, 0);
            nameRt.offsetMax = new Vector2(-90, 0);
            var nameTmp = nameGo.AddComponent<TextMeshProUGUI>();
            nameTmp.text = string.IsNullOrEmpty(c.Name) ? "(unnamed)" : c.Name;
            nameTmp.fontSize = 16;
            nameTmp.fontStyle = FontStyles.Bold;
            nameTmp.color = Color.white;
            nameTmp.alignment = TextAlignmentOptions.MidlineLeft;
            nameTmp.raycastTarget = false;
            nameTmp.overflowMode = TextOverflowModes.Ellipsis;

            // Doc count (right).
            var countGo = new GameObject("Count", typeof(RectTransform));
            countGo.transform.SetParent(go.transform, false);
            var countRt = (RectTransform)countGo.transform;
            countRt.anchorMin = new Vector2(1, 0);
            countRt.anchorMax = new Vector2(1, 1);
            countRt.pivot = new Vector2(1, 0.5f);
            countRt.sizeDelta = new Vector2(80, 0);
            countRt.anchoredPosition = new Vector2(-12, 0);
            var countTmp = countGo.AddComponent<TextMeshProUGUI>();
            countTmp.text = c.DocumentCount == 1 ? "1 doc" : $"{c.DocumentCount} docs";
            countTmp.fontSize = 13;
            countTmp.color = new Color(1, 1, 1, 0.55f);
            countTmp.alignment = TextAlignmentOptions.MidlineRight;
            countTmp.raycastTarget = false;

            var row = go.AddComponent<CategoryRow>();
            row._category = c;
            row._onClick = onClick;
            go.GetComponent<Button>().onClick.AddListener(() => row._onClick?.Invoke(row._category));
            return row;
        }

        static Color HexToColor(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return new Color(0.30f, 0.45f, 0.78f, 1f);
            if (hex.StartsWith("#")) hex = hex.Substring(1);
            if (hex.Length == 6 && uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out var rgb))
            {
                float r = ((rgb >> 16) & 0xFF) / 255f;
                float g = ((rgb >> 8) & 0xFF) / 255f;
                float b = (rgb & 0xFF) / 255f;
                return new Color(r, g, b, 1f);
            }
            return new Color(0.30f, 0.45f, 0.78f, 1f);
        }
    }

    /// <summary>One document row: title + filename + status badge.</summary>
    public class DocumentRow : MonoBehaviour
    {
        KnowledgeDocument _doc;
        System.Action<KnowledgeDocument> _onClick;

        public static DocumentRow Build(Transform parent, KnowledgeDocument d,
            System.Action<KnowledgeDocument> onClick)
        {
            var go = new GameObject($"Document_{d.Id}",
                typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(0, 64);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 64;
            le.minHeight = 64;
            le.flexibleHeight = 0;

            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = UiTokens.PillButtonFill;

            // Title (top half).
            var titleGo = new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(go.transform, false);
            var titleRt = (RectTransform)titleGo.transform;
            titleRt.anchorMin = new Vector2(0, 0.5f);
            titleRt.anchorMax = new Vector2(1, 1);
            titleRt.offsetMin = new Vector2(12, 0);
            titleRt.offsetMax = new Vector2(-90, -4);
            var titleTmp = titleGo.AddComponent<TextMeshProUGUI>();
            titleTmp.text = string.IsNullOrEmpty(d.Title) ? d.OriginalFilename : d.Title;
            titleTmp.fontSize = 15;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.color = Color.white;
            titleTmp.alignment = TextAlignmentOptions.MidlineLeft;
            titleTmp.raycastTarget = false;
            titleTmp.overflowMode = TextOverflowModes.Ellipsis;

            // Filename + size (bottom half).
            var metaGo = new GameObject("Meta", typeof(RectTransform));
            metaGo.transform.SetParent(go.transform, false);
            var metaRt = (RectTransform)metaGo.transform;
            metaRt.anchorMin = new Vector2(0, 0);
            metaRt.anchorMax = new Vector2(1, 0.5f);
            metaRt.offsetMin = new Vector2(12, 4);
            metaRt.offsetMax = new Vector2(-90, 0);
            var metaTmp = metaGo.AddComponent<TextMeshProUGUI>();
            string size = !string.IsNullOrEmpty(d.FormattedSize) ? d.FormattedSize : FormatBytes(d.FileSizeBytes);
            metaTmp.text = $"{d.OriginalFilename}  ·  {size}";
            metaTmp.fontSize = 12;
            metaTmp.color = new Color(1, 1, 1, 0.55f);
            metaTmp.alignment = TextAlignmentOptions.MidlineLeft;
            metaTmp.raycastTarget = false;
            metaTmp.overflowMode = TextOverflowModes.Ellipsis;

            // Status badge (right).
            var badgeGo = new GameObject("Status",
                typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            badgeGo.transform.SetParent(go.transform, false);
            var badgeRt = (RectTransform)badgeGo.transform;
            badgeRt.anchorMin = new Vector2(1, 0.5f);
            badgeRt.anchorMax = new Vector2(1, 0.5f);
            badgeRt.pivot = new Vector2(1, 0.5f);
            badgeRt.sizeDelta = new Vector2(76, 22);
            badgeRt.anchoredPosition = new Vector2(-10, 0);
            var badgeImg = badgeGo.GetComponent<Image>();
            badgeImg.sprite = RoundedSpriteFactory.PillSprite;
            badgeImg.type = Image.Type.Sliced;
            badgeImg.color = StatusColor(d.Status);
            badgeImg.raycastTarget = false;
            var badgeText = new GameObject("Label", typeof(RectTransform));
            badgeText.transform.SetParent(badgeGo.transform, false);
            var btRt = (RectTransform)badgeText.transform;
            btRt.anchorMin = Vector2.zero;
            btRt.anchorMax = Vector2.one;
            btRt.offsetMin = Vector2.zero;
            btRt.offsetMax = Vector2.zero;
            var btTmp = badgeText.AddComponent<TextMeshProUGUI>();
            btTmp.text = StatusLabel(d.Status);
            btTmp.fontSize = 11;
            btTmp.fontStyle = FontStyles.Bold;
            btTmp.color = Color.white;
            btTmp.alignment = TextAlignmentOptions.Center;
            btTmp.raycastTarget = false;

            var row = go.AddComponent<DocumentRow>();
            row._doc = d;
            row._onClick = onClick;
            go.GetComponent<Button>().onClick.AddListener(() => row._onClick?.Invoke(row._doc));
            // Disable the click for non-ready documents (chunks aren't
            // available yet; content endpoint may 404).
            go.GetComponent<Button>().interactable = (d.Status == "ready");
            return row;
        }

        static string StatusLabel(string status)
        {
            switch (status)
            {
                case "ready":      return "Ready";
                case "processing": return "Working";
                case "pending":    return "Pending";
                case "failed":     return "Failed";
                default:           return string.IsNullOrEmpty(status) ? "—" : status;
            }
        }

        static Color StatusColor(string status)
        {
            switch (status)
            {
                case "ready":      return new Color(0.40f, 0.65f, 0.40f, 0.85f); // green
                case "processing": return new Color(0.85f, 0.65f, 0.20f, 0.85f); // amber
                case "pending":    return new Color(0.55f, 0.55f, 0.55f, 0.85f); // gray
                case "failed":     return UiTokens.WarningAccent;
                default:           return new Color(0.55f, 0.55f, 0.55f, 0.85f);
            }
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

    /// <summary>"Load more" row at the bottom of a paginated documents list.</summary>
    public class LoadMoreRow : MonoBehaviour
    {
        public static LoadMoreRow Build(Transform parent, System.Action onClick)
        {
            var go = new GameObject("LoadMore",
                typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 40;
            le.minHeight = 40;
            le.flexibleHeight = 0;
            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1, 1, 1, 0.06f);
            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            var lRt = (RectTransform)labelGo.transform;
            lRt.anchorMin = Vector2.zero;
            lRt.anchorMax = Vector2.one;
            lRt.offsetMin = Vector2.zero;
            lRt.offsetMax = Vector2.zero;
            var tmp = labelGo.AddComponent<TextMeshProUGUI>();
            tmp.text = "Load more…";
            tmp.fontSize = 14;
            tmp.color = new Color(1, 1, 1, 0.78f);
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            go.GetComponent<Button>().onClick.AddListener(() => onClick?.Invoke());
            return go.AddComponent<LoadMoreRow>();
        }
    }
}
