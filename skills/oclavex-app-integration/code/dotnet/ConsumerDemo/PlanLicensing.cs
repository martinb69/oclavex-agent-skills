using System.Runtime.ExceptionServices;
using Revenusion.Oclavex.Client;
using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.Client.LicenseConsumer.Monitoring;
using Revenusion.Oclavex.Client.LicenseConsumer.Shared;
using Revenusion.Oclavex.HttpConnector;

namespace ConsumerDemo;

// What your app does with its license: read the plan, change it, count PDF exports against the plan's monthly limit,
// and pass on what your customer thinks: a rating, and a problem, an idea or a comment. Your customer types the
// activation code you gave them; nobody signs in, and the app ships with no secret. The plan calls (Session.Plans), the
// rating and the feedback sign in with the license's own token.
//
// Copy this file into your application: it shows no user interface, and the only other file it uses is ILicensing.cs.
// ILicensing only lets the demo's tests stand in for this class; drop it, or keep it for your own tests. Create one
// PlanLicensing for the app's lifetime, and dispose it on exit: that sends the usage still waiting.
public sealed class PlanLicensing : ILicensing
{
    // The feature that lets your customer export to PDF at all, and the metered one that counts the exports each month.
    public const string PdfExport = "export.pdf";
    public const string PdfExports = "pdf.exports";

    // What Oclavex takes in a piece of feedback: a title of up to 100 characters, and a text of up to 5,120.
    public const int TitleLimit = 100;
    public const int TextLimit = 5120;

    private readonly ILicenseClient _client;

    // The last export Oclavex didn't answer, with the key it was sent under: kept for trying that same export again.
    private (int Count, string Key)? _unanswered;

    // How long the look for an approved plan change waits for Oclavex. Your app looks before it shows the plan, so a network
    // that answers nothing must not hold that up for the HTTP client's 100 seconds.
    private static readonly TimeSpan ApprovalLookWait = TimeSpan.FromSeconds(5);

    // signingKeys maps each key id to its public key.
    public PlanLicensing(string tenantUrl, IReadOnlyDictionary<string, string> signingKeys, string activationCode)
    {
        // The license is checked against your Oclavex account's public keys, so a license Oclavex did not sign is
        // refused. Here the keys come from the settings ConsumerDemo.ProvisionSetup saved. Your own app builds them into
        // its code and passes them all with UsePublicKeys.
        var http = OclavexClientFactory.Create(tenantUrl, new AnonymousAuthentication());
        _client = new LicenseClientBuilder()
            .UsePublicKeys(signingKeys)
            .UseActivationCode(StaticActivationCodeProvider.Create(activationCode))
            .UseNodeId(DeviceNodeId.Create())
            // Keeps the license on disk in the user's app data, so the app starts licensed offline until its lease ends.
            .UseLicenseStoreBuilder()
            .UseOclavexHttpClient(http)
            // Uploads the usage the app records, in the background and on FlushAsync. Usage it couldn't upload waits in
            // memory, and is lost when the app ends: UseFileTransactionStore(folder) keeps it across a restart.
            .UseTransactionProcessorBuilder()
            .Build();
    }

    // For your own tests: a stand-in for the SDK's client.
    internal PlanLicensing(ILicenseClient client)
    {
        _client = client;
    }

    public async Task<IResult<IEndUserLicenseAccessor>> ActivateAsync() => await _client.Session.AccessLicenseAsync();

    // Call it after a plan change or the trial's end. A renewal brings it at the next check-in; call this to have it now.
    public async Task<IResult<IEndUserLicenseAccessor>> RefreshAsync()
    {
        var refreshed = await _client.Session.RefreshLicenseAsync();
        return refreshed.IsSuccess ? await ActivateAsync() : Result.Failure<IEndUserLicenseAccessor>(refreshed);
    }

    // A request that waited for your approval is applied while your app isn't looking. Call this where your app shows the
    // plan: it refreshes the license when a request was applied after the license was issued, and answers null when there
    // is nothing to bring in. So it refreshes once for an approval, not at every start: a refresh activates again. Like the
    // plan calls, it throws when Oclavex can't be reached, or gives no answer in a few seconds (TaskCanceledException); catch
    // that and go on with the license you have.
    public async Task<IResult<IEndUserLicenseAccessor>?> RefreshIfApprovedAsync(CancellationToken cancellationToken = default)
    {
        var license = await LicenseAsync();
        var requests = await ListRequestsWithinAsync(ApprovalLookWait, cancellationToken);

        // The license's issue time has whole seconds, so the approval's time is compared the same way.
        var issued = license.LicenseValidation.LicensePeriod.IssuedAt.ToUnixTimeSeconds();
        return requests.Any(r => r is { Applied: true, ReviewedAt: { } applied } && applied.ToUnixTimeSeconds() > issued)
            ? await RefreshAsync()
            : null;
    }

