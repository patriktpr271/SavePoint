using SavePoint.BusinessLogic.Mappings;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Lists;
using SavePoint.Common.Exceptions;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Common;
using SavePoint.Entities.Lists;

namespace SavePoint.BusinessLogic.Services
{
	public class UserListService : IUserListService
	{
		private readonly IUserListRepository _userListRepository;
		private readonly IGameRepository _gameRepository;
		private readonly IListReportRepository _listReportRepository;
		private readonly IContentModerationService _moderation;

		// Per-user quotas: keep one account from filling the database.
		public const int MaxListsPerUser = 100;
		public const int MaxGamesPerList = 2000;

		public const string NameNotAllowedCode = "LIST_NAME_NOT_ALLOWED";
		public const string DescriptionNotAllowedCode = "LIST_DESCRIPTION_NOT_ALLOWED";

		public UserListService(IUserListRepository userListRepository, IGameRepository gameRepository, IListReportRepository listReportRepository,
			IContentModerationService moderation)
		{
			_userListRepository = userListRepository;
			_gameRepository = gameRepository;
			_listReportRepository = listReportRepository;
			_moderation = moderation;
		}

		/// <summary>
		/// Rejects a name or description with offensive content (400 with a message the form shows).
		/// Returns when the text was fully checked, or null if the moderation API was down and only the word list ran.
		/// </summary>
		private async Task<DateTime?> ModerateAsync(string? name, string? description)
		{
			var fullyChecked = true;
			if (name != null)
			{
				var result = await _moderation.CheckAsync(name);
				if (!result.Allowed)
					throw new BusinessException("The list name contains language that isn't allowed here. Please rephrase it.", NameNotAllowedCode, System.Net.HttpStatusCode.BadRequest);
				fullyChecked &= result.FullyChecked;
			}

			var descriptionResult = await _moderation.CheckAsync(description);
			if (!descriptionResult.Allowed)
				throw new BusinessException("The description contains language that isn't allowed here. Please rephrase it.", DescriptionNotAllowedCode, System.Net.HttpStatusCode.BadRequest);
			fullyChecked &= descriptionResult.FullyChecked;

			return fullyChecked ? DateTime.UtcNow : null;
		}

		public async Task<UserListDto> GetListByIdAsync(Guid id, string? currentUserId = null)
		{
			var userList = await _userListRepository.GetByIdWithDetailsAsync(id);
			if (userList == null)
				throw new NotFoundException("List", id);

			// Check privacy settings
			if (!userList.IsPublic && userList.UserId != currentUserId)
				throw new ForbiddenException("access", "private list");

			var dto = userList.ToDto();
			
			// Set current user's vote if applicable
			if (!string.IsNullOrEmpty(currentUserId))
			{
				var userVote = userList.Votes.FirstOrDefault(v => v.UserId == currentUserId);
				dto.CurrentUserVote = userVote?.IsUpvote;
				dto.CurrentUserHasReported = await _listReportRepository.ExistsAsync(id, currentUserId);
			}

			return dto;
		}

		public async Task<UserListDto> GetListWithGamesAsync(Guid id, string? currentUserId = null, bool viewerShowsAdult = false)
		{
			var userList = await _userListRepository.GetByIdWithGamesAsync(id);
			if (userList == null)
				throw new NotFoundException("List", id);

			// Check privacy settings
			if (!userList.IsPublic && userList.UserId != currentUserId)
				throw new ForbiddenException("access", "private list");

			var dto = userList.ToDto();

			// Adult games: owners see their whole list, other viewers only if they opted in.
			if (userList.UserId != currentUserId && !viewerShowsAdult && dto.Games != null)
			{
				dto.HiddenAdultCount = dto.Games.Count(g => g.IsAdult);
				dto.Games = dto.Games.Where(g => !g.IsAdult).ToList();
			}
			
			// Set current user's vote if applicable
			if (!string.IsNullOrEmpty(currentUserId))
			{
				var userVote = userList.Votes.FirstOrDefault(v => v.UserId == currentUserId);
				dto.CurrentUserVote = userVote?.IsUpvote;
				dto.CurrentUserHasReported = await _listReportRepository.ExistsAsync(id, currentUserId);
			}

			return dto;
		}

