namespace SavePoint.Common.Dtos.Admin
{
    /// <summary>
    /// One row of the admin users table.
    /// </summary>
    public class AdminUserDto
    {
        public string Id { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public bool IsAdmin { get; set; }
        public bool IsSuspended { get; set; }
        public bool EmailConfirmed { get; set; }
        public int ReviewCount { get; set; }
        /// <summary>Lists the user made themselves (the built-in Want to play / Finished lists are not counted).</summary>
        public int ListCount { get; set; }
    }

    public class AdminUserPageDto
    {
        public List<AdminUserDto> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int PageNumber { get; set; }
        public int PageSize { get; set; }
        public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
    }

    /// <summary>
    /// Filters for the admin users table.
    /// </summary>
    public class AdminUserQuery
    {
        public string? Search { get; set; }
        /// <summary>all, admins or suspended.</summary>
        public string? Filter { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class AdminImportRunDto
    {
        public string JobType { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public int RecordsAdded { get; set; }
        public int RecordsUpdated { get; set; }
        public int RecordsFailed { get; set; }
        public string? ErrorMessage { get; set; }
    }

    /// <summary>
    /// Numbers shown on the admin dashboard.
    /// </summary>
    public class AdminOverviewDto
    {
        public int UserCount { get; set; }
        public int AdminCount { get; set; }
        public int SuspendedCount { get; set; }
        public int GameCount { get; set; }
        public int ReviewCount { get; set; }
        public int ListCount { get; set; }
        /// <summary>Lists with at least one open report.</summary>
        public int OpenReportCount { get; set; }
        public List<AdminImportRunDto> RecentImports { get; set; } = new();
    }

    public class SetAdminDto
    {
        public bool IsAdmin { get; set; }
    }

    /// <summary>One line of the admin audit log.</summary>
    public class AdminAuditEntryDto
    {
        public long Id { get; set; }
        public DateTime CreatedAt { get; set; }
        public string ActorUserName { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string? TargetUserName { get; set; }
        public string? Details { get; set; }
    }

    public class AdminAuditPageDto
    {
        public List<AdminAuditEntryDto> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int PageNumber { get; set; }
        public int PageSize { get; set; }
        public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
    }

    /// <summary>A list as the moderation page shows it. Built-in lists are included and marked.</summary>
    public class AdminListDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string OwnerId { get; set; } = string.Empty;
        public string OwnerUserName { get; set; } = string.Empty;
        public bool IsPublic { get; set; }
        public bool IsDefault { get; set; }
        public int GameCount { get; set; }
        public int OpenReportCount { get; set; }
        public Dictionary<string, int> OpenReportsByReason { get; set; } = new();
        public DateTime? LatestReportAt { get; set; }
        /// <summary>Why the content check flagged this list (e.g. "blocked word", "hate"), or null.</summary>
        public string? ModerationFlag { get; set; }
    }

    public class AdminListPageDto
    {
        public List<AdminListDto> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int PageNumber { get; set; }
        public int PageSize { get; set; }
        public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
    }

    public class AdminListQuery
    {
        public string? Search { get; set; }
        /// <summary>all, public or private.</summary>
        public string Visibility { get; set; } = "all";
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class AdminListReportDto
    {
        public Guid Id { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? Note { get; set; }
        public string ReporterUserName { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
