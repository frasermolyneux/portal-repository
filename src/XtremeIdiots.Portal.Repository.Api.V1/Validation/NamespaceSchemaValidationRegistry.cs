using System.Text.Json;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Agent;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.BanFiles;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Broadcasts;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.ChatCommands;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Cod4xCommands;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Cod4xPlugin;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Cod4xPower;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Events;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.FileTransport;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Moderation;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Rcon;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Screenshots;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.ServerList;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Shared;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.SiegeMode;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.VpnProtection;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.WelcomeMessages;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Voice;

namespace XtremeIdiots.Portal.Repository.Api.V1.Validation;

internal static class NamespaceSchemaValidationRegistry
{
    private const string ServerListNamespaceAlias = "serverList";

    private static readonly JsonSerializerOptions JsonSerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private static readonly IReadOnlyDictionary<string, Func<string, SettingsValidationResult>> Validators =
        new Dictionary<string, Func<string, SettingsValidationResult>>(StringComparer.OrdinalIgnoreCase)
        {
            [TeamSpeakQuerySettingsConstants.Namespace] = configuration =>
                new TeamSpeakQuerySettingsValidator().Validate(Deserialize<TeamSpeakQuerySettingsDocument>(configuration)),
            [AgentSettingsConstants.Namespace] = configuration =>
                new AgentSettingsValidator().Validate(Deserialize<AgentSettingsDocument>(configuration)),
            [FtpSettingsConstants.Namespace] = configuration =>
                new FtpSettingsValidator().Validate(Deserialize<FtpSettingsDocument>(configuration)),
            [SftpSettingsConstants.Namespace] = configuration =>
                new SftpSettingsValidator().Validate(Deserialize<SftpSettingsDocument>(configuration)),
            [RconSettingsConstants.Namespace] = configuration =>
                new RconSettingsValidator().Validate(Deserialize<RconSettingsDocument>(configuration)),
            [ScreenshotSettingsConstants.Namespace] = configuration =>
                new ScreenshotSettingsValidator().Validate(Deserialize<ScreenshotSettingsDocument>(configuration)),
            [BanFileSettingsConstants.Namespace] = configuration =>
                new BanFileSettingsValidator().Validate(Deserialize<BanFileSettingsDocument>(configuration)),
            [ServerListSettingsConstants.Namespace] = configuration =>
                new ServerListSettingsValidator().Validate(Deserialize<ServerListSettingsDocument>(configuration)),
            [ModerationSettingsConstants.Namespace] = configuration =>
                new ModerationSettingsValidator().Validate(Deserialize<ModerationSettingsDocument>(configuration)),
            [ChatModerationRulesConstants.Namespace] = configuration =>
                new ChatModerationRulesValidator().Validate(Deserialize<ChatModerationRulesDocument>(configuration)),
            [EventSettingsConstants.Namespace] = configuration =>
                new EventSettingsValidator().Validate(Deserialize<EventSettingsDocument>(configuration)),
            [BroadcastSettingsConstants.Namespace] = configuration =>
                new BroadcastSettingsValidator().Validate(Deserialize<BroadcastSettingsDocument>(configuration)),
            [ChatCommandSettingsConstants.Namespace] = configuration =>
                new ChatCommandSettingsValidator().Validate(Deserialize<ChatCommandSettingsDocument>(configuration)),
            [WelcomeRulesSettingsConstants.Namespace] = configuration =>
                new WelcomeRulesSettingsValidator().Validate(Deserialize<WelcomeRulesSettingsDocument>(configuration)),
            [VpnProtectionSettingsConstants.Namespace] = configuration =>
                new VpnProtectionSettingsValidator().Validate(Deserialize<VpnProtectionSettingsDocument>(configuration)),
            [SiegeModeSettingsConstants.Namespace] = configuration =>
                new SiegeModeSettingsValidator().Validate(Deserialize<SiegeModeSettingsDocument>(configuration)),
            [Cod4xPluginSettingsConstants.Namespace] = configuration =>
                new Cod4xPluginSettingsValidator().Validate(Deserialize<Cod4xPluginSettingsDocument>(configuration)),
            [Cod4xPowerSettingsConstants.Namespace] = configuration =>
                new Cod4xPowerSettingsValidator().Validate(Deserialize<Cod4xPowerSettingsDocument>(configuration)),
            [Cod4xCommandSettingsConstants.Namespace] = configuration =>
                new Cod4xCommandSettingsValidator().Validate(Deserialize<Cod4xCommandSettingsDocument>(configuration))
        };

