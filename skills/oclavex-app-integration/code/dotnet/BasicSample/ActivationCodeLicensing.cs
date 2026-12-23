using Revenusion.Oclavex.Client;
using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.Client.LicenseConsumer.Services.Store;
using Revenusion.Oclavex.Client.LicenseConsumer.Shared;
using Revenusion.Oclavex.HttpConnector;

namespace BasicSample;

// This class turns an activation code into a license, checks which features the license grants, and records their
// use. It has no user interface: copy this file into your own application. DeviceNodeId ties the license to the
// device the app runs on.
public sealed class ActivationCodeLicensing : IAsyncDisposable
{
    private readonly ILicenseSession _session;

    // signingKeys maps each key id to its public key. licenseFolder is where the license is kept on disk: leave it out to
    // keep it in the user's own app data (%AppData%\<app>\License on Windows, ~/.config/<app>/License elsewhere).
    // deviceName is the name your user recognises for this device; leave it out, or blank, to send none.
    public ActivationCodeLicensing(string tenantUrl, string activationCode, IReadOnlyDictionary<string, string> signingKeys,
        string? licenseFolder = null, string? deviceName = null)
    {
        // The license is checked against your Oclavex account's public keys, so a license Oclavex did not sign is
        // refused. Here the keys come from the settings BasicSample.ProvisionSetup saved. Your own app builds them into
        // its code and passes them all with UsePublicKeys.
        var builder = new LicenseClientBuilder()
            .UsePublicKeys(signingKeys)
            .UseActivationCode(StaticActivationCodeProvider.Create(activationCode))
            .UseNodeId(DeviceNodeId.Create())
            .UseOclavexHttpClient(OclavexClientFactory.Create(tenantUrl, new AnonymousAuthentication()))
            // The license is kept on disk, so the next start is licensed from that copy without waiting on the network,
            // offline too, until the license's lease ends.
            .UseLicenseStoreBuilder(store =>
            {
                if (licenseFolder != null)
                    store.UseLicenseFolderLocation(LicenseFileStore.LicenseFolderLocation.UserDefined, licenseFolder);
            })
            .UseTransactionProcessorBuilder();

        // The device's name shows next to its seat on Oclavex's Devices pages. Without one of these two calls the SDK
        // sends Environment.MachineName, which is personal data. Choose: the name your user recognises (for example
        // "Nora's laptop"), or none, which shows as "Unnamed device".
        if (!string.IsNullOrWhiteSpace(deviceName))
            builder.UseDeviceName(deviceName);
        else
            builder.UseNoDeviceName();

        _session = builder.BuildSession();
    }

    // The license: activated the first time, then kept on disk, validated again on every call and renewed before its
    // lease runs out. Offline, the stored license serves while license.LicenseValidation.LeaseStatus is Fresh or Stale;
    // at StaleLockout the device has to go online once. Call it whenever your application needs to know, for example at start-up. When it fails,
    // Reason(result.Exception, result.ErrorMessage) says why.
    public ValueTask<IResult<IEndUserLicenseAccessor>> ActivateAsync() => _session.AccessLicenseAsync();

    // Gates a feature on the license: false when the license does not grant the feature. Every call reports the check
    // to Oclavex, granted or refused. For a granted feature with a metric, the call also adds one use to its meter.
    public static bool UseFeature(IEndUserLicenseAccessor license, string featureCode, decimal amount = 1m)
    {
        if (!license.FeatureValidation.IsValidFeature(featureCode))
            return false;
        license.AssetMonitoring?.GetByFeatureMetric(featureCode)?.Increment(amount);
        return true;
    }

    // A license with no start or no end says so in words, not as a sentinel date.
    public static string ValidityWords(DateTimeOffset from, DateTimeOffset until) =>
        $"{(from == DateTimeOffset.MinValue ? "no start date" : $"from {from:yyyy-MM-dd}")}, {(until == DateTimeOffset.MaxValue ? "no end date" : $"until {until:yyyy-MM-dd}")}";

    // Why a step failed: the server's own explanation when it sent one, otherwise the error message, which only names
    // the request and its status.
    public static string? Reason(Exception? exception, string? errorMessage) =>
        exception is ApiProblemDetailsException { ProblemDetails.Detail: { Length: > 0 } detail } ? detail : errorMessage;

    // Releases the license on the server (the result says when its seat frees) and removes the stored license, for example when the user moves the license
    // to another computer. The next ActivateAsync then activates online again.
    public Task<IResult<LicenseReleaseDto?>> ReleaseAsync() => _session.ReleaseSessionAsync();

    // Stops the session's background work and sends the usage it still holds. The seat stays held and the license stays
    // on disk, so the next start is licensed from that copy, offline too. Call ReleaseAsync first to release the license.
    public ValueTask DisposeAsync() => _session.DisposeAsync();
}
