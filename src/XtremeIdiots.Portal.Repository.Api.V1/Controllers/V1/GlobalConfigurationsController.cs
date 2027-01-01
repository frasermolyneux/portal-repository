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
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Configurations;
using XtremeIdiots.Portal.Repository.Api.V1.Mapping;
using XtremeIdiots.Portal.Repository.Api.V1.Services;
using XtremeIdiots.Portal.Repository.Api.V1.Services.Caching;
using XtremeIdiots.Portal.Repository.Api.V1.Validation;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.FileTransport;
using ServerListContractConstants = XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.ServerList.ServerListSettingsConstants;

namespace XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;

[ApiController]
[Authorize(Roles = "ServiceAccount")]
[ApiVersion(ApiVersions.V1)]
[Route("v{version:apiVersion}")]
public class GlobalConfigurationsController : ControllerBase, IGlobalConfigurationsApi
{
    private const string LegacyServerListNamespace = "serverList";
    private const string LegacyWelcomeMessagesNamespace = "welcomeMessages";
    private static readonly string CanonicalServerListNamespaceLower = ServerListContractConstants.Namespace.ToLowerInvariant();
    private static readonly string LegacyServerListNamespaceLower = LegacyServerListNamespace.ToLowerInvariant();

    private readonly PortalDbContext context;
    private readonly IConfigurationReadService configurationReadService;
    private readonly IRepositoryCacheInvalidator cacheInvalidator;

