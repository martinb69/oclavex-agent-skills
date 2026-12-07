# Metered features, quotas and add-ons

Metering needs a tenant plan with usage metering (Evaluation, Professional, Flex or Enterprise). On a plan without
it, the portal refuses the meter (**+ Create** below), and the app's usage calls get
`403 license.usage_metering_not_licensed`.

## A metered feature, step by step

1. **Feature.** Create it with type **Metered** (incremental), and a unit such as "images" or "exports".
2. **Monitored asset.** Saving the feature does **not** create its meter. The feature list's **Usage tracking**
   column shows **+ Create**: click it, and the **Create monitored asset** dialog opens with the metric name, unit
   and type filled in. Save it.
3. **Period.** On the product's **Monitoring** tab, open the monitored asset and its **Usage quota** card, and add
   the metered usage there. It is created at once, with
   Period **Month** and **Resets at the calendar boundary** (00:00 UTC on the 1st). Change it only if the operator
   wants another period.
4. **Allowance per plan.** In the plan grid, give the metered feature the value option **Tiered absolute** and set
   its tiers per plan. A new tier starts as "Default" 0–N with Quota Level **None** and Policy **None**: that's the
   included allowance. Add a second tier for what happens past it (see below).
5. **Publish the plan set revision** again (⋮ → Lifecycle → Set Published), or the new values reach no entitlement.

Use the `{ }` icon on a revision only to read its raw JSON; the quota tiers live on the Monitoring tab and in the
plan grid. A policy list that is cut off can be scrolled with the keyboard.

## Which Quota Level and Policy

The portal's labels differ from the API names in the docs:

| Portal label | API name |
|---|---|
| Quota Level: None, Normal, Warning, Critical, **Over usage** | `QuotaUsageLevel`: `None`, `Normal`, `Warning`, `Critical`, `OverUsage` |
| Policy: None, **Notify only**, **Allow with overage**, Allow with grace (advisory), Rate limit (advisory), **Deny**, Suspend | `TierUsagePolicy`: `None`, `NotifyOnly`, `AllowWithOverage`, `AllowWithGrace`, `RateLimit`, `Deny`, `SuspendUsage` |

| The operator wants | Tier past the allowance |
|---|---|
| A hard limit: refuse past the allowance | Quota Level **Over usage**, Policy **Deny** |
| Let usage go on and count it as overage | Quota Level **Over usage**, Policy **Allow with overage** |
| A warning before the limit (for example from 80%) | an extra tier with Quota Level **Warning**, Policy **Notify only** |

Policy **None** on an **Over usage** tier also refuses, as Deny does; choose Deny anyway, so the intent is visible.
"Advisory" policies (grace, rate limit) are reported to the app but not enforced by Oclavex.

## Add-ons and promotions

1. **Create the add-on** under Catalog → Add-ons. Pick its **suite**: each add-on belongs to one suite. Add each feature with an **Operation**: Replace, **Add**,
   Multiply or Tiered. For "+500 images", use **Add 500**; check the result on the add-on's **Effective values** tab.
2. **Publish it** from its row menu. Only a published add-on can be granted. **Edit…** on a published add-on makes a
   draft with the same code; publishing that draft archives the old add-on, and entitlements that hold the old one
   keep its values.
3. **Grant it**, either way: **Grow → Add-on grants → New add-on grant** (choose the **Entitlement**, the **Add-on**,
   **Starts** and **Expires**), or on the entitlement: **Plan** tab → **Add-ons**, at the bottom below Custom override. Set
   **Starts** and **Expires**; times are stored as 00:00. To take a grant back, use **Remove add-on** on the
   entitlement's **Plan** tab → **Add-ons**; the grants page lists grants and doesn't remove them.
4. **Align the dates with the quota period.** Start and end a grant on period boundaries (for a monthly quota: 1
   November to 1 December). How a grant counts in a partly covered month is not documented yet, so don't promise a
   customer anything for a grant that starts mid-month.

An offer promotion changes what new orders get; an add-on grant changes one existing entitlement. To see the
effect, the app refreshes its license; the usage status then shows the new limit (for example 1,000 + 500 = 1,500).
