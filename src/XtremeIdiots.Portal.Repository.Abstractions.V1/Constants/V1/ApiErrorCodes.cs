namespace XtremeIdiots.Portal.Repository.Abstractions.Constants.V1
{
    /// <summary>
    /// Constants for API error codes used across the repository API controllers.
    /// These standardized error codes provide consistent error identification for client applications.
    /// </summary>
    public static class ApiErrorCodes
    {
        // General Error Codes
        public const string InvalidRequestBody = "INVALID_REQUEST_BODY";
        public const string RequestBodyNull = "REQUEST_BODY_NULL";
        public const string RequestBodyNullOrEmpty = "REQUEST_BODY_NULL_OR_EMPTY";
        public const string RequestEntityMismatch = "REQUEST_ENTITY_MISMATCH";
        public const string InvalidSecretId = "INVALID_SECRET_ID";

        // Entity Errors
        public const string EntityNotFound = "ENTITY_NOT_FOUND";
        public const string EntityConflict = "ENTITY_CONFLICT";
        public const string EntityIdMismatch = "ENTITY_ID_MISMATCH";
        public const string MissingEntityId = "MISSING_ENTITY_ID";
        public const string InvalidTagHtml = "INVALID_TAG_HTML";
        public const string RuleExecutionStaleVersion = "RULE_EXECUTION_STALE_VERSION";

        // Deserialization Errors
        public const string DeserializationError = "DESERIALIZATION_ERROR";
        public const string InvalidRequest = "INVALID_REQUEST";

        // File Upload Errors
        public const string NoFilesProvided = "NO_FILES_PROVIDED";
        public const string InvalidFileType = "INVALID_FILE_TYPE";
        public const string InvalidDemoFile = "INVALID_DEMO_FILE";

        // Date/Time Validation Errors
        public const string InvalidCutoffDate = "INVALID_CUTOFF_DATE";

        // Toggle Dependency Errors
        public const string ToggleDependencyViolation = "TOGGLE_DEPENDENCY_VIOLATION";

        // Connected Player Errors
        public const string ConnectedPlayerAlreadyLinked = "CONNECTED_PLAYER_ALREADY_LINKED";
        public const string ConnectedPlayerNotFound = "CONNECTED_PLAYER_NOT_FOUND";
        public const string ConnectedPlayerActivationCodeExpired = "CONNECTED_PLAYER_ACTIVATION_CODE_EXPIRED";
        public const string ConnectedPlayerActivationCodeInvalid = "CONNECTED_PLAYER_ACTIVATION_CODE_INVALID";
        public const string ConnectedPlayerActivationCodeAttemptsExceeded = "CONNECTED_PLAYER_ACTIVATION_CODE_ATTEMPTS_EXCEEDED";
        public const string ConnectedPlayerActivationCodeInactive = "CONNECTED_PLAYER_ACTIVATION_CODE_INACTIVE";
        public const string ConnectedPlayerActivationCodeConflict = "CONNECTED_PLAYER_ACTIVATION_CODE_CONFLICT";
        public const string SystemManagedTagEditNotAllowed = "SYSTEM_MANAGED_TAG_EDIT_NOT_ALLOWED";

        // Server Errors
        public const string InternalServerError = "INTERNAL_SERVER_ERROR";
    }
}
