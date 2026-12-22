# .NET Support Strategy

## Target Frameworks

### Public Packages and Reusable Libraries
Reusable contracts, API clients, client-testing helpers, settings contracts, DataLib, and their library/test projects target both `net10.0` and `net11.0`:

```xml
<PropertyGroup>
  <TargetFrameworks>net10.0;net11.0</TargetFrameworks>
</PropertyGroup>
```

The public V1/V2 abstractions, API clients, API client testing package, and settings contracts keep .NET 10 consumer support while adding .NET 11 assets. Removing the prior `net9.0` assets is a breaking package-support change.

### API Hosts and Host Tests
The deployable V1 and V2 API hosts, their controller tests, and current and legacy HTTP integration tests target `net11.0`:

```xml
<PropertyGroup>
  <TargetFramework>net11.0</TargetFramework>
</PropertyGroup>
```

The DataLib remains multi-targeted for .NET 10 and .NET 11 and uses EF Core 10, allowing the same generated model to support both targets without changing the SQL-to-EF generation boundary.

## Dependencies
Use stable package versions compatible with the target frameworks. ASP.NET Core host and integration-test packages follow the .NET 11 runtime; EF Core and Microsoft.Extensions packages used by multi-targeted libraries retain .NET 10-compatible assets for .NET 10 consumers. No conditional package references are used unless a dependency cannot support both targets.

The APIs use the published `MX.Api.*` 3.0.1 packages, `MX.CodDemoReader` 2.0.1, and `MX.Observability.ApplicationInsights.AspNetCore` 2.0.1, each verified to publish `net10.0` and `net11.0` assets. Do not adopt the Invision API client or alter the V1 GeoLocation package while their upstream migration ordering remains in progress.

## Automated Updates
Dependabot is configured in `.github/dependabot.yml` to automatically handle minor and patch version updates. Major version updates are ignored and require manual review:

```yaml
ignore:
  - dependency-name: "*"
    update-types: ["version-update:semver-major"]
```

## Solution and CI/CD

The repository uses the XML solution format at `src/XtremeIdiots.Portal.Repository.slnx`. All projects use the SDK-style project format.

CI installs the .NET 10 and .NET 11 SDKs:

```yaml
dotnet-version: |
  10.0.x
  11.0.x
```

The .NET SDK is pinned to `11.0.101` in `global.json`. The .NET 11 SDK restores and builds the solution, tests both target frameworks of multi-targeted projects, packs public libraries with both `net10.0` and `net11.0` assets, and publishes the .NET 11 API hosts. Pull request verification also runs focused V1 and V2 integration tests.

## Package Versioning
The public packages previously shipped as `5.0.34` with `net9.0` and `net10.0` assets. Dropping .NET 9 assets requires the next package major version; `version.json` therefore advances to `6.0` so the automatic release workflow cannot label this breaking support change as a 5.x patch.

## App Service Runtime and Release Gate
The App Service team announced that [.NET 11 is generally available on App Service for Linux](https://azure.github.io/AppService/2026/11/11/dotnet11-python315-node26-ga.html) on November 11, 2026, and explicitly supports production workloads. The Microsoft.Web Linux stack metadata currently reports runtime `11` as not preview and not deprecated in both the production and development subscriptions; `az webapp list-runtimes --os linux` also lists `dotnet:11` in both.

The deployed production apps use the P0v3 App Service plan in UK South, and the development apps use B2 in Sweden Central. Read-only `az appservice list-locations` checks confirm those Linux plan SKUs are available in their respective regions. The runtime catalog is not region-specific; the GA announcement covers Linux App Service generally, while the regional SKU checks verify the actual hosting plans. Terraform therefore configures both API apps for .NET 11. The PR must include a production Terraform plan before merge; production deployment remains owned by the deployment workflow.

## CodeQL Coverage
CodeQL scanning remains enabled and its CI setup is updated to the .NET 10/.NET 11 SDKs. The .NET 11 migration's CodeQL build and analysis completed successfully in GitHub Actions.
