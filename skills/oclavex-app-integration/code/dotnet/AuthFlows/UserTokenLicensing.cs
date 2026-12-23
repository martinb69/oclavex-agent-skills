using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.HttpConnector;

namespace AuthFlowsDemo;

// Your app has already signed the user in. Give the builder that user's access token, through an
// IAuthenticationProvider that returns it, and the license is activated as that user. Oclavex sees a signed-in user
// from the first request, so the user sees no sign-in and the SDK makes no second attempt.
//
// With an activation code, the code's license is activated as that user. Without one, the builder asks for the
// license assigned to the signed-in user (UseInteractiveUserActivation), which works when the user has exactly one.
// The two don't mix: an activation code belongs to no user, so a request with a code that also asks for the user's
// own license is refused with 403 license.forbidden_by_policy. This builder sends one or the other, never both.
//
// Copy this file into your application: it shows no user interface and uses no other file. To get the license, call
// Builder(...).BuildSession(), then AccessLicenseAsync() on the session it returns.
public static class UserTokenLicensing
{
    // signingKeys maps each key id to its public key. userId is what your app knows the user by, such as the sub claim of
    // the token. Remember it with the user's sign-in, so the app has it when it starts offline.
    public static LicenseClientBuilder Builder(string tenantUrl, IReadOnlyDictionary<string, string> signingKeys, string? activationCode,
        string userId, IAuthenticationProvider user)
    {
        // The license is checked against your Oclavex account's public keys, so a license Oclavex did not sign is
        // refused. Here the keys come from the settings AuthFlowsDemo.ProvisionSetup saved. Your own app builds them
        // into its code and passes them all with UsePublicKeys.
        var builder = new LicenseClientBuilder()
            .UsePublicKeys(signingKeys)
            .UseNodeId(DeviceNodeId.Create())
            // Keeps the license on disk in the user's app data, so the app starts licensed offline until its lease ends.
            .UseLicenseStoreBuilder()
            // The license is this user's: another person who signs in on the same device gets their own.
            .UseSignedInUser(userId)
            .UseOclavexHttpClient(OclavexClientFactory.Create(tenantUrl, user));

        return string.IsNullOrEmpty(activationCode)
            ? builder.UseInteractiveUserActivation()
            : builder.UseActivationCode(StaticActivationCodeProvider.Create(activationCode));
    }
}
