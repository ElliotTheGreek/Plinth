using System;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// Wire DTOs for /hub/knowledge/*. Mirrors mobile knowledgeApi.ts. Same
    /// JsonUtility constraints as <see cref="AgentCharacterDto"/>:
    ///   - top-level arrays unsupported; we rewrap into {"items":[...]}
    ///   - Dictionaries unsupported; metadata is omitted (we don't surface it
    ///     in v1 anyway)
    ///
    /// Read-only for v1 — upload/edit/delete are deferred per the plan.
    /// </summary>
    [Serializable]
    public class DocumentCategoryDto
    {
        public int id;
        public int? team_id;
        public string name;
        public string slug;
        public string description;
        public string color;
        public int document_count;
        public bool is_team_category;
        public TeamSummaryDto team;
    }

    [Serializable]
    public class TeamSummaryDto
    {
        public int id;
        public string name;
        public string slug;
    }

    [Serializable]
    public class CategorySummaryDto
    {
        public int id;
        public string name;
        public string color;
    }

    [Serializable]
    public class KnowledgeDocumentDto
    {
        public int id;
        public string hash;
        public string title;
        public string original_filename;
        public string mime_type;
        public long file_size_bytes;
        public string formatted_size;
        public string status; // "pending" | "processing" | "ready" | "failed"
        public string processing_error;
        public int chunk_count;
        public int token_count;
        public bool has_embeddings;
        public bool is_team_document;
        public CategorySummaryDto category;
        public string processed_at;
        public string created_at;
    }

    /// <summary>
    /// /hub/knowledge/documents/{id}/content payload. Unlike the list
    /// endpoint, this is wrapped in a single envelope (not a paginator).
    /// </summary>
    [Serializable]
    public class DocumentContentDto
    {
        public int id;
        public string hash;
        public string title;
        public string original_filename;
        public string mime_type;
        public long file_size_bytes;
        public string status;
        public string processing_error;
        public int chunk_count;
        public int token_count;
        public string content; // null for non-text mimes (PDF/DOCX); we render an error in that case
    }

    // ----------------- POCO consumers (no JsonUtility involvement) -----------------

    public class DocumentCategory
    {
        public int Id;
        public int? TeamId;
        public string Name;
        public string Description;
        public string Color;
        public int DocumentCount;
        public bool IsTeamCategory;
        public TeamSummary Team;

        public static DocumentCategory FromDto(DocumentCategoryDto d)
        {
            if (d == null) return null;
            return new DocumentCategory
            {
                Id = d.id,
                TeamId = d.team_id,
                Name = d.name,
                Description = d.description,
                Color = string.IsNullOrEmpty(d.color) ? "#3B82F6" : d.color,
                DocumentCount = d.document_count,
                IsTeamCategory = d.is_team_category,
                Team = TeamSummary.FromDto(d.team),
            };
        }
    }

    public class TeamSummary
    {
        public int Id;
        public string Name;
        public string Slug;
        public static TeamSummary FromDto(TeamSummaryDto d) =>
            d == null ? null : new TeamSummary { Id = d.id, Name = d.name, Slug = d.slug };
    }

    public class KnowledgeDocument
    {
        public int Id;
        public string Hash;
        public string Title;
        public string OriginalFilename;
        public string MimeType;
        public long FileSizeBytes;
        public string FormattedSize;
        public string Status;
        public string ProcessingError;
        public int ChunkCount;
        public bool IsTeamDocument;
        public int? CategoryId;
        public string CategoryName;
        public string CategoryColor;
        public string ProcessedAt;
        public string CreatedAt;

        public static KnowledgeDocument FromDto(KnowledgeDocumentDto d)
        {
            if (d == null) return null;
            return new KnowledgeDocument
            {
                Id = d.id,
                Hash = d.hash,
                Title = d.title,
                OriginalFilename = d.original_filename,
                MimeType = d.mime_type,
                FileSizeBytes = d.file_size_bytes,
                FormattedSize = d.formatted_size,
                Status = d.status,
                ProcessingError = d.processing_error,
                ChunkCount = d.chunk_count,
                IsTeamDocument = d.is_team_document,
                CategoryId = d.category?.id,
                CategoryName = d.category?.name,
                CategoryColor = d.category?.color,
                ProcessedAt = d.processed_at,
                CreatedAt = d.created_at,
            };
        }
    }

    public class DocumentContent
    {
        public int Id;
        public string Hash;
        public string Title;
        public string OriginalFilename;
        public string MimeType;
        public long FileSizeBytes;
        public string Status;
        public string ProcessingError;
        public int ChunkCount;
        public string Content;

        public static DocumentContent FromDto(DocumentContentDto d)
        {
            if (d == null) return null;
            return new DocumentContent
            {
                Id = d.id,
                Hash = d.hash,
                Title = d.title,
                OriginalFilename = d.original_filename,
                MimeType = d.mime_type,
                FileSizeBytes = d.file_size_bytes,
                Status = d.status,
                ProcessingError = d.processing_error,
                ChunkCount = d.chunk_count,
                Content = d.content,
            };
        }
    }

    public class PaginatedDocuments
    {
        public System.Collections.Generic.List<KnowledgeDocument> Data =
            new System.Collections.Generic.List<KnowledgeDocument>();
        public int CurrentPage = 1;
        public int LastPage = 1;
        public int PerPage = 20;
        public int Total = 0;
        public bool HasMore => CurrentPage < LastPage;
    }

    // ----------------- Wire envelopes -----------------

    [Serializable]
    public class CategoryListData
    {
        public DocumentCategoryDto[] items;
    }

    [Serializable]
    public class CategoryListResponse
    {
        public bool success;
        public CategoryListData data;
        public string error;
    }

    /// <summary>
    /// Laravel paginator nested twice: {success, data: {data: [...], current_page, …}}.
    /// JsonUtility cannot ingest a top-level array under data.data, so we
    /// rewrap the inner array into {"items":[...]} before deserializing.
    /// Mirror of mobile knowledgeApi.ts:215-251.
    /// </summary>
    [Serializable]
    public class PaginatedDocumentsInner
    {
        public KnowledgeDocumentDto[] items; // rewrapped from `data: [...]`
        public int current_page;
        public int last_page;
        public int per_page;
        public int total;
    }

    [Serializable]
    public class PaginatedDocumentsResponse
    {
        public bool success;
        public PaginatedDocumentsInner data;
        public string error;
    }

    [Serializable]
    public class DocumentContentResponse
    {
        public bool success;
        public DocumentContentDto data;
        public string error;
    }
}
