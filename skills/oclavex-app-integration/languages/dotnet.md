# .NET

The SDK targets .NET 10. The licensing code comes from `code/dotnet/`; this page has what goes around it.

## Packages

| The app uses | Packages |
|---|---|
| Activation and the license (every app) | `Revenusion.Oclavex.Client.LicenseConsumer`, `Revenusion.Oclavex.Client.LicenseConsumer.Connected` |
| `AnonymousAuthentication`, `ClientCredentialsAuthentication`, plans, usage, feedback | `Revenusion.Oclavex.Client.AspNetCore` (it brings the two above) |
| Offline activation by file | `Revenusion.Oclavex.Client.LicenseConsumer`, `Revenusion.Oclavex.Client.OfflineStore` |
| YubiKey | `Revenusion.Oclavex.Client.HardwareKeys`, `Revenusion.Oclavex.Client.AspNetCore`, and `Revenusion.Oclavex.Client.OfflineStore` for files |

Never add `Revenusion.Oclavex.Client.Admin` to the app the vendor ships: it changes the vendor's account and
needs an admin credential. It belongs in a back-office tool.

**Before the first release on nuget.org**, `dotnet add package` finds nothing. Then the user either references the
SDK projects from a checkout of the SDK repository, or packs a local feed at version `0.0.0-local`; the SDK's
README ("Installation") has both. Check with `dotnet package search Revenusion.Oclavex.Client.LicenseConsumer`
first, and use nuget.org when it is there.

## Namespaces

The samples' `using` lines are the reference: `Revenusion.Oclavex.Client.LicenseConsumer` (the builder, the
license), `Revenusion.Oclavex.Client.LicenseConsumer.Shared` (`IResult`), `Revenusion.Oclavex.Client.AspNetCore`
(authentication), `Revenusion.Oclavex.HttpConnector` (`OclavexClientFactory`, `ApiProblemDetailsException`),
`Revenusion.Oclavex.Client.LicenseConsumer.Monitoring` and `Revenusion.Oclavex.Client` (usage and plan types such
as `ConsumptionOutcome` and `AssetMeteredUsageStatusDto`). When a type doesn't resolve, search the copied file's
`using` lines before guessing.

## Settings

Tenant and keys come from the generated `OclavexTenant` files ([../connect.md](../connect.md)), never from
`appsettings.json`. A test activation code comes from user secrets:

```sh
dotnet user-secrets init
dotnet user-secrets set Oclavex:ActivationCode <code>
```

or from the variable `OCLAVEX_ACTIVATION_CODE`. A shipped app takes the code from its user.

An ASP.NET Core host that uses `ClientCredentialsAuthentication` keeps `LicenseConsumerClientSecret` in user secrets
during development and in an environment variable or the host's secret store in production.

## Logging

Pass the app's logger factory to the builder, at Warning and above:

```csharp
using var loggerFactory = LoggerFactory.Create(logging => logging
    .AddConsole()                                   // or the app's own providers
    .AddFilter("Revenusion.Oclavex", LogLevel.Warning));

var builder = new LicenseClientBuilder()
    // … the calls from the copied file …
    .UseLoggerFactory(loggerFactory);
```

In an app with dependency injection, take the host's `ILoggerFactory` and set the same filter in its logging
configuration. The SDK also publishes an `ActivitySource` and a `Meter` named `Oclavex.Consumer` for
OpenTelemetry. The SDK removes bearer tokens from its log lines, not activation codes: keep shipped apps at Warning.

## Check the result

Build the Debug (Sandbox) configuration and the Release configuration. Until a Production file exists, the Release
build must fail with `CS0117: 'OclavexTenant' does not contain a definition for …`: that's the guard working, not
a bug.
