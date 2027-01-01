using System.Text.Json;
using Revenusion.Oclavex.Client;
using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.Client.LicenseConsumer.Features.OfflineActivation;
using Revenusion.Oclavex.Client.LicenseConsumer.Services.Store;
using Revenusion.Oclavex.Client.LicenseConsumer.Shared;
using Revenusion.Oclavex.HttpConnector;

namespace YubiKeySample;

// A license tied to a YubiKey, with no user interface. Everything this sample does with Oclavex and the YubiKey is in
// this file, and only here: copy it into your application, give it your vendor name, and call it from your own UI.
// YubiKeyApp.cs is the console UI around it; nothing in this file depends on it. ILicensing only lets the sample's
// tests stand in for this class; drop it, or keep it for your own tests.
//
// How it works: the YubiKey holds a key labeled with your vendor name, made inside the YubiKey and never leaving it.
// The license is bound to that key's fingerprint, not to the PC. Before Oclavex issues the license, it checks that a
// genuine YubiKey made the key; every check after that has the key sign a fresh challenge, so another YubiKey, or a
// copy of the license file, does not pass.
//
// The methods never wait for the user. When the YubiKey is missing they return LicensingProblem.NoYubiKey, so your UI
// can ask for it and call again.
public sealed class YubiKeyLicensing : ILicensing
{
    // The license, kept in memory once activated, so a check validates it again without activating anew.
    private ILicenseSession? _session;
    private string? _sessionId;

    // A license installed from a response file instead, read from licenseFolder.
    private readonly string _licenseFolder;
    private ILicenseClient? _installed;

    // The vendor name labels the key on the YubiKey, which is how later runs find it again: use your company or product
    // name. A new key goes into the highest free retired PIV slot, or into options.PreferredSlot when your organization
    // assigns the slots. Throws ArgumentOutOfRangeException when that is not a retired slot (82 to 95). licenseFolder
    // keeps a license installed from a response file, on a PC that never goes online.
    public YubiKeyLicensing(string vendor, YubiKeyOptions? options, string licenseFolder)
    {
        Vendor = vendor;
        YubiKey = new YubiKeyNodeId(vendor, options);
        _licenseFolder = licenseFolder;
    }

    public string Vendor { get; }

    public YubiKeyNodeId YubiKey { get; }

    public bool IsActivated => _session is not null || _installed is not null;

    // The activation's session id while a license is in memory: the portal's Activations list shows it as Session id.
    public string? SessionId => _sessionId;

    // 1. Activate. Enroll() first, so a missing YubiKey is reported before anything is sent: it finds the vendor's key,
    //    or generates it on a YubiKey that has none, without having it sign anything. UseNodeId(YubiKey) makes the
    //    key's fingerprint the device fingerprint and sends the YubiKey's attestation, so Oclavex verifies a genuine
    //    YubiKey made the key before it issues the license. The key signs once, a proof of possession over Oclavex's
    //    fresh nonce, which also proves it is plugged in: one touch on a key that asks for one. A new activation
    //    replaces the license in memory.
    public async Task<LicensingResult> ActivateAsync(string tenantUrl, string activationCode,
        IReadOnlyDictionary<string, string> signingKeys)
    {
        if (TenantUri(tenantUrl) is not { } tenant)
            return new(LicensingProblem.NotATenantUrl, tenantUrl);

        var found = YubiKey.Enroll();
        if (!found.IsSuccess)
            return Failed(found.Exception);

        await ForgetLicenseAsync();
        var (session, notBuilt) = Build(tenant, activationCode, signingKeys);
        if (session is null)
            return notBuilt!;
        var access = await session.AccessLicenseAsync();
        if (access is not { IsSuccess: true, Value: { } license })
        {
            await session.DisposeAsync();
            return new(Classify(access.ErrorCodeName, access.Requires, access.Exception), Reason(access), Server: Answer(access));
        }

        _session = session;
        _sessionId = license.LicenseValidation.CurrentSession.ToString();
        return new(LicensingProblem.None, License: license);
    }