		public async Task<List<UserListDto>> GetUserListsAsync(string userId, string? currentUserId = null)
		{
			var userLists = await _userListRepository.GetUserListsAsync(userId);
			
			// Filter private lists if not the owner
			if (currentUserId != userId)
			{
				userLists = userLists.Where(ul => ul.IsPublic).ToList();
			}

			var dtos = userLists.ToDtos();

			// Set current user's votes if applicable
			if (!string.IsNullOrEmpty(currentUserId))
			{
				foreach (var dto in dtos)
				{
					var userList = userLists.First(ul => ul.Id == dto.Id);
					var userVote = userList.Votes.FirstOrDefault(v => v.UserId == currentUserId);
					dto.CurrentUserVote = userVote?.IsUpvote;
				}
			}

			return dtos;
		}

		public async Task<PagedResult<UserListDto>> GetPublicListsAsync(int pageNumber = 1, int pageSize = 20, string? search = null, string? sortBy = null, string? currentUserId = null)
		{
			var result = await _userListRepository.GetPublicListsAsync(pageNumber, pageSize, search, sortBy);
			var dtos = result.Items.ToDtos();

			// Set current user's votes if applicable
			if (!string.IsNullOrEmpty(currentUserId))
			{
				foreach (var dto in dtos)
				{
					var userList = result.Items.First(ul => ul.Id == dto.Id);
					var userVote = userList.Votes.FirstOrDefault(v => v.UserId == currentUserId);
					dto.CurrentUserVote = userVote?.IsUpvote;
				}
			}

			return new PagedResult<UserListDto>
			{
				Items = dtos,
				TotalCount = result.TotalCount,
				PageNumber = result.PageNumber,
				PageSize = result.PageSize
			};
		}

		public async Task ReportListAsync(Guid listId, ReportListDto dto, string reporterUserId)
		{
			var userList = await _userListRepository.GetByIdAsync(listId);
			if (userList == null)
				throw new NotFoundException("List", listId);

			if (!userList.IsPublic)
				throw new ForbiddenException("report", "private list");

			if (userList.UserId == reporterUserId)
				throw new ForbiddenException("You can't report your own list.");

			if (!ListReportReasons.All.Contains(dto.Reason ?? string.Empty))
				throw new BusinessException("Pick a reason: Offensive, Spam or Other.", "INVALID_REPORT_REASON", System.Net.HttpStatusCode.BadRequest);

			if (await _listReportRepository.ExistsAsync(listId, reporterUserId))
				throw new ConflictException("You've already reported this list.");

			var note = dto.Note?.Trim();
			await _listReportRepository.AddAsync(new ListReport
			{
				Id = Guid.NewGuid(),
				UserListId = listId,
				ReporterUserId = reporterUserId,
				Reason = dto.Reason!,
				Note = string.IsNullOrEmpty(note) ? null : note,
			});
		}

		public async Task<UserListDto> CreateListAsync(CreateUserListDto dto, string userId)
		{
			if (await _userListRepository.CountUserListsAsync(userId) >= MaxListsPerUser)
				throw new BusinessException($"You can have at most {MaxListsPerUser} lists.", "LIST_LIMIT", System.Net.HttpStatusCode.BadRequest);

			var checkedAt = await ModerateAsync(dto.Name, dto.Description);

			var userList = dto.ToEntity();
			userList.ModerationFlag = null;
			userList.ModerationCheckedAt = checkedAt;
			userList.Id = Guid.NewGuid();
			userList.UserId = userId;
			userList.IsDefault = false;
			userList.DefaultListType = null;

			var createdList = await _userListRepository.CreateAsync(userList);
			return createdList.ToDto();
		}

