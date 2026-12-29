# Plans, the trial and plan changes

A plan sets each feature's value on the entitlement. The license carries those **values**, never the plan's name,
so the app gates on features as usual ([activation.md](activation.md)) and asks Oclavex for the plans only when it
wants to show them.

Copy `code/dotnet/ConsumerDemo/PlanLicensing.cs` (and `ILicensing.cs`, or drop the interface). Create one instance
for the app's lifetime and dispose it on exit. The plan calls sign in with the license's own token: no account, no
secret.

| The app wants to | Call | Returns |
|---|---|---|
| Show the plan, and the trial | `Session.Plans.GetPlanAsync()` | `MyPlanContextDto`: the plan, the trial's plan and end, the plan after it |
| Change plan | `Session.Plans.RequestPlanChangeAsync(planName)` | `PlanChangeRequestDto`: applied now, or waiting for approval |
| List its requests | `Session.Plans.ListPlanChangeRequestsAsync()` | the entitlement's requests |
| Use the new plan's values | `Session.RefreshLicenseAsync()`, then `AccessLicenseAsync()` | the refreshed license |

## Offline

The three plan calls ask Oclavex, so they need the network. The license's feature values don't: gate on the stored
license as usual ([activation.md](activation.md)). Offline, each plan call in `PlanLicensing` throws:
`HttpRequestException`, `TaskCanceledException` on a timeout, or `InvalidOperationException` when there is no
license. A call that isn't caught ends the app. Catch these where the app shows the plan, and show a plain message
such as "Can't reach Oclavex. Your features still work." instead of the plan name.

## The trial

A trial belongs to an entitlement the customer has: for example 14 days of Pro from the **first activation**, then
Starter unless they choose another plan.

- The license carries the trial plan's values while it runs. Show the trial's plan and end from
  `GetPlanAsync()`, not from the token: on an Evaluation, Sandbox or Staging tenant no date in a license is later
  than two weeks out.
- When the trial ends, the next refresh brings the following plan's values; the app needs no restart. Refresh on a
  timer (for example hourly) or at start-up.
- A plan change during the trial ends the trial at once.
- A trial is not a try: a try is for visitors without a code ([sign-in.md](sign-in.md#anonymous-try)).

## Plan changes

The entitlement's policy decides what a request does: applied at once, or held until the vendor approves it under
**Plan requests** in the portal. After a change that was applied at once, call the refresh.

**A waiting request needs code of its own, or the customer pays for a plan the app doesn't give.** `GetPlanAsync()` asks the
server, so after the approval it names the new plan at once, while the features still come from the license stored on the
device. A restart changes nothing. Without a refresh the new values arrive at the next check-in, up to 30 days later on a
new entitlement. So wherever the app shows the plan (at start, and on the plan screen), also call
`ListPlanChangeRequestsAsync()`, and refresh **once** when a request has `Applied` true and a `ReviewedAt` later than the
license's `LicenseValidation.LicensePeriod.IssuedAt`:

```csharp
var requests = await session.Plans.ListPlanChangeRequestsAsync();
if (requests.Value?.Any(request => request.Applied && request.ReviewedAt > license.LicenseValidation.LicensePeriod.IssuedAt) == true)
{
    await session.RefreshLicenseAsync();
    license = (await session.AccessLicenseAsync()).Value ?? license;
}
```

Don't refresh at every start: a refresh activates again, so it needs the network and may ask the user to sign in. A comment in
`PlanLicensing.cs` says that renewals keep the old plan's values; that is out of date.

Oclavex refuses a change to the plan the entitlement is already on (during a trial: the plan the trial returns
to), and a second request while one is waiting. Show the server's reason from the exception.