    // 2. Check. Is the YubiKey the license was activated with still here? Check() has that key sign a fresh challenge,
    //    so only that key passes. Then the license in memory is validated again; AccessLicenseAsync renews it when its
    //    lease runs out. Call it whenever your application needs to know, for example before a licensed feature.
    public async Task<LicensingResult> CheckAsync()
    {
        var check = YubiKey.Check();
        if (!check.IsSuccess)
            return Failed(check.Exception);
        if ((_session ?? _installed?.Session) is not { } session)
            return new(LicensingProblem.NotActivated);

        var access = await session.AccessLicenseAsync();
        return access is { IsSuccess: true, Value: { } license }
            ? new(LicensingProblem.None, License: license)
            : new(LicensingProblem.LicenseNotValid, Reason(access), Server: Answer(access));
    }

    // 3. Unbind. A seat belongs to the key's fingerprint, and only this YubiKey can present it, so the seat is released
    //    first, while the key is still there; removing the key first would leave the seat taken for good. A release
    //    does not always free the seat at once (the result's Detail says when it does); removing the key is what makes
    //    any copy of the license useless.
    public async Task<LicensingResult> UnbindAsync(string tenantUrl, string activationCode,
        IReadOnlyDictionary<string, string> signingKeys)
    {
        if (TenantUri(tenantUrl) is not { } tenant)
            return new(LicensingProblem.NotATenantUrl, tenantUrl);

        // GetAttestation never creates a key; Check would make one on a YubiKey that holds none, just to unbind it.
        var present = YubiKey.GetAttestation();
        if (!present.IsSuccess)
            return present.Exception is YubiKeyException { Failure: YubiKeyFailure.NotEnrolled }
                ? new(LicensingProblem.NothingBound)
                : Failed(present.Exception);

        // Activating with the key loads the same session again, not a new seat; then it is released.
        var (built, notBuilt) = Build(tenant, activationCode, signingKeys);
        if (built is null)
            return notBuilt!;
        await using var session = built;
        var access = await session.AccessLicenseAsync();
        if (!access.IsSuccess)
        {
            // Refused for want of a seat: this key holds none, since a key that holds one gets its own session back.
            // There is nothing to free, so the key goes without leaving a seat behind.
            if (Classify(access.ErrorCodeName, access.Requires, access.Exception) != LicensingProblem.NoFreeSeat)
                return new(LicensingProblem.LicenseNotReached, Reason(access), Server: Answer(access));
            await ForgetLicenseAsync();
            var removedOnly = RemoveKey();
            return removedOnly.Succeeded || removedOnly.Problem == LicensingProblem.NothingBound
                ? new(LicensingProblem.NoSeatHeld)
                : removedOnly;
        }

        var released = await session.ReleaseSessionAsync();
        if (!released.IsSuccess)
            return new(LicensingProblem.SeatNotReleased, released.ErrorMessage, Server: Answer(released));

        await ForgetLicenseAsync();
        var removed = RemoveKey();
        return removed.Succeeded || removed.Problem == LicensingProblem.NothingBound
            ? new(LicensingProblem.None, SeatStillHeld(released.Value))
            : removed with { Detail = $"The license was released, but the key was not removed: {removed.Detail}" };
    }

    // What to tell the person when the released license's seat is still in use; null when it is free.
    private static string? SeatStillHeld(LicenseReleaseDto? release) => release switch
    {
        { SeatFreed: false, SeatFreesAt: { } at } => $"Its seat stays in use until {at.ToLocalTime():g}, when the license's lease ends.",
        { SeatFreed: false } => "Its seat stays in use until you release it in the Oclavex portal: Activations, then Release seat.",
        _ => null,
    };

