# From a new product to an activation code

Each step needs the one before it. Most refusals come from a skipped publish step.

1. **Product.** Catalog → Products → New. The product code is permanent; pick it with care. A version is part of
   the product (for example `1.0.0`).
2. **Features.** On the product, add each feature with its type: Boolean (on or off), Numeric (a number such as
   seats), Metered (counted usage, see [metering-and-addons.md](metering-and-addons.md)). Status **Published** is
   for what customers pay for. **Preview** ("early access") is in license tokens too, but its definition may still
   change. A feature added to a Draft product starts as Draft, which keeps the feature out of license tokens and
   blocks publishing the plan set and the product: set each feature to Published or Preview first.
3. **Plan set and plans.** On the product's **Plans** tab, create a plan set, then its plans, and set each feature's
   value per plan. Every plan should name every feature. A feature cell marked "from product" isn't set on this plan, so the license gets the product's value. Choose **Not included** to leave the feature out of the plan.
4. **Publish the plan set revision.** The revision's **⋮ → Lifecycle → Set Published**. Saving a plan doesn't
   publish it. A product has one published plan set at a time; publishing another archives the old one.
5. **Publish the product.** The product's row menu → lifecycle → Published (or Preview). An offer can't be
   published while its product is Draft.
6. **Offer.** Catalog → **Offers** → **New offer**, for the product; the product's own page lists its offers but
   has no button to make one. Apply the plan. On its **Rules** tab, set the **Activation
   security level** the app's flow needs. A new offer has no fixed default: it starts at **Identity
   Verification (email)** while customer sign-up is closed, and at **Identify (log in)** once sign-up is open. Read the
   field. Neither level lets an app activate with a code alone; such an app needs **Anonymous**
   ([licensing-rules.md](licensing-rules.md)). Then publish the offer from its row menu.
7. **Order and entitlement.** From the offer, **New order**. The entitlement takes the offer's name, so two
   entitlements can share a name: tell them apart by **Order ID** and the **Plan** tab. Check **Seats**
   (for example "0 of 3 used") and **Term** on the order's Overview. **Term** reads **Perpetual** when the order has no subscription, no
   trial and no end date, and the license is then perpetual (`"lic": "perpetual"` in the token); there is no separate
   "Perpetual" switch. The **Floating license** switch on the **Rules** tab says how seats are shared, not how long the
   license runs.
8. **What the customer activates with.** An order from an offer already has a **license key**, which activates like a code. The
   order's contact gets it in the mail that says the license is ready (a contact who can use the user portal gets a link
   instead). So an activation code is needed only for an order made without an offer, for another person, or for a code
   with a limit or end date of its own: the entitlement's row menu → **Create activation code…**. **Send the code to** is
   filled in with the contact; a contact who already got the key gets no mail about the new code, so hand it over yourself. For an app that activates without sign-in, open the **New activation code** dialog's
   **Who can redeem the code** and choose **Anyone with the code**; that option is greyed out unless the
   entitlement's security level is Anonymous. Codes are listed under **Licensing →
   Activation codes**, by entitlement name only.
9. **Connect your app.** Settings → **Connect your app** shows the tenant host, tenant name and the public signing
   keys with their key ids, filled in for this tenant. Hand that snippet to the developer, with the environment.

Ask the operator to confirm the result of each step before the next: the status column (Draft, Preview,
Published), and for step 8 the code in the Activation codes list, when one was made.

## Seats

An entitlement's number of seats is the field **Maximum number of device activations** on its **Rules** tab. Each device that activates takes one; activating again
from the same device reuses its seat. A developer's test run takes a seat too, so with one seat the next device is
refused with `409 license.seat_limit_reached`.

- **Licensing → Activations** lists the sessions, with device fingerprint and an "Evaluation" marker on the expiry
  date of a 14-day evaluation license. The refusal doesn't name the holder: find it here.
- An app releases its own license (the developer's skill does this after each test run). With a lease time the seat
  frees when the lease would have ended, or when the borrow ends if that is later. Without a lease time, or if the device is
  gone, use **Release seat** on the row when the portal shows it.
- Two clients on one PC (for example a REST script and the SDK) are two devices to Oclavex, because their
  fingerprints differ.

## Signing keys

Settings → **License signing keys** lists every live key with its key id. Sandbox and staging tenants replace their
key every week; the app pins every live key by id, so an app build stops accepting new licenses within two weeks of
its key list. Tell the developer when a new key appears.
