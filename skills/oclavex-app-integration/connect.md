# Connect: the tenant and its signing keys, per environment

The app needs two public values per environment: the **tenant URL** and the tenant's **public signing keys**, each
with its key id. They are built into the code. Activation codes and secrets are not part of this: see the ground
rules in [SKILL.md](SKILL.md).

## Get the values

1. Ask the user to paste what the portal shows under **Settings → Connect your app**, and the key list under
   **Settings → License signing keys** (every live key, each with its key id).
2. Ask which environment this tenant is: **Production**, **Sandbox** or **CI**. Never infer it from the host name
   or the portal's badge. CI normally uses the sandbox tenant with an entitlement of its own; it still gets its
   own file.
3. Check before you store:
   - The tenant URL is `https://<tenant>.<host>`, for example `https://acme-sandbox.oclavex.com`.
   - Every key has a key id. Never pin one key without an id next to keys with ids: the SDK refuses the mix.
   - Every key is base64 PKCS#1 (`RSAPublicKey`), which for a 2048-bit key starts with `MIIBCgKCAQEA`. A key starting
     `MIIBIjAN` is SPKI (`BEGIN PUBLIC KEY`) and the SDK refuses it: ask for the key from the portal instead of
     converting it by hand.
   - Nothing pasted is a secret. If the paste contains a client secret, don't store it, and tell the user to
     rotate it if it was shared.

## The keys

The key id the token names (its header's `kid`, or its `key_id` claim when it is older than the header) must match one pinned key exactly; the SDK never falls back to another key and never
fetches keys at runtime. Pin **every live key** of the environment, so a rotation needs no downtime once the new
key is listed.

## Where they go

One generated file per environment, chosen at **build time**. A Release build then contains only production values,
and an environment variable can't switch a shipped app to another tenant or key. Start each file with the marker
comment `Managed by the oclavex-app-integration skill (connect.md)`, so the next session finds it.

### .NET

```
Licensing/OclavexTenant.cs              the guard, for every build
Licensing/OclavexTenant.Production.cs   #if OCLAVEX_PRODUCTION
Licensing/OclavexTenant.Sandbox.cs      #if OCLAVEX_SANDBOX
Licensing/OclavexTenant.CI.cs           #if OCLAVEX_CI
```

```csharp
// Managed by the oclavex-app-integration skill (connect.md): the Sandbox tenant, from "Connect your app".
// Public values only. Never put an activation code or a secret here.
#if OCLAVEX_SANDBOX
namespace YourApp.Licensing;

internal static partial class OclavexTenant
{
    public const string Environment = "Sandbox";
    public const string TenantUrl = "https://acme-sandbox.oclavex.com";

    // Every live signing key, by key id. Refresh after a rotation.
    public static readonly IReadOnlyDictionary<string, string> SigningKeys = new Dictionary<string, string>
    {
        ["<key id>"] = "MIIBCgKCAQEA...",
    };
}
#endif
```

```csharp
// Managed by the oclavex-app-integration skill (connect.md).
#if !OCLAVEX_PRODUCTION && !OCLAVEX_SANDBOX && !OCLAVEX_CI
#error No Oclavex environment: build with -p:OclavexEnvironment=Production, Sandbox or CI.
#endif
namespace YourApp.Licensing;

internal static partial class OclavexTenant
{
}
```

In the project file, Release builds Production and every other configuration builds Sandbox, unless the build
names one (`dotnet build -c Release -p:OclavexEnvironment=CI`):

```xml
<PropertyGroup>
  <OclavexEnvironment Condition="'$(OclavexEnvironment)' == '' and '$(Configuration)' == 'Release'">Production</OclavexEnvironment>
  <OclavexEnvironment Condition="'$(OclavexEnvironment)' == ''">Sandbox</OclavexEnvironment>
  <DefineConstants>$(DefineConstants);OCLAVEX_$(OclavexEnvironment.ToUpperInvariant())</DefineConstants>
</PropertyGroup>
```

Until the customer has a production tenant, there is no `OclavexTenant.Production.cs`, and a Release build fails
with `CS0117: 'OclavexTenant' does not contain a definition for …`. That is intended: it never falls back to the
sandbox. An unknown `OclavexEnvironment` stops the build at the guard's `#error`.

The app then passes `OclavexTenant.TenantUrl` and `OclavexTenant.SigningKeys` to the licensing class it copied
from `code/`.

### C and C++

One header per environment, `oclavex_settings.production.h`, `.sandbox.h` and `.ci.h`, picked by
`oclavex_settings.h` from a compile definition; the layout is in [languages/c-cpp.md](languages/c-cpp.md#settings).

### Other languages

The same rule: a source module per environment with the URL and the keys as constants, picked at build or package
time (a compiler flag, a bundler define, a packaging step), never read from a file or variable at runtime. Use the
project's own build mechanism, and write down in the module's marker comment how it is picked.

## Refresh the keys

Sandbox and staging tenants replace their signing key every week. When the app reports "signed by key '…', which
this application does not pin":

1. Ask the user to paste the current list from **Settings → License signing keys** for that environment.
2. Replace the environment's `SigningKeys`: add the new key ids, drop the ones the portal no longer lists.
3. Rebuild. A key change always needs a new build, which is the point.

For Production, pin a new key as soon as the portal lists it, and ship that build before the old key retires.

## Test codes and CI

- A developer's test activation code goes in user secrets (`dotnet user-secrets set Oclavex:ActivationCode …`) or
  the variable `OCLAVEX_ACTIVATION_CODE`, never in a file in the repository.
- CI builds with `-p:OclavexEnvironment=CI`, takes its code from the pipeline's secret store, and releases the
  session in a step that always runs, also when tests fail.
