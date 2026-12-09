using System.Net;
using Asp.Versioning;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using MX.Api.Abstractions;
using MX.Api.Web.Extensions;

using Newtonsoft.Json;

using XtremeIdiots.Portal.Repository.DataLib;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.UserProfiles;
using XtremeIdiots.Portal.Repository.Api.V1.Mapping;
using XtremeIdiots.Portal.Repository.Api.V1.Services;

namespace XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1
{
    [ApiController]
    [Authorize(Roles = "ServiceAccount")]
    [ApiVersion(ApiVersions.V1)]
    [Route("v{version:apiVersion}")]
    public class UserProfileController : ControllerBase, IUserProfileApi
    {
        private readonly PortalDbContext context;
        private static readonly string[] ConnectedPlayerTagNames =
            ["verified-player", "senior-admin", "head-admin", "game-admin", "moderator", "clan-member"];

        public UserProfileController(
            PortalDbContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            this.context = context;
        }

        [HttpGet("user-profile/{userProfileId:guid}/including-archived")]
        [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetUserProfileIncludingArchived(Guid userProfileId, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).GetUserProfileIncludingArchived(userProfileId, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        async Task<ApiResult<UserProfileDto>> IUserProfileApi.GetUserProfileIncludingArchived(Guid userProfileId, CancellationToken cancellationToken)
        {
            var profile = await context.UserProfiles.Include(up => up.UserProfileClaims).AsNoTracking()
                .FirstOrDefaultAsync(up => up.UserProfileId == userProfileId, cancellationToken).ConfigureAwait(false);
            return profile == null
                ? new ApiResult<UserProfileDto>(HttpStatusCode.NotFound)
                : new ApiResponse<UserProfileDto>(profile.ToDto()).ToApiResult();
        }

        [HttpPost("user-profile/{userProfileId:guid}/archive")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<IActionResult> ArchiveUserProfile(Guid userProfileId, [FromBody] ArchiveUserProfileDto archiveUserProfileDto, CancellationToken cancellationToken = default)
        {
            if (userProfileId != archiveUserProfileDto.UserProfileId)
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.EntityIdMismatch, ApiErrorMessages.UserProfileIdMismatchMessage))
                    .ToBadRequestResult().ToHttpResult();
            }

            var response = await ((IUserProfileApi)this).ArchiveUserProfile(archiveUserProfileDto, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        Task<ApiResult> IUserProfileApi.ArchiveUserProfile(ArchiveUserProfileDto dto, CancellationToken cancellationToken)
            => UserProfileLifecycle.ExecuteAsync(context, () => ArchiveUserProfileCore(dto, cancellationToken), cancellationToken);

        private async Task<ApiResult> ArchiveUserProfileCore(ArchiveUserProfileDto dto, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(dto.Reason) || dto.Reason.Length > 500)
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.InvalidRequest, "Archive reason must contain 1 to 500 nonblank characters.")).ToBadRequestResult();
            }