		public async Task<UserListDto> UpdateListAsync(Guid id, UpdateUserListDto dto, string userId)
		{
			var userList = await _userListRepository.GetByIdAsync(id);
			if (userList == null)
				throw new NotFoundException("List", id);
			
			if (userList.UserId != userId)
				throw new ForbiddenException("update", "list");

			// Check the text only when it changes, so toggling visibility never trips on an old list.
			// A built-in list's name is fixed, so only its description is checked.
			var description = dto.Description ?? string.Empty;
			var textChanged = description != userList.Description || (!userList.IsDefault && dto.Name != userList.Name);
			if (textChanged)
			{
				userList.ModerationCheckedAt = await ModerateAsync(userList.IsDefault ? null : dto.Name, description);
				userList.ModerationFlag = null;
			}

			// Don't allow updating default lists' core properties
			if (!userList.IsDefault)
			{
				userList.Name = dto.Name;
				userList.Description = description;
				userList.IsPublic = dto.IsPublic;
			}
			else
			{
				// Only allow updating description and privacy for default lists
				userList.Description = description;
				userList.IsPublic = dto.IsPublic;
			}

			var updatedList = await _userListRepository.UpdateAsync(userList);
			return updatedList.ToDto();
		}

		public async Task DeleteListAsync(Guid id, string userId)
		{
			var userList = await _userListRepository.GetByIdAsync(id);
			if (userList == null)
				throw new NotFoundException("List", id);
			
			if (userList.UserId != userId)
				throw new ForbiddenException("delete", "list");

			// Don't allow deleting default lists
			if (userList.IsDefault)
				throw new BusinessException("Cannot delete default lists", "DELETE_DEFAULT_LIST", System.Net.HttpStatusCode.BadRequest);

			await _userListRepository.DeleteAsync(id);
		}

		public async Task AddGameToListAsync(Guid listId, Guid gameId, string userId)
		{
			var userList = await _userListRepository.GetByIdAsync(listId);
			if (userList == null)
				throw new NotFoundException("List", listId);
			
			if (userList.UserId != userId)
				throw new ForbiddenException("add games to", "list");

			// Check if game exists
			var game = await _gameRepository.GetByIdWithDetailsAsync(gameId);
			if (game == null)
				throw new NotFoundException("Game", gameId);

			// Check if game is already in the list
			if (await _userListRepository.IsGameInListAsync(listId, gameId))
				throw new ConflictException("Game is already in this list");

			await EnsureRoomInListAsync(listId);
			await _userListRepository.AddGameToListAsync(listId, gameId);
		}

		public async Task RemoveGameFromListAsync(Guid listId, Guid gameId, string userId)
		{
			var userList = await _userListRepository.GetByIdAsync(listId);
			if (userList == null)
				throw new NotFoundException("List", listId);
			
			if (userList.UserId != userId)
				throw new ForbiddenException("remove games from", "list");

			await _userListRepository.RemoveGameFromListAsync(listId, gameId);
		}

		public async Task<bool> IsGameInListAsync(Guid listId, Guid gameId, string? currentUserId = null)
		{
			// Private lists: only the owner may see what's in them.
			var userList = await _userListRepository.GetByIdAsync(listId);
			if (userList == null)
				throw new NotFoundException("List", listId);

			if (!userList.IsPublic && userList.UserId != currentUserId)
				throw new ForbiddenException("access", "private list");

			return await _userListRepository.IsGameInListAsync(listId, gameId);
		}

		private async Task EnsureRoomInListAsync(Guid listId)
		{
			if (await _userListRepository.CountListItemsAsync(listId) >= MaxGamesPerList)
				throw new BusinessException($"A list can hold at most {MaxGamesPerList} games.", "LIST_FULL", System.Net.HttpStatusCode.BadRequest);
		}

		public async Task VoteOnListAsync(Guid listId, bool isUpvote, string userId)
		{
			var userList = await _userListRepository.GetByIdAsync(listId);
			if (userList == null)
				throw new NotFoundException("List", listId);
			
			if (!userList.IsPublic)
				throw new BusinessException("Cannot vote on private lists", "PRIVATE_LIST_VOTING", System.Net.HttpStatusCode.BadRequest);

			// Users can't vote on their own lists
			if (userList.UserId == userId)
				throw new BusinessException("Cannot vote on your own lists", "SELF_VOTING", System.Net.HttpStatusCode.BadRequest);

			await _userListRepository.AddOrUpdateVoteAsync(listId, userId, isUpvote);
		}

		public async Task<bool> RemoveVoteAsync(Guid listId, string userId)
		{
			var userList = await _userListRepository.GetByIdAsync(listId);
			if (userList == null)
				return false;

			await _userListRepository.RemoveVoteAsync(listId, userId);
			return true;
		}

