using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.HttpConnector;

namespace AuthFlowsDemo;

// Your customer types the activation code you gave them, and your app is licensed: nobody signs in. The code is all
// the app needs, so it ships with no secret.
//
// If your app has a promo code field, pass what your customer typed there too. A refused promo code stops the
// activation and isn't used up; GetPromoCodeRefusal() on the result says why.
//
// Copy this file into your application: it shows no user interface and uses no other file. To get the license, call
// Builder(...).BuildSession(), then AccessLicenseAsync() on the session it returns.
public static class ActivationCodeLicensing
{
    // signingKeys maps each key id to its public key.
    public static LicenseClientBuilder Builder(string tenantUrl, IReadOnlyDictionary<string, string> signingKeys, string activationCode,
        string? promoCode = null)
    {
        // The license is checked against your Oclavex account's public keys, so a license Oclavex did not sign is
        // refused. Here the keys come from the settings AuthFlowsDemo.ProvisionSetup saved. Your own app builds them
        // into its code and passes them all with UsePublicKeys.
        return new LicenseClientBuilder()
            .UsePublicKeys(signingKeys)
            .UseActivationCode(StaticActivationCodeProvider.Create(activationCode))
            .UsePromoCode(promoCode ?? "")
            .UseNodeId(DeviceNodeId.Create())
            // Keeps the license on disk in the user's app data, so the app starts licensed offline until its lease ends.
            .UseLicenseStoreBuilder()
            .UseOclavexHttpClient(OclavexClientFactory.Create(tenantUrl, new AnonymousAuthentication()));
    }
}
