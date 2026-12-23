# Choose how the app gets its license

Oclavex needs to know who is asking before it issues a license. Ask the user how their app knows its user, then
copy the matching file from `code/dotnet/AuthFlows/`. Each file's static `Builder(tenantUrl, signingKeys, …)`
returns a configured `LicenseClientBuilder`; build the session from it and call `AccessLicenseAsync()`.

| The app's situation | Flow | File | Portal setting (the `oclavex-portal-setup` skill) |
|---|---|---|---|
| The customer has a code; nobody signs in | activation code | `ActivationCodeLicensing.cs` | Anonymous, code for Anyone with the code |
| Visitors try the app with no code and no account | anonymous try | `AnonymousTryLicensing.cs` | an offer with a try code |
| The customer confirms an email address first | activation email | `ActivationEmailLicensing.cs` | Identity Verification (email) |
| The customer types a code; sign in through the browser only if the license needs an account | browser sign-in | `BrowserSignInLicensing.cs` | Identify (log in), public client |
| The customer signs in through the browser first, then the code activates on their account | browser sign-in first | `BrowserSignInLicensing.cs` with `signInFirst: true` | Identify (log in), public client |
| The app has its own login screen, the customer types a code, and the login appears only if the license needs an account | sign-in callback | `SignInLicensing.cs` (takes an activation code) | Identify (log in) |
| The app has its own login screen (or already holds the user's access token), and the license is assigned to the user, with no code | user token | `UserTokenLicensing.cs` with no code; the token step is under [User token](#user-token) | Identify (log in) |
| A service or server with no user | machine | `MachineLicensing.cs` | Anonymous, code for Anyone with the code |

Every flow starts from the same builder: `UsePublicKeys`, `UseNodeId` (this device) and `UseOclavexHttpClient`
(the tenant). Only the part that says who is asking differs. These builders send the computer's name as the device
name and upload no usage: add `UseNoDeviceName()` (or `UseDeviceName(name)`) and `UseTransactionProcessorBuilder()`
to the builder you copy.

## Activation code

The default; see [activation.md](activation.md). A code that needs a signed-in user is refused with
`license.authentication_required` and `Requires` = `sign_in`: switch to a sign-in flow or ask the operator to set
the offer to Anonymous.

## Anonymous try

`UseAnonymousTry(tryCode)` with the device's node id: the device is who the try is issued to. A device gets one try
per offer. When it has ended, activation is refused with `403 license.try_ended`: show "Your free try has ended.
Sign up to keep going." and offer the sign-up. Don't retry.

## Activation email

`UseActivationEmail(email)` together with the code. Oclavex emails a confirmation link and answers `409
operation.pending` until it is clicked: tell the user to click the link, then activate again. Ask for the email
address in the app, with a line saying what it is for.

## Sign-in callback

`UseSignIn(callback)`: when the server refuses an activation with a requirement, the callback runs once with its
name. For `sign_in` the callback returns the user's access token (or null when the user cancels), and the
activation is retried once with that token, for that call only. For `verified_email`, `hardware_key` and
`hardware_key_touch` the SDK ignores what the callback returns, so show the login screen only for `sign_in`.

**Getting the token from the app's own login screen.** The screen asks for the user's Oclavex e-mail and password
and exchanges them at the tenant's token endpoint with the password grant:
`POST https://<tenant>.<host>/auth/connect/token`, form body `grant_type=password`, `client_id`, `username`,
`password`, `scope=openid`. The answer's `access_token` is what the callback returns.
- It needs a **public client** that allows the `password` grant: the operator ticks **password** under Allowed grant
  types (Settings → API credentials). The portal calls that grant legacy, so offer browser sign-in first, and use
  this only when the user wants the login screen inside the app.
- Keep the password only for that one request: never in a file, a setting or a log.
- A wrong password is `400 invalid_grant`: show "E-mail or password is wrong." and let the user try again.
- A right password on an account with a second sign-in step (an authenticator code, a passkey, or a tenant that
  requires one) is `400 interaction_required`: the grant can't do that step, so switch to browser sign-in for that
  user instead of asking for the password again.
- The token call can fail like any network call. Catch the connection error (`HttpRequestException`, a timeout)
  around it as well as around the activation, and show a plain message such as "Can't reach the license server.
  Check the connection and try again.", never a stack trace.

**Offline start.** The license store is keyed on the activation code, the app info and, when the app names one with
`UseSignedInUser`, the user's id; never on a user token. An app
that logs the user in first and builds the session afterwards can't start offline: the login fails before the stored
license is read. Build the session first, let the SDK call `signIn` only when the server asks for a
user, and a stored license starts the app with no network and no login. The first activation still needs the
network and the login. Don't log in before `AccessLicenseAsync()`, unless several people use the device.

**Several people on one device.** The stored license is read before anyone signs in. If the app doesn't name the
user, the next person who starts it gets the first person's license and uses their seat. On such a
device, log each person in once before the first activation, call `UseSignedInUser(userId)` on the builder, and store the
id. Later starts pass the stored id and need no login, so they work offline too. If the app can't do that, call `ReleaseSessionAsync()` when the person signs out and
check its result: offline it fails, and the license stays for the next person. A license stored without a name stays
under no name when the app names the user later: release it first. This holds for browser sign-in too, and for an
activation code sent with a user's token, which `Build()` doesn't check.

## Browser sign-in

`UseBrowserSignIn(clientId)` opens the system browser on the tenant's sign-in page and activates once the user is
back. It needs a **public client** registered by the operator under Settings → API credentials with the redirect
`http://127.0.0.1/callback`; the app ships its client id, which isn't a secret. The SDK keeps no copy of the user's
token: use `OnSignedIn` in `BrowserSignInOptions` if the app must keep it, and store it in the user's protected
storage, not in a file in the install folder. On a machine without a browser, `OpenBrowser` on the options lets the
app print the address instead.

## User token

The app passes an `IAuthenticationProvider` that returns the user's token. With an empty code, the server uses the
license assigned to the signed-in user (`UseInteractiveUserActivation()`). A user with more than one license sends
the key of the license to use as the code; the license's page in the user portal shows the key. **An activation code sent with interactive
activation is refused with `403 license.forbidden_by_policy`**, because this mode reads the value as a license key.

**The user id.** `UseSignedInUser(userId)` keeps the license on disk under that person, so the next person on the device
activates their own. Pass an id that stays the same for the person, such as the token's `sub` claim, and store it with the
sign-in so an offline start can pass it too. Without it, `Build()` throws when the app uses the user's own license
(`UseInteractiveUserActivation()`) with `UseLicenseStoreBuilder()`. Build a new client when another person signs in.

**The token step.** The `IAuthenticationProvider` returns a token the app already holds. From the app's own login
screen, get it with the password grant described under [Sign-in callback](#sign-in-callback), then return it from
the provider.

## Machine

A service or server with no user activates with the activation code alone, through `AnonymousAuthentication`.
Activating is open to any caller, and every call after it carries the license the activation returned, so the
service needs no API credential, no secret and no client token. Its entitlement must be at the Anonymous level,
because nobody is there to sign in or confirm an email. Don't add `ClientCredentialsAuthentication` to this flow:
no call in it needs a client token.

## Trying a flow first

Each flow can be seen working with the SDK's AuthFlowsDemo before the user copies it. Its setup
(`AuthFlowsDemo.ProvisionSetup`) creates real entitlements with an admin credential. Suggest it only on a tenant
the user has confirmed is a **sandbox**; the user types the credential at the setup's own prompt, never in the chat.
