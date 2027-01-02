namespace XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Voice;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<VoiceObservationStatus>))]
[Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
public enum VoiceObservationStatus { Complete = 0, Partial = 1, Unreachable = 2, QueryFailed = 3 }
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<VoiceSnapshotState>))]
[Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
public enum VoiceSnapshotState { Unknown = 0, Online = 1, Stale = 2, Offline = 3 }
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<VoiceSessionEndReason>))]
[Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
public enum VoiceSessionEndReason { MissingFromCompleteObservation = 0, ConnectionChanged = 1, ObservationGap = 2 }

/// <summary>Collector-only input. Never expose this contract from a public endpoint.</summary>
public sealed record VoiceObservationDto
{
    public int SchemaVersion { get; init; } = 1;
    public DateTime ObservedUtc { get; init; }
    public VoiceObservationStatus Status { get; init; }
    public IReadOnlyList<VoiceChannelDto> Channels { get; init; } = [];
    public IReadOnlyList<VoiceObservedMemberDto> Members { get; init; } = [];
}

public sealed record VoiceObservedMemberDto
{
    public string UniqueIdentifier { get; init; } = "";
    /// <summary>Stable for one connection, different after reconnect; not the recyclable clid alone.</summary>
    public string ConnectionKey { get; init; } = "";
    public long ChannelId { get; init; }
    public int Order { get; init; }
    public string Nickname { get; init; } = "";
    public bool IsQueryClient { get; init; }
    public string? CountryCode { get; init; }
    public string? CountryName { get; init; }
    public IReadOnlyList<long> ServerGroupIds { get; init; } = [];
    public long? ChannelGroupId { get; init; }
}

public sealed record VoiceChannelDto
{
    public long ChannelId { get; init; }
    public long? ParentChannelId { get; init; }
    /// <summary>Collector-resolved sibling ordinal; TeamSpeak channel_order is a predecessor ID.</summary>
    public int Order { get; init; }
    public string Name { get; init; } = "";
    public bool IsSpacer { get; init; }
    public bool PasswordProtected { get; init; }
    public string? Topic { get; init; }
    public string? Description { get; init; }
    public string? Kind { get; init; }
    public bool IsDefault { get; init; }
    public int? MaxClients { get; init; }
    public int? NeededJoinPower { get; init; }
    public int? NeededSubscribePower { get; init; }
    public int? NeededTalkPower { get; init; }
    public int? Codec { get; init; }
    /// <summary>Custom icon ID (the CRC32 of the image). On reads it is present only when the image is stored.</summary>
    public long? IconId { get; init; }
}

/// <summary>A PNG, JPEG or GIF channel icon of at most 64 KiB and 128x128 pixels.</summary>
public sealed record VoiceIconDto
{
    /// <summary>Set by the repository from the image signature; ignored on upload.</summary>
    public string ContentType { get; init; } = "";
    public byte[] Content { get; init; } = [];
}

public sealed record VoiceMemberDto
{
    public Guid VoiceIdentityId { get; init; }
    public long ChannelId { get; init; }
    public int Order { get; init; }
    public string Nickname { get; init; } = "";
    public string? CountryCode { get; init; }
    public string? CountryName { get; init; }
    public IReadOnlyList<long> ServerGroupIds { get; init; } = [];
    public long? ChannelGroupId { get; init; }
}

/// <summary>Privileged last-good tree. Metadata and identities are not a public projection.</summary>
public sealed record VoiceSnapshotDto
{
    public int SchemaVersion { get; init; } = 1;
    public Guid ServerId { get; init; }
    public long Revision { get; init; }
    public DateTime? ObservedUtc { get; init; }
    public DateTime? LastAttemptUtc { get; init; }
    public DateTime? GapSinceUtc { get; init; }
    public VoiceSnapshotState State { get; init; }
    public IReadOnlyList<VoiceChannelDto> Channels { get; init; } = [];
    public IReadOnlyList<VoiceMemberDto> Members { get; init; } = [];
    /// <summary>Observed icon IDs with no stored image. Populated only on the observation response.</summary>
    public IReadOnlyList<long> MissingIconIds { get; init; } = [];
}

public sealed record VoicePublicChannelDto
{
    public long ChannelId { get; init; }
    public long? ParentChannelId { get; init; }
    public int Order { get; init; }
    public string Name { get; init; } = "";
    public bool IsSpacer { get; init; }
    public bool PasswordProtected { get; init; }
    /// <summary>Present only when the image can be read with <c>GetIcon</c>.</summary>
    public long? IconId { get; init; }
}

public sealed record VoicePublicMemberDto
{
    public long ChannelId { get; init; }
    public int Order { get; init; }
    public string Nickname { get; init; } = "";
    public string? CountryCode { get; init; }
    public string? CountryName { get; init; }
}

/// <summary>Allowlisted projection for the Portal and forum. No identity, groups, topic or description.</summary>
public sealed record VoicePublicSnapshotDto
{
    public int SchemaVersion { get; init; } = 1;
    public Guid ServerId { get; init; }
    public long Revision { get; init; }
    public DateTime? ObservedUtc { get; init; }
    public VoiceSnapshotState State { get; init; }
    public IReadOnlyList<VoicePublicChannelDto> Channels { get; init; } = [];
    public IReadOnlyList<VoicePublicMemberDto> Members { get; init; } = [];
}

public sealed record VoiceProfileDto
{
    public Guid VoiceIdentityId { get; init; }
    public string Nickname { get; init; } = "";
    public DateTime FirstSeenUtc { get; init; }
    public DateTime LastSeenUtc { get; init; }

    /// <summary>TeamSpeak unique identifier. Restricted audiences only; never part of a public projection.</summary>
    public string? UniqueIdentifier { get; init; }
}

public enum VoiceProfilesOrder
{
    LastSeenDesc,
    LastSeenAsc,
    FirstSeenDesc,
    FirstSeenAsc,
    NicknameAsc,
    NicknameDesc
}

public sealed record VoiceProfileSummaryDto
{
    public Guid VoiceIdentityId { get; init; }
    public string Nickname { get; init; } = "";
    public DateTime FirstSeenUtc { get; init; }
    public DateTime LastSeenUtc { get; init; }

    /// <summary>Country observed on the most recently started session.</summary>
    public string? CountryCode { get; init; }
    public string? CountryName { get; init; }
    public int SessionCount { get; init; }
}

public sealed record VoiceSessionDto
{
    public Guid VoiceSessionId { get; init; }
    public Guid ServerId { get; init; }
    public DateTime StartUtc { get; init; }
    public DateTime LastConfirmedUtc { get; init; }
    public DateTime? EndUtc { get; init; }
    public VoiceSessionEndReason? EndReason { get; init; }
    public bool StartedAfterGap { get; init; }
    public bool BoundariesInferred { get; init; } = true;
    public string? CountryCode { get; init; }
    public string? CountryName { get; init; }
}

public sealed record VoiceSessionPageDto
{
    public IReadOnlyList<VoiceSessionDto> Items { get; init; } = [];
    public bool HasMore { get; init; }
}
