using Revenusion.Oclavex.Client.LicenseConsumer;

namespace YubiKeySample;

// What the sample asks of its licensing. YubiKeyLicensing answers through the SDK, the YubiKey and Oclavex; the sample's
// tests answer in its place, so every menu item can be checked without a YubiKey or a tenant.
public interface ILicensing : IAsyncDisposable
{
    // The name the key on the YubiKey is labeled with.
    string Vendor { get; }

    bool IsActivated { get; }

    // The activation's session id while a license is in memory.
    string? SessionId { get; }

    Task<LicensingResult> ActivateAsync(string tenantUrl, string activationCode, IReadOnlyDictionary<string, string> signingKeys);

    // Is the YubiKey the license was activated with still here?
    Task<LicensingResult> CheckAsync();

    // Releases the license's seat, then removes the key.
    Task<LicensingResult> UnbindAsync(string tenantUrl, string activationCode, IReadOnlyDictionary<string, string> signingKeys);

    // Offline: writes a request file the key signs, with Request set to what was written.
    Task<LicensingResult> WriteRequestAsync(string activationCode, string path);

    // Offline: installs the license from the seller's response file, then reads it from disk as ReadInstalledAsync does.
    Task<LicensingResult> InstallResponseAsync(string path, IReadOnlyDictionary<string, string> signingKeys);

    // Offline: reads the license installed from a response file, with the YubiKey still required. NotActivated when none is,
    // LicenseNotValid when the one installed can't be used.
    Task<LicensingResult> ReadInstalledAsync(IReadOnlyDictionary<string, string> signingKeys);

    // Removes the key only; its seat stays taken.
    LicensingResult RemoveKey();

    // The vendor's key on the YubiKey, or null when there is none or no YubiKey is in. Never creates a key.
    YubiKeyAttestation? ReadKey();
}
