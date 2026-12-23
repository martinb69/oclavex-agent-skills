---
name: oclavex-app-integration
description: Adds Oclavex licensing to an app - stores the tenant and pinned signing keys per environment (Production, Sandbox, CI), picks the activation flow (code, try, email, sign-in, user token, service), writes the activation, feature gates, plans and trial, metered usage, ratings and feedback, offline (file) activation and YubiKey code, and runs it once against the sandbox tenant. Use for Oclavex SDK (.NET, C/C++) or REST work in a code project, refreshing signing keys, or an Oclavex error in an app such as 409 license.seat_limit_reached, license.authentication_required, license.try_ended, operation.pending, or "signed by key ... which this application does not pin". For portal setup, use oclavex-portal-setup.
license: Apache-2.0
---

# Oclavex app integration

You add Oclavex licensing to the user's app: the app activates a license, checks it, and uses what it grants.
Read the part a step needs before you write code for it; don't load them all.

## Ground rules

- **Secrets stay out of source and chat.** Activation codes, client secrets and user tokens go to the customer's
  input, user secrets, environment variables or the CI secret store. Never write one into a source file, a
  committed config file or a log message.
- **Signing keys and the tenant are built into the code**, one generated file per environment, chosen at build time.
  Never read signing keys from a file or variable the app's user can change: a swapped key lets anyone sign their
  own license. [connect.md](connect.md) has the layout.
- **Ask, don't guess, the environment.** The user says whether a tenant is for the Production, Sandbox or CI build.
  CI usually shares the sandbox tenant, so neither the portal nor the host name can tell.
- **Copy the samples, don't invent the API.** `code/` holds the SDK samples' licensing files for this SDK version.
  Copy the one that fits, adapt its namespace, and keep its calls. If a name in this skill and in `code/` differ,
  `code/` is right.
- **Every test run releases its license.** A test activation takes one of the entitlement's seats. After a run,
  release the session ([activation.md](activation.md#release-the-seat)).

## Steps

1. **Connect.** Store the tenant and keys for each environment: [connect.md](connect.md). Nothing else works
   without it. If the user has no product, offer or activation code yet, hand over to the `oclavex-portal-setup`
   skill first.
2. **Pick the flow.** How does the app know its user? [sign-in.md](sign-in.md). Activating with a code alone is
   the common case.
3. **Activate, verify, gate, release:** [activation.md](activation.md). Turn on logging at Warning there.
4. **Add what the product sells**, each only when the user needs it:

   | The app needs | Read |
   |---|---|
   | Plans, a trial, plan changes | [plans.md](plans.md) |
   | Counted usage with a monthly allowance | [metering.md](metering.md) |
   | Ratings and feedback from customers | [feedback.md](feedback.md) |
   | A device that never goes online | [offline.md](offline.md) |
   | The license on a YubiKey | [hardware-keys.md](hardware-keys.md) |

5. **Run it once against Sandbox**, with a test activation code from user secrets or an environment variable,
   show the user what the license grants, then release the seat.

## Languages

| Language | Read | Covers |
|---|---|---|
| .NET | [languages/dotnet.md](languages/dotnet.md) | every part |
| C, C++ | [languages/c-cpp.md](languages/c-cpp.md) | connect, activation, metering, offline import; nothing else |
| Anything else | [languages/rest.md](languages/rest.md) | the HTTP calls the SDK makes, for activation, plans, metering, feedback |

If a part isn't available in the user's language, say so. Don't fill the gap with untested calls of your own.

## Errors

Every API error carries a `codeName`, and an activation refusal may carry `Requires`. Find the row, then read the
part it names.

| codeName or message | Means | Part |
|---|---|---|
| `license.seat_limit_reached` (409), "Every seat on this license is in use" | All seats taken, often by a test run | [activation.md](activation.md#release-the-seat) |
| "signed by key '…', which this application does not pin" | The tenant's signing key rotated (weekly on sandbox and staging) | [connect.md](connect.md#refresh-the-keys) |
| "pin every live key with its id" | A single key was pinned without its key id | [connect.md](connect.md#the-keys) |
| A key starting with `MIIBIjAN` is refused | SPKI format; the SDK takes PKCS#1 (`MIIBCgKCAQEA…`) | [connect.md](connect.md#the-keys) |
| `license.authentication_required` (401), `Requires` = `sign_in` or `verified_email` | The offer needs a sign-in or a confirmed email | [sign-in.md](sign-in.md) |
| `license.forbidden_by_policy` (403) | A code sent with "use the signed-in user's license", or a policy refusal | [sign-in.md](sign-in.md#user-token) |
| `license.try_ended` (403) | The device used its try | [sign-in.md](sign-in.md#anonymous-try) |
| `operation.pending` (409) | Waiting for the emailed confirmation link | [sign-in.md](sign-in.md#activation-email) |
| `license.no_permission` (403) on ratings | The vendor's plan has no user ratings | [feedback.md](feedback.md) |
| `hardware_key.*`, `license.hardware_keys_not_licensed` | YubiKey refusals | [hardware-keys.md](hardware-keys.md) |
| `sdk.offline_lease_expired`, `Requires` = `online_check_in` | The device was offline past its lease. The license works again after one check-in | [activation.md](activation.md#offline-start-and-the-lease) |
| `sdk.stored_license_inactive` | The license on the device has ended, isn't valid yet, doesn't cover this version or isn't signed by a pinned key, and the server couldn't be asked for a new one | [activation.md](activation.md#offline-start-and-the-lease) |
| `sdk.stored_license_for_another_device` | The stored license was issued for another device (a copied license folder). It isn't served here | [activation.md](activation.md#offline-start-and-the-lease) |
| `sdk.release_not_possible_here` | A device activated from a file can't release over the network, so its seat stays held. The vendor frees it under Activations | [offline.md](offline.md#the-response-takes-a-seat) |
| A license that ends within two weeks | An Evaluation tenant (14 days from each activation or renewal), or a Sandbox or Staging tenant (no later than its signing key) | [activation.md](activation.md#evaluation-tenants) |

When the error isn't in the table, show the user the server's own explanation (the problem's `detail`) and the
`codeName`, and include a `traceId` when the error has one: Oclavex support can search their logs by it.

Concepts (products, plans, entitlements, sessions) are explained at https://oclavex.com/docs/.