    // 4. Activate offline, for a PC that never goes online: the license travels as two files instead of a request.
    //
    //    a. WriteRequestAsync writes the request file: the activation code, the key's fingerprint and the YubiKey's
    //       attestation, and the key signs it. Anyone can copy an attestation, but not the key, so the signature shows
    //       the request came from this key. It is made when the file is written: it does not show the key is plugged in
    //       when the seller answers. The file leaves out the computer's name; WithDeviceName puts a name in.
    //       On a key that asks for a touch it takes two: one for the key's fingerprint, one for the signature.
    //    b. The seller sends the file to Oclavex (the portal's Offline activation page), which checks the attestation and
    //       the signature and signs a license for the key into a response file.
    //    c. InstallResponseAsync checks Oclavex's signature on the response, refuses a license made for another key, and
    //       installs it in the license folder.
    //    d. ReadInstalledAsync reads it from there, with no network. The key signs a fresh challenge first, so the license
    //       works only while the YubiKey is plugged in.
    public async Task<LicensingResult> WriteRequestAsync(string activationCode, string path)
    {
        OfflineActivationRequest request;
        try
        {
            request = new OfflineActivationRequestBuilder()
                .WithActivationCode(activationCode)
                .WithNodeId(YubiKey)
                .WithNoDeviceName()
                .Build();
        }
        catch (Exception e) when (e is YubiKeyException or OperationCanceledException)
        {
            return Failed(e);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await OfflineActivationRequestWriter.WriteToFileAsync(request, path);
        return new(LicensingProblem.None, Request: request);
    }

    public async Task<LicensingResult> InstallResponseAsync(string path, IReadOnlyDictionary<string, string> signingKeys)
    {
        IResult<EndUserLicenseDto> imported;
        try
        {
            imported = await new OfflineActivationResponseImporterBuilder()
                .WithNodeId(YubiKey)
                .WithLicenseStore(Store())
                .WithPublicKeyProvider(PublicKeys(signingKeys))
                .Build()
                .ImportAsync(path);
        }
        catch (Exception e) when (e is YubiKeyException or OperationCanceledException)
        {
            return Failed(e);
        }

        if (!imported.IsSuccess)
            return imported.Exception is YubiKeyException or OperationCanceledException
                ? Failed(imported.Exception)
                : new(LicensingProblem.ResponseRefused, imported.ErrorMessage ?? imported.Exception?.Message);

        return await ReadInstalledAsync(signingKeys);
    }

    public async Task<LicensingResult> ReadInstalledAsync(IReadOnlyDictionary<string, string> signingKeys)
    {
        await ForgetLicenseAsync();
        var store = Store();
        try
        {
            if (await store.GetLicenseAsync() is null)
                return new(LicensingProblem.NotActivated);
        }
        catch (Exception e) when (e is YubiKeyException or OperationCanceledException)
        {
            return Failed(e);
        }

        var client = new LicenseClientBuilder()
            .UsePublicKeys(signingKeys)
            .UseNodeId(YubiKey)
            .UseLicenseStore(store)
            .Build();
        IResult<IEndUserLicenseAccessor> access;
        try
        {
            access = await client.Session.AccessLicenseAsync();
        }
        catch (Exception e) when (e is YubiKeyException or OperationCanceledException)
        {
            await client.DisposeAsync();
            return Failed(e);
        }

        if (access is not { IsSuccess: true, Value: { } license })
        {
            await client.DisposeAsync();
            return access.Exception is YubiKeyException or OperationCanceledException
                ? Failed(access.Exception)
                : new(LicensingProblem.LicenseNotValid, Reason(access));
        }

        _installed = client;
        return new(LicensingProblem.None, License: license);
    }

    // The license folder, read and written for the key's fingerprint.
    private ILicenseStore Store() => new LicenseStoreBuilder()
        .UseNodeId(YubiKey)
        .UseLicenseFolderLocation(LicenseFileStore.LicenseFolderLocation.UserDefined, _licenseFolder)
        .Build();

    private static InMemoryPublicKeyProvider PublicKeys(IReadOnlyDictionary<string, string> signingKeys)
    {
        var keys = new InMemoryPublicKeyProvider();
        foreach (var (keyId, publicKey) in signingKeys)
            keys.AddBase64PublicKey(keyId, publicKey);
        return keys;
    }

    // Removes the vendor's key from the YubiKey only. Its seat stays taken: unbind first. NothingBound when the
    // YubiKey holds no key for this vendor.
    public LicensingResult RemoveKey() => YubiKey.Clear() switch
    {
        { IsSuccess: true, Value: true } => new(LicensingProblem.None),
        { IsSuccess: true } => new(LicensingProblem.NothingBound),
        var failed => Failed(failed.Exception),
    };

    // The vendor's key on the YubiKey (its fingerprint and slot), or null when there is none or no YubiKey is in.
    // Never creates a key.
    public YubiKeyAttestation? ReadKey() =>
        YubiKey.GetAttestation() is { IsSuccess: true, Value: { } attestation } ? attestation : null;

    // Ends the license in memory: disposing the session stops its background work and flushes its usage. Its seat
    // stays taken until the license is unbound, or until its lease runs out when the license has one.
    public async Task ForgetLicenseAsync()
    {
        if (_installed is not null)
        {
            await _installed.DisposeAsync();
            _installed = null;
        }

        if (_session is null)
            return;
        await _session.DisposeAsync();
        _session = null;
        _sessionId = null;
    }

    public async ValueTask DisposeAsync() => await ForgetLicenseAsync();

    // Whether the key asks for a touch before it signs, as the YubiKey itself certifies it in the key's attestation
    // (Yubico extension 1.3.6.1.4.1.41482.3.8: the PIN policy, then the touch policy; 2 is always). Null when the
    // statement does not say. Oclavex reads the same field to decide whether a license that needs a touch is met.
    public static bool? RequiresTouch(YubiKeyAttestation key) => RequiresTouch(key.Statement.ToArray());

    public static bool? RequiresTouch(byte[] statement)
    {
        using var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(statement);
        return certificate.Extensions.FirstOrDefault(e => e.Oid?.Value == "1.3.6.1.4.1.41482.3.8")?.RawData is { Length: 2 } policy
            ? policy[1] == 2
            : null;
    }

    // The tenant's base URL; https:// is added when the scheme is missing. Null when it is not a URL.
    public static Uri? TenantUri(string tenantUrl) =>
        Uri.TryCreate(tenantUrl.Contains("://") ? tenantUrl : "https://" + tenantUrl, UriKind.Absolute, out var uri) ? uri : null;

    // What went wrong, from the server's error code and what the activation required (Requires), or from the
    // exception. Requires says what the activation needed, so a UI can say what to do without reading the message.
    public static LicensingProblem Classify(string? errorCode, string? requires, Exception? exception) => (errorCode, requires) switch
    {
        ("hardware_key.attestation_refused", _) => LicensingProblem.NotGenuine,
        ("hardware_key.proof_refused", _) => LicensingProblem.ProofRefused,
        ("license.hardware_keys_not_licensed", _) => LicensingProblem.PlanLacksHardwareKeys,
        (_, ActivationRequirements.SignIn or ActivationRequirements.VerifiedEmail) => LicensingProblem.NeedsSignIn,
        (_, ActivationRequirements.HardwareKeyTouch) => LicensingProblem.NeedsTouch,
        // Every key takes a seat of its own, so another key on the same YubiKey (another vendor name) needs one too.
        ("resource.limit-exceeded" or "license.seat_limit_reached", _) => LicensingProblem.NoFreeSeat,
        ("license.forbidden_by_policy" or "license.expired", _) => LicensingProblem.ForbiddenByPolicy,
        _ => exception switch
        {
            YubiKeyException { Failure: YubiKeyFailure.NoKey } => LicensingProblem.NoYubiKey,
            YubiKeyException { Failure: YubiKeyFailure.FirmwareNotSupported } => LicensingProblem.FirmwareTooOld,
            YubiKeyException { Failure: YubiKeyFailure.NotEnrolled or YubiKeyFailure.WrongKey } => LicensingProblem.WrongYubiKey,
            YubiKeyException { Failure: YubiKeyFailure.ManagementKeyRefused } => LicensingProblem.ManagementKeyRefused,
            YubiKeyException { Failure: YubiKeyFailure.NoFreeSlot } => LicensingProblem.NoFreeSlot,
            YubiKeyException => LicensingProblem.YubiKeyError,
            OperationCanceledException => LicensingProblem.NotTouched,
            _ => LicensingProblem.Failed,
        },
    };

    // BuildSession reads the key's fingerprint, so a YubiKey taken out a moment before throws: reported as missing.
    private (ILicenseSession? Session, LicensingResult? Failure) Build(Uri tenant, string activationCode,
        IReadOnlyDictionary<string, string> signingKeys)
    {
        try
        {
            return (SessionBuilder(tenant, activationCode, signingKeys).BuildSession(), null);
        }
        catch (YubiKeyException taken)
        {
            return (null, Failed(taken));
        }
    }

    // No license store: every license comes from an online activation, whose proof of possession is the key's one
    // signature. With a store, the session would first have the key sign a challenge too (a second touch).
    private LicenseClientBuilder SessionBuilder(Uri tenant, string activationCode, IReadOnlyDictionary<string, string> signingKeys)
    {
        // The license is checked against your Oclavex account's public keys, so a license Oclavex did not sign is
        // refused. Here the keys come from the settings YubiKeySample.ProvisionSetup saved. Your own app builds them
        // into its code and passes them all with UsePublicKeys.
        return new LicenseClientBuilder()
            .UsePublicKeys(signingKeys)
            .UseActivationCode(StaticActivationCodeProvider.Create(activationCode))
            .UseNodeId(YubiKey)
            .UseOclavexHttpClient(OclavexClientFactory.Create(tenant.OriginalString, new AnonymousAuthentication()));
    }

    private static LicensingResult Failed(Exception? exception) =>
        new(Classify(null, null, exception), exception?.Message);

    // What the server answered when it refused, for tracing the request in the server's logs.
    private static ServerAnswer? Answer(IResult result) =>
        result.Exception is ApiProblemDetailsException refusal
            ? new((int)refusal.StatusCode, refusal.ErrorCodeName ?? result.ErrorCodeName,
                refusal.ProblemDetails.Extensions.TryGetValue("traceId", out var trace) && trace.ValueKind == JsonValueKind.String ? trace.GetString() : null,
                refusal.HttpMethod is { } method ? $"{method} {PathOf(refusal.RequestUrl)}" : null)
            : null;

    // The request's path: the tenant is known already, and the full URL only wraps.
    private static string? PathOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var absolute) ? absolute.AbsolutePath.TrimStart('/') : url;

