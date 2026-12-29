# REST, for languages without an SDK

These are the HTTP calls the .NET SDK makes. Every path is relative to the tenant URL
(`https://<tenant>.<host>/`) and starts with `api/v1/provision/`. Errors are RFC 9457 problem details with `code`,
`codeName`, `detail` and, on activation refusals, `requires`.

Hardware keys and the offline file formats have no REST checklist here: they need the .NET SDK.

**Send your own `User-Agent`**, such as `Notewise/1.0`, on every call. The tenant's front door refuses some library
defaults with `403` before the request reaches Oclavex: Python's `urllib` (`Python-urllib/3.x`) is one. The
refusal is `text/plain` with the body `error code: 1010`, not a problem details body.

**Catch network failures around every call.** With no network, a refusing proxy or a timeout, the HTTP library
raises its connection error and no problem details arrive: in Python's `requests` that is
`requests.exceptions.RequestException` (it covers `ConnectionError`, `ProxyError` and `Timeout`), in `urllib`
`urllib.error.URLError`. Catch it next to the problem-details handling and show one plain line, such as "Can't
reach the license server. Check the connection and try again.", never a stack trace.

## Authentication

| Kind | Header | Used by |
|---|---|---|
| anonymous | none | activation with a code, tries, activation email |
| session | `Authorization: Bearer <license token>` (the token the activation returned) | renew, borrow, release, plans, usage, ratings, feedback |
| user | `Authorization: Bearer <user access token>` | activation as a signed-in user |

## A new `X-Answer-Nonce` on every call that decides something

Activate, renew, borrow, consume, preview and the usage reads need the header `X-Answer-Nonce`: a new random value of 22
to 128 letters, digits, `-` or `_` (Python: `secrets.token_urlsafe(32)`). Without it the server answers `400
validation.failed`, and nothing is activated or charged. Send a new value on every request, a retry included.

The server signs the value into its answer, so a recorded answer can't be played back to the app. Refuse a `200` whose
value isn't the one just sent:

- **A license** carries it in the token's `nonce` claim. Compare it when the token arrives; a token read back from the
  cache has no request to compare with.
- **A usage answer** carries it in `signedAnswer`, a JWT signed with the same key as the license. Verify the signature,
  then compare its claims with the request: `nonce`, `sid` (the session), `call` (`consume`, `preview`, `usage` or
  `status`) and `metric`, plus `amount` for a consume or preview and `idk` for a consume with an `Idempotency-Key`.
  Read the usage from its `answer` claim.

## Activate, verify, renew, release

1. **Activate:** `POST activations/license` (anonymous) with a JSON `LicenseRequestDto`: `activationCode` and a
   stable device `fingerprint` (hash it on the device; never send raw hardware identifiers), and a new `X-Answer-Nonce`
   header. The answer's `licenseToken` is the license.
   - Try: the same call with the try code as `activationCode` and `tryMode: true`; a fingerprint is required.
   - Email: the same call with `email`; the server answers `409 operation.pending` until the emailed link is
     clicked.
2. **Verify the token** before using it. It is an RS256 JWT. Its signing key is named by the header's **`kid`**, the same id
   as the payload's `key_id` claim (a token issued before the header carried it has only the claim). Look that id up in the pinned keys (base64 PKCS#1 `RSAPublicKey`);
   refuse the token if the id isn't pinned or the signature fails. On a token that just arrived, compare `nonce` with the value sent. Then check the dates, as below. Claims the app reads: `lic` (license model, for example `perpetual` or `trial`), `features`,
   `usage_limits`, `products`, `trial_exp`, `max_ver`, `environment`, `notice`.
   - **`features`, `usage_limits` and `products` are strings**, not arrays: JSON text. `features` holds an array of
     `{"code", "val", "enable"}` objects, for example `"[{\"code\":\"export\",\"val\":\"true\",\"enable\":true}]"`.
     Parse the string first. A feature is on when its entry exists with `enable: true`, has no `deny: true`, and its
     own `exp` (an ISO 8601 time), if any, hasn't passed; for a switch, `val` is `"true"` or `"false"` as text, and a
     metered feature may have no `val`.
   - **A feature code can appear more than once** while a promotion, a trial plan or an add-on with an end date runs. The first
     entry whose `exp` hasn't passed counts, and the later ones are ignored. In `usage_limits` such a metric has a list instead of
     a number, `[{"max": 1000, "exp": "…"}, {"max": 100}]`, read the same way; an entry without `max` sets no limit.
   - **The dates are Unix seconds, and two values are not dates: `0` means "none", and `253402300799`
     (9999-12-31T23:59:59Z) means "never ends".** `nbf`, `exp`, `trial_exp` and `grace_exp` are in every token, so test
     the value, not whether the claim is there. A perpetual license, the default order, has `exp` 253402300799 and
     `grace_exp` 0. Check in this order:
     1. Not started: `nbf` is above 0 and `now` is before it (allow 5 minutes for the clock).
     2. Not ended: `now <= exp`. **Look at `grace_exp` only when `exp` has passed:** the license then still works while
        `now < grace_exp`. Never use `grace_exp` in place of `exp`: with no grace period it is 0, and the app would refuse
        a valid license. A subscription may also carry `offline_exp`: past `exp` it works while `now < offline_exp`.
     3. Whatever 1 and 2 say, stop when `lease_exp`, or `offline_exp` when the token has it, has passed, until a renewal succeeds.

     Never format 253402300799 with a platform time function: Python's `time.gmtime` raises `OSError` on it on Windows.
