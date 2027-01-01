using System.Text.Json;
using Revenusion.Oclavex.Client;
using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.Client.LicenseConsumer.Features.OfflineActivation;
using Revenusion.Oclavex.Client.LicenseConsumer.Services.Store;
using Revenusion.Oclavex.Client.LicenseConsumer.Shared;

namespace OfflineActivationSample;

// Some PCs never connect to the internet, so they can't fetch a license. This class gets one onto such a PC as a file
// instead, in four steps:
//
//   1. WriteRequestAsync writes a small request file: your activation code and a fingerprint of this PC, a code made
//      from its hardware traits, so that the license fits this PC only.
//   2. Someone carries that file to the seller, meaning anyone who can reach Oclavex, such as the portal. They bring
//      back a response file: the license, signed by Oclavex.
//   3. ImportResponseAsync checks the signature against your public keys, refuses a license made for another PC, and
//      installs this one on this PC's disk.
//   4. AccessLicenseAsync reads the license from disk, with no network, whenever your app needs to know.
//
// A license also has a lease, a date by which the seller wants to hear from the PC again. The same file trip renews it:
//
//   5. UseFeature counts each use of a feature that has an allowance, such as PDF exports a month, and
//      ExportUsageAsync writes what was counted, with the license, into a usage file for the seller.
//   6. The seller adds the usage to your account and returns a receipt: the license again, with a fresh lease.
//   7. ImportReceiptAsync checks the receipt's signature, installs the refreshed license and clears the counted uses.
//
// The counted uses are kept in a usage log, a file in a folder of the device, so they survive a restart of your app and a
// PC that is switched off between visits to the seller.
//
// To try it on one connected PC, let the setup project play the seller: this class never uses the network either way.
public sealed class OfflineLicensing : IAsyncDisposable
{
    // The sample's counted feature: how many PDF exports a month the license allows. The setup puts it on the license.
    public const string CountedFeature = "offline.exports";

    private readonly IReadOnlyDictionary<string, string> _signingKeys;
    private readonly INodeIdProvider _nodeId;
    private readonly ILicenseStore _store;
    private readonly string _usageFolder;
    private ILicenseClient? _client;

    // signingKeys maps each key id to its public key. licenseFolder is where the installed license is kept; nodeId
    // is the device identity, and only a test hands in another.
    public OfflineLicensing(IReadOnlyDictionary<string, string> signingKeys, string licenseFolder, INodeIdProvider? nodeId = null)
    {
        _signingKeys = signingKeys;
        _usageFolder = Path.Combine(licenseFolder, "usage");
        _nodeId = nodeId ?? DeviceNodeId.Create();
        _store = new LicenseStoreBuilder()
            .UseNodeId(_nodeId)
            .UseLicenseFolderLocation(LicenseFileStore.LicenseFolderLocation.UserDefined, licenseFolder)
            .Build();
    }

    // The device a request names. With no fingerprint it is this PC, from its network adapters and its name; with one, the
    // fingerprint made from that value. The Oclavex C library derives its device the same two ways, so a request written
    // here fits a C or C++ app on this PC that sets the same fingerprint, or none.
    public static INodeIdProvider DeviceOf(string? fingerprint) =>
        fingerprint is null ? DeviceNodeId.Create() : StaticNodeId.Create(fingerprint);

    // Step 1, on the device: the request names the activation code and this device. The device's traits are in it as
    // hashes. The activation code is in plain text, so treat the file like the code itself. The computer's name is not
    // sent. Pass deviceName to name the device in your customer's list of devices; that name is in plain text too.
    public static async Task<OfflineActivationRequest> WriteRequestAsync(string activationCode, string path, INodeIdProvider? nodeId = null,
        string? deviceName = null)
    {
        var builder = new OfflineActivationRequestBuilder()
            .WithActivationCode(activationCode)
            .WithNodeId(nodeId ?? DeviceNodeId.Create());
        // Without either call the builder sends the computer's name, which is often a person's name.
        var request = (string.IsNullOrWhiteSpace(deviceName) ? builder.WithNoDeviceName() : builder.WithDeviceName(deviceName)).Build();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await OfflineActivationRequestWriter.WriteToFileAsync(request, path);
        return request;
    }

    // Step 3, on the device: checks the response's signature against the public keys, refuses a license issued for
    // another device, and installs the license in the device's folder. A file it refuses comes back as a failed
    // result that says why.
    public async Task<IResult<EndUserLicenseDto>> ImportResponseAsync(string path)
    {
        var keys = new InMemoryPublicKeyProvider();
        foreach (var (keyId, publicKey) in _signingKeys)
            keys.AddBase64PublicKey(keyId, publicKey);

        var importer = new OfflineActivationResponseImporterBuilder()
            .WithNodeId(_nodeId)
            .WithLicenseStore(_store)
            .WithPublicKeyProvider(keys)
            .Build();
        return await importer.ImportAsync(path);
    }

