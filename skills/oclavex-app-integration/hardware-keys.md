# The license on a YubiKey

The license is tied to a YubiKey, so the app works on whichever PC the key is plugged into, and nowhere else.
Oclavex checks the key's attestation (made inside a genuine YubiKey) before it issues the license. .NET only.

**Needs:** a YubiKey 5 series with firmware 5.7 or later (Linux also needs `pcscd`), and a vendor plan with
hardware keys (Professional, Flex, Enterprise or Evaluation). In the portal, the entitlement or offer requires a
YubiKey (the `oclavex-portal-setup` skill).

## .NET

Copy `code/dotnet/YubiKeySample/YubiKeyLicensing.cs` (and `ILicensing.cs`, or drop the interface). The copied file
needs both `Revenusion.Oclavex.Client.HardwareKeys` and `Revenusion.Oclavex.Client.OfflineStore`.

```csharp
await using var licensing = new YubiKeyLicensing("Your Company", options: null, licenseFolder);
var activated = await licensing.ActivateAsync(OclavexTenant.TenantUrl, activationCode, OclavexTenant.SigningKeys);
// activated.Problem == LicensingProblem.NoYubiKey: ask for the key, then call ActivateAsync again.
var checkedNow = await licensing.CheckAsync();   // before a licensed feature: is the same key still here?
```

- Every method returns a `LicensingResult`: `Succeeded`, a `LicensingProblem` the app's UI turns into its own
  message, and `Detail`, the server's or the key's explanation. On a key that requires a touch, a call waits up to 15 seconds for it.
- **The vendor name** (`"Your Company"`) labels the key on the YubiKey: use the company or product name, and never
  change it in a release. Another name means another key, and another seat.
- **Unbind before removing the key.** `UnbindAsync(tenantUrl, activationCode, signingKeys)` releases the seat first,
  then removes the key. Only the key can release its seat, so removing the key alone leaves the seat taken until the
  operator uses the portal's Release seat, or until the lease ends when the license has one.
- **Touch.** `new YubiKeyOptions { TouchPolicy = YubiKeyTouchPolicy.Always }` makes the key sign only after a touch
  (within 15 seconds). The policy is fixed when the key is created: changing it means unbinding and creating the key
  again.
- **Slots.** The key goes into a free retired PIV slot (hexadecimal 82 to 95, so `0x82` to `0x95` in code) and never touches slots 9A, 9C, 9D, 9E. If the
  customer's organization assigns slots, set `YubiKeyOptions.PreferredSlot`.
- **Offline.** `WriteRequestAsync` writes a request the key signs; `InstallResponseAsync` and `ReadInstalledAsync`
  install and read the license, with the key's challenge first.

## Refusals

`YubiKeyLicensing.Classify` maps the server's answer to a `LicensingProblem`:

| codeName or `Requires` | Problem |
|---|---|
| `hardware_key.attestation_refused` | `NotGenuine` |
| `hardware_key.proof_refused` | `ProofRefused` |
| `license.hardware_keys_not_licensed` | `PlanLacksHardwareKeys`: the vendor's plan has no hardware keys |
| `Requires` = `sign_in` or `verified_email` | `NeedsSignIn`: set the offer to Anonymous, or use a sign-in flow |
| `Requires` = `hardware_key_touch` | `NeedsTouch`: the license needs a key with touch |
| `resource.limit-exceeded`, `license.seat_limit_reached` | `NoFreeSeat`: unbind the old key, or the operator releases its seat |
| `license.forbidden_by_policy` | `ForbiddenByPolicy` |

A missing key, old firmware, the wrong key or no touch within the time come from the YubiKey itself and map to
`NoYubiKey`, `FirmwareTooOld`, `WrongYubiKey` and `NotTouched`.
