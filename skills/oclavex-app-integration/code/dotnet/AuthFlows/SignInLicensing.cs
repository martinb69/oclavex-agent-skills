using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.HttpConnector;

namespace AuthFlowsDemo;

// Your customer types a code; your own login screen appears only if that license needs an account. You set that per
// entitlement: its activation policy can require a signed-in user. The SDK first activates without a user. If Oclavex
// answers that a signed-in user is required, the SDK calls signIn once, with that requirement (for example sign_in).
// Show your login screen there and return the user's access token, or null to cancel; the SDK then activates once
// more, as that user.
//
// Copy this file into your application: it shows no user interface and uses no other file. To get the license, call
// Builder(...).BuildSession(), then AccessLicenseAsync() on the session it returns.
public static class SignInLicensing
{
    // signingKeys maps each key id to its public key.
    public static LicenseClientBuilder Builder(string tenantUrl, IReadOnlyDictionary<string, string> signingKeys, string activationCode,
        Func<string, CancellationToken, Task<string?>> signIn)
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
            .UseSignIn(signIn);
    }
}