		private static readonly Dictionary<string, (string Name, string Description, bool IsPublic)> DefaultLists = new()
		{
			// Built-in lists start private; the owner can make them public from the list page.
			["WantToPlay"] = ("Want to Play", "Games I want to play in the future", false),
			["Finished"] = ("Finished", "Games I have completed", false),
		};

		public async Task CreateDefaultListsForUserAsync(string userId)
		{
			await EnsureDefaultListAsync(userId, "WantToPlay");
			await EnsureDefaultListAsync(userId, "Finished");
		}

		/// <summary>
		/// Returns the user's built-in list of this type, creating it if it's missing.
		/// Registration creates both lists, but accounts made another way (e.g. the seeded admin)
		/// would otherwise be unable to track games at all.
		/// </summary>
		private async Task<UserList?> EnsureDefaultListAsync(string userId, string defaultListType)
		{
			var existing = await _userListRepository.GetUserDefaultListAsync(userId, defaultListType);
			if (existing != null || !DefaultLists.TryGetValue(defaultListType, out var meta))
				return existing;

			return await _userListRepository.CreateAsync(new UserList
			{
				Id = Guid.NewGuid(),
				Name = meta.Name,
				Description = meta.Description,
				UserId = userId,
				IsPublic = meta.IsPublic,
				IsDefault = true,
				DefaultListType = defaultListType,
				// The app wrote this text, so there's nothing for the content check to look at.
				ModerationCheckedAt = DateTime.UtcNow,
				CreatedAt = DateTime.UtcNow,
				UpdatedAt = DateTime.UtcNow
			});
		}

		public async Task<UserListDto?> GetUserDefaultListAsync(string userId, string defaultListType, string? currentUserId = null)
		{
			// Users asking for their own built-in list get it created on demand.
			var userList = userId == currentUserId
				? await EnsureDefaultListAsync(userId, defaultListType)
				: await _userListRepository.GetUserDefaultListAsync(userId, defaultListType);
			if (userList == null)
				return null;

			// Check privacy settings
			if (!userList.IsPublic && userList.UserId != currentUserId)
				return null;

			var dto = userList.ToDto();
			
			// Set current user's vote if applicable
			if (!string.IsNullOrEmpty(currentUserId))
			{
				var userVote = await _userListRepository.GetUserVoteAsync(userList.Id, currentUserId);
				dto.CurrentUserVote = userVote?.IsUpvote;
			}

			return dto;
		}

		public async Task<bool> AddGameToWantToPlayAsync(Guid gameId, string userId)
		{
			try
			{
				var wantToPlayList = await EnsureDefaultListAsync(userId, "WantToPlay");
				if (wantToPlayList == null)
					return false;

				await AddGameToListAsync(wantToPlayList.Id, gameId, userId);
				return true;
			}
			catch
			{
				return false;
			}
		}

		public async Task<bool> AddGameToFinishedAsync(Guid gameId, string userId)
		{
			try
			{
				var finishedList = await EnsureDefaultListAsync(userId, "Finished");
				if (finishedList == null)
					return false;

				await AddGameToListAsync(finishedList.Id, gameId, userId);
				return true;
			}
			catch
			{
				return false;
			}
		}

		public async Task<bool> MoveGameToFinished(Guid gameId, string userId)
		{
			var wantToPlayList = await EnsureDefaultListAsync(userId, "WantToPlay");
			var finishedList = await EnsureDefaultListAsync(userId, "Finished");
			
			if (wantToPlayList == null || finishedList == null)
				return false;

			// Check room in Finished first, so a full list doesn't lose the game from Want to Play.
			var addToFinished = !await _userListRepository.IsGameInListAsync(finishedList.Id, gameId);
			if (addToFinished)
				await EnsureRoomInListAsync(finishedList.Id);

			// Remove from Want to Play list if it exists there
			if (await _userListRepository.IsGameInListAsync(wantToPlayList.Id, gameId))
			{
				await _userListRepository.RemoveGameFromListAsync(wantToPlayList.Id, gameId);
			}

			if (addToFinished)
			{
				await _userListRepository.AddGameToListAsync(finishedList.Id, gameId);
			}

			return true;
		}
	}
}