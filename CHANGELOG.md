# Changelog

The `oclavex` plugin and its skills. The plugin has its own version, apart from the SDKs it covers.

## Unreleased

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