    public GlobalConfigurationsController(
        PortalDbContext context,
        IConfigurationReadService configurationReadService,
        IRepositoryCacheInvalidator cacheInvalidator)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(configurationReadService);
        ArgumentNullException.ThrowIfNull(cacheInvalidator);
        this.context = context;
        this.configurationReadService = configurationReadService;
        this.cacheInvalidator = cacheInvalidator;
    }

    [HttpGet("configurations")]
    [ProducesResponseType<CollectionModel<ConfigurationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConfigurations(CancellationToken cancellationToken = default)
    {
        var response = await ((IGlobalConfigurationsApi)this).GetConfigurations(cancellationToken).ConfigureAwait(false);
        return response.ToHttpResult();
    }

    async Task<ApiResult<CollectionModel<ConfigurationDto>>> IGlobalConfigurationsApi.GetConfigurations(CancellationToken cancellationToken)
    {
        return await configurationReadService.GetGlobalConfigurationsAsync(cancellationToken).ConfigureAwait(false);
    }

    [HttpGet("configurations/{ns}")]
    [ProducesResponseType<ConfigurationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetConfiguration(string ns, CancellationToken cancellationToken = default)
    {
        var response = await ((IGlobalConfigurationsApi)this).GetConfiguration(ns, cancellationToken).ConfigureAwait(false);
        return response.ToHttpResult();
    }

    async Task<ApiResult<ConfigurationDto>> IGlobalConfigurationsApi.GetConfiguration(string ns, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(ns) || ns.Length > 128)
        {
            return new ApiResult<ConfigurationDto>(HttpStatusCode.BadRequest);
        }

        return await configurationReadService.GetGlobalConfigurationAsync(ns, cancellationToken).ConfigureAwait(false);
    }

    [HttpPut("configurations/{ns}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpsertConfiguration(string ns, CancellationToken cancellationToken = default)
    {
        var requestBody = await new StreamReader(Request.Body).ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        UpsertConfigurationDto? dto;
        try
        {
            dto = JsonConvert.DeserializeObject<UpsertConfigurationDto>(requestBody);
        }
        catch
        {
            return new ApiResponse(new ApiError(ApiErrorCodes.InvalidRequestBody, ApiErrorMessages.InvalidRequestBodyMessage))
                .ToBadRequestResult()
                .ToHttpResult();
        }

        if (dto == null)
        {
            return new ApiResponse(new ApiError(ApiErrorCodes.RequestBodyNull, ApiErrorMessages.RequestBodyNullMessage))
                .ToBadRequestResult()
                .ToHttpResult();
        }

        var response = await ((IGlobalConfigurationsApi)this).UpsertConfiguration(ns, dto, cancellationToken).ConfigureAwait(false);
        return response.ToHttpResult();
    }

    async Task<ApiResult> IGlobalConfigurationsApi.UpsertConfiguration(string ns, UpsertConfigurationDto dto, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(ns) || ns.Length > 128)
        {
            return new ApiResult(HttpStatusCode.BadRequest);
        }

        ns = NamespaceSchemaValidationRegistry.NormalizeNamespace(ns);

        if (string.Equals(ns, FtpSettingsConstants.Namespace, StringComparison.OrdinalIgnoreCase)
            || string.Equals(ns, SftpSettingsConstants.Namespace, StringComparison.OrdinalIgnoreCase)
            || string.Equals(ns, Settings.Contracts.V1.Contracts.Voice.TeamSpeakQuerySettingsConstants.Namespace, StringComparison.OrdinalIgnoreCase))
        {
            return new ApiResult(HttpStatusCode.BadRequest);
        }

        if (!NamespaceSchemaValidationRegistry.IsKnownNamespace(ns)
            && !string.Equals(ns, LegacyWelcomeMessagesNamespace, StringComparison.OrdinalIgnoreCase))
        {
            return new ApiResult(HttpStatusCode.BadRequest);
        }

        if (string.IsNullOrWhiteSpace(dto.Configuration))
        {
            return new ApiResult(HttpStatusCode.BadRequest);
        }

        try { Newtonsoft.Json.Linq.JToken.Parse(dto.Configuration); }
        catch { return new ApiResult(HttpStatusCode.BadRequest); }

        if (!NamespaceSchemaValidationRegistry.TryValidate(ns, dto.Configuration))
        {
            return new ApiResult(HttpStatusCode.BadRequest);
        }

        var isServerListNamespace = string.Equals(ns, ServerListContractConstants.Namespace, StringComparison.OrdinalIgnoreCase);

        if (isServerListNamespace)
        {
            var allRows = await context.GlobalConfigurations
                .Where(c =>
                    c.Namespace.ToLower() == CanonicalServerListNamespaceLower ||
                    c.Namespace.ToLower() == LegacyServerListNamespaceLower)
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            var canonical = allRows.FirstOrDefault(c => string.Equals(c.Namespace, ServerListContractConstants.Namespace, StringComparison.Ordinal));
            if (canonical is null)
            {
                if (allRows.Count != 0)
                {
                    context.GlobalConfigurations.RemoveRange(allRows);
                }

                canonical = new GlobalConfiguration { Namespace = ns };
                context.GlobalConfigurations.Add(canonical);
            }
            else
            {
                var duplicates = allRows.Where(c => c != canonical).ToList();
                if (duplicates.Count != 0)
                {
                    context.GlobalConfigurations.RemoveRange(duplicates);
                }
            }

            canonical.Configuration = dto.Configuration;
            canonical.LastModifiedUtc = DateTime.UtcNow;
        }
        else
        {
            var existing = await context.GlobalConfigurations
                .FirstOrDefaultAsync(c => c.Namespace == ns, cancellationToken).ConfigureAwait(false);

            if (existing != null)
            {
                existing.Configuration = dto.Configuration;
                existing.LastModifiedUtc = DateTime.UtcNow;
            }
            else
            {
                context.GlobalConfigurations.Add(new GlobalConfiguration
                {
                    Namespace = ns,
                    Configuration = dto.Configuration,
                    LastModifiedUtc = DateTime.UtcNow
                });
            }
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await cacheInvalidator.InvalidateGlobalNamespaceAsync(ns, cancellationToken).ConfigureAwait(false);
        return new ApiResponse().ToApiResult();
    }

    [HttpDelete("configurations/{ns}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteConfiguration(string ns, CancellationToken cancellationToken = default)
    {
        var response = await ((IGlobalConfigurationsApi)this).DeleteConfiguration(ns, cancellationToken).ConfigureAwait(false);
        return response.ToHttpResult();
    }

    async Task<ApiResult> IGlobalConfigurationsApi.DeleteConfiguration(string ns, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(ns) || ns.Length > 128)
        {
            return new ApiResult(HttpStatusCode.BadRequest);
        }

        ns = NamespaceSchemaValidationRegistry.NormalizeNamespace(ns);

        var isServerListNamespace = string.Equals(ns, ServerListContractConstants.Namespace, StringComparison.OrdinalIgnoreCase);

        if (isServerListNamespace)
        {
            var configs = await context.GlobalConfigurations
                .Where(c =>
                    c.Namespace.ToLower() == CanonicalServerListNamespaceLower ||
                    c.Namespace.ToLower() == LegacyServerListNamespaceLower)
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            if (configs.Count == 0)
            {
                return new ApiResult(HttpStatusCode.NotFound);
            }

            context.GlobalConfigurations.RemoveRange(configs);
        }
        else
        {
            var config = await context.GlobalConfigurations
                .FirstOrDefaultAsync(c => c.Namespace == ns, cancellationToken).ConfigureAwait(false);

            if (config == null)
            {
                return new ApiResult(HttpStatusCode.NotFound);
            }

            context.GlobalConfigurations.Remove(config);
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await cacheInvalidator.InvalidateGlobalNamespaceAsync(ns, cancellationToken).ConfigureAwait(false);
        return new ApiResponse().ToApiResult();
    }
}
