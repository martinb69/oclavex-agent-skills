# .NET

The licensing code comes from `code/dotnet/`; this page has what goes around it.

## Target frameworks

Every package an app embeds targets `netstandard2.0` and `net10.0`, except
`Revenusion.Oclavex.Client.AspNetCore`, which is `net10.0` only. The two vendor-side packages,
`Revenusion.Oclavex.Client.Admin` and `Revenusion.Oclavex.DtoModels.Admin`, are `netstandard2.0` only. The SDK's README names .NET Framework, Unity, MAUI and mobile apps as the `netstandard2.0` targets.
Check the app's `TargetFramework` before you copy anything.

| The app targets | What changes |
|---|---|
| `net10.0` | Nothing: copy the files as they are. |
| `net8.0` (or 9) | In `YubiKeyLicensing.cs`, `X509CertificateLoader.LoadCertificate(bytes)` is .NET 9+: use `new X509Certificate2(bytes)` on .NET 8. |
| .NET Framework, Unity, other `netstandard2.0` hosts | `<LangVersion>latest</LangVersion>` in the project, because the files use newer C# syntax. A few newer APIs need their older form; see below. |

`AnonymousAuthentication`, which every flow without a user uses (the machine flow too,
[../sign-in.md](../sign-in.md#machine)), is in `Revenusion.Oclavex.HttpConnector`, which every target gets through
`Revenusion.Oclavex.Client.LicenseConsumer.Connected`. No copied file needs the `AspNetCore` package.

**On .NET Framework**, build after copying and fix each error with the older equivalent. These are the ones in
the current files:

| Error | Older form |
|---|---|
| `ArgumentOutOfRangeException.ThrowIfLessThan` / `ThrowIfGreaterThan` (`PlanLicensing.cs`) | `if (rating < 1 \|\| rating > 5) throw new ArgumentOutOfRangeException(nameof(rating));` |
| `ExceptionDispatchInfo.Throw(failure)` (`PlanLicensing.cs`) | `ExceptionDispatchInfo.Capture(failure).Throw();` |
| `IsExternalInit` is not defined (the `record` types in `YubiKeyLicensing.cs`) | add `namespace System.Runtime.CompilerServices { internal static class IsExternalInit { } }` to the project |
| No `Deconstruct` for `KeyValuePair` (`foreach (var (keyId, publicKey) in signingKeys)`, in `OfflineLicensing.cs` and `YubiKeyLicensing.cs`) | `foreach (var (keyId, publicKey) in signingKeys.Select(pair => (pair.Key, pair.Value)))` |
| `FirstOrDefault` can't be inferred on `certificate.Extensions` (`YubiKeyLicensing.cs`) | `certificate.Extensions.Cast<X509Extension>().FirstOrDefault(…)` |

The copied files also rely on two project settings the samples have: `<ImplicitUsings>enable</ImplicitUsings>`
and `<Nullable>enable</Nullable>`. In a project without them, add the missing `using` lines (`System`,
`System.Collections.Generic`, `System.Threading`, `System.Threading.Tasks`) and enable nullable in the file with
`#nullable enable`. Build after copying: the list above covers the errors known for `net8.0` and `net481`, and a
newer sample file can add one.

## Packages

| The app uses | Packages |
|---|---|
| Activation and the license (every app) | `Revenusion.Oclavex.Client.LicenseConsumer`, `Revenusion.Oclavex.Client.LicenseConsumer.Connected` |
| Plans, usage, ratings and feedback | the same two: they hang off the license session |
| `AnonymousAuthentication`, `ClientCredentialsAuthentication` | the same two: they bring `Revenusion.Oclavex.HttpConnector`, where both live |
| Dependency injection in an ASP.NET Core or generic host | `Revenusion.Oclavex.Client.AspNetCore` (`net10.0` only; it brings the two above) |
| Offline activation by file | `Revenusion.Oclavex.Client.LicenseConsumer`, `Revenusion.Oclavex.Client.OfflineStore` |
| YubiKey | `Revenusion.Oclavex.Client.HardwareKeys`, and `Revenusion.Oclavex.Client.OfflineStore` for files |

Keep `Revenusion.Oclavex.Client.Admin` out of the app the vendor ships. The admin package signs in with an API
client secret, and anyone holding a copy of the app could extract that secret and use it to change the vendor's
products, plans and entitlements. Use the admin package only in the vendor's own back-office tools.

The packages are on nuget.org as the `0.1.0-beta` pre-release, so each install command carries `--prerelease`:
`dotnet add package <id> --prerelease`. To test an unreleased local build of the SDK, reference the SDK projects from a
checkout of the SDK repository or pack a local feed at version `0.0.0-local` (the SDK's README, "From source", has both).

**A local feed and the global NuGet cache.** NuGet keeps every version it has restored in its global cache, so a stale
`0.0.0-local` from an earlier build beats a fresh pack, and the app then fails at activation (400 `validation.failed`
on the fingerprint). After you pack, do one of these: set `NUGET_PACKAGES` to a folder inside the app, run
`dotnet nuget locals all --clear`, or pack under a new version each time (`0.0.0-local.2`).

## Namespaces

The samples' `using` lines are the reference: `Revenusion.Oclavex.Client.LicenseConsumer` (the builder, the
license), `Revenusion.Oclavex.Client.LicenseConsumer.Shared` (`IResult`), `Revenusion.Oclavex.HttpConnector`
(`OclavexClientFactory`, `AnonymousAuthentication`, `ClientCredentialsAuthentication`, `IAuthenticationProvider`,
`ApiProblemDetailsException`),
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

Add `Microsoft.Extensions.Logging.Console` at the major version of the app's target framework: `--version 8.*` on
`net8.0`, `9.*` on `net9.0`, `10.*` on `net10.0`. A bare `dotnet add package` takes the newest major, and a .NET 8 app
that gets 11.0.0 restores with NuGet warnings. The SDK itself references `Microsoft.Extensions.Logging.Abstractions`
10.0.8 on `net10.0` and 8.0.2 on `netstandard2.0`.

```csharp
using var loggerFactory = LoggerFactory.Create(logging => logging
    .AddConsole()                                   // from Microsoft.Extensions.Logging.Console, or the app's own providers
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