    // The server's own explanation when it sent one, otherwise the error message.
    private static string? Reason(IResult access) =>
        access.Exception is ApiProblemDetailsException { ProblemDetails.Detail: { Length: > 0 } detail } ? detail : access.ErrorMessage;
}

// The outcome of a licensing step: None when it worked, with the license after an activation or check, and the request
// written for an offline activation. Detail is the server's or the YubiKey's own explanation, for logs or a "details"
// line in your UI. Server is what the server answered when it refused.
public sealed record LicensingResult(
    LicensingProblem Problem, string? Detail = null, IEndUserLicenseAccessor? License = null, ServerAnswer? Server = null,
    OfflineActivationRequest? Request = null)
{
    public bool Succeeded => Problem == LicensingProblem.None;
}

// A refusal as the server sent it: the HTTP status, its error code, the trace id of the request (the server's logs are
// searchable by it) and the request itself.
public sealed record ServerAnswer(int Status, string? Code, string? TraceId, string? Request);

public enum LicensingProblem
{
    None,

    // Before anything is sent.
    NotATenantUrl,
    NotActivated,

    // The YubiKey.
    NoYubiKey,
    WrongYubiKey,
    FirmwareTooOld,
    NotTouched,
    NoFreeSlot,
    ManagementKeyRefused,
    NothingBound,
    YubiKeyError,

    // Oclavex refused the activation.
    NotGenuine,
    ProofRefused,
    PlanLacksHardwareKeys,
    NeedsSignIn,
    NeedsTouch,
    NoFreeSeat,
    ForbiddenByPolicy,

    // The license after activating, and unbinding.
    LicenseNotValid,
    LicenseNotReached,
    SeatNotReleased,
    NoSeatHeld, // unbinding: the key held no seat (another key has it), so only the key was removed

    // Offline: the response file was refused (not signed by Oclavex, made for another key, or not a response).
    ResponseRefused,

    Failed,
}
