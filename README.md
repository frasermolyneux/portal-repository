# XtremeIdiots Portal - Repository
[![Build and Test](https://github.com/frasermolyneux/portal-repository/actions/workflows/build-and-test.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/build-and-test.yml)
[![Code Quality](https://github.com/frasermolyneux/portal-repository/actions/workflows/codequality.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/codequality.yml)
[![Copilot Setup Steps](https://github.com/frasermolyneux/portal-repository/actions/workflows/copilot-setup-steps.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/copilot-setup-steps.yml)
[![Dependabot Auto-Merge](https://github.com/frasermolyneux/portal-repository/actions/workflows/dependabot-automerge.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/dependabot-automerge.yml)
[![Deploy Dev](https://github.com/frasermolyneux/portal-repository/actions/workflows/deploy-dev.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/deploy-dev.yml)
[![Deploy Prd](https://github.com/frasermolyneux/portal-repository/actions/workflows/deploy-prd.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/deploy-prd.yml)
[![Destroy Development](https://github.com/frasermolyneux/portal-repository/actions/workflows/destroy-development.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/destroy-development.yml)
[![Destroy Environment](https://github.com/frasermolyneux/portal-repository/actions/workflows/destroy-environment.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/destroy-environment.yml)
[![PR Verify](https://github.com/frasermolyneux/portal-repository/actions/workflows/pr-verify.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/pr-verify.yml)
[![PR Controls](https://github.com/frasermolyneux/portal-repository/actions/workflows/pr-controls.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/pr-controls.yml)
[![Release - Publish NuGet](https://github.com/frasermolyneux/portal-repository/actions/workflows/release-publish-nuget.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/release-publish-nuget.yml)
[![Release - Version and Tag](https://github.com/frasermolyneux/portal-repository/actions/workflows/release-version-and-tag.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/release-version-and-tag.yml)
[![Update Dashboard from Staging Dashboard](https://github.com/frasermolyneux/portal-repository/actions/workflows/update-dashboard-from-staging.yml/badge.svg)](https://github.com/frasermolyneux/portal-repository/actions/workflows/update-dashboard-from-staging.yml)

## Documentation
* [API Backend Mapping](/docs/api-backend-mapping.md) - API Management backend mapping strategy for versioned routes.
* [API Design V2](/docs/api-design-v2.md) - Contract, query options, and response envelope for v2 endpoints.
* [API Versioning](/docs/api-versioning.md) - Host and APIM versioning implementation details.
* [Dotnet Support Strategy](/docs/dotnet-support-strategy.md) - Multi-targeting plan for .NET 10/11 libraries and .NET 11 API hosts.
* [EF Core DataLib](/docs/efcore-data-lib.md) - Regeneration walkthrough for the EF Core data layer from the DACPAC.
* [Player API Endpoints](/docs/player-api-endpoints.md) - Reference for player-related API endpoint behavior and contracts.
* [Settings Contracts Compatibility Shim](/docs/settings-contracts-compatibility-shim.md) - Platform settings contract ownership, migration, and troubleshooting guidance.
* [Testing](/docs/testing.md) - Unit and integration test approach across API and client projects.

## Overview
Versioned ASP.NET Core APIs power player, server, map, and telemetry flows for the XtremeIdiots portal, with V1 hosts kept alongside the newer V2 surface that adopts OData-like query options. Shared abstractions and generated API clients keep contracts aligned, while the EF Core data library is reverse engineered from the database DACPAC to drive data access. Reusable libraries multi-target net10.0 and net11.0, API hosts run on net11.0, and responses standardize on ApiResponse envelopes and collection models.

## NuGet Packages

| Package                                                                                                                                 | Latest                                                                                                                                                                              | Description                                                     |
| --------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------- |
| [`XtremeIdiots.Portal.Repository.Api.Client.V1`](https://www.nuget.org/packages/XtremeIdiots.Portal.Repository.Api.Client.V1)           | [![NuGet](https://img.shields.io/nuget/v/XtremeIdiots.Portal.Repository.Api.Client.V1.svg)](https://www.nuget.org/packages/XtremeIdiots.Portal.Repository.Api.Client.V1/)           | Typed client for Repository API V1                              |
| [`XtremeIdiots.Portal.Repository.Api.Client.V2`](https://www.nuget.org/packages/XtremeIdiots.Portal.Repository.Api.Client.V2)           | [![NuGet](https://img.shields.io/nuget/v/XtremeIdiots.Portal.Repository.Api.Client.V2.svg)](https://www.nuget.org/packages/XtremeIdiots.Portal.Repository.Api.Client.V2/)           | Typed client for Repository API V2                              |
| [`XtremeIdiots.Portal.Repository.Api.Client.Testing`](https://www.nuget.org/packages/XtremeIdiots.Portal.Repository.Api.Client.Testing) | [![NuGet](https://img.shields.io/nuget/v/XtremeIdiots.Portal.Repository.Api.Client.Testing.svg)](https://www.nuget.org/packages/XtremeIdiots.Portal.Repository.Api.Client.Testing/) | In-memory fakes and test helpers for consumer integration tests |

## Route to Live

PR Verify handles source events on non-draft pull requests. PR Controls handles label additions separately, so a label cannot replace the required check or cancel source validation. Labels already on the PR still select the plans and deployments for each new source run.

| Event | Validation | Development | Production |
| --- | --- | --- | --- |
| `opened`, `synchronize`, `reopened`, `ready_for_review` | Required `build-and-test` and test summary | Plan by default; deploy instead with `deploy-dev` | Plan with `run-prd-plan` after build success |
| Add `deploy-dev` | Build and test for same-run deployment artifacts, not a new required check | Deploy | None |
| Add `run-prd-plan` | Verify the latest non-draft source validation for the same head and tested merge, without rebuilding or reporting tests | None | Plan only after verification |
| Add any other label or remove any label | None | None | None |

Wait for `build-and-test` to succeed before adding `run-prd-plan`. PR Controls can wait up to 30 minutes for an in-progress validation. Missing, stale, unsuccessful or timed-out evidence blocks the plan. Neither label triggers the other label's work. PRs never apply to Production.

After entering the Production queue slot, every PR plan checks that the PR is still open, non-draft and labelled `run-prd-plan` with the same head and tested merge. Removing the label starts no work but invalidates pending requests. To retry a label-requested plan, **re-run all PR Controls jobs**. A plan-only retry cannot reuse verification from an earlier attempt.

Development deployment excludes Dependabot PRs and runs Terraform plan and apply, SQL deployment and V1/V2 App Service deployment, verifying `/v1.0/info` and `/v2.0/info`. Development is ephemeral: Destroy Development is scheduled daily at 23:05 UTC. A creation plan after teardown is expected; a plan does not restore the environment.

Merges to `main` that touch `src/**` trigger the Release - Version and Tag workflow (Nerdbank.GitVersioning), which in turn publishes the API client NuGet packages via Release - Publish NuGet. Production infrastructure and app deployment run from the Deploy Prd workflow.

## Contributing
Please read the [contributing](CONTRIBUTING.md) guidance; this is a learning and development project.

## Security
Please read the [security](SECURITY.md) guidance; I am always open to security feedback through email or opening an issue.
