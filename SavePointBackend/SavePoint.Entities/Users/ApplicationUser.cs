using Microsoft.AspNetCore.Identity;
using SavePoint.Entities.Lists;
using SavePoint.Entities.Reviews;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SavePoint.Entities.Users
{
	public class ApplicationUser : IdentityUser
	{
		public string DisplayName { get; set; } = string.Empty;
		public string Bio { get; set; } = string.Empty;

		/// <summary>When the account was created (UTC). Unconfirmed accounts are removed 48 hours after this.</summary>
		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

		/// <summary>Linked Steam account (SteamID64), set through "Sign in through Steam". One SavePoint account per Steam account.</summary>
		public string? SteamId { get; set; }

		/// <summary>When the Steam library was last imported (UTC).</summary>
		public DateTime? SteamLastImportAt { get; set; }

		/// <summary>Linked PlayStation account id (numeric string). Not unique: the same console account may be linked by several users.</summary>
		public string? PsnAccountId { get; set; }

		/// <summary>PlayStation online id (display name).</summary>
		public string? PsnOnlineId { get; set; }

		public string? PsnAvatarUrl { get; set; }

		/// <summary>When the PlayStation library was last imported (UTC).</summary>
		public DateTime? PsnLastImportAt { get; set; }

		public bool PsnTrophiesVisible { get; set; }

		/// <summary>Opt-in: show adult games (Game.IsAdult) in listings, search and other users' lists. Off by default.</summary>
		public bool ShowAdultGames { get; set; }

		public bool PsnHistoryVisible { get; set; }

		/// <summary>Serialised PsnTrophySummary (level, tier, totals).</summary>
		public string? PsnTrophySummaryJson { get; set; }

		// Navigation properties
		public ICollection<Review> Reviews { get; set; } = new List<Review>();
		public ICollection<UserList> UserLists { get; set; } = new List<UserList>();
		public ICollection<UserListVote> UserListVotes { get; set; } = new List<UserListVote>();
	}
}
