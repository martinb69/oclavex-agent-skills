using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.HttpConnector;

namespace AuthFlowsDemo;

// Your customer types a code; the browser opens to sign in only if that license needs an account. You set that per
// entitlement: its activation policy can require a signed-in user. The SDK first activates without a user. If the
// policy requires one, the SDK opens the browser on your tenant's sign-in page, receives the result on
// http://127.0.0.1 and activates once more, as that user. That is OAuth's authorization code flow with PKCE, the
// standard way for a desktop app. With signInFirst, your customer signs in through the browser first; then the code
// activates the license on their account. Use it for an app that must know its user from the start.
//
// clientId is the client ID, not the display name, of a public client with the redirect http://127.0.0.1/callback
// (portal: Settings, API credentials). configure sets the rest, for example Prompt = "login" to show the login page
// every time.
//
// Copy this file into your application: it shows no user interface and uses no other file. To get the license, call
// Builder(...).BuildSession(), then AccessLicenseAsync() on the session it returns.
public static class BrowserSignInLicensing
{
    // signingKeys maps each key id to its public key.
    public static LicenseClientBuilder Builder(string tenantUrl, IReadOnlyDictionary<string, string> signingKeys, string activationCode,
        string clientId, bool signInFirst = false, Action<BrowserSignInOptions>? configure = null)
    {
        // The license is checked against your Oclavex account's public keys, so a license Oclavex did not sign is
        // refused. Here the keys come from the settings AuthFlowsDemo.ProvisionSetup saved. Your own app builds them
        // into its code and passes them all with UsePublicKeys.
        return new LicenseClientBuilder()
            .UsePublicKeys(signingKeys)
            .UseActivationCode(StaticActivationCodeProvider.Create(activationCode))
            .UseNodeId(DeviceNodeId.Create())
            // Keeps the license on disk in the user's app data, so the app starts licensed offline until its lease ends.
            .UseLicenseStoreBuilder()
            .UseOclavexHttpClient(OclavexClientFactory.Create(tenantUrl, new AnonymousAuthentication()))
            .UseBrowserSignIn(clientId, signInFirst, configure);
    }
}
