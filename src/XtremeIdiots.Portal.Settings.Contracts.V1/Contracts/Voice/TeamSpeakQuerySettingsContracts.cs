using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Shared;

namespace XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Voice;

public static class TeamSpeakQuerySettingsConstants
{
    public const string Namespace = "teamspeak-query";
    public const int SchemaVersion = 1;
}

public sealed class TeamSpeakQuerySettingsDocument
{
    public int SchemaVersion { get; set; } = 1;
    public string? Hostname { get; set; }
    public int Port { get; set; } = 10022;
    public int VirtualServerId { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? HostKeyFingerprint { get; set; }
    public string? PublicHostname { get; set; }
    public int VoicePort { get; set; } = 9987;
}

public sealed class TeamSpeakQuerySettingsValidator
{
    public SettingsValidationResult Validate(TeamSpeakQuerySettingsDocument? document)
    {
        var result = new SettingsValidationResult();
        if (document is null || document.SchemaVersion != 1)
        {
            result.Errors.Add("A TeamSpeak query schemaVersion 1 document is required.");
            return result;
        }
        if (string.IsNullOrWhiteSpace(document.Hostname) || string.IsNullOrWhiteSpace(document.Username) ||
            string.IsNullOrWhiteSpace(document.Password) || string.IsNullOrWhiteSpace(document.HostKeyFingerprint) ||
            !ValidHostKeyFingerprint(document.HostKeyFingerprint))
        {
            result.Errors.Add("Hostname, username, password and a pinned SHA256 SSH host key fingerprint are required.");
        }
        if (document.Port is < 1 or > 65535 || document.VoicePort is < 1 or > 65535 || document.VirtualServerId < 1 ||
            string.IsNullOrWhiteSpace(document.PublicHostname))
        {
            result.Errors.Add("Valid query and voice ports, a positive virtualServerId and publicHostname are required.");
        }
        return result;
    }

    private static bool ValidHostKeyFingerprint(string fingerprint)
    {
        const string prefix = "SHA256:";
        if (!fingerprint.StartsWith(prefix, StringComparison.Ordinal) || fingerprint.Length != prefix.Length + 43)
        {
            return false;
        }
        var encoded = fingerprint[prefix.Length..];
        Span<byte> digest = stackalloc byte[32];
        return Convert.TryFromBase64String(encoded + "=", digest, out var written) && written == digest.Length &&
            Convert.ToBase64String(digest).TrimEnd('=') == encoded;
    }
}
