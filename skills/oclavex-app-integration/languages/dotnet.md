# .NET

The licensing code comes from `code/dotnet/`; this page has what goes around it.

## Target frameworks

Every package targets `netstandard2.0` and `net10.0`, except `Revenusion.Oclavex.Client.AspNetCore`, which is
`net10.0` only. The SDK's README names .NET Framework, Unity, MAUI and mobile apps as the `netstandard2.0` targets.
What the SDK's release check actually exercises: .NET 10 and .NET 8 are built and run (offline validation and an
online activation), a .NET Framework 4.8.1 app is built but not run. Tell the user when their target is outside
that, for example an older .NET Framework or Unity. Check the app's `TargetFramework` before you copy anything.

| The app targets | What changes |
|---|---|
| `net10.0` | Nothing: copy the files as they are. |
| `net8.0` (or 9) | No `AspNetCore` package: replace `AnonymousAuthentication` (below). In `YubiKeyLicensing.cs`, `X509CertificateLoader.LoadCertificate(bytes)` is .NET 9+: use `new X509Certificate2(bytes)` on .NET 8. |
| .NET Framework, Unity, other `netstandard2.0` hosts | As for .NET 8, plus `<LangVersion>latest</LangVersion>` in the project, because the files use newer C# syntax. A few newer APIs need their older form; see below. |

**Without the `AspNetCore` package**, add this class to the app and use `new NoBearer()` wherever a copied file says
`new AnonymousAuthentication()`; drop its `using Revenusion.Oclavex.Client.AspNetCore;` line:

```csharp
using Revenusion.Oclavex.HttpConnector;

// Sends requests without a bearer token: the app activates with the activation code alone.
public sealed class NoBearer : IAuthenticationProvider
{
    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult("");
}
```

`ClientCredentialsAuthentication` (the machine flow, [../sign-in.md](../sign-in.md#machine)) is in the same
`net10.0` package, so that flow needs a .NET 10 service.

**On .NET Framework**, build after copying and fix each error with the older equivalent. These are the ones in
the current files:

| Error | Older form |
|---|---|
| `ArgumentOutOfRangeException.ThrowIfLessThan` / `ThrowIfGreaterThan` (`PlanLicensing.cs`) | `if (rating < 1 \|\| rating > 5) throw new ArgumentOutOfRangeException(nameof(rating));` |
| `ExceptionDispatchInfo.Throw(failure)` (`PlanLicensing.cs`) | `ExceptionDispatchInfo.Capture(failure).Throw();` |
| `IsExternalInit` is not defined (the `record` types in `YubiKeyLicensing.cs`) | add `namespace System.Runtime.CompilerServices { internal static class IsExternalInit { } }` to the project |
| No `Deconstruct` for `KeyValuePair` (`foreach (var (keyId, publicKey) in signingKeys)`, in `OfflineLicensing.cs` and `YubiKeyLicensing.cs`) | `foreach (var (keyId, publicKey) in signingKeys.Select(pair => (pair.Key, pair.Value)))` |
| `FirstOrDefault` can't be inferred on `certificate.Extensions` (`YubiKeyLicensing.cs`) | `certificate.Extensions.Cast<X509Extension>().FirstOrDefault(…)` |

With these, every copied file except `MachineLicensing.cs` builds for `net8.0` and `net481`.

## Packages

| The app uses | Packages |
|---|---|
| Activation and the license (every app) | `Revenusion.Oclavex.Client.LicenseConsumer`, `Revenusion.Oclavex.Client.LicenseConsumer.Connected` |
| Plans, usage, ratings and feedback | the same two: they hang off the license session |
| `AnonymousAuthentication`, `ClientCredentialsAuthentication`, dependency injection in ASP.NET Core | `Revenusion.Oclavex.Client.AspNetCore` (`net10.0` only; it brings the two above) |
| Offline activation by file | `Revenusion.Oclavex.Client.LicenseConsumer`, `Revenusion.Oclavex.Client.OfflineStore` |
| YubiKey | `Revenusion.Oclavex.Client.HardwareKeys`, and `Revenusion.Oclavex.Client.OfflineStore` for files |

The copied files that activate without a sign-in use `AnonymousAuthentication` (all but `OfflineLicensing.cs`,
`UserTokenLicensing.cs` and `MachineLicensing.cs`): on .NET 10 add `Revenusion.Oclavex.Client.AspNetCore`, on any
other target use `NoBearer` from above.

Never add `Revenusion.Oclavex.Client.Admin` to the app the vendor ships: it changes the vendor's account and
needs an admin credential. It belongs in a back-office tool.

**Before the first release on nuget.org**, `dotnet add package` finds nothing. Then the user either references the
SDK projects from a checkout of the SDK repository, or packs a local feed at version `0.0.0-local`; the SDK's
README ("Installation") has both. Check with `dotnet package search Revenusion.Oclavex.Client.LicenseConsumer`
first, and use nuget.org when it is there.

## Namespaces

The samples' `using` lines are the reference: `Revenusion.Oclavex.Client.LicenseConsumer` (the builder, the
license), `Revenusion.Oclavex.Client.LicenseConsumer.Shared` (`IResult`), `Revenusion.Oclavex.Client.AspNetCore`
(authentication, .NET 10 only), `Revenusion.Oclavex.HttpConnector` (`OclavexClientFactory`,
`IAuthenticationProvider`, `ApiProblemDetailsException`),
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