    public static bool TryValidate(string ns, string configuration, bool serverOverride = false)
    {
        if (string.IsNullOrWhiteSpace(ns) || !string.Equals(ns, ns.Trim(), StringComparison.Ordinal))
        {
            return false;
        }
        var normalizedNamespace = NormalizeNamespace(ns);

        try
        {
            if (string.Equals(normalizedNamespace, ChatModerationRulesConstants.Namespace, StringComparison.OrdinalIgnoreCase))
            {
                using var chatJson = JsonDocument.Parse(configuration);
                if (chatJson.RootElement.ValueKind != JsonValueKind.Object ||
                    !chatJson.RootElement.EnumerateObject().Any(item =>
                        item.Name.Equals("featureId", StringComparison.OrdinalIgnoreCase) &&
                        item.Value.ValueKind == JsonValueKind.String &&
                        item.Value.GetString() == ChatModerationRulesConstants.FeatureId))
                {
                    return false;
                }
                var chatValidator = new ChatModerationRulesValidator();
                return serverOverride
                    ? chatValidator.ValidateServerOverride(Deserialize<ChatModerationRulesServerDocument>(configuration)).IsValid
                    : chatValidator.Validate(Deserialize<ChatModerationRulesDocument>(configuration)).IsValid;
            }
            if (string.Equals(normalizedNamespace, WelcomeRulesSettingsConstants.Namespace, StringComparison.OrdinalIgnoreCase))
            {
                using var welcomeJson = JsonDocument.Parse(configuration);
                if (welcomeJson.RootElement.ValueKind != JsonValueKind.Object ||
                    !welcomeJson.RootElement.EnumerateObject().Any(item =>
                        item.Name.Equals("featureId", StringComparison.OrdinalIgnoreCase) &&
                        item.Value.ValueKind == JsonValueKind.String &&
                        item.Value.GetString() == WelcomeRulesSettingsConstants.FeatureId))
                {
                    return false;
                }
                var welcomeValidator = new WelcomeRulesSettingsValidator();
                return serverOverride
                    ? welcomeValidator.ValidateServerOverride(Deserialize<WelcomeRulesServerSettingsDocument>(configuration)).IsValid
                    : welcomeValidator.Validate(Deserialize<WelcomeRulesSettingsDocument>(configuration)).IsValid;
            }
            if (string.Equals(normalizedNamespace, VpnProtectionSettingsConstants.Namespace, StringComparison.OrdinalIgnoreCase))
            {
                var vpnValidator = new VpnProtectionSettingsValidator();
                return serverOverride
                    ? vpnValidator.ValidateServerOverride(Deserialize<VpnProtectionServerSettingsDocument>(configuration)).IsValid
                    : vpnValidator.Validate(Deserialize<VpnProtectionSettingsDocument>(configuration)).IsValid;
            }
            if (string.Equals(normalizedNamespace, SiegeModeSettingsConstants.Namespace, StringComparison.OrdinalIgnoreCase))
            {
                var siegeValidator = new SiegeModeSettingsValidator();
                return serverOverride
                    ? siegeValidator.ValidateServerOverride(Deserialize<SiegeModeServerSettingsOverrideDocument>(configuration)).IsValid
                    : siegeValidator.Validate(Deserialize<SiegeModeSettingsDocument>(configuration)).IsValid;
            }

            if (!Validators.TryGetValue(normalizedNamespace, out var validator))
            {
                return true;
            }

            using var document = JsonDocument.Parse(configuration);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var validation = validator(configuration);
            return validation.IsValid;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static bool IsKnownNamespace(string ns)
    {
        return Validators.ContainsKey(NormalizeNamespace(ns));
    }

    public static string NormalizeNamespace(string ns)
    {
        if (string.Equals(ns, ServerListNamespaceAlias, StringComparison.OrdinalIgnoreCase))
        {
            return ServerListSettingsConstants.Namespace;
        }

        return ns;
    }

    private static TDocument? Deserialize<TDocument>(string configuration)
    {
        return JsonSerializer.Deserialize<TDocument>(configuration, JsonSerializerOptions);
    }
}
