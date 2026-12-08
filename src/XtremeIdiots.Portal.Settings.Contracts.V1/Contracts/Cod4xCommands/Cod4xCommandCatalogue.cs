namespace XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Cod4xCommands;

public enum Cod4xCommandProvider
{
    Native,
    XiPlugin,
    ExternalUnverified
}

/// <summary>
/// Command metadata, not effective configuration. Registration power and recommended policy
/// are distinct; a null description means behavior has not been verified.
/// </summary>
public sealed record Cod4xCommandDefinition(
    string Name,
    IReadOnlyList<string> Aliases,
    Cod4xCommandProvider Provider,
    string? Description,
    int? RegistrationMinPower,
    int RecommendedMinPower,
    int MaximumConfigurableMinPower = Cod4xCommandSettingsConstants.MaxPower,
    int? ObservedMinPower = null);

/// <summary>
/// Shared CoD4x command catalogue. Native registration defaults retain the historical
/// settings contract; recommendations are staged policy, not a settings migration.
/// </summary>
public static class Cod4xCommandCatalogueV1
{
    public static IReadOnlyList<Cod4xCommandDefinition> Commands { get; } = Array.AsReadOnly<Cod4xCommandDefinition>(
    [
        Native("cmdlist", 1, 1, "List commands."),
        Native("systeminfo", 1, 70, "Display system information."),
        Native("serverinfo", 1, 1, "Display server information."),
        Native("ministatus", 1, 1, "Display compact server status.", maximumPower: 1),
        Native("ChangePassword", 10, 98, "Change the caller's admin password.", ["authChangePassword"]),
        Native("kick", 35, 20, "Kick a player.", ["kickid", "clientkick", "onlykick"]),
        Native("getmodules", 45, 70, "List loaded modules."),
        Native("getss", 45, 50, "Request a player screenshot."),
        Native("map_restart", 50, 50, "Restart the current map."),
        Native("tempban", 50, 50, "Temporarily ban a player."),
        Native("dumpuser", 50, 50, "Display a player's user information."),
        Native("record", 50, 50, "Start recording a player demo."),
        Native("map", 60, 50, "Change the map."),
        Native("undercover", 60, 50, "Control undercover administration."),
        Native("say", 70, 50, "Send a public chat message.", ["consay"]),
        Native("screensay", 70, 50, "Send a public screen message."),
        Native("tell", 70, 50, "Send a private chat message.", ["contell"]),
        Native("screentell", 70, 50, "Send a private screen message."),
        Native("stoprecord", 70, 50, "Stop recording a player demo."),
        Native("gametype", 80, 70, "Change the game type."),
        Native("unban", 80, 98, "Remove a ban.", ["unbanUser"]),
        Native("permban", 80, 50, "Permanently ban a player.", ["banUser", "banClient"]),
        Native("AdminListAdmins", 80, 70, "List administrators.", ["authListAdmins"]),
        Native("AdminListCommands", 95, 20, "List command powers.", ["cmdpowerlist"]),
        Native("AdminRemoveAdmin", 95, 98, "Remove an administrator.", ["authUnsetAdmin"]),
        Native("AdminAddAdmin", 95, 98, "Add an administrator.", ["authSetAdmin", "AdminAddAdminWithPassword"]),
        Native("AdminChangePassword", 95, 98, "Change an administrator's password."),
        Native("exec", 98, 98, "Execute a configuration file."),
        Native("set", 98, 98, "Set a console variable."),
        Native("cvarlist", 98, 98, "List console variables."),
        Native("AdminChangeCommandPower", 98, 98, "Change a command's minimum power.", ["setCmdMinPower"]),
        Plugin("dumpbanlist", 30, 30, "Display ban diagnostics including identifiers and reasons."),
        Plugin("dumpportalbanlist", 30, 30, "Display Portal ban diagnostics including identifiers and reasons."),
        Plugin("portalpluginhealth", null, 70, "Display XI Portal plugin health diagnostics."),
        Plugin("portalpluginloglevel", null, 98, "Control XI Portal plugin logging verbosity."),
        new("rotation", Array.Empty<string>(), Cod4xCommandProvider.ExternalUnverified, null, null, 1, ObservedMinPower: 1),
        new("nextmap", Array.Empty<string>(), Cod4xCommandProvider.ExternalUnverified, null, null, 1, ObservedMinPower: 1)
    ]);

    /// <summary>Finds a canonical command or historical alias, ignoring case.</summary>
    public static Cod4xCommandDefinition? Find(string? name) =>
        Commands.FirstOrDefault(command =>
            string.Equals(command.Name, name, StringComparison.OrdinalIgnoreCase) ||
            command.Aliases.Contains(name, StringComparer.OrdinalIgnoreCase));

    private static Cod4xCommandDefinition Native(
        string name, int registrationPower, int recommendedPower, string description,
        string[]? aliases = null, int maximumPower = Cod4xCommandSettingsConstants.MaxPower) =>
        new(name, Array.AsReadOnly(aliases ?? []), Cod4xCommandProvider.Native, description,
            registrationPower, recommendedPower, maximumPower);

    private static Cod4xCommandDefinition Plugin(string name, int? registrationPower, int recommendedPower, string description) =>
        new(name, Array.Empty<string>(), Cod4xCommandProvider.XiPlugin, description, registrationPower, recommendedPower);
}