    // The installed license: read from disk, validated against the public keys on every call, with no network. Call it
    // whenever your application needs to know, for example at start-up. Fails when no license is installed yet.
    public ValueTask<IResult<IEndUserLicenseAccessor>> AccessLicenseAsync() => Client.Session.AccessLicenseAsync();

    // The client reads the license from the device's folder and keeps the usage the app counts in the usage log.
    private ILicenseClient Client => _client ??= new LicenseClientBuilder()
        .UsePublicKeys(_signingKeys)
        .UseNodeId(_nodeId)
        .UseLicenseStore(_store)
        .UseFileTransactionStore(_usageFolder)
        .Build();

    // The usage log the client keeps in a folder of the device, so what the app counts survives a restart. The SDK fills it
    // itself; the export and the receipt import read and clear the same log.
    private ITransactionStore Usage => Client.TransactionStore;

    // Gates a feature on the license and meters its use: false when the license does not grant the feature. A feature
    // with an allowance counts each use, and the count is kept on the device until ExportUsageAsync writes it to a file.
    public static bool UseFeature(IEndUserLicenseAccessor license, string featureCode, decimal amount = 1m)
    {
        if (!license.FeatureValidation.IsValidFeature(featureCode))
            return false;
        license.AssetMonitoring?.GetByFeatureMetric(featureCode)?.Increment(amount);
        return true;
    }

    // The exports counted on this PC that no receipt has cleared yet: what the next usage file would carry. The log holds
    // two records for each export, a usage event and a meter reading, so this adds up the readings of the counted feature
    // instead of counting records.
    public async Task<int> CountedExportsAsync()
    {
        await Client.FlushAsync(); // moves what the app has counted in memory into the log, so the reading is current
        decimal total = 0;
        foreach (var record in Usage.GetTransactions())
        {
            if (record.EventName == MeterReadingEvent && AmountOf(record.EventData) is { } amount)
                total += amount;
        }

        return (int)total;
    }

    // The log's name for a reading of a meter, as the SDK writes it, and the counted feature's meter in it.
    private const string MeterReadingEvent = "TransactionMonitoredAssetDto";

    private static decimal? AmountOf(string eventData)
    {
        try
        {
            using var reading = JsonDocument.Parse(eventData);
            var root = reading.RootElement;
            return root.TryGetProperty("AssetName", out var name) && string.Equals(name.GetString(), CountedFeature, StringComparison.OrdinalIgnoreCase)
                   && root.TryGetProperty("Value", out var value) && value.TryGetDecimal(out var amount)
                ? amount
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Step 3, on the device: writes the counted usage and the license into one zip file. The seller reads the file, adds the
    // usage to your account and returns a receipt with a fresh lease. Returns how many exports are in the file.
    public async Task<int> ExportUsageAsync(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var exporter = new LicenseZipFileExporter(path, Client);
        await exporter.ExportAsync();
        // The exporter has moved the usage still buffered in memory into the log; the export leaves the log as it is.
        return await CountedExportsAsync();
    }

    // Step 4, on the device: checks the receipt's signature, installs the refreshed license with its new lease, and
    // clears the usage the seller has now counted. A receipt for another PC is refused.
    public async Task<IResult<EndUserLicenseDto>> ImportReceiptAsync(string path)
    {
        var keys = new InMemoryPublicKeyProvider();
        foreach (var (keyId, publicKey) in _signingKeys)
            keys.AddBase64PublicKey(keyId, publicKey);

        var importer = new OfflineTransactionReceiptImporterBuilder()
            .WithNodeId(_nodeId)
            .WithTransactionStore(Usage)
            .WithLicenseStore(_store)
            .WithPublicKeyProvider(keys)
            .Build();
        var result = await importer.ImportAsync(path);
        if (result.IsSuccess && _client is not null)
        {
            // The running client still holds the old license: the next access starts from the folder, with the new one.
            await _client.DisposeAsync();
            _client = null;
        }

        return result;
    }

    // A license with no start or no end says so in words, not as a sentinel date.
    public static string ValidityWords(DateTimeOffset from, DateTimeOffset until) =>
        $"{(from == DateTimeOffset.MinValue ? "no start date" : $"from {from:yyyy-MM-dd}")}, {(until == DateTimeOffset.MaxValue ? "no end date" : $"until {until:yyyy-MM-dd}")}";

    // Why a step failed: the error message, which for an import names the file's problem.
    public static string? Reason(Exception? exception, string? errorMessage) => errorMessage ?? exception?.Message;

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.FlushAsync();
            await _client.DisposeAsync();
        }
    }
}
