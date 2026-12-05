namespace SavePoint.Common.Dtos.Steam
{
    /// <summary>The signed-in user's Steam link, for the profile page.</summary>
    public class SteamStatusDto
    {
        public bool Linked { get; set; }
        public string? SteamId { get; set; }
        public string? ProfileUrl { get; set; }
        public DateTime? LastImportAt { get; set; }
        public Guid? LibraryListId { get; set; }

        /// <summary>False when the server has no Steam Web API key: linking works, importing doesn't.</summary>
        public bool ImportAvailable { get; set; }
    }

    public class SteamImportResultDto
    {
        /// <summary>Games on the Steam account.</summary>
        public int Owned { get; set; }

        /// <summary>Owned games that SavePoint has in its catalogue.</summary>
        public int Matched { get; set; }

        /// <summary>Games newly added to the Steam library list by this import.</summary>
        public int Added { get; set; }

        /// <summary>Owned games not in the catalogue yet, being looked up on IGDB in the background.</summary>
        public int LookingUp { get; set; }

        public Guid ListId { get; set; }
    }
}