            if (dto.UserProfileId == dto.ArchivedByUserProfileId)
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.EntityConflict, "A profile cannot archive itself.")).ToConflictResult();
            }

            if (!await context.UserProfiles.AnyAsync(up => up.UserProfileId == dto.ArchivedByUserProfileId && up.ArchivedAtUtc == null, cancellationToken).ConfigureAwait(false))
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.EntityNotFound, "The archiving actor must be an active user profile.")).ToBadRequestResult();
            }

            var profile = await context.UserProfiles.FirstOrDefaultAsync(up => up.UserProfileId == dto.UserProfileId, cancellationToken).ConfigureAwait(false);
            if (profile == null)
            {
                return new ApiResult(HttpStatusCode.NotFound);
            }

            if (profile.ArchivedAtUtc != null)
            {
                return new ApiResult(HttpStatusCode.NoContent);
            }

            var now = DateTime.UtcNow;
            profile.ArchivedAtUtc = now;
            profile.ArchivedByUserProfileId = dto.ArchivedByUserProfileId;
            profile.ArchiveReason = dto.Reason.Trim();
            profile.DemoAuthKey = null;

            var codes = await context.ConnectedPlayerActivationCodes
                .Where(code => code.UserProfileId == dto.UserProfileId && code.IsActive)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var code in codes)
            {
                code.IsActive = false;
                code.InvalidatedAtUtc = now;
            }

            var pendingClaims = await context.ConnectedPlayerClaims
                .Where(claim => claim.UserProfileId == dto.UserProfileId && claim.Status == "Pending")
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var claim in pendingClaims)
            {
                claim.Status = "Cancelled";
                claim.ResolvedAtUtc = now;
            }

            var links = await context.ConnectedPlayerProfiles
                .Where(link => link.UserProfileId == dto.UserProfileId && link.IsActive)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var link in links)
            {
                link.IsActive = false;
                link.UnlinkedAtUtc = now;
                link.UnlinkedByUserProfileId = dto.ArchivedByUserProfileId;
            }

            var playerIds = links.Select(link => link.PlayerId).ToList();
            var projectedTags = await context.PlayerTags
                .Where(tag => tag.PlayerId != null && playerIds.Contains(tag.PlayerId.Value) && tag.Tag != null && ConnectedPlayerTagNames.Contains(tag.Tag.Name.ToLower()))
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            context.PlayerTags.RemoveRange(projectedTags);

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new ApiResponse().ToApiResult();
        }

        /// <summary>
        /// Retrieves a user profile by its unique identifier.
        /// </summary>
        /// <param name="userProfileId">The unique identifier of the user profile to retrieve.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>The user profile details if found; otherwise, a 404 Not Found response.</returns>
        [HttpGet("user-profile/{userProfileId:guid}")]
        [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetUserProfile(Guid userProfileId, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).GetUserProfile(userProfileId, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Retrieves a user profile by its unique identifier.
        /// </summary>
        /// <param name="userProfileId">The unique identifier of the user profile to retrieve.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result containing the user profile details if found; otherwise, a 404 Not Found response.</returns>
        async Task<ApiResult<UserProfileDto>> IUserProfileApi.GetUserProfile(Guid userProfileId, CancellationToken cancellationToken)
        {
            var userProfile = await context.UserProfiles
                .Where(up => up.ArchivedAtUtc == null)
                .Include(up => up.UserProfileClaims)
                .AsNoTracking()
                .FirstOrDefaultAsync(up => up.UserProfileId == userProfileId, cancellationToken).ConfigureAwait(false);

            if (userProfile == null)
            {
                return new ApiResult<UserProfileDto>(HttpStatusCode.NotFound);
            }

            var result = userProfile.ToDto();
            return new ApiResponse<UserProfileDto>(result).ToApiResult();
        }

        /// <summary>
        /// Retrieves a user profile by its identity identifier.
        /// </summary>
        /// <param name="identityId">The identity identifier of the user profile to retrieve.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>The user profile details if found; otherwise, a 404 Not Found response.</returns>
        [HttpGet("user-profile/by-identity-id/{identityId}")]
        [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetUserProfileByIdentityId(string identityId, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).GetUserProfileByIdentityId(identityId, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Retrieves a user profile by its identity identifier.
        /// </summary>
        /// <param name="identityId">The identity identifier of the user profile to retrieve.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result containing the user profile details if found; otherwise, a 404 Not Found response.</returns>
        async Task<ApiResult<UserProfileDto>> IUserProfileApi.GetUserProfileByIdentityId(string identityId, CancellationToken cancellationToken)
        {
            var userProfile = await context.UserProfiles
                .Where(up => up.ArchivedAtUtc == null)
                .Include(up => up.UserProfileClaims)
                .AsNoTracking()
                .FirstOrDefaultAsync(up => up.IdentityOid == identityId, cancellationToken).ConfigureAwait(false);

            if (userProfile == null)
            {
                return new ApiResult<UserProfileDto>(HttpStatusCode.NotFound);
            }

            var result = userProfile.ToDto();
            return new ApiResponse<UserProfileDto>(result).ToApiResult();
        }

        /// <summary>
        /// Retrieves a user profile by its XtremeIdiots forum identifier.
        /// </summary>
        /// <param name="xtremeIdiotsId">The XtremeIdiots forum identifier of the user profile to retrieve.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>The user profile details if found; otherwise, a 404 Not Found response.</returns>
        [HttpGet("user-profile/by-xtremeidiots-id/{xtremeIdiotsId}")]
        [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetUserProfileByXtremeIdiotsId(string xtremeIdiotsId, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).GetUserProfileByXtremeIdiotsId(xtremeIdiotsId, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Retrieves a user profile by its XtremeIdiots forum identifier.
        /// </summary>
        /// <param name="xtremeIdiotsId">The XtremeIdiots forum identifier of the user profile to retrieve.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result containing the user profile details if found; otherwise, a 404 Not Found response.</returns>
        async Task<ApiResult<UserProfileDto>> IUserProfileApi.GetUserProfileByXtremeIdiotsId(string xtremeIdiotsId, CancellationToken cancellationToken)
        {
            var userProfile = await context.UserProfiles
                .Where(up => up.ArchivedAtUtc == null)
                .Include(up => up.UserProfileClaims)
                .AsNoTracking()
                .FirstOrDefaultAsync(up => up.XtremeIdiotsForumId == xtremeIdiotsId, cancellationToken).ConfigureAwait(false);

            if (userProfile == null)
            {
                return new ApiResult<UserProfileDto>(HttpStatusCode.NotFound);
            }

            var result = userProfile.ToDto();
            return new ApiResponse<UserProfileDto>(result).ToApiResult();
        }

        /// <summary>
        /// Retrieves a user profile by its demo authentication key.
        /// </summary>
        /// <param name="demoAuthKey">The demo authentication key of the user profile to retrieve.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>The user profile details if found; otherwise, a 404 Not Found response.</returns>
        [HttpGet("user-profile/by-demo-auth-key/{demoAuthKey}")]
        [ProducesResponseType<UserProfileDto>(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetUserProfileByDemoAuthKey(string demoAuthKey, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).GetUserProfileByDemoAuthKey(demoAuthKey, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Retrieves a user profile by its demo authentication key.
        /// </summary>
        /// <param name="demoAuthKey">The demo authentication key of the user profile to retrieve.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result containing the user profile details if found; otherwise, a 404 Not Found response.</returns>
        async Task<ApiResult<UserProfileDto>> IUserProfileApi.GetUserProfileByDemoAuthKey(string demoAuthKey, CancellationToken cancellationToken)
        {
            var userProfile = await context.UserProfiles
                .Where(up => up.ArchivedAtUtc == null)
                .Include(up => up.UserProfileClaims)
                .AsNoTracking()
                .FirstOrDefaultAsync(up => up.DemoAuthKey == demoAuthKey, cancellationToken).ConfigureAwait(false);

            if (userProfile == null)
            {
                return new ApiResult<UserProfileDto>(HttpStatusCode.NotFound);
            }

            var result = userProfile.ToDto();
            return new ApiResponse<UserProfileDto>(result).ToApiResult();
        }

        /// <summary>
        /// Retrieves a paginated list of user profiles with optional filtering and sorting.
        /// </summary>
        /// <param name="filterString">Optional filter string to search for user profiles.</param>
        /// <param name="skipEntries">Number of entries to skip for pagination (default: 0).</param>
        /// <param name="takeEntries">Number of entries to take for pagination (default: 50).</param>
        /// <param name="order">Optional ordering criteria for results.</param>
        /// <param name="gameType">
        /// Optional game type used to constrain game-scoped role filters to the claim matching that specific game.
        /// </param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>A paginated collection of user profiles.</returns>
        [HttpGet("user-profiles")]
        [ProducesResponseType<CollectionModel<UserProfileDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetUserProfiles([FromQuery] string? filterString, [FromQuery] UserProfileFilter? filter = null, [FromQuery] int skipEntries = 0, [FromQuery] int takeEntries = 50, [FromQuery] UserProfilesOrder? order = null, [FromQuery] GameType? gameType = null, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).GetUserProfiles(filterString, filter, gameType, skipEntries, takeEntries, order, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Retrieves a paginated list of user profiles with optional filtering and sorting.
        /// </summary>
        /// <param name="filterString">Optional filter string to search for user profiles.</param>
        /// <param name="skipEntries">Number of entries to skip for pagination.</param>
        /// <param name="takeEntries">Number of entries to take for pagination.</param>
        /// <param name="order">Optional ordering criteria for results.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result containing a paginated collection of user profiles.</returns>
        async Task<ApiResult<CollectionModel<UserProfileDto>>> IUserProfileApi.GetUserProfiles(string? filterString, UserProfileFilter? filter, int skipEntries, int takeEntries, UserProfilesOrder? order, CancellationToken cancellationToken)
            => await ((IUserProfileApi)this).GetUserProfiles(filterString, filter, null, skipEntries, takeEntries, order, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Retrieves a paginated list of user profiles with optional filtering, game scoping and sorting.
        /// </summary>
        /// <param name="filterString">Optional filter string to search for user profiles.</param>
        /// <param name="filter">Optional role-based filter to constrain results by claim type.</param>
        /// <param name="gameType">Optional game type used to constrain game-scoped role filters to the claim matching that specific game.</param>
        /// <param name="skipEntries">Number of entries to skip for pagination.</param>
        /// <param name="takeEntries">Number of entries to take for pagination.</param>
        /// <param name="order">Optional ordering criteria for results.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result containing a paginated collection of user profiles.</returns>
        async Task<ApiResult<CollectionModel<UserProfileDto>>> IUserProfileApi.GetUserProfiles(string? filterString, UserProfileFilter? filter, GameType? gameType, int skipEntries, int takeEntries, UserProfilesOrder? order, CancellationToken cancellationToken)
        {
            var baseQuery = context.UserProfiles
                .Where(up => up.ArchivedAtUtc == null)
                .Include(up => up.UserProfileClaims)
                .AsNoTracking()
                .AsQueryable();

            // Calculate total count before applying filters
            var totalCount = await baseQuery.CountAsync(cancellationToken).ConfigureAwait(false);

            // Apply filtering
            var filteredQuery = ApplyFilters(baseQuery, filterString, filter, gameType);
            var filteredCount = await filteredQuery.CountAsync(cancellationToken).ConfigureAwait(false);

            // Apply ordering and pagination
            var orderedQuery = ApplyOrderingAndPagination(filteredQuery, skipEntries, takeEntries, order);
            var results = await orderedQuery.ToListAsync(cancellationToken).ConfigureAwait(false);

            var entries = results.Select(up => up.ToDto()).ToList();

            var data = new CollectionModel<UserProfileDto>(entries);

            return new ApiResponse<CollectionModel<UserProfileDto>>(data)
            {
                Pagination = new ApiPagination(totalCount, filteredCount, skipEntries, takeEntries)
            }.ToApiResult();
        }

        private static IQueryable<UserProfile> ApplyFilters(IQueryable<UserProfile> query, string? filterString, UserProfileFilter? filter, GameType? gameType)
        {
            if (!string.IsNullOrWhiteSpace(filterString))
            {
                var textFilter = filterString.Trim().ToLower();
                query = query.Where(up => (up.IdentityOid != null && up.IdentityOid.ToLower().Contains(textFilter)) ||
                                         (up.XtremeIdiotsForumId != null && up.XtremeIdiotsForumId.ToLower().Contains(textFilter)) ||
                                         (up.DemoAuthKey != null && up.DemoAuthKey.ToLower().Contains(textFilter)) ||
                                         (up.DisplayName != null && up.DisplayName.ToLower().Contains(textFilter)) ||
                                         (up.Email != null && up.Email.ToLower().Contains(textFilter)));
            }

            // GameType.Unknown is treated the same as no game filter being supplied.
            var gameTypeFilter = gameType.HasValue && gameType.Value != GameType.Unknown ? gameType : null;

            if (filter.HasValue)
            {
                query = filter.Value switch
                {
                    UserProfileFilter.Webmasters => query.Where(up => up.UserProfileClaims.Any(c => c.ClaimType == UserProfileClaimType.Webmaster)),
                    UserProfileFilter.SeniorAdmins => query.Where(up => up.UserProfileClaims.Any(c => c.ClaimType == UserProfileClaimType.SeniorAdmin)),
                    UserProfileFilter.HeadAdmins => ApplyGameScopedRoleFilter(query, UserProfileClaimType.HeadAdmin, gameTypeFilter),
                    UserProfileFilter.GameAdmins => ApplyGameScopedRoleFilter(query, UserProfileClaimType.GameAdmin, gameTypeFilter),
                    UserProfileFilter.Moderators => ApplyGameScopedRoleFilter(query, UserProfileClaimType.Moderator, gameTypeFilter),
                    UserProfileFilter.AnyAdmin => ApplyAnyAdminFilter(query, gameTypeFilter),
                    UserProfileFilter.HasAdditionalPermissions => query.Where(up => up.UserProfileClaims.Any(c => !c.SystemGenerated)),
                    _ => query
                };
            }

            return query;
        }

        /// <summary>
        /// Filters user profiles that hold the given game-scoped role claim type. When a game type is supplied,
        /// the role type and game value must be present on the same claim.
        /// </summary>
        private static IQueryable<UserProfile> ApplyGameScopedRoleFilter(IQueryable<UserProfile> query, string claimType, GameType? gameType)
        {
            if (gameType.HasValue)
            {
                var gameTypeString = gameType.Value.ToString();
                return query.Where(up => up.UserProfileClaims.Any(c => c.ClaimType == claimType && c.ClaimValue == gameTypeString));
            }

            return query.Where(up => up.UserProfileClaims.Any(c => c.ClaimType == claimType));
        }

        /// <summary>
        /// Filters user profiles that hold any administrative claim. Global claims (Webmaster, SeniorAdmin) always
        /// match; game-scoped claims (HeadAdmin, GameAdmin, Moderator) must match the requested game when supplied.
        /// </summary>
        private static IQueryable<UserProfile> ApplyAnyAdminFilter(IQueryable<UserProfile> query, GameType? gameType)
        {
            if (gameType.HasValue)
            {
                var gameTypeString = gameType.Value.ToString();
                return query.Where(up => up.UserProfileClaims.Any(c =>
                    c.ClaimType == UserProfileClaimType.Webmaster ||
                    c.ClaimType == UserProfileClaimType.SeniorAdmin ||
                    ((c.ClaimType == UserProfileClaimType.HeadAdmin || c.ClaimType == UserProfileClaimType.GameAdmin || c.ClaimType == UserProfileClaimType.Moderator) && c.ClaimValue == gameTypeString)));
            }

            return query.Where(up => up.UserProfileClaims.Any(c => c.ClaimType == UserProfileClaimType.Webmaster || c.ClaimType == UserProfileClaimType.SeniorAdmin || c.ClaimType == UserProfileClaimType.HeadAdmin || c.ClaimType == UserProfileClaimType.GameAdmin || c.ClaimType == UserProfileClaimType.Moderator));
        }

        private static IQueryable<UserProfile> ApplyOrderingAndPagination(IQueryable<UserProfile> query, int skipEntries, int takeEntries, UserProfilesOrder? order)
        {
            var orderedQuery = order switch
            {
                UserProfilesOrder.DisplayNameAsc => query.OrderBy(up => up.DisplayName),
                UserProfilesOrder.DisplayNameDesc => query.OrderByDescending(up => up.DisplayName),
                _ => query.OrderBy(up => up.DisplayName)
            };

            return orderedQuery.Skip(skipEntries).Take(takeEntries);
        }

        /// <summary>
        /// Creates a new user profile.
        /// </summary>
        /// <param name="createUserProfileDto">The user profile data to create.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>A success response indicating the user profile was created.</returns>
        [HttpPost("user-profile")]
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<IActionResult> CreateUserProfile([FromBody] CreateUserProfileDto createUserProfileDto, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).CreateUserProfile(createUserProfileDto, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Creates a new user profile.
        /// </summary>
        /// <param name="createUserProfileDto">The user profile data to create.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result indicating the user profile was created.</returns>
        Task<ApiResult> IUserProfileApi.CreateUserProfile(CreateUserProfileDto createUserProfileDto, CancellationToken cancellationToken)
            => UserProfileLifecycle.ExecuteAsync(context, () => CreateUserProfileCore(createUserProfileDto, cancellationToken), cancellationToken);

        private async Task<ApiResult> CreateUserProfileCore(CreateUserProfileDto createUserProfileDto, CancellationToken cancellationToken)
        {
            if (await HasReservedIdentity(createUserProfileDto.IdentityOid, createUserProfileDto.XtremeIdiotsForumId, null, cancellationToken).ConfigureAwait(false))
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.EntityConflict, ApiErrorMessages.UserProfileConflictMessage)).ToConflictResult();
            }

            var userProfile = createUserProfileDto.ToEntity();
            await context.UserProfiles.AddAsync(userProfile, cancellationToken).ConfigureAwait(false);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return new ApiResponse().ToApiResult(HttpStatusCode.Created);
        }

        /// <summary>
        /// Creates multiple user profiles.
        /// </summary>
        /// <param name="createUserProfileDtos">The user profile data to create.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>A success response indicating the user profiles were created.</returns>
        [HttpPost("user-profiles")]
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<IActionResult> CreateUserProfiles([FromBody] List<CreateUserProfileDto> createUserProfileDtos, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).CreateUserProfiles(createUserProfileDtos, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Creates multiple user profiles.
        /// </summary>
        /// <param name="createUserProfileDtos">The user profile data to create.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result indicating the user profiles were created.</returns>
        Task<ApiResult> IUserProfileApi.CreateUserProfiles(List<CreateUserProfileDto> createUserProfileDtos, CancellationToken cancellationToken)
            => UserProfileLifecycle.ExecuteAsync(context, () => CreateUserProfilesCore(createUserProfileDtos, cancellationToken), cancellationToken);

        private async Task<ApiResult> CreateUserProfilesCore(List<CreateUserProfileDto> createUserProfileDtos, CancellationToken cancellationToken)
        {
            if (UserProfileIdentifierComparison.HasDuplicates(createUserProfileDtos.Select(dto => dto.IdentityOid)) ||
                UserProfileIdentifierComparison.HasDuplicates(createUserProfileDtos.Select(dto => dto.XtremeIdiotsForumId)))
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.EntityConflict, ApiErrorMessages.UserProfileConflictMessage)).ToConflictResult();
            }

            foreach (var createUserProfileDto in createUserProfileDtos)
            {
                if (await HasReservedIdentity(createUserProfileDto.IdentityOid, createUserProfileDto.XtremeIdiotsForumId, null, cancellationToken).ConfigureAwait(false))
                {
                    return new ApiResponse(new ApiError(ApiErrorCodes.EntityConflict, ApiErrorMessages.UserProfileConflictMessage)).ToConflictResult();
                }

                var userProfile = createUserProfileDto.ToEntity();
                await context.UserProfiles.AddAsync(userProfile, cancellationToken).ConfigureAwait(false);
            }

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new ApiResponse().ToApiResult(HttpStatusCode.Created);
        }

        /// <summary>
        /// Updates an existing user profile.
        /// </summary>
        /// <param name="userProfileId">The unique identifier of the user profile to update.</param>
        /// <param name="editUserProfileDto">The user profile data to update.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>A success response if the user profile was updated; otherwise, a 404 Not Found response.</returns>
        [HttpPatch("user-profile/{userProfileId:guid}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> UpdateUserProfile(Guid userProfileId, [FromBody] EditUserProfileDto editUserProfileDto, CancellationToken cancellationToken = default)
        {
            if (editUserProfileDto.UserProfileId != userProfileId)
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.EntityIdMismatch, ApiErrorMessages.UserProfileIdMismatchMessage)).ToBadRequestResult().ToHttpResult();
            }

            var response = await ((IUserProfileApi)this).UpdateUserProfile(editUserProfileDto, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Updates an existing user profile.
        /// </summary>
        /// <param name="editUserProfileDto">The user profile data to update.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result indicating the user profile was updated if successful; otherwise, a 404 Not Found response.</returns>
        Task<ApiResult> IUserProfileApi.UpdateUserProfile(EditUserProfileDto editUserProfileDto, CancellationToken cancellationToken)
            => UserProfileLifecycle.ExecuteAsync(context, () => UpdateUserProfileCore(editUserProfileDto, cancellationToken), cancellationToken);

        private async Task<ApiResult> UpdateUserProfileCore(EditUserProfileDto editUserProfileDto, CancellationToken cancellationToken)
        {
            var userProfile = await context.UserProfiles
                .Where(up => up.ArchivedAtUtc == null)
                .FirstOrDefaultAsync(up => up.UserProfileId == editUserProfileDto.UserProfileId, cancellationToken).ConfigureAwait(false);

            if (userProfile == null)
            {
                return new ApiResult(HttpStatusCode.NotFound);
            }

            if (await HasReservedIdentity(editUserProfileDto.IdentityOid, editUserProfileDto.XtremeIdiotsForumId, editUserProfileDto.UserProfileId, cancellationToken).ConfigureAwait(false))
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.EntityConflict, ApiErrorMessages.UserProfileConflictMessage)).ToConflictResult();
            }

            editUserProfileDto.ApplyTo(userProfile);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return new ApiResponse().ToApiResult();
        }

        /// <summary>
        /// Updates multiple user profiles.
        /// </summary>
        /// <param name="editUserProfileDtos">The user profile data to update.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>A success response if all user profiles were updated; otherwise, a 404 Not Found response.</returns>
        [HttpPatch("user-profiles")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> UpdateUserProfiles([FromBody] List<EditUserProfileDto> editUserProfileDtos, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).UpdateUserProfiles(editUserProfileDtos, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Updates multiple user profiles.
        /// </summary>
        /// <param name="editUserProfileDtos">The user profile data to update.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result indicating the user profiles were updated if successful; otherwise, a 404 Not Found response.</returns>
        Task<ApiResult> IUserProfileApi.UpdateUserProfiles(List<EditUserProfileDto> editUserProfileDtos, CancellationToken cancellationToken)
            => UserProfileLifecycle.ExecuteAsync(context, () => UpdateUserProfilesCore(editUserProfileDtos, cancellationToken), cancellationToken);

        private async Task<ApiResult> UpdateUserProfilesCore(List<EditUserProfileDto> editUserProfileDtos, CancellationToken cancellationToken)
        {
            if (UserProfileIdentifierComparison.HasDuplicates(editUserProfileDtos.Select(dto => dto.IdentityOid)) ||
                UserProfileIdentifierComparison.HasDuplicates(editUserProfileDtos.Select(dto => dto.XtremeIdiotsForumId)))
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.EntityConflict, ApiErrorMessages.UserProfileConflictMessage)).ToConflictResult();
            }

            foreach (var editUserProfileDto in editUserProfileDtos)
            {
                var userProfile = await context.UserProfiles
                    .Where(up => up.ArchivedAtUtc == null)
                    .FirstOrDefaultAsync(up => up.UserProfileId == editUserProfileDto.UserProfileId, cancellationToken).ConfigureAwait(false);

                if (userProfile == null)
                {
                    return new ApiResult(HttpStatusCode.NotFound);
                }

                if (await HasReservedIdentity(editUserProfileDto.IdentityOid, editUserProfileDto.XtremeIdiotsForumId, editUserProfileDto.UserProfileId, cancellationToken).ConfigureAwait(false))
                {
                    return new ApiResponse(new ApiError(ApiErrorCodes.EntityConflict, ApiErrorMessages.UserProfileConflictMessage)).ToConflictResult();
                }

                editUserProfileDto.ApplyTo(userProfile);
            }

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new ApiResponse().ToApiResult();
        }

        /// <summary>
        /// Creates user profile claims for a specific user profile.
        /// </summary>
        /// <param name="userProfileId">The unique identifier of the user profile to add claims to.</param>
        /// <param name="createUserProfileClaimDtos">The claim data to create.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>A success response if the claims were created; otherwise, a 404 Not Found response.</returns>
        [HttpPost("user-profile/{userProfileId:guid}/claims")]
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CreateUserProfileClaim(Guid userProfileId, [FromBody] List<CreateUserProfileClaimDto> createUserProfileClaimDtos, CancellationToken cancellationToken = default)
        {
            if (createUserProfileClaimDtos == null)
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.RequestBodyNullOrEmpty, ApiErrorMessages.RequestBodyNullOrEmptyMessage)).ToBadRequestResult().ToHttpResult();
            }

            // Reject duplicate claim type+value pairs in request
            var duplicateClaims = createUserProfileClaimDtos
                .GroupBy(c => new { ClaimType = c.ClaimType.ToUpperInvariant(), ClaimValue = c.ClaimValue.ToUpperInvariant() })
                .Where(g => g.Count() > 1)
                .Select(g => g.Key.ClaimType)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (duplicateClaims.Any())
            {
                var err = new ApiResponse(new ApiError(ApiErrorCodes.RequestEntityMismatch, $"Duplicate claims: {string.Join(", ", duplicateClaims)}"));
                return err.ToBadRequestResult().ToHttpResult();
            }

            var response = await ((IUserProfileApi)this).CreateUserProfileClaim(userProfileId, createUserProfileClaimDtos, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Creates user profile claims for a specific user profile.
        /// </summary>
        /// <param name="userProfileId">The unique identifier of the user profile to add claims to.</param>
        /// <param name="createUserProfileClaimDtos">The claim data to create.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result indicating the claims were created if successful; otherwise, a 404 Not Found response.</returns>
        Task<ApiResult> IUserProfileApi.CreateUserProfileClaim(Guid userProfileId, List<CreateUserProfileClaimDto> createUserProfileClaimDtos, CancellationToken cancellationToken)
            => UserProfileLifecycle.ExecuteAsync(context, () => CreateUserProfileClaimCore(userProfileId, createUserProfileClaimDtos, cancellationToken), cancellationToken);

        private async Task<ApiResult> CreateUserProfileClaimCore(Guid userProfileId, List<CreateUserProfileClaimDto> createUserProfileClaimDtos, CancellationToken cancellationToken)
        {
            var validationError = ValidateClaimPermissions(createUserProfileClaimDtos);
            if (validationError != null)
            {
                return validationError;
            }

            var userProfile = await context.UserProfiles
                .Where(up => up.ArchivedAtUtc == null)
                .Include(up => up.UserProfileClaims)
                .AsNoTracking()
                .FirstOrDefaultAsync(up => up.UserProfileId == userProfileId, cancellationToken).ConfigureAwait(false);

            if (userProfile == null)
            {
                return new ApiResult(HttpStatusCode.NotFound);
            }

            var existingClaimKeys = new HashSet<(string ClaimType, string ClaimValue)>(
                userProfile.UserProfileClaims.Select(upc => (upc.ClaimType.ToUpperInvariant(), upc.ClaimValue.ToUpperInvariant())));

            foreach (var createUserProfileClaimDto in createUserProfileClaimDtos)
            {
                var claimKey = (createUserProfileClaimDto.ClaimType.ToUpperInvariant(), createUserProfileClaimDto.ClaimValue.ToUpperInvariant());
                if (!existingClaimKeys.Add(claimKey))
                {
                    continue;
                }

                var userProfileClaim = createUserProfileClaimDto.ToEntity();
                userProfileClaim.UserProfileId = userProfileId;
                await context.UserProfileClaims.AddAsync(userProfileClaim, cancellationToken).ConfigureAwait(false);
            }

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await ReconcileLinkedPlayerTags(userProfileId, cancellationToken).ConfigureAwait(false);
            return new ApiResponse().ToApiResult(HttpStatusCode.Created);
        }

        /// <summary>
        /// Sets (replaces) all user profile claims for a specific user profile.
        /// </summary>
        /// <param name="userProfileId">The unique identifier of the user profile to set claims for.</param>
        /// <param name="createUserProfileClaimDtos">The claim data to set.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>A success response if the claims were set; otherwise, a 404 Not Found response.</returns>
        [HttpPut("user-profile/{userProfileId:guid}/claims")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> SetUserProfileClaims(Guid userProfileId, [FromBody] List<CreateUserProfileClaimDto> createUserProfileClaimDtos, CancellationToken cancellationToken = default)
        {
            if (createUserProfileClaimDtos == null)
            {
                return new ApiResponse(new ApiError(ApiErrorCodes.RequestBodyNullOrEmpty, ApiErrorMessages.RequestBodyNullOrEmptyMessage)).ToBadRequestResult().ToHttpResult();
            }

            // Reject duplicate claim type+value pairs in request
            var duplicateClaims = createUserProfileClaimDtos
                .GroupBy(c => new { ClaimType = c.ClaimType.ToUpperInvariant(), ClaimValue = c.ClaimValue.ToUpperInvariant() })
                .Where(g => g.Count() > 1)
                .Select(g => g.Key.ClaimType)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (duplicateClaims.Any())
            {
                var err = new ApiResponse(new ApiError(ApiErrorCodes.RequestEntityMismatch, $"Duplicate claims: {string.Join(", ", duplicateClaims)}"));
                return err.ToBadRequestResult().ToHttpResult();
            }
            var response = await ((IUserProfileApi)this).SetUserProfileClaims(userProfileId, createUserProfileClaimDtos, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Sets (replaces) all user profile claims for a specific user profile.
        /// </summary>
        /// <param name="userProfileId">The unique identifier of the user profile to set claims for.</param>
        /// <param name="createUserProfileClaimDtos">The claim data to set.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result indicating the claims were set if successful; otherwise, a 404 Not Found response.</returns>
        Task<ApiResult> IUserProfileApi.SetUserProfileClaims(Guid userProfileId, List<CreateUserProfileClaimDto> createUserProfileClaimDtos, CancellationToken cancellationToken)
            => UserProfileLifecycle.ExecuteAsync(context, () => SetUserProfileClaimsCore(userProfileId, createUserProfileClaimDtos, cancellationToken), cancellationToken);

        private async Task<ApiResult> SetUserProfileClaimsCore(Guid userProfileId, List<CreateUserProfileClaimDto> createUserProfileClaimDtos, CancellationToken cancellationToken)
        {
            var validationError = ValidateClaimPermissions(createUserProfileClaimDtos);
            if (validationError != null)
            {
                return validationError;
            }

            var userProfile = await context.UserProfiles
                .Where(up => up.ArchivedAtUtc == null)
                .Include(up => up.UserProfileClaims)
                .FirstOrDefaultAsync(up => up.UserProfileId == userProfileId, cancellationToken).ConfigureAwait(false);

            if (userProfile == null)
            {
                return new ApiResult(HttpStatusCode.NotFound);
            }

            // Remove existing claims
            context.UserProfileClaims.RemoveRange(userProfile.UserProfileClaims);

            // Add new claims
            foreach (var createUserProfileClaimDto in createUserProfileClaimDtos)
            {
                var userProfileClaim = createUserProfileClaimDto.ToEntity();
                userProfileClaim.UserProfileId = userProfileId;
                await context.UserProfileClaims.AddAsync(userProfileClaim, cancellationToken).ConfigureAwait(false);
            }

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await ReconcileLinkedPlayerTags(userProfileId, cancellationToken).ConfigureAwait(false);
            return new ApiResponse().ToApiResult();
        }

        /// <summary>
        /// Deletes a user profile claim by its unique identifier.
        /// </summary>
        /// <param name="userProfileId">The unique identifier of the user profile.</param>
        /// <param name="userProfileClaimId">The unique identifier of the user profile claim to delete.</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>A success response if the claim was deleted; otherwise, a 404 Not Found response.</returns>
        [HttpDelete("user-profile/{userProfileId:guid}/claims/{userProfileClaimId:guid}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> DeleteUserProfileClaim(Guid userProfileId, Guid userProfileClaimId, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).DeleteUserProfileClaim(userProfileId, userProfileClaimId, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Deletes a user profile claim by its unique identifier.
        /// </summary>
        /// <param name="userProfileId">The unique identifier of the user profile.</param>
        /// <param name="userProfileClaimId">The unique identifier of the user profile claim to delete.</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result indicating the claim was deleted if successful; otherwise, a 404 Not Found response.</returns>
        Task<ApiResult> IUserProfileApi.DeleteUserProfileClaim(Guid userProfileId, Guid userProfileClaimId, CancellationToken cancellationToken)
            => UserProfileLifecycle.ExecuteAsync(context, () => DeleteUserProfileClaimCore(userProfileId, userProfileClaimId, cancellationToken), cancellationToken);

        private async Task<ApiResult> DeleteUserProfileClaimCore(Guid userProfileId, Guid userProfileClaimId, CancellationToken cancellationToken)
        {
            var userProfileClaim = await context.UserProfileClaims
                .Where(upc => upc.UserProfile.ArchivedAtUtc == null)
                .FirstOrDefaultAsync(upc => upc.UserProfileId == userProfileId && upc.UserProfileClaimId == userProfileClaimId, cancellationToken).ConfigureAwait(false);

            if (userProfileClaim == null)
            {
                return new ApiResult(HttpStatusCode.NotFound);
            }

            if (userProfileClaim.SystemGenerated)
            {
                return new ApiResponse(new ApiError(
                    ApiErrorCodes.RequestEntityMismatch,
                    "Cannot delete system-generated claims. These are managed by the portal-sync service."))
                    .ToBadRequestResult();
            }

            context.UserProfileClaims.Remove(userProfileClaim);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await ReconcileLinkedPlayerTags(userProfileId, cancellationToken).ConfigureAwait(false);

            return new ApiResponse().ToApiResult();
        }

        private async Task ReconcileLinkedPlayerTags(Guid userProfileId, CancellationToken cancellationToken)
        {
            var playerIds = await context.ConnectedPlayerProfiles
                .Where(profile => profile.UserProfileId == userProfileId && profile.IsActive)
                .Select(profile => profile.PlayerId)
                .Distinct()
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            foreach (var playerId in playerIds)
            {
                await ConnectedPlayerTagProjection.ReconcileAsync(context, playerId, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Retrieves a permissions report showing all manually assigned permission claims.
        /// </summary>
        /// <param name="gameType">Optional game type to filter claim values by.</param>
        /// <param name="claimType">Optional claim type to filter by (exact match).</param>
        /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
        /// <returns>A collection of permission report entries.</returns>
        [HttpGet("user-profile/permissions-report")]
        [ProducesResponseType<CollectionModel<PermissionReportEntryDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPermissionsReport([FromQuery] GameType? gameType = null, [FromQuery] string? claimType = null, CancellationToken cancellationToken = default)
        {
            var response = await ((IUserProfileApi)this).GetPermissionsReport(gameType, claimType, cancellationToken).ConfigureAwait(false);
            return response.ToHttpResult();
        }

        /// <summary>
        /// Retrieves a permissions report showing all manually assigned permission claims.
        /// </summary>
        /// <param name="gameType">Optional game type to filter claim values by.</param>
        /// <param name="claimType">Optional claim type to filter by (exact match).</param>
        /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
        /// <returns>An API result containing a collection of permission report entries.</returns>
        async Task<ApiResult<CollectionModel<PermissionReportEntryDto>>> IUserProfileApi.GetPermissionsReport(GameType? gameType, string? claimType, CancellationToken cancellationToken)
        {
            var query = context.UserProfileClaims
                .Include(c => c.UserProfile)
                .AsNoTracking()
                .Where(c => !c.SystemGenerated && c.UserProfile.ArchivedAtUtc == null);

            if (!string.IsNullOrWhiteSpace(claimType))
            {
                query = query.Where(c => c.ClaimType == claimType);
            }

            if (gameType.HasValue && gameType.Value != GameType.Unknown)
            {
                var gameTypeString = gameType.Value.ToString();
                var gameServerIdStrings = context.GameServers
                    .Where(gs => gs.GameType == (int)gameType.Value)
                    .Select(gs => gs.GameServerId.ToString());

                query = query.Where(c => c.ClaimValue == gameTypeString || gameServerIdStrings.Contains(c.ClaimValue));
            }

            var results = await query.Select(c => new PermissionReportEntryDto
            {
                UserProfileId = c.UserProfileId,
                DisplayName = c.UserProfile.DisplayName ?? string.Empty,
                XtremeIdiotsForumId = c.UserProfile.XtremeIdiotsForumId,
                ClaimType = c.ClaimType,
                ClaimValue = c.ClaimValue,
                SystemGenerated = c.SystemGenerated
            }).ToListAsync(cancellationToken).ConfigureAwait(false);

            var data = new CollectionModel<PermissionReportEntryDto>(results);

            return new ApiResponse<CollectionModel<PermissionReportEntryDto>>(data).ToApiResult();
        }

        /// <summary>
        /// Validates that non-system-generated claims have allowed claim types and valid claim values.
        /// </summary>
        private Task<bool> HasReservedIdentity(string? identityOid, string? forumId, Guid? excludingId, CancellationToken cancellationToken)
            => context.UserProfiles.AsNoTracking().AnyAsync(up =>
                (!excludingId.HasValue || up.UserProfileId != excludingId.Value) &&
                ((identityOid != null && up.IdentityOid == identityOid) ||
                 (forumId != null && up.XtremeIdiotsForumId == forumId)), cancellationToken);

        private static ApiResult? ValidateClaimPermissions(List<CreateUserProfileClaimDto> claims)
        {
            foreach (var dto in claims)
            {
                if (dto.SystemGenerated)
                {
                    if (!AdditionalPermission.IsSystemAllowed(dto.ClaimType))
                    {
                        return new ApiResponse(new ApiError(
                            ApiErrorCodes.RequestEntityMismatch,
                            $"Invalid system claim type: '{dto.ClaimType}'. " +
                            $"Allowed system types: {string.Join(", ", AdditionalPermission.SystemAllowedTypes.Order())}"))
                            .ToBadRequestResult();
                    }
                    continue;
                }

                if (!AdditionalPermission.IsAllowed(dto.ClaimType))
                {
                    return new ApiResponse(new ApiError(
                        ApiErrorCodes.RequestEntityMismatch,
                        $"Invalid additional permission type: '{dto.ClaimType}'. " +
                        $"Allowed types: {string.Join(", ", AdditionalPermission.AllowedTypes.Order().Take(5))}..."))
                        .ToBadRequestResult();
                }

                var definition = AdditionalPermission.GetDefinition(dto.ClaimType);
                if (definition != null)
                {
                    var isGameType = Enum.TryParse<GameType>(dto.ClaimValue, out var gt) && gt != GameType.Unknown;
                    var isGuid = Guid.TryParse(dto.ClaimValue, out _);

                    var valid = definition.Scope switch
                    {
                        PermissionScope.Game => isGameType,
                        PermissionScope.Server => isGuid,
                        PermissionScope.GameOrServer => isGameType || isGuid,
                        _ => false
                    };

                    if (!valid)
                    {
                        return new ApiResponse(new ApiError(
                            ApiErrorCodes.RequestEntityMismatch,
                            $"Invalid claim value '{dto.ClaimValue}' for permission '{dto.ClaimType}'. " +
                            $"Expected scope: {definition.Scope}"))
                            .ToBadRequestResult();
                    }
                }
            }

            return null;
        }
    }
}
