using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Voice;

namespace XtremeIdiots.Portal.Settings.Contracts.V1.Tests;

public sealed class TeamSpeakQuerySettingsTests
{
    [Fact]
    public void RequiresPinnedQueryEndpointCredentialsAndDistinctVoiceAddress()
    {
        var validator = new TeamSpeakQuerySettingsValidator();
        var document = ValidDocument();
        Assert.True(validator.Validate(document).IsValid);
        document.HostKeyFingerprint = null;
        Assert.False(validator.Validate(document).IsValid);
        document.HostKeyFingerprint = ValidDocument().HostKeyFingerprint;
        document.Port = 0;
        Assert.False(validator.Validate(document).IsValid);
        document.Port = 10022;
        document.SchemaVersion = 2;
        Assert.False(validator.Validate(document).IsValid);
    }

    [Theory]
    [InlineData("SHA256:")]
    [InlineData("SHA256:test")]
    [InlineData("SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA!")]
    [InlineData("sha256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void RejectsInvalidFingerprintEncoding(string fingerprint)
    {
        var document = ValidDocument();
        document.HostKeyFingerprint = fingerprint;
        Assert.False(new TeamSpeakQuerySettingsValidator().Validate(document).IsValid);
    }

    [Theory]
    [InlineData(31)]
    [InlineData(33)]
    public void RejectsDigestsThatAreNot32Bytes(int bytes)
    {
        var document = ValidDocument();
        document.HostKeyFingerprint = "SHA256:" + Convert.ToBase64String(new byte[bytes]).TrimEnd('=');
        Assert.False(new TeamSpeakQuerySettingsValidator().Validate(document).IsValid);
    }

    private static TeamSpeakQuerySettingsDocument ValidDocument() => new()
    {
        Hostname = "query.example.test",
        Username = "query-user",
        Password = "test-password",
        HostKeyFingerprint = "SHA256:" + Convert.ToBase64String(new byte[32]).TrimEnd('='),
        PublicHostname = "voice.example.test",
        VirtualServerId = 3
    };
}
