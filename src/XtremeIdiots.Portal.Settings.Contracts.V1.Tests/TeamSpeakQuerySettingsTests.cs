using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Voice;

namespace XtremeIdiots.Portal.Settings.Contracts.V1.Tests;

public sealed class TeamSpeakQuerySettingsTests
{
    [Fact]
    public void RequiresPinnedQueryEndpointCredentialsAndDistinctVoiceAddress()
    {
        var validator = new TeamSpeakQuerySettingsValidator();
        var document = new TeamSpeakQuerySettingsDocument
        {
            Hostname = "query.example.test",
            Username = "query-user",
            Password = "test-password",
            HostKeyFingerprint = "SHA256:test",
            PublicHostname = "voice.example.test",
            VirtualServerId = 3
        };
        Assert.True(validator.Validate(document).IsValid);
        document.HostKeyFingerprint = null;
        Assert.False(validator.Validate(document).IsValid);
        document.HostKeyFingerprint = "SHA256:test";
        document.Port = 0;
        Assert.False(validator.Validate(document).IsValid);
        document.Port = 10022;
        document.SchemaVersion = 2;
        Assert.False(validator.Validate(document).IsValid);
    }
}
