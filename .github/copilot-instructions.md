# Portal Repository

- The solution contains separate .NET 11 V1 and V2 API hosts plus multi-targeted .NET 10/.NET 11 contracts, clients, tests, and EF Core data access.
- Public compatibility surfaces include `Abstractions.V1`, `Abstractions.V2`, `Api.Client.V1`, `Api.Client.V2`, `Api.Client.Testing`, and `Settings.Contracts.V1`. Keep each API version's host, contracts, client, and tests aligned.
- Controllers use URL-segment versions (`v1.0` and `v2.0`) without an `/api` prefix and return the established `ApiResponse`/collection envelopes.
- Runtime OpenAPI documents have version-free paths for APIM import. Deployment workflows, not Terraform, import API definitions and backends after version verification.
- `Api.Tests.V1/V2` are controller-level tests, `Api.IntegrationTests.V1/V2` exercise the current HTTP hosts, and `Api.IntegrationTests.Legacy` is compatibility coverage rather than the template for new tests.
- The SQL project is authoritative for schema. DataLib entities and `PortalDbContext.cs` are generated from its DACPAC; follow the scoped regeneration instruction for schema or generated-model work.
- Settings are persisted as namespace plus JSON, with known namespaces validated through `XtremeIdiots.Portal.Settings.Contracts.V1`; preserve the documented compatibility shim.
- Terraform uses an azurerm backend, dev/prd backend and tfvars pairs, AzureRM/AzureAD providers, and remote state from platform and portal foundation stacks. Preserve those interfaces and the API/App Service/SQL/APIM ownership split.
- Follow the [PR event matrix](../README.md#route-to-live). Reserve `build-and-test` for PR Verify source validation. Keep PR Controls separate: `deploy-dev` uses same-run artifacts and `run-prd-plan` verifies the tested merge before planning. Do not cancel stateful jobs on label changes.

## Terraform toolchain

Commit each root's `.terraform-version` and `.terraform.lock.hcl`. Select the exact root CLI pin before invoking Terraform; normal initialization uses `-lockfile=readonly`. Regenerate provider selections only in a reviewed dependency-update PR; never commit state, plans, or `.terraform/`.
