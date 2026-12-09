using System.Text.Json;
using System.Text.Json.Serialization;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Shared;

namespace XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Cod4xCommands;

public static class Cod4xCommandSettingsConstants
{
    public const string Namespace = "cod4xCommands";
    public const int SchemaVersion = SchemaVersionSupport.CurrentSchemaVersion;

    public const int MinPower = 1;
    public const int MaxPower = 100;

    // Compatibility view: native registration defaults, not recommended policy.
    public static IReadOnlyDictionary<string, int> BuiltInCommandMinPowerDefaults { get; } =
        Cod4xCommandCatalogueV1.Commands
            .Where(command => command.Provider == Cod4xCommandProvider.Native)
            .ToDictionary(command => command.Name, command => command.RegistrationMinPower!.Value, StringComparer.OrdinalIgnoreCase);

    // Built-in aliases/legacy names surfaced in CoD4x command translation flow.
    public static IReadOnlyDictionary<string, string> BuiltInCommandAliases { get; } =
        Cod4xCommandCatalogueV1.Commands
            .SelectMany(command => command.Aliases.Select(alias => (Alias: alias, command.Name)))
            .ToDictionary(item => item.Alias, item => item.Name, StringComparer.OrdinalIgnoreCase);
}

public sealed class Cod4xCommandSettingsDocument
{
    public int SchemaVersion { get; set; } = Cod4xCommandSettingsConstants.SchemaVersion;

    // Global namespace-level feature switch. Server-level null means inherit global.
    public bool? Enabled { get; set; }

    // Command-specific desired state (per-server override -> global -> built-in defaults).
    public Dictionary<string, Cod4xCommandSettingsEntry> Commands { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class Cod4xCommandSettingsEntry
{
    public bool? Enabled { get; set; }

    public int? MinPower { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class Cod4xCommandSettingsValidator
{
    public SettingsValidationResult Validate(Cod4xCommandSettingsDocument? document)
    {
        var result = new SettingsValidationResult();
        if (document is null)
        {
            return result;
        }

        if (!SchemaVersionSupport.IsSupported(document.SchemaVersion))
        {
            result.Errors.Add($"Unsupported schemaVersion '{document.SchemaVersion}' for namespace '{Cod4xCommandSettingsConstants.Namespace}'.");
            return result;
        }

        if (document.Commands is null)
        {
            result.Errors.Add("commands must be an object when provided.");
            return result;
        }

        foreach (var (commandName, settings) in document.Commands)
        {
            if (string.IsNullOrWhiteSpace(commandName))
            {
                result.Errors.Add("commands keys must be non-empty.");
                continue;
            }

            if (!string.Equals(commandName, commandName.Trim(), StringComparison.Ordinal))
            {
                result.Errors.Add($"commands key '{commandName}' cannot contain leading or trailing whitespace.");
                continue;
            }

            if (settings is null)
            {
                result.Errors.Add($"commands['{commandName}'] must be an object.");
                continue;
            }

            if (settings.MinPower.HasValue &&
                settings.MinPower.Value is < Cod4xCommandSettingsConstants.MinPower or > Cod4xCommandSettingsConstants.MaxPower)
            {
                result.Errors.Add($"commands['{commandName}'].minPower must be between {Cod4xCommandSettingsConstants.MinPower} and {Cod4xCommandSettingsConstants.MaxPower} when provided.");
            }
        }

        return result;
    }
}
