# How customers get and keep a license

## Activation security level

The offer's (or entitlement's) **Rules** tab → **Activation policy** card → **Activation security level** decides
who may activate. Match it to the flow the app uses; ask the developer which one.

| App's flow | Security level | Activation code |
|---|---|---|
| Code only, nobody signs in | **Anonymous** | **Anyone with the code** under "Who can redeem the code" |
| Customer confirms an email address first | **Identity Verification (email)** (API name `IdentityVerification`) | for that level |
| Customer signs in (browser, own login screen, user token) | **Identify (log in)** (API name `IdentityProvider`) | assigned to the user, or none when the user has exactly one entitlement |
| A service with no user | **Anonymous** | **Anyone with the code** |

**The default follows the tenant's sign-up setting.** A new offer or order starts at **Identity Verification (email)**
while customer sign-up is closed, and at **Identify (log in)** once it is open. Read the field on the offer's Rules
tab (and on the **Connect your app** page, which says which applies), and set **Anonymous** for an app that activates
with a code alone.

A mismatch shows in the app as `401 license.authentication_required` with `Requires` `sign_in` or
`verified_email`. A code sent together with "use the signed-in user's license" is refused with
`403 license.forbidden_by_policy`, because that mode reads the value as one of the user's license keys.

For the browser sign-in flows the developer needs a **public client**: Settings → **API credentials** → **New API credential**,
type Public, redirect `http://127.0.0.1/callback`. A service with no user needs no API credential.

## Trials

A trial belongs to an entitlement the customer already has: for example 14 days of Pro from the **first
activation**, then Starter. On the offer's or entitlement's **Rules** tab, the **Trial period** card's **Add trial
period** creates the trial; the **Trial activation** card then holds **Trial period in days**, **Trial plan** and **Trial
start moment** (**After the first license activation** or **Immediately**).

- A plan change during the trial ends the trial at once.
- On an Evaluation, Sandbox or Staging tenant no date in a license is later than two weeks out, the trial's end
  included; the app reads the trial's end from the plan context instead.

## Tries

A try gives a visitor **without an activation code** a short license of its own, from an offer with a try code.
One try per device per offer: afterwards the app gets `403 license.try_ended` and should invite a sign-up. The
device can try again only after Oclavex deletes the ended try (the offer's **Delete after (days past expiry)**) or
after the try code changes.

## Plan changes

- **Changing an offer's plan reaches the next order only.** On a published offer the change waits in a draft
  revision until **Review and apply…**. Existing entitlements keep their plan; **Apply to N entitlements made from
  this offer…** is the separate, explicit action for them. Confirm with the operator that this is what they want
  before they click it.
- **Customer requests** arrive under **Plan requests** when the entitlement's policy holds them for approval;
  approve or reject them there. The policy itself (apply at once or hold for approval) **has no portal switch
  yet**: the vendor's back office sets it through the admin API.
- After an approved change, the app must refresh its license to get the new plan's values.

## YubiKey

On the entitlement's or offer's **Rules** tab, turn on **Require a YubiKey to activate**. Set the activation
security level to Anonymous when the app activates with a code alone, and create the code for **Anyone with the code**. Hardware
keys need Professional, Flex or Enterprise (Evaluation includes them). Each key takes a seat of its own; the seat
is the key's, so the same YubiKey on another PC uses the same seat.

## Check-ins, and how long a license works offline

Three settings on the entitlement's or offer's **Rules** tab:

| Setting | What it does | On a new entitlement |
|---|---|---|
| **Check-in interval** | How often the app checks in while the device is online. A new plan, a block or a hold reaches the device then. A missed check-in stops nothing. | 30 days |
| **License lease time** | How long the license works without a check-in. With 0 it has no limit, and a released seat stays in use until the operator frees it. | 0 |
| **Works offline past the renewal date for** | Subscriptions only: how long a device that can't check in keeps working after a renewal date. | 14 days |

An operator who wants a block or an unpaid license to reach every device needs a lease time: a device that stays
offline is only stopped by the end of its lease.

## Offline activation

For a device that never goes online, the entitlement must allow offline activation (the switch **Allow offline activation**).
The device writes a request file; the operator uploads it on **Licensing → Offline activation** and gives the
signed response file back to the customer. Usage reported by file comes back the same way, as a usage file the
operator ingests and a receipt that renews the lease. If the page's labels differ from this, follow the page and
ask the operator to describe it.
