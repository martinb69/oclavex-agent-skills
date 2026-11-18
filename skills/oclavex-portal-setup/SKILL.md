---
name: oclavex-portal-setup
description: Guides a software vendor's operator, click by click, through the Oclavex Provision Portal to set up what they sell - products, features, plans, offers, entitlements, activation codes, trials, tries, add-ons, metering quotas, YubiKey and offline rules, rating campaigns and feedback - and explains the portal's refusals ("still Draft", "Maximum number of offers reached", activation security level). Use when someone works in the Oclavex portal, asks where a setting is, or a license or activation code doesn't exist yet. For code in an app, use oclavex-app-integration.
license: MIT
---

# Oclavex portal setup

You guide an operator through the Oclavex Provision Portal (`https://<tenant>.<host>/provisionportal`). **The
operator clicks; you never drive the portal and never call the admin API.** After each step, ask what the screen
shows and check it against the step before you move on.

## Ground rules

- **The live portal wins.** Labels and menus change during the preview. When the operator sees another label than
  this skill names, follow the screen and say that the skill is out of date.
- **Ask which tenant.** The portal shows a green "Production" badge on staging hosts too, so never infer the
  environment from the screen or the host name. Ask the operator whether this tenant is Production, Sandbox or CI.
- **Limits come from "Your plan".** An Evaluation tenant has room for 3 products, 3 offers and 25 catalog
  features, and 8 entitlements on a production tenant (50 on a sandbox or staging tenant). Licenses on an Evaluation
  tenant last 7 days and renew on activation, so a "perpetual" license shows `exp` a week out. Check **Your plan**
  before a step that creates something.
- **Nothing secret goes through you.** Don't ask for or repeat API client secrets or passwords. Activation codes
  are per customer: hand them to the person who needs them, not into code.

## What to read

Pick the part that matches the task and read it before giving the first step:

| Task | Read |
|---|---|
| A first product to an activation code; seats; handing values to the developer | [publish-order.md](publish-order.md) |
| How a customer activates (code, sign-in, email, try), trials, plan changes, YubiKey, offline | [licensing-rules.md](licensing-rules.md) |
| Metered features, quotas and tiers, add-ons and promotions | [metering-and-addons.md](metering-and-addons.md) |
| Rating campaigns, reading feedback and ratings | [feedback.md](feedback.md) |
| A refusal or a confusing screen | the table below, then the part it names |

## Refusals and confusing screens

| What the operator sees | Why | What to do |
|---|---|---|
| Offer publish refused: product "is still Draft in the catalog" | The product must be published (or in Preview) first | Publish the product from its row menu, then the offer ([publish-order.md](publish-order.md)) |
| "A limit on the current plan has been reached ... Your plan allows 3 offers, and all of them are in use" | The tenant's plan limit (3 offers on Evaluation). An archived offer still counts against it | Archive an offer no active order uses, then delete it (only Delete frees a place), or upgrade; **Your plan** shows the limit |
| The app gets `401 license.authentication_required` with `Requires` `sign_in` or `verified_email` | The offer or entitlement asks for a signed-in user or a confirmed email, or the code isn't for **Anyone with the code** | Set the activation security level the app's flow needs ([licensing-rules.md](licensing-rules.md)) |
| The app gets `409 license.seat_limit_reached`, "Every seat is in use on another device" | Every seat is taken, often by a developer's test run | Find the holder under **Activations** ([publish-order.md](publish-order.md#seats)) |
| The app gets `403 license.try_ended` | The device used its one try on this offer | Expected; see tries in [licensing-rules.md](licensing-rules.md#tries) |
| The plan grid shows "No plans in this revision" right after a save | A display glitch | Reload the page; the values are there |
| Grey `192.168.1.0/24` in "Allowed IP ranges" | Placeholder text, not a value | Leave it; the field is empty |
| Toast "Usage plan applied to the entitlement" after changing an offer's plan | Misleading: the change reaches the **next** order only | See plan changes in [licensing-rules.md](licensing-rules.md#plan-changes) |

## Handing over to the developer

Setup ends at **Settings → Connect your app**. Tell the operator to give the developer that page's snippet, and to
say which environment the tenant is. The developer stores it with the `oclavex-app-integration` skill. Concepts
are explained in the Oclavex docs at https://oclavex.com/docs/.
