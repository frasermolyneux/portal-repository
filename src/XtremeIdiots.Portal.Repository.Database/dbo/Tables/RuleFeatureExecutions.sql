CREATE TABLE [dbo].[RuleFeatureExecutions]
(
    [ExecutionId] UNIQUEIDENTIFIER NOT NULL,
    [GameServerId] UNIQUEIDENTIFIER NOT NULL,
    [ConnectionId] UNIQUEIDENTIFIER NOT NULL,
    [TriggerOccurrenceId] UNIQUEIDENTIFIER NOT NULL,
    [GameType] INT NOT NULL,
    [PlayerGuid] NVARCHAR(50) NULL,
    [FeatureId] NVARCHAR(64) NOT NULL,
    [SiegeSessionId] UNIQUEIDENTIFIER NULL,
    [RuleSetRevision] NVARCHAR(128) NOT NULL,
    [FrozenRulesJson] NVARCHAR(MAX) NOT NULL,
    [TriggerJson] NVARCHAR(MAX) NOT NULL,
    [FactSnapshotId] UNIQUEIDENTIFIER NULL,
    [State] NVARCHAR(32) NOT NULL,
    [RuleIndex] INT NOT NULL,
    [ActionIndex] INT NOT NULL,
    [DecisionSnapshotJson] NVARCHAR(MAX) NULL,
    [CoordinationJson] NVARCHAR(MAX) NULL,
    [DiagnosticsJson] NVARCHAR(MAX) NULL,
    [Version] BIGINT NOT NULL CONSTRAINT [DF_RuleFeatureExecutions_Version] DEFAULT (1),
    [CreatedAtUtc] DATETIME2(3) NOT NULL,
    [UpdatedAtUtc] DATETIME2(3) NOT NULL,
    [MatchStatus] NVARCHAR(16) NULL,
    [EvaluationEvidenceJson] NVARCHAR(MAX) NULL,
    CONSTRAINT [PK_RuleFeatureExecutions] PRIMARY KEY CLUSTERED ([ExecutionId]),
    CONSTRAINT [FK_RuleFeatureExecutions_GameServers] FOREIGN KEY ([GameServerId]) REFERENCES [dbo].[GameServers]([GameServerId]),
    CONSTRAINT [FK_RuleFeatureExecutions_SiegeSessions] FOREIGN KEY ([SiegeSessionId]) REFERENCES [dbo].[SiegeSessions]([SessionId]) ON DELETE CASCADE,
    CONSTRAINT [CK_RuleFeatureExecutions_Progress] CHECK ([RuleIndex] >= 0 AND [ActionIndex] >= 0 AND [Version] > 0),
    CONSTRAINT [CK_RuleFeatureExecutions_State] CHECK (([State] = N'Stopped' OR [State] = N'Completed' OR [State] = N'Waiting' OR [State] = N'AwaitingActionOutcome' OR [State] = N'Evaluating')),
    CONSTRAINT [CK_RuleFeatureExecutions_MatchStatus] CHECK ([MatchStatus] IS NULL OR ([MatchStatus] = N'NoMatch' OR [MatchStatus] = N'Matched')),
    CONSTRAINT [CK_RuleFeatureExecutions_DiagnosticsJson] CHECK ([DiagnosticsJson] IS NULL OR ISJSON([DiagnosticsJson]) = 1),
    CONSTRAINT [CK_RuleFeatureExecutions_EvaluationEvidenceJson] CHECK ([EvaluationEvidenceJson] IS NULL OR ISJSON([EvaluationEvidenceJson]) = 1)
);
GO
CREATE UNIQUE INDEX [IX_RuleFeatureExecutions_ConnectionFeatureSession]
    ON [dbo].[RuleFeatureExecutions]([GameServerId], [ConnectionId], [FeatureId], [SiegeSessionId]);
GO
CREATE INDEX [IX_RuleFeatureExecutions_Connection]
    ON [dbo].[RuleFeatureExecutions]([GameServerId], [ConnectionId], [CreatedAtUtc] DESC);
GO
CREATE INDEX [IX_RuleFeatureExecutions_Player]
    ON [dbo].[RuleFeatureExecutions]([GameType], [PlayerGuid]);
GO
CREATE INDEX [IX_RuleFeatureExecutions_FeatureCreated]
    ON [dbo].[RuleFeatureExecutions]([GameServerId], [FeatureId], [CreatedAtUtc] DESC, [ExecutionId]);
GO
CREATE INDEX [IX_RuleFeatureExecutions_AuditCreated]
    ON [dbo].[RuleFeatureExecutions]([CreatedAtUtc] DESC, [ExecutionId])
    INCLUDE ([GameServerId], [FeatureId]);
GO
CREATE INDEX [IX_RuleFeatureExecutions_AuditServerCreated]
    ON [dbo].[RuleFeatureExecutions]([GameServerId], [CreatedAtUtc] DESC, [ExecutionId])
    INCLUDE ([FeatureId]);
GO
CREATE INDEX [IX_RuleFeatureExecutions_AuditFeatureCreated]
    ON [dbo].[RuleFeatureExecutions]([FeatureId], [CreatedAtUtc] DESC, [ExecutionId])
    INCLUDE ([GameServerId]);
GO
CREATE INDEX [IX_RuleFeatureExecutions_AuditMatchCreated]
    ON [dbo].[RuleFeatureExecutions]([MatchStatus], [CreatedAtUtc] DESC, [ExecutionId])
    INCLUDE ([GameServerId], [FeatureId]);
GO
CREATE INDEX [IX_RuleFeatureExecutions_AuditFeatureMatchCreated]
    ON [dbo].[RuleFeatureExecutions]([FeatureId], [MatchStatus], [CreatedAtUtc] DESC, [ExecutionId])
    INCLUDE ([GameServerId]);
