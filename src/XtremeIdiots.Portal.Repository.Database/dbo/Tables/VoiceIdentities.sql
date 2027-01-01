CREATE TABLE [dbo].[VoiceIdentities]
(
    [VoiceIdentityId] UNIQUEIDENTIFIER NOT NULL,
    [UniqueIdentifier] VARCHAR(88) COLLATE Latin1_General_100_BIN2 NOT NULL,
    [Nickname] NVARCHAR(128) NOT NULL,
    [FirstSeenUtc] DATETIME2 NOT NULL,
    [LastSeenUtc] DATETIME2 NOT NULL,
    CONSTRAINT [PK_VoiceIdentities] PRIMARY KEY ([VoiceIdentityId]),
    CONSTRAINT [UX_VoiceIdentities_UniqueIdentifier] UNIQUE ([UniqueIdentifier])
);
