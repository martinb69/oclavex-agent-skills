using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.HttpConnector;

namespace AuthFlowsDemo;

// A server or device with no user in front of it activates on its own. Your app signs in as itself, with the ID and
// secret of a confidential client that uses the client_credentials grant (portal: Settings, API credentials). Keep
// that secret on machines you control: inside an app you hand out, it is no longer secret. Activating a license needs
// no scope, so leave scope empty unless your client must ask for particular ones.
//
// Copy this file into your application: it shows no user interface and uses no other file. To get the license, call
// Builder(...).BuildSession(), then AccessLicenseAsync() on the session it returns.
public static class MachineLicensing
{
    // signingKeys maps each key id to its public key.
    public static LicenseClientBuilder Builder(string tenantUrl, IReadOnlyDictionary<string, string> signingKeys, string activationCode,
        string clientId, string clientSecret, string scope = "")
    {
        var authClient = new HttpClient { BaseAddress = new Uri(tenantUrl.TrimEnd('/') + "/auth") };
        var machine = new ClientCredentialsAuthentication(authClient, clientId, clientSecret, scope);

        // The license is checked against your Oclavex account's public keys, so a license Oclavex did not sign is
        // refused. Here the keys come from the settings AuthFlowsDemo.ProvisionSetup saved. Your own app builds them
        // into its code and passes them all with UsePublicKeys.
        return new LicenseClientBuilder()
            .UsePublicKeys(signingKeys)
            .UseActivationCode(StaticActivationCodeProvider.Create(activationCode))
            .UseNodeId(DeviceNodeId.Create())
            // Keeps the license on disk in the user's app data, so the app starts licensed offline until its lease ends.
            .UseLicenseStoreBuilder()
            .UseOclavexHttpClient(OclavexClientFactory.Create(tenantUrl, machine));
    }
}
