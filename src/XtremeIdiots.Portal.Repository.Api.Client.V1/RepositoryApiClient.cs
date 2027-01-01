namespace XtremeIdiots.Portal.Repository.Api.Client.V1
{
    /// <summary>
    /// Unified repository API client providing access to all APIs with version selectors.
    /// Use like: client.Players.V1
    /// </summary>
    public class RepositoryApiClient : IRepositoryApiClient
    {
        private readonly IVersionedPlaytimeApi? playtime;
        private readonly IVersionedSiegeModeApi? siegeMode;
        private readonly IVersionedRuleExecutionsApi? ruleExecutions;
        private readonly IVersionedRuleConnectionBindingsApi? ruleConnectionBindings;
        private readonly IVersionedVoiceApi? voice;

        public RepositoryApiClient(
            IVersionedAdminActionsApi adminActions,
            IVersionedBanFileMonitorsApi banFileMonitors,
            IVersionedCentralBanFileStatusApi centralBanFileStatus,
            IVersionedChatMessagesApi chatMessages,
            IVersionedDataMaintenanceApi dataMaintenance,
            IVersionedDemosApi demos,
            IVersionedGameServersApi gameServers,
            IVersionedGameServersEventsApi gameServersEvents,
            IVersionedGameServersStatsApi gameServersStats,
            IVersionedGameTrackerBannerApi gameTrackerBanner,
            IVersionedMapsApi maps,
            IVersionedConnectedPlayersApi connectedPlayers,
            IVersionedPlayerAnalyticsApi playerAnalytics,
            IVersionedPlayersApi players,
            IVersionedRecentPlayersApi recentPlayers,
            IVersionedReportsApi reports,
            IVersionedUserProfileApi userProfiles,
            IVersionedTagsApi tags,
            IVersionedApiHealthApi apiHealth,
            IVersionedApiInfoApi apiInfo,
            IVersionedNotificationTypesApi notificationTypes,
            IVersionedNotificationPreferencesApi notificationPreferences,
            IVersionedNotificationsApi notifications,
            IVersionedMapRotationsApi mapRotations,
            IVersionedDashboardApi dashboard,
            IVersionedGlobalConfigurationsApi globalConfigurations,
            IVersionedGameServerConfigurationsApi gameServerConfigurations,
            IVersionedLiveStatusApi liveStatus,
            IVersionedGlobalAnalyticsApi globalAnalytics,
            IVersionedGameAnalyticsApi gameAnalytics,
            IVersionedServerAnalyticsApi serverAnalytics,
            IVersionedDashboardAnalyticsApi dashboardAnalytics,
            IVersionedMapAnalyticsApi mapAnalytics,
            IVersionedPlayerAnalyticsV2Api playerAnalyticsV2)
            : this(adminActions, banFileMonitors, centralBanFileStatus, chatMessages, dataMaintenance, demos,
                gameServers, gameServersEvents, gameServersStats, gameTrackerBanner, maps, connectedPlayers,
                playerAnalytics, players, recentPlayers, reports, userProfiles, tags, apiHealth, apiInfo,
                notificationTypes, notificationPreferences, notifications, mapRotations, dashboard,
                globalConfigurations, gameServerConfigurations, liveStatus, globalAnalytics, gameAnalytics,
                serverAnalytics, dashboardAnalytics, mapAnalytics, playerAnalyticsV2, null)
        {
        }

        public RepositoryApiClient(
            IVersionedAdminActionsApi adminActions,
            IVersionedBanFileMonitorsApi banFileMonitors,
            IVersionedCentralBanFileStatusApi centralBanFileStatus,
            IVersionedChatMessagesApi chatMessages,
            IVersionedDataMaintenanceApi dataMaintenance,
            IVersionedDemosApi demos,
            IVersionedGameServersApi gameServers,
            IVersionedGameServersEventsApi gameServersEvents,
            IVersionedGameServersStatsApi gameServersStats,
            IVersionedGameTrackerBannerApi gameTrackerBanner,
            IVersionedMapsApi maps,
            IVersionedConnectedPlayersApi connectedPlayers,
            IVersionedPlayerAnalyticsApi playerAnalytics,
            IVersionedPlayersApi players,
            IVersionedRecentPlayersApi recentPlayers,
            IVersionedReportsApi reports,
            IVersionedUserProfileApi userProfiles,
            IVersionedTagsApi tags,
            IVersionedApiHealthApi apiHealth,
            IVersionedApiInfoApi apiInfo,
            IVersionedNotificationTypesApi notificationTypes,
            IVersionedNotificationPreferencesApi notificationPreferences,
            IVersionedNotificationsApi notifications,
            IVersionedMapRotationsApi mapRotations,
            IVersionedDashboardApi dashboard,
            IVersionedGlobalConfigurationsApi globalConfigurations,
            IVersionedGameServerConfigurationsApi gameServerConfigurations,
            IVersionedLiveStatusApi liveStatus,
            IVersionedGlobalAnalyticsApi globalAnalytics,
            IVersionedGameAnalyticsApi gameAnalytics,
            IVersionedServerAnalyticsApi serverAnalytics,
            IVersionedDashboardAnalyticsApi dashboardAnalytics,
            IVersionedMapAnalyticsApi mapAnalytics,
            IVersionedPlayerAnalyticsV2Api playerAnalyticsV2,
            IVersionedPlaytimeApi? playtime,
            IVersionedSiegeModeApi? siegeMode)
            : this(adminActions, banFileMonitors, centralBanFileStatus, chatMessages, dataMaintenance, demos,
                gameServers, gameServersEvents, gameServersStats, gameTrackerBanner, maps, connectedPlayers,
                playerAnalytics, players, recentPlayers, reports, userProfiles, tags, apiHealth, apiInfo,
                notificationTypes, notificationPreferences, notifications, mapRotations, dashboard,
                globalConfigurations, gameServerConfigurations, liveStatus, globalAnalytics, gameAnalytics,
                serverAnalytics, dashboardAnalytics, mapAnalytics, playerAnalyticsV2, playtime, siegeMode, null, null)
        {
        }

        public RepositoryApiClient(
            IVersionedAdminActionsApi adminActions,
            IVersionedBanFileMonitorsApi banFileMonitors,
            IVersionedCentralBanFileStatusApi centralBanFileStatus,
            IVersionedChatMessagesApi chatMessages,
            IVersionedDataMaintenanceApi dataMaintenance,
            IVersionedDemosApi demos,
            IVersionedGameServersApi gameServers,
            IVersionedGameServersEventsApi gameServersEvents,
            IVersionedGameServersStatsApi gameServersStats,
            IVersionedGameTrackerBannerApi gameTrackerBanner,
            IVersionedMapsApi maps,
            IVersionedConnectedPlayersApi connectedPlayers,

            IVersionedPlayerAnalyticsApi playerAnalytics,
            IVersionedPlayersApi players,
            IVersionedRecentPlayersApi recentPlayers,
            IVersionedReportsApi reports,
            IVersionedUserProfileApi userProfiles,
            IVersionedTagsApi tags,
            IVersionedApiHealthApi apiHealth,
            IVersionedApiInfoApi apiInfo,
            IVersionedNotificationTypesApi notificationTypes,
            IVersionedNotificationPreferencesApi notificationPreferences,
            IVersionedNotificationsApi notifications,
            IVersionedMapRotationsApi mapRotations,
            IVersionedDashboardApi dashboard,
            IVersionedGlobalConfigurationsApi globalConfigurations,
            IVersionedGameServerConfigurationsApi gameServerConfigurations,
            IVersionedLiveStatusApi liveStatus,
            IVersionedGlobalAnalyticsApi globalAnalytics,
            IVersionedGameAnalyticsApi gameAnalytics,
            IVersionedServerAnalyticsApi serverAnalytics,
            IVersionedDashboardAnalyticsApi dashboardAnalytics,
            IVersionedMapAnalyticsApi mapAnalytics,
            IVersionedPlayerAnalyticsV2Api playerAnalyticsV2,
            IVersionedPlaytimeApi? playtime)
            : this(adminActions, banFileMonitors, centralBanFileStatus, chatMessages, dataMaintenance, demos,
                gameServers, gameServersEvents, gameServersStats, gameTrackerBanner, maps, connectedPlayers,
                playerAnalytics, players, recentPlayers, reports, userProfiles, tags, apiHealth, apiInfo,
                notificationTypes, notificationPreferences, notifications, mapRotations, dashboard,
                globalConfigurations, gameServerConfigurations, liveStatus, globalAnalytics, gameAnalytics,
                serverAnalytics, dashboardAnalytics, mapAnalytics, playerAnalyticsV2, playtime, null, null, null)
        {
        }

        public RepositoryApiClient(
            IVersionedAdminActionsApi adminActions,
            IVersionedBanFileMonitorsApi banFileMonitors,
            IVersionedCentralBanFileStatusApi centralBanFileStatus,
            IVersionedChatMessagesApi chatMessages,
            IVersionedDataMaintenanceApi dataMaintenance,
            IVersionedDemosApi demos,
            IVersionedGameServersApi gameServers,
            IVersionedGameServersEventsApi gameServersEvents,
            IVersionedGameServersStatsApi gameServersStats,
            IVersionedGameTrackerBannerApi gameTrackerBanner,
            IVersionedMapsApi maps,
            IVersionedConnectedPlayersApi connectedPlayers,
            IVersionedPlayerAnalyticsApi playerAnalytics,
            IVersionedPlayersApi players,
            IVersionedRecentPlayersApi recentPlayers,
            IVersionedReportsApi reports,
            IVersionedUserProfileApi userProfiles,
            IVersionedTagsApi tags,
            IVersionedApiHealthApi apiHealth,
            IVersionedApiInfoApi apiInfo,
            IVersionedNotificationTypesApi notificationTypes,
            IVersionedNotificationPreferencesApi notificationPreferences,
            IVersionedNotificationsApi notifications,
            IVersionedMapRotationsApi mapRotations,
            IVersionedDashboardApi dashboard,
            IVersionedGlobalConfigurationsApi globalConfigurations,
            IVersionedGameServerConfigurationsApi gameServerConfigurations,
            IVersionedLiveStatusApi liveStatus,
            IVersionedGlobalAnalyticsApi globalAnalytics,
            IVersionedGameAnalyticsApi gameAnalytics,
            IVersionedServerAnalyticsApi serverAnalytics,
            IVersionedDashboardAnalyticsApi dashboardAnalytics,
            IVersionedMapAnalyticsApi mapAnalytics,
            IVersionedPlayerAnalyticsV2Api playerAnalyticsV2,
            IVersionedPlaytimeApi? playtime,
            IVersionedSiegeModeApi? siegeMode,
            IVersionedRuleExecutionsApi? ruleExecutions = null,
            IVersionedRuleConnectionBindingsApi? ruleConnectionBindings = null)
            : this(adminActions, banFileMonitors, centralBanFileStatus, chatMessages, dataMaintenance, demos,
                gameServers, gameServersEvents, gameServersStats, gameTrackerBanner, maps, connectedPlayers,
                playerAnalytics, players, recentPlayers, reports, userProfiles, tags, apiHealth, apiInfo,
                notificationTypes, notificationPreferences, notifications, mapRotations, dashboard,
                globalConfigurations, gameServerConfigurations, liveStatus, globalAnalytics, gameAnalytics,
                serverAnalytics, dashboardAnalytics, mapAnalytics, playerAnalyticsV2, playtime, siegeMode,
                ruleExecutions, ruleConnectionBindings, null)
        {
        }

        public RepositoryApiClient(
            IVersionedAdminActionsApi adminActions,
            IVersionedBanFileMonitorsApi banFileMonitors,
            IVersionedCentralBanFileStatusApi centralBanFileStatus,
            IVersionedChatMessagesApi chatMessages,
            IVersionedDataMaintenanceApi dataMaintenance,
            IVersionedDemosApi demos,
            IVersionedGameServersApi gameServers,
            IVersionedGameServersEventsApi gameServersEvents,
            IVersionedGameServersStatsApi gameServersStats,
            IVersionedGameTrackerBannerApi gameTrackerBanner,
            IVersionedMapsApi maps,
            IVersionedConnectedPlayersApi connectedPlayers,
            IVersionedPlayerAnalyticsApi playerAnalytics,
            IVersionedPlayersApi players,
            IVersionedRecentPlayersApi recentPlayers,
            IVersionedReportsApi reports,
            IVersionedUserProfileApi userProfiles,
            IVersionedTagsApi tags,
            IVersionedApiHealthApi apiHealth,
            IVersionedApiInfoApi apiInfo,
            IVersionedNotificationTypesApi notificationTypes,
            IVersionedNotificationPreferencesApi notificationPreferences,
            IVersionedNotificationsApi notifications,
            IVersionedMapRotationsApi mapRotations,
            IVersionedDashboardApi dashboard,
            IVersionedGlobalConfigurationsApi globalConfigurations,
            IVersionedGameServerConfigurationsApi gameServerConfigurations,
            IVersionedLiveStatusApi liveStatus,
            IVersionedGlobalAnalyticsApi globalAnalytics,
            IVersionedGameAnalyticsApi gameAnalytics,
            IVersionedServerAnalyticsApi serverAnalytics,
            IVersionedDashboardAnalyticsApi dashboardAnalytics,
            IVersionedMapAnalyticsApi mapAnalytics,
            IVersionedPlayerAnalyticsV2Api playerAnalyticsV2,
            IVersionedPlaytimeApi? playtime,
            IVersionedSiegeModeApi? siegeMode,
            IVersionedRuleExecutionsApi? ruleExecutions,
            IVersionedRuleConnectionBindingsApi? ruleConnectionBindings,
            IVersionedVoiceApi? voice)
        {
            AdminActions = adminActions;
            BanFileMonitors = banFileMonitors;
            CentralBanFileStatus = centralBanFileStatus;
            ChatMessages = chatMessages;
            DataMaintenance = dataMaintenance;
            Demos = demos;
            GameServers = gameServers;
            GameServersEvents = gameServersEvents;
            GameServersStats = gameServersStats;
            GameTrackerBanner = gameTrackerBanner;
            Maps = maps;
            ConnectedPlayers = connectedPlayers;

            PlayerAnalytics = playerAnalytics;
            Players = players;
            RecentPlayers = recentPlayers;
            Reports = reports;
            UserProfiles = userProfiles;
            Tags = tags;
            ApiHealth = apiHealth;
            ApiInfo = apiInfo;
            NotificationTypes = notificationTypes;
            NotificationPreferences = notificationPreferences;
            Notifications = notifications;
            MapRotations = mapRotations;
            Dashboard = dashboard;
            GlobalConfigurations = globalConfigurations;
            GameServerConfigurations = gameServerConfigurations;
            LiveStatus = liveStatus;
            GlobalAnalytics = globalAnalytics;
            GameAnalytics = gameAnalytics;
            ServerAnalytics = serverAnalytics;
            DashboardAnalytics = dashboardAnalytics;
            MapAnalytics = mapAnalytics;
            PlayerAnalyticsV2 = playerAnalyticsV2;
            this.playtime = playtime;
            this.siegeMode = siegeMode;
            this.ruleExecutions = ruleExecutions;
            this.ruleConnectionBindings = ruleConnectionBindings;
            this.voice = voice;
        }

        public IVersionedAdminActionsApi AdminActions { get; }
        public IVersionedBanFileMonitorsApi BanFileMonitors { get; }
        public IVersionedCentralBanFileStatusApi CentralBanFileStatus { get; }
        public IVersionedChatMessagesApi ChatMessages { get; }
        public IVersionedDataMaintenanceApi DataMaintenance { get; }
        public IVersionedDemosApi Demos { get; }
        public IVersionedGameServersApi GameServers { get; }
        public IVersionedGameServersEventsApi GameServersEvents { get; }
        public IVersionedGameServersStatsApi GameServersStats { get; }
        public IVersionedGameTrackerBannerApi GameTrackerBanner { get; }
        public IVersionedMapsApi Maps { get; }
        public IVersionedConnectedPlayersApi ConnectedPlayers { get; }

        public IVersionedPlayerAnalyticsApi PlayerAnalytics { get; }
        public IVersionedPlayersApi Players { get; }
        public IVersionedRecentPlayersApi RecentPlayers { get; }
        public IVersionedReportsApi Reports { get; }
        public IVersionedUserProfileApi UserProfiles { get; }
        public IVersionedTagsApi Tags { get; }
        public IVersionedApiHealthApi ApiHealth { get; }
        public IVersionedApiInfoApi ApiInfo { get; }
        public IVersionedNotificationTypesApi NotificationTypes { get; }
        public IVersionedNotificationPreferencesApi NotificationPreferences { get; }
        public IVersionedNotificationsApi Notifications { get; }
        public IVersionedMapRotationsApi MapRotations { get; }
        public IVersionedDashboardApi Dashboard { get; }
        public IVersionedGlobalConfigurationsApi GlobalConfigurations { get; }
        public IVersionedGameServerConfigurationsApi GameServerConfigurations { get; }
        public IVersionedLiveStatusApi LiveStatus { get; }
        public IVersionedGlobalAnalyticsApi GlobalAnalytics { get; }
        public IVersionedGameAnalyticsApi GameAnalytics { get; }
        public IVersionedServerAnalyticsApi ServerAnalytics { get; }
        public IVersionedDashboardAnalyticsApi DashboardAnalytics { get; }
        public IVersionedMapAnalyticsApi MapAnalytics { get; }
        public IVersionedPlayerAnalyticsV2Api PlayerAnalyticsV2 { get; }
        public IVersionedPlaytimeApi Playtime => playtime
            ?? throw new NotSupportedException("The legacy constructor does not configure the playtime API.");
        public IVersionedVoiceApi Voice => voice
            ?? throw new NotSupportedException("The legacy constructor does not configure the voice API.");
        public IVersionedSiegeModeApi SiegeMode => siegeMode
            ?? throw new NotSupportedException("The legacy constructor does not configure the Siege Mode API.");
        public IVersionedRuleExecutionsApi RuleExecutions => ruleExecutions
            ?? throw new NotSupportedException("The legacy constructor does not configure the rule executions API.");
        public IVersionedRuleConnectionBindingsApi RuleConnectionBindings => ruleConnectionBindings
            ?? throw new NotSupportedException("The legacy constructor does not configure the rule connection bindings API.");
    }
}
