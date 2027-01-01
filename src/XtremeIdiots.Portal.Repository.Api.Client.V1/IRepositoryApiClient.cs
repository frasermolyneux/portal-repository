using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;

namespace XtremeIdiots.Portal.Repository.Api.Client.V1
{
    public interface IRepositoryApiClient
    {
        IVersionedAdminActionsApi AdminActions { get; }
        IVersionedBanFileMonitorsApi BanFileMonitors { get; }
        IVersionedCentralBanFileStatusApi CentralBanFileStatus { get; }
        IVersionedChatMessagesApi ChatMessages { get; }
        IVersionedDataMaintenanceApi DataMaintenance { get; }
        IVersionedDemosApi Demos { get; }
        IVersionedGameServersApi GameServers { get; }
        IVersionedGameServersEventsApi GameServersEvents { get; }
        IVersionedGameServersStatsApi GameServersStats { get; }
        IVersionedGameTrackerBannerApi GameTrackerBanner { get; }
        IVersionedMapsApi Maps { get; }
        IVersionedConnectedPlayersApi ConnectedPlayers { get; }

        IVersionedPlayerAnalyticsApi PlayerAnalytics { get; }
        IVersionedPlayersApi Players { get; }
        IVersionedRecentPlayersApi RecentPlayers { get; }
        IVersionedReportsApi Reports { get; }
        IVersionedUserProfileApi UserProfiles { get; }
        IVersionedTagsApi Tags { get; }
        IVersionedApiHealthApi ApiHealth { get; }
        IVersionedApiInfoApi ApiInfo { get; }
        IVersionedNotificationTypesApi NotificationTypes { get; }
        IVersionedNotificationPreferencesApi NotificationPreferences { get; }
        IVersionedNotificationsApi Notifications { get; }
        IVersionedMapRotationsApi MapRotations { get; }
        IVersionedDashboardApi Dashboard { get; }
        IVersionedGlobalConfigurationsApi GlobalConfigurations { get; }
        IVersionedGameServerConfigurationsApi GameServerConfigurations { get; }
        IVersionedLiveStatusApi LiveStatus { get; }

        IVersionedGlobalAnalyticsApi GlobalAnalytics { get; }
        IVersionedGameAnalyticsApi GameAnalytics { get; }
        IVersionedServerAnalyticsApi ServerAnalytics { get; }
        IVersionedDashboardAnalyticsApi DashboardAnalytics { get; }
        IVersionedMapAnalyticsApi MapAnalytics { get; }
        IVersionedPlayerAnalyticsV2Api PlayerAnalyticsV2 { get; }
        IVersionedPlaytimeApi Playtime => throw new NotSupportedException("This client implementation does not provide playtime.");
        IVersionedVoiceApi Voice => throw new NotSupportedException("This client implementation does not provide voice.");
        IVersionedSiegeModeApi SiegeMode => throw new NotSupportedException("This client implementation does not provide Siege Mode.");
        IVersionedRuleExecutionsApi RuleExecutions => throw new NotSupportedException("This client implementation does not provide rules execution.");
        IVersionedRuleConnectionBindingsApi RuleConnectionBindings => throw new NotSupportedException("This client implementation does not provide rule connection bindings.");
    }
}