3. **Cache** the token in the user's app data and verify it again at every start; activate again when it no longer
   verifies or its lease has run out.
4. **Renew:** `POST activations/renew` (session) before `lease_exp`, and when `checkin_at` has passed, with the device fingerprint in the
   `X-Device-Fingerprint` header and a new `X-Answer-Nonce`; the answer replaces the token, and only the latest token renews. A 401 means
   activate again: a token past its `lease_exp` (`license.session_token_rejected`), an older token
   (`license.token_superseded`: a renewal or another activation of the session issued a newer one) or another
   device's fingerprint (`license.device_mismatch`).
5. **Borrow**, to work offline for longer when the license allows it: `POST activations/borrow` (session) with
   `{ "duration": "P2D" }` (ISO 8601), the `X-Device-Fingerprint` header and a new `X-Answer-Nonce`. The answer replaces the
   token, as after a renewal. `403 license.forbidden_by_policy`: this license doesn't allow it.
6. **Release:** `POST activations/release` (session) ends the license token: `200` with `{ "seatFreed": bool,
   "seatFreesAt": instant or null }`. Call it at the end of every test run that activated. Say the seat is free only
   when `seatFreed` is true. When it is false, the seat frees by itself at `seatFreesAt`, the end of the lease; with
   `null` it stays in use until the operator's **Activations → Release seat…** or the customer resets the device.
   Until then the same device can activate again on it. `409 license.no_active_session` means the session had already
   ended and says nothing about the seat; any other answer means the release did not happen.

## Plans

| Call | Path |
|---|---|
| The plan, the trial, the plan after it | `GET consumer/me/session/plan` |
| Request a plan change | `POST consumer/me/plan-change-requests` with `{ "requestedPlanName": "…" }` |
| List requests | `GET consumer/me/plan-change-requests` |

After an applied change, renew or activate again: the new token carries the new plan's values. A request that waited for
approval changes nothing in the app by itself: when the app shows the plan, list the requests too, and renew once when one
is approved (`applied` is true) with a `reviewedAt` later than the token's `iat`.

## Usage

Each of these calls needs a new `X-Answer-Nonce`.

| Call | Path |
|---|---|
| Consume (counts) | `POST usage/metrics/{metric}/consume` with `{ "amount": <n> }` and an `Idempotency-Key` header |
| Preview (doesn't count) | `POST usage/metrics/{metric}/preview-consume` with `{ "amount": <n> }` |
| Usage status (used, limit, tier, reset) | `GET usage/sessions/{sessionId}/metrics/{metric}/consumption` |

- `{sessionId}` is the license token's **`jti`** claim: the activation answer has no `sessionId` key and the token has
  no `sid` claim.
- The idempotency key is the **`Idempotency-Key` header**. Generate one per usage (a GUID), keep it when the answer
  didn't arrive, and send the same key on the retry with a new `X-Answer-Nonce`, so the usage counts once.
- A metric the entitlement does not track answers `404` with the code `license.metric_not_tracked`, on the status read
  as well as on a consume.
- A quota refusal is not an HTTP error: the answer is a usage status whose policy blocks. Treat a blocking policy
  as "refused, nothing counted".
- Usage that already happened is uploaded in batches (`POST usage/transactions`); its record format is internal to
  the SDK. Prefer consume calls in a REST integration.

## Ratings and feedback

| Call | Path |
|---|---|
| The rating question | `GET usage/rating-prompt`; `204` when there is nothing to ask |
| Rate | `POST consumer/me/rating` with the question's `productId`, `featureId`, `featureCode`, a `rating` of 1 to 5 and an optional `remark` |
| Feedback | `POST consumer/me/feedback` with `kind` (`FeatureRequest`, `ProblemReport`, `GeneralComment`), `title`, `body` and an optional `contactEmail` (the reply address) |

`403 license.no_permission` means the vendor's plan has no user ratings. Ask the writer for an email address before
sending one ([../feedback.md](../feedback.md)).

## Before you rely on it

These paths are in the Provision REST reference in the Oclavex docs (https://oclavex.com/docs/). Run every call
once against the sandbox tenant before shipping.
