using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.HttpConnector;

namespace AuthFlowsDemo;

// A visitor tries your app for free, with no account and no activation code. Your app sends your public try code,
// which is the same for everyone, and Oclavex gives this device a short try of its own: a new entitlement, made from
// the offer the try code belongs to. The device's fingerprint tells one visitor from the next, so the same device
// asking again within the try gets the same try back.
//
// Copy this file into your application: it shows no user interface and uses no other file. To get the license, call
// Builder(...).BuildSession(), then AccessLicenseAsync() on the session it returns.
public static class AnonymousTryLicensing
{
    // signingKeys maps each key id to its public key.
    public static LicenseClientBuilder Builder(string tenantUrl, IReadOnlyDictionary<string, string> signingKeys, string tryCode)
    {
        // The license is checked against your Oclavex account's public keys, so a license Oclavex did not sign is
        // refused. Here the keys come from the settings AuthFlowsDemo.ProvisionSetup saved. Your own app builds them
        // into its code and passes them all with UsePublicKeys.
        return new LicenseClientBuilder()
            .UsePublicKeys(signingKeys)
            .UseAnonymousTry(tryCode)
            .UseNodeId(DeviceNodeId.Create())
            // Keeps the license on disk in the user's app data, so the app starts licensed offline until its lease ends.
            .UseLicenseStoreBuilder()
            .UseOclavexHttpClient(OclavexClientFactory.Create(tenantUrl, new AnonymousAuthentication()));
    }
}
