using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// In-memory cache + selection state for Knowledge Base browsing. Mirrors
    /// <see cref="CharacterService"/>'s shape — same loadAll / select pattern,
    /// plus per-category document caches and a content cache for the spatial
    /// document viewer.
    ///
    /// Selected category id is persisted under the SecureStorage key
    /// "@flowdot_kb_selected_category" so the wrist view restores its last
    /// drilled-in category on cold start.
    ///
    /// Lazy-loaded — no HTTP fires until the wrist KnowledgeView calls
    /// LoadCategoriesAsync (mirrors how the agent character service waits
    /// for the user to open Characters before its first list call).
    /// </summary>
    public class KnowledgeService
    {
        public const string StoreSelectedCategoryId = "@flowdot_kb_selected_category";

        public event Action<IReadOnlyList<DocumentCategory>> CategoriesChanged;
        public event Action<int /*categoryId*/, PaginatedDocuments> DocumentsChanged;
        public event Action<DocumentContent> ContentChanged;

        readonly KnowledgeApi _api;
        readonly List<DocumentCategory> _categories = new List<DocumentCategory>();
        // category id → most recent paginated documents result. Re-querying
        // a different page replaces the entry; the wrist view re-renders
        // from this on every DocumentsChanged.
        readonly Dictionary<int, PaginatedDocuments> _docsByCategory =
            new Dictionary<int, PaginatedDocuments>();
        // document id → most recent content fetch.
        readonly Dictionary<int, DocumentContent> _contentByDocId =
            new Dictionary<int, DocumentContent>();
        int? _selectedCategoryId;
        bool _categoriesLoaded;

        public KnowledgeService(KnowledgeApi api)
        {
            _api = api;
            string stored = SecureStorage.Get(StoreSelectedCategoryId);
            if (!string.IsNullOrEmpty(stored)
                && int.TryParse(stored, out var id))
            {
                _selectedCategoryId = id;
            }
        }

        public IReadOnlyList<DocumentCategory> Categories => _categories;
        public bool CategoriesLoaded => _categoriesLoaded;
        public int? SelectedCategoryId => _selectedCategoryId;

        public DocumentCategory SelectedCategory
        {
            get
            {
                if (!_selectedCategoryId.HasValue) return null;
                int id = _selectedCategoryId.Value;
                foreach (var c in _categories) if (c.Id == id) return c;
                return null;
            }
        }

        /// <summary>
        /// Returns the cached page of documents for the given category, or
        /// null if none has been loaded yet. The wrist view paints from
        /// this synchronously so it can show stale-but-immediate results
        /// while a fresh load is in flight.
        /// </summary>
        public PaginatedDocuments GetDocuments(int categoryId)
        {
            return _docsByCategory.TryGetValue(categoryId, out var p) ? p : null;
        }

        public DocumentContent GetCachedContent(int documentId)
        {
            return _contentByDocId.TryGetValue(documentId, out var c) ? c : null;
        }

        // ----------------- HTTP -----------------

        public async Task LoadCategoriesAsync(CancellationToken ct = default)
        {
            try
            {
                var list = await _api.ListCategoriesAsync(ct);
                _categories.Clear();
                _categories.AddRange(list);
                _categoriesLoaded = true;
                TelemetryLogger.Info("Knowledge", $"Loaded {list.Count} categor{(list.Count == 1 ? "y" : "ies")}");
                CategoriesChanged?.Invoke(_categories);

                // If the persisted selection no longer exists, clear it.
                if (_selectedCategoryId.HasValue && SelectedCategory == null)
                {
                    TelemetryLogger.Warn("Knowledge",
                        $"Persisted category {_selectedCategoryId} no longer exists; clearing");
                    SetSelectedCategory(null);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                TelemetryLogger.Error("Knowledge", ex);
                throw;
            }
        }

        public async Task<PaginatedDocuments> LoadDocumentsAsync(
            int categoryId, int page = 1, int perPage = 20, CancellationToken ct = default)
        {
            try
            {
                var result = await _api.ListDocumentsAsync(categoryId, page, perPage, ct);

                // Page 1 replaces the cache entry; subsequent pages append.
                if (page == 1 || !_docsByCategory.TryGetValue(categoryId, out var existing))
                {
                    _docsByCategory[categoryId] = result;
                }
                else
                {
                    existing.CurrentPage = result.CurrentPage;
                    existing.LastPage = result.LastPage;
                    existing.PerPage = result.PerPage;
                    existing.Total = result.Total;
                    existing.Data.AddRange(result.Data);
                    result = existing;
                }

                TelemetryLogger.Info("Knowledge",
                    $"Loaded category {categoryId} page {result.CurrentPage}/{result.LastPage} ({result.Data.Count} cached / {result.Total} total)");
                DocumentsChanged?.Invoke(categoryId, result);
                return result;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                TelemetryLogger.Error("Knowledge", ex);
                throw;
            }
        }

        public async Task<DocumentContent> LoadContentAsync(int documentId, CancellationToken ct = default)
        {
            try
            {
                var content = await _api.GetContentAsync(documentId, ct);
                if (content != null) _contentByDocId[documentId] = content;
                else _contentByDocId.Remove(documentId);
                ContentChanged?.Invoke(content);
                TelemetryLogger.Info("Knowledge",
                    $"Loaded content doc={documentId} mime={content?.MimeType ?? "(missing)"} bytes={content?.Content?.Length ?? 0}");
                return content;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                TelemetryLogger.Error("Knowledge", ex);
                throw;
            }
        }

        // ----------------- Selection -----------------

        public void SetSelectedCategory(int? id)
        {
            if (_selectedCategoryId == id) return;
            _selectedCategoryId = id;
            if (id.HasValue)
            {
                SecureStorage.Set(StoreSelectedCategoryId, id.Value.ToString());
            }
            else
            {
                SecureStorage.Delete(StoreSelectedCategoryId);
            }
            TelemetryLogger.Info("Knowledge", $"Selected category {id?.ToString() ?? "(none)"}");
        }
    }
}
