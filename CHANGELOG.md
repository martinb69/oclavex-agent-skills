# Changelog

The `oclavex` plugin and its skills. The plugin has its own version, apart from the SDKs it covers.

## Unreleased

- The REST page says how to read the dates in a license: `0` is "none", and `grace_exp` counts only after `exp`. A client that
  followed the old sentence refused every license without a grace period. It also names the borrow call.
- The plans page says how an app picks up a plan change that waited for approval.
- Releasing in .NET: the result is a `LicenseReleaseDto`, with when the seat frees. The old snippet didn't compile.
- New text on check-ins, the lease and offline time, on promotions and promo codes, and on the license key that an order
  from an offer already has.
- The metering page says which figure to show a customer: `Allowance`, not `Limit`. The feedback page lists every reply address
  in the order Oclavex uses. The page now names the meter the way the portal does.
- A seat that a device gives back during a borrow frees by itself when the borrow ends, so the skills no longer send the
  user to the operator for it. That is still needed on a license without a lease time.
- Portal labels follow the portal: Seats, Maximum number of device activations, Floating license, Meters and credits.
- The sample copies are those of the .NET SDK `0.1.0-beta.3`, the version on nuget.org.
- The C library is not described as downloadable any more. The offline page says that a request file carries the computer's name.
- A license activated for a signed-in user is kept for that person: `UserTokenLicensing.cs` takes the user's id and calls
  `UseSignedInUser`, and the sign-in page says what to do when several people use one device.
- Releasing a license is described as the server does it now: the seat stays counted while a copy of the license file
  could still work offline, and `POST activations/release` answers `200` with `seatFreed` and `seatFreesAt`.
- The REST page sends the `X-Answer-Nonce` header the server now requires on activations, renewals, borrows and usage
  calls, and says how to check the signed answer.

## 0.1.0

- The plugin moved out of the .NET SDK repository into this one, with its history. It now carries its own version;
  until 0.1.0 it took the .NET SDK's version (last: `0.1.0-beta.2`).
- Install it from this repository: `/plugin marketplace add martinb69/oclavex-agent-skills`, then
  `/plugin install oclavex@oclavex`.
- The sample copies come from each SDK repository at the commit pinned in `samples.json`.
