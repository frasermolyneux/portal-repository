resource "azurerm_linux_web_app" "app_v1" {
  name = local.web_app_name_v1

  tags = var.tags

  resource_group_name = data.azurerm_resource_group.rg.name
  location            = data.azurerm_resource_group.rg.location

  service_plan_id = data.azurerm_service_plan.sp.id

  https_only = true

  identity {
    type         = "UserAssigned"
    identity_ids = [local.repository_identity.id]
  }

  key_vault_reference_identity_id = local.repository_identity.id

  site_config {
    application_stack {
      dotnet_version = "11.0"
    }

    ftps_state = "Disabled"
    always_on  = true

    minimum_tls_version = "1.2"

    health_check_path                 = "/v1.0/health/live"
    health_check_eviction_time_in_min = 5
  }

  app_settings = {
    "AzureAppConfiguration__Endpoint"                = local.app_configuration_endpoint
    "AzureAppConfiguration__ManagedIdentityClientId" = local.repository_identity.client_id
    "AzureAppConfiguration__Environment"             = var.environment

    "AZURE_CLIENT_ID" = local.repository_identity.client_id

    "minTlsVersion"                              = "1.2"
    "APPLICATIONINSIGHTS_CONNECTION_STRING"      = data.azurerm_application_insights.app_insights.connection_string
    "ApplicationInsightsAgent_EXTENSION_VERSION" = "~3"
    "ASPNETCORE_ENVIRONMENT"                     = var.environment == "prd" ? "Production" : "Development"
    "WEBSITE_RUN_FROM_PACKAGE"                   = "1"

    "sql_connection_string"          = format("Server=tcp:%s;Authentication=Active Directory Default; Database=%s;User ID=%s;", data.azurerm_mssql_server.sql_server.fully_qualified_domain_name, local.sql_database_name, local.repository_identity.client_id)
    "appdata_storage_blob_endpoint"  = azurerm_storage_account.web_api_storage.primary_blob_endpoint
    "appdata_storage_table_endpoint" = azurerm_storage_account.table_storage.primary_table_endpoint

    # Shared cache Table endpoint from portal-core. When present the API host
    # prefers this over the legacy `appdata_storage_table_endpoint` for
    # `ILiveStatusStore` and configures MX.Caching to use TableStorage as the
    # cross-instance backend + tag index. When absent the host falls back to
    # in-memory caching and the legacy Table Storage account (dev / rollback).
    # coalesce() is used because app_settings values must be strings (not null)
    # even when the upstream `cache_storage` output is not yet published.
    "shared_cache_storage_table_endpoint" = coalesce(local.shared_cache_storage_table_endpoint, "")
    "MxCaching__Backend"                  = local.shared_cache_storage_table_endpoint != null ? "TableStorage" : "InMemory"
    "MxCaching__TableStorage__Endpoint"   = coalesce(local.shared_cache_storage_table_endpoint, "")
    "MxCaching__TableStorage__TableName"  = "RepositoryCache"

    // https://learn.microsoft.com/en-us/azure/azure-monitor/profiler/profiler-azure-functions#app-settings-for-enabling-profiler
    "APPINSIGHTS_PROFILERFEATURE_VERSION"  = "1.0.0"
    "DiagnosticServices_EXTENSION_VERSION" = "~3"
  }
}
