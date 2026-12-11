namespace SavePoint.Entities.Admin
{
    /// <summary>
    /// One action taken in the admin area: who did what to which account, and when.
    /// Names are copied at the time of the action, so the entry still reads correctly
    /// after an account is renamed or deleted.
    /// </summary>
    public class AdminAuditEntry
    {
        public long Id { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public string ActorUserId { get; set; } = string.Empty;
        public string ActorUserName { get; set; } = string.Empty;

        /// <summary>One of the <see cref="AdminAuditActions"/> values.</summary>
        public string Action { get; set; } = string.Empty;

        public string? TargetUserId { get; set; }
        public string? TargetUserName { get; set; }

        public string? Details { get; set; }
    }

    public static class AdminAuditActions
    {
        public const string GrantAdmin = "GrantAdmin";
        public const string RevokeAdmin = "RevokeAdmin";
        public const string Suspend = "Suspend";
        public const string Restore = "Restore";
        public const string Delete = "Delete";
        public const string DeleteList = "DeleteList";
        public const string DismissListReports = "DismissListReports";
        public const string ClearListFlag = "ClearListFlag";
    }
}
