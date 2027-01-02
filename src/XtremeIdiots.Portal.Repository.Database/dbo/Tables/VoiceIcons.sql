CREATE TABLE [dbo].[VoiceIcons]
(
    [GameServerId] UNIQUEIDENTIFIER NOT NULL,
    [IconId] BIGINT NOT NULL,
    [ContentType] NVARCHAR(32) NOT NULL,
    [Content] VARBINARY(MAX) NOT NULL,
    [CreatedUtc] DATETIME2 NOT NULL,
    CONSTRAINT [PK_VoiceIcons] PRIMARY KEY ([GameServerId], [IconId]),
    CONSTRAINT [FK_VoiceIcons_Server] FOREIGN KEY ([GameServerId]) REFERENCES [dbo].[GameServers]([GameServerId]),
    CONSTRAINT [CK_VoiceIcons_Content] CHECK (DATALENGTH([Content]) >= 1 AND DATALENGTH([Content]) <= 65536)
);
