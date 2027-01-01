CREATE TABLE [dbo].[VoiceServerSnapshots]
(
    [GameServerId] UNIQUEIDENTIFIER NOT NULL,
    [Revision] BIGINT NOT NULL,
    [LastAttemptUtc] DATETIME2 NOT NULL,
    [LastAttemptStatus] TINYINT NOT NULL,
    [ObservedUtc] DATETIME2 NULL,
    [GapSinceUtc] DATETIME2 NULL,
    [SnapshotJson] NVARCHAR(MAX) NULL,
    CONSTRAINT [PK_VoiceServerSnapshots] PRIMARY KEY ([GameServerId]),
    CONSTRAINT [FK_VoiceServerSnapshots_Server] FOREIGN KEY ([GameServerId]) REFERENCES [dbo].[GameServers]([GameServerId]),
    CONSTRAINT [CK_VoiceServerSnapshots_Json] CHECK ([SnapshotJson] IS NULL OR ISJSON([SnapshotJson]) = 1)
);
