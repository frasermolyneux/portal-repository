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
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.GameServers;
using XtremeIdiots.Portal.Repository.Api.V1.Extensions;
using XtremeIdiots.Portal.Repository.Api.V1.Mapping;
using XtremeIdiots.Portal.Repository.Api.V1.Services;
using XtremeIdiots.Portal.Repository.Api.V1.Services.Caching;

namespace XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;

[ApiController]
[Authorize(Roles = "ServiceAccount")]
[ApiVersion(ApiVersions.V1)]
[Route("v{version:apiVersion}")]
public class GameServersController : ControllerBase, IGameServersApi
{
    private readonly PortalDbContext context;
    private readonly IGameServerReadService gameServerReadService;
    private readonly IRepositoryCacheInvalidator cacheInvalidator;


    public GameServersController(
        PortalDbContext context,
        IGameServerReadService gameServerReadService,
        IRepositoryCacheInvalidator cacheInvalidator)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(gameServerReadService);
        ArgumentNullException.ThrowIfNull(cacheInvalidator);
        this.context = context;
        this.gameServerReadService = gameServerReadService;
        this.cacheInvalidator = cacheInvalidator;
    }

    /// <summary>
    /// Retrieves a specific game server by its unique identifier.
    /// </summary>
    /// <param name="gameServerId">The unique identifier of the game server to retrieve.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the operation.</param>
    /// <returns>The game server details if found; otherwise, a 404 Not Found response.</returns>
    [HttpGet("game-servers/{gameServerId:guid}")]
    [ProducesResponseType<GameServerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetGameServer(Guid gameServerId, CancellationToken cancellationToken = default)
    {
        var response = await ((IGameServersApi)this).GetGameServer(gameServerId, cancellationToken).ConfigureAwait(false);

        return response.ToHttpResult();
    }

    /// <summary>
    /// Retrieves a specific game server by its unique identifier.
    /// </summary>
    /// <param name="gameServerId">The unique identifier of the game server to retrieve.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>An API result containing the game server details if found; otherwise, a 404 Not Found response.</returns>
    async Task<ApiResult<GameServerDto>> IGameServersApi.GetGameServer(Guid gameServerId, CancellationToken cancellationToken)
    {
        return await gameServerReadService.GetGameServerAsync(gameServerId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Retrieves a paginated list of game servers with optional filtering and sorting.
    /// </summary>
    /// <param name="gameTypes">Optional comma-separated list of game types to filter by.</param>
    /// <param name="gameServerIds">Optional comma-separated list of game server IDs to filter by.</param>
    /// <param name="filter">Optional filter criteria for game servers.</param>
    /// <param name="skipEntries">Number of entries to skip for pagination (default: 0).</param>
    /// <param name="takeEntries">Number of entries to take for pagination (default: 20).</param>
    /// <param name="order">Optional ordering criteria for results.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>A paginated collection of game servers.</returns>
    [HttpGet("game-servers")]
    [ProducesResponseType<CollectionModel<GameServerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetGameServers(
        [FromQuery] string? gameTypes = null,
        [FromQuery] string? gameServerIds = null,
        [FromQuery] GameServerFilter? filter = null,
        [FromQuery] int skipEntries = 0,
        [FromQuery] int takeEntries = 20,
        [FromQuery] GameServerOrder? order = null,
        CancellationToken cancellationToken = default)
    {
        GameType[]? gameTypesFilter = null;
        if (!string.IsNullOrWhiteSpace(gameTypes))
        {
            var split = gameTypes.Split(",");
            gameTypesFilter = split.Select(gt => Enum.Parse<GameType>(gt)).ToArray();
        }

        Guid[]? gameServerIdsFilter = null;
        if (!string.IsNullOrWhiteSpace(gameServerIds))
        {
            var split = gameServerIds.Split(",");
            gameServerIdsFilter = split.Select(id => Guid.Parse(id)).ToArray();
        }

        var response = await ((IGameServersApi)this).GetGameServers(gameTypesFilter, gameServerIdsFilter, filter, skipEntries, takeEntries, order, cancellationToken).ConfigureAwait(false);

        return response.ToHttpResult();
    }

    /// <summary>
    /// Retrieves a paginated list of game servers with optional filtering and sorting.
    /// </summary>
    /// <param name="gameTypes">Optional array of game types to filter by.</param>
    /// <param name="gameServerIds">Optional array of game server IDs to filter by.</param>
    /// <param name="filter">Optional filter criteria for game servers.</param>
    /// <param name="skipEntries">Number of entries to skip for pagination.</param>
    /// <param name="takeEntries">Number of entries to take for pagination.</param>
    /// <param name="order">Optional ordering criteria for results.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>An API result containing a paginated collection of game servers.</returns>
    async Task<ApiResult<CollectionModel<GameServerDto>>> IGameServersApi.GetGameServers(GameType[]? gameTypes, Guid[]? gameServerIds, GameServerFilter? filter, int skipEntries, int takeEntries, GameServerOrder? order, CancellationToken cancellationToken)
    {
        var baseQuery = context.GameServers
            .Include(gs => gs.BanFileMonitors)
            .Where(gs => !gs.Deleted)
            .AsNoTracking();

        // Calculate total count before applying filters
        var totalCount = await baseQuery.CountAsync(cancellationToken).ConfigureAwait(false);

        // Apply filters
        var filteredQuery = ApplyFilters(baseQuery, gameTypes, gameServerIds, filter);
        var filteredCount = await filteredQuery.CountAsync(cancellationToken).ConfigureAwait(false);

        // Apply ordering and pagination
        var orderedQuery = ApplyOrderingAndPagination(filteredQuery, skipEntries, takeEntries, order);
        var results = await orderedQuery.ToListAsync(cancellationToken).ConfigureAwait(false);

        var entries = results.Select(m => m.ToDto()).ToList();

        var data = new CollectionModel<GameServerDto>(entries);

        return new ApiResponse<CollectionModel<GameServerDto>>(data)
        {
            Pagination = new ApiPagination(totalCount, filteredCount, skipEntries, takeEntries)
        }.ToApiResult();
    }

    /// <summary>
    /// Creates a new game server.
    /// </summary>
    /// <param name="createGameServerDto">The game server data to create.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>A success response indicating the game server was created.</returns>
    async Task<ApiResult> IGameServersApi.CreateGameServer(CreateGameServerDto createGameServerDto, CancellationToken cancellationToken)
    {
        var gameServer = createGameServerDto.ToEntity();

        var validationError = ValidateToggleDependencies(gameServer);
        if (validationError != null)
        {
            return new ApiResult(HttpStatusCode.BadRequest, new ApiResponse(new ApiError(ApiErrorCodes.ToggleDependencyViolation, validationError)));
        }

        context.GameServers.Add(gameServer);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await cacheInvalidator.InvalidateGameServerAsync(gameServer.GameServerId, cancellationToken).ConfigureAwait(false);
        await cacheInvalidator.InvalidateDashboardAsync(cancellationToken).ConfigureAwait(false);
        return new ApiResponse().ToApiResult(HttpStatusCode.Created);
    }

    /// <summary>
    /// Creates multiple game servers from a JSON array.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>A success response if the game servers were created; otherwise, a 400 Bad Request response.</returns>
    [HttpPost("game-servers")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateGameServers(CancellationToken cancellationToken = default)
    {
        var requestBody = await new StreamReader(Request.Body).ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        List<CreateGameServerDto>? createGameServerDtos;
        try
        {
            createGameServerDtos = JsonConvert.DeserializeObject<List<CreateGameServerDto>>(requestBody);
        }
        catch
        {
            return new ApiResponse(new ApiError(ApiErrorCodes.InvalidRequestBody, ApiErrorMessages.InvalidRequestBodyMessage))
                .ToBadRequestResult()
                .ToHttpResult();
        }

        if (createGameServerDtos == null || !createGameServerDtos.Any())
        {
            return new ApiResponse(new ApiError(ApiErrorCodes.RequestBodyNullOrEmpty, ApiErrorMessages.RequestBodyNullOrEmptyMessage))
                .ToBadRequestResult()
                .ToHttpResult();
        }

        var response = await ((IGameServersApi)this).CreateGameServers(createGameServerDtos, cancellationToken).ConfigureAwait(false);

        return response.ToHttpResult();
    }

    /// <summary>
    /// Creates multiple game servers.
    /// </summary>
    /// <param name="createGameServerDtos">The list of game server data to create.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>An API result indicating the game servers were created.</returns>
    async Task<ApiResult> IGameServersApi.CreateGameServers(List<CreateGameServerDto> createGameServerDtos, CancellationToken cancellationToken)
    {
        var gameServers = createGameServerDtos.Select(gs => gs.ToEntity()).ToList();

        foreach (var gameServer in gameServers)
        {
            var validationError = ValidateToggleDependencies(gameServer);
            if (validationError != null)
            {
                return new ApiResult(HttpStatusCode.BadRequest, new ApiResponse(new ApiError(ApiErrorCodes.ToggleDependencyViolation, validationError)));
            }
        }

        await context.GameServers.AddRangeAsync(gameServers, cancellationToken).ConfigureAwait(false);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        foreach (var gs in gameServers)
        {
            await cacheInvalidator.InvalidateGameServerAsync(gs.GameServerId, cancellationToken).ConfigureAwait(false);
        }
        await cacheInvalidator.InvalidateDashboardAsync(cancellationToken).ConfigureAwait(false);

        return new ApiResponse().ToApiResult();
    }

    /// <summary>
    /// Updates an existing game server.
    /// </summary>
    /// <param name="gameServerId">The unique identifier of the game server to update.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>A success response if the game server was updated; otherwise, a 400 Bad Request or 404 Not Found response.</returns>
    [HttpPatch("game-servers/{gameServerId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateGameServer(Guid gameServerId, CancellationToken cancellationToken = default)
    {
        var requestBody = await new StreamReader(Request.Body).ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        EditGameServerDto? editGameServerDto;
        try
        {
            editGameServerDto = JsonConvert.DeserializeObject<EditGameServerDto>(requestBody);
        }
        catch
        {
            return new ApiResponse(new ApiError(ApiErrorCodes.InvalidRequestBody, ApiErrorMessages.InvalidRequestBodyMessage))
                .ToBadRequestResult()
                .ToHttpResult();
        }

        if (editGameServerDto == null)
        {
            return new ApiResponse(new ApiError(ApiErrorCodes.RequestBodyNull, ApiErrorMessages.RequestBodyNullMessage))
                .ToBadRequestResult()
                .ToHttpResult();
        }

        if (editGameServerDto.GameServerId != gameServerId)
        {
            return new ApiResult(HttpStatusCode.BadRequest, new ApiResponse(new ApiError(ApiErrorCodes.RequestEntityMismatch, ApiErrorMessages.RequestEntityMismatchMessage))).ToHttpResult();
        }

        var response = await ((IGameServersApi)this).UpdateGameServer(editGameServerDto, cancellationToken).ConfigureAwait(false);

        return response.ToHttpResult();
    }

    /// <summary>
    /// Updates an existing game server.
    /// </summary>
    /// <param name="editGameServerDto">The game server data to update.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>An API result indicating the game server was updated if successful; otherwise, a 404 Not Found response.</returns>
    async Task<ApiResult> IGameServersApi.UpdateGameServer(EditGameServerDto editGameServerDto, CancellationToken cancellationToken)
    {
        var gameServer = await context.GameServers
            .FirstOrDefaultAsync(gs => gs.GameServerId == editGameServerDto.GameServerId, cancellationToken).ConfigureAwait(false);

        if (gameServer == null)
        {
            return new ApiResult(HttpStatusCode.NotFound);
        }

        editGameServerDto.ApplyTo(gameServer);

        ApplyToggleCascade(gameServer);
        var validationError = ValidateToggleDependencies(gameServer);
        if (validationError != null)
        {
            return new ApiResult(HttpStatusCode.BadRequest, new ApiResponse(new ApiError(ApiErrorCodes.ToggleDependencyViolation, validationError)));
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await cacheInvalidator.InvalidateGameServerAsync(gameServer.GameServerId, cancellationToken).ConfigureAwait(false);
        await cacheInvalidator.InvalidateDashboardAsync(cancellationToken).ConfigureAwait(false);
        return new ApiResponse().ToApiResult();
    }

    /// <summary>
    /// Deletes a game server by its unique identifier.
    /// </summary>
    /// <param name="gameServerId">The unique identifier of the game server to delete.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>A success response if the game server was deleted; otherwise, a 404 Not Found response.</returns>
    [HttpDelete("game-servers/{gameServerId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteGameServer(Guid gameServerId, CancellationToken cancellationToken = default)
    {
        var response = await ((IGameServersApi)this).DeleteGameServer(gameServerId, cancellationToken).ConfigureAwait(false);

        return response.ToHttpResult();
    }

    /// <summary>
    /// Updates the display order of game servers.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>A success response if the order was updated; otherwise, a 400 Bad Request response.</returns>
    [HttpPut("game-servers/order")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateGameServerOrder(CancellationToken cancellationToken = default)
    {
        var requestBody = await new StreamReader(Request.Body).ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        UpdateGameServerOrderDto? updateGameServerOrderDto;
        try
        {
            updateGameServerOrderDto = JsonConvert.DeserializeObject<UpdateGameServerOrderDto>(requestBody);
        }
        catch
        {
            return new ApiResponse(new ApiError(ApiErrorCodes.InvalidRequestBody, ApiErrorMessages.InvalidRequestBodyMessage))
                .ToBadRequestResult()
                .ToHttpResult();
        }

        if (updateGameServerOrderDto == null)
        {
            return new ApiResponse(new ApiError(ApiErrorCodes.RequestBodyNull, ApiErrorMessages.RequestBodyNullMessage))
                .ToBadRequestResult()
                .ToHttpResult();
        }

        var response = await ((IGameServersApi)this).UpdateGameServerOrder(updateGameServerOrderDto, cancellationToken).ConfigureAwait(false);

        return response.ToHttpResult();
    }

    /// <summary>
    /// Updates the display order of game servers.
    /// </summary>
    /// <param name="updateGameServerOrderDto">The ordered list of game server IDs.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>An API result indicating success; otherwise, a 400 Bad Request with validation errors.</returns>
    async Task<ApiResult> IGameServersApi.UpdateGameServerOrder(UpdateGameServerOrderDto updateGameServerOrderDto, CancellationToken cancellationToken)
    {
        var requestedIds = updateGameServerOrderDto.GameServerIds;

        if (requestedIds is null)
        {
            return new ApiResult(HttpStatusCode.BadRequest, new ApiResponse(new ApiError(ApiErrorCodes.InvalidRequest, "GameServerIds cannot be null")));
        }

        // Validate no duplicate IDs
        if (requestedIds.Distinct().Count() != requestedIds.Count)
        {
            return new ApiResult(HttpStatusCode.BadRequest, new ApiResponse(new ApiError(ApiErrorCodes.InvalidRequest, "Duplicate game server IDs in request")));
        }

        // Get all non-deleted game servers
        var allServers = await context.GameServers
            .Where(gs => !gs.Deleted)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var allServerIds = allServers.Select(gs => gs.GameServerId).ToHashSet();

        // Validate the request contains the complete set
        if (requestedIds.Count != allServerIds.Count)
        {
            return new ApiResult(HttpStatusCode.BadRequest, new ApiResponse(new ApiError(ApiErrorCodes.InvalidRequest, "Request must contain all non-deleted game server IDs")));
        }

        // Validate all requested IDs exist
        var missingIds = requestedIds.Where(id => !allServerIds.Contains(id)).ToList();
        if (missingIds.Count > 0)
        {
            return new ApiResult(HttpStatusCode.BadRequest, new ApiResponse(new ApiError(ApiErrorCodes.InvalidRequest, $"Game server IDs not found: {string.Join(", ", missingIds)}")));
        }

        // Build a lookup for quick access
        var serverLookup = allServers.ToDictionary(gs => gs.GameServerId);

        // Update positions based on list order
        for (var i = 0; i < requestedIds.Count; i++)
        {
            serverLookup[requestedIds[i]].ServerListPosition = i;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        foreach (var id in requestedIds)
        {
            await cacheInvalidator.InvalidateGameServerAsync(id, cancellationToken).ConfigureAwait(false);
        }
        await cacheInvalidator.InvalidateDashboardAsync(cancellationToken).ConfigureAwait(false);

        return new ApiResponse().ToApiResult();
    }

    /// <summary>
    /// Deletes a game server by its unique identifier.
    /// </summary>
    /// <param name="gameServerId">The unique identifier of the game server to delete.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the operation.</param>
    /// <returns>An API result indicating the game server was deleted if successful; otherwise, a 404 Not Found response.</returns>
    async Task<ApiResult> IGameServersApi.DeleteGameServer(Guid gameServerId, CancellationToken cancellationToken)
    {
        var gameServer = await context.GameServers
            .FirstOrDefaultAsync(gs => gs.GameServerId == gameServerId, cancellationToken).ConfigureAwait(false);

        if (gameServer == null)
        {
            return new ApiResult(HttpStatusCode.NotFound);
        }

        await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM [dbo].[GameServerEvents] WHERE [GameServerId] = {gameServer.GameServerId}", cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM [dbo].[GameServerStats] WHERE [GameServerId] = {gameServer.GameServerId}", cancellationToken).ConfigureAwait(false);

        gameServer.Deleted = true;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await cacheInvalidator.InvalidateGameServerAsync(gameServer.GameServerId, cancellationToken).ConfigureAwait(false);
        await cacheInvalidator.InvalidateDashboardAsync(cancellationToken).ConfigureAwait(false);
        return new ApiResponse().ToApiResult();
    }

    private static void ApplyToggleCascade(GameServer entity)
    {
        if (!IsFileTransportEnabled(entity))
        {
            entity.AgentEnabled = false;
            entity.BanFileSyncEnabled = false;
        }

        if (!entity.RconEnabled)
        {
            entity.AgentEnabled = false;
        }

        if (!entity.AgentEnabled)
        {
            entity.BanFileSyncEnabled = false;
        }
    }

    private static string? ValidateToggleDependencies(GameServer entity)
    {
        if (entity.GameType == (int)GameType.TeamSpeak3 &&
            (entity.AgentEnabled || entity.FileTransportEnabled || entity.FtpEnabled || entity.RconEnabled ||
             entity.BanFileSyncEnabled || entity.ServerListEnabled))
        {
            return "TeamSpeak servers do not support game agent, file transport, RCON, ban sync or game server-list features.";
        }

        if (entity.AgentEnabled && !IsFileTransportEnabled(entity))
        {
            return "AgentEnabled requires FileTransportEnabled to be true.";
        }

        if (entity.AgentEnabled && !entity.RconEnabled)
        {
            return "AgentEnabled requires RconEnabled to be true.";
        }

        if (entity.BanFileSyncEnabled && !IsFileTransportEnabled(entity))
        {
            return "BanFileSyncEnabled requires FileTransportEnabled to be true.";
        }

        if (entity.BanFileSyncEnabled && !entity.AgentEnabled)
        {
            return "BanFileSyncEnabled requires AgentEnabled to be true.";
        }

        return null;
    }

    private static bool IsFileTransportEnabled(GameServer entity)
    {
        return entity.FileTransportEnabled;
    }

    private IQueryable<GameServer> ApplyFilters(IQueryable<GameServer> query, GameType[]? gameTypes, Guid[]? gameServerIds, GameServerFilter? filter)
    {
        if (gameTypes?.Length > 0)
        {
            var gameTypeInts = gameTypes.Select(gt => gt.ToGameTypeInt()).ToArray();
            query = query.Where(gs => gameTypeInts.Contains(gs.GameType));
        }

        if (gameServerIds?.Length > 0)
        {
            query = query.Where(gs => gameServerIds.Contains(gs.GameServerId));
        }

        if (filter.HasValue)
        {
            query = filter.Value switch
            {
                GameServerFilter.AgentEnabled => query.Where(s => s.AgentEnabled),
                GameServerFilter.FileTransportEnabled => query.Where(s => s.FileTransportEnabled),
                GameServerFilter.FtpEnabled => query.Where(s => s.FileTransportEnabled && s.FileTransportType == (int)FileTransportType.Ftp),
                GameServerFilter.RconEnabled => query.Where(s => s.RconEnabled),
                GameServerFilter.BanFileSyncEnabled => query.Where(s => s.BanFileSyncEnabled),
                GameServerFilter.ServerListEnabled => query.Where(s => s.ServerListEnabled),
                _ => query
            };
        }

        return query;
    }

    private IQueryable<GameServer> ApplyOrderingAndPagination(IQueryable<GameServer> query, int skipEntries, int takeEntries, GameServerOrder? order)
    {
        // Apply ordering
        var orderedQuery = order switch
        {
            GameServerOrder.ServerListPosition => query.OrderBy(gs => gs.ServerListPosition),
            GameServerOrder.GameType => query.OrderBy(gs => gs.GameType),
            _ => query
        };

        return orderedQuery.Skip(skipEntries).Take(takeEntries);
    }
}

