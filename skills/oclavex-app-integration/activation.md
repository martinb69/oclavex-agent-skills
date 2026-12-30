# Activate, verify, gate, release

A customer types the activation code they bought. The app sends it with a fingerprint of the device; Oclavex gives
the device one of the entitlement's seats and returns a **signed license token**. The app checks the signature
against the pinned keys, keeps the license, and gates features on it.

## .NET

Copy `code/dotnet/BasicSample/ActivationCodeLicensing.cs` into the app, change its namespace, and construct it
once for the app's lifetime with `OclavexTenant.TenantUrl`, the customer's activation code and
`OclavexTenant.SigningKeys` ([connect.md](connect.md)). For another flow than "code only", start from the
matching file in `code/dotnet/AuthFlows/` instead ([sign-in.md](sign-in.md)). Packages and logging are in
[languages/dotnet.md](languages/dotnet.md).

The files are written for .NET 10. On .NET 8, .NET Framework or another `netstandard2.0` host, apply the changes in
[languages/dotnet.md](languages/dotnet.md#target-frameworks) while you copy: .NET Framework needs a few older API
forms.

What the file does, and what to keep:

- `UsePublicKeys(signingKeys)` pins every key by id; a license Oclavex didn't sign is refused.
- `UseActivationCode(StaticActivationCodeProvider.Create(code))` supplies the code.
- `UseNodeId(DeviceNodeId.Create())` ties the seat to this device. Activating again from the same device reuses its
  seat.
- The device name: unless the code calls `UseDeviceName(name)` or `UseNoDeviceName()`, the SDK sends
  `Environment.MachineName` as the device's name, and the customer sees it on their Devices page. A computer's name is
  personal data. `BasicSample/ActivationCodeLicensing.cs` sends none by default; pass `deviceName` to `ActivationCodeLicensing` for a name
  the customer recognises, such as "Nora's laptop".
- `AnonymousAuthentication`: the app ships with no secret. It is in `Revenusion.Oclavex.HttpConnector`, so it works
  on every target framework.
- `UseLicenseStoreBuilder(...)` keeps the license on disk, in the user's app data (`%AppData%\<app>\License` on
  Windows, `~/.config/<app>/License` elsewhere). The next start is licensed from that copy without waiting on the
  network, offline too, until the license's lease ends. Keep it: without a store the license lives in memory only,
  and an app started offline or while the tenant is down is refused.
  A sign-in app starts offline too only when the SDK, not the app, asks for the login ([sign-in.md](sign-in.md#sign-in-callback)).
- `AccessLicenseAsync()` activates on the first call, then validates the license on every call and renews its lease
  on its own. Call it at start-up and whenever the app needs the license. Offline, it serves the stored license while
  `license.LicenseValidation.LeaseStatus` is `Fresh` or `Stale`; at `StaleLockout` the lease has ended and the
  device has to go online once. A license with no lease time serves offline for as long as it is valid; a subscription stops
  offline some days after its renewal date (14 on a new entitlement).
  `Unverifiable` means the SDK can't tell how fresh the license is (a missing time stamp, damaged metadata): treat
  it like `StaleLockout`, ask the user to go online once, and call `AccessLicenseAsync()` again.
  A refused offline start has a code: [Offline start and the lease](#offline-start-and-the-lease).
- Gate a **switch** feature (on or off, no metric) with `license.FeatureValidation.IsValidFeature(code)`.
  `UseFeature(license, code)` is for a feature with a metric: it returns false when the license doesn't grant the
  feature, and counts one use ([metering.md](metering.md)). On a switch feature it logs the Warning "Usage of feature
  … is not metered" once per run, because there is no metric to count.
- `Reason(result.Exception, result.ErrorMessage)` gives the server's own explanation of a failure. Show it to the
  user; branch on `result.ErrorCodeName` and `result.Requires`, not on the text.
- `DisposeAsync()` stops the SDK's background work and sends the usage it still holds; the seat stays held. Dispose
  on exit.

Feature values: `license.FeatureValidation.GetLicenseFeature(code)` returns the feature with its `Value` (for
example a number of seats) and `IsDenied`. Product custom properties marked Public are not signed, so show them but
don't gate on them.

### Where the customer's code lives

The customer types the code once. Keep it in the user's own app data (for example under
`Environment.SpecialFolder.ApplicationData`), never in the app's install folder or the repository. On the next start
the app activates with it again and gets the same seat.

## Offline start and the lease

When the network is gone, `AccessLicenseAsync()` serves the stored license, or fails with a code to branch on
(`result.ErrorCodeName`, `SdkErrorCodes` in the SDK):

| `ErrorCodeName` | Means | The app shows |
|---|---|---|
| `sdk.offline_lease_expired`, `result.Requires` = `online_check_in` | The lease ended before the license could check in | "Connect to the internet once to keep using this license." Offline start works again after the next check-in |
| `sdk.stored_license_inactive` | The stored license has ended, isn't valid yet, doesn't cover this version or isn't signed by a pinned key, and the server couldn't be asked for a new one | The server's reason when online; otherwise "Connect to the internet to check your license" |
| `sdk.stored_license_for_another_device` | The stored license was issued for another device (for example a copied license folder), so it isn't served here | "This license belongs to another device." The user goes online to get one for this device |
| `sdk.release_not_possible_here` | See [offline.md](offline.md#the-response-takes-a-seat) | Tell the user to ask the vendor to free the seat |

## Lease and refresh

- The SDK **checks in** by itself while the app runs: at the entitlement's check-in interval (30 days on a new one), at
  80% of the lease when that comes first, and on a subscription's renewal date. A check-in renews the lease and brings
  what changed since: a plan change, the end of a trial, a block. A missed check-in stops nothing until the lease ends.
- **A definite no stops the license**, even with a lease that still runs: the license is blocked, ended, on hold or moved to
  another device. The next `AccessLicenseAsync()` fails; show `Reason(...)`, the server's own sentence. When a hold
  is lifted, the SDK brings the license back by itself within its `LicenseRefreshInterval` (5 minutes by default; a restart
  doesn't shorten it). `Session.RefreshLicenseAsync()` asks at once.
- **Warn before an offline device stops.** When `license.LicenseValidation.LeaseStatus` is `Stale` and
  `LicenseValidation.LicensePeriod.OfflineDaysLeft` is 14 or less, show "Connect to the internet by …" with
  `LicensePeriod.OfflineUseEndsAt`. `OfflineDaysLeft` is null when the license never stops offline.
- To get **new values** at once (after a plan change, an add-on grant or the end of a trial), call
  `Session.RefreshLicenseAsync()` and then `AccessLicenseAsync()` again. `code/dotnet/ConsumerDemo/PlanLicensing.cs`
  shows it as `RefreshAsync`.

## Release the seat

`ReleaseSessionAsync()` on the license session releases the license on this device. It does not always free the seat
at once ([below](#when-the-seat-is-free-again)). It sends the usage the session still holds
first, so no `FlushAsync()` is needed before it. That upload is best effort and limited to a few seconds: if it fails, the SDK logs a Warning, still releases, and the
records go up with the license's next session when the builder has `UseFileTransactionStore(folder)`; without a
file store they are lost when the app exits. Release first, then dispose.
`ActivationCodeLicensing.cs` has `ReleaseAsync()`. The other copied files keep their session private and have no
release method, so add one that calls `ReleaseSessionAsync()` on the session (`_client.Session` in `PlanLicensing.cs`).
`code/dotnet/YubiKeySample/YubiKeyLicensing.cs` shows the call with its result checked. Call it:

- at the end of every test run the skill makes, in the same process that activated: a separate process that never used
  the license releases nothing;
- when the customer moves the license to another device ("deactivate" in the app's menu).

Call it only when the activation succeeded, and **check what it answers** before telling the user anything about the seat.
The result is an `IResult<LicenseReleaseDto?>`, whose value says whether the seat is free (`SeatFreed`, a `bool?`) and when it
will be (`SeatFreesAt`):

| The result | Means | The app says |
|---|---|---|
| `IsSuccess`, `Value.SeatFreed` true | Released, and the seat is free | "License released. The seat is free." |
| `IsSuccess`, `Value.SeatFreed` false, `Value.SeatFreesAt` set | Released; the seat frees when the lease would have ended | "License released. The seat frees on …" |
| `IsSuccess`, `Value.SeatFreed` false, no `SeatFreesAt` | Released; the seat stays counted until the vendor frees it | "License released. Ask the vendor to free the seat." |
| `IsSuccess`, `Value.SeatFreed` null | Released; the server didn't say what the seat does | "License released." |
| `IsSuccess`, `Value` null | This process never used the license, so nothing was sent and the seat may still be held | Nothing about the seat (a failed activation ends up here) |
| not `IsSuccess` | The seat is still held, for example the server was unreachable, or `sdk.release_not_possible_here` | The reason, and where to free it: **Activations → Release seat…** |

This is for the `ActivationCodeLicensing.cs` copy, which has `Reason`; the other copies have their own error text.

```csharp
var released = await licensing.ReleaseAsync();
if (released is { IsSuccess: true, Value: { } seat })
    Console.WriteLine(seat switch
    {
        { SeatFreed: true } => "License released. The seat is free.",
        { SeatFreed: false, SeatFreesAt: { } at } => $"License released. The seat frees on {at.ToLocalTime():g}.",
        { SeatFreed: false } => "License released. The seat stays in use until your vendor frees it.",
        _ => "License released.",
    });
else if (!released.IsSuccess)
    Console.WriteLine($"The seat is still held: {ActivationCodeLicensing.Reason(released.Exception, released.ErrorMessage)}. " +
                      "Free it in the portal under Activations, Release seat.");
```

Put the release at the end of a successful run, not in a `finally` that also runs after a failed activation, and don't
invent a setting to decide when to release.

### When the seat is free again

A copy of the license file can keep working offline, so the server keeps the seat counted for as long as that copy
could:

| The license | After a release, the seat is free |
|---|---|
| has a lease time | when the lease would have ended, or when the borrow ends if that is later |
| has no lease time, borrowed or not | once the operator frees it under **Activations**, or the customer resets the device |

Until then the same device can activate again on the seat it left. So a test run on one machine can activate, release
and activate again with one seat, while another machine may find every seat in use. Never tell the user that the seat
is free because the release succeeded.

If the seat holder is gone (a test machine, a deleted VM), the operator frees it in the portal under
**Activations**; that's the `oclavex-portal-setup` skill. Two clients on one PC (a REST script and the SDK) are two
devices, because their fingerprints differ.

## Evaluation tenants

On an Evaluation tenant every license ends 14 days after each activation or renewal, so a "perpetual" license shows
an end date two weeks out. On a Sandbox or Staging tenant a license ends no later than the key that signed it.
That's expected; production tenants don't do it. `license.LicenseValidation.NonProduction()` returns a
marking for a Sandbox or Staging license (the token's `environment` and `notice` claims) and for an evaluation license
(the `evaluation` claim, read as environment `Evaluation` with a default notice). It returns null on a production license:
show its notice when it isn't null.

## Logging

Turn on the SDK's logging at **Warning** and above (`UseLoggerFactory` on the builder, see
[languages/dotnet.md](languages/dotnet.md#logging)).

## Run it once

1. Build for Sandbox (Debug), with a test code from user secrets or `OCLAVEX_ACTIVATION_CODE`.
2. Run, and show the user the status, session id, lease and the features the license grants.
3. Release the session. Tell the user the license is released, and
   [when the seat is free again](#when-the-seat-is-free-again).

If activation fails, read the error table in [SKILL.md](SKILL.md#errors) before changing code: most first-run
failures are portal settings (product still Draft, security level, seats).
