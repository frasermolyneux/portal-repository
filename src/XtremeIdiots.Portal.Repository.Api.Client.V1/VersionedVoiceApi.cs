using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;

namespace XtremeIdiots.Portal.Repository.Api.Client.V1;

public interface IVersionedVoiceApi
{
    IVoiceApi V1 { get; }
}

public sealed class VersionedVoiceApi(IVoiceApi v1) : IVersionedVoiceApi
{
    public IVoiceApi V1 { get; } = v1;
}