    private async Task<IReadOnlyList<PlanChangeRequestDto>> ListRequestsWithinAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        using var soon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        soon.CancelAfter(wait);
        try
        {
            return Answer(await _client.Session.Plans.ListPlanChangeRequestsAsync(soon.Token));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TaskCanceledException("Oclavex didn't answer in time.");
        }
    }

    // During a trial it names the trial's plan, when the trial ends, and the plan after it: "Pro trial until Oct 26, then
    // Starter".
    public async Task<MyPlanContextDto> GetPlansAsync(CancellationToken cancellationToken = default)
    {
        await LicenseAsync();
        return Answer(await _client.Session.Plans.GetPlanAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<PlanChangeRequestDto>> GetPlanChangesAsync(CancellationToken cancellationToken = default)
    {
        await LicenseAsync();
        return Answer(await _client.Session.Plans.ListPlanChangeRequestsAsync(cancellationToken));
    }

    // The entitlement's policy decides: Applied on the answer means the new plan is in force now; otherwise the request
    // waits for your approval. Refresh the license to get the new plan's values: RefreshIfApprovedAsync does that for a
    // request you approve later.
    public async Task<PlanChangeRequestDto> ChangePlanAsync(string planName, CancellationToken cancellationToken = default)
    {
        await LicenseAsync();
        return Answer(await _client.Session.Plans.RequestPlanChangeAsync(planName, cancellationToken));
    }

    // The plan calls ask Oclavex, so they need the network. A refusal or an unreachable server comes back as the exception:
    // the server's own explanation is on a refusal, and offline it is an HttpRequestException. Catch both where your app shows
    // the plan, and say that Oclavex can't be reached; the license's features still follow the stored license.
    private static T Answer<T>(IResult<T> result)
    {
        if (result is { IsSuccess: true, Value: { } value })
            return value;
        if (result.Exception is { } failure)
            ExceptionDispatchInfo.Throw(failure);
        throw new InvalidOperationException(result.ErrorMessage ?? "Oclavex gave no answer.");
    }

    // Oclavex counts the exports before your app makes them, and refuses them over a limit the plan enforces. A refusal or
    // an unreachable server comes back in the result; with no license it throws InvalidOperationException.
    public async Task<ConsumptionResult> ExportAsync(int count, CancellationToken cancellationToken = default)
    {
        var license = await LicenseAsync();

        // Oclavex may have counted an export it never answered. Trying that same export again with the same key makes it
        // count once; any other export gets a new key.
        var key = _unanswered is { } unanswered && unanswered.Count == count ? unanswered.Key : null;
        var result = await _client.Session.AssetConsumption.ConsumeAsync(license.LicenseValidation.CurrentSession, PdfExports, count, key,
            cancellationToken);
        _unanswered = result is { Outcome: ConsumptionOutcome.Unavailable, IdempotencyKey: { Length: > 0 } sent } ? (count, sent) : null;
        return result;
    }

    // Exports your app made while it couldn't ask, such as offline: the SDK keeps the count in memory and sends it in the
    // background. Oclavex counts them whatever the limit, since they already happened. FlushAsync sends them now, not later.
    public async Task<bool> RecordExportsAsync(int count)
    {
        var license = await LicenseAsync();
        if (license.AssetMonitoring?.GetByFeatureMetric(PdfExports) is not { } meter)
            return false;

        meter.Increment(count);
        await _client.FlushAsync();
        return true;
    }

    // The result's value is null when the license counts no PDF exports.
    public async Task<IResult<AssetMeteredUsageStatusDto>> GetUsageAsync(CancellationToken cancellationToken = default)
    {
        var license = await LicenseAsync();
        return await _client.Session.AssetConsumption.GetUsageStatusAsync(license.LicenseValidation.CurrentSession, PdfExports,
            cancellationToken);
    }

    // The feature your rating campaign wants this customer to rate, and the question to ask, which Oclavex picks among the
    // features on their plan. Null when it has none to ask, and when Oclavex can't be reached, so a question never turns
    // into an error for your customer.
    public async Task<RatingTargetDto?> GetRatingQuestionAsync()
    {
        await LicenseAsync();
        var question = await _client.Session.Feedback.GetRatingPromptAsync();
        return question.IsSuccess ? question.Value : null;
    }

    // Your customer's answer to that question, 1 to 5, with their remark if they wrote one. Ratings and feedback sign in with
    // the license's own token, as the plan calls do: no account, no secret. A refusal or an unreachable server throws, with
    // the server's explanation on the exception.
    public async Task RateAsync(RatingTargetDto question, int rating, string? remark, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rating, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rating, 5);
        await LicenseAsync();
        var rated = await _client.Session.Feedback.RateAsync(question, rating, remark, cancellationToken);
        if (!rated.IsSuccess)
            Answer(Result.Failure<bool>(rated));
    }

    // A problem report, a feature request or a comment, in your customer's words. Oclavex files it under the entitlement
    // and answers with the item it stored; you read it in the portal, under Feedback. Oclavex takes 20 a day from one
    // license.
    public async Task<FeedbackItemDto> SendFeedbackAsync(FeedbackKind kind, string title, string text, CancellationToken cancellationToken = default)
    {
        title = title.Trim();
        text = text.Trim();
        if (title.Length is 0 or > TitleLimit)
            throw new ArgumentException($"The title takes 1 to {TitleLimit} characters.", nameof(title));
        if (text.Length is 0 or > TextLimit)
            throw new ArgumentException($"The text takes 1 to {TextLimit} characters.", nameof(text));

        await LicenseAsync();
        return Answer(await _client.Session.Feedback.SendFeedbackAsync(kind, title, text, cancellationToken: cancellationToken));
    }

    public ValueTask DisposeAsync() => _client.DisposeAsync();

    // The license the app holds now. The SDK renews its lease on its own, and each renewal comes with a new token. A new
    // plan or the trial's end: a renewal brings it at the next check-in; call RefreshAsync to have it now.
    private async Task<IEndUserLicenseAccessor> LicenseAsync()
    {
        var access = await ActivateAsync();
        return access is { IsSuccess: true, Value: { } license }
            ? license
            : throw new InvalidOperationException($"No license: {WhyNot(access)}");
    }

    // Why there is no license: the server's own explanation when it sent one, otherwise what the SDK said.
    private static string WhyNot(IResult access) => access switch
    {
        { Exception: ApiProblemDetailsException { ProblemDetails.Detail: { Length: > 0 } detail } } => detail,
        { ErrorMessage: { Length: > 0 } message } => message,
        _ => "activate first.",
    };
}
