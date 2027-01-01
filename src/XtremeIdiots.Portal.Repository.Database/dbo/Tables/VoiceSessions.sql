CREATE TABLE [dbo].[VoiceSessions]
(
    [VoiceSessionId] UNIQUEIDENTIFIER NOT NULL,
    [VoiceIdentityId] UNIQUEIDENTIFIER NOT NULL,
    [GameServerId] UNIQUEIDENTIFIER NOT NULL,
    [ConnectionKey] VARCHAR(128) COLLATE Latin1_General_100_BIN2 NOT NULL,
    [StartUtc] DATETIME2 NOT NULL,
    [LastConfirmedUtc] DATETIME2 NOT NULL,
    [EndUtc] DATETIME2 NULL,
    [EndReason] TINYINT NULL,
    [StartedAfterGap] BIT NOT NULL,
    [CountryCode] VARCHAR(2) NULL,
    [CountryName] NVARCHAR(100) NULL,
    CONSTRAINT [PK_VoiceSessions] PRIMARY KEY ([VoiceSessionId]),
    CONSTRAINT [FK_VoiceSessions_Identity] FOREIGN KEY ([VoiceIdentityId]) REFERENCES [dbo].[VoiceIdentities]([VoiceIdentityId]),
    CONSTRAINT [FK_VoiceSessions_Server] FOREIGN KEY ([GameServerId]) REFERENCES [dbo].[GameServers]([GameServerId]),
    CONSTRAINT [CK_VoiceSessions_Times] CHECK ([StartUtc] <= [LastConfirmedUtc] AND ([EndUtc] IS NULL OR [EndUtc] >= [LastConfirmedUtc]))
);
GO
CREATE UNIQUE INDEX [UX_VoiceSessions_Open] ON [dbo].[VoiceSessions]([VoiceIdentityId], [GameServerId]) WHERE [EndUtc] IS NULL;
GO
CREATE INDEX [IX_VoiceSessions_IdentityTime] ON [dbo].[VoiceSessions]([VoiceIdentityId], [StartUtc], [VoiceSessionId]);
GO
CREATE INDEX [IX_VoiceSessions_ServerTime] ON [dbo].[VoiceSessions]([GameServerId], [StartUtc]) INCLUDE ([VoiceIdentityId], [EndUtc]);
