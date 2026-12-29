# Counted usage

A metered feature has an allowance per period (for example 100 PDF exports a month, starting again at 00:00 UTC on
the 1st). Oclavex counts the usage; the plan's tiers decide what happens past the allowance: refuse, allow and count
as overage, or warn. The vendor sets that up in the portal (the `oclavex-portal-setup` skill).

The calls are in `code/dotnet/ConsumerDemo/PlanLicensing.cs`: `ExportAsync`, `RecordExportsAsync` and
`GetUsageAsync`. Both ways to count below can live in one app.

## Ask first: `ConsumeAsync`

For usage that hasn't happened yet: the app asks, and acts only when Oclavex says yes.

```csharp
var result = await client.Session.AssetConsumption.ConsumeAsync(
    license.LicenseValidation.CurrentSession, "pdf.exports", amount, idempotencyKey, cancellationToken);
```

Branch on `result.Outcome`, never on `IsSuccess` alone:

| `ConsumptionOutcome` | Means | The app |
|---|---|---|
| `Accepted` | Counted | does the work |
| `Refused` | Not counted: the allowance is used up under a refusing tier, or the server refused the request | doesn't do it; shows why (`Status`, or `ErrorCodeName`) |
| `Unavailable` | No answer (network, timeout, 5xx, 408, 429): Oclavex may or may not have counted it | doesn't do it; a retry of **the same** usage must send `result.IdempotencyKey` again, so Oclavex counts it once |

- Keep the key of an unanswered request and send it again only for the same usage; any other usage gets a new key
  (pass null and the SDK makes one). `PlanLicensing.ExportAsync` shows the pattern.
- `PreviewConsumeAsync` asks without counting, for example to grey out a button. It promises nothing.
- Near the limit the status reports a Warning level when the plan has a warning tier: show it as "almost used up".

## Report afterwards: the meter

For usage that already happened, for example while offline: add it to the license's meter, and the SDK sends it in
the background.

```csharp
license.AssetMonitoring?.GetByFeatureMetric("pdf.exports")?.Increment(count);
await client.FlushAsync(); // send now instead of later
```

- Oclavex counts reported usage whatever the limit, since it already happened.
- `FlushAsync` doesn't report failures. To confirm, read the count back with `GetUsageStatusAsync`.
- Unsent usage waits in memory and is lost when the app ends, unless the builder has
  `UseFileTransactionStore(folder)`. Use it in any app that may close while offline; put the folder in the user's
  app data.
- `UseFeature(license, code)` from [activation.md](activation.md) already counts one use for a feature with a
  metric. Don't count the same use twice with both.
- Disposing the client sends what is still waiting.

## Show the usage

`Session.AssetConsumption.GetUsageStatusAsync(session, metric)` returns `AssetMeteredUsageStatusDto`: used
(`CurrentValue`), `Allowance`, the current tier and its policy, and when the period resets (`PeriodResetAt`).

- **Show "used of `Allowance`".** `Allowance` is where Oclavex refuses the use or counts it as overage. It is null when there is
  no such point: then show only what was used. `Limit` is only the end of the tier the usage is in now: on a plan that warns
  at 16 of 20, `Limit` is 16 until the warning starts.
- Both already include any add-on grant, after a refresh.
- A metric the license doesn't track fails with `ErrorCodeName` `license.metric_not_tracked`.

## C and C++

`oclavex_consume`, `oclavex_preview_consume`, `oclavex_get_usage_status` and `oclavex_report_asset_usage` do the
same; see [languages/c-cpp.md](languages/c-cpp.md).
