namespace SavePoint.Entities.Psn
{
    /// <summary>A played PlayStation title (e.g. CUSA12345_00) belonging to a library row.</summary>
    public class PsnLibraryTitle : Common.BaseEntity
    {
        public Guid PsnLibraryGameId { get; set; }
        public PsnLibraryGame PsnLibraryGame { get; set; } = null!;

        public string UserId { get; set; } = string.Empty;

        public string TitleId { get; set; } = string.Empty;

        public int? PlaytimeMinutes { get; set; }

        public DateTime? LastPlayedAt { get; set; }
    }
}
